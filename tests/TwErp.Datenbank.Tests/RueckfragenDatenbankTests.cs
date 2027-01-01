using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Rückfragen gegen PostgreSQL: zwei ganze Abläufe (Termin vorziehen, Frage aus der Werkstatt), wer was sieht, gleichzeitige und doppelte Eingaben, abgeschlossene Objekte, Aufgaben von Hand und Vertretung.
/// </summary>
public sealed partial class RueckfragenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string V = "/api/vorgang";
    private const string R = V + "/rueckfragen";
    private const string A = "/api/auftrag/auftraege";
    private const string F = "/api/fertigung/auftraege";

    private static DateOnly Heute => Betriebsuhr.Heute();

    private static string Tag(DateOnly tag) => tag.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Get(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.GetAsync(U(pfad)), erwartet);

    private static async Task<JsonNode> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PostAsJsonAsync(U(pfad), inhalt), erwartet);

    private static string? T(JsonNode? n, string feld) => n?[feld]?.ToString();

    private static int I(JsonNode n, string feld) => n[feld]!.GetValue<int>();

    private static bool B(JsonNode n, string feld) => n[feld]!.GetValue<bool>();

    private static List<JsonNode> Liste(JsonNode n, string feld) => [.. n[feld]!.AsArray().Select(x => x!)];

    private async Task<HttpClient> Als(string name)
    {
        var client = db.Anonym();
        using var antwort = await client.PostAsJsonAsync(U("/api/system/anmeldung"), new { anmeldename = name, passwort = Demobenutzer.Alle.Single(d => d.Anmeldename == name).Passwort });
        Assert.True(antwort.IsSuccessStatusCode, $"{name}: {antwort.StatusCode}");
        return client;
    }

    /// <summary>Ein Arbeitstag, so viele Arbeitstage ab heute; auf einen anderen Tag lässt sich nichts zusagen.</summary>
    private async Task<DateOnly> Arbeitstag(int ab)
    {
        await using var bereich = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        return await bereich.ServiceProvider.GetRequiredService<IBetriebskalender>().ArbeitstagAsync(Heute, ab);
    }

    private async Task ZustellenAsync() => await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();

    private async Task WaechterAsync() => await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);

    private static string Blattpfad(string modul, string objektart, string schluessel) => $"{R}?modul={modul}&objektart={objektart}&schluessel={schluessel}";

    private static Task<JsonNode> AmAuftrag(HttpClient c, string nummer) => Get(c, Blattpfad("auftrag", "Auftrag", nummer));

    private static Task<JsonNode> AmFa(HttpClient c, string nummer) => Get(c, Blattpfad("fertigung", "Fertigungsauftrag", nummer));

    private static async Task<List<JsonNode>> Aufgaben(HttpClient c, string sicht, string rueckfrage) =>
        [.. Liste(await Get(c, $"{V}/aufgaben?sicht={sicht}&groesse=200"), "zeilen").Where(a => T(a, "rueckfrage") == rueckfrage)];

    private static object Antwort(JsonNode r, string? text = null, string? option = null, DateOnly? datum = null, Guid? eingabe = null) =>
        new { version = I(r, "version"), eingabe = eingabe ?? Guid.NewGuid(), text, option, datum = datum is { } d ? Tag(d) : null };

    private static Task<JsonNode> Aktion(HttpClient c, JsonNode r, string aktion, object eingabe, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(c, $"{R}/{T(r, "id")}/{aktion}", eingabe, erwartet);

    private static Task<JsonNode> Fragen(HttpClient c, string typ, string schluessel, string? text, DateOnly? datum = null, HttpStatusCode erwartet = HttpStatusCode.OK) =>
        Post(c, R, new { eingabe = Guid.NewGuid(), typ, schluessel, text, datum = datum is { } d ? Tag(d) : null }, erwartet);

    private async Task<string> Auftrag(DateOnly? wunsch = null, string art = "Auftrag")
    {
        using var admin = db.Client();
        var partner = await Post(admin, "/api/partner", new { name = $"Muster Rückfrage {Guid.NewGuid():N} GmbH", strasse = "Weg 3", ort = "00003 Musterdorf", trotzdem = true }, HttpStatusCode.Created);
        var a = await Post(admin, A, new
        {
            art,
            partner = T(partner, "nummer"),
            bestellnummer = "RF-1",
            positionen = new[] { new { art = "Frei", bezeichnung = "Distanzring", menge = 500, einheit = "STK", vonHand = true, preis = 13.80m, preisgrund = "Telefonisch vereinbart", lieferzeitAt = 10, wunschtermin = wunsch is { } w ? Tag(w) : null } },
        }, HttpStatusCode.Created);
        return T(a, "nummer")!;
    }

    /// <summary>Bestätigter Auftrag: gewünscht war <paramref name="wunsch"/>, zugesagt ist <paramref name="bisher"/>.</summary>
    private async Task<string> BestaetigterAuftrag(DateOnly wunsch, DateOnly bisher)
    {
        using var av = await Als("demo.av");
        using var admin = db.Client();
        var nummer = await Auftrag(wunsch);
        var pfad = $"{A}/{nummer}";
        var version = I(Liste(Liste(await Get(av, pfad), "positionen")[0], "einteilungen")[0], "version");
        var a = await Post(av, $"{pfad}/termine", new { zusagen = new[] { new { position = 10, einteilung = 1, version, termin = Tag(bisher), grund = "Maschine belegt" } } });
        if (T(a, "wartetAuf") == "Freigabe")
        {
            using var leitung = await Als("demo.vertriebsleitung");
            a = await Post(leitung, $"{pfad}/freigeben", new { version = I(a, "version") });
        }
        await db.AusfuehrenAsync($$"""update "{p}partner".rolle set status = 'Aktiv' where partner_id = (select id from "{p}partner".partner where nummer = '{{T(a, "partner")}}')""");
        a = await Get(admin, pfad);
        a = await Post(admin, $"{pfad}/bestaetigen", new { version = I(a, "version"), entspricht = true });
        Assert.Equal("Bestaetigt", T(a, "status"));
        return nummer;
    }

    private async Task<string> Fertigungsauftrag()
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        return T(await Post(av, F, new { art = "Lager", bezeichnung = "Prüfbolzen", menge = 10 }, HttpStatusCode.Created), "nummer")!;
    }

    /// <summary>Nach dem Zurücksetzen gibt es beide Demofragen wieder mit denselben Nummern; der Wächter lässt sie offen, ein zweites Anlegen verdoppelt nichts.</summary>
    [DatenbankFact]
    public async Task Demofragen_stehen_nach_dem_Zuruecksetzen_genau_einmal_da()
    {
        using var admin = db.Client();
        using var av = await Als("demo.av");
        await Post(admin, "/api/system/demo/zuruecksetzen", new { });
        await WaechterAsync();
        await using (var bereich = db.Factory.Services.CreateAsyncScope())
        {
            await bereich.ServiceProvider.GetRequiredService<DemoMandant>().AnlegenAsync();
        }
        var termin = Assert.Single(Liste(await AmAuftrag(av, "3000003"), "rueckfragen"));
        var werkstatt = Assert.Single(Liste(await AmFa(av, "4000001"), "rueckfragen"));
        Assert.Equal(($"RF-{Heute.Year}-0001", "Offen", "Demo Vertrieb"), (T(termin, "nummer"), T(termin, "status"), T(termin, "absender")));
        Assert.Equal(($"RF-{Heute.Year}-0002", "Offen", "Demo Werker"), (T(werkstatt, "nummer"), T(werkstatt, "status"), T(werkstatt, "absender")));
    }

    // ---- Ablauf 1: Termin vorziehen ----

    /// <summary>Der Vertrieb fragt nach einem früheren Termin, die Arbeitsvorbereitung sagt zu und übernimmt ihn: Die Terminhistorie nennt die Nummer der Rückfrage, der Vertrieb ist mit dem Lesen fertig.</summary>
    [DatenbankFact]
    public async Task Termin_vorziehen_kommt_zurueck_und_wird_erst_durch_einen_Menschen_gueltig()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var nummer = await Auftrag();
        var vorher = await Get(av, $"{A}/{nummer}");
        var termin = DateOnly.Parse(T(Liste(Liste(vorher, "positionen")[0], "einteilungen")[0], "vorschlag")!, System.Globalization.CultureInfo.InvariantCulture);

        // Am Auftrag stehen dem Vertrieb seine beiden Fragen zur Wahl, die Arbeitsvorbereitung fragte sich selbst.
        Assert.Equal(["Termin vorziehen", "Kundenwunsch"], Liste(await AmAuftrag(vertrieb, nummer), "typen").Select(t => T(t, "bezeichnung")));
        Assert.Empty(Liste(await AmAuftrag(av, nummer), "typen"));
        await Fragen(vertrieb, "auftrag.termin.vorziehen", nummer, "Kunde braucht es früher.", erwartet: HttpStatusCode.BadRequest);
        var r = await Fragen(vertrieb, "auftrag.termin.vorziehen", nummer, "Kunde braucht es früher.", termin);
        Assert.Matches("^RF-[0-9]{4}-[0-9]{4}$", T(r, "nummer"));
        var id = T(r, "id")!;

        var aufgabe = Assert.Single(await Aufgaben(av, "Gruppe", id));
        Assert.Equal(("Termin vorziehen", "Arbeitsvorbereitung", "Offen"), (T(aufgabe, "typBezeichnung"), T(aufgabe, "rolle"), T(aufgabe, "status")));
        Assert.Contains($"Wunschtermin {termin:dd.MM.yyyy}. Kunde braucht es früher.", T(aufgabe, "text"), StringComparison.Ordinal);
        Assert.Contains($"\"schluessel\":\"{nummer}\",\"offen\":1,\"neu\":0", (await Get(av, $"{R}/offen?modul=auftrag&objektart=Auftrag&schluessel={nummer}")).ToJsonString(), StringComparison.Ordinal);
        // An der Aufgabe vorbei lässt sich die Frage nicht erledigen.
        await Post(av, $"{V}/aufgaben/{T(aufgabe, "id")}/erledigen", new { version = I(aufgabe, "version"), kommentar = "Erledigt" }, HttpStatusCode.BadRequest);

        r = await Aktion(av, await Get(av, $"{R}/{id}"), "uebernehmen", Antwort(r));
        Assert.True(B(r, "uebernommen"));
        r = await Aktion(av, r, "antworten", Antwort(r, option: "zugesagt", datum: termin));
        Assert.Equal(("Beantwortet", "Zugesagt", Tag(termin)), (T(r, "status"), T(r, "entscheidung"), T(r, "entscheidungsdatum")));
        Assert.DoesNotContain(await Aufgaben(av, "Gruppe", id), a => T(a, "status") != "Erledigt");
        var zurueck = Assert.Single(await Aufgaben(vertrieb, "Meine", id));
        Assert.Contains($"Zugesagt: {termin:dd.MM.yyyy}.", T(zurueck, "text"), StringComparison.Ordinal);

        // Der Auftrag ist unverändert, der Termin steht als Vorschlag da. Zweimal zugestellt bleibt es einer.
        await ZustellenAsync();
        await ZustellenAsync();
        var a = await Get(av, $"{A}/{nummer}");
        var t = Liste(Liste(a, "positionen")[0], "einteilungen")[0];
        Assert.Null(t["bestaetigterTermin"]);
        Assert.Equal((T(r, "nummer"), Tag(termin)), (T(Assert.Single(Liste(a, "terminvorschlaege")), "rueckfrage"), T(Liste(a, "terminvorschlaege")[0], "termin")));

        // Gelesen reicht hier nicht: Es ist noch etwas zu tun.
        r = await Aktion(vertrieb, r, "gelesen", new { });
        Assert.NotNull(T(r, "folge"));
        Assert.Single(await Aufgaben(vertrieb, "Meine", id));

        a = await Post(av, $"{A}/{nummer}/termine", new { zusagen = new[] { new { position = 10, einteilung = 1, version = I(t, "version"), termin = Tag(termin) } }, rueckfrage = T(r, "nummer") });
        Assert.Equal(Tag(termin), T(Liste(Liste(a, "positionen")[0], "einteilungen")[0], "bestaetigterTermin"));
        Assert.Empty(Liste(a, "terminvorschlaege"));
        Assert.Equal(1, await db.ZaehleAsync($$"""select count(*) from "{p}auftrag".terminhistorie h join "{p}auftrag".auftrag a on a.id = h.auftrag_id where a.nummer = '{{nummer}}' and h.grund = 'Rückfrage {{T(r, "nummer")}}'"""));
        Assert.Empty(await Aufgaben(vertrieb, "Meine", id));
        r = await Get(vertrieb, $"{R}/{id}");
        Assert.Null(T(r, "folge"));
        Assert.Equal(["Gestellt", "Uebernommen", "Beantwortet", "Gelesen", "Folge"], Liste(r, "verlauf").Select(b => T(b, "art")));
    }

    /// <summary>
    /// Am bestätigten Auftrag wird der zugesagte Tag über einen Änderungsantrag gültig, auch wenn der Wunschtermin schon auf ihm stand. Die Arbeitsvorbereitung hat ihn genannt und wird nicht noch einmal gefragt.
    /// </summary>
    [DatenbankFact]
    public async Task Am_bestaetigten_Auftrag_steht_die_Zusage_im_Aenderungsantrag()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var (wunsch, bisher) = (await Arbeitstag(35), await Arbeitstag(45));
        var nummer = await BestaetigterAuftrag(wunsch, bisher);
        var pfad = $"{A}/{nummer}";

        var r = await Fragen(vertrieb, "auftrag.termin.vorziehen", nummer, "Geht doch der Wunschtermin?", wunsch);
        r = await Aktion(av, r, "antworten", Antwort(r, option: "zugesagt", datum: wunsch));
        await ZustellenAsync();
        var a = await Get(vertrieb, pfad);
        var von = T(Assert.Single(Liste(a, "terminvorschlaege")), "von");
        object Eingabe(string? rueckfrage) => new { version = I(a, "version"), ausloeser = "Kunde", positionen = new[] { new { id = T(Liste(a, "positionen")[0], "id"), wunschtermin = Tag(wunsch) } }, rueckfrage };
        // Ohne die Rückfrage ist derselbe Wunschtermin keine Änderung.
        await Lies(await vertrieb.PutAsJsonAsync(U($"{pfad}/aenderung"), Eingabe(null)), HttpStatusCode.BadRequest);
        Assert.Empty(Liste(await Post(vertrieb, $"{pfad}/aenderung/rechnen", Eingabe(T(r, "nummer"))), "offen"));
        // Zweimal gesichert, weil der Antrag noch einmal bearbeitet wird: Die Zusage bleibt darin.
        for (var i = 0; i < 2; i++)
        {
            a = await Lies(await vertrieb.PutAsJsonAsync(U($"{pfad}/aenderung"), Eingabe(T(r, "nummer"))), HttpStatusCode.OK);
            Assert.Empty(Liste(a, "terminvorschlaege"));
            Assert.Equal((false, $"Rückfrage {T(r, "nummer")}"), (B(a["aenderung"]!, "brauchtStand"), T(a["aenderung"], "grund")));
            // Bis zur Bestätigung gilt der bisherige Tag.
            Assert.Equal(Tag(bisher), T(Liste(Liste(a, "positionen")[0], "einteilungen")[0], "bestaetigterTermin"));
        }
        a = await Post(vertrieb, $"{pfad}/aenderung/bestaetigen", new { version = I(a, "version") });
        var t = Liste(Liste(a, "positionen")[0], "einteilungen")[0];
        Assert.Equal((Tag(wunsch), von), (T(t, "bestaetigterTermin"), T(t, "zugesagtVon")));
        Assert.Null(T(await Get(vertrieb, $"{R}/{T(r, "id")}"), "folge"));
    }

    [DatenbankFact]
    public async Task Verworfener_Vorschlag_laesst_den_Auftrag_wie_er_ist()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var nummer = await Auftrag();
        var r = await Fragen(vertrieb, "auftrag.termin.vorziehen", nummer, "Geht es früher?", Heute.AddDays(20));
        var samstag = Heute.AddDays((((int)DayOfWeek.Saturday - (int)Heute.DayOfWeek + 7) % 7) + 14);
        Assert.Contains("kein Arbeitstag", (await Aktion(av, r, "antworten", Antwort(r, option: "zugesagt", datum: samstag), HttpStatusCode.BadRequest)).ToJsonString(), StringComparison.Ordinal);
        r = await Aktion(av, r, "antworten", Antwort(r, "Eher nicht", "gegenvorschlag", await Arbeitstag(20)));
        await ZustellenAsync();
        using var meister = db.Factory.Als(Systemrollen.Kalkulator);
        await Post(meister, $"{A}/{nummer}/terminvorschlaege/{T(r, "nummer")}/verwerfen", new { }, HttpStatusCode.Forbidden);
        for (var i = 0; i < 2; i++)
        {
            Assert.Empty(Liste(await Post(vertrieb, $"{A}/{nummer}/terminvorschlaege/{T(r, "nummer")}/verwerfen", new { }), "terminvorschlaege"));
        }
        r = await Get(vertrieb, $"{R}/{T(r, "id")}");
        Assert.Null(T(r, "folge"));
        Assert.Single(Liste(r, "verlauf"), b => T(b, "art") == "Folge");
        // Die Antwort selbst hat noch niemand gelesen.
        Assert.Single(await Aufgaben(vertrieb, "Meine", T(r, "id")!));
        await Aktion(vertrieb, r, "gelesen", new { });
        Assert.Empty(await Aufgaben(vertrieb, "Meine", T(r, "id")!));
    }

    // ---- Ablauf 2: Frage aus der Werkstatt ----

    [DatenbankFact]
    public async Task Frage_aus_der_Werkstatt_geht_an_die_Arbeitsvorbereitung_und_zur_Kenntnis_an_den_Meister()
    {
        using var werker = await Als("demo.werker");
        using var av = await Als("demo.av");
        using var meister = await Als("demo.meister");
        var fa = await Fertigungsauftrag();
        var blatt = await AmFa(werker, fa);
        Assert.True(B(Liste(blatt, "typen").Single(t => T(t, "typ") == "fertigung.werkstatt.frage"), "amTerminal"));

        var r = await Fragen(werker, "fertigung.werkstatt.frage", fa, "Maß fehlt: Nut links");
        var id = T(r, "id")!;
        Assert.Single(await Aufgaben(av, "Gruppe", id));
        var kenntnis = Assert.Single(await Aufgaben(meister, "Gruppe", id));
        Assert.Equal("Meister", T(kenntnis, "rolle"));
        // Öffnen genügt dem Meister; antworten darf er nicht, die Arbeitsvorbereitung ist gefragt.
        Assert.True(B(await Get(meister, $"{R}/{id}"), "kenntnis"));
        r = await Aktion(meister, r, "gelesen", new { });
        Assert.False(B(r, "kenntnis"));
        Assert.False(B(r["darf"]!, "antworten"));
        Assert.DoesNotContain(await Aufgaben(meister, "Gruppe", id), a => T(a, "status") != "Erledigt");
        await Aktion(meister, r, "antworten", Antwort(r, "12 mm"), HttpStatusCode.Forbidden);

        // Nachfrage und Antwort: Der Werker hat keine Aufgabenliste, er sieht beides am Auftrag.
        r = await Aktion(av, r, "nachfragen", Antwort(r, "Welche Seite?"));
        Assert.True(B(Liste(await AmFa(werker, fa), "rueckfragen").Single()["darf"]!, "ergaenzen"));
        r = await Aktion(werker, r, "antworten", Antwort(r, "Links"));
        Assert.Equal("Offen", T(r, "status"));
        Assert.Contains("Links", T(Assert.Single(await Aufgaben(av, "Gruppe", id)), "text"), StringComparison.Ordinal);
        r = await Aktion(av, r, "antworten", Antwort(r, "12 mm, Zeichnung wird berichtigt"));
        var beimWerker = Assert.Single(Liste(await AmFa(werker, fa), "rueckfragen"));
        Assert.Equal((true, "12 mm, Zeichnung wird berichtigt"), (B(beimWerker, "neu"), T(beimWerker, "antwort")));
        Assert.Equal(0, await db.ZaehleAsync($$"""select count(*) from "{p}vorgang".aufgabe where rueckfrage_id = '{{id}}' and anlass like '%/A'"""));
        Assert.False(B(await Aktion(werker, r, "gelesen", new { }), "neu"));
    }

    // ---- Wer was sieht ----

    /// <summary>Beteiligt und das Objekt sehen: Fehlt eines, gibt es die Rückfrage nicht, auch nicht in Listen, Zeichen und Aufgaben.</summary>
    [DatenbankFact]
    public async Task Unbeteiligte_und_wer_das_Objekt_nicht_sieht_erfahren_nichts()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var kalkulator = await Als("demo.kalkulator");
        using var werker = await Als("demo.werker");
        using var leitung = await Als("demo.vertriebsleitung");
        var nummer = await Auftrag();
        var r = await Fragen(vertrieb, "auftrag.kunde.wunsch", nummer, "Geheimer Wunsch");
        foreach (var c in new[] { kalkulator, leitung })
        {
            await Get(c, $"{R}/{T(r, "id")}", HttpStatusCode.NotFound);
            await Get(c, $"{R}/{T(r, "id")}/aenderungen", HttpStatusCode.NotFound);
            await Aktion(c, r, "antworten", Antwort(r, "x", "geht"), HttpStatusCode.NotFound);
            Assert.Empty(Liste(await AmAuftrag(c, nummer), "rueckfragen"));
            Assert.Equal("[]", (await Get(c, $"{R}/offen?modul=auftrag&objektart=Auftrag&schluessel={nummer}")).ToJsonString());
        }
        // Der Werker sieht schon den Auftrag nicht.
        await Get(werker, Blattpfad("auftrag", "Auftrag", nummer), HttpStatusCode.NotFound);
        await Fragen(werker, "auftrag.kunde.wunsch", nummer, "x", erwartet: HttpStatusCode.NotFound);
        Assert.Equal("[]", (await Get(werker, $"{R}/offen?modul=auftrag&objektart=Auftrag&schluessel={nummer}")).ToJsonString());

        // Anderer Mandant: dieselbe Nummer und Kennung führen nirgendwohin.
        await db.MandantAnlegenAsync("963");
        using var fremd = db.Client("963");
        await Get(fremd, $"{R}/{T(r, "id")}", HttpStatusCode.NotFound);
        await Get(fremd, Blattpfad("auftrag", "Auftrag", nummer), HttpStatusCode.NotFound);
    }

    // ---- Gleichzeitig, doppelt, zu spät ----

    [DatenbankFact]
    public async Task Doppelt_gesendet_zaehlt_einmal()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var nummer = await Auftrag();
        var frage = new { eingabe = Guid.NewGuid(), typ = "auftrag.kunde.wunsch", schluessel = nummer, text = "Andere Farbe?" };
        var antworten = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Post(vertrieb, R, frage)));
        Assert.Single(antworten.Select(a => T(a, "id")).Distinct());
        var r = Assert.Single(Liste(await AmAuftrag(av, nummer), "rueckfragen"));

        // Die Bestätigung ging unterwegs verloren: Dieselbe Antwort noch einmal ist kein Konflikt und kein zweiter Eintrag.
        var eingabe = Antwort(r, option: "geht");
        await Aktion(av, r, "antworten", eingabe);
        r = await Aktion(av, r, "antworten", eingabe);
        Assert.Single(Liste(r, "verlauf"), b => T(b, "art") == "Beantwortet");
        // Eine fremde Kennung verrät nichts.
        using var kalkulator = await Als("demo.kalkulator");
        await Post(kalkulator, R, frage, HttpStatusCode.NotFound);
    }

    [DatenbankFact]
    public async Task Zwei_uebernehmen_zugleich_und_einer_gewinnt()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        using var admin = await Als("demo.admin");
        var r = await Fragen(vertrieb, "auftrag.kunde.wunsch", await Auftrag(), "Wer macht es?");
        var antworten = await Task.WhenAll(new[] { av, admin }.Select(c => c.PostAsJsonAsync(U($"{R}/{T(r, "id")}/uebernehmen"), Antwort(r))));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], antworten.Select(a => a.StatusCode).Order());
        Assert.Single(Liste(await Get(vertrieb, $"{R}/{T(r, "id")}"), "verlauf"), b => T(b, "art") == "Uebernommen");
    }

    [DatenbankFact]
    public async Task Entscheidung_nach_dem_Zurueckziehen_kommt_zu_spaet_und_nennt_den_Grund()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var av = await Als("demo.av");
        var nummer = await Auftrag();
        var r = await Fragen(vertrieb, "auftrag.termin.vorziehen", nummer, "Früher?", Heute.AddDays(20));
        await Aktion(vertrieb, r, "zurueckziehen", Antwort(r, "Hat sich geklärt"));
        var problem = await Aktion(av, r, "antworten", Antwort(r, option: "zugesagt", datum: Heute.AddDays(20)), HttpStatusCode.Conflict);
        Assert.Contains("zurückgezogen", T(problem, "detail"), StringComparison.Ordinal);
        await ZustellenAsync();
        Assert.Empty(Liste(await Get(av, $"{A}/{nummer}"), "terminvorschlaege"));
        Assert.DoesNotContain(await Aufgaben(av, "Gruppe", T(r, "id")!), a => T(a, "status") == "Offen");
    }

    // ---- Abgeschlossene Objekte ----

    [DatenbankFact]
    public async Task Abgebrochener_Auftrag_schliesst_seine_Rueckfragen_und_nimmt_keine_neuen_an()
    {
        using var werker = await Als("demo.werker");
        using var av = await Als("demo.av");
        var fa = await Fertigungsauftrag();
        var bleibt = await Fertigungsauftrag();
        var r = await Fragen(werker, "fertigung.werkstatt.frage", fa, "Aufspannung");
        var andere = await Fragen(werker, "fertigung.werkstatt.frage", bleibt, "Aufspannung");
        var a = await Get(av, $"{F}/{fa}");
        await Post(av, $"{F}/{fa}/abbrechen", new { version = I(a, "version"), grund = "Kunde hat abgesagt" });
        await WaechterAsync();
        r = await Get(av, $"{R}/{T(r, "id")}");
        Assert.Equal(("Hinfaellig", "Der Fertigungsauftrag ist abgebrochen."), (T(r, "status"), T(Liste(r, "verlauf")[^1], "text")));
        Assert.Equal(0, await db.ZaehleAsync($$"""select count(*) from "{p}vorgang".aufgabe where rueckfrage_id = '{{T(r, "id")}}' and status not in ('Erledigt', 'Zurueckgezogen')"""));
        Assert.Equal("Offen", T(await Get(av, $"{R}/{T(andere, "id")}"), "status"));
        Assert.Equal("Der Fertigungsauftrag ist abgebrochen.", T(await AmFa(werker, fa), "geschlossen"));
        await Fragen(werker, "fertigung.werkstatt.frage", fa, "Noch etwas", erwartet: HttpStatusCode.BadRequest);
        // Ein zweiter Lauf schreibt nichts mehr dazu.
        await WaechterAsync();
        Assert.Equal(Liste(r, "verlauf").Count, Liste(await Get(av, $"{R}/{T(r, "id")}"), "verlauf").Count);
    }

    // ---- Aufgaben von Hand und Vertretung ----

    [DatenbankFact]
    public async Task Aufgabe_von_Hand_fuer_mich_bleibt_bei_mir()
    {
        using var av = await Als("demo.av");
        using var admin = await Als("demo.admin");
        var eingabe = new { eingabe = Guid.NewGuid(), text = "Vorrichtung prüfen lassen", frist = Tag(Heute.AddDays(3)) };
        await Post(av, V + "/aufgaben", eingabe);
        await Post(av, V + "/aufgaben", eingabe);
        var meine = Assert.Single(Liste(await Get(av, V + "/aufgaben?sicht=Meine&groesse=200"), "zeilen"), a => T(a, "text")!.Contains("Vorrichtung prüfen", StringComparison.Ordinal));
        Assert.Equal("Von Hand angelegt", T(meine, "typBezeichnung"));
        using var vertrieb = await Als("demo.vertrieb");
        Assert.DoesNotContain("Vorrichtung prüfen", (await Get(vertrieb, V + "/aufgaben?sicht=Gruppe&groesse=200")).ToJsonString(), StringComparison.Ordinal);
        await Post(av, $"{V}/aufgaben/{T(meine, "id")}/erledigen", new { version = I(meine, "version") });

        // Am Objekt: Wer das Objekt nicht sehen darf, bekommt die Aufgabe nicht.
        var nummer = await Auftrag();
        await Post(av, V + "/aufgaben", new { eingabe = Guid.NewGuid(), text = "x", rolle = Systemrollen.Meister, modul = "auftrag", objektart = "Auftrag", schluessel = nummer }, HttpStatusCode.BadRequest);
        await Post(av, V + "/aufgaben", new { eingabe = Guid.NewGuid(), text = "Verpackung klären", rolle = Systemrollen.Vertrieb, modul = "auftrag", objektart = "Auftrag", schluessel = nummer });
        Assert.Contains(Liste(await Get(vertrieb, V + "/aufgaben?sicht=Gruppe&groesse=200"), "zeilen"), a => T(a, "schluessel") == nummer && T(a, "text")!.Contains("Verpackung klären", StringComparison.Ordinal));
    }

    /// <summary>Die Antwort an den abwesenden Vertrieb erscheint beim Vertreter, aber nur solange die Abwesenheit läuft und nur, wenn der Vertreter das Objekt selbst sehen darf.</summary>
    [DatenbankFact]
    public async Task Vertreter_sieht_die_Aufgaben_ohne_neue_Rechte()
    {
        using var vertrieb = await Als("demo.vertrieb");
        using var kalkulator = await Als("demo.kalkulator");
        using var av = await Als("demo.av");
        var nummer = await Auftrag();
        var r = await Fragen(vertrieb, "auftrag.kunde.wunsch", nummer, "Andere Verpackung?");
        r = await Aktion(av, r, "antworten", Antwort(r, option: "geht"));
        var id = T(r, "id")!;
        Assert.Empty(await Aufgaben(kalkulator, "Meine", id));

        var blatt = await Get(vertrieb, V + "/vertretungen");
        var vertreter = T(Liste(blatt, "personen").Single(p => T(p, "name") == "Demo Kalkulator"), "id");
        await Post(vertrieb, V + "/vertretungen", new { von = Tag(Heute), bis = Tag(Heute.AddDays(-1)), vertreter }, HttpStatusCode.BadRequest);
        await Post(vertrieb, V + "/vertretungen", new { von = Tag(Heute), bis = Tag(Heute), vertreter = T(blatt, "ich") }, HttpStatusCode.BadRequest);
        // Für Kollegen trägt es nur ein, wer das Recht dazu hat.
        await Post(kalkulator, V + "/vertretungen", new { von = Tag(Heute), bis = Tag(Heute), vertreter, person = T(blatt, "ich") }, HttpStatusCode.Forbidden);
        blatt = await Post(vertrieb, V + "/vertretungen", new { von = Tag(Heute), bis = Tag(Heute.AddDays(5)), vertreter });
        await Post(vertrieb, V + "/vertretungen", new { von = Tag(Heute.AddDays(3)), bis = Tag(Heute.AddDays(9)), vertreter }, HttpStatusCode.BadRequest);

        Assert.True(B(Assert.Single(await Aufgaben(kalkulator, "Meine", id)), "vertretung"));
        r = await Aktion(kalkulator, await Get(kalkulator, $"{R}/{id}"), "gelesen", new { });
        Assert.False(B(r, "neu"));
        // Gelesen hat sie der Vertreter, nicht der Fragende: Sie bleibt ihm erhalten.
        Assert.Single(await Aufgaben(vertrieb, "Meine", id));

        using var loeschen = await vertrieb.DeleteAsync(U($"{V}/vertretungen/{T(Liste(blatt, "vertretungen").Single(v => B(v, "aenderbar")), "id")}"));
        Assert.Equal(HttpStatusCode.OK, loeschen.StatusCode);
        Assert.Empty(await Aufgaben(kalkulator, "Meine", id));
        await Get(kalkulator, $"{R}/{id}", HttpStatusCode.NotFound);
    }
}
