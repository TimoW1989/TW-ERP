using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace TwErp.Host.Tests;

/// <summary>Fertigungsplanung im Host ohne Datenbank: Routen, Feiertagsvorschlag, 503 für gespeicherte Daten.</summary>
public sealed class FertigungsplanungHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    [Fact]
    public async Task System_nennt_das_Modul_Fertigungsplanung()
    {
        using var antwort = await _client.GetAsync(U("/api/system"));
        var system = await Json(antwort);
        Assert.Contains(system.GetProperty("module").EnumerateArray(), m => m.GetProperty("id").GetString() == "fertigungsplanung");
    }

    [Fact]
    public async Task Feiertagsvorschlag_2027_ohne_Datenbank()
    {
        using var antwort = await _client.GetAsync(U("/api/fertigungsplanung/feiertage/vorschlag?jahr=2027"));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var tage = (await Json(antwort)).EnumerateArray().ToList();

        Assert.Equal(9, tage.Count);
        Assert.Contains(tage, t => t.GetProperty("datum").GetString() == "2027-03-26" && t.GetProperty("bezeichnung").GetString() == "Karfreitag");
    }

    [Theory]
    [InlineData("")]
    [InlineData("?jahr=1500")]
    public async Task Feiertagsvorschlag_ohne_gueltiges_Jahr_liefert_400(string abfrage)
    {
        using var antwort = await _client.GetAsync(U("/api/fertigungsplanung/feiertage/vorschlag" + abfrage));
        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        Assert.Contains("Jahr", (await Json(antwort)).GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("GET", "/api/fertigungsplanung/arbeitsplaetze")]
    [InlineData("GET", "/api/fertigungsplanung/gruppen")]
    [InlineData("GET", "/api/fertigungsplanung/schichtmodelle")]
    [InlineData("GET", "/api/fertigungsplanung/kalender?jahr=2027")]
    [InlineData("GET", "/api/fertigungsplanung/arbeitsplaetze/0193f000-0000-7000-8000-000000000001/kapazitaet")]
    [InlineData("POST", "/api/fertigungsplanung/arbeitsplaetze")]
    [InlineData("POST", "/api/fertigungsplanung/kalender/feiertage?jahr=2027")]
    public async Task Gespeicherte_Daten_ohne_Datenbank_liefern_503_mit_ProblemDetails(string methode, string pfad)
    {
        using var anfrage = new HttpRequestMessage(new HttpMethod(methode), U(pfad));
        if (methode == "POST")
        {
            anfrage.Content = JsonContent.Create(new { });
        }
        using var antwort = await _client.SendAsync(anfrage);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, antwort.StatusCode);
        Assert.Equal("application/problem+json", antwort.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Keine Datenbank konfiguriert", (await Json(antwort)).GetProperty("title").GetString());
    }
}
