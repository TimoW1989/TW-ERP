using System.Net;
using System.Text;
using TwErp.Betrieb.Plattform;

namespace TwErp.Betrieb.Tests;

/// <summary>Bezugsquelle des Betriebsdienstes ohne Netz: feste Adresse, HTTPS, allgemeiner User-Agent, Klartext bei Fehlern.</summary>
public sealed class HttpsQuelleTests : IDisposable
{
    private readonly string _ordner = Directory.CreateTempSubdirectory("twerp-quelle-").FullName;
    private readonly FakeNetz _netz = new();

    public void Dispose()
    {
        _netz.Dispose();
        Directory.Delete(_ordner, recursive: true);
    }

    private HttpsQuelle Quelle() => new("a/b", _netz);

    [Fact]
    public async Task Liste_nimmt_nur_veroeffentlichte_Kalenderversionen_neueste_zuerst()
    {
        _netz.Antwort = _ => FakeNetz.Text("""
            [
              { "tag_name": "v2026.12.9", "draft": false, "prerelease": false, "published_at": "2026-12-20T10:00:00Z", "body": "# TW-ERP\n\nStatus: Kandidat\n\n- Erstens\r\n- <b>Zweitens</b>\n" },
              { "tag_name": "v2026.12.10", "draft": false, "prerelease": true, "published_at": "2026-12-22T10:00:00Z", "body": null },
              { "tag_name": "v2026.12.11", "draft": true, "prerelease": true, "published_at": null, "body": "" },
              { "tag_name": "testversion-1", "draft": false, "prerelease": true, "published_at": "2026-12-01T10:00:00Z", "body": "" },
              { "tag_name": "v../../x", "draft": false, "prerelease": true, "published_at": "2026-12-01T10:00:00Z", "body": "" }
            ]
            """);
        using var quelle = Quelle();

        var liste = await quelle.LadenAsync();

        Assert.Equal(["2026.12.10", "2026.12.9"], liste.Select(v => v.Version));
        Assert.True(liste[0].Kandidat);
        Assert.Equal(["Erstens", "<b>Zweitens</b>"], liste[1].Aenderungen);
        var anfrage = Assert.Single(_netz.Anfragen);
        Assert.Equal("https://api.github.com/repos/a/b/releases?per_page=30", anfrage.Adresse);
        // Nichts über Betrieb, Version oder Benutzer.
        Assert.Equal(["User-Agent: update-check/1.0"], anfrage.Koepfe);
    }

    [Fact]
    public async Task Paket_kommt_ueber_HTTPS_vom_eingestellten_Repository()
    {
        _netz.Antwort = a => FakeNetz.Text("inhalt " + a.RequestUri!.Segments[^1]);
        using var quelle = Quelle();

        var paket = await quelle.HolenAsync("2026.12.2", "TW-ERP-2026.12.2-win-x64.zip", _ordner);

        Assert.Equal("inhalt TW-ERP-2026.12.2-win-x64.zip", await File.ReadAllTextAsync(paket));
        Assert.True(File.Exists(Path.Combine(_ordner, "SHA256SUMS")));
        Assert.All(_netz.Anfragen, a => Assert.StartsWith("https://github.com/a/b/releases/download/v2026.12.2/", a.Adresse, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("offline", "Keine Verbindung zur Bezugsquelle")]
    [InlineData("zeit", "Keine Verbindung zur Bezugsquelle")]
    [InlineData("404", "nicht veröffentlicht")]
    [InlineData("500", "Status 500")]
    [InlineData("http", "unverschlüsselte Adresse")]
    [InlineData("gross", "unerwartet groß")]
    public async Task Fehler_werden_verstaendlich_gemeldet(string fall, string meldung)
    {
        _netz.Antwort = anfrage => fall switch
        {
            "offline" => throw new HttpRequestException("DNS"),
            "zeit" => throw new TaskCanceledException("Zeit"),
            "404" => new HttpResponseMessage(HttpStatusCode.NotFound),
            "500" => new HttpResponseMessage(HttpStatusCode.InternalServerError),
            "http" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("x"), RequestMessage = new HttpRequestMessage(HttpMethod.Get, "http://a.example/") },
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[(4 << 20) + 1]) },
        };
        using var quelle = Quelle();

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => quelle.HolenAsync("2026.12.2", "p.zip", _ordner));

        Assert.Contains(meldung, fehler.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("<html>")]
    [InlineData("""[{ "tag_name": "v2026.12.1" }]""")]
    public async Task Unerwartete_Antwort_ist_kein_Absturz(string text)
    {
        _netz.Antwort = _ => FakeNetz.Text(text);
        using var quelle = Quelle();
        Assert.Contains("unerwartet", (await Assert.ThrowsAsync<BetriebsException>(() => quelle.LadenAsync())).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Abbruch_von_aussen_bleibt_ein_Abbruch()
    {
        using var ende = new CancellationTokenSource();
        _netz.Antwort = _ => { ende.Cancel(); throw new TaskCanceledException(); };
        using var quelle = Quelle();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => quelle.LadenAsync(ende.Token));
    }

    private sealed class FakeNetz : HttpMessageHandler
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Antwort { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK);

        public List<(string Adresse, string[] Koepfe)> Anfragen { get; } = [];

        public static HttpResponseMessage Text(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Anfragen.Add((request.RequestUri!.AbsoluteUri, [.. request.Headers.Select(h => $"{h.Key}: {string.Join(' ', h.Value)}")]));
            var antwort = Antwort(request);
            antwort.RequestMessage ??= request;
            return Task.FromResult(antwort);
        }
    }
}
