using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kalkulation.Tests;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Paket 5a mit Datenbank: Technologien des Arbeitsplatzes in Auswahl und Rechnung, Richtwerttabelle je Technologie (KA11) und
/// Bedienanteil beim Übernehmen. Die Technologie „Plattenpressen“ ist eine Testtechnologie (Testpresse), im Host nur hier.
/// </summary>
public sealed class DetailtechnologieDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private static Uri U(string pfad) => new($"/api/kalkulation{pfad}", UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static async Task<JsonElement> Get(HttpClient client, string pfad)
    {
        using var antwort = await client.GetAsync(U(pfad));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        return await Json(antwort);
    }

    private static async Task<(Guid Id, int Version)> AnlegenAsync(HttpClient client, Arbeitsgang ag)
    {
        using var antwort = await client.PostAsJsonAsync(U(""), Beispielkalkulation.Konsole() with { Bezeichnung = $"Technologie {Guid.NewGuid():N}", Arbeitsgaenge = [ag] });
        Assert.Equal(HttpStatusCode.Created, antwort.StatusCode);
        var k = await Json(antwort);
        return (k.GetProperty("id").GetGuid(), k.GetProperty("version").GetInt32());
    }

    [DatenbankFact]
    public async Task Auswahl_nennt_die_Technologien_und_die_Rechnung_warnt_wenn_das_Detail_nicht_passt()
    {
        using var client = db.Client();
        var auswahl = (await Get(client, "/arbeitsplaetze")).EnumerateArray().ToDictionary(a => a.GetProperty("nummer").GetString()!,
            a => string.Join(", ", a.GetProperty("technologien").EnumerateArray().Select(t => t.GetProperty("bezeichnung").GetString())));
        Assert.Equal(("Drehen", "Fräsen, Bohren", "Schweißen", "Sonstige"), (auswahl["2101"], auswahl["2201"], auswahl["4101"], auswahl["3301"]));

        async Task<List<string?>> Warnungen(string platz)
        {
            using var antwort = await client.PostAsJsonAsync(U("/detail/berechnen"), new { arbeitsplatz = platz, detail = Beispielkalkulation.WelleDetail() });
            var e = await Json(antwort);
            Assert.True(e.GetProperty("rechenbar").GetBoolean());
            return [.. e.GetProperty("meldungen").EnumerateArray().Where(m => m.GetProperty("parameter").GetString() == "technologie").Select(m => m.GetProperty("text").GetString())];
        }
        Assert.Empty(await Warnungen("2101"));
        Assert.Equal("Das Detail (Drehen) passt nicht zum Arbeitsplatz 3101 (Lasern): Technologie wechseln oder Arbeitsplatz prüfen.", Assert.Single(await Warnungen("3101")));
    }

    /// <summary>Drehen mit Stangenlader: Bedienanteil 0,5 am Arbeitsgang bleibt beim Übernehmen, sonst stiege der Preis still.</summary>
    [DatenbankFact]
    public async Task Drehdetail_uebernehmen_laesst_den_Bedienanteil_des_Arbeitsgangs_stehen()
    {
        using var client = db.Client();
        var (id, version) = await AnlegenAsync(client, new Arbeitsgang("0010", "Drehen", 10m, 1m, 50m, 38m, Bedienanteil: 0.5m, Arbeitsplatz: "2101"));

        using var gespeichert = await client.PutAsJsonAsync(U($"/{id}/arbeitsgaenge/0010/detail"), new { version, detail = Beispielkalkulation.WelleDetail(), uebernehmen = true });
        var ag = (await Json(gespeichert)).GetProperty("auftrag").GetProperty("arbeitsgaenge")[0];
        Assert.Equal((2.53m, 0.5m), (ag.GetProperty("stueckzeitMin").GetDecimal(), ag.GetProperty("bedienanteil").GetDecimal()));
    }

    [DatenbankFact]
    public async Task Richtwerte_je_Technologie_pflegen_und_mannlose_Zeit_in_den_Arbeitsgang_uebernehmen()
    {
        await using var fabrik = db.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IDetailtechnologie, Testpresse>()));
        using var client = fabrik.Als(Systemrollen.Administrator);
        const string tabelle = "/richtwerte?technologie=plattenpressen&tabelle=zeiten";

        // Mitgelieferte Zeilen ergänzen; ein zweites Mal ist nichts mehr zu tun.
        using var ergaenzt = await client.PostAsync(U("/schnittwerte/richtwerte"), null);
        Assert.Equal(HttpStatusCode.OK, ergaenzt.StatusCode);
        using var nochmal = await client.PostAsync(U("/schnittwerte/richtwerte"), null);
        Assert.Equal(0, (await Json(nochmal)).GetProperty("angelegt").GetInt32());
        var zeilen = (await Get(client, tabelle)).EnumerateArray().ToList();
        Assert.Equal(["PE", "PP"], zeilen.Select(z => z.GetProperty("schluessel")[0].GetString()));
        Assert.All(zeilen, z => Assert.Equal("Richtwert", z.GetProperty("herkunft").GetString()));
        Assert.Empty((await Get(client, "/richtwerte?technologie=drehen")).EnumerateArray());
        var pe = U($"/richtwerte/{zeilen[0].GetProperty("id").GetGuid()}");

        // Grenzen aus der Definition, am Feld; fehlender Wert ist auch ein Fehler.
        foreach (var falsch in new object[] { new { halten = 0.01m }, new { halten = 1.234m }, new { } })
        {
            using var ungueltig = await client.PutAsJsonAsync(pe, new { werte = falsch, version = 1 });
            Assert.Equal(HttpStatusCode.BadRequest, ungueltig.StatusCode);
            Assert.Equal("Halten muss zwischen 0,1 und 20 min/mm liegen (höchstens 2 Nachkommastellen).", (await Json(ungueltig)).GetProperty("errors").GetProperty("halten")[0].GetString());
        }
        // Eigener Wert 1,6 min/mm → Firma; die alte Version meldet den Konflikt.
        using var geaendert = await client.PutAsJsonAsync(pe, new { werte = new { halten = 1.6m }, hinweis = " Versuch 12 ", version = 1 });
        var neu = await Json(geaendert);
        Assert.Equal(("Firma", "Versuch 12", 2, 1.6m), (neu.GetProperty("herkunft").GetString(), neu.GetProperty("hinweis").GetString(), neu.GetProperty("version").GetInt32(), neu.GetProperty("werte").GetProperty("halten").GetDecimal()));
        using var konflikt = await client.PutAsJsonAsync(pe, new { werte = new { halten = 1.7m }, version = 1 });
        Assert.Equal(HttpStatusCode.Conflict, konflikt.StatusCode);
        using var fehlt = await client.PutAsJsonAsync(U($"/richtwerte/{Guid.NewGuid()}"), new { werte = new { halten = 1.7m }, version = 1 });
        Assert.Equal(HttpStatusCode.NotFound, fehlt.StatusCode);
        // Nur lesen darf nicht ändern.
        using var leser = fabrik.Als(Systemrollen.NurLesen);
        using var verboten = await leser.PutAsJsonAsync(pe, new { werte = new { halten = 1.7m }, version = 2 });
        Assert.Equal(HttpStatusCode.Forbidden, verboten.StatusCode);
        Assert.Equal(1, await db.ZaehleAsync("""select count(*) from "{p}kalkulation".aenderung where objektschluessel = 'plattenpressen/zeiten/PE' and aenderungen::text like '%1.6%'"""));

        // Übernehmen: 25 mm · 1,6 = 40 min mannlos + 10 min Person → te = 50 · 1,1 = 55; Bedienanteil 10 / 50 = 0,2.
        var (id, version) = await AnlegenAsync(client, new Arbeitsgang("0010", "Pressen", 0m, 1m, 60m, 40m));
        using var gespeichert = await client.PutAsJsonAsync(U($"/{id}/arbeitsgaenge/0010/detail"), new { version, detail = Testpresse.Auftrag(25m, stand: []), uebernehmen = true });
        Assert.Equal(HttpStatusCode.OK, gespeichert.StatusCode);
        var k = await Json(gespeichert);
        var ag = k.GetProperty("auftrag").GetProperty("arbeitsgaenge")[0];
        Assert.Equal((55m, 0.2m, "plattenpressen"), (ag.GetProperty("stueckzeitMin").GetDecimal(), ag.GetProperty("bedienanteil").GetDecimal(), ag.GetProperty("detail").GetProperty("technologie").GetString()));
        // Laufkosten bei 50 Stk: 50 · 55 / 60 · (60 + 40 · 0,2) = 3.116,67 € statt 4.583,33 € mit vollem Lohn.
        Assert.Equal(3116.67m, Math.Round(k.GetProperty("ergebnis").GetProperty("arbeitsgaenge")[0].GetProperty("laufkosten").GetDecimal(), 2));

        // Ohne den Baustein (Modul nicht installiert) bleibt die Kalkulation lesbar, das Detail sagt warum es nicht rechnet.
        using var ohne = db.Client();
        var detail = await Get(ohne, $"/{id}/arbeitsgaenge/0010/detail");
        Assert.False(detail.GetProperty("ergebnis").GetProperty("rechenbar").GetBoolean());
        Assert.StartsWith("Für Plattenpressen gibt es noch keine Detailkalkulation", detail.GetProperty("ergebnis").GetProperty("meldungen")[0].GetProperty("text").GetString(), StringComparison.Ordinal);
    }
}
