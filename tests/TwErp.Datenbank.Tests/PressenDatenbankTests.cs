using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using TwErp.Kalkulation;
using TwErp.Kernel.Sicherheit;
using TwErp.Ressourcen;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Pressen (CR02), Pressformen (CF01), Presszeiten und Auskunft (OP4P), Zusatzpaket „Pressen“ und die Formate in KA31 gegen PostgreSQL.</summary>
public sealed class PressenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Z = "/api/ressourcen/presszeiten";
    private const string Plaetze = "/api/ressourcen/arbeitsplaetze";
    private const string Mittel = "/api/ressourcen/betriebsmittel";
    private const string Paket = "/api/system/demo/zusatz/pressen";

    private static readonly string[] NurSehen = [RessourcenBerechtigungen.ArbeitsplatzSehen];
    private static readonly string[] NurKalender = [RessourcenBerechtigungen.KalenderSehen];

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Lies(Task<HttpResponseMessage> anfrage, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        using var antwort = await anfrage;
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.StatusCode}: {text}");
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static decimal? D(JsonNode n, string feld) => n[feld]?.GetValue<decimal>();

    private static string[] Fehler(JsonNode antwort) => [.. antwort["errors"]!.AsObject().Select(f => f.Key).Order(StringComparer.Ordinal)];

    private static JsonObject Zeit(decimal von, decimal bis, string? presse = null, decimal heizen = 22) => new()
    {
        ["werkstoff"] = "PE1000",
        ["presse"] = presse,
        ["dickeVonMm"] = von,
        ["dickeBisMm"] = bis,
        ["vorbereitungMin"] = 15,
        ["heizenMin"] = heizen,
        ["haltenMin"] = 11,
        ["kuehlenMin"] = 33,
        ["entnahmeMin"] = 15,
    };

    private static JsonObject Mit(JsonNode o, string feld, JsonNode? wert)
    {
        var neu = o.DeepClone().AsObject();
        neu[feld] = wert;
        return neu;
    }

    private async Task<HttpClient> Demo(string mandant)
    {
        await db.MandantAnlegenAsync(mandant, demo: true);
        var client = db.Client(mandant);
        // Grundstamm samt Werkstoffen; ein neuer Demomandant ist leer.
        using var antwort = await client.PostAsync(U("/api/system/demo/zuruecksetzen"), null);
        Assert.True(antwort.IsSuccessStatusCode, await antwort.Content.ReadAsStringAsync());
        return client;
    }

    private static Task<JsonNode> Auskunft(HttpClient client, string frage) => Lies(client.GetAsync(U($"{Z}/auskunft?werkstoff=PE1000&{frage}")));

    private static List<string> Geeignet(JsonNode auskunft) =>
        [.. auskunft["pressen"]!.AsArray().Where(p => p!["geeignet"]!.GetValue<bool>()).Select(p => p!["presse"]!.ToString())];

    /// <summary>Alle Pakete aus SCC4 zusammen: Die Reihenfolge ist egal, ein zweiter Durchgang legt nichts an, und nach dem Zurücksetzen geht alles von vorn.</summary>
    [DatenbankFact]
    public async Task Alle_Zusatzpakete_nacheinander_doppelt_und_in_jeder_Reihenfolge()
    {
        string[] pakete = ["lagerplatten", "saege-hobel", "pressen"];
        string[][] folgen = [pakete, [.. pakete.Reverse()]];
        var staende = new List<(int Lagerplatten, int Saege, int Pressen, int Plaetze, int Formate)>();
        foreach (var (folge, i) in folgen.Select((f, i) => (f, i)))
        {
            using var client = await Demo($"{925 + i}");
            Assert.Equal(pakete.Order(StringComparer.Ordinal), (await Lies(client.GetAsync(U("/api/system/demo/zusatz")))).AsArray().Select(p => p!["kennung"]!.ToString()).Order(StringComparer.Ordinal));
            for (var runde = 0; runde < 2; runde++)
            {
                var erste = await Anlegen(client, folge);
                Assert.All(erste.Values, e => Assert.True(e.Angelegt > 0 && e.Hinweise == 0, $"{e}"));
                var zweite = await Anlegen(client, folge);
                Assert.All(zweite, e => Assert.Equal((e.Key, 0, erste[e.Key].Angelegt + erste[e.Key].Vorhanden, 0), (e.Key, e.Value.Angelegt, e.Value.Vorhanden, e.Value.Hinweise)));
                var stamm = await Lies(client.GetAsync(U("/api/kalkulation/verschnitt/stamm")));
                Assert.Equal(["6101", "6102"], stamm["saegen"]!.AsArray().Select(s => s!["nummer"]!.ToString()));
                staende.Add((erste["lagerplatten"].Angelegt, erste["saege-hobel"].Angelegt, erste["pressen"].Angelegt, (await Lies(client.GetAsync(U(Plaetze)))).AsArray().Count, stamm["pressformate"]!.AsArray().Count));
                await Lies(client.PostAsync(U("/api/system/demo/zuruecksetzen"), null));
            }
        }
        Assert.Single(staende.Distinct());
        Assert.Equal((3, 9, 3), (staende[0].Saege, staende[0].Pressen, staende[0].Formate));

        static async Task<Dictionary<string, (int Angelegt, int Vorhanden, int Hinweise)>> Anlegen(HttpClient client, string[] folge)
        {
            var o = new Dictionary<string, (int, int, int)>();
            foreach (var p in folge)
            {
                var e = await Lies(client.PostAsync(U($"/api/system/demo/zusatz/{p}"), null));
                o[p] = (e["angelegt"]!.GetValue<int>(), e["vorhanden"]!.GetValue<int>(), e["hinweise"]!.AsArray().Count);
            }
            return o;
        }
    }

    [DatenbankFact]
    public async Task Zusatzpaket_legt_drei_Pressen_an_und_ueber_100_mm_geht_nur_die_4x2()
    {
        using var client = await Demo("921");
        var ergebnis = await Lies(client.PostAsync(U(Paket), null));
        Assert.Equal((9, 0, 0), (ergebnis["angelegt"]!.GetValue<int>(), ergebnis["vorhanden"]!.GetValue<int>(), ergebnis["hinweise"]!.AsArray().Count));
        ergebnis = await Lies(client.PostAsync(U(Paket), null));
        Assert.Equal((0, 9), (ergebnis["angelegt"]!.GetValue<int>(), ergebnis["vorhanden"]!.GetValue<int>()));

        var stand = await Lies(client.GetAsync(U(Z)));
        Assert.Equal(3, stand["zeilen"]!.AsArray().Count);
        Assert.All(stand["zeilen"]!.AsArray(), z => Assert.Equal("Beispiel, kein Richtwert", z!["bemerkung"]!.ToString()));
        Assert.Empty(stand["luecken"]!.AsArray());
        // 20 + 10 + 20 + 10 = 60 min; zwei Etagen 30, eine Etage 60 min je Platte.
        Assert.Equal(60m, D(stand["zeilen"]![0]!, "zyklusMin"));
        Assert.Equal([30m, 30m, 60m], stand["zeilen"]![0]!["jePlatte"]!.AsArray().Select(p => D(p!, "minuten")!.Value));

        Assert.Equal(["5101", "5201", "5301"], Geeignet(await Auskunft(client, "dicke=100&gehobelt=false")));
        Assert.Equal(["5301"], Geeignet(await Auskunft(client, "dicke=100.1&gehobelt=false")));
        Assert.Equal(["5101", "5201", "5301"], Geeignet(await Auskunft(client, "dicke=98&gehobelt=true")));
        var dick = await Auskunft(client, "dicke=99&gehobelt=true");
        Assert.Equal((101m, null, 2m), (D(dick, "rohdickeMm")!.Value, D(dick, "rohdickeBisMm"), D(dick, "hobelzugabeMm")));
        Assert.Equal(["5301"], Geeignet(dick));
        Assert.Equal((210m, 210m), (D(dick["pressen"]![0]!, "zyklusMin"), D(dick["pressen"]![0]!, "jePlatteMin")));
        Assert.Equal(24m, D(await Auskunft(client, "dicke=20"), "rohdickeBisMm"));
        Assert.Equal(["5101", "5201"], Geeignet(await Auskunft(client, "dicke=20&laenge=2000&breite=6000")));
        Assert.Empty(Geeignet(await Auskunft(client, "dicke=120&laenge=6000&breite=2000")));

        // Hobelzugabe aus OMB2.
        var vorgaben = (await Lies(client.GetAsync(U("/api/material/zuschnittvorgaben"))))["vorgaben"]!;
        await Lies(client.PutAsJsonAsync(U("/api/material/zuschnittvorgaben"), Mit(Mit(vorgaben, "hobelzugabeMm", 4), "version", 0)));
        Assert.Equal(["5301"], Geeignet(await Auskunft(client, "dicke=97&gehobelt=true")));

        // KA31 bietet die Formate an, das größte zuerst; eine Form in Wartung fällt weg.
        var formate = (await Lies(client.GetAsync(U("/api/kalkulation/verschnitt/stamm"))))["pressformate"]!.AsArray();
        Assert.Equal([(12_250, 2_080, 100m), (6_140, 2_080, 100m), (4_140, 2_080, 200m)],
            formate.Select(f => (f!["laengeMm"]!.GetValue<int>(), f["breiteMm"]!.GetValue<int>(), D(f, "dickeBisMm")!.Value)));
        // Besäumrand: an der Form gepflegt, sonst die Vorgabe aus OMB2.
        Assert.All(formate, f => Assert.Equal(15m, D(f!, "besaeumrandMm")));
        var form = (await Lies(client.GetAsync(U($"{Mittel}?art=Pressform&arbeitsplatz=5101")))).AsArray().Single()!;
        form = await Lies(client.PutAsJsonAsync(U($"{Mittel}/{form["id"]}"), Mit(form, "besaeumrandMm", 17.5m)));
        Assert.Equal(17.5m, D((await Lies(client.GetAsync(U("/api/kalkulation/verschnitt/stamm"))))["pressformate"]![0]!, "besaeumrandMm"));
        await Lies(client.PutAsJsonAsync(U($"{Mittel}/{form["id"]}"), Mit(form, "status", "Wartung")));
        Assert.Equal(2, (await Lies(client.GetAsync(U("/api/kalkulation/verschnitt/stamm"))))["pressformate"]!.AsArray().Count);
        var lang = (await Auskunft(client, "dicke=20"))["pressen"]!.AsArray().Single(p => p!["presse"]!.ToString() == "5101")!;
        Assert.Contains("in Wartung", lang["gruende"]![0]!.ToString(), StringComparison.Ordinal);

        // Zurücksetzen räumt die Presszeiten mit ab.
        using var zurueck = await client.PostAsync(U("/api/system/demo/zuruecksetzen"), null);
        Assert.True(zurueck.IsSuccessStatusCode);
        Assert.Empty((await Lies(client.GetAsync(U(Z))))["zeilen"]!.AsArray());
    }

    [DatenbankFact]
    public async Task Presszeiten_pflegen_ohne_Ueberlappung_mit_Luecken_Version_und_Protokoll()
    {
        using var client = await Demo("922");
        await Lies(client.PostAsync(U(Paket), null));
        foreach (var alt in (await Lies(client.GetAsync(U(Z))))["zeilen"]!.AsArray())
        {
            await Lies(client.DeleteAsync(U($"{Z}/{alt!["id"]}?version=1")), HttpStatusCode.NoContent);
        }

        var a = await Lies(client.PostAsJsonAsync(U(Z), Zeit(20, 50)), HttpStatusCode.Created);
        // 22 + 11 + 33 + 15 = 81 min, 81 ÷ 2 Etagen = 40,5 min.
        Assert.Equal((81m, 40.5m), (D(a, "zyklusMin"), D(a["jePlatte"]![0]!, "minuten")));
        Assert.Equal(["dickeVonMm"], Fehler(await Lies(client.PostAsJsonAsync(U(Z), Zeit(50, 80)), HttpStatusCode.BadRequest)));
        var b = await Lies(client.PostAsJsonAsync(U(Z), Zeit(50.1m, 80)), HttpStatusCode.Created);
        // Eine eigene Zeile der Presse darf daneben stehen und geht vor: 40 + 11 + 33 + 15 = 99.
        await Lies(client.PostAsJsonAsync(U(Z), Zeit(20, 30, "5101", 40)), HttpStatusCode.Created);
        var pressen = (await Auskunft(client, "dicke=25"))["pressen"]!.AsArray().ToDictionary(p => p!["presse"]!.ToString(), p => D(p!, "zyklusMin"));
        Assert.Equal((99m, 81m), (pressen["5101"], pressen["5201"]));

        var luecken = (await Lies(client.GetAsync(U(Z))))["luecken"]!.AsArray().ToDictionary(l => l!["presse"]!.ToString(),
            l => l!["bereiche"]!.AsArray().Select(x => (D(x!, "vonMm")!.Value, D(x!, "bisMm")!.Value)).ToArray());
        Assert.Equal([(10m, 19.9m), (80.1m, 100m)], luecken["5101"]);
        Assert.Equal([(10m, 19.9m), (80.1m, 200m)], luecken["5301"]);

        // Beim Ändern zählt die eigene Zeile nicht, die Nachbarn schon; die alte Version wird abgewiesen.
        var pfad = $"{Z}/{a["id"]}";
        Assert.Equal(["dickeVonMm"], Fehler(await Lies(client.PutAsJsonAsync(U(pfad), Mit(Zeit(20, 50.1m), "version", 1)), HttpStatusCode.BadRequest)));
        Assert.Equal(2, (await Lies(client.PutAsJsonAsync(U(pfad), Mit(Zeit(10, 50), "version", 1))))["version"]!.GetValue<int>());
        Assert.Equal(2, (await Lies(client.PutAsJsonAsync(U(pfad), Mit(Zeit(10, 50), "version", 1)), HttpStatusCode.Conflict))["aktuelleVersion"]!.GetValue<int>());
        Assert.NotEmpty((await Lies(client.GetAsync(U($"{pfad}/aenderungen")))).AsArray());

        Assert.Equal(["werkstoff"], Fehler(await Lies(client.PostAsJsonAsync(U(Z), Mit(Zeit(200, 210), "werkstoff", "GIBTSNICHT")), HttpStatusCode.BadRequest)));
        Assert.Equal(["presse"], Fehler(await Lies(client.PostAsJsonAsync(U(Z), Zeit(200, 210, "2101")), HttpStatusCode.BadRequest)));
        Assert.Equal(["dicke", "breite", "werkstoff"], Fehler(await Lies(client.GetAsync(U($"{Z}/auskunft?dicke=0&laenge=100")), HttpStatusCode.BadRequest)).OrderBy(f => f.Length));

        // Zwei gleichzeitige Zeilen, die sich überlappen: nur eine bleibt.
        var antworten = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => client.PostAsJsonAsync(U(Z), Zeit(100 + i, 120 + i))));
        Assert.Equal(1, antworten.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(3, antworten.Count(r => r.StatusCode == HttpStatusCode.BadRequest));

        // Werkstoff und Presse mit Presszeiten lassen sich nicht löschen.
        var werkstoff = await Lies(client.PostAsJsonAsync(U("/api/material/werkstoffe"), new JsonObject
        {
            ["nummer"] = "T-PRESS",
            ["bezeichnung"] = "Kunststoff ohne Artikel",
            ["art"] = "Kunststoff",
            ["dichteGcm3"] = 0.95m,
            ["zerspanungsgruppe"] = "KW",
        }), HttpStatusCode.Created);
        await Lies(client.PostAsJsonAsync(U(Z), Mit(Zeit(20, 50), "werkstoff", "T-PRESS")), HttpStatusCode.Created);
        Assert.Contains("OP4P", (await Lies(client.DeleteAsync(U($"/api/material/werkstoffe/{werkstoff["id"]}")), HttpStatusCode.Conflict))["detail"]!.ToString(), StringComparison.Ordinal);
        var presse = (await Lies(client.GetAsync(U($"{Plaetze}?nummer=5101")))).AsArray().Single()!;
        Assert.Contains("OP4P", (await Lies(client.DeleteAsync(U($"{Plaetze}/{presse["id"]}")), HttpStatusCode.Conflict))["detail"]!.ToString(), StringComparison.Ordinal);
        Assert.NotNull(b["id"]);
    }

    [DatenbankFact]
    public async Task Pressform_traegt_das_Format_und_gehoert_zu_einer_Presse()
    {
        using var client = await Demo("923");
        await Lies(client.PostAsync(U(Paket), null));
        var form = new JsonObject { ["bezeichnung"] = "Form 5", ["art"] = "Pressform", ["status"] = "Verfuegbar", ["eigentum"] = "Eigen", ["arbeitsplatz"] = "2101" };
        Assert.Equal(["arbeitsplatz", "formatBreiteMm", "formatLaengeMm"], Fehler(await Lies(client.PostAsJsonAsync(U(Mittel), form), HttpStatusCode.BadRequest)));
        var gut = Mit(Mit(Mit(form, "arbeitsplatz", "5301"), "formatLaengeMm", 5100), "formatBreiteMm", 2080);
        var angelegt = await Lies(client.PostAsJsonAsync(U(Mittel), gut), HttpStatusCode.Created);
        Assert.Equal((5100, 2080, "Pressform"), (angelegt["formatLaengeMm"]!.GetValue<int>(), angelegt["formatBreiteMm"]!.GetValue<int>(), angelegt["artText"]!.ToString()));
        // Andere Arten tragen kein Format.
        angelegt = await Lies(client.PutAsJsonAsync(U($"{Mittel}/{angelegt["id"]}"), Mit(angelegt, "besaeumrandMm", 20)));
        var andere = await Lies(client.PutAsJsonAsync(U($"{Mittel}/{angelegt["id"]}"), Mit(angelegt, "art", "Form")));
        Assert.Null(andere["besaeumrandMm"]);
        Assert.Null(andere["formatLaengeMm"]);

        var presse = (await Lies(client.GetAsync(U($"{Plaetze}?nummer=5301")))).AsArray().Single()!;
        Assert.Equal((1, 10m, 200m), (presse["pressEtagen"]!.GetValue<int>(), D(presse, "pressDickeVonMm")!.Value, D(presse, "pressDickeBisMm")!.Value));
        var geaendert = await Lies(client.PutAsJsonAsync(U($"{Plaetze}/{presse["id"]}"), Mit(presse, "pressEtagen", 3)));
        Assert.Equal(3, geaendert["pressEtagen"]!.GetValue<int>());
    }

    [DatenbankFact]
    public async Task Rechte_gelten_am_Server_und_Mandanten_sind_getrennt()
    {
        using var leser = db.Factory.MitBerechtigungen(NurSehen);
        using var fremd = db.Factory.MitBerechtigungen(NurKalender);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var angelegt = await Lies(av.PostAsJsonAsync(U(Z), Zeit(300, 310)), HttpStatusCode.Created);
        await Lies(leser.GetAsync(U(Z)));
        await Lies(leser.GetAsync(U($"{Z}/auskunft?werkstoff=PE1000&dicke=20")));
        await Lies(leser.PostAsJsonAsync(U(Z), Zeit(400, 410)), HttpStatusCode.Forbidden);
        await Lies(leser.PutAsJsonAsync(U($"{Z}/{angelegt["id"]}"), Zeit(400, 410)), HttpStatusCode.Forbidden);
        await Lies(leser.DeleteAsync(U($"{Z}/{angelegt["id"]}")), HttpStatusCode.Forbidden);
        await Lies(fremd.GetAsync(U(Z)), HttpStatusCode.Forbidden);
        await Lies(fremd.GetAsync(U($"{Z}/auskunft?werkstoff=PE1000&dicke=20")), HttpStatusCode.Forbidden);
        // Ohne Pressen mit Dickenbereich zeigt die Pflege die Lücken zwischen den Zeilen; hier gibt es keine.
        Assert.Empty((await Lies(leser.GetAsync(U(Z))))["luecken"]!.AsArray());

        await db.MandantAnlegenAsync("924");
        using var anderer = db.Client("924");
        Assert.Empty((await Lies(anderer.GetAsync(U(Z))))["zeilen"]!.AsArray());
        await Lies(anderer.DeleteAsync(U($"{Z}/{angelegt["id"]}")), HttpStatusCode.NotFound);
        using var anonym = db.Anonym();
        await Lies(anonym.GetAsync(U(Z)), HttpStatusCode.Unauthorized);
        using var kalkulator = db.Factory.MitBerechtigungen(KalkulationBerechtigungen.VerschnittRechnen);
        Assert.Empty((await Lies(kalkulator.GetAsync(U("/api/kalkulation/verschnitt/stamm"))))["pressformate"]!.AsArray());
    }
}
