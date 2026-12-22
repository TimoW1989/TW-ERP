using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kernel.Persistenz;

namespace TwErp.Datenbank.Tests;

/// <summary>Fräsen mit Datenbank: Arbeitsraum in CR02 pflegen und in der Rechnung verwenden, Richtwerte je Fräserklasse, Datenmigration der Fräsrichtwerte.</summary>
public sealed class FraesenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static Detailauftrag Planen(decimal l, decimal b) => new(
        Zerspanungskopf.Neu("KW", "HM").MitWert("rohteilLMm", l).MitWert("rohteilBMm", b).MitWert("teileJeZuschnitt", 4m).MitAuswahl("spannmittel", "VP"),
        [new Aufspannung(null, null, 0m, [new Elementeingabe("planfraesen", null, null, new Dictionary<string, decimal?>()), new Elementeingabe("kantenfase", null, null, new Dictionary<string, decimal?> { ["laenge"] = 1080m })])],
        Technologie: "fraesen", Regelwerk: 1);

    [DatenbankFact]
    public async Task Arbeitsraum_der_Demo_Fraesmaschine_begrenzt_und_weist_hin()
    {
        using var client = db.Client();
        var platz = (await Json(await client.GetAsync(U("/api/ressourcen/arbeitsplaetze?nummer=2201")))).EnumerateArray().Single();
        Assert.Equal((20_000, 800, 600, 500, 600, 400), (platz.GetProperty("vorschubMaxMmMin").GetInt32(), platz.GetProperty("verfahrwegXMm").GetInt32(), platz.GetProperty("verfahrwegYMm").GetInt32(),
            platz.GetProperty("verfahrwegZMm").GetInt32(), platz.GetProperty("vakuumLaengeMm").GetInt32(), platz.GetProperty("vakuumBreiteMm").GetInt32()));

        // Planen 520 × 200: 3.129 / 5.210,43 / 4 = 0,1501; Fasen n 12.000 statt 14.324, vf = 0,125 · 0,85 · 2 · 12.000 = 2.550; 1.085 / 2.550 = 0,4255
        async Task<JsonElement> Rechne(Detailauftrag detail)
        {
            using var antwort = await client.PostAsJsonAsync(U("/api/kalkulation/detail/berechnen"), new { arbeitsplatz = "2201", detail });
            Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
            var e = await Json(antwort);
            Assert.True(e.GetProperty("rechenbar").GetBoolean(), e.GetProperty("meldungen").ToString());
            return e;
        }
        var passt = await Rechne(Planen(520m, 200m));
        Assert.Equal([0.1501m, 0.4255m], passt.GetProperty("elemente").EnumerateArray().Select(x => x.GetProperty("thMin").GetDecimal()));
        // Vakuumplatte 25 s / 4 Teile; 2 Werkzeugwechsel · 4 s / 4 Teile
        Assert.Equal((0.1042m, 0.0333m), (passt.GetProperty("werkstueckwechselMin").GetDecimal(), passt.GetProperty("werkzeugwechselMin").GetDecimal()));
        Assert.DoesNotContain(passt.GetProperty("meldungen").EnumerateArray(), m => m.GetProperty("parameter").GetString() == "rohteilLMm");
        var zuLang = await Rechne(Planen(700m, 200m));
        Assert.Contains(zuLang.GetProperty("meldungen").EnumerateArray(), m => m.GetProperty("text").GetString() == "Rohteil 700 × 200 mm ist größer als die Vakuumplatte 600 × 400 mm (Arbeitsplatz 2201): Spannlage oder Arbeitsplatz prüfen.");
    }

    [DatenbankFact]
    public async Task Fraeserklassen_und_Nebenzeiten_stehen_in_KA11()
    {
        using var client = db.Client();
        var zeilen = (await Json(await client.GetAsync(U("/api/kalkulation/richtwerte?technologie=fraesen")))).EnumerateArray().ToList();
        Assert.Equal(9 + 6, zeilen.Count);
        Assert.All(zeilen, z => Assert.Equal("Richtwert", z.GetProperty("herkunft").GetString()));
        Assert.Equal(["bis 3 mm", "bis 4 mm", "bis 6 mm", "bis 8 mm", "bis 10 mm"], zeilen.Take(5).Select(z => z.GetProperty("schluessel")[0].GetString()));
        var bohren = (await Json(await client.GetAsync(U("/api/kalkulation/richtwerte?technologie=bohren&tabelle=nebenzeiten")))).GetArrayLength();
        Assert.Equal(9, bohren);
    }

    /// <summary>Bestand mit den alten, aus Stahl abgeleiteten Werten: Richtwerte werden ersetzt, eigene Werte bleiben.</summary>
    [DatenbankFact]
    public async Task Migration_ersetzt_nur_Fraesrichtwerte_nicht_eigene_Werte()
    {
        await db.MandantAnlegenAsync("773");
        using var client = db.Client("773");
        using var ergaenzt = await client.PostAsync(U("/api/kalkulation/schnittwerte/richtwerte"), null);
        Assert.Equal(HttpStatusCode.OK, ergaenzt.StatusCode);
        await db.AusfuehrenAsync("""
            update "{p}kalkulation".schnittwert set vc_m_min = 1, fz_mm = 0.001, ap_mm = 0.1, zaehne = 9
                where mandant_nummer = '773' and werkstoffgruppe in ('N1', 'N2', 'KW', 'KT') and bearbeitung in ('planfraesen', 'umfangsfraesen', 'nutfraesen');
            update "{p}kalkulation".schnittwert set herkunft = 'Firma' where mandant_nummer = '773' and werkstoffgruppe = 'KW' and bearbeitung = 'nutfraesen' and schneidstoff = 'HM';
            delete from "{p}kalkulation".__ef_migrations_history where "MigrationId" like '%_Fraesrichtwerte';
            """);
        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetServices<IModulDatenbank>().Single(d => d.Schema.EndsWith("_kalkulation", StringComparison.Ordinal)).MigrierenAsync();
        }

        var zeilen = (await Json(await client.GetAsync(U("/api/kalkulation/schnittwerte")))).EnumerateArray().ToList();
        Assert.Equal(Schnittwerte.Richtwerte.Count, zeilen.Count);
        foreach (var z in zeilen)
        {
            var soll = Schnittwerte.Richtwertquelle.Finde(z.GetProperty("werkstoffgruppe").GetString()!, z.GetProperty("bearbeitung").GetString()!, z.GetProperty("schneidstoff").GetString()!)!;
            decimal? Zahl(string name) => z.GetProperty(name).ValueKind == JsonValueKind.Null ? null : z.GetProperty(name).GetDecimal();
            if (z.GetProperty("herkunft").GetString() == "Firma")
            {
                Assert.Equal((1m, 0.001m), (Zahl("vcMMin")!.Value, Zahl("fzMm")!.Value));
                continue;
            }
            Assert.Equal((soll.VcMMin, soll.FMmU, soll.ApMm, soll.FzMm, (decimal?)soll.Zaehne, soll.AeProzent), (Zahl("vcMMin")!.Value, Zahl("fMmU"), Zahl("apMm"), Zahl("fzMm"), Zahl("zaehne"), Zahl("aeProzent")));
        }
    }
}
