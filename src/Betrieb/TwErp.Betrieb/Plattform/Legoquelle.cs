using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TwErp.Betrieb.Plattform;

/// <summary>Festgelegte Fassung von lego. Eine neue trägt man hier mit beiden Prüfsummen ein; die Server laden sie vor dem nächsten Abruf.</summary>
/// <param name="Paket">SHA-256 des Archivs für linux_amd64, wie das Projekt sie veröffentlicht.</param>
/// <param name="Programm">SHA-256 der Datei „lego“ darin.</param>
internal sealed record Legofassung(string Nummer, string Paket, string Programm)
{
    public static readonly Legofassung Aktuell = new(
        "5.10.3", "7cc659e72831edb002a772269b8c23eddb258f620ab2b3406bda52ea3223aa24", "36a80202a16d3c075830e149d2427cf9c37399530c6529c5e8da2c02c7bd9138");

    public Uri Adresse => new($"https://github.com/go-acme/lego/releases/download/v{Nummer}/lego_v{Nummer}_linux_amd64.tar.gz");
}

/// <summary>
/// Öffentliches Zertifikat mit dem Programm lego: Es kennt die Schnittstellen der DNS-Anbieter, TW-ERP nur deren Kennung. Benutzt wird die Ausgabe
/// des Projekts, denn das Paket von Debian und Ubuntu lässt viele Anbieter weg, darunter Cloudflare. Zugangsdaten bekommt es über die Umgebung,
/// nicht über Argumente, die jeder in der Prozessliste sähe.
/// </summary>
/// <param name="netz">Abweichend nur im Test, ebenso <paramref name="fassung"/>.</param>
internal sealed partial class Legoquelle(IProzess prozess, HttpMessageHandler? netz = null, Legofassung? fassung = null) : IZertifikatsquelle
{
    private const string Dateiname = "lego";

    private const long MaxPaket = 100L << 20;

    private readonly Legofassung _fassung = fassung ?? Legofassung.Aktuell;

    // ---------- Programm ----------

    public async Task<Zertifikatprogramm> BereitstellenAsync(string ordner, CancellationToken ct = default)
    {
        var ziel = Path.Combine(ordner, _fassung.Nummer);
        var programm = Path.Combine(ziel, Dateiname);
        if (File.Exists(programm) && Summe(await File.ReadAllBytesAsync(programm, ct)) == _fassung.Programm)
        {
            return new(programm, null);
        }
        var andere = Directory.GetDirectories(ordner).Where(d => d != ziel).ToList();
        try
        {
            await LadenAsync(ziel, ct);
        }
        catch (Exception e) when (e is BetriebsException or IOException)
        {
            // Beim Laden geprüft, und den Ordner ändert nur root.
            var vorhanden = andere.Where(d => Version.TryParse(Path.GetFileName(d), out _) && File.Exists(Path.Combine(d, Dateiname)))
                .MaxBy(d => Version.Parse(Path.GetFileName(d)));
            return vorhanden is null
                ? throw new BetriebsException($"Das Programm lego {_fassung.Nummer}, das Zertifikate holt, ließ sich nicht laden. {e.Message}", 10)
                : new(Path.Combine(vorhanden, Dateiname), $"WARNUNG: lego {_fassung.Nummer} ließ sich nicht laden, {Path.GetFileName(vorhanden)} wird weiter benutzt. {e.Message}");
        }
        andere.ForEach(d => Directory.Delete(d, recursive: true));
        return new(programm, $"geladen und geprüft: lego {_fassung.Nummer} (holt Zertifikate)");
    }

    /// <summary>Erst nach der Prüfung steht etwas im Ordner der Fassung, und dann vollständig.</summary>
    private async Task LadenAsync(string ziel, CancellationToken ct)
    {
        byte[] paket;
        using (var client = new HttpClient(netz ?? new HttpClientHandler(), disposeHandler: netz is null) { Timeout = TimeSpan.FromMinutes(10), MaxResponseContentBufferSize = MaxPaket })
        {
            try
            {
                paket = await client.GetByteArrayAsync(_fassung.Adresse, ct);
            }
            catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !ct.IsCancellationRequested))
            {
                throw new BetriebsException($"github.com ist nicht erreichbar oder antwortet nicht wie erwartet. Internetverbindung, Proxy und Firewall dieser Maschine prüfen, dann den Befehl wiederholen. ({(e is OperationCanceledException ? "keine Antwort" : e.Message)})", 10);
            }
        }
        if (Summe(paket) != _fassung.Paket)
        {
            throw new BetriebsException("Die Prüfsumme der geladenen Datei stimmt nicht; sie wurde verworfen und nicht ausgeführt. Später noch einmal versuchen.", 10);
        }
        var neu = ziel + ".neu";
        if (Directory.Exists(neu))
        {
            Directory.Delete(neu, recursive: true);
        }
        Directory.CreateDirectory(neu);
        await using (var inhalt = new GZipStream(new MemoryStream(paket), CompressionMode.Decompress))
        await using (var archiv = new TarReader(inhalt))
        {
            while (await archiv.GetNextEntryAsync(cancellationToken: ct) is { } eintrag)
            {
                // Die Lizenz (MIT) gehört dazu.
                if (eintrag.Name is Dateiname or "LICENSE" && eintrag.DataStream is { } daten)
                {
                    await using var datei = new FileStream(Path.Combine(neu, eintrag.Name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    if (OperatingSystem.IsLinux())
                    {
                        File.SetUnixFileMode(datei.SafeFileHandle, UnixFileMode.UserRead | UnixFileMode.UserWrite | (eintrag.Name == Dateiname ? UnixFileMode.UserExecute : 0));
                    }
                    await daten.CopyToAsync(datei, ct);
                    datei.Flush(flushToDisk: true);
                }
            }
        }
        if (Directory.Exists(ziel))
        {
            Directory.Delete(ziel, recursive: true);
        }
        Directory.Move(neu, ziel);
    }

    private static string Summe(byte[] daten) => Convert.ToHexStringLower(SHA256.HashData(daten));

    // ---------- Abruf ----------

    public async Task<string> HolenAsync(string programm, Zertifikatwahl wahl, Dnszugang zugang, string ablage, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(wahl);
        ArgumentNullException.ThrowIfNull(zugang);
        var ergebnisse = Path.Combine(ablage, "certificates");
        // Ohne --email bekommt der Zertifikatsdienst keinen Kontakt. Den Nachweis prüft lego bei den Namensservern der Domain; der des Netzes
        // (disable-rns) merkte sich nach einem Fehlversuch „gibt es nicht“ und hielte nur auf.
        List<string> argumente = ["--log.format", "json", "run", "--path", ablage, "--server", wahl.Acmeserver, "--accept-tos", "--key-type", "EC256",
            "--domains", wahl.Name, "--dns", zugang.Anbieter, "--dns.propagation.disable-rns"];
        if (wahl.Dnsserver is { } dns)
        {
            argumente.AddRange(["--dns.resolvers", dns]);
        }
        for (var versuch = 1; ; versuch++)
        {
            try
            {
                var lauf = await prozess.AusfuehrenAsync(programm, argumente, zugang.Werte, ct: ct);
                if (lauf.ExitCode == 0)
                {
                    return await File.ReadAllTextAsync(Path.Combine(ergebnisse, wahl.Name + ".crt"), ct) + "\n" + await File.ReadAllTextAsync(Path.Combine(ergebnisse, wahl.Name + ".key"), ct);
                }
                var meldung = zugang.Schwaerzen(Fehlerzeile(lauf.Fehler + "\n" + lauf.Ausgabe));
                if (versuch == 1 && meldung.Contains("acme:error:accountDoesNotExist", StringComparison.Ordinal) && Directory.Exists(Path.Combine(ablage, "accounts")))
                {
                    // Der Dienst kennt das Konto nicht mehr (Übungsdienste räumen auf): mit einem neuen noch einmal.
                    Directory.Delete(Path.Combine(ablage, "accounts"), recursive: true);
                    continue;
                }
                throw new BetriebsException(Fehlertext(meldung, wahl.Name, zugang.Anbieter));
            }
            finally
            {
                // Zertifikat und Schlüssel liegen nur an einer Stelle: dort, wo der Reverse Proxy sie liest.
                if (Directory.Exists(ergebnisse))
                {
                    Directory.Delete(ergebnisse, recursive: true);
                }
            }
        }
    }

    // ---------- Meldungen ----------

    /// <summary>Die letzte Warnung oder der Fehler, mit dem lego endet. Es schreibt je Zeile ein JSON-Objekt.</summary>
    internal static string Fehlerzeile(string ausgabe)
    {
        var letzte = "keine Ausgabe";
        foreach (var zeile in ausgabe.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                if (JsonNode.Parse(zeile) is JsonObject o && o["level"]?.ToString() is not ("INFO" or "DEBUG"))
                {
                    letzte = o["error"]?.ToString() ?? o["msg"]?.ToString() ?? zeile;
                }
            }
            catch (JsonException)
            {
                letzte = zeile;
            }
        }
        return letzte;
    }

    /// <summary>Was gescheitert ist und was zu tun ist; am Ende die Meldung von lego, denn jeder Anbieter meldet anders.</summary>
    /// <param name="meldung">Ohne Zugangsdaten (<see cref="Dnszugang.Schwaerzen"/>).</param>
    internal static string Fehlertext(string meldung, string name, string anbieter)
    {
        bool Steht(string muster) => Regex.IsMatch(meldung, muster, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var grund =
            Grenze(meldung, "Der Zertifikatsdienst") is { } grenze ? grenze
            : Steht(@"acme:error:(rejectedIdentifier|malformed|unsupportedIdentifier)") ? $"Der Zertifikatsdienst stellt für {name} nichts aus. Nötig ist ein Name unter einer Domain, die Ihnen im Internet gehört."
            : Steht(@"acme:error:caa") ? $"Ein CAA-Eintrag im DNS der Domain erlaubt diesem Zertifikatsdienst keine Zertifikate für {name}."
            : Steht(@"acme:error:(dns|unauthorized|incorrectResponse|connection)") ? "Der Zertifikatsdienst hat den Nachweis im DNS nicht gefunden. Zeigen die Namensserver der Domain wirklich auf diesen Anbieter?"
            : Steht(@"unrecognized DNS provider") ? $"lego kennt den DNS-Anbieter {anbieter} nicht. Kennungen: https://go-acme.github.io/lego/dns/"
            : Steht("External Account Binding|acme:error:externalAccountRequired") ? "Der Zertifikatsdienst verlangt ein eigenes Kundenkonto; das unterstützt TW-ERP nicht. Ohne --acme-server gilt Let's Encrypt."
            : Steht(@"time limit exceeded|did not return the expected TXT|propagation") ? "Der Nachweis ist im DNS nicht rechtzeitig sichtbar geworden. Später noch einmal versuchen; beantwortet der Namensserver dieses Netzes die Domain selbst, hilft --dns-server mit der Adresse eines öffentlichen."
            : Steht(@"NOTAUTH|BADKEY|BADSIG|bad (authentication|signature|key)|unauthori[sz]ed|forbidden|access denied|authentication|invalid (api|access|request headers|credential|token|key)|\b40[13]\b|permission|illegal base64") ? $"{anbieter} hat den Zugang abgelehnt. Ist der Schlüssel richtig, noch gültig und darf er die Einträge dieser Domain ändern?"
            : Steht(@"credentials information are missing|missing credentials|\bmissing\b.*\b(key|token|secret|user|password|nameserver)\b") ? $"Für {anbieter} fehlen Zugangsdaten. Die nötigen Namen stehen unter https://go-acme.github.io/lego/dns/{anbieter}/"
            : Steht(@"zone.{0,80}(not be found|not found|no matching)|(find|determine|locate).{0,40}zone|could not find the start of authority|NOTZONE|NXDOMAIN|unexpected response (code|for)") ? $"{name} gehört zu keiner Domain, die dieser Zugang verwalten darf. Name und Rechte des Schlüssels prüfen."
            : Steht(@"no such host|dial tcp|i/o timeout|network is unreachable|connection refused|TLS handshake") ? "Die Verbindung zum Zertifikatsdienst oder zum DNS-Anbieter kommt nicht zustande. Hat die Maschine Internet?"
            : "Der Abruf des Zertifikats ist gescheitert.";
        return $"{grund} Meldung: {Gekuerzt(meldung)}";
    }

    private static string? Grenze(string ausgabe, string wer) =>
        !ausgabe.Contains("acme:error:rateLimited", StringComparison.Ordinal) ? null
        : $"{wer} nimmt gerade keine weiteren Anfragen an, weil zu viele kamen (Ratenbegrenzung)."
            + (Wiederab().Match(ausgabe) is { Success: true } m ? $" Wieder möglich ab {m.Groups[1].Value} (UTC)." : " In einigen Stunden noch einmal versuchen; zum Ausprobieren --probe benutzen.");

    private static string Gekuerzt(string text)
    {
        var zeile = string.Join(' ', text.Split(['\r', '\n', '\t', ' '], StringSplitOptions.RemoveEmptyEntries));
        return zeile.Length > 400 ? zeile[..400] + " …" : zeile;
    }

    [GeneratedRegex(@"retry after (\d{4}-\d\d-\d\d[T ]\d\d:\d\d(:\d\d)?)")]
    private static partial Regex Wiederab();
}

/// <summary>Fragt verdeckt nach einem Geheimnis: am Bildschirm mit dem Programm von systemd, sonst die nächste Zeile der Standardeingabe.</summary>
internal static class Geheimeingabe
{
    public static async Task<string?> FragenAsync(IProzess prozess, string name, CancellationToken ct)
    {
        if (Console.IsInputRedirected)
        {
            return await Console.In.ReadLineAsync(ct);
        }
        var antwort = await prozess.AusfuehrenAsync("systemd-ask-password", ["--timeout=0", $"{name} (Eingabe bleibt verdeckt):"], ct: ct);
        return antwort.ExitCode == 0 ? antwort.Ausgabe : null;
    }
}
