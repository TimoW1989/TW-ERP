using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Kurz nach Mitternacht deutscher Zeit ist in UTC noch gestern: Was ein Rechner in UTC dann anlegt, trägt trotzdem den deutschen Tag und das deutsche Jahr.</summary>
public sealed class KalendertagDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private sealed class UhrInUtc(string jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.Parse(jetzt, CultureInfo.InvariantCulture);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private WebApplicationFactory<Program> Host(string jetzt) =>
        db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(new UhrInUtc(jetzt))));

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Get(HttpClient c, string pfad) => await Lies(await c.GetAsync(new Uri(pfad, UriKind.Relative)), HttpStatusCode.OK);

    private static async Task<JsonNode> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PostAsJsonAsync(new Uri(pfad, UriKind.Relative), inhalt), erwartet);

    private static async Task<JsonNode> Put(HttpClient c, string pfad, object inhalt) => await Lies(await c.PutAsJsonAsync(new Uri(pfad, UriKind.Relative), inhalt), HttpStatusCode.OK);

    [DatenbankTheory]
    [InlineData("2030-12-31T22:30:00Z", "2030-12-31", "30-", "T-MN-1")]
    [InlineData("2030-12-31T23:30:00Z", "2031-01-01", "31-", "T-MN-2")]
    [InlineData("2031-06-30T22:30:00Z", "2031-07-01", "31-", "T-MN-3")]
    public async Task Charge_Index_Schema_und_Pruefmittel_tragen_den_deutschen_Tag(string jetzt, string tag, string jahr, string artikel)
    {
        await using var host = Host(jetzt);
        using var c = host.MitBerechtigungen([.. host.Services.GetRequiredService<Berechtigungskatalog>().Alle.Select(b => b.Schluessel)]);
        c.DefaultRequestHeaders.Add(TestAnmeldung.MandantKopf, "900");

        var a = await Post(c, "/api/material/artikel", new JsonObject
        {
            ["nummer"] = artikel,
            ["bezeichnung"] = "Welle",
            ["art"] = "Fertigteil",
            ["vorlage"] = "drehteil",
            ["werkstoff"] = "C45",
            ["basiseinheit"] = "STK",
            ["lagereinheit"] = "STK",
            ["zeichnungsteil"] = true,
            ["chargenpflichtig"] = true,
            ["zeichnungsnummer"] = artikel,
            ["zeichnungsindex"] = "A",
        }, HttpStatusCode.Created);
        var indizes = $"/api/material/artikel/{a["id"]}/indizes";
        a = await Post(c, indizes, new { index = "B", aenderungsgrund = "Passung", version = 1 });
        a = await Post(c, $"{indizes}/{a["indizes"]!.AsArray().Single(i => i!["index"]!.ToString() == "B")!["id"]}/freigeben", new { version = 2 });
        Assert.Equal([("A", tag), ("B", tag)], a["indizes"]!.AsArray().Select(i => (i!["index"]!.ToString(), i["gueltigAb"]?.ToString())).Order());

        var charge = await Post(c, "/api/material/chargen", new { artikel, stufe = "Fertigungslos", menge = 3m, einheit = "STK", masseKg = 1m }, HttpStatusCode.Created);
        Assert.StartsWith(jahr, charge["nummer"]!.ToString(), StringComparison.Ordinal);
        Assert.Equal(tag, charge["entstandenAm"]!.ToString());

        var schema = await Post(c, "/api/kalkulation/schemata", new { kennung = artikel.Replace("-", "", StringComparison.Ordinal), bezeichnung = "Mitternacht", zeilen = Standardschema.Mit(Standardschema.Vorgabesaetze).Zeilen }, HttpStatusCode.Created);
        schema = await Post(c, $"/api/kalkulation/schemata/{schema["id"]}/aktivieren", new { version = schema["version"]!.GetValue<int>() });
        Assert.Equal(tag, schema["gueltigAb"]!.ToString());

        // Am neuen Tag geprüft: kein Datum in der Zukunft.
        var p = await Post(c, "/api/pruefmittel/pruefmittel", new
        {
            bezeichnung = "Messschieber",
            typ = "MESSSCHIEBER",
            klasse = "Ueberwacht",
            seriennummer = artikel,
            messbereichVon = 0m,
            messbereichBis = 150m,
            einheit = "mm",
            aufloesung = 0.01m,
            fehlergrenzeFest = 0.03m,
            weg = "Intern",
            intervallMonate = 12,
            anschaffungswertEuro = 95m,
        }, HttpStatusCode.Created);
        object Kalibrierung(string datum) => new { version = p["version"]!.GetValue<int>(), art = "Erstpruefung", weg = "Intern", datum, pruefer = "Test", vorgefunden = "Bestanden", groessteAbweichung = 0.01m, kostenEuro = 12m, abschliessen = true };
        var morgen = DateOnly.Parse(tag, CultureInfo.InvariantCulture).AddDays(1).ToString("O", CultureInfo.InvariantCulture);
        await Post(c, $"/api/pruefmittel/pruefmittel/{p["nummer"]}/kalibrierungen", Kalibrierung(morgen), HttpStatusCode.BadRequest);
        await Post(c, $"/api/pruefmittel/pruefmittel/{p["nummer"]}/kalibrierungen", Kalibrierung(tag), HttpStatusCode.Created);
    }

    /// <summary>
    /// Der Stichtag der Energiepreise ist der deutsche Anlagetag (Strom 0,24 € bis 31.12.2026, danach 0,26 €). Die gesicherten Sätze und der Preis
    /// bleiben stehen, gleich auf welcher Seite der Grenze die Kalkulation liegt; nur ein neuer Arbeitsgang bekommt den Preis des Stichtags.
    /// </summary>
    [DatenbankTheory]
    [InlineData("2026-12-31 22:30:00+00", "9821", 2.4)]
    [InlineData("2026-12-31 23:30:00+00", "9822", 2.6)]
    public async Task Stichtag_einer_Kalkulation_laesst_gesicherte_Preise_stehen(string erstellt, string platz, double neuerSatz)
    {
        using var c = db.Client();
        var gruppe = (await Get(c, "/api/ressourcen/gruppen"))[0]!["id"]!.ToString();
        var modell = (await Get(c, "/api/ressourcen/schichtmodelle"))[0]!["id"]!.ToString();
        var p = await Post(c, "/api/ressourcen/arbeitsplaetze", new { nummer = platz, bezeichnung = "Mitternacht", gruppeId = gruppe, kostenstelle = "9900", maschinenstundensatzEuro = 50m, lohnstundensatzEuro = 30m, plaetze = 1, nutzungsgradProzent = 80m, schichtmodellId = modell }, HttpStatusCode.Created);
        p["energieGetrennt"] = true;
        p["energiebedarf"] = new JsonArray(new JsonObject { ["energieart"] = "Strom", ["einheit"] = "kW", ["anschlussleistung"] = 12m, ["leistungBetrieb"] = 10m, ["leistungBereitschaft"] = 2m });
        await Put(c, $"/api/ressourcen/arbeitsplaetze/{p["id"]}", p);

        // Gesichert mit 2,60 €/h Energie im Betrieb (10 kW × 0,26 €), wie jede Kalkulation ab 2027.
        var k = await Post(c, "/api/kalkulation", Beispielkalkulation.Konsole() with { Bezeichnung = "Mitternacht", Arbeitsgaenge = [new("0010", "Prüfen", 10m, 1m, 0m, Arbeitsplatz: platz)] }, HttpStatusCode.Created);
        var (pfad, preis) = ($"/api/kalkulation/{k["id"]}", Preis(k));
        Assert.Equal(2.6m, Satz(k, 0));
        await db.AusfuehrenAsync($"update \"{{p}}kalkulation\".kalkulation set erstellt_am = '{erstellt}' where id = '{k["id"]}'");

        k = await Get(c, pfad);
        Assert.Equal((2.6m, preis), (Satz(k, 0), Preis(k)));
        Assert.Equal(neuerSatz != 2.6, k["abgleich"]![0]!["abweichung"]!.GetValue<bool>());
        var auftrag = k["auftrag"].Deserialize<Kalkulationsauftrag>(JsonSerializerOptions.Web)!;
        k = await Put(c, pfad, new { version = k["version"]!.GetValue<int>(), auftrag });
        Assert.Equal((2.6m, preis), (Satz(k, 0), Preis(k)));

        k = await Put(c, pfad, new { version = k["version"]!.GetValue<int>(), auftrag = auftrag with { Arbeitsgaenge = [.. auftrag.Arbeitsgaenge, new("0020", "Nachprüfen", 0m, 1m, 0m, Arbeitsplatz: platz)] } });
        Assert.Equal((2.6m, (decimal)neuerSatz), (Satz(k, 0), Satz(k, 1)));
    }

    private static decimal Preis(JsonNode kalkulation) => kalkulation["ergebnis"]!["preisJePreiseinheit"]!.GetValue<decimal>();

    private static decimal Satz(JsonNode kalkulation, int arbeitsgang) => kalkulation["auftrag"]!["arbeitsgaenge"]![arbeitsgang]!["energieBetriebEuro"]!.GetValue<decimal>();
}
