using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Material im Host ohne Datenbank: Auswahllisten, Proberechner, 503 für gespeicherte Daten; Gleichheit mit der Schnittwerttabelle.</summary>
public sealed class MaterialHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private readonly HttpClient _client = factory.Als(Systemrollen.Administrator);

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    [Fact]
    public void Zerspanungsgruppen_stimmen_mit_Schnittwerttabelle_ueberein()
    {
        Assert.Equal(
            Schnittwerte.Werkstoffgruppen.Select(g => g.Kennung).Order(StringComparer.Ordinal),
            Zerspanungsgruppe.Alle.Select(g => g.Kennung).Order(StringComparer.Ordinal));
        Assert.All(Zerspanungsgruppe.Alle, g => Assert.Equal(Schnittwerte.Gruppe(g.Kennung)!.Bezeichnung, g.Bezeichnung));
    }

    [Fact]
    public async Task Stamm_ohne_Datenbank_mit_Formen_Einheiten_und_Gruppen()
    {
        var artikel = await Json(await _client.GetAsync(U("/api/material/artikel/stamm")));
        var werkstoff = await Json(await _client.GetAsync(U("/api/material/werkstoffe/stamm")));

        Assert.Contains(artikel.GetProperty("formen").EnumerateArray(), f => f.GetProperty("form").GetString() == "Platte");
        Assert.Contains(artikel.GetProperty("einheiten").GetProperty("feste").EnumerateArray(), e => e.GetProperty("kennung").GetString() == "M2" && e.GetProperty("anzeige").GetString() == "m²");
        Assert.Empty(artikel.GetProperty("einheiten").GetProperty("eigene").EnumerateArray());
        Assert.Equal(13, werkstoff.GetProperty("zerspanungsgruppen").GetArrayLength());
    }

    [Fact]
    public async Task Artikelvorlagen_ohne_Datenbank_neun_Arten_mit_Ziffer_und_Feldregeln()
    {
        var a = await Json(await _client.GetAsync(U("/api/material/artikelvorlagen")));

        Assert.Equal(Enumerable.Range(1, 9), a.GetProperty("arten").EnumerateArray().Select(x => x.GetProperty("ziffer").GetInt32()));
        var drehteil = a.GetProperty("vorlagen").EnumerateArray().Single(v => v.GetProperty("kennung").GetString() == "drehteil");
        Assert.Equal(("Fertigteil", true, "Pflicht", "Entfaellt"), (drehteil.GetProperty("art").GetString(), drehteil.GetProperty("vorartikel").GetBoolean(),
            drehteil.GetProperty("felder").GetProperty("zeichnungsnummer").GetString(), drehteil.GetProperty("felder").GetProperty("ausgangsartikel").GetString()));
    }

    [Fact]
    public async Task Chargenstamm_ohne_Datenbank_mit_Stufen_Herkunft_und_Zeugnisarten()
    {
        var stamm = await Json(await _client.GetAsync(U("/api/material/chargen/stamm")));
        Assert.Contains(stamm.GetProperty("stufen").EnumerateArray(), s => s.GetProperty("wert").GetString() == "Reststueck" && s.GetProperty("text").GetString() == "Reststück" && s.GetProperty("herkunft").GetString() == "Produktion");
        Assert.Contains(stamm.GetProperty("stufen").EnumerateArray(), s => s.GetProperty("wert").GetString() == "Mahlgut" && s.GetProperty("herkunft").GetString() == "Mahlgut");
        Assert.Equal(["Frei", "Gesperrt"], stamm.GetProperty("status").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains(stamm.GetProperty("zeugnisarten").EnumerateArray(), z => z.GetProperty("wert").GetString() == "A31" && z.GetProperty("text").GetString() == "3.1 Abnahmeprüfzeugnis");
    }

    [Fact]
    public async Task Chargen_ohne_Recht_403()
    {
        using var ohne = factory.MitBerechtigungen("material.artikel.sehen");
        Assert.Equal(HttpStatusCode.Forbidden, (await ohne.GetAsync(U("/api/material/chargen/stamm"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ohne.GetAsync(U("/api/material/chargen"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ohne.GetAsync(U("/api/material/rezyklat/pruefung?charge=1"))).StatusCode);
        using var lesen = factory.Als(Systemrollen.NurLesen);
        Assert.Equal(HttpStatusCode.Forbidden, (await lesen.PostAsJsonAsync(U("/api/material/zeugnisse"), new { art = "A31" })).StatusCode);
    }

    [Fact]
    public async Task Proberechner_zwei_Platten_in_kg_mit_Weg_und_Preis()
    {
        using var antwort = await _client.PostAsJsonAsync(U("/api/material/umrechnen"), new
        {
            basiseinheit = "KG",
            einheiten = new[] { new { einheit = "STK", zaehler = 1m, nenner = 70.9125m }, new { einheit = "M2", zaehler = 1m, nenner = 18.6m } },
            wert = 2m,
            von = "STK",
            nach = "M2",
            preis = new { betrag = 3.2m, preismenge = 1m, einheit = "KG" },
        });
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var e = await Json(antwort);

        Assert.Equal(7.625m, e.GetProperty("ergebnis").GetProperty("wert").GetDecimal());
        Assert.Equal(["STK", "KG", "M2"], e.GetProperty("weg").EnumerateArray().Select(m => m.GetProperty("einheit").GetString()));
        Assert.Equal(453.84m, e.GetProperty("betrag").GetDecimal());
    }

    [Fact]
    public async Task Proberechner_fehlende_Bruecke_400_mit_Klartext()
    {
        using var antwort = await _client.PostAsJsonAsync(U("/api/material/umrechnen"), new { basiseinheit = "KG", einheiten = Array.Empty<object>(), wert = 1m, von = "M", nach = "KG", artikel = "20000001" });

        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        Assert.Contains("Für Artikel 20000001 fehlt die Umrechnung m ↔ kg.", (await Json(antwort)).GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/api/material/werkstoffe")]
    [InlineData("/api/material/artikel")]
    [InlineData("/api/material/chargen")]
    [InlineData("/api/material/zeugnisse")]
    [InlineData("/api/material/rezyklat/pruefung?charge=26-000001")]
    [InlineData("/api/material/vorartikel")]
    [InlineData("/api/material/artikel/naechste-nummer?art=Fertigteil")]
    [InlineData("/api/system/mengeneinheiten")]
    [InlineData("/api/system/nummernkreise")]
    public async Task Gespeicherte_Daten_ohne_Datenbank_503(string pfad)
    {
        using var antwort = await _client.GetAsync(U(pfad));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, antwort.StatusCode);
    }
}
