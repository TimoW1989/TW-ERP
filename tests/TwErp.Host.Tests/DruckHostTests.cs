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
    [InlineData("GET", "/api/druck/muster?belegart=Rechnung")]
    [InlineData("GET", "/api/druck/firma")]
    [InlineData("PUT", "/api/druck/firma")]
    [InlineData("GET", "/api/druck/firma/aenderungen")]
    [InlineData("GET", "/api/druck/pruefliste")]
    [InlineData("GET", "/api/druck/bankverbindungen")]
    [InlineData("GET", "/api/druck/bankverbindungen/aenderungen")]
    [InlineData("POST", "/api/druck/bankverbindungen", "druck.bankverbindung.aendern")]
    [InlineData("PUT", $"/api/druck/bankverbindungen/{Id}", "druck.bankverbindung.aendern")]
    [InlineData("DELETE", $"/api/druck/bankverbindungen/{Id}", "druck.bankverbindung.aendern")]
    public async Task Nur_mit_Pflegerecht(string methode, string pfad, string recht = "druck.vorlage.aendern")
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
        using var zugewiesen = factory.MitBerechtigungen(recht);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await Status(zugewiesen));
        // Wer Firmendaten pflegt, ändert noch keine Bankverbindung.
        using var anderes = factory.MitBerechtigungen(recht == "druck.vorlage.aendern" ? "druck.bankverbindung.aendern" : "druck.vorlage.aendern");
        Assert.Equal(HttpStatusCode.Forbidden, await Status(anderes));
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
        var formen = stamm.RootElement.GetProperty("rechtsformen").EnumerateArray().ToDictionary(r => r.GetProperty("wert").GetString()!, r => r.GetProperty("pflichtfelder").EnumerateArray().Select(p => p.GetString()).ToList());
        Assert.Equal(["GmbH", "UG", "AG", "EK", "OHG", "KG", "GmbHCoKG", "Sonstige"], formen.Keys);
        Assert.Contains("aufsichtsrat", formen["AG"]);
        Assert.Contains("komplVertretung", formen["GmbHCoKG"]);
        Assert.Equal(["firma", "strasse", "plz", "ort"], formen["Sonstige"]);
        Assert.Equal(1024 * 1024, stamm.RootElement.GetProperty("logo").GetProperty("maxBytes").GetInt32());
    }
}
