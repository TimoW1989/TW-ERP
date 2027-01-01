using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;
using TwErp.Vorgang;

namespace TwErp.Datenbank.Tests;

/// <summary>Abnahme der Qualität: Storno, mehrere Befunde auf dieselbe Charge, verspätete Ereignisse, abgebrochene Buchungen und unsinnige Eingaben.</summary>
public sealed partial class QualitaetDatenbankTests
{
    private const string Ausschussereignis = "art = 'fertigung.ausschuss.gemeldet' and zugestellt_am is null";

    private async Task<JsonNode> Melden(JsonNode a, string art, string grund)
    {
        using var werker = db.Factory.Als(Systemrollen.Werker);
        a = await Auftrag(T(a, "nummer")!);
        await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a), "id"), stand = I(Gang(a), "version"), art, grund });
        await ZustellenAsync();
        return await Auftrag(T(a, "nummer")!);
    }

    /// <summary>Nimmt die letzte Meldung am Auftrag zurück; zugestellt ist das Ereignis danach noch nicht.</summary>
    private async Task Storno(JsonNode a)
    {
        using var meister = Meister();
        var letzte = (await Get(meister, $"{A}/{T(a, "nummer")}/meldungen")).AsArray().Select(m => m!).First(m => T(m, "art") != "Storno");
        await Post(meister, $"{F}/rueckmeldungen/{T(letzte, "id")}/storno", new { schluessel = Guid.NewGuid(), grund = "Vertippt" });
    }

    private Task Aufhalten() => db.AusfuehrenAsync($"update \"{{p}}fertigung\".ausgang set naechster_versuch = now() + interval '1 hour', versuche = 1 where {Ausschussereignis}");

    /// <summary>Alles Zurückgestellte ist fällig, der Reihe nach, bis nichts mehr aussteht.</summary>
    private async Task NachholenAsync()
    {
        for (var i = 0; i < 4; i++)
        {
            await db.AusfuehrenAsync("update \"{p}fertigung\".ausgang set naechster_versuch = now() - interval '1 minute' where zugestellt_am is null");
            await ZustellenAsync();
        }
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}fertigung\".ausgang where zugestellt_am is null"));
    }

    private static Task<JsonNode> Sperre(HttpClient c, JsonNode b, bool auftrag, bool charge, HttpStatusCode erwartet = HttpStatusCode.OK) =>
        Put(c, $"{B}/{T(b, "nummer")}/sperre", new { version = I(b, "version"), auftrag, charge }, erwartet);

    private static async Task<JsonNode> Neu(HttpClient c, JsonNode b) => await Get(c, $"{B}/{T(b, "nummer")}");

    private static string Freigabe(JsonNode b) => $"{B}/{T(b, "nummer")}/entscheide/{T(Liste(b, "entscheide")[^1], "id")}/freigabe";

    private async Task<(string Nummer, string Id)> Charge()
    {
        using var admin = db.Client();
        var c = await Post(admin, C, new { artikel = "50000001", artikelIndex = "A", stufe = "Fertigungslos", menge = 5m, einheit = "STK" }, HttpStatusCode.Created);
        return (T(c, "nummer")!, T(c, "id")!);
    }

    private static async Task<JsonNode> ChargenBefund(HttpClient c, string charge) =>
        await Get(c, $"{B}/{T(await Post(c, B, new { schluessel = Guid.NewGuid(), fehlerart = "MATERIAL", artikel = "50000001", index = "A", charge, menge = 5 }, HttpStatusCode.Created), "nummer")}");

    // ---- Storno ----

    /// <summary>Zwei Meldungen mit je 2 in Klärung; zur zweiten läuft ein Antrag. Mit ihrem Storno ist er hinfällig und bucht nicht die Stück des ersten Befunds gut.</summary>
    [DatenbankFact]
    public async Task Storno_nimmt_auch_den_offenen_Antrag_zurueck()
    {
        using var meister = Meister();
        using var pruefer = Pruefer();
        var a = await Melden(await Laufend(), "Teilmenge", Zeile("Gut", 2), Zeile("Klaerung", 2, "K_PRUEFEN"));
        a = await Melden(a, "Teilmenge", Zeile("Gut", 1), Zeile("Klaerung", 2, "K_PRUEFEN"));
        var befunde = await Befunde(a);
        Assert.Equal(2, befunde.Count);
        var b = await Entscheiden(meister, befunde[1], "Sonderfreigabe", 2, auflage: "Kratzer");
        Assert.Single(await Aufgaben(T(b, "nummer")!));
        await Storno(a);
        // Auch bevor das Ereignis da ist, trifft eine Freigabe nur die eigenen Stück oder gar keine.
        await ZustellenAsync();
        b = await Neu(meister, b);
        Assert.Equal(("Zurueckgenommen", "Zurueckgenommen"), (T(b, "status"), T(Liste(b, "entscheide")[0], "stand")));
        Assert.Empty(await Aufgaben(T(b, "nummer")!));
        await Post(pruefer, Freigabe(b), new { version = I(b, "version"), erteilt = true }, HttpStatusCode.Conflict);
        Assert.Equal((2, 0, 0, 2), Mengen(await Auftrag(T(a, "nummer")!)));
        Assert.Equal(("Offen", 2), (T(await Neu(meister, befunde[0]), "status"), I(await Neu(meister, befunde[0]), "offen")));
    }

    /// <summary>Der Störknopf war ein Versehen: Der Befund verschwindet, und der Auftrag steht nicht weiter.</summary>
    [DatenbankFact]
    public async Task Storno_der_Stoerung_loest_den_Halt()
    {
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Stoerung", "S_QUALITAET");
        var b = await Sperre(meister, Assert.Single(await Befunde(a)), auftrag: true, charge: false);
        Assert.Single(Liste(await Auftrag(T(a, "nummer")!), "halte"));
        await Storno(a);
        await ZustellenAsync();
        b = await Neu(meister, b);
        Assert.Equal(("Zurueckgenommen", false), (T(b, "status"), Ja(b, "auftragGesperrt")));
        Assert.Empty(Liste(await Auftrag(T(a, "nummer")!), "halte"));
    }

    /// <summary>Ein Entscheid in CO02 zurückgenommen: Die Stück sind wieder zu entscheiden, genau einmal.</summary>
    [DatenbankFact]
    public async Task Storno_eines_Entscheids_oeffnet_den_Befund_wieder()
    {
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 7), Zeile("Klaerung", 3, "K_PRUEFEN"));
        var b = await Entscheiden(meister, Assert.Single(await Befunde(a)), "Ausschuss", 3, "MASS");
        await ZustellenAsync();
        await Storno(a);
        await ZustellenAsync();
        b = await Neu(meister, b);
        Assert.Equal(("Offen", 3), (T(b, "status"), I(b, "offen")));
        Assert.Equal((7, 0, 0, 3), Mengen(await Auftrag(T(a, "nummer")!)));
        Assert.Single(await Aufgaben(T(b, "nummer")!));
        b = await Entscheiden(meister, b, "InOrdnung", 3);
        await ZustellenAsync();
        Assert.Equal((10, 0, 0, 0), Mengen(await Auftrag(T(a, "nummer")!)));
        Assert.Equal("Entschieden", T(await Neu(meister, b), "status"));
        Assert.Single(await Befunde(a));
    }

    // ---- Verspätete Ereignisse ----

    /// <summary>Die Zustellung der Meldung scheitert einmal, und das Storno überholt sie: Es bleibt kein Befund, über den niemand entscheiden könnte.</summary>
    [DatenbankFact]
    public async Task Storno_vor_der_Meldung_laesst_keinen_Geisterbefund()
    {
        var a = await Laufend();
        using (var werker = db.Factory.Als(Systemrollen.Werker))
        {
            await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a), "id"), stand = I(Gang(a), "version"), art = "Fertig", zeilen = new[] { Zeile("Gut", 8), Zeile("Klaerung", 2, "K_PRUEFEN") } });
        }
        await Aufhalten();
        await Storno(a);
        await ZustellenAsync();
        await NachholenAsync();
        Assert.Empty(await Befunde(a, "Offen"));
        Assert.Equal((0, 0, 0, 0), Mengen(await Auftrag(T(a, "nummer")!)));
    }

    /// <summary>Dasselbe mit einer Klärung in CO02.</summary>
    [DatenbankFact]
    public async Task Klaerung_vor_der_Meldung_laesst_keinen_Geisterbefund()
    {
        using var meister = Meister();
        var a = await Laufend();
        using (var werker = db.Factory.Als(Systemrollen.Werker))
        {
            await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a), "id"), stand = I(Gang(a), "version"), art = "Fertig", zeilen = new[] { Zeile("Gut", 8), Zeile("Klaerung", 2, "K_PRUEFEN") } });
        }
        await Aufhalten();
        a = await Auftrag(T(a, "nummer")!);
        await Post(meister, $"{F}/arbeitsgaenge/{T(Gang(a), "id")}/klaerung", new { schluessel = Guid.NewGuid(), stand = I(Gang(a), "version"), topf = "Gut", menge = 2 });
        await ZustellenAsync();
        await NachholenAsync();
        var b = Assert.Single(await Befunde(a));
        Assert.Equal(("Entschieden", "InOrdnung"), (T(b, "status"), T(Liste(b, "entscheide")[0], "art")));
    }

    /// <summary>Ein Entscheid ist gebucht und wieder zurückgenommen; kommt die Buchung erst danach an, gilt sie nicht wieder.</summary>
    [DatenbankFact]
    public async Task Verspaetete_Buchung_belebt_keinen_zurueckgenommenen_Entscheid()
    {
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 7), Zeile("Klaerung", 3, "K_PRUEFEN"));
        var b = await Entscheiden(meister, Assert.Single(await Befunde(a)), "InOrdnung", 3);
        await Aufhalten();
        await Storno(a);
        await ZustellenAsync();
        await NachholenAsync();
        b = await Neu(meister, b);
        Assert.Equal(("Offen", 3, "Zurueckgenommen"), (T(b, "status"), I(b, "offen"), T(Liste(b, "entscheide")[0], "stand")));
        Assert.Equal((7, 0, 0, 3), Mengen(await Auftrag(T(a, "nummer")!)));
    }

    // ---- Abgebrochene Buchungen ----

    /// <summary>Die Stück sind gebucht, die Bestätigung ging im Ausfall verloren: Ein zweiter Versuch mit anderer Zahl bucht nicht noch einmal, und am Befund steht, was gebucht ist.</summary>
    [DatenbankFact]
    public async Task Sperrmenge_nach_einem_Ausfall_bucht_nicht_doppelt()
    {
        using var meister = Meister();
        var a = await Melden(await Melden(await Laufend(), "Teilmenge", Zeile("Gut", 8)), "Stoerung", "S_QUALITAET");
        var b = Assert.Single(await Befunde(a));
        object Sperrmenge(int menge) => new { schluessel = Guid.NewGuid(), version = I(b, "version"), arbeitsgang = T(Gang(a), "id"), menge };
        b = await Post(meister, $"{B}/{T(b, "nummer")}/sperrmenge", Sperrmenge(3));
        await db.AusfuehrenAsync($"update \"{{p}}qualitaet\".befund set menge = null, klaerungsmeldung = null where nummer = '{T(b, "nummer")}'");
        b = await Neu(meister, b);
        await Post(meister, $"{B}/{T(b, "nummer")}/sperrmenge", Sperrmenge(2));
        await ZustellenAsync();
        Assert.Equal((5, 0, 0, 3), Mengen(await Auftrag(T(a, "nummer")!)));
        Assert.Equal(3, I(Assert.Single(await Befunde(a)), "offen"));
    }

    /// <summary>Lehnt die Fertigung die Buchung ab, steht der Antrag weiter da, auch wenn ihn mit „allein freigeben“ die antragstellende Person erteilt hat.</summary>
    [DatenbankFact]
    public async Task Abgelehnte_Buchung_laesst_den_Antrag_stehen()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 7), Zeile("Klaerung", 3, "K_PRUEFEN"));
        var b = await Entscheiden(qualitaet, Assert.Single(await Befunde(a)), "Sonderfreigabe", 3, auflage: "Kratzer innen");
        a = await Auftrag(T(a, "nummer")!);
        await Post(meister, $"{A}/{T(a, "nummer")}/halt", new { version = I(a, "version"), grund = "Zeichnung prüfen" });
        var e = await Get(qualitaet, $"{Q}/einstellung");
        e = await Put(qualitaet, $"{Q}/einstellung", new { version = I(e, "version"), alleinFreigeben = true, fristTage = 14, wirksamkeitTage = 30 });
        try
        {
            await Post(qualitaet, Freigabe(b), new { version = I(b, "version"), erteilt = true }, HttpStatusCode.Conflict);
            b = await Neu(qualitaet, b);
            var antrag = Assert.Single(Liste(b, "entscheide"));
            Assert.Equal(("Beantragt", "Kratzer innen", "test", null, false), (T(antrag, "stand"), T(antrag, "auflage"), T(antrag, "beantragtVon"), T(antrag, "entschiedenVon"), Ja(antrag, "allein")));
            Assert.Equal((7, 0, 0, 3), Mengen(await Auftrag(T(a, "nummer")!)));
        }
        finally
        {
            await Put(qualitaet, $"{Q}/einstellung", new { version = I(e, "version"), alleinFreigeben = false, fristTage = 14, wirksamkeitTage = 30 });
        }
    }

    // ---- Charge ----

    /// <summary>Zwei Befunde sperren dieselbe Charge: Frei ist sie erst, wenn beide sie freigeben, und die Sperre nennt den, der noch übrig ist.</summary>
    [DatenbankFact]
    public async Task Charge_bleibt_gesperrt_bis_der_letzte_Befund_sie_freigibt()
    {
        using var meister = Meister();
        using var admin = db.Client();
        var (charge, id) = await Charge();
        var erster = await Sperre(meister, await ChargenBefund(meister, charge), auftrag: false, charge: true);
        var zweiter = await Sperre(meister, await ChargenBefund(meister, charge), auftrag: false, charge: true);
        Assert.True(Ja(zweiter, "chargeGesperrt"));
        erster = await Sperre(meister, erster, auftrag: false, charge: false);
        Assert.False(Ja(erster, "chargeGesperrt"));
        var stand = await Get(admin, $"{C}/{id}");
        Assert.Equal("Gesperrt", T(stand, "status"));
        Assert.Contains(T(zweiter, "nummer")!, T(stand, "sperrgrund"), StringComparison.Ordinal);
        await Sperre(meister, zweiter, auftrag: false, charge: false);
        Assert.Equal("Frei", T(await Get(admin, $"{C}/{id}"), "status"));
    }

    /// <summary>Einer gibt frei, während der andere sperrt: Am Ende sagen Charge und Befunde dasselbe.</summary>
    [DatenbankFact]
    public async Task Gleichzeitig_sperren_und_freigeben_endet_einig()
    {
        using var meister = Meister();
        using var admin = db.Client();
        var (charge, id) = await Charge();
        var a = await ChargenBefund(meister, charge);
        var b = await ChargenBefund(meister, charge);
        for (var i = 0; i < 12; i++)
        {
            var (neuA, neuB) = (i % 2 == 0, i % 3 == 0);
            await Task.WhenAll(
                meister.PutAsJsonAsync(U($"{B}/{T(a, "nummer")}/sperre"), new { version = I(a, "version"), auftrag = false, charge = neuA }),
                meister.PutAsJsonAsync(U($"{B}/{T(b, "nummer")}/sperre"), new { version = I(b, "version"), auftrag = false, charge = neuB }));
            (a, b) = (await Neu(meister, a), await Neu(meister, b));
            Assert.Equal((neuA, neuB), (Ja(a, "chargeGesperrt"), Ja(b, "chargeGesperrt")));
            Assert.Equal(neuA || neuB ? "Gesperrt" : "Frei", T(await Get(admin, $"{C}/{id}"), "status"));
        }
    }

    /// <summary>Was ein Befund gesperrt hat, gibt MSC2 nicht frei, weder direkt noch über einen anderen Grund; die übrigen Angaben bleiben änderbar.</summary>
    [DatenbankFact]
    public async Task Sperre_aus_dem_Befund_laesst_sich_in_der_Charge_nicht_loesen()
    {
        using var meister = Meister();
        using var admin = db.Client();
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var (charge, id) = await Charge();
        var b = await Sperre(meister, await ChargenBefund(meister, charge), auftrag: false, charge: true);
        async Task<JsonObject> Eingabe()
        {
            var c = (await Get(admin, $"{C}/{id}")).AsObject();
            (c["rezyklatAnteilProzent"], c["masseKg"]) = (null, null);
            return c;
        }
        foreach (var (status, grund) in new (string?, string?)[] { ("Frei", null), (null, null), ("Gesperrt", "Nass geworden") })
        {
            var c = await Eingabe();
            (c["status"], c["sperrgrund"]) = (status, grund);
            Assert.Contains(T(b, "nummer")!, (await Put(av, $"{C}/{id}", c, HttpStatusCode.Conflict)).ToJsonString(), StringComparison.Ordinal);
        }
        var text = await Eingabe();
        text["schmelze"] = "S-4711";
        await Put(av, $"{C}/{id}", text);
        Assert.Equal(("Gesperrt", "S-4711"), (T(await Eingabe(), "status"), T(await Eingabe(), "schmelze")));
        await Sperre(meister, await Neu(meister, b), auftrag: false, charge: false);
        Assert.Equal("Frei", T(await Eingabe(), "status"));
    }

    // ---- Auftrag abgebrochen ----

    /// <summary>Der Auftrag wird abgebrochen, während noch Stück in Klärung liegen: Der Entscheid geht trotzdem, als Vermerk, und der Halt am Befund endet.</summary>
    [DatenbankFact]
    public async Task Abgebrochener_Auftrag_der_Befund_laesst_sich_noch_entscheiden()
    {
        using var meister = Meister();
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 8), Zeile("Klaerung", 2, "K_PRUEFEN"));
        var b = await Sperre(meister, Assert.Single(await Befunde(a)), auftrag: true, charge: false);
        a = await Auftrag(T(a, "nummer")!);
        await Post(av, $"{A}/{T(a, "nummer")}/abbrechen", new { version = I(a, "version"), grund = "Kunde hat storniert" });
        await ZustellenAsync();
        b = await Entscheiden(meister, await Neu(meister, b), "Ausschuss", 2, "MASS");
        Assert.Equal(("Entschieden", true, false), (T(b, "status"), Ja(Liste(b, "entscheide")[0], "ohneBuchung"), Ja(b, "auftragGesperrt")));
        Assert.Equal((8, 0, 0, 2), Mengen(await Auftrag(T(a, "nummer")!)));
    }

    // ---- Reklamation ----

    /// <summary>Mit der Reklamation war auch der Befund erledigt; geht sie wieder auf, lässt er sich wieder entscheiden.</summary>
    [DatenbankFact]
    public async Task Wieder_geoeffnete_Reklamation_oeffnet_ihren_Befund()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        var nummer = T(await Post(qualitaet, B, Beanstandung("100001"), HttpStatusCode.Created), "nummer");
        var r = await Get(qualitaet, $"{R}/{nummer}");
        r = await Post(qualitaet, $"{R}/{nummer}/abschluss", new { version = I(r, "version"), berechtigt = false, abschluss = "Maß liegt in der Toleranz" });
        var b = await Get(qualitaet, $"{B}/{T(Liste(r, "befunde")[0], "nummer")}");
        Assert.Equal("Entschieden", T(b, "status"));
        await Entscheiden(qualitaet, b, "InOrdnung", 4, erwartet: HttpStatusCode.Conflict);
        r = await Post(qualitaet, $"{R}/{nummer}/oeffnen", new { version = I(r, "version") });
        Assert.Equal(("Offen", null), (T(r, "status"), T(r, "berechtigt")));
        b = await Neu(qualitaet, b);
        Assert.Equal(("Offen", 4), (T(b, "status"), I(b, "offen")));
        await Entscheiden(qualitaet, b, "InOrdnung", 4);
    }

    /// <summary>Zu einer vorhandenen Reklamation zugeordnet und wegen eines Netzabbruchs noch einmal gesendet: beide Male dieselbe Antwort.</summary>
    [DatenbankFact]
    public async Task Doppelt_zugeordnet_ist_einmal_zugeordnet()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        var nummer = T(await Post(qualitaet, B, Beanstandung("100001"), HttpStatusCode.Created), "nummer");
        var b = Assert.Single(await Befunde(await Melden(await Laufend(), "Fertig", Zeile("Gut", 9), Zeile("Ausschuss", 1, "MASS"))));
        var eingabe = new { schluessel = Guid.NewGuid(), version = I(b, "version"), nummer };
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(nummer, T(await Post(qualitaet, $"{B}/{T(b, "nummer")}/reklamation", eingabe, HttpStatusCode.Created), "nummer"));
        }
        Assert.Equal(2, Liste(await Get(qualitaet, $"{R}/{nummer}"), "befunde").Count);
    }

    /// <summary>Ein Schlüssel gilt für eine Eingabe an einem Befund; an einem anderen ist er ein Fehler und kein stiller Erfolg.</summary>
    [DatenbankFact]
    public async Task Schluessel_eines_anderen_Befunds_wird_abgelehnt()
    {
        using var meister = Meister();
        async Task<JsonNode> Fund() => await Get(meister, $"{B}/{T(await Post(meister, B, new { schluessel = Guid.NewGuid(), fehlerart = "MASS", menge = 2 }, HttpStatusCode.Created), "nummer")}");
        var (erster, zweiter, schluessel) = (await Fund(), await Fund(), Guid.NewGuid());
        await Post(meister, $"{B}/{T(erster, "nummer")}/entscheide", Entscheid(erster, "InOrdnung", 2, schluessel: schluessel));
        await Post(meister, $"{B}/{T(zweiter, "nummer")}/entscheide", Entscheid(zweiter, "InOrdnung", 2, schluessel: schluessel), HttpStatusCode.BadRequest);
        Assert.Equal("Offen", T(await Neu(meister, zweiter), "status"));
    }

    private async Task<List<string>> Fehlmengenaufgaben(JsonNode a)
    {
        await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);
        using var admin = db.Client();
        return [.. Liste(await Get(admin, $"/api/vorgang/aufgaben?sicht=Alle&nummern={T(a, "nummer")}"), "zeilen").Where(z => T(z, "typ") == "fertigung.fehlmenge.offen").Select(z => T(z, "text")!)];
    }

    /// <summary>10 bestellt, 7 gut, 3 in Klärung. Die Fehlmenge folgt dem Entscheid am Befund: 1 in Ordnung → 2 fehlen; 2 Ausschuss → es bleiben 2; zurückgenommen und doch in Ordnung → nichts fehlt.</summary>
    [DatenbankFact]
    public async Task Fehlmenge_folgt_den_Entscheiden_am_Befund()
    {
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 7), Zeile("Klaerung", 3, "K_PRUEFEN"));
        Assert.StartsWith("3 von 10 Stück fehlen, noch in Nacharbeit oder Klärung: 3.", Assert.Single(await Fehlmengenaufgaben(a)), StringComparison.Ordinal);
        var b = await Entscheiden(meister, Assert.Single(await Befunde(a)), "InOrdnung", 1);
        Assert.StartsWith("2 von 10 Stück fehlen, noch in Nacharbeit oder Klärung: 2.", Assert.Single(await Fehlmengenaufgaben(a)), StringComparison.Ordinal);
        b = await Entscheiden(meister, b, "Ausschuss", 2, "MASS");
        await ZustellenAsync();
        Assert.StartsWith("2 von 10 Stück fehlen. ", Assert.Single(await Fehlmengenaufgaben(a)), StringComparison.Ordinal);
        await Storno(a);
        await ZustellenAsync();
        await Entscheiden(meister, await Neu(meister, b), "InOrdnung", 2);
        Assert.Empty(await Fehlmengenaufgaben(a));
        Assert.Equal((10, 0, 0, 0), Mengen(await Auftrag(T(a, "nummer")!)));
    }

    /// <summary>10 bestellt, 10 gut und 2 mehr in Klärung: Nichts fehlt. Sind auch die 2 in Ordnung, sind es 12 gute, und keine Aufgabe entsteht.</summary>
    [DatenbankFact]
    public async Task Mehrmenge_in_Klaerung_zaehlt_nach_dem_Entscheid_genau_einmal()
    {
        using var meister = Meister();
        using var werker = db.Factory.Als(Systemrollen.Werker);
        var a = await Laufend();
        await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a), "id"), stand = I(Gang(a), "version"), art = "Fertig", mehrgrund = "Stange ausgenutzt", zeilen = new[] { Zeile("Gut", 10), Zeile("Klaerung", 2, "K_PRUEFEN") } });
        await ZustellenAsync();
        Assert.Empty(await Fehlmengenaufgaben(a));
        await Entscheiden(meister, Assert.Single(await Befunde(a)), "InOrdnung", 2);
        await ZustellenAsync();
        Assert.Empty(await Fehlmengenaufgaben(a));
        Assert.Equal((12, 0, 0, 0), Mengen(await Auftrag(T(a, "nummer")!)));
        Assert.Equal("Entschieden", T(Assert.Single(await Befunde(a)), "status"));
    }

    /// <summary>Zwei Befunde am selben Arbeitsgang: Keiner entscheidet über Stück des anderen, obwohl die Fertigung nur eine Summe führt.</summary>
    [DatenbankFact]
    public async Task Ein_Befund_entscheidet_nicht_ueber_Stueck_des_anderen()
    {
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Teilmenge", Zeile("Klaerung", 4, "K_PRUEFEN"));
        a = await Melden(a, "Teilmenge", Zeile("Klaerung", 5, "K_KUNDE"));
        var b = (await Befunde(a)).Single(x => I(x, "menge") == 4);
        b = await Entscheiden(meister, b, "Ausschuss", 3, "MASS");
        await Post(meister, $"{B}/{T(b, "nummer")}/entscheide", Entscheid(b, "InOrdnung", 2), HttpStatusCode.BadRequest);
        b = await Entscheiden(meister, b, "InOrdnung", 1);
        Assert.Equal((1, 3, 0, 5), Mengen(await Auftrag(T(a, "nummer")!)));
        Assert.Equal(5, I((await Befunde(a)).Single(x => T(x, "nummer") != T(b, "nummer")), "offen"));
    }

    /// <summary>Zweimal nacheinander in CO02 geklärt: Was am ersten Befund schon entschieden ist, zählt beim zweiten Mal nicht noch einmal.</summary>
    [DatenbankFact]
    public async Task Klaerung_am_Auftrag_verteilt_sich_der_Reihe_nach_auf_zwei_Befunde()
    {
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Teilmenge", Zeile("Klaerung", 4, "K_PRUEFEN"));
        a = await Melden(a, "Teilmenge", Zeile("Klaerung", 5, "K_PRUEFEN"));
        for (var i = 0; i < 2; i++)
        {
            a = await Auftrag(T(a, "nummer")!);
            await Post(meister, $"{F}/arbeitsgaenge/{T(Gang(a), "id")}/klaerung", new { schluessel = Guid.NewGuid(), stand = I(Gang(a), "version"), topf = "Gut", menge = 3 });
            await ZustellenAsync();
        }
        var befunde = await Befunde(a);
        Assert.Equal((0, 3), (I(befunde.Single(b => I(b, "menge") == 4), "offen"), I(befunde.Single(b => I(b, "menge") == 5), "offen")));
        Assert.Equal((6, 0, 0, 3), Mengen(await Auftrag(T(a, "nummer")!)));
    }

    /// <summary>Solange ein Befund den Auftrag anhält, schließt die Reklamation nicht, auch wenn er keine Stück hat.</summary>
    [DatenbankFact]
    public async Task Reklamation_schliesst_nicht_solange_der_Auftrag_steht()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        var b = await Sperre(qualitaet, Assert.Single(await Befunde(await Melden(await Laufend(), "Stoerung", "S_QUALITAET"))), auftrag: true, charge: false);
        var nummer = T(await Post(qualitaet, $"{B}/{T(b, "nummer")}/reklamation", new { schluessel = Guid.NewGuid(), version = I(b, "version"), richtung = "Intern" }, HttpStatusCode.Created), "nummer");
        async Task<JsonNode> Abschliessen(HttpStatusCode erwartet) =>
            await Post(qualitaet, $"{R}/{nummer}/abschluss", new { version = I(await Get(qualitaet, $"{R}/{nummer}"), "version"), berechtigt = false, abschluss = "Nichts gefunden" }, erwartet);
        Assert.Contains(T(b, "nummer")!, T(await Abschliessen(HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Sperre(qualitaet, await Neu(qualitaet, b), auftrag: false, charge: false);
        await Abschliessen(HttpStatusCode.OK);
    }

    /// <summary>An eine abgeschlossene Reklamation kommt kein Befund mehr, auch nicht, wenn sie gerade in diesem Augenblick schließt.</summary>
    [DatenbankFact]
    public async Task Abgeschlossene_Reklamation_nimmt_keinen_Befund_mehr()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        var nummer = T(await Post(qualitaet, B, Beanstandung("100001"), HttpStatusCode.Created), "nummer");
        var b = await Get(qualitaet, $"{B}/{T(await Post(qualitaet, B, new { schluessel = Guid.NewGuid(), fehlerart = "MASS", menge = 1 }, HttpStatusCode.Created), "nummer")}");
        Task<HttpResponseMessage> Zuordnen() => qualitaet.PostAsJsonAsync(U($"{B}/{T(b, "nummer")}/reklamation"), new { schluessel = Guid.NewGuid(), version = I(b, "version"), nummer });

        await using var verbindung = new Npgsql.NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        await using var schliessen = await verbindung.BeginTransactionAsync();
        await using (var befehl = new Npgsql.NpgsqlCommand($"update \"{db.Praefix}qualitaet\".reklamation set status = 'Abgeschlossen' where nummer = '{nummer}' and mandant_nummer = '900'", verbindung, schliessen))
        {
            Assert.Equal(1, await befehl.ExecuteNonQueryAsync());
        }
        // Die Zuordnung sieht die Reklamation noch offen und wartet dann auf den Abschluss.
        var zuordnen = Zuordnen();
        var wartet = 0L;
        for (var i = 0; i < 300 && wartet == 0 && !zuordnen.IsCompleted; i++)
        {
            await Task.Delay(100);
            wartet = await db.ZaehleAsync("select count(*) from pg_stat_activity where wait_event_type = 'Lock' and query like '%{p}qualitaet%reklamation%'");
        }
        Assert.Equal(1, wartet);
        await schliessen.CommitAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await zuordnen).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Zuordnen()).StatusCode);
        Assert.Null(T(await Neu(qualitaet, b), "reklamation"));
    }

    /// <summary>Heute antworten ist erlaubt, gestern nicht.</summary>
    [DatenbankFact]
    public async Task Frist_einer_Reklamation_reicht_von_heute_an()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        var pfad = $"{R}/{T(await Post(qualitaet, B, Beanstandung("100001"), HttpStatusCode.Created), "nummer")}";
        var version = I(await Get(qualitaet, pfad), "version");
        await Put(qualitaet, pfad, new { version, fremdreferenz = "REK 7", frist = Tag(Heute.AddDays(-1)) }, HttpStatusCode.BadRequest);
        Assert.Equal(Tag(Heute), T(await Put(qualitaet, pfad, new { version, fremdreferenz = "REK 7", frist = Tag(Heute) }), "frist"));
    }

    // ---- Fehlerkatalog ----

    /// <summary>Beim Update stehen in der Fertigung schon Gründe aus OCO1, auch gesperrte und umbenannte: Sie gelten weiter und lassen sich im Katalog ändern.</summary>
    [DatenbankFact]
    public async Task Gruende_aus_der_Zeit_vor_dem_Katalog_gelten_weiter()
    {
        foreach (var (schluessel, art, bezeichnung, gesperrt) in new[] { ("EIGEN_RISS", "Ausschuss", "Riss am Rand", false), ("EIGEN_ALT", "Ausschuss", "Früherer Grund", true), ("K_PRUEFEN", "Klaerung", "Messraum fragen", false) })
        {
            await db.AusfuehrenAsync($"insert into \"{{p}}fertigung\".grund (id, mandant_nummer, schluessel, art, bezeichnung, gesperrt, version) values (gen_random_uuid(), '900', '{schluessel}', '{art}', '{bezeichnung}', {(gesperrt ? "true" : "false")}, 1)");
        }
        try
        {
            using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
            using var werker = db.Factory.Als(Systemrollen.Werker);
            var wahl = (await Get(werker, $"{F}/gruende")).AsArray().ToDictionary(g => T(g, "schluessel")!, g => g!);
            Assert.Equal("Riss am Rand", T(wahl["EIGEN_RISS"], "bezeichnung"));
            Assert.Equal("Messraum fragen", T(wahl["K_PRUEFEN"], "bezeichnung"));
            Assert.True(Ja(wahl["EIGEN_ALT"], "gesperrt"));
            Assert.DoesNotContain((await Get(werker, $"{Q}/fehlerwahl")).AsArray(), g => T(g, "schluessel") == "EIGEN_ALT");
            var a = await Melden(await Laufend(), "Teilmenge", Zeile("Gut", 1), Zeile("Ausschuss", 1, "EIGEN_RISS"));
            Assert.Equal("Riss am Rand", T(Assert.Single(await Befunde(a)), "fehler"));

            // Umbenennen legt eine eigene Zeile an; die alte geht nicht mehr vor.
            await Put(qualitaet, $"{Q}/fehlerarten/EIGEN_RISS", new { version = 0, art = "Ausschuss", bezeichnung = "Riss", gesperrt = false, mitBefund = true });
            Assert.Equal("Riss", T(Assert.Single(await Befunde(a)), "fehler"));
        }
        finally
        {
            await db.AusfuehrenAsync("delete from \"{p}fertigung\".grund where schluessel in ('EIGEN_RISS', 'EIGEN_ALT', 'K_PRUEFEN'); delete from \"{p}qualitaet\".fehlerart where schluessel = 'EIGEN_RISS'");
        }
    }

    // ---- Rechte ----

    /// <summary>Wer den Partner nicht sieht, erfährt ihn auch nicht aus der Reihenfolge.</summary>
    [DatenbankFact]
    public async Task Ohne_Partnerrecht_sortiert_die_Liste_nicht_nach_Partner()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var meister = Meister();
        await Get(vertrieb, $"{R}?sortierung=partnername");
        await Get(meister, $"{R}?sortierung=-partnername", HttpStatusCode.Forbidden);
        await Get(meister, $"{R}?sortierung=frist");
    }

    /// <summary>Auch Befehlsfeld und Dateien verraten den Partner nicht, und wer Befunde nur melden darf, findet im Befehlsfeld keine.</summary>
    [DatenbankFact]
    public async Task Befehlsfeld_und_Dateien_verraten_nichts()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var meister = Meister();
        using var werker = db.Factory.Als(Systemrollen.Werker);
        var nummer = T(await Post(vertrieb, B, Beanstandung("100001"), HttpStatusCode.Created), "nummer")!;
        var r = await Get(vertrieb, $"{R}/{nummer}");
        await Put(vertrieb, $"{R}/{nummer}", new { version = I(r, "version"), fremdreferenz = "VERTRAULICH-55", frist = T(r, "frist") });
        var qb = T(Liste(r, "befunde")[0], "nummer")!;
        async Task<string> Feld(HttpClient c, string text) => (await Get(c, $"/api/system/nummern?nummer={text}")).ToJsonString();
        Assert.Contains(nummer, await Feld(vertrieb, "VERTRAULICH-55"), StringComparison.Ordinal);
        Assert.Equal("[]", await Feld(meister, "VERTRAULICH-55"));
        Assert.Contains(qb, await Feld(meister, qb), StringComparison.Ordinal);
        // Erst die genaue Nummer, dann ein Teil davon: zwei verschiedene Abfragen.
        Assert.Equal(("[]", "[]"), (await Feld(werker, qb), await Feld(werker, qb[..^1])));
        Assert.NotEqual("[]", await Feld(meister, qb[..^1]));
        Assert.Equal("[]", await Feld(meister, "a%00bc"));

        string Dateien(string art, string schluessel) => $"/api/dms/dokumente?modul=qualitaet&objektart={art}&schluessel={schluessel}";
        await Get(vertrieb, Dateien("Reklamation", nummer));
        await Get(meister, Dateien("Reklamation", nummer), HttpStatusCode.NotFound);
        await Get(meister, Dateien("Befund", qb));
    }

    // ---- Eingaben ----

    [DatenbankFact]
    public async Task Unsinnige_Eingaben_ergeben_nie_einen_Serverfehler()
    {
        using var admin = db.Client();
        var b = await Get(admin, $"{B}/{T(await Post(admin, B, new { schluessel = Guid.NewGuid(), fehlerart = "MASS", menge = 2, beschreibung = "a\0b" }, HttpStatusCode.Created), "nummer")}");
        Assert.Equal("ab", T(b, "beschreibung"));
        var r = await Get(admin, $"{R}/{T(await Post(admin, B, Beanstandung("100001"), HttpStatusCode.Created), "nummer")}");
        var person = T((await Get(admin, $"{Q}/personen")).AsArray()[0], "id");
        var (befund, reklamation) = ($"{B}/{T(b, "nummer")}", $"{R}/{T(r, "nummer")}");
        var nichts = Guid.NewGuid();
        (HttpMethod, string, object?)[] anfragen =
        [
            (HttpMethod.Post, B, null),
            (HttpMethod.Post, B, new { }),
            (HttpMethod.Post, B, new { schluessel = nichts, fehlerart = "a\0b" }),
            (HttpMethod.Post, B, new { schluessel = nichts, fehlerart = "MASS", menge = -1 }),
            (HttpMethod.Post, B, new { schluessel = nichts, fehlerart = "MASS", menge = 99999999999L }),
            (HttpMethod.Post, B, new { schluessel = nichts, fehlerart = "MASS", artikel = new string('x', 5000) }),
            (HttpMethod.Post, B, new { schluessel = nichts, fehlerart = "MASS", fertigungsauftrag = new string('9', 5000) }),
            (HttpMethod.Post, B, new { schluessel = nichts, fehlerart = "MASS", fertigungsauftrag = "4\0" }),
            (HttpMethod.Post, B, new { schluessel = nichts, fehlerart = "MASS", charge = "\0x" }),
            (HttpMethod.Post, B, new { schluessel = nichts, fehlerart = "MASS", richtung = "Mond" }),
            (HttpMethod.Post, B, new { schluessel = nichts, fehlerart = "MASS", richtung = "Kunde", partner = "1\0" }),
            (HttpMethod.Post, B, new { schluessel = nichts, fehlerart = "MASS", richtung = "Kunde", partner = "100001", frist = "9999-12-31" }),
            (HttpMethod.Post, B, new { schluessel = nichts, fehlerart = "MASS", richtung = "Kunde", partner = "100001", auftrag = "a\0b" }),
            (HttpMethod.Put, befund, null),
            (HttpMethod.Put, befund, new { version = I(b, "version"), index = "A" }),
            (HttpMethod.Put, befund, new { version = I(b, "version"), fehlerart = "GIBTESNICHT" }),
            (HttpMethod.Put, befund, new { version = I(b, "version"), beschreibung = new string('x', 2001) }),
            (HttpMethod.Post, $"{befund}/entscheide", new { version = I(b, "version") }),
            (HttpMethod.Post, $"{befund}/entscheide", new { schluessel = nichts, version = I(b, "version"), art = "InOrdnung", menge = 0 }),
            (HttpMethod.Post, $"{befund}/entscheide", new { schluessel = nichts, version = I(b, "version"), art = "Ausschuss", menge = 1, grund = "a\0b" }),
            (HttpMethod.Post, $"{befund}/entscheide", new { schluessel = nichts, version = I(b, "version"), art = "Sonderfreigabe", menge = 1, auflage = new string('x', 301) }),
            (HttpMethod.Post, $"{befund}/sperrmenge", new { version = I(b, "version") }),
            (HttpMethod.Put, $"{befund}/sperre", new { version = I(b, "version"), auftrag = true, charge = true }),
            (HttpMethod.Post, $"{befund}/reklamation", new { schluessel = nichts, version = I(b, "version"), nummer = "QR\0" }),
            (HttpMethod.Post, $"{befund}/reklamation", new { schluessel = nichts, version = I(b, "version") }),
            (HttpMethod.Put, reklamation, new { version = I(r, "version"), kostenEuro = -1 }),
            (HttpMethod.Put, reklamation, new { version = I(r, "version"), team = new string('x', 301) }),
            (HttpMethod.Put, reklamation, new { version = I(r, "version"), frist = "0001-01-01" }),
            (HttpMethod.Post, $"{reklamation}/abschluss", new { version = I(r, "version") }),
            (HttpMethod.Post, $"{reklamation}/massnahmen", new { version = I(r, "version"), art = "Sofort", text = " ", person, frist = Tag(Heute) }),
            (HttpMethod.Post, $"{reklamation}/massnahmen", new { version = I(r, "version"), art = "Sofort", text = "\0", person, frist = Tag(Heute) }),
            (HttpMethod.Post, $"{reklamation}/massnahmen", new { version = I(r, "version"), art = "Sofort", text = "x", person, frist = Tag(Heute), pruefenAm = "9999-12-31" }),
            (HttpMethod.Put, $"{Q}/fehlerarten/a%20b", new { version = 0, art = "Ausschuss", bezeichnung = "x" }),
            (HttpMethod.Put, $"{Q}/fehlerarten/NEU_X", new { version = 0, art = "Ausschuss", bezeichnung = "\0" }),
            (HttpMethod.Put, $"{Q}/einstellung", new { version = 0, alleinFreigeben = true, fristTage = -5, wirksamkeitTage = 99999 }),
        ];
        foreach (var (verb, pfad, inhalt) in anfragen)
        {
            using var anfrage = new HttpRequestMessage(verb, U(pfad)) { Content = JsonContent.Create(inhalt) };
            using var antwort = await admin.SendAsync(anfrage);
            Assert.True((int)antwort.StatusCode is 400 or 409, $"{verb} {pfad} {JsonContent.Create(inhalt).Value}: {(int)antwort.StatusCode} {await antwort.Content.ReadAsStringAsync()}");
        }
        foreach (var pfad in new[] { $"{B}?suche=a%00b", $"{B}?nummern=%00", $"{R}?suche=%00", $"{Q}/massnahmen?suche=%00" })
        {
            await Get(admin, pfad, HttpStatusCode.BadRequest);
        }
        r = await Post(admin, $"{reklamation}/massnahmen", new { version = I(r, "version"), art = "Sofort", text = "nach\0messen", person, frist = Tag(Heute) });
        Assert.Equal("nachmessen", T(Liste(r, "massnahmen")[0], "text"));
    }
}
