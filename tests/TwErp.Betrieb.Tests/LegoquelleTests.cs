using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using TwErp.Betrieb.Plattform;
using Base64Url = System.Buffers.Text.Base64Url;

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

    /// <summary>Verzeichnis und Konto nach RFC 8555; prüft Unterschrift und Nonce.</summary>
    private sealed class FakeAcme : HttpMessageHandler
    {
        private int _nonce;

        public List<JsonNode> Konten { get; } = [];

        /// <summary>So oft wird eine gültige Nonce abgelehnt, wie es die Dienste mitunter tun.</summary>
        public int Ablehnungen { get; set; }

        public string? Fehler { get; set; }

        public string Meta { get; set; } = "{}";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage anfrage, CancellationToken ct)
        {
            Assert.NotEmpty(anfrage.Headers.UserAgent);
            var antwort = new HttpResponseMessage(HttpStatusCode.OK);
            switch (anfrage.RequestUri!.AbsolutePath)
            {
                case "/dir":
                    antwort.Content = new StringContent($$"""{"newNonce":"https://acme.example:14000/nonce","newAccount":"https://acme.example:14000/konto","meta":{{Meta}}}""");
                    return antwort;
                case "/nonce":
                    antwort.Headers.Add("Replay-Nonce", $"n{++_nonce}");
                    return antwort;
                default:
                    Assert.Equal("application/jose+json", anfrage.Content!.Headers.ContentType!.ToString());
                    var jws = JsonNode.Parse(await anfrage.Content.ReadAsStringAsync(ct))!;
                    string Teil(string name) => jws[name]!.GetValue<string>();
                    var kopf = JsonNode.Parse(Base64Url.DecodeFromChars(Teil("protected")))!;
                    byte[] Punkt(string name) => Base64Url.DecodeFromChars(kopf["jwk"]![name]!.GetValue<string>());
                    using (var schluessel = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = Punkt("x"), Y = Punkt("y") } }))
                    {
                        Assert.True(schluessel.VerifyData(Encoding.ASCII.GetBytes($"{Teil("protected")}.{Teil("payload")}"), Base64Url.DecodeFromChars(Teil("signature")), HashAlgorithmName.SHA256));
                    }
                    Assert.Equal(("ES256", $"n{_nonce}", "https://acme.example:14000/konto"), (kopf["alg"]!.GetValue<string>(), kopf["nonce"]!.GetValue<string>(), kopf["url"]!.GetValue<string>()));
                    if (Ablehnungen-- > 0 || Fehler is not null)
                    {
                        antwort.StatusCode = HttpStatusCode.BadRequest;
                        antwort.Content = new StringContent(Fehler ?? """{"type":"urn:ietf:params:acme:error:badNonce"}""");
                        return antwort;
                    }
                    Konten.Add(JsonNode.Parse(Base64Url.DecodeFromChars(Teil("payload")))!);
                    antwort.StatusCode = HttpStatusCode.Created;
                    antwort.Headers.Location = new Uri($"https://acme.example:14000/konto/{Konten.Count}");
                    return antwort;
            }
        }
    }

    private string Konto => Path.Combine(_ablage, "accounts", "acme.example_14000", "twerp");

    [Fact]
    public async Task Zugangsdaten_gehen_ueber_die_Umgebung_und_das_Konto_nennt_keinen_Kontakt()
    {
        var (lego, netz) = (new FakeLego(_ablage), new FakeAcme { Ablehnungen = 2 });
        var quelle = new Legoquelle(lego, netz);

        Assert.Equal("ZERTIFIKAT\nSCHLUESSEL", await quelle.HolenAsync(Wahl, Zugang, _ablage));
        await quelle.HolenAsync(Wahl, Zugang, _ablage);

        Assert.Equal("""{"termsOfServiceAgreed":true}""", Assert.Single(netz.Konten).ToJsonString());
        Assert.Equal(["--path", _ablage, "--server", "https://acme.example:14000/dir", "--accept-tos", "--email", "twerp", "--domains", "erp.firma.example", "--dns", "anbieter",
            "--dns.resolvers", "192.0.2.53", "run"], lego.Aufrufe[0].Argumente);
        Assert.Equal(Geheim, lego.Aufrufe[0].Umgebung!["ANBIETER_TOKEN"]);
        // So liest lego 4.9.1 ein vorhandenes Konto und legt deshalb kein eigenes mit E-Mail-Adresse an.
        var konto = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(Konto, "account.json")))!;
        Assert.Equal(("valid", "https://acme.example:14000/konto/1"), (konto["registration"]!["body"]!["status"]!.GetValue<string>(), konto["registration"]!["uri"]!.GetValue<string>()));
        Assert.StartsWith("-----BEGIN EC PRIVATE KEY-----", await File.ReadAllTextAsync(Path.Combine(Konto, "keys", "twerp.key")), StringComparison.Ordinal);
        // Der Schlüssel des Zertifikats bleibt nicht an einer zweiten Stelle liegen.
        Assert.False(Directory.Exists(Path.Combine(_ablage, "certificates")));
    }

    [Fact]
    public async Task Vergessenes_Konto_wird_neu_angelegt()
    {
        var (lego, netz) = (new FakeLego(_ablage), new FakeAcme());
        lego.Ergebnisse.Enqueue(new Prozessergebnis(1, "", "acme: error: 400 :: urn:ietf:params:acme:error:accountDoesNotExist :: unbekannt"));

        await new Legoquelle(lego, netz).HolenAsync(Wahl, Zugang, _ablage);

        Assert.Equal((2, 2), (lego.Aufrufe.Count, netz.Konten.Count));
    }

    [Fact]
    public async Task Fehler_nennen_kein_Geheimnis_und_hinterlassen_keinen_Schluessel()
    {
        var lego = new FakeLego(_ablage);
        lego.Ergebnisse.Enqueue(new Prozessergebnis(1, "", $"2027/01/12 18:00:00 [erp.firma.example] anbieter: HTTP 403: token {Geheim} in ?t={Uri.EscapeDataString(Geheim)} is invalid\n"));

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => new Legoquelle(lego, new FakeAcme()).HolenAsync(Wahl, Zugang, _ablage));

        Assert.Equal("anbieter hat den Zugang abgelehnt. Ist der Schlüssel richtig, noch gültig und darf er die Einträge dieser Domain ändern?"
            + " Meldung: [erp.firma.example] anbieter: HTTP 403: token … in ?t=… is invalid", fehler.Message);
        Assert.False(Directory.Exists(Path.Combine(_ablage, "certificates")));
    }

    [Fact]
    public async Task Ohne_Internet_und_bei_gesperrtem_Konto_startet_lego_gar_nicht()
    {
        var lego = new FakeLego(_ablage);
        async Task<string> Meldung(HttpMessageHandler netz) => (await Assert.ThrowsAsync<BetriebsException>(() => new Legoquelle(lego, netz).HolenAsync(Wahl, Zugang, _ablage))).Message;

        Assert.Contains("acme.example antwortet nicht wie erwartet. Hat die Maschine Internet?", await Meldung(new Getrennt()), StringComparison.Ordinal);
        Assert.Contains("Ratenbegrenzung", await Meldung(new FakeAcme { Fehler = """{"type":"urn:ietf:params:acme:error:rateLimited","detail":"too many"}""" }), StringComparison.Ordinal);
        Assert.Contains("eigenes Kundenkonto", await Meldung(new FakeAcme { Meta = """{"externalAccountRequired":true}""" }), StringComparison.Ordinal);
        Assert.Empty(lego.Aufrufe);
    }

    private sealed class Getrennt : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => throw new HttpRequestException("Name or service not known");
    }

    [Theory]
    [InlineData("acme: error: 429 :: POST :: urn:ietf:params:acme:error:rateLimited :: too many certificates already issued, retry after 2027-01-13 02:00:00 UTC", "Wieder möglich ab 2027-01-13 02:00:00 (UTC)")]
    [InlineData("acme: error: 400 :: urn:ietf:params:acme:error:rejectedIdentifier :: Domain name does not end with a valid public suffix (TLD)", "stellt für erp.firma.example nichts aus")]
    [InlineData("acme: error: 403 :: urn:ietf:params:acme:error:unauthorized :: Incorrect TXT record", "Nachweis im DNS nicht gefunden")]
    [InlineData("[erp.firma.example] acme: error presenting token: anbieter: failed to find zone firma.example.: zone could not be found", "gehört zu keiner Domain")]
    [InlineData("rfc2136: failed to insert: unexpected response code 'REFUSED' for _acme-challenge.erp.firma.example.", "gehört zu keiner Domain")]
    [InlineData("anbieter: failed to find zone firma.example.: Invalid request headers (6003)", "hat den Zugang abgelehnt")]
    [InlineData("rfc2136: failed to insert: DNS update failed: dns: bad authentication", "hat den Zugang abgelehnt")]
    [InlineData("anbieter: some credentials information are missing: ANBIETER_TOKEN", "fehlen Zugangsdaten")]
    [InlineData("unrecognized DNS provider: anbieter", "kennt den DNS-Anbieter anbieter nicht")]
    [InlineData("time limit exceeded: last error: NS ns.example. did not return the expected TXT record", "nicht rechtzeitig sichtbar")]
    [InlineData("Get \"https://api.example/\": dial tcp: lookup api.example: no such host", "ins Internet ist abgerissen")]
    [InlineData("etwas ganz anderes", "Der Abruf des Zertifikats ist gescheitert. Meldung: etwas ganz anderes")]
    public void Meldungen_sagen_was_zu_tun_ist(string ausgabe, string erwartet) =>
        Assert.Contains(erwartet, Legoquelle.Fehlertext($"2027/01/12 18:00:00 [INFO] [erp.firma.example] acme: Obtaining\n2027/01/12 18:00:01 {ausgabe}\n", "erp.firma.example", "anbieter"), StringComparison.Ordinal);
}
