using System.Net;
using System.Text;
using System.Text.Json;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Dokumente im Host ohne Datenbank: Grenzen für die Oberfläche, 503 für Gespeichertes, 401 ohne Anmeldung, Schutz gegen fremde Seiten.</summary>
public sealed class DmsHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private static readonly string Inhalt = "/api/dms/dokumente/" + Guid.Empty + "/versionen/1/inhalt";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    [Fact]
    public async Task Stamm_nennt_Grenze_und_Erlaubnisliste_ohne_HTML_und_SVG()
    {
        using var client = factory.Als(Systemrollen.Werker);
        using var stamm = JsonDocument.Parse(await client.GetStringAsync(U("/api/dms/stamm")));

        Assert.Equal(50, stamm.RootElement.GetProperty("maxMegabyte").GetInt32());
        var endungen = stamm.RootElement.GetProperty("endungen").EnumerateArray().Select(e => e.GetString()).ToList();
        // Eigene Belege legt nur das System ab; in der Auswahl stehen sie nicht.
        Assert.Equal(["Zeichnung", "Step", "Zeugnis", "EMail", "Sonstiges", "Bestellung"], stamm.RootElement.GetProperty("arten").EnumerateArray().Select(a => a.GetString()));
        Assert.Contains(".pdf", endungen);
        Assert.Contains(".msg", endungen);
        Assert.DoesNotContain(endungen, e => e is ".html" or ".htm" or ".svg" or ".xml" or ".js" or ".exe" or ".zip" or ".xlsm");
    }

    [Fact]
    public async Task Ohne_Datenbank_503_ohne_Anmeldung_401_ohne_CSRF_Kopf_403()
    {
        using var angemeldet = factory.Als(Systemrollen.Administrator);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await angemeldet.GetAsync(U(Inhalt))).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await angemeldet.GetAsync(U("/api/dms/dokumente?modul=material&objektart=Artikelindex&schluessel=1%2FA"))).StatusCode);

        using var anonym = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonym.GetAsync(U(Inhalt))).StatusCode);
        using var json = new StringContent("{}", Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.Forbidden, (await anonym.PostAsync(U("/api/dms/dokumente"), json)).StatusCode);
    }

    [Theory]
    [InlineData(Systemrollen.Werker)]
    [InlineData(Systemrollen.NurLesen)]
    public async Task Lesende_Rollen_legen_nichts_ab(string rolle)
    {
        using var client = factory.Als(rolle);
        using var json = new StringContent("{}", Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(U("/api/dms/dokumente"), json)).StatusCode);
    }
}
