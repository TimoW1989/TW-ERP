using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Modul Ressourcen im Host ohne Datenbank: Routen, Feiertagsvorschlag, 503 für gespeicherte Daten.</summary>
public sealed class RessourcenHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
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
    public async Task System_nennt_das_Modul_Ressourcen()
    {
        using var antwort = await _client.GetAsync(U("/api/system/ich"));
        var system = await Json(antwort);
        Assert.Contains(system.GetProperty("module").EnumerateArray(), m => m.GetProperty("id").GetString() == "ressourcen");
    }

    [Fact]
    public async Task Feiertagsvorschlag_2027_ohne_Datenbank()
    {
        using var antwort = await _client.GetAsync(U("/api/ressourcen/feiertage/vorschlag?jahr=2027"));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var tage = (await Json(antwort)).EnumerateArray().ToList();

        Assert.Equal(9, tage.Count);
        Assert.Contains(tage, t => t.GetProperty("datum").GetString() == "2027-03-26" && t.GetProperty("bezeichnung").GetString() == "Karfreitag");
    }

    [Fact]
    public async Task Feiertagsvorschlag_Bayern_mit_Heiligabend_und_Silvester()
    {
        using var antwort = await _client.GetAsync(U("/api/ressourcen/feiertage/vorschlag?jahr=2027&bundesland=by&heiligabendSilvester=true"));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var tage = (await Json(antwort)).EnumerateArray().ToList();

        Assert.Equal(15, tage.Count);
        var mh = tage.Single(t => t.GetProperty("bezeichnung").GetString() == "Mariä Himmelfahrt");
        Assert.Equal(("2027-08-15", "Feiertag"), (mh.GetProperty("datum").GetString(), mh.GetProperty("art").GetString()));
        Assert.Contains("katholisch", mh.GetProperty("hinweis").GetString(), StringComparison.Ordinal);
        Assert.Equal("Betriebsurlaub", tage.Single(t => t.GetProperty("datum").GetString() == "2027-12-24").GetProperty("art").GetString());
    }

    [Fact]
    public async Task Unbekanntes_Bundesland_liefert_400_mit_den_erlaubten_Kuerzeln()
    {
        using var antwort = await _client.GetAsync(U("/api/ressourcen/feiertage/vorschlag?jahr=2027&bundesland=XX"));
        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        var problem = await Json(antwort);
        Assert.Contains("BW, BY, BE", problem.GetProperty("errors").GetProperty("bundesland")[0].GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bundeslaender_ohne_Datenbank()
    {
        using var antwort = await _client.GetAsync(U("/api/ressourcen/feiertage/bundeslaender"));
        var laender = (await Json(antwort)).EnumerateArray().ToList();
        Assert.Equal(16, laender.Count);
        Assert.Contains(laender, l => l.GetProperty("kuerzel").GetString() == "BY" && l.GetProperty("name").GetString() == "Bayern");
    }

    [Fact]
    public async Task Betriebsmittel_Auswahllisten_ohne_Datenbank()
    {
        using var antwort = await _client.GetAsync(U("/api/ressourcen/betriebsmittel/stamm"));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var stamm = await Json(antwort);

        Assert.Equal(["Werkzeug", "Vorrichtung", "Form", "Pressform", "Prüfmittel", "Sonstiges"], stamm.GetProperty("arten").EnumerateArray().Select(a => a.GetProperty("text").GetString()));
        Assert.Contains(stamm.GetProperty("eigentum").EnumerateArray(), e => e.GetProperty("text").GetString() == "Kundeneigentum");
        Assert.Contains(stamm.GetProperty("standmengeneinheiten").EnumerateArray(), e => e.GetProperty("kennung").GetString() == "STK");
        Assert.DoesNotContain(stamm.GetProperty("standmengeneinheiten").EnumerateArray(), e => e.GetProperty("kennung").GetString() == "KW");
        Assert.Equal(30, stamm.GetProperty("vorlaufTage").GetInt32());
    }

    [Fact]
    public async Task Vertrieb_darf_Betriebsmittel_nicht_sehen()
    {
        using var vertrieb = factory.Als(Systemrollen.Vertrieb);
        using var antwort = await vertrieb.GetAsync(U("/api/ressourcen/betriebsmittel/stamm"));
        Assert.Equal(HttpStatusCode.Forbidden, antwort.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?jahr=1500")]
    public async Task Feiertagsvorschlag_ohne_gueltiges_Jahr_liefert_400(string abfrage)
    {
        using var antwort = await _client.GetAsync(U("/api/ressourcen/feiertage/vorschlag" + abfrage));
        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        Assert.Contains("Jahr", (await Json(antwort)).GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("GET", "/api/ressourcen/arbeitsplaetze")]
    [InlineData("GET", "/api/ressourcen/gruppen")]
    [InlineData("GET", "/api/ressourcen/schichtmodelle")]
    [InlineData("GET", "/api/ressourcen/kalender?jahr=2027")]
    [InlineData("GET", "/api/ressourcen/arbeitsplaetze/0193f000-0000-7000-8000-000000000001/kapazitaet")]
    [InlineData("POST", "/api/ressourcen/arbeitsplaetze")]
    [InlineData("POST", "/api/ressourcen/kalender/feiertage?jahr=2027")]
    [InlineData("GET", "/api/ressourcen/kapazitaet/uebersicht")]
    [InlineData("GET", "/api/ressourcen/betriebsmittel")]
    [InlineData("GET", "/api/ressourcen/betriebsmittel/vorschlag")]
    [InlineData("POST", "/api/ressourcen/betriebsmittel")]
    [InlineData("GET", "/api/ressourcen/energiepreise")]
    [InlineData("POST", "/api/ressourcen/energiepreise")]
    [InlineData("GET", "/api/ressourcen/arbeitsplaetze/0193f000-0000-7000-8000-000000000001/energie")]
    [InlineData("GET", "/api/ressourcen/presszeiten")]
    [InlineData("GET", "/api/ressourcen/presszeiten/auskunft")]
    [InlineData("POST", "/api/ressourcen/presszeiten")]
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
