using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Zusatzpaket „Lagerplatten“ (SCC4 „Testdaten ergänzen“) gegen PostgreSQL. Eigene Fixture, je Test ein eigener Demomandant.</summary>
public sealed class LagerplattenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Paket = "/api/system/demo/zusatz";
    private const string A = "/api/material/artikel";
    private const string W = "/api/material/werkstoffe";
    private const int Alle = 377;

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static string? T(JsonElement e, string feld) => e.GetProperty(feld).ValueKind == JsonValueKind.Null ? null : e.GetProperty(feld).ToString();

    private static async Task<JsonElement> Lies(Task<HttpResponseMessage> anfrage, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        using var antwort = await anfrage;
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.StatusCode}: {text}");
        using var dokument = JsonDocument.Parse(text);
        return dokument.RootElement.Clone();
    }

    private static async Task<(int Angelegt, int Vorhanden, List<string> Hinweise)> Anlegen(HttpClient client)
    {
        var e = await Lies(client.PostAsync(U($"{Paket}/lagerplatten"), null));
        return (e.GetProperty("angelegt").GetInt32(), e.GetProperty("vorhanden").GetInt32(), [.. e.GetProperty("hinweise").EnumerateArray().Select(x => x.GetString()!)]);
    }

    private static async Task<List<JsonElement>> Platten(HttpClient client)
    {
        var alle = new List<JsonElement>();
        for (var seite = 1; ; seite++)
        {
            var zeilen = (await Lies(client.GetAsync(U($"{A}?art=Eigenhalbzeug&groesse=200&seite={seite}")))).Zeilen().ToList();
            alle.AddRange(zeilen);
            if (zeilen.Count < 200)
            {
                return alle;
            }
        }
    }

    private async Task<HttpClient> Demo(string mandant)
    {
        await db.MandantAnlegenAsync(mandant, demo: true);
        return db.Client(mandant);
    }

    /// <summary>„PE 1000 schwarz 20“: Alles wird gefunden wie bisher, die 20 mm dicken stehen vorn; wer selbst sortiert, bekommt seine Reihenfolge.</summary>
    [DatenbankFact]
    public async Task Suche_mit_Mass_stellt_genau_dieses_Mass_nach_vorn()
    {
        using var client = await Demo("918");
        await Anlegen(client);
        async Task<List<JsonElement>> Suche(string text, string zusatz = "") => [.. (await Lies(client.GetAsync(U($"{A}?groesse=200&suche={Uri.EscapeDataString(text)}{zusatz}")))).Zeilen()];
        static decimal? Mass(JsonElement e, string feld) => e.GetProperty(feld).ValueKind == JsonValueKind.Null ? null : e.GetProperty(feld).GetDecimal();
        static bool Vorn(List<JsonElement> l, Func<JsonElement, bool> passt) => l.Exists(e => passt(e)) && l.Exists(e => !passt(e)) && l.TakeWhile(passt).Count() == l.Count(passt);
        static bool Dicke20(JsonElement e) => Mass(e, "mass1") == 20;

        var ohneMass = (await Suche("PE 1000 schwarz")).ConvertAll(e => T(e, "nummer"));
        Assert.Equal(ohneMass.Order(StringComparer.Ordinal), ohneMass);
        var nachNummer = await Suche("PE 1000 schwarz 20", "&sortierung=nummer");
        Assert.False(Vorn(nachNummer, Dicke20));
        foreach (var text in new[] { "PE 1000 schwarz 20", "PE1000 schwarz 20" })
        {
            var treffer = await Suche(text);
            Assert.True(Vorn(treffer, Dicke20), text);
            Assert.Equal(nachNummer.Select(e => T(e, "nummer")).Order(StringComparer.Ordinal), treffer.Select(e => T(e, "nummer")).Order(StringComparer.Ordinal));
        }
        foreach (var text in new[] { "PE 1000 schwarz 20 mm", "20mm" })
        {
            Assert.True(Dicke20((await Suche(text))[0]), text);
        }
        Assert.True(Mass((await Suche("2050x1020"))[0], "laenge") == 2050 && Mass((await Suche("2050x1020"))[0], "breite") == 1020);

        // Über Seiten hinweg fehlt nichts und nichts steht doppelt da.
        List<string?> seiten = [];
        for (var seite = 1; seiten.Count < nachNummer.Count; seite++)
        {
            var zeilen = (await Lies(client.GetAsync(U($"{A}?groesse=20&seite={seite}&suche=PE%201000%20schwarz%2020")))).Zeilen().Select(e => T(e, "nummer")).ToList();
            Assert.NotEmpty(zeilen);
            seiten.AddRange(zeilen);
        }
        Assert.Equal((await Suche("PE 1000 schwarz 20")).Select(e => T(e, "nummer")), seiten);
    }

    [DatenbankFact]
    public async Task Im_Demomandanten_ergaenzt_das_Paket_375_Platten_und_beim_zweiten_Mal_keine()
    {
        using var client = db.Client();
        var vorher = await Platten(client);
        Assert.Contains("lagerplatten", (await Lies(client.GetAsync(U(Paket)))).EnumerateArray().Select(z => T(z, "kennung")));

        // PE 1000 natur und PE 1000 schwarz aus Regenerat, je 20 mm in 3050 × 1250, sind schon Demoartikel (30000001, 30000003).
        var uhr = Stopwatch.StartNew();
        var (angelegt, vorhanden, hinweise) = await Anlegen(client);
        var erster = uhr.Elapsed;
        Assert.Empty(hinweise);
        Assert.Equal((Alle - 2, 2), (angelegt, vorhanden));

        var platten = await Platten(client);
        var bekannt = vorher.Select(p => T(p, "nummer")).ToHashSet();
        var neue = platten.Where(p => !bekannt.Contains(T(p, "nummer"))).ToList();
        Assert.Equal(Alle - 2, neue.Count);
        Assert.All(vorher, p => Assert.Equal(p.GetRawText(), platten.Single(x => T(x, "nummer") == T(p, "nummer")).GetRawText()));
        Assert.Equal(neue.Count, neue.Select(p => T(p, "bezeichnung")).Distinct().Count());
        Assert.All(neue, p =>
        {
            Assert.Matches("^3[0-9]{7}$", T(p, "nummer")!);
            Assert.Equal(("Eigenhalbzeug", "pressplatte", "Platte", "Gehobelt", "Freigegeben", true),
                (T(p, "art"), T(p, "vorlage"), T(p, "form"), T(p, "oberflaeche"), T(p, "status"), p.GetProperty("chargenpflichtig").GetBoolean()));
            Assert.StartsWith("Platte P", T(p, "bezeichnung"), StringComparison.Ordinal);
        });
        // Anzahl je Werkstoff, von Hand aus der Liste gezählt; zwei PE-1000-Platten gab es schon.
        Assert.Equal([("PE-GEMISCHT", 24), ("PE1000", 179), ("PE500", 102), ("PE9000", 56), ("PP-H", 14)],
            neue.GroupBy(p => T(p, "werkstoff")!).Select(g => (g.Key, g.Count())).OrderBy(g => g.Key, StringComparer.Ordinal));

        // Er legt nichts an und darf nicht viel länger brauchen als der erste; jede Platte mit jeder verglichen, war es mehr als das Sechsfache.
        // Bis zu drei Versuche, denn ein beschäftigter Rechner trifft mal den ersten, mal den zweiten Klick.
        List<TimeSpan> weitere = [];
        while (weitere.Count < 3 && !weitere.Exists(d => d < 3 * erster))
        {
            uhr.Restart();
            var (nochmal, schonDa, _) = await Anlegen(client);
            weitere.Add(uhr.Elapsed);
            Assert.Equal((0, Alle), (nochmal, schonDa));
        }
        Assert.True(weitere[^1] < 3 * erster, $"Weitere Klicks dauerten {string.Join("; ", weitere.Select(d => $"{d.TotalSeconds:N1} s"))}, der erste {erster.TotalSeconds:N1} s.");
        Assert.Equal(platten.Count, (await Platten(client)).Count);
    }

    /// <summary>
    /// Gewicht = Länge × Breite × Dicke × Dichte, von Hand:
    /// PE 1000 natur 2,05 m × 1,02 m × 0,010 m = 0,02091 m³ × 930 kg/m³ = 19,4463 kg;
    /// PE 500 natur 3,05 × 1,25 × 0,050 = 0,190625 m³ × 950 = 181,09375 kg;
    /// gemischt 2,05 × 1,02 × 0,020 = 0,04182 m³ × 940 (Annahme) = 39,3108 kg;
    /// PE 1000 leitfähig 2,05 × 1,02 × 0,008 = 0,016728 m³ × 930 (Annahme) = 15,55704 kg;
    /// PE 1000 schwarz-bunt 0,04182 m³ × 950 = 39,729 kg; PP-H grau 2,05 × 1,02 × 0,015 = 0,031365 m³ × 920 = 28,8558 kg (eigene Dichte der Sorte).
    /// </summary>
    [DatenbankFact]
    public async Task Bezeichnung_Einordnung_und_Gewicht_folgen_den_vorhandenen_Regeln()
    {
        using var client = await Demo("961");
        // Leerer Demomandant: Das Paket bringt Werkstoffe und Sorten selbst mit.
        Assert.Equal((Alle, 0), await Anlegen(client) is var e ? (e.Angelegt, e.Vorhanden) : default);
        var platten = await Platten(client);
        foreach (var (bezeichnung, rezyklat, kg) in new[]
        {
            ("Platte PE 1000 natur REIN 10 mm, 2050 × 1020", "Neuware", 19.4463m),
            ("Platte PE 500 natur REIN 50 mm, 3050 × 1250", "Neuware", 181.09375m),
            ("Platte PE 1000/PE 500 gemischt Confetti-Bunt (Regenerat) 20 mm, 2050 × 1020", "Rezyklat", 39.3108m),
            ("Platte PE 1000 schwarz REIN elektrisch leitfähig (EL) 8 mm, 2050 × 1020", "Neuware", 15.55704m),
            ("Platte PE 1000 Schwarz-Bunt (Regenerat) 20 mm, 2050 × 1020", "Rezyklat", 39.729m),
            ("Platte PP-H grau REIN 15 mm, 2050 × 1020", "Neuware", 28.8558m),
        })
        {
            var p = Assert.Single(platten, x => T(x, "bezeichnung") == bezeichnung);
            var stueck = p.GetProperty("einheiten").EnumerateArray().Single(x => T(x, "einheit") == "STK");
            Assert.Equal((rezyklat, kg), (T(p, "rezyklat"), stueck.GetProperty("nenner").GetDecimal() / stueck.GetProperty("zaehler").GetDecimal()));
        }
        Assert.Contains(platten, p => T(p, "bezeichnung") == "Platte PE 500 blau REIN 60 mm, 3050 × 1250");
        Assert.Contains(platten, p => T(p, "bezeichnung") == "Platte PE 1000 grün (Regenerat) 80 mm, 3050 × 1250");
        // Antistatisch und leitfähig bleiben zwei Sorten; PE 9000 findet man auch unter dem anderen Namen.
        Assert.Equal(["REIN antistatisch (AST)", "REIN elektrisch leitfähig (EL)", "REIN gleitoptimiert mit Öl"],
            platten.Where(p => T(p, "werkstoff") == "PE9000" && T(p, "farbe") == "schwarz").Select(p => T(p, "sorte")!).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(56, (await Lies(client.GetAsync(U($"{A}?suche=PE%208000&groesse=200")))).Zeilen().Count());
        Assert.Equal(7, (await Lies(client.GetAsync(U($"{A}?suche=pe8000%20antistatisch&groesse=200")))).Zeilen().Count());
        Assert.Contains("angenommen", T((await Lies(client.GetAsync(U(W)))).EnumerateArray().Single(w => T(w, "nummer") == "PE-GEMISCHT"), "bezeichnung"), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Eigene_Artikel_Sorten_und_Sperren_bleiben()
    {
        using var client = await Demo("962");
        JsonObject Werkstoff(string nummer, string kurz, decimal dichte, params JsonObject[] sorten) => new()
        {
            ["nummer"] = nummer,
            ["bezeichnung"] = kurz,
            ["kurzname"] = kurz,
            ["art"] = "Kunststoff",
            ["dichteGcm3"] = dichte,
            ["sorten"] = new JsonArray([.. sorten]),
        };
        // PE 1000 mit eigener Dichte und Farbe; bei PE 500 ist REIN gesperrt.
        await Lies(client.PostAsJsonAsync(U(W), Werkstoff("PE1000", "PE 1000", 0.94m, new JsonObject { ["bezeichnung"] = "REIN", ["neuware"] = true, ["farben"] = new JsonArray("rot") })), HttpStatusCode.Created);
        await Lies(client.PostAsJsonAsync(U(W), Werkstoff("PE500", "PE 500", 0.95m, new JsonObject { ["bezeichnung"] = "REIN", ["neuware"] = true, ["gesperrt"] = true })), HttpStatusCode.Created);
        // Dieselbe Platte mit eigenem Namen, eine zweite quer eingetragen.
        JsonObject Platte(string name, decimal laenge, decimal breite, decimal dicke) => new()
        {
            ["vorlage"] = "pressplatte",
            ["bezeichnung"] = name,
            ["werkstoff"] = "PE1000",
            ["sorte"] = "REIN",
            ["farbe"] = "natur",
            ["mass1"] = dicke,
            ["laenge"] = laenge,
            ["breite"] = breite,
            ["basiseinheit"] = "KG",
            ["lagereinheit"] = "STK",
        };
        await Lies(client.PostAsJsonAsync(U(A), Platte("Meine Platte", 2050m, 1020m, 10m)), HttpStatusCode.Created);
        await Lies(client.PostAsJsonAsync(U(A), Platte("Quer", 1250m, 3050m, 20m)), HttpStatusCode.Created);

        var (angelegt, vorhanden, hinweise) = await Anlegen(client);

        // 81 Platten aus PE 500 REIN fallen weg, die übrigen 296 sind da oder kommen dazu.
        Assert.Equal((294, 2), (angelegt, vorhanden));
        Assert.Equal(4, hinweise.Count);
        Assert.All(hinweise, h => Assert.Contains("gesperrt", h, StringComparison.Ordinal));
        Assert.Single(await Platten(client), p => T(p, "bezeichnung") == "Meine Platte");
        var pe1000 = (await Lies(client.GetAsync(U(W)))).EnumerateArray().Single(w => T(w, "nummer") == "PE1000");
        Assert.Equal(0.94m, pe1000.GetProperty("dichteGcm3").GetDecimal());
        var rein = pe1000.GetProperty("sorten").EnumerateArray().Single(s => T(s, "bezeichnung") == "REIN");
        Assert.Equal(["rot", "natur", "schwarz", "grün", "blau"], rein.GetProperty("farben").EnumerateArray().Select(f => f.GetString()));
    }

    [DatenbankFact]
    public async Task Zwei_Klicks_zugleich_legen_jede_Platte_einmal_an()
    {
        using var client = await Demo("963");
        var ergebnisse = await Task.WhenAll(Anlegen(client), Anlegen(client));
        Assert.Equal([0, Alle], ergebnisse.Select(e => e.Angelegt).Order());
        Assert.Equal(Alle, (await Platten(client)).Count);
    }

    [DatenbankFact]
    public async Task Ausserhalb_des_Demomandanten_und_in_Prod_gibt_es_das_Paket_nicht()
    {
        await db.MandantAnlegenAsync("964");
        using var echt = db.Client("964");
        Assert.Empty((await Lies(echt.GetAsync(U(Paket)))).EnumerateArray());
        await Lies(echt.PostAsync(U($"{Paket}/lagerplatten"), null), HttpStatusCode.Forbidden);
        Assert.Empty(await Platten(echt));
        using var demo = db.Client();
        await Lies(demo.PostAsync(U($"{Paket}/gibtesnicht"), null), HttpStatusCode.Forbidden);

        // Selbst ein Mandant mit Demokennzeichen bekommt in Prod nichts.
        await using var scope = db.Factory.Services.CreateAsyncScope();
        var prod = ActivatorUtilities.CreateInstance<DemoMandant>(scope.ServiceProvider, new UmgebungOptionen(UmgebungOptionen.Prod, "PROD"));
        Assert.Empty(await prod.ZusaetzeAsync("900"));
        Assert.Null(await prod.ZusatzAnlegenAsync("900", "lagerplatten"));
    }
}
