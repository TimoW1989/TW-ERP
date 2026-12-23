using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>
/// Integrationstests gegen den echten Host im Speicher: Routen, JSON-Form und
/// Fehlerantworten, so wie die Weboberfläche sie sieht.
/// </summary>
public sealed class HostApiTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private readonly HttpClient _client = factory.Als(Systemrollen.Administrator);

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
    public async Task Fachantworten_sind_komprimiert_Anmeldung_und_Benutzer_nie()
    {
        async Task<string?> Kodierung(string pfad)
        {
            using var anfrage = new HttpRequestMessage(HttpMethod.Get, new Uri(pfad, UriKind.Relative));
            anfrage.Headers.Add("Accept-Encoding", "br, gzip");
            using var antwort = await _client.SendAsync(anfrage);
            Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
            return antwort.Content.Headers.ContentEncoding.SingleOrDefault();
        }
        Assert.Equal("br", await Kodierung("/api/kalkulation/beispiel"));
        Assert.Equal("br", await Kodierung("/api/material/artikelvorlagen"));
        // BREACH: unter /api/system stehen Anmeldung, Sitzung und Benutzer.
        Assert.Null(await Kodierung("/api/system/ich"));
        Assert.Null(await Kodierung("/api/system/berechtigungen"));
        Assert.Null(await Kodierung("/api/system"));
    }

    [Fact]
    public void Im_Betrieb_stehen_keine_SQL_Befehle_im_Protokoll()
    {
        using var betrieb = factory.WithWebHostBuilder(b => b.UseSetting("environment", "Production"));
        var log = betrieb.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Microsoft.EntityFrameworkCore.Database.Command");

        Assert.False(log.IsEnabled(LogLevel.Information));
        Assert.True(log.IsEnabled(LogLevel.Warning));
    }

    [Fact]
    public async Task System_nennt_Produkt_und_Anmeldeart_ohne_Mandant_und_Module()
    {
        var system = await GetJson("/api/system");

        Assert.Equal("TW-ERP", system.GetProperty("produkt").GetString());
        Assert.Equal("gesperrt", system.GetProperty("anmeldung").GetString());
        Assert.False(system.GetProperty("einrichtungNoetig").GetBoolean());
        Assert.False(system.TryGetProperty("mandant", out _));
        Assert.False(system.TryGetProperty("module", out _));
    }

    [Fact]
    public async Task Ich_nennt_Modul_Kalkulation_und_Demomandant()
    {
        var system = await GetJson("/api/system/ich");

        var mandant = system.GetProperty("mandant");
        Assert.Equal("900", mandant.GetProperty("nummer").GetString());
        Assert.True(mandant.GetProperty("istDemo").GetBoolean());
        Assert.Contains(system.GetProperty("module").EnumerateArray(), m =>
            m.GetProperty("id").GetString() == "kalkulation" && m.GetProperty("name").GetString() == "Kalkulation");
    }

    [Fact]
    public async Task Ich_nennt_Transaktionen_mit_Titel_und_Bereich_fuer_die_Pfadanzeige()
    {
        var ich = await GetJson("/api/system/ich");

        var transaktionen = ich.GetProperty("transaktionen").EnumerateArray()
            .ToDictionary(t => t.GetProperty("code").GetString()!, t => (t.GetProperty("bezeichnung").GetString(), t.GetProperty("bereich").GetString()));
        Assert.Equal(("Artikel ändern", "Material"), transaktionen["MM02"]);
        Assert.Equal(("Kalkulation anlegen", "Kalkulation"), transaktionen["KA01"]);
        Assert.Equal(("Module", "System"), transaktionen["SM01"]);
        Assert.All(transaktionen.Values, t => Assert.False(string.IsNullOrWhiteSpace(t.Item1) || string.IsNullOrWhiteSpace(t.Item2)));
    }

    [Fact]
    public async Task Beispiel_liefert_Referenzpreis_und_Zeilenart_als_Text()
    {
        var ergebnis = await GetJson("/api/kalkulation/beispiel");

        Assert.Equal(25.03m, ergebnis.GetProperty("preisJePreiseinheit").GetDecimal());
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
        var preise = staffel.Select(s => s.GetProperty("preisJePreiseinheit").GetDecimal()).ToList();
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
        Assert.Equal(25.03m, stufen[1].GetProperty("preisJePreiseinheit").GetDecimal());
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

        Assert.Equal(["3101", "3301", "3201", "4101", null], auftrag!.Arbeitsgaenge.Select(a => a.Arbeitsplatz));
    }

    [Fact]
    public async Task Berechnen_per_Post_liefert_Referenzpreis()
    {
        using var antwort = await _client.PostAsJsonAsync(new Uri("/api/kalkulation/berechnen", UriKind.Relative), Beispielkalkulation.Konsole());

        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        Assert.Equal(25.03m, dokument.RootElement.GetProperty("preisJePreiseinheit").GetDecimal());
    }

    [Theory]
    [InlineData("GET", "/api/kalkulation")]
    [InlineData("GET", "/api/kalkulation/0190a1b2-0000-7000-8000-000000000001")]
    [InlineData("POST", "/api/system/demo/zuruecksetzen")]
    [InlineData("GET", "/api/system/demo/zusatz")]
    [InlineData("POST", "/api/system/demo/zusatz/lagerplatten")]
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
