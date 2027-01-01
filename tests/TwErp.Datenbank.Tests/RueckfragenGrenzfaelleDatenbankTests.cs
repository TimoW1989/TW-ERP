using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang;

namespace TwErp.Datenbank.Tests;

/// <summary>Abnahme der Rückfragen: wer über einen Termin entscheidet, wie lange eine Zusage gilt, wo eine Frage keinen Sinn ergibt, und was bei gleichzeitigen, doppelten und verspäteten Eingaben geschieht.</summary>
public sealed partial class RueckfragenDatenbankTests
{
    private const string Terminfrage = "auftrag.termin.vorziehen";
    private const string Werkstattfrage = "fertigung.werkstatt.frage";

    private static Task<HttpResponseMessage> Sende(HttpClient c, JsonNode r, string aktion, object eingabe) => c.PostAsJsonAsync(U($"{R}/{T(r, "id")}/{aktion}"), eingabe);

    private async Task<JsonNode> Zugesagt(HttpClient vertrieb, HttpClient av, string nummer, DateOnly termin, string option = "zugesagt")
    {
        var r = await Fragen(vertrieb, Terminfrage, nummer, "Geht es früher?", option == "gegenvorschlag" ? termin.AddDays(-1) : termin);
        r = await Aktion(av, r, "antworten", Antwort(r, option: option, datum: termin));
        await ZustellenAsync();
        return r;
    }

    private static object Terminantrag(JsonNode a, DateOnly wunsch, string? rueckfrage) =>
        new { version = I(a, "version"), ausloeser = "Kunde", positionen = new[] { new { id = T(Liste(a, "positionen")[0], "id"), wunschtermin = Tag(wunsch) } }, rueckfrage };

    private static async Task<JsonNode> Antrag(HttpClient c, string pfad, DateOnly wunsch, string? rueckfrage) =>
        await Lies(await c.PutAsJsonAsync(U($"{pfad}/aenderung"), Terminantrag(await Get(c, pfad), wunsch, rueckfrage)), HttpStatusCode.OK);

    private static JsonNode Einteilung(JsonNode a) => Liste(Liste(a, "positionen")[0], "einteilungen")[0];

    // ---- Wer entscheidet ----

    /// <summary>
    /// Die Zusage steht danach ohne weitere Nachfrage im Änderungsantrag. Deshalb entscheidet nur, wer Termine zusagen darf: kein frei gewählter Empfänger, kein Vertreter und niemand, an den die Aufgabe weitergegeben wird.
    /// </summary>
    [DatenbankFact]
    public async Task Termin_sagt_nur_zu_wer_das_Recht_dazu_hat()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        using var kalkulator = await Als("demo.kalkulator");
        var nummer = await Auftrag();
        var termin = await Arbeitstag(20);

        var moeglich = await Get(vertrieb, $"{R}/empfaenger?typ={Terminfrage}");
        Assert.Contains(moeglich["rollen"]!.AsArray(), x => x!.ToString() == Systemrollen.Arbeitsvorbereitung);
        Assert.DoesNotContain(moeglich["rollen"]!.AsArray(), x => x!.ToString() is Systemrollen.Vertrieb or Systemrollen.Vertriebsleitung or Systemrollen.Kalkulator);
        Assert.DoesNotContain(Liste(moeglich, "personen"), x => T(x, "name") is "Demo Vertrieb" or "Demo Vertriebsleitung");
        foreach (var rolle in new[] { Systemrollen.Vertrieb, Systemrollen.Vertriebsleitung })
        {
            await Post(vertrieb, R, new { eingabe = Guid.NewGuid(), typ = Terminfrage, schluessel = nummer, text = "x", datum = Tag(termin), rolle }, HttpStatusCode.BadRequest);
        }

        var r = await Fragen(vertrieb, Terminfrage, nummer, "Geht es früher?", termin);
        r = await Aktion(av, r, "uebernehmen", Antwort(r));
        var aufgabe = Assert.Single(await Aufgaben(av, "Meine", T(r, "id")!));
        await Post(av, $"{V}/aufgaben/{T(aufgabe, "id")}/weitergeben", new { version = I(aufgabe, "version"), rolle = Systemrollen.Vertrieb }, HttpStatusCode.BadRequest);
        Assert.DoesNotContain((await Get(av, $"{V}/aufgaben/{T(aufgabe, "id")}/empfaenger"))["rollen"]!.AsArray(), x => x!.ToString() == Systemrollen.Vertrieb);

        // Der Vertreter sieht die Frage, entscheidet sie aber nicht.
        var blatt = await Get(av, V + "/vertretungen");
        blatt = await Post(av, V + "/vertretungen", new { von = Tag(Heute), bis = Tag(Heute), vertreter = T(Liste(blatt, "personen").Single(p => T(p, "name") == "Demo Kalkulator"), "id") });
        var beimVertreter = await Get(kalkulator, $"{R}/{T(r, "id")}");
        Assert.False(B(beimVertreter["darf"]!, "antworten"));
        await Aktion(kalkulator, beimVertreter, "antworten", Antwort(beimVertreter, option: "zugesagt", datum: termin), HttpStatusCode.Forbidden);
        using (await av.DeleteAsync(U($"{V}/vertretungen/{T(Liste(blatt, "vertretungen").Single(v => B(v, "aenderbar")), "id")}")))
        {
        }
        await ZustellenAsync();
        Assert.Empty(Liste(await Get(av, $"{A}/{nummer}"), "terminvorschlaege"));
        // Ohne Wirkung am Objekt bleibt es beim Recht an der Aufgabe.
        Assert.Contains((await Get(vertrieb, $"{R}/empfaenger?typ=auftrag.kunde.wunsch"))["rollen"]!.AsArray(), x => x!.ToString() == Systemrollen.Kalkulator);
    }

    [DatenbankFact]
    public async Task Zustaendige_Rolle_muss_entscheiden_duerfen_und_zieht_auch_waehrend_einer_Nachfrage_um()
    {
        using var admin = db.Client();
        using var werker = await Als("demo.werker");
        using var av = await Als("demo.av");
        var vorher = await Get(admin, V + "/einstellungen");
        async Task Rolle(string typ, string rolle, HttpStatusCode erwartet)
        {
            var e = (await Get(admin, V + "/einstellungen")).DeepClone();
            Liste(e, "typen").Single(t => T(t, "typ") == typ)["rolle"] = rolle;
            await Lies(await admin.PutAsJsonAsync(U(V + "/einstellungen"), e), erwartet);
        }
        await Rolle(Terminfrage, Systemrollen.Vertrieb, HttpStatusCode.BadRequest);

        var r = await Fragen(werker, Werkstattfrage, await Fertigungsauftrag(), "Maß fehlt");
        r = await Aktion(av, r, "nachfragen", Antwort(r, "Welches?"));
        await Rolle(Werkstattfrage, Systemrollen.Meister, HttpStatusCode.OK);
        try
        {
            r = await Aktion(werker, r, "antworten", Antwort(r, "Nut links"));
            Assert.Equal(("Offen", Systemrollen.Meister), (T(r, "status"), T(r, "rolle")));
        }
        finally
        {
            await Rolle(Werkstattfrage, Systemrollen.Arbeitsvorbereitung, HttpStatusCode.OK);
        }
        Assert.Equal(Liste(vorher, "typen").Select(t => T(t, "rolle")), Liste(await Get(admin, V + "/einstellungen"), "typen").Select(t => T(t, "rolle")));
    }

    // ---- Wie lange eine Zusage gilt ----

    /// <summary>Eine übernommene Zusage trägt keinen späteren Antrag: Sonst ließe sich mit ihrer Nummer der alte Tag zurückholen, ohne die Arbeitsvorbereitung zu fragen.</summary>
    [DatenbankFact]
    public async Task Alte_Zusage_gilt_nicht_noch_einmal()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var (wunsch, bisher) = (await Arbeitstag(35), await Arbeitstag(45));
        var nummer = await BestaetigterAuftrag(wunsch, bisher);
        var pfad = $"{A}/{nummer}";
        var rf = T(await Zugesagt(vertrieb, av, nummer, wunsch), "nummer");
        var a = await Antrag(vertrieb, pfad, wunsch, rf);
        a = await Post(vertrieb, $"{pfad}/aenderung/bestaetigen", new { version = I(a, "version") });
        Assert.Equal(Tag(wunsch), T(Einteilung(a), "bestaetigterTermin"));

        // Die Fertigung hat den Termin inzwischen verschoben.
        await db.AusfuehrenAsync($$"""update "{p}auftrag".einteilung set bestaetigter_termin = '{{Tag(bisher)}}', wunschtermin = '{{Tag(bisher)}}' where auftrag_id = (select id from "{p}auftrag".auftrag where nummer = '{{nummer}}')""");
        a = await Antrag(vertrieb, pfad, wunsch, rf);
        Assert.True(B(a["aenderung"]!, "brauchtStand"));
        Assert.DoesNotContain(rf!, T(a["aenderung"], "grund") ?? "", StringComparison.Ordinal);
    }

    /// <summary>Übernommen ist nur, was wirklich im Antrag steht; ist der Antrag verworfen, steht die Zusage wieder am Auftrag.</summary>
    [DatenbankFact]
    public async Task Vorschlag_bleibt_offen_bis_sein_Tag_im_Antrag_steht()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var (wunsch, bisher, anderer) = (await Arbeitstag(35), await Arbeitstag(45), await Arbeitstag(40));
        var nummer = await BestaetigterAuftrag(wunsch, bisher);
        var pfad = $"{A}/{nummer}";
        var r = await Zugesagt(vertrieb, av, nummer, wunsch);
        var rf = T(r, "nummer")!;
        async Task<string?> Folge() => T(await Get(vertrieb, $"{R}/{T(r, "id")}"), "folge");

        var a = await Antrag(vertrieb, pfad, anderer, rf);
        Assert.Equal(rf, T(Assert.Single(Liste(a, "terminvorschlaege")), "rueckfrage"));
        Assert.True(B(a["aenderung"]!, "brauchtStand"));
        Assert.DoesNotContain(rf, T(a["aenderung"], "grund") ?? "", StringComparison.Ordinal);
        Assert.NotNull(await Folge());

        a = await Antrag(vertrieb, pfad, wunsch, rf);
        Assert.Empty(Liste(a, "terminvorschlaege"));
        Assert.Null(await Folge());
        // Noch einmal geändert, jetzt ohne den Tag: wieder offen.
        Assert.Single(Liste(await Antrag(vertrieb, pfad, anderer, rf), "terminvorschlaege"));
        a = await Antrag(vertrieb, pfad, wunsch, rf);
        Assert.Empty(Liste(a, "terminvorschlaege"));
        a = await Post(vertrieb, $"{pfad}/aenderung/verwerfen", new { version = I(a, "version"), grund = "Kunde überlegt noch" });
        Assert.Equal(Tag(wunsch), T(Assert.Single(Liste(a, "terminvorschlaege")), "termin"));
        Assert.Equal(Tag(bisher), T(Einteilung(a), "bestaetigterTermin"));
    }

    [DatenbankFact]
    public async Task Gegenvorschlag_ist_am_Auftrag_keine_Zusage_und_ein_anderer_Tag_uebernimmt_ihn_nicht()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var nummer = await Auftrag();
        var (tag, anderer) = (await Arbeitstag(30), await Arbeitstag(31));
        var rf = T(await Zugesagt(vertrieb, av, nummer, tag, "gegenvorschlag"), "nummer");
        var a = await Get(vertrieb, $"{A}/{nummer}");
        Assert.True(B(Assert.Single(Liste(a, "terminvorschlaege")), "gegenvorschlag"));
        object Eingabe(DateOnly termin) => new { zusagen = new[] { new { position = 10, einteilung = 1, version = I(Einteilung(a), "version"), termin = Tag(termin), grund = "Maschine belegt" } }, rueckfrage = rf };
        a = await Post(av, $"{A}/{nummer}/termine", Eingabe(anderer));
        Assert.Single(Liste(a, "terminvorschlaege"));
        Assert.Equal(0, await db.ZaehleAsync($$"""select count(*) from "{p}auftrag".terminhistorie h join "{p}auftrag".auftrag a on a.id = h.auftrag_id where a.nummer = '{{nummer}}' and h.grund like '%{{rf}}%'"""));
        a = await Post(av, $"{A}/{nummer}/termine", Eingabe(tag));
        Assert.Empty(Liste(a, "terminvorschlaege"));
        Assert.False(B(Assert.Single(Liste(await Get(vertrieb, $"{A}/{await ZugesagterAuftrag(vertrieb, av, tag)}"), "terminvorschlaege")), "gegenvorschlag"));
    }

    private async Task<string> ZugesagterAuftrag(HttpClient vertrieb, HttpClient av, DateOnly tag)
    {
        var nummer = await Auftrag();
        await Zugesagt(vertrieb, av, nummer, tag);
        return nummer;
    }

    // ---- Wo eine Frage keinen Sinn ergibt ----

    [DatenbankFact]
    public async Task Rahmen_hat_keinen_Termin_zum_Vorziehen_und_Lagerware_keinen_Kunden()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var rahmen = await Auftrag(art: "Rahmen");
        Assert.Equal(["Kundenwunsch"], Liste(await AmAuftrag(vertrieb, rahmen), "typen").Select(t => T(t, "bezeichnung")));
        Assert.Contains("gibt es hier nicht", (await Fragen(vertrieb, Terminfrage, rahmen, "Früher?", Heute.AddDays(20), HttpStatusCode.BadRequest)).ToJsonString(), StringComparison.Ordinal);
        await Fragen(vertrieb, "auftrag.kunde.wunsch", rahmen, "Andere Verpackung?");

        var lager = await Fertigungsauftrag();
        Assert.DoesNotContain(Liste(await AmFa(av, lager), "typen"), t => T(t, "typ") == "fertigung.verzoegerung.melden");
        await Fragen(av, "fertigung.verzoegerung.melden", lager, "Später", Heute.AddDays(20), HttpStatusCode.BadRequest);
    }

    [DatenbankFact]
    public async Task Am_gelieferten_Auftrag_geht_keine_Rueckfrage_wieder_auf()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var kalkulator = await Als("demo.kalkulator");
        using var av = await Als("demo.av");
        var nummer = await Auftrag();
        var angebotstext = await Fertigungsauftrag();
        var tag = await Arbeitstag(20);
        await Zugesagt(vertrieb, av, nummer, tag);
        var offen = await Fragen(vertrieb, Terminfrage, nummer, "Noch früher?", tag);
        var unterwegs = await Fragen(vertrieb, Terminfrage, nummer, "Oder so?", tag);
        unterwegs = await Aktion(av, unterwegs, "antworten", Antwort(unterwegs, option: "zugesagt", datum: tag));
        await db.AusfuehrenAsync($$"""update "{p}auftrag".auftrag set status = 'Storniert' where nummer = '{{nummer}}'""");
        await ZustellenAsync();
        // Was entschieden, aber noch nicht zugestellt war, wird kein Vorschlag mehr; der vorhandene steht nicht mehr da.
        Assert.Equal(1, await db.ZaehleAsync($$"""select count(*) from "{p}auftrag".terminvorschlag v join "{p}auftrag".auftrag a on a.id = v.auftrag_id where a.nummer = '{{nummer}}'"""));
        Assert.Empty(Liste(await Get(av, $"{A}/{nummer}"), "terminvorschlaege"));

        var gezeigt = await Get(av, $"{R}/{T(offen, "id")}");
        Assert.False(B(gezeigt["darf"]!, "antworten"));
        Assert.Contains("storniert", T(await Aktion(av, offen, "antworten", Antwort(offen, option: "zugesagt", datum: tag), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Aktion(vertrieb, offen, "zurueckziehen", Antwort(offen));

        // Eine beantwortete Frage ohne Entscheidung ließe sich sonst mit einer Nachfrage wieder öffnen.
        using var werker = await Als("demo.werker");
        var r = await Fragen(werker, Werkstattfrage, angebotstext, "Aufspannung");
        r = await Aktion(av, r, "antworten", Antwort(r, "Schraubstock"));
        Assert.True(B((await Get(werker, $"{R}/{T(r, "id")}"))["darf"]!, "nachfragen"));
        var fa = await Get(av, $"{F}/{angebotstext}");
        await Post(av, $"{F}/{angebotstext}/abbrechen", new { version = I(fa, "version"), grund = "Kunde hat abgesagt" });
        await Aktion(werker, r, "nachfragen", Antwort(r, "Welcher?"), HttpStatusCode.Conflict);
        Assert.Equal("Beantwortet", T(await Get(av, $"{R}/{T(r, "id")}"), "status"));
    }

    // ---- Gleichzeitig und doppelt ----

    /// <summary>Ob nacheinander, weil die Bestätigung verloren ging, oder zweimal zugleich: Jede Aktion zählt einmal und meldet beide Male den Erfolg.</summary>
    [DatenbankTheory]
    [InlineData("uebernehmen", "Uebernommen")]
    [InlineData("nachfragen", "Nachgefragt")]
    [InlineData("antworten", "Beantwortet")]
    [InlineData("zurueckziehen", "Zurueckgezogen")]
    public async Task Jede_Aktion_laesst_sich_gefahrlos_wiederholen(string aktion, string art)
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var c = aktion == "zurueckziehen" ? vertrieb : av;
        var r = await Fragen(vertrieb, "auftrag.kunde.wunsch", await Auftrag(), "Andere Farbe?");
        var eingabe = Antwort(r, "Bitte genauer", aktion == "antworten" ? "geht" : null);
        var antworten = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Sende(c, r, aktion, eingabe)));
        Assert.All(antworten, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
        r = await Aktion(c, r, aktion, eingabe);
        Assert.Single(Liste(r, "verlauf"), b => T(b, "art") == art);
    }

    [DatenbankFact]
    public async Task Zwei_entscheiden_zugleich_oder_einer_zieht_zurueck_und_genau_eines_gilt()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        using var admin = await Als("demo.admin");
        for (var i = 0; i < 4; i++)
        {
            var r = await Fragen(vertrieb, "auftrag.kunde.wunsch", await Auftrag(), "Andere Farbe?");
            var antworten = await Task.WhenAll(Sende(av, r, "antworten", Antwort(r, option: "geht")),
                i % 2 == 0 ? Sende(admin, r, "antworten", Antwort(r, "Nein", "gehtnicht")) : Sende(vertrieb, r, "zurueckziehen", Antwort(r)));
            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], antworten.Select(a => a.StatusCode).Order());
            var verlauf = Liste(await Get(vertrieb, $"{R}/{T(r, "id")}"), "verlauf");
            Assert.Equal(2, verlauf.Count);
            Assert.Equal(0, await db.ZaehleAsync($$"""select count(*) from "{p}vorgang".aufgabe where rueckfrage_id = '{{T(r, "id")}}' and anlass not like '%/A' and status not in ('Erledigt', 'Zurueckgezogen')"""));
        }
    }

    /// <summary>Was ein Programm statt des Bildschirms schicken könnte, ist ein Eingabefehler und kein Serverfehler.</summary>
    /// <summary>Wer auf einen alten Stand antwortet, sieht erst den neuen: Inzwischen kann ein Kollege übernommen haben.</summary>
    [DatenbankFact]
    public async Task Antwort_auf_einen_alten_Stand_ist_ein_Konflikt()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var alt = await Fragen(vertrieb, "auftrag.kunde.wunsch", await Auftrag(), "Farbe?");
        var neu = await Aktion(av, alt, "uebernehmen", Antwort(alt));
        await Aktion(av, alt, "antworten", Antwort(alt, option: "geht"), HttpStatusCode.Conflict);
        Assert.Equal("Offen", T(await Get(av, $"{R}/{T(alt, "id")}"), "status"));
        await Aktion(av, neu, "antworten", Antwort(neu, option: "geht"));
    }

    [DatenbankFact]
    public async Task Unsinnige_Eingaben_sind_Eingabefehler()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var nummer = await Auftrag();
        foreach (var e in new object[]
        {
            new { eingabe = Guid.NewGuid(), typ = "auftrag.kunde.wunsch", schluessel = nummer, text = "x", belege = new object?[] { null } },
            new { eingabe = Guid.NewGuid(), typ = "auftrag.kunde.wunsch", schluessel = nummer, text = "a\0b" },
            new { eingabe = Guid.Empty, typ = "auftrag.kunde.wunsch", schluessel = nummer, text = "x" },
            new { eingabe = Guid.NewGuid(), typ = Terminfrage, schluessel = nummer, text = "x", datum = "9999-12-31" },
        })
        {
            await Post(vertrieb, R, e, HttpStatusCode.BadRequest);
        }
        var r = await Fragen(vertrieb, "auftrag.kunde.wunsch", nummer, "Farbe?");
        await Aktion(av, r, "antworten", Antwort(r, "a\0b", "geht"), HttpStatusCode.BadRequest);
    }

    // ---- Werkstatt ----

    /// <summary>Gefragt hat die Frühschicht, gelesen wird die Antwort von der Spätschicht, auch wenn sich jeder selbst anmeldet. Für sie antworten oder zurückziehen kann die Spätschicht nicht.</summary>
    [DatenbankFact]
    public async Task Antwort_am_Geraet_sieht_auch_die_naechste_Schicht()
    {
        using var werker = await Als("demo.werker");
        using var av = await Als("demo.av");
        using var spaet = db.Factory.Als(Systemrollen.Werker);
        using var kalkulator = await Als("demo.kalkulator");
        var fa = await Fertigungsauftrag();
        var r = await Fragen(werker, Werkstattfrage, fa, "Maß fehlt");
        r = await Aktion(av, r, "antworten", Antwort(r, "12 mm"));
        var gesehen = Assert.Single(Liste(await AmFa(spaet, fa), "rueckfragen"));
        Assert.Equal(("12 mm", false), (T(gesehen, "antwort"), B(gesehen, "neu")));
        Assert.All(gesehen["darf"]!.AsObject(), x => Assert.False(x.Value!.GetValue<bool>()));
        // Die Antwort bleibt dem Fragenden neu, und wer nicht in der Werkstatt ist, sieht sie nicht.
        Assert.True(B(Liste(await AmFa(werker, fa), "rueckfragen").Single(), "neu"));
        Assert.Empty(Liste(await AmFa(kalkulator, fa), "rueckfragen"));
    }

    /// <summary>An der Frage hängt genau die Version, die der Fragende vor sich hatte: keine überholte, kein fremdes Dokument, und später bleibt sie dieselbe.</summary>
    [DatenbankFact]
    public async Task An_der_Frage_haengt_genau_die_gezeigte_Version_der_Zeichnung()
    {
        using var admin = db.Client();
        using var werker = await Als("demo.werker");
        async Task Ablegen(string inhalt) => await Lies(await admin.PostAsJsonAsync(U("/api/dms/dokumente"), new
        {
            modul = "material",
            objektart = "Artikelindex",
            schluessel = "50000002/A",
            dateiname = "Achse.pdf",
            art = "Zeichnung",
            grund = "Der Kunde schickt sie neu.",
            bloecke = new[] { Convert.ToBase64String(System.Text.Encoding.Latin1.GetBytes("%PDF-1.4\n" + inhalt)) },
        }), inhalt == "eins" ? HttpStatusCode.Created : HttpStatusCode.OK);
        await Ablegen("eins");
        var fa = T(await Post(admin, F, new { art = "Lager", artikel = "50000002", menge = 5 }, HttpStatusCode.Created), "nummer")!;
        var alt = Assert.Single(Liste(await AmFa(werker, fa), "belege"));
        await Ablegen("zwei");
        var neu = Assert.Single(Liste(await AmFa(werker, fa), "belege"));
        Assert.Equal((T(alt, "dokument"), 1, 2), (T(neu, "dokument"), I(alt, "version"), I(neu, "version")));

        object Frage(params object[] belege) => new { eingabe = Guid.NewGuid(), typ = Werkstattfrage, schluessel = fa, text = "Maß fehlt", belege };
        await Post(werker, R, Frage(new { dokument = T(alt, "dokument"), version = 1 }), HttpStatusCode.BadRequest);
        await Post(werker, R, Frage(new { dokument = Guid.NewGuid(), version = 2 }), HttpStatusCode.BadRequest);
        var r = await Post(werker, R, Frage(new { dokument = T(neu, "dokument"), version = 2 }));
        await Ablegen("drei");
        Assert.Equal(2, I(Assert.Single(Liste(await Get(werker, $"{R}/{T(r, "id")}"), "belege")), "version"));
    }

    /// <summary>Im Büro sehen nur Beteiligte eine Frage, auch in der eigenen Rolle; die Ausnahme für die nächste Schicht gilt dort nicht.</summary>
    [DatenbankFact]
    public async Task Im_Buero_sieht_ein_Kollege_derselben_Rolle_die_Frage_nicht()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var kollege = db.Factory.Als(Systemrollen.Vertrieb);
        var nummer = await Auftrag();
        var r = await Fragen(vertrieb, "auftrag.kunde.wunsch", nummer, "Andere Farbe?");
        Assert.Single(Liste(await AmAuftrag(vertrieb, nummer), "rueckfragen"));
        Assert.Empty(Liste(await AmAuftrag(kollege, nummer), "rueckfragen"));
        await Get(kollege, $"{R}/{T(r, "id")}", HttpStatusCode.NotFound);
    }

    [DatenbankFact]
    public async Task Fragt_der_Meister_selbst_bekommt_er_keine_Aufgabe_zur_Kenntnis()
    {
        using var meister = await Als("demo.meister");
        var r = await Fragen(meister, Werkstattfrage, await Fertigungsauftrag(), "Aufspannung");
        Assert.Empty(await Aufgaben(meister, "Gruppe", T(r, "id")!));
    }

    /// <summary>Ist die Frage beantwortet, muss der Meister sie nicht mehr zur Kenntnis nehmen.</summary>
    [DatenbankFact]
    public async Task Antwort_beendet_auch_die_Aufgabe_zur_Kenntnis()
    {
        using var werker = await Als("demo.werker");
        using var av = await Als("demo.av");
        var r = await Fragen(werker, Werkstattfrage, await Fertigungsauftrag(), "Aufspannung");
        var offen = $$"""select count(*) from "{p}vorgang".aufgabe where rueckfrage_id = '{{T(r, "id")}}' and status <> 'Erledigt'""";
        Assert.Equal(2, await db.ZaehleAsync(offen));
        await Aktion(av, r, "antworten", Antwort(r, "Im Schraubstock"));
        Assert.Equal(0, await db.ZaehleAsync(offen));
    }

    // ---- Vertretung ----

    /// <summary>Vertreten sich zwei gegenseitig oder drei im Kreis, sieht jeder genau das des einen, den er vertritt. Ein zweiter Klick auf „Entfernen“ zur selben Zeit ist kein Fehler.</summary>
    [DatenbankFact]
    public async Task Vertretung_im_Kreis_reicht_nur_eine_Person_weit()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var kalkulator = await Als("demo.kalkulator");
        using var leitung = await Als("demo.vertriebsleitung");
        using var av = await Als("demo.av");
        var personen = Liste(await Get(vertrieb, V + "/vertretungen"), "personen").ToDictionary(p => T(p, "name")!, p => T(p, "id"));
        var ids = new List<(HttpClient Wer, string Id)>();
        foreach (var (wer, vertreter) in new[] { (vertrieb, "Demo Kalkulator"), (kalkulator, "Demo Vertriebsleitung"), (leitung, "Demo Vertrieb") })
        {
            // Über den Jahreswechsel, egal wann der Test läuft.
            var blatt = await Post(wer, V + "/vertretungen", new { von = Tag(Heute), bis = Tag(Heute.AddDays(360)), vertreter = personen[vertreter] });
            ids.Add((wer, T(Liste(blatt, "vertretungen").Single(v => B(v, "aenderbar")), "id")!));
        }
        var r = await Fragen(vertrieb, "auftrag.kunde.wunsch", await Auftrag(), "Andere Farbe?");
        r = await Aktion(av, r, "antworten", Antwort(r, option: "geht"));
        Assert.Single(await Aufgaben(vertrieb, "Meine", T(r, "id")!));
        Assert.Single(await Aufgaben(kalkulator, "Meine", T(r, "id")!));
        Assert.Empty(await Aufgaben(leitung, "Meine", T(r, "id")!));
        await Get(leitung, $"{R}/{T(r, "id")}", HttpStatusCode.NotFound);
        foreach (var (wer, id) in ids)
        {
            var geloescht = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => wer.DeleteAsync(U($"{V}/vertretungen/{id}"))));
            Assert.All(geloescht, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
        }
        Assert.Empty(await Aufgaben(kalkulator, "Meine", T(r, "id")!));
    }

    // ---- Aufwand ----

    /// <summary>Zeichen für eine ganze Listenseite und ein Objekt mit vielen Rückfragen kosten gleich viele Abfragen wie für eines.</summary>
    [DatenbankFact]
    public async Task Viele_Rueckfragen_kosten_nicht_mehr_Abfragen()
    {
        using var werker = await Als("demo.werker");
        using var av = await Als("demo.av");
        var fas = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            fas.Add(await Fertigungsauftrag());
        }
        await Fragen(werker, Werkstattfrage, fas[0], "Frage");
        for (var i = 0; i < 12; i++)
        {
            await Fragen(werker, Werkstattfrage, fas[1], $"Frage {i}");
            await Fragen(werker, Werkstattfrage, fas[2 + (i % 4)], $"Frage {i}");
        }
        Task<int> Zaehle(string pfad) => Abfragemesser.ZaehlenAsync(db, av, c => Get(c, pfad));
        string Offen(IEnumerable<string> nummern) => $"{R}/offen?modul=fertigung&objektart=Fertigungsauftrag&{string.Join('&', nummern.Select(n => $"schluessel={n}"))}";
        await Zaehle(Blattpfad("fertigung", "Fertigungsauftrag", fas[0]));
        Assert.Equal(await Zaehle(Blattpfad("fertigung", "Fertigungsauftrag", fas[0])), await Zaehle(Blattpfad("fertigung", "Fertigungsauftrag", fas[1])));
        Assert.Equal(await Zaehle(Offen([fas[0]])), await Zaehle(Offen(fas)));
        Assert.Equal(6, (await Get(av, Offen(fas))).AsArray().Count);
    }

    // ---- Update ----

    /// <summary>Aufgaben, Aufträge und Vorschläge von früher überstehen das Update; danach lässt sich an ihnen fragen.</summary>
    [DatenbankFact]
    public async Task Migration_behaelt_Aufgaben_Auftraege_und_Vorschlaege()
    {
        var q = db.Praefix + "m4_";
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Administrator);
        var partner = await Post(c, "/api/partner", new { name = "Muster Bestand GmbH", strasse = "Weg 3", ort = "00003 Musterdorf", trotzdem = true }, HttpStatusCode.Created);
        var a = await Post(c, A, new
        {
            art = "Auftrag",
            partner = T(partner, "nummer"),
            bestellnummer = "ALT-1",
            positionen = new[] { new { art = "Frei", bezeichnung = "Distanzring", menge = 5, einheit = "STK", vonHand = true, preis = 1m, preisgrund = "Telefonisch", lieferzeitAt = 10 } },
        }, HttpStatusCode.Created);
        var nummer = T(a, "nummer");
        await host.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);
        var aufgaben = $"select count(*) from \"{q}vorgang\".aufgabe where objektschluessel = '{nummer}'";
        var vorher = await db.ZaehleAsync(aufgaben);
        Assert.True(vorher > 0);

        async Task Wandern(string modul, string kontext, string ziel, string? dazwischen = null)
        {
            var typ = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == modul).GetTypes().Single(t => t.Name == kontext);
            await using var scope = Systemkontext.Beginnen(host.Services, "900", "Test");
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync(ziel);
            if (dazwischen is not null)
            {
                await db.AusfuehrenAsync(dazwischen);
            }
            await wanderer.MigrateAsync();
        }
        await Wandern("TwErp.Vorgang", "VorgangDbContext", "20261228132234_BedarfUndTitel");
        await Wandern("TwErp.Auftrag", "AuftragDbContext", "20261231231316_Rahmen");
        await Wandern("TwErp.Auftrag", "AuftragDbContext", "20270101030325_Terminvorschlaege", $"""
            insert into "{q}auftrag".terminvorschlag (id, mandant_nummer, auftrag_id, rueckfrage, termin, von, am, stand, version)
            select gen_random_uuid(), '900', id, 'RF-2027-0001', '2027-03-10', 'Arbeitsvorbereitung', now(), 'Offen', 1 from "{q}auftrag".auftrag where nummer = '{nummer}'
            """);

        Assert.Equal(vorher, await db.ZaehleAsync(aufgaben + " and rueckfrage_id is null and not persoenlich"));
        var alt = Assert.Single(Liste(await Get(c, $"{A}/{nummer}"), "terminvorschlaege"));
        Assert.Equal(("RF-2027-0001", false), (T(alt, "rueckfrage"), B(alt, "gegenvorschlag")));
        Assert.Equal("Offen", T(await Fragen(c, "auftrag.kunde.wunsch", nummer!, "Andere Verpackung?"), "status"));
    }
}
