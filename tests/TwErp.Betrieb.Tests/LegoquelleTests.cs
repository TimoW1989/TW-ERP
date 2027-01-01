using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using TwErp.Betrieb.Plattform;

namespace TwErp.Betrieb.Tests;

/// <summary>Aufruf von lego, Konto beim Zertifikatsdienst und Meldungen; der echte Durchlauf steht in server.yml, Teil „domain“.</summary>
public sealed class LegoquelleTests : IDisposable
{
    private const string Geheim = "streng+geheim/4711";

    private static readonly Zertifikatwahl Wahl = new("erp.firma.example", "https://acme.example:14000/dir", "192.0.2.53");

    private static readonly Dnszugang Zugang = new() { Anbieter = "anbieter", Werte = new() { ["ANBIETER_TOKEN"] = Geheim } };

    private readonly string _ablage = Path.Combine(Path.GetTempPath(), $"twerp-acme-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_ablage))
        {
            Directory.Delete(_ablage, recursive: true);
        }
    }

    private sealed class FakeLego(string ablage) : IProzess
    {
        public List<(IReadOnlyList<string> Argumente, IReadOnlyDictionary<string, string>? Umgebung)> Aufrufe { get; } = [];

        public Queue<Prozessergebnis> Ergebnisse { get; } = [];

        public Task<Prozessergebnis> AusfuehrenAsync(
            string programm, IReadOnlyList<string> argumente, IReadOnlyDictionary<string, string>? umgebung = null, string? eingabe = null, CancellationToken ct = default)
        {
            Aufrufe.Add((argumente, umgebung));
            Directory.CreateDirectory(Path.Combine(ablage, "certificates"));
            File.WriteAllText(Path.Combine(ablage, "certificates", "erp.firma.example.crt"), "ZERTIFIKAT");
            File.WriteAllText(Path.Combine(ablage, "certificates", "erp.firma.example.key"), "SCHLUESSEL");
            return Task.FromResult(Ergebnisse.TryDequeue(out var e) ? e : new Prozessergebnis(0, "", ""));
        }

        public Task<Prozessergebnis> MitlesenAsync(string programm, IReadOnlyList<string> argumente, Mitleser ausgabe, CancellationToken ct = default) => throw new NotSupportedException();
    }

    /// <summary>Archiv wie das des Projekts; die Adresse muss stimmen.</summary>
    private sealed class FakeGithub(Legofassung fassung, byte[]? paket) : HttpMessageHandler
    {
        public int Abrufe { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Abrufe++;
            Assert.Equal($"https://github.com/go-acme/lego/releases/download/v{fassung.Nummer}/lego_v{fassung.Nummer}_linux_amd64.tar.gz", request.RequestUri!.AbsoluteUri);
            return paket is null
                ? throw new HttpRequestException("Name or service not known")
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(paket) });
        }
    }

    private static (Legofassung Fassung, byte[] Paket) Ausgabe(string nummer)
    {
        using var ziel = new MemoryStream();
        using (var gepackt = new GZipStream(ziel, CompressionLevel.Fastest, leaveOpen: true))
        using (var archiv = new TarWriter(gepackt))
        {
            foreach (var name in new[] { "CHANGELOG.md", "LICENSE", "lego" })
            {
                archiv.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.ASCII.GetBytes(name + nummer)) });
            }
        }
        var paket = ziel.ToArray();
        return (new(nummer, Summe(paket), Summe(Encoding.ASCII.GetBytes("lego" + nummer))), paket);
    }

    private static string Summe(byte[] daten) => Convert.ToHexStringLower(SHA256.HashData(daten));

    private async Task<Zertifikatprogramm> BereitstellenAsync(Legofassung fassung, HttpMessageHandler netz)
    {
        Directory.CreateDirectory(_ablage);
        return await new Legoquelle(new FakeLego(_ablage), netz, fassung).BereitstellenAsync(_ablage);
    }

    [Fact]
    public async Task Programm_wird_einmal_geladen_und_bei_neuer_Fassung_ersetzt()
    {
        var (alt, altesPaket) = Ausgabe("5.9.0");
        var (neu, neuesPaket) = Ausgabe("5.10.0");
        var netz = new FakeGithub(alt, altesPaket);

        var erstes = await BereitstellenAsync(alt, netz);
        Assert.Equal((Path.Combine(_ablage, "5.9.0", "lego"), "geladen und geprüft: lego 5.9.0 (holt Zertifikate)"), (erstes.Datei, erstes.Hinweis));
        Assert.Equal(new Zertifikatprogramm(erstes.Datei, null), await BereitstellenAsync(alt, netz));
        Assert.Equal(1, netz.Abrufe);
        Assert.Equal(["LICENSE", "lego"], Directory.GetFiles(Path.Combine(_ablage, "5.9.0")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(erstes.Datei));
        }

        // Beschädigt: wird nicht ausgeführt, sondern neu geladen.
        await File.WriteAllTextAsync(erstes.Datei, "kaputt");
        Assert.NotNull((await BereitstellenAsync(alt, netz)).Hinweis);
        Assert.Equal("lego5.9.0", await File.ReadAllTextAsync(erstes.Datei));

        Assert.Equal(Path.Combine(_ablage, "5.10.0", "lego"), (await BereitstellenAsync(neu, new FakeGithub(neu, neuesPaket))).Datei);
        Assert.Equal(["5.10.0"], Directory.GetDirectories(_ablage).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(false, "github.com ist nicht erreichbar")]
    [InlineData(true, "Prüfsumme der geladenen Datei stimmt nicht")]
    public async Task Ohne_Internet_oder_mit_falscher_Pruefsumme_laeuft_nur_das_schon_gepruefte(bool erreichbar, string grund)
    {
        var (alt, altesPaket) = Ausgabe("5.9.0");
        var (neu, _) = Ausgabe("5.10.0");
        var netz = new FakeGithub(neu, erreichbar ? altesPaket : null);

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => BereitstellenAsync(neu, netz));
        Assert.Contains("lego 5.10.0, das Zertifikate holt, ließ sich nicht laden. ", fehler.Message, StringComparison.Ordinal);
        Assert.Contains(grund, fehler.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetDirectories(_ablage));

        var vorhanden = (await BereitstellenAsync(alt, new FakeGithub(alt, altesPaket))).Datei;
        var (datei, hinweis) = await BereitstellenAsync(neu, netz);
        Assert.Equal(vorhanden, datei);
        Assert.StartsWith("WARNUNG: lego 5.10.0 ließ sich nicht laden, 5.9.0 wird weiter benutzt. ", hinweis, StringComparison.Ordinal);
        Assert.Contains(grund, hinweis, StringComparison.Ordinal);
    }

    private static string Zeile(string stufe, string meldung, string? fehler = null) =>
        new JsonObject { ["time"] = "2027-01-12T18:00:00Z", ["level"] = stufe, ["msg"] = meldung, ["error"] = fehler }.ToJsonString() + "\n";

    [Fact]
    public async Task Zugangsdaten_gehen_ueber_die_Umgebung_und_der_Dienst_bekommt_keinen_Kontakt()
    {
        var lego = new FakeLego(_ablage);

        Assert.Equal("ZERTIFIKAT\nSCHLUESSEL", await new Legoquelle(lego).HolenAsync("lego", Wahl, Zugang, _ablage));

        var (argumente, umgebung) = Assert.Single(lego.Aufrufe);
        Assert.Equal(["--log.format", "json", "run", "--path", _ablage, "--server", "https://acme.example:14000/dir", "--accept-tos", "--key-type", "EC256",
            "--domains", "erp.firma.example", "--dns", "anbieter", "--dns.propagation.disable-rns", "--dns.resolvers", "192.0.2.53"], argumente);
        Assert.Equal(Geheim, umgebung!["ANBIETER_TOKEN"]);
        // Der Schlüssel des Zertifikats bleibt nicht an einer zweiten Stelle liegen.
        Assert.False(Directory.Exists(Path.Combine(_ablage, "certificates")));
    }

    [Fact]
    public async Task Vergessenes_Konto_wird_neu_angelegt()
    {
        var lego = new FakeLego(_ablage);
        Directory.CreateDirectory(Path.Combine(_ablage, "accounts", "acme.example_14000"));
        lego.Ergebnisse.Enqueue(new Prozessergebnis(1, Zeile("ERROR", "Error", "acme: error: 400 :: urn:ietf:params:acme:error:accountDoesNotExist :: unbekannt"), ""));

        await new Legoquelle(lego).HolenAsync("lego", Wahl, Zugang, _ablage);

        Assert.Equal(2, lego.Aufrufe.Count);
        Assert.False(Directory.Exists(Path.Combine(_ablage, "accounts")));
    }

    [Fact]
    public async Task Fehler_nennen_kein_Geheimnis_und_hinterlassen_keinen_Schluessel()
    {
        var lego = new FakeLego(_ablage);
        lego.Ergebnisse.Enqueue(new Prozessergebnis(1, Zeile("INFO", "authentication") + Zeile("WARN", "Aufräumen")
            + Zeile("ERROR", "Error", $"obtain certificate: anbieter: HTTP 403: token {Geheim} in ?t={Uri.EscapeDataString(Geheim)} is invalid") + Zeile("INFO", "Ende"), ""));

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => new Legoquelle(lego).HolenAsync("lego", Wahl, Zugang, _ablage));

        Assert.Equal("anbieter hat den Zugang abgelehnt. Ist der Schlüssel richtig, noch gültig und darf er die Einträge dieser Domain ändern?"
            + " Meldung: obtain certificate: anbieter: HTTP 403: token … in ?t=… is invalid", fehler.Message);
        Assert.False(Directory.Exists(Path.Combine(_ablage, "certificates")));
    }

    [Theory]
    [InlineData("acme: error: 429 :: POST :: urn:ietf:params:acme:error:rateLimited :: too many certificates already issued, retry after 2027-01-13 02:00:00 UTC", "Wieder möglich ab 2027-01-13 02:00:00 (UTC)")]
    [InlineData("acme: error: 400 :: urn:ietf:params:acme:error:rejectedIdentifier :: Domain name does not end with a valid public suffix (TLD)", "stellt für erp.firma.example nichts aus")]
    [InlineData("acme: error: 403 :: urn:ietf:params:acme:error:unauthorized :: Incorrect TXT record", "Nachweis im DNS nicht gefunden")]
    [InlineData("[erp.firma.example] acme: error presenting token: anbieter: failed to find zone firma.example.: zone could not be found", "gehört zu keiner Domain")]
    [InlineData("rfc2136: failed to insert: [fqdn=_acme-challenge.erp.firma.example.] unexpected response for '_acme-challenge.erp.firma.example.' [question='_acme-challenge.erp.firma.example. IN SOA', code=REFUSED]", "gehört zu keiner Domain")]
    [InlineData("anbieter: failed to find zone firma.example.: Invalid request headers (6003)", "hat den Zugang abgelehnt")]
    [InlineData("rfc2136: failed to insert: DNS update failed: dns: bad authentication", "hat den Zugang abgelehnt")]
    [InlineData("anbieter: failed to get zones: unexpected status code: [status code: 401] body: {\"message\":\"Missing or invalid API key.\"}", "hat den Zugang abgelehnt")]
    [InlineData("anbieter: some credentials information are missing: ANBIETER_TOKEN", "fehlen Zugangsdaten")]
    [InlineData("unrecognized DNS provider: anbieter", "kennt den DNS-Anbieter anbieter nicht")]
    [InlineData("time limit exceeded: last error: NS ns.example. did not return the expected TXT record", "nicht rechtzeitig sichtbar")]
    [InlineData("Get \"https://api.example/\": dial tcp: lookup api.example: no such host", "Hat die Maschine Internet?")]
    [InlineData("registration: could not complete registration: server requires External Account Binding (EAB)", "eigenes Kundenkonto")]
    [InlineData("anbieter: failed to find zone firma.example.: [status code 403] 9109: Invalid access token", "hat den Zugang abgelehnt")]
    [InlineData("time limit exceeded: last error: authoritative nameservers: NS ns.example.:53 returned NXDOMAIN for _acme-challenge.erp.firma.example.", "nicht rechtzeitig sichtbar")]
    [InlineData("etwas ganz anderes", "Der Abruf des Zertifikats ist gescheitert. Meldung: etwas ganz anderes")]
    public void Meldungen_sagen_was_zu_tun_ist(string ausgabe, string erwartet) =>
        Assert.Contains(erwartet, Legoquelle.Fehlertext(Legoquelle.Fehlerzeile(Zeile("ERROR", "Error", ausgabe)), "erp.firma.example", "anbieter"), StringComparison.Ordinal);
}
