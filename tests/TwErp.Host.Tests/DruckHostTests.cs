using System.Net;
using System.Text;
using System.Text.Json;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Belegdruck im Host ohne Datenbank: Pflege und Muster nur mit <c>druck.vorlage.aendern</c>, ab Werk nur der Administrator.</summary>
public sealed class DruckHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private const string Id = "00000000-0000-0000-0000-000000000000";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    [Theory]
    [InlineData("GET", "/api/druck/briefkopf")]
    [InlineData("PUT", "/api/druck/briefkopf")]
    [InlineData("GET", "/api/druck/briefkopf/aenderungen")]
    [InlineData("GET", "/api/druck/briefkopf/logo")]
    [InlineData("PUT", "/api/druck/briefkopf/logo")]
    [InlineData("DELETE", "/api/druck/briefkopf/logo")]
    [InlineData("GET", "/api/druck/textbausteine")]
    [InlineData("POST", "/api/druck/textbausteine")]
    [InlineData("PUT", $"/api/druck/textbausteine/{Id}")]
    [InlineData("DELETE", $"/api/druck/textbausteine/{Id}")]
    [InlineData("GET", $"/api/druck/textbausteine/{Id}/aenderungen")]
    [InlineData("GET", "/api/druck/muster?umfang=Lang")]
    public async Task Nur_mit_Pflegerecht(string methode, string pfad)
    {
        async Task<HttpStatusCode> Status(HttpClient client)
        {
            using var anfrage = new HttpRequestMessage(new HttpMethod(methode), U(pfad));
            if (methode is "POST" or "PUT")
            {
                anfrage.Content = new StringContent("{}", Encoding.UTF8, "application/json");
            }
            using var antwort = await client.SendAsync(anfrage);
            return antwort.StatusCode;
        }

        foreach (var rolle in Systemrollen.Alle)
        {
            using var client = factory.Als(rolle);
            Assert.Equal((rolle, rolle == Systemrollen.Administrator ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.Forbidden), (rolle, await Status(client)));
        }
        using var zugewiesen = factory.MitBerechtigungen("druck.vorlage.aendern");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await Status(zugewiesen));
        using var ohne = factory.CreateClient();
        Assert.Equal(methode == "GET" ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, await Status(ohne));
    }

    [Fact]
    public async Task Stamm_nennt_Belegarten_Platzhalter_und_Logogrenzen_ohne_Datenbank()
    {
        using var client = factory.Als(Systemrollen.Administrator);
        using var stamm = JsonDocument.Parse(await client.GetStringAsync(U("/api/druck/stamm")));
        Assert.Equal("Angebot", stamm.RootElement.GetProperty("belegarten")[0].GetProperty("wert").GetString());
        Assert.Equal(["Ansprechpartner", "Kundenreferenz", "GueltigBis"], stamm.RootElement.GetProperty("platzhalter").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal(1024 * 1024, stamm.RootElement.GetProperty("logo").GetProperty("maxBytes").GetInt32());
    }
}
