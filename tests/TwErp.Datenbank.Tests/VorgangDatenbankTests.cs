using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang;
using TwErp.Vorgang.Contracts;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Aufgaben, Fristenwächter und Automatiken gegen PostgreSQL: die zwei Automatiken vom Anlass bis zur Erledigung, zwei Host-Instanzen
/// gleichzeitig, Nachholen nach Stillstand, Rechte am Objekt, Mandantentrennung, Schalter und Vorschlagsspeicher. Jeder Test arbeitet in
/// einem eigenen Mandanten oder an eigenen Objekten.
/// </summary>
public sealed class VorgangDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string A = "/api/vorgang/aufgaben";
    private const string Freigabe = "material.freigabe.melden";
    private const string Pruefung = "ressourcen.pruefung.erinnern";

    /// <summary>Uhr für Stillstand und Fristablauf; mit ihrer eigenen Zeit ordnet die Datenbank nur die Aufgabenliste.</summary>
    private sealed class Uhr(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Jetzt { get; set; } = start;

        public override DateTimeOffset GetUtcNow() => Jetzt;
    }

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Get(HttpClient client, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await client.GetAsync(U(pfad)), erwartet);

    private static async Task<JsonElement> Post(HttpClient client, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await client.PostAsJsonAsync(U(pfad), inhalt), erwartet);

    private static async Task<JsonElement> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        if (text.Length == 0)
        {
            return default;
        }
        using var dokument = JsonDocument.Parse(text);
        return dokument.RootElement.Clone();
    }

    private HttpClient Av(string mandant = "900") => db.Factory.Als(Systemrollen.Arbeitsvorbereitung, mandant);

    /// <summary>Eine neue Preisliste kennt ihren Mandanten erst nach dem Sichern; ein Anstoß ohne ihn scheiterte im Fristenwächter, und die Aufgabe zum Ablauf käme erst mit dem nächsten vollen Abgleich.</summary>
    [DatenbankFact]
    public async Task Neue_Preisliste_stoesst_ihre_Aufgabe_im_eigenen_Mandanten_an()
    {
        await db.MandantAnlegenAsync("795");
        using var admin = db.Client("795");
        await Post(admin, "/api/preise/listen", new { bezeichnung = "Testliste", gueltigAb = DateOnly.FromDateTime(DateTime.Now), zeilen = Array.Empty<object>() }, HttpStatusCode.Created);
        var offen = db.Factory.Services.GetRequiredService<Aufgabenanstoss>().Nehmen().Keys;
        Assert.Contains(("795", "preise.ablauf.erinnern"), offen);
        Assert.All(offen, k => Assert.True(MandantKontext.IstGueltig(k.Mandant), k.Automatik));
    }

    private static Fristenwaechter Waechter(WebApplicationFactory<Program> host) => host.Services.GetRequiredService<Fristenwaechter>();

    private static async Task<List<JsonElement>> Aufgaben(HttpClient client, string abfrage = "") => [.. (await Get(client, $"{A}?groesse=200{abfrage}")).Zeilen()];

    private static async Task<JsonElement?> Aufgabe(HttpClient client, string schluessel, string abfrage = "") =>
        (await Aufgaben(client, $"&nummern={schluessel}{abfrage}")).Cast<JsonElement?>().SingleOrDefault();

    private static string? S(JsonElement e, string feld) => e.GetProperty(feld).GetString();

    private static async Task<JsonElement> Betriebsmittel(HttpClient client, DateOnly? faellig, string art = "Vorrichtung") =>
        await Post(client, "/api/ressourcen/betriebsmittel", new { bezeichnung = "Testmittel", art, status = "Verfuegbar", eigentum = "Eigen", faelligAm = faellig, version = 0 }, HttpStatusCode.Created);

    private static async Task<JsonElement> NeueFrist(HttpClient client, JsonElement mittel, DateOnly? faellig)
    {
        var id = mittel.GetProperty("id").GetGuid();
        var inhalt = JsonNode.Parse((await Get(client, $"/api/ressourcen/betriebsmittel/{id}")).GetRawText())!.AsObject();
        inhalt["faelligAm"] = faellig?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        inhalt["arbeitsplatz"] = null;
        return await Lies(await client.PutAsJsonAsync(U($"/api/ressourcen/betriebsmittel/{id}"), inhalt), HttpStatusCode.OK);
    }

    private static DateOnly InTagen(int tage) => DateOnly.FromDateTime(DateTime.Now).AddDays(tage);

    private Task<long> Zahl(string bedingung) => db.ZaehleAsync($"select count(*) from {{p}}vorgang.aufgabe a where {bedingung}");

    /// <summary>Bei gleicher Frist entscheiden Aufgabe und Objekt, nicht, welche zuerst angelegt wurde: Die Plätze tauschen sonst von Lauf zu Lauf.</summary>
    [DatenbankFact]
    public async Task Gleich_faellige_Aufgaben_stehen_immer_in_derselben_Reihenfolge()
    {
        using var av = Av();
        List<string> nummern = [];
        for (var i = 0; i < 3; i++)
        {
            nummern.Add(S(await Betriebsmittel(av, InTagen(3)), "nummer")!);
        }
        foreach (var nummer in nummern.OrderDescending(StringComparer.Ordinal))
        {
            await Waechter(db.Factory).AbgleichenAsync("900", Pruefung, [nummer]);
        }
        var aufgaben = await Aufgaben(av, string.Concat(nummern.Select(n => $"&nummern={n}")));
        Assert.Single(aufgaben.Select(a => a.GetProperty("frist").GetDateTimeOffset()).Distinct());
        Assert.Equal(nummern.Order(StringComparer.Ordinal), aufgaben.Select(a => S(a, "schluessel")));
    }

    /// <summary>Dringlich ist, was der Kunde zuerst braucht, ohne Wunschtermin die Frist; eine überschrittene Frist geht vor, auch bei fernem Wunschtermin.</summary>
    [DatenbankFact]
    public async Task Aufgaben_stehen_nach_Dringlichkeit()
    {
        using var av = Av();
        List<string> nummern = [];
        // Frist und Wunschtermin, in Tagen von heute; angelegt in verkehrter Reihenfolge.
        foreach (var (frist, bedarf) in new[] { (3, (int?)null), (5, 1), (-2, 40), (1, 60) })
        {
            var nummer = S(await Betriebsmittel(av, InTagen(3)), "nummer")!;
            nummern.Add(nummer);
            await Waechter(db.Factory).AbgleichenAsync("900", Pruefung, [nummer]);
            await db.AusfuehrenAsync($"update {{p}}vorgang.aufgabe set frist = now() + interval '{frist} days', bedarf = {(bedarf is { } b ? $"'{InTagen(b):yyyy-MM-dd}'" : "null")} where objektschluessel = '{nummer}'");
        }
        Assert.Equal([nummern[2], nummern[1], nummern[0], nummern[3]], (await Aufgaben(av, string.Concat(nummern.Select(n => $"&nummern={n}")))).Select(a => S(a, "schluessel")));
    }

    // ---------- Automatik (a): Freigabe ----------

    [DatenbankFact]
    public async Task Vorartikel_ohne_Hindernis_wird_Aufgabe_der_AV_und_erledigt_sich_mit_der_Freigabe()
    {
        using var av = Av();
        await Waechter(db.Factory).LaufAsync(abgleichen: true);

        // Demo: 50000005 wartet nur auf die Freigabe, 50000001 hat Index C in Arbeit; 50000004 fehlt der Werkstoff, 50000006 ist ein Archivvorschlag.
        var aufgabe = (await Aufgabe(av, "50000005"))!.Value;
        Assert.Equal(("Artikel freigeben", "MM05 50000005", "Offen", Systemrollen.Arbeitsvorbereitung), (S(aufgabe, "typBezeichnung"), S(aufgabe, "transaktion"), S(aufgabe, "status"), S(aufgabe, "rolle")));
        Assert.Contains("Halteplatte", S(aufgabe, "objekt"), StringComparison.Ordinal);
        Assert.True(aufgabe.GetProperty("vomSystem").GetBoolean() && aufgabe.GetProperty("meine").GetBoolean());
        Assert.Contains("Index C ist in Arbeit. Bis zur Freigabe gilt Index B.", S((await Aufgabe(av, "50000001"))!.Value, "text"), StringComparison.Ordinal);
        Assert.Null(await Aufgabe(av, "50000004"));
        Assert.Null(await Aufgabe(av, "50000006"));

        var artikel = (await Get(av, "/api/material/artikel?nummern=50000005")).Zeilen().Single();
        await Post(av, $"/api/material/artikel/{artikel.GetProperty("id").GetGuid()}/freigeben", new { version = artikel.GetProperty("version").GetInt32() });
        var ergebnis = await Waechter(db.Factory).AbgleichenAsync("900", Freigabe, ["50000005"]);

        Assert.Equal((0, 1), (ergebnis!.Angelegt, ergebnis.Erledigt));
        Assert.Null(await Aufgabe(av, "50000005"));
        var erledigt = (await Aufgabe(av, "50000005", "&stand=Abgeschlossen&sicht=Gruppe"))!.Value;
        Assert.Equal(("Erledigt", $"system (Automatik {Freigabe})"), (S(erledigt, "status"), S(erledigt, "erledigtVon")));

        // Verlauf und Änderungsprotokoll nennen die Automatik.
        var id = erledigt.GetProperty("id").GetGuid();
        var verlauf = (await Get(av, $"{A}/{id}")).GetProperty("verlauf").EnumerateArray().ToList();
        Assert.Equal(["Erledigt", "Angelegt"], verlauf.Select(v => S(v, "art")));
        Assert.All(verlauf, v => Assert.True(v.GetProperty("vomSystem").GetBoolean()));
        var protokoll = (await Get(av, $"{A}/{id}/aenderungen")).EnumerateArray().ToList();
        Assert.Equal(["Geändert", "Angelegt"], protokoll.Select(p => S(p, "aktion")));
        Assert.All(protokoll, p => Assert.Equal((true, Freigabe, "Offene Freigaben melden"), (p.GetProperty("vomSystem").GetBoolean(), S(p, "automatik"), S(p, "automatikBezeichnung"))));
        // Der Artikel selbst wurde vom Menschen freigegeben: dort steht kein System.
        var am = (await Get(av, $"/api/material/artikel/{artikel.GetProperty("id").GetGuid()}/aenderungen")).EnumerateArray().First();
        Assert.Equal((false, null), (am.GetProperty("vomSystem").GetBoolean(), S(am, "automatik")));
    }

    // ---------- Automatik (b): Prüffrist ----------

    [DatenbankFact]
    public async Task Prueffrist_wird_Aufgabe_zum_Pruefdatum_und_erledigt_sich_mit_der_naechsten()
    {
        using var av = Av();
        var fern = await Betriebsmittel(av, InTagen(31));
        var nah = await Betriebsmittel(av, InTagen(30));
        var vorbei = await Betriebsmittel(av, InTagen(-400));
        await Waechter(db.Factory).LaufAsync(abgleichen: true);

        Assert.Null(await Aufgabe(av, S(fern, "nummer")!));
        var a = (await Aufgabe(av, S(nah, "nummer")!))!.Value;
        Assert.Equal((false, $"CF02 {S(nah, "nummer")}"), (a.GetProperty("ueberfaellig").GetBoolean(), S(a, "transaktion")));
        Assert.Equal(InTagen(30).ToDateTime(new TimeOnly(15, 0)), a.GetProperty("frist").GetDateTimeOffset().LocalDateTime);
        Assert.True((await Aufgabe(av, S(vorbei, "nummer")!))!.Value.GetProperty("ueberfaellig").GetBoolean());

        // Geprüft: neues Datum in einem Jahr. Danach ein neuer Anlass, wenn die nächste Frist naht.
        var neu = await NeueFrist(av, vorbei, InTagen(365));
        await Waechter(db.Factory).AbgleichenAsync("900", Pruefung, [S(vorbei, "nummer")!]);
        Assert.Null(await Aufgabe(av, S(vorbei, "nummer")!));
        await NeueFrist(av, neu, InTagen(5));
        await Waechter(db.Factory).LaufAsync(abgleichen: true);
        Assert.NotNull(await Aufgabe(av, S(vorbei, "nummer")!));
        Assert.Equal(2, await Zahl($"objektschluessel = '{S(vorbei, "nummer")}'"));
    }

    // ---------- Wächter ----------

    [DatenbankFact]
    public async Task Zwei_Host_Instanzen_gleichzeitig_wirken_nur_einmal()
    {
        await db.MandantAnlegenAsync("941");
        using var av = Av("941");
        for (var i = 0; i < 12; i++)
        {
            await Betriebsmittel(av, InTagen(-i));
        }
        await using var zweiter = db.NeuerHost();
        zweiter.CreateClient().Dispose();

        var laeufe = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => i % 2 == 0
            ? Task.Run(() => Waechter(i % 4 == 0 ? db.Factory : zweiter).LaufAsync(abgleichen: true))
            : Task.Run(async () => await Waechter(i % 3 == 0 ? db.Factory : zweiter).AbgleichenAsync("941", Pruefung, null) ?? new())));

        Assert.All(laeufe, l => Assert.Equal(0, l.Fehler));
        Assert.Equal(12, await Zahl("mandant_nummer = '941'"));
        Assert.Equal(12, await db.ZaehleAsync("select count(*) from {p}vorgang.verlauf where mandant_nummer = '941'"));
        Assert.Equal(12, await db.ZaehleAsync("select count(*) from {p}vorgang.aenderung where mandant_nummer = '941' and objektart = 'Aufgabe'"));
        // Ein weiterer Lauf findet nichts mehr zu tun.
        Assert.Equal(new(), await Waechter(zweiter).AbgleichenAsync("941", Pruefung, null));
    }

    [DatenbankFact]
    public async Task Nach_einem_Stillstand_wird_nachgeholt_aber_nur_eine_Stufe_je_Lauf()
    {
        // Eigene Schemas: der Wächter mit vorgestellter Uhr läuft über alle Mandanten.
        await using var eigene = new Eigene();
        await eigene.Db.InitializeAsync();
        await eigene.Db.MandantAnlegenAsync("942");
        Task<long> Zahl(string bedingung) => eigene.Db.ZaehleAsync($"select count(*) from {{p}}vorgang.aufgabe a where mandant_nummer = '942' and {bedingung}");
        static DateTimeOffset Ort(int jahr, int monat, int tag, int stunde) => new DateTimeOffset(new DateTime(jahr, monat, tag, stunde, 0, 0, DateTimeKind.Local)).ToUniversalTime();
        var uhr = new Uhr(Ort(2026, 12, 31, 14));
        await using var host = eigene.Db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(uhr)));
        // Betriebskalender der Demo: Freitag, 01.01.2027 ist Feiertag. Donnerstag 14 Uhr + 2 Arbeitsstunden = Montag 8 Uhr.
        await using (var scope = Systemkontext.Beginnen(host.Services, "900", "Test"))
        {
            var aufgaben = scope.ServiceProvider.GetRequiredService<IAufgaben>();
            await aufgaben.AnlegenAsync(new("material.freigabe.offen", "50000004", "test", "Frist über Neujahr") { FristStunden = 2 });
            Assert.Equal(Ort(2027, 1, 4, 8), (await aufgaben.OffeneAsync("material.freigabe.offen", ["50000004"])).Single().Frist);
        }

        // Dienstag, 12.01.2027, 9 Uhr; im neuen Mandanten ist der Kalender leer, es zählen Montag bis Freitag.
        uhr.Jetzt = Ort(2027, 1, 12, 9);
        using var av = host.Als(Systemrollen.Arbeitsvorbereitung, "942");
        using var admin = host.Als(Systemrollen.Administrator, "942");
        var einstellung = JsonNode.Parse((await Get(admin, "/api/vorgang/einstellungen")).GetRawText())!.AsObject();
        // Kette AV → Vertrieb → Kalkulator → Administrator. Der Vertrieb darf Betriebsmittel nicht sehen und wird übersprungen.
        einstellung["eskalation"] = new JsonArray(new JsonObject { ["rolle"] = Systemrollen.Arbeitsvorbereitung, ["naechste"] = Systemrollen.Vertrieb },
            new JsonObject { ["rolle"] = Systemrollen.Vertrieb, ["naechste"] = Systemrollen.Kalkulator });
        await Lies(await admin.PutAsJsonAsync(U("/api/vorgang/einstellungen"), einstellung), HttpStatusCode.OK);
        var nummern = new List<string>();
        foreach (var tag in new[] { 13, 14, 15 })
        {
            nummern.Add(S(await Betriebsmittel(av, new DateOnly(2027, 1, tag)), "nummer")!);
        }
        await Waechter(host).LaufAsync();
        Assert.Equal(3, await Zahl("eskalationsstufe = 0"));

        // Drei Wochen steht der Host. Danach steigt jede Aufgabe genau eine Stufe, nicht alle versäumten auf einmal.
        uhr.Jetzt += TimeSpan.FromDays(21);
        await Waechter(host).LaufAsync();
        Assert.Equal(3, await Zahl("true"));
        Assert.Equal(3, await Zahl($"eskalationsstufe = 1 and eskalations_rolle = '{Systemrollen.Kalkulator}'"));
        await Waechter(host).LaufAsync();
        Assert.Equal(3, await Zahl("eskalationsstufe = 1"));

        // Die nächste Stufe zählt ab dem Nachholen: 8 Arbeitsstunden = der nächste Tag um dieselbe Zeit. Danach ist die Kette zu Ende.
        uhr.Jetzt += TimeSpan.FromHours(23);
        await Waechter(host).LaufAsync();
        Assert.Equal(3, await Zahl("eskalationsstufe = 1"));
        uhr.Jetzt += TimeSpan.FromHours(1);
        await Waechter(host).LaufAsync();
        Assert.Equal(3, await Zahl("eskalationsstufe = 2"));
        uhr.Jetzt += TimeSpan.FromDays(30);
        await Waechter(host).LaufAsync();
        Assert.Equal(3, await Zahl("eskalationsstufe = 2"));

        // Der Administrator sieht sie jetzt als seine, die AV behält sie.
        Assert.Equal(nummern.Order(), (await Aufgaben(admin)).Select(a => S(a, "schluessel")).Order());
        Assert.Equal(3, (await Aufgaben(av)).Count);
        var verlauf = (await Get(av, $"{A}/{(await Aufgaben(av))[0].GetProperty("id").GetGuid()}")).GetProperty("verlauf").EnumerateArray().ToList();
        Assert.Equal(["Eskaliert", "Eskaliert", "Angelegt"], verlauf.Select(v => S(v, "art")));
        Assert.Equal("system (Fristenwächter)", S(verlauf[0], "wer"));
    }

    [DatenbankFact]
    public async Task Hintergrunddienst_folgt_einer_Aenderung_ohne_auf_den_Durchlauf_zu_warten()
    {
        await db.MandantAnlegenAsync("943");
        // Der regelmäßige Durchlauf käme erst in einer Stunde: was vorher geschieht, kommt vom Anstoß.
        await using var host = db.NeuerHost(new() { ["Vorgang:Waechter"] = "true", ["Vorgang:IntervallSekunden"] = "3600" });
        using var av = host.Als(Systemrollen.Arbeitsvorbereitung, "943");
        await Task.Delay(1500);
        var mittel = await Betriebsmittel(av, InTagen(3));
        var nummer = S(mittel, "nummer")!;
        await Warte(async () => await Aufgabe(av, nummer) is not null);
        await NeueFrist(av, mittel, null);
        await Warte(async () => await Aufgabe(av, nummer) is null);

        static async Task Warte(Func<Task<bool>> bis)
        {
            for (var i = 0; i < 100 && !await bis(); i++)
            {
                await Task.Delay(100);
            }
            Assert.True(await bis(), "Der Wächter hat nicht reagiert.");
        }
    }

    // ---------- Schalter ----------

    [DatenbankFact]
    public async Task Ausschalten_zieht_offene_Aufgaben_zurueck_Einschalten_oeffnet_sie_von_Hand_Erledigtes_bleibt()
    {
        await db.MandantAnlegenAsync("944");
        using var av = Av("944");
        using var admin = db.Client("944");
        var (eins, zwei) = (S(await Betriebsmittel(av, InTagen(1)), "nummer")!, S(await Betriebsmittel(av, InTagen(2)), "nummer")!);
        await Waechter(db.Factory).LaufAsync(abgleichen: true);
        var hand = (await Aufgabe(av, zwei))!.Value;
        await Post(av, $"{A}/{hand.GetProperty("id").GetGuid()}/erledigen", new { version = hand.GetProperty("version").GetInt32(), kommentar = "Mittel wird verschrottet." });

        async Task Schalten(bool aktiv)
        {
            var a = (await Get(admin, "/api/system/automatiken")).EnumerateArray().Single(x => S(x, "kennung") == Pruefung);
            var neu = await Lies(await admin.PutAsJsonAsync(U($"/api/system/automatiken/{Pruefung}"), new { aktiv, version = a.GetProperty("version").GetInt32() }), HttpStatusCode.OK);
            Assert.Equal(aktiv, neu.GetProperty("aktiv").GetBoolean());
            await Lies(await admin.PutAsJsonAsync(U($"/api/system/automatiken/{Pruefung}"), new { aktiv, version = 99 }), HttpStatusCode.Conflict);
            await Waechter(db.Factory).AbgleichenAsync("944", Pruefung, null);
        }

        await Schalten(false);
        Assert.Empty(await Aufgaben(av));
        Assert.Equal("Zurueckgezogen", S((await Aufgabe(av, eins, "&stand=Abgeschlossen&sicht=Gruppe"))!.Value, "status"));
        await Schalten(true);
        Assert.Equal([eins], (await Aufgaben(av)).Select(a => S(a, "schluessel")));
        // Andere Mandanten sind davon nicht berührt; die Schaltvorgänge stehen im Protokoll.
        Assert.Equal(["Geändert", "Angelegt"], (await Get(admin, $"/api/system/automatiken/{Pruefung}/aenderungen")).EnumerateArray().Select(p => S(p, "aktion")));
        using var demo = db.Client();
        Assert.Equal(0, (await Get(demo, "/api/system/automatiken")).EnumerateArray().Single(x => S(x, "kennung") == Pruefung).GetProperty("version").GetInt32());
        // Nur der Administrator schaltet.
        await Lies(await av.PutAsJsonAsync(U($"/api/system/automatiken/{Pruefung}"), new { aktiv = false, version = 2 }), HttpStatusCode.Forbidden);
        await Get(av, "/api/system/automatiken", HttpStatusCode.Forbidden);
    }

    // ---------- Rechte ----------

    [DatenbankFact]
    public async Task Ohne_Leserecht_am_Objekt_ist_die_Aufgabe_unsichtbar_auch_fuer_die_zustaendige_Rolle()
    {
        await db.MandantAnlegenAsync("945");
        using var av = Av("945");
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb, "945");
        using var ohneAlles = db.Factory.MitBerechtigungen("vorgang.aufgabe.sehen", "vorgang.alle.sehen");
        ohneAlles.DefaultRequestHeaders.Add(TestAnmeldung.MandantKopf, "945");
        await Betriebsmittel(av, InTagen(-1));
        await Waechter(db.Factory).LaufAsync(abgleichen: true);
        var id = (await Aufgaben(av)).Single().GetProperty("id").GetGuid();
        // Fehlgeleitet (z. B. Rolle verlor später ein Recht): die Datenbank sagt Vertrieb, das Objekt darf er nicht sehen.
        await db.AusfuehrenAsync($"update {{p}}vorgang.aufgabe set rolle = '{Systemrollen.Vertrieb}' where id = '{id}'");

        foreach (var client in new[] { vertrieb, ohneAlles })
        {
            Assert.Empty(await Aufgaben(client));
            Assert.Equal(0, (await Get(client, $"{A}?suche=pr%C3%BCfung")).GetProperty("gesamt").GetInt32());
            Assert.Equal((0, 0), Zaehler(await Get(client, $"{A}/zaehler")));
            await Get(client, $"{A}/{id}", HttpStatusCode.NotFound);
            await Get(client, $"{A}/{id}/aenderungen", HttpStatusCode.NotFound);
        }
        Assert.Empty((await Get(ohneAlles, $"{A}?sicht=Alle")).Zeilen());
        foreach (var aktion in new[] { "annehmen", "erledigen", "kommentar", "weitergeben", "zurueckstellen", "oeffnen" })
        {
            await Post(vertrieb, $"{A}/{id}/{aktion}", new { version = 1, kommentar = "x" }, HttpStatusCode.NotFound);
        }
        // „Alle“ ist ein eigenes Recht, Werker und „Nur lesen“ haben keinen Arbeitsvorrat.
        Assert.Equal("vorgang.alle.sehen", S(await Get(av, $"{A}?sicht=Alle", HttpStatusCode.Forbidden), "berechtigung"));
        using var werker = db.Factory.Als(Systemrollen.Werker, "945");
        await Get(werker, A, HttpStatusCode.Forbidden);
        using var admin = db.Client("945");
        Assert.Single((await Get(admin, $"{A}?sicht=Alle")).Zeilen());
    }

    private static (int, int) Zaehler(JsonElement z) => (z.GetProperty("offen").GetInt32(), z.GetProperty("ueberfaellig").GetInt32());

    [DatenbankFact]
    public async Task Geloeschtes_Objekt_verraet_keinen_Text_mehr_und_Mandanten_sind_getrennt()
    {
        await db.MandantAnlegenAsync("946");
        await db.MandantAnlegenAsync("947");
        using var av = Av("946");
        using var fremd = Av("947");
        var mittel = await Betriebsmittel(av, InTagen(1));
        await Waechter(db.Factory).LaufAsync(abgleichen: true);
        var a = (await Aufgaben(av)).Single();
        var id = a.GetProperty("id").GetGuid();
        Assert.Empty(await Aufgaben(fremd));
        await Get(fremd, $"{A}/{id}", HttpStatusCode.NotFound);
        await Post(fremd, $"{A}/{id}/annehmen", new { version = 1 }, HttpStatusCode.NotFound);

        await Lies(await av.DeleteAsync(U($"/api/ressourcen/betriebsmittel/{mittel.GetProperty("id").GetGuid()}")), HttpStatusCode.NoContent);
        var ohne = (await Aufgaben(av)).Single();
        Assert.Equal((null, null), (S(ohne, "objekt"), S(ohne, "text")));
        Assert.Empty((await Get(av, $"{A}/{id}")).GetProperty("verlauf").EnumerateArray());
        await Waechter(db.Factory).AbgleichenAsync("946", Pruefung, [S(mittel, "nummer")!]);
        Assert.Empty(await Aufgaben(av));
    }

    // ---------- Aktionen ----------

    [DatenbankFact]
    public async Task Annehmen_weitergeben_zurueckstellen_kommentieren_erledigen_mit_Verlauf()
    {
        await db.MandantAnlegenAsync("948");
        using var av = Av("948");
        await Betriebsmittel(av, InTagen(-3));
        await Waechter(db.Factory).LaufAsync(abgleichen: true);
        var a = (await Aufgaben(av)).Single();
        var pfad = $"{A}/{a.GetProperty("id").GetGuid()}";
        var version = a.GetProperty("version").GetInt32();
        async Task<JsonElement> Tun(string aktion, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK)
        {
            var r = await Post(av, $"{pfad}/{aktion}", inhalt, erwartet);
            if (erwartet == HttpStatusCode.OK)
            {
                version = r.GetProperty("aufgabe").GetProperty("version").GetInt32();
            }
            return r;
        }

        Assert.Equal((1, 1), Zaehler(await Get(av, $"{A}/zaehler")));
        var angenommen = (await Tun("annehmen", new { version })).GetProperty("aufgabe");
        Assert.Equal(("InArbeit", "test"), (S(angenommen, "status"), S(angenommen, "zustaendig")));
        // Veralteter Stand: Konflikt statt stillem Überschreiben.
        await Tun("erledigen", new { version = version - 1, kommentar = "x" }, HttpStatusCode.Conflict);

        // Weitergeben nur an jemanden, der Aufgabe und Objekt sehen darf.
        var empfaenger = await Get(av, $"{pfad}/empfaenger");
        var rollen = empfaenger.GetProperty("rollen").EnumerateArray().Select(r => r.GetString()).ToList();
        Assert.Contains(Systemrollen.Kalkulator, rollen);
        Assert.DoesNotContain(Systemrollen.Vertrieb, rollen);
        await Tun("weitergeben", new { version, rolle = Systemrollen.Vertrieb }, HttpStatusCode.BadRequest);
        await Tun("weitergeben", new { version, person = Guid.NewGuid() }, HttpStatusCode.BadRequest);
        await Tun("weitergeben", new { version }, HttpStatusCode.BadRequest);
        var weiter = (await Tun("weitergeben", new { version, rolle = Systemrollen.Arbeitsvorbereitung, kommentar = "Bitte Messraum fragen." })).GetProperty("aufgabe");
        Assert.Equal(("Offen", null), (S(weiter, "status"), S(weiter, "zustaendig")));

        // Zurückstellen: Pflichtgrund, Tag in der Zukunft; bis dahin zählt sie nicht.
        await Tun("zurueckstellen", new { version, bis = InTagen(7) }, HttpStatusCode.BadRequest);
        await Tun("zurueckstellen", new { version, bis = InTagen(0), kommentar = "x" }, HttpStatusCode.BadRequest);
        await Tun("zurueckstellen", new { version, bis = InTagen(7), kommentar = "Mittel ist beim Kalibrierdienst." });
        Assert.Equal((0, 0), Zaehler(await Get(av, $"{A}/zaehler")));
        Assert.Single((await Get(av, $"{A}?stand=Zurueckgestellt")).Zeilen());
        await db.AusfuehrenAsync("update {p}vorgang.aufgabe set wiedervorlage_am = now() - interval '1 minute' where mandant_nummer = '948'");
        Assert.Equal((1, 1), Zaehler(await Get(av, $"{A}/zaehler")));

        // Erledigt sich sonst selbst: von Hand nur mit Begründung; sie bleibt es dann auch.
        await Tun("kommentar", new { version = 0, kommentar = "Kommt Freitag zurück." });
        Assert.True((await Tun("erledigen", new { version }, HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("kommentar", out _));
        await Tun("erledigen", new { version, kommentar = "Prüfschein liegt vor." });
        await Waechter(db.Factory).AbgleichenAsync("948", Pruefung, null);
        Assert.Empty(await Aufgaben(av));
        await Tun("annehmen", new { version }, HttpStatusCode.BadRequest);
        await Tun("oeffnen", new { version });
        Assert.Single(await Aufgaben(av));

        Assert.Equal(["Geoeffnet", "Erledigt", "Kommentar", "Zurueckgestellt", "Weitergegeben", "Angenommen", "Angelegt"],
            (await Get(av, pfad)).GetProperty("verlauf").EnumerateArray().Select(v => S(v, "art")));
        Assert.Single((await Get(av, $"{A}?suche=pr%C3%BCfung")).Zeilen());
        Assert.Empty((await Get(av, $"{A}?suche=gibtesnicht")).Zeilen());
    }

    [DatenbankFact]
    public async Task Einstellung_neue_Rolle_nimmt_offene_Aufgaben_mit_und_wird_geprueft()
    {
        await db.MandantAnlegenAsync("949");
        using var av = Av("949");
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator, "949");
        using var admin = db.Client("949");
        await Betriebsmittel(av, InTagen(1));
        await Waechter(db.Factory).LaufAsync(abgleichen: true);
        await Get(av, "/api/vorgang/einstellungen", HttpStatusCode.Forbidden);

        var e = JsonNode.Parse((await Get(admin, "/api/vorgang/einstellungen")).GetRawText())!.AsObject();
        Assert.NotNull(e["letzterLauf"]);
        var typ = e["typen"]!.AsArray().Single(t => (string)t!["typ"]! == "ressourcen.pruefung.faellig")!;
        typ["rolle"] = Systemrollen.Vertrieb;
        typ["fristStunden"] = 0;
        e["arbeitsende"] = "07:10:00";
        var fehler = (await Lies(await admin.PutAsJsonAsync(U("/api/vorgang/einstellungen"), e), HttpStatusCode.BadRequest)).GetProperty("errors");
        Assert.Equal(["arbeitsende", "ressourcen.pruefung.faellig.fristStunden", "ressourcen.pruefung.faellig.rolle"], fehler.EnumerateObject().Select(f => f.Name).Order(StringComparer.Ordinal));

        typ["rolle"] = Systemrollen.Kalkulator;
        typ["fristStunden"] = 4;
        e["arbeitsende"] = "16:00:00";
        var neu = await Lies(await admin.PutAsJsonAsync(U("/api/vorgang/einstellungen"), e), HttpStatusCode.OK);
        Assert.Equal((1, "16:00:00"), (neu.GetProperty("version").GetInt32(), S(neu, "arbeitsende")));
        await Lies(await admin.PutAsJsonAsync(U("/api/vorgang/einstellungen"), e), HttpStatusCode.Conflict);
        Assert.Empty(await Aufgaben(av));
        Assert.Single(await Aufgaben(kalkulator));
        // Zurück zur Vorgabe: keine Abweichung mehr gespeichert.
        var zurueck = JsonNode.Parse(neu.GetRawText())!.AsObject();
        var t2 = zurueck["typen"]!.AsArray().Single(t => (string)t!["typ"]! == "ressourcen.pruefung.faellig")!;
        (t2["rolle"], t2["fristStunden"]) = (Systemrollen.Arbeitsvorbereitung, 16);
        await Lies(await admin.PutAsJsonAsync(U("/api/vorgang/einstellungen"), zurueck), HttpStatusCode.OK);
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from {p}vorgang.typeinstellung where mandant_nummer = '949'"));
        Assert.Single(await Aufgaben(av));
    }

    // ---------- Verträge ----------

    private async Task<T> ImMandant<T>(string mandant, Func<IServiceProvider, Task<T>> arbeit)
    {
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, mandant, "Test");
        return await arbeit(scope.ServiceProvider);
    }

    [DatenbankFact]
    public async Task Vertrag_legt_je_Anlass_nur_einmal_an_auch_gleichzeitig_und_erledigt()
    {
        await db.MandantAnlegenAsync("950");
        var auftrag = new Aufgabenauftrag("material.freigabe.offen", "50009999", "rueckfrage:1", "Toleranz klären") { FristTag = new DateOnly(2027, 2, 1), Rolle = Systemrollen.Kalkulator };
        Task<Guid> Anlegen(Aufgabenauftrag a) => ImMandant("950", sp => sp.GetRequiredService<IAufgaben>().AnlegenAsync(a));

        var ids = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Anlegen(auftrag)));
        Assert.Single(ids.Distinct());
        Assert.NotEqual(ids[0], await Anlegen(auftrag with { Anlass = "rueckfrage:2" }));
        Assert.Equal(2, await Zahl("mandant_nummer = '950'"));

        var offen = await ImMandant("950", sp => sp.GetRequiredService<IAufgaben>().OffeneAsync("material.freigabe.offen", ["50009999"]));
        Assert.Equal((2, Systemrollen.Kalkulator), (offen.Count, offen.First(o => o.Id == ids[0]).Rolle));
        Assert.Equal(new DateTime(2027, 2, 1, 15, 0, 0), offen.First(o => o.Id == ids[0]).Frist.LocalDateTime);

        Assert.Equal(1, await ImMandant("950", sp => sp.GetRequiredService<IAufgaben>().ErledigenAsync("material.freigabe.offen", "50009999", "rueckfrage:1", "Antwort liegt vor.")));
        Assert.Equal(1, await ImMandant("950", sp => sp.GetRequiredService<IAufgaben>().ErledigenAsync("material.freigabe.offen", "50009999", null, "Anfrage storniert.")));
        // Kommt derselbe Anlass wieder, öffnet sich dieselbe Aufgabe.
        Assert.Equal(ids[0], await Anlegen(auftrag));
        Assert.Equal(2, await Zahl("mandant_nummer = '950'"));
        // Der Abgleich der Automatik fasst Aufgaben nicht an, die ein Modul selbst angelegt hat.
        await Waechter(db.Factory).AbgleichenAsync("950", Freigabe, null);
        Assert.Equal(1, await Zahl("mandant_nummer = '950' and status = 'Offen'"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Anlegen(auftrag with { Typ = "gibt.es.nicht" }));
    }

    [DatenbankFact]
    public async Task Vorschlagsspeicher_haelt_einen_offenen_Vorschlag_und_die_erste_Entscheidung()
    {
        await db.MandantAnlegenAsync("951");
        var v = new Vorschlag(Freigabe, new Objektbezug("material", "Artikel", "50000004"), "werkstoff", "1.7225", "Text der Zeichnung", 0.8m);
        Task<Vorschlagsstand?> Vorschlagen(Vorschlag x) => ImMandant("951", sp => sp.GetRequiredService<IVorschlaege>().VorschlagenAsync(x));
        Task<Vorschlagsstand?> Entscheiden(Guid id, string? wert) => ImMandant("951", sp => sp.GetRequiredService<IVorschlaege>().EntscheidenAsync(id, wert));
        Task<IReadOnlyList<Vorschlagsstand>> Offene() => ImMandant("951", sp => sp.GetRequiredService<IVorschlaege>().OffeneAsync(v.Objekt));

        var gleiche = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Vorschlagen(v)));
        Assert.Single(gleiche.Select(g => g!.Id).Distinct());
        var neuer = (await Vorschlagen(v with { Wert = "1.7227" }))!;
        Assert.Equal([neuer.Id], (await Offene()).Select(o => o.Id));

        Assert.Equal((Vorschlagsentscheidung.Geaendert, "1.7220"), ((await Entscheiden(neuer.Id, "1.7220"))!.Entscheidung, "1.7220"));
        Assert.Equal((Vorschlagsentscheidung.Geaendert, "1.7220"), ((await Entscheiden(neuer.Id, null))!.Entscheidung, (await Entscheiden(neuer.Id, null))!.Endwert));
        var dritter = (await Vorschlagen(v))!;
        Assert.Equal(Vorschlagsentscheidung.Angenommen, (await Entscheiden(dritter.Id, "1.7225"))!.Entscheidung);
        Assert.Equal((Vorschlagsentscheidung.Abgelehnt, "system (Test)"), ((await Entscheiden((await Vorschlagen(v))!.Id, null)) is { } a ? (a.Entscheidung, a.EntschiedenVon) : default));
        Assert.Empty(await Offene());
        Assert.Null(await ImMandant("900", sp => sp.GetRequiredService<IVorschlaege>().EntscheidenAsync(dritter.Id, "x")));

        // Ausgeschaltet schlägt sie nichts mehr vor.
        using var admin = db.Client("951");
        await Lies(await admin.PutAsJsonAsync(U($"/api/system/automatiken/{Freigabe}"), new { aktiv = false, version = 0 }), HttpStatusCode.OK);
        Assert.Null(await Vorschlagen(v));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Vorschlagen(v with { Automatik = "gibt.es.nicht" }));
    }

    // ---------- Sitzung, Zurücksetzen ----------

    [DatenbankFact]
    public async Task Zaehler_der_echten_Sitzung_kennt_die_Rolle_und_Personen_stehen_zur_Wahl()
    {
        using var client = db.Anonym();
        await Post(client, "/api/system/anmeldung", new { anmeldename = "demo.av", passwort = "Demo-AV-900-Plan!" });
        await Waechter(db.Factory).LaufAsync(abgleichen: true);
        Assert.True(Zaehler(await Get(client, $"{A}/zaehler")).Item1 >= 2);
        var a = (await Aufgabe(client, "PM-00001"))!.Value;
        var empfaenger = await Get(client, $"{A}/{a.GetProperty("id").GetGuid()}/empfaenger");
        var personen = empfaenger.GetProperty("personen").EnumerateArray().Select(p => S(p, "name")).ToList();
        Assert.Contains("Demo Arbeitsvorbereitung", personen);
        Assert.DoesNotContain("Demo Vertrieb", personen);
        var angenommen = await Post(client, $"{A}/{a.GetProperty("id").GetGuid()}/annehmen", new { version = a.GetProperty("version").GetInt32() });
        Assert.Equal("Demo Arbeitsvorbereitung", S(angenommen.GetProperty("aufgabe"), "zustaendig"));
        // Für Kollegen derselben Rolle ist sie vergeben, aber in der Gruppe noch zu sehen (Vertretung).
        using var kollege = Av();
        Assert.Null(await Aufgabe(kollege, "PM-00001"));
        Assert.NotNull(await Aufgabe(kollege, "PM-00001", "&sicht=Gruppe"));
        // Der Zähler fragt von selbst nach und hält die gleitende Sitzung nicht am Leben; jede andere Anfrage erneuert sie hier.
        using var liste = await client.GetAsync(U(A));
        Assert.True(liste.Headers.Contains("Set-Cookie"));
        using var zaehler = await client.GetAsync(U($"{A}/zaehler"));
        Assert.False(zaehler.Headers.Contains("Set-Cookie"));
    }

    [DatenbankFact]
    public async Task Zuruecksetzen_leert_den_Demomandanten_und_der_Waechter_baut_die_Demoaufgaben_neu_auf()
    {
        await using var fixture = new Eigene();
        await fixture.Db.InitializeAsync();
        using var admin = fixture.Db.Client();
        var waechter = Waechter(fixture.Db.Factory);
        await waechter.LaufAsync(abgleichen: true);
        var vorher = (await Aufgaben(admin, "&sicht=Alle")).Select(a => S(a, "schluessel")).Order().ToList();
        // 3000001 wartet auf den Termin der Arbeitsvorbereitung, 500002 ist das abgelaufene Kundenblatt aus den Demodaten der Preise. Fertigungsauftrag 4000002 wartet auf die Freigabe, WK-000001 und WK-000010 haben den Meldebestand erreicht.
        // Die Demofragen an 3000003 und 4000001 liegen bei der Arbeitsvorbereitung, die aus der Werkstatt auch beim Meister zur Kenntnis.
        // Aus der Qualität: ein offener Befund, eine beantragte Sonderfreigabe, die Demoreklamation mit ihrer Frist und zwei Maßnahmen dazu.
        Assert.Equal(["3000001", "3000003", "4000001", "4000001", "4000002", "50000001", "50000005", "500002", "BM-00006", "PM-00001", "PM-00002", "PM-00004", "PM-00008", $"QB-{Betriebsuhr.Heute().Year}-00002", $"QB-{Betriebsuhr.Heute().Year}-00003", $"QR-{Betriebsuhr.Heute().Year}-00001", $"QR-{Betriebsuhr.Heute().Year}-00001", $"QR-{Betriebsuhr.Heute().Year}-00001", "WK-000001", "WK-000010"], vorher);
        await Betriebsmittel(admin, InTagen(1));
        await waechter.LaufAsync(abgleichen: true);
        await Post(admin, "/api/system/demo/zuruecksetzen", new { });
        // Nur die Demofragen kommen mit den Demodaten, alles andere erst vom Wächter.
        Assert.Equal(["3000003", "4000001", "4000001"], (await Aufgaben(admin, "&sicht=Alle")).Select(a => S(a, "schluessel")).Order());
        await waechter.LaufAsync(abgleichen: true);
        Assert.Equal(vorher, (await Aufgaben(admin, "&sicht=Alle")).Select(a => S(a, "schluessel")).Order());
    }

    /// <summary>Eigene Schemas für den Test, der den ganzen Demomandanten zurücksetzt.</summary>
    private sealed class Eigene : IAsyncDisposable
    {
        public DatenbankFixture Db { get; } = new();

        public async ValueTask DisposeAsync() => await Db.DisposeAsync();
    }
}
