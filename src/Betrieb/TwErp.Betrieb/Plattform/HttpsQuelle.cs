using System.Net;
using System.Text.Json;
using TwErp.Betrieb.Vertrag;

namespace TwErp.Betrieb.Plattform;

/// <summary>
/// Bezugsquelle des Betriebsdienstes: Releases des fest eingestellten Repositorys, nur über HTTPS und ohne Anmeldung. Die
/// Anfragen nennen nichts über Betrieb, Version oder Benutzer; der User-Agent ist allgemein (die Schnittstelle verlangt einen).
/// </summary>
public sealed class HttpsQuelle : IReleaseQuelle, IVeroeffentlichungen, IDisposable
{
    private const long MaxPaket = 1L << 30;
    private const long MaxText = 4L << 20;

    /// <summary>Mehr Versionen und längere Änderungslisten zeigt die Oberfläche nicht.</summary>
    private const int MaxVersionen = 30;
    private const int MaxZeilen = 60;
    private const int MaxZeichen = 300;

    private readonly HttpClient _client;
    private readonly string _repository;

    /// <param name="handler">Nur für Tests; sonst Standard (Weiterleitungen nur von HTTPS nach HTTPS, keine Cookies).</param>
    public HttpsQuelle(string repository, HttpMessageHandler? handler = null)
    {
        _repository = repository;
        _client = new HttpClient(handler ?? new SocketsHttpHandler { UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(15) })
        {
            Timeout = TimeSpan.FromMinutes(15),
        };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("update-check/1.0");
    }

    public async Task<string> HolenAsync(string version, string paketname, string zielordner, CancellationToken ct = default)
    {
        foreach (var name in new[] { "SHA256SUMS", paketname })
        {
            var adresse = new Uri($"https://github.com/{_repository}/releases/download/v{version}/{name}");
            await using var ziel = new FileStream(Path.Combine(zielordner, name), FileMode.Create, FileAccess.Write, FileShare.None);
            await LadenAsync(adresse, ziel, name == paketname ? MaxPaket : MaxText, $"Version {version} ist nicht veröffentlicht oder hat kein Paket {name}.", ct);
        }
        return Path.Combine(zielordner, paketname);
    }

    public async Task<IReadOnlyList<Veroeffentlichung>> LadenAsync(CancellationToken ct = default)
    {
        using var puffer = new MemoryStream();
        using var zeit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        zeit.CancelAfter(TimeSpan.FromSeconds(30));
        await LadenAsync(new Uri($"https://api.github.com/repos/{_repository}/releases?per_page={MaxVersionen}"), puffer, MaxText,
            "Die eingestellte Bezugsquelle gibt es nicht.", zeit.Token, ct);
        try
        {
            using var json = JsonDocument.Parse(puffer.ToArray());
            return
            [
                .. json.RootElement.EnumerateArray()
                    .Where(r => !r.GetProperty("draft").GetBoolean() && r.GetProperty("tag_name").GetString() is ['v', .. var v] && Versionsnummer.IstGueltig(v))
                    .Select(r => new Veroeffentlichung(
                        r.GetProperty("tag_name").GetString()![1..],
                        r.GetProperty("published_at").TryGetDateTimeOffset(out var datum) ? datum : null,
                        r.GetProperty("prerelease").GetBoolean(),
                        Aenderungen(r.GetProperty("body").GetString())))
                    .OrderByDescending(v => Version.Parse(v.Version)),
            ];
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new BetriebsException("Die Bezugsquelle hat unerwartet geantwortet (Format).", 10);
        }
    }

    /// <summary>Aufzählungspunkte aus dem Release-Text (CHANGES.md); alles andere bleibt weg.</summary>
    internal static IReadOnlyList<string> Aenderungen(string? text) =>
    [
        .. (text ?? "").Split('\n', StringSplitOptions.TrimEntries).Where(z => z.StartsWith("- ", StringComparison.Ordinal))
            .Select(z => z[2..].Trim()).Where(z => z.Length > 0).Select(z => z.Length > MaxZeichen ? z[..MaxZeichen] + " …" : z).Take(MaxZeilen),
    ];

    private Task LadenAsync(Uri adresse, Stream ziel, long hoechstens, string fehlt, CancellationToken ct) => LadenAsync(adresse, ziel, hoechstens, fehlt, ct, ct);

    /// <param name="ct">Abbruch oder Zeitgrenze.</param>
    /// <param name="abbruch">Nur der Abbruch von außen: der bleibt ein Abbruch, eine Zeitgrenze wird zur Meldung.</param>
    private async Task LadenAsync(Uri adresse, Stream ziel, long hoechstens, string fehlt, CancellationToken ct, CancellationToken abbruch)
    {
        try
        {
            using var antwort = await _client.GetAsync(adresse, HttpCompletionOption.ResponseHeadersRead, ct);
            if (antwort.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
            {
                throw new BetriebsException("Die Bezugsquelle leitet auf eine unverschlüsselte Adresse um – Abbruch.", 10);
            }
            if (antwort.StatusCode == HttpStatusCode.NotFound)
            {
                throw new BetriebsException(fehlt, 10);
            }
            if (!antwort.IsSuccessStatusCode)
            {
                throw new BetriebsException($"Die Bezugsquelle antwortet mit Status {(int)antwort.StatusCode}. Bitte später erneut versuchen.", 10);
            }
            await using var quelle = await antwort.Content.ReadAsStreamAsync(ct);
            var puffer = new byte[81920];
            long gesamt = 0;
            for (int n; (n = await quelle.ReadAsync(puffer, ct)) > 0;)
            {
                gesamt += n;
                if (gesamt > hoechstens)
                {
                    throw new BetriebsException("Die Datei der Bezugsquelle ist unerwartet groß – Abbruch.", 10);
                }
                await ziel.WriteAsync(puffer.AsMemory(0, n), ct);
            }
        }
        catch (Exception e) when ((e is HttpRequestException or HttpIOException or OperationCanceledException) && !abbruch.IsCancellationRequested)
        {
            throw new BetriebsException("Keine Verbindung zur Bezugsquelle. Internetverbindung, Proxy und Firewall dieses Rechners prüfen.", 10);
        }
    }

    public void Dispose() => _client.Dispose();
}
