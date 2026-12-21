using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Host.Tests;

/// <summary>
/// Host ohne Datenbank, unabhängig von lokalen User Secrets: so laufen die Tests auch in der CI.
/// Die Datenbanktests stehen in TwErp.Datenbank.Tests.
/// </summary>
public sealed class OhneDatenbankFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureAppConfiguration((_, konfiguration) =>
            konfiguration.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:TwErp"] = "" }));
}

/// <summary>
/// Integrationstests gegen den echten Host im Speicher: Routen, JSON-Form und
/// Fehlerantworten, so wie die Weboberfläche sie sieht.
/// </summary>
public sealed class HostApiTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private async Task<JsonElement> GetJson(string pfad, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        using var antwort = await _client.GetAsync(new Uri(pfad, UriKind.Relative));
        Assert.Equal(erwartet, antwort.StatusCode);
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    [Fact]
    public async Task Health_meldet_ok()
    {
        using var antwort = await _client.GetAsync(new Uri("/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        Assert.Contains("ok", await antwort.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task System_nennt_Modul_Kalkulation_und_Demomandant()
    {
        var system = await GetJson("/api/system");

        Assert.Equal("TW-ERP", system.GetProperty("produkt").GetString());
        var mandant = system.GetProperty("mandant");
        Assert.Equal("900", mandant.GetProperty("nummer").GetString());
        Assert.True(mandant.GetProperty("istDemo").GetBoolean());
        Assert.Contains(system.GetProperty("module").EnumerateArray(), m =>
            m.GetProperty("id").GetString() == "kalkulation" && m.GetProperty("name").GetString() == "Kalkulation");
    }

    [Fact]
    public async Task Beispiel_liefert_Referenzpreis_und_Zeilenart_als_Text()
    {
        var ergebnis = await GetJson("/api/kalkulation/beispiel");

        Assert.Equal(25.03m, ergebnis.GetProperty("verkaufspreisJeStueck").GetDecimal());
        Assert.Equal(50, ergebnis.GetProperty("losgroesse").GetInt32());
        var ergebniszeile = ergebnis.GetProperty("schema").EnumerateArray().Single(z => z.GetProperty("zeile").GetString() == "140");
        Assert.Equal(JsonValueKind.String, ergebniszeile.GetProperty("art").ValueKind);
        Assert.Equal("Ergebnis", ergebniszeile.GetProperty("art").GetString());
    }

    [Fact]
    public async Task Losgroesse_null_liefert_400_mit_ProblemDetails()
    {
        using var antwort = await _client.GetAsync(new Uri("/api/kalkulation/beispiel?losgroesse=0", UriKind.Relative));

        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        Assert.Equal("application/problem+json", antwort.Content.Headers.ContentType?.MediaType);
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        Assert.Equal("Kalkulation nicht möglich", dokument.RootElement.GetProperty("title").GetString());
        Assert.Equal("Losgröße muss größer 0 sein.", dokument.RootElement.GetProperty("detail").GetString());
        Assert.Equal(400, dokument.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task Beispielstaffel_hat_fuenf_Stufen_mit_fallendem_Stueckpreis()
    {
        var staffel = (await GetJson("/api/kalkulation/beispiel/staffel")).EnumerateArray().ToList();

        Assert.Equal([1, 10, 50, 100, 500], staffel.Select(s => s.GetProperty("losgroesse").GetInt32()));
        var preise = staffel.Select(s => s.GetProperty("verkaufspreisJeStueck").GetDecimal()).ToList();
        Assert.Equal(preise.OrderDescending(), preise);
        Assert.Equal(25.03m, preise[2]);
    }

    [Fact]
    public async Task Staffel_per_Post_rechnet_die_angefragten_Losgroessen()
    {
        using var antwort = await _client.PostAsJsonAsync(
            new Uri("/api/kalkulation/staffel?losgroessen=50&losgroessen=1&losgroessen=50", UriKind.Relative),
            Beispielkalkulation.Konsole());

        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        var stufen = dokument.RootElement.EnumerateArray().ToList();
        Assert.Equal([1, 50], stufen.Select(s => s.GetProperty("losgroesse").GetInt32()));
        Assert.Equal(25.03m, stufen[1].GetProperty("verkaufspreisJeStueck").GetDecimal());
    }

    [Fact]
    public async Task Arbeitsplatzauswahl_ist_ohne_Datenbank_leer()
    {
        var liste = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/kalkulation/arbeitsplaetze", UriKind.Relative));

        Assert.Equal(0, liste.GetArrayLength());
    }

    [Fact]
    public async Task Beispielauftrag_ist_ohne_Datenbank_abrufbar_und_nennt_die_Arbeitsplaetze()
    {
        var auftrag = await _client.GetFromJsonAsync<Kalkulationsauftrag>(new Uri("/api/kalkulation/beispiel/auftrag", UriKind.Relative));

        Assert.Equal(["3101", "3301", "3201", "4101"], auftrag!.Arbeitsgaenge.Select(a => a.Arbeitsplatz));
    }

    [Fact]
    public async Task Berechnen_per_Post_liefert_Referenzpreis()
    {
        using var antwort = await _client.PostAsJsonAsync(new Uri("/api/kalkulation/berechnen", UriKind.Relative), Beispielkalkulation.Konsole());

        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        Assert.Equal(25.03m, dokument.RootElement.GetProperty("verkaufspreisJeStueck").GetDecimal());
    }

    [Theory]
    [InlineData("GET", "/api/kalkulation")]
    [InlineData("GET", "/api/kalkulation/0190a1b2-0000-7000-8000-000000000001")]
    [InlineData("POST", "/api/system/demo/zuruecksetzen")]
    [InlineData("GET", "/api/kalkulation/schnittwerte")]
    [InlineData("POST", "/api/kalkulation/schnittwerte/richtwerte")]
    [InlineData("GET", "/api/kalkulation/detail/vorlagen")]
    [InlineData("GET", "/api/kalkulation/0190a1b2-0000-7000-8000-000000000001/arbeitsgaenge/0010/detail")]
    public async Task Ohne_Datenbank_antworten_Persistenz_Endpunkte_503_mit_ProblemDetails(string methode, string pfad)
    {
        using var anfrage = new HttpRequestMessage(new HttpMethod(methode), new Uri(pfad, UriKind.Relative));
        using var antwort = await _client.SendAsync(anfrage);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, antwort.StatusCode);
        Assert.Equal("application/problem+json", antwort.Content.Headers.ContentType?.MediaType);
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        Assert.Equal("Keine Datenbank konfiguriert", dokument.RootElement.GetProperty("title").GetString());
        Assert.Contains("ConnectionStrings:TwErp", dokument.RootElement.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }
}
