using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TwErp.Betrieb.Plattform;

/// <summary>
/// Öffentliches Zertifikat mit lego aus der Distribution: Es kennt die Schnittstellen der DNS-Anbieter, TW-ERP nur deren Kennung. Zugangsdaten
/// bekommt es über die Umgebung, nicht über Argumente, die jeder in der Prozessliste sähe.
/// </summary>
/// <param name="netz">Abweichend nur im Test.</param>
public sealed partial class Legoquelle(IProzess prozess, HttpMessageHandler? netz = null) : IZertifikatsquelle
{
    private const string Programm = "/usr/bin/lego";

    /// <summary>
    /// lego verlangt eine E-Mail-Adresse und gäbe sie an den Dienst weiter. Das Konto legt deshalb <see cref="KontoAnlegenAsync"/> ohne Kontakt an;
    /// für lego ist das hier nur noch ein Ordnername.
    /// </summary>
    private const string Kontoname = "twerp";

    public async Task<bool> BereitstellenAsync(CancellationToken ct = default)
    {
        if (File.Exists(Programm))
        {
            return false;
        }
        var still = new Dictionary<string, string> { ["DEBIAN_FRONTEND"] = "noninteractive", ["NEEDRESTART_SUSPEND"] = "1" };
        (await prozess.AusfuehrenAsync("apt-get", ["update", "-qq"], still, ct: ct)).Pruefen("Paketlisten laden (apt-get update)");
        (await prozess.AusfuehrenAsync("apt-get", ["install", "-y", "-qq", "--no-install-recommends", "lego"], still, ct: ct)).Pruefen("Paket lego installieren (apt-get install lego)");
        return true;
    }

    public async Task<string> HolenAsync(Zertifikatwahl wahl, Dnszugang zugang, string ablage, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(wahl);
        ArgumentNullException.ThrowIfNull(zugang);
        var konto = Path.Combine(ablage, "accounts", new Uri(wahl.Acmeserver).Authority.Replace(':', '_'), Kontoname);
        var ergebnisse = Path.Combine(ablage, "certificates");
        List<string> argumente = ["--path", ablage, "--server", wahl.Acmeserver, "--accept-tos", "--email", Kontoname, "--domains", wahl.Name, "--dns", zugang.Anbieter];
        if (wahl.Dnsserver is { } dns)
        {
            argumente.AddRange(["--dns.resolvers", dns]);
        }
        argumente.Add("run");
        for (var versuch = 1; ; versuch++)
        {
            await KontoAnlegenAsync(wahl.Acmeserver, konto, ct);
            try
            {
                var lauf = await prozess.AusfuehrenAsync(Programm, argumente, zugang.Werte, ct: ct);
                if (lauf.ExitCode == 0)
                {
                    return await File.ReadAllTextAsync(Path.Combine(ergebnisse, wahl.Name + ".crt"), ct) + "\n" + await File.ReadAllTextAsync(Path.Combine(ergebnisse, wahl.Name + ".key"), ct);
                }
                var ausgabe = zugang.Schwaerzen(lauf.Fehler + "\n" + lauf.Ausgabe);
                if (versuch == 1 && ausgabe.Contains("acme:error:accountDoesNotExist", StringComparison.Ordinal))
                {
                    // Der Dienst kennt das Konto nicht mehr (Übungsdienste räumen auf): mit einem neuen noch einmal.
                    Directory.Delete(konto, recursive: true);
                    continue;
                }
                throw new BetriebsException(Fehlertext(ausgabe, wahl.Name, zugang.Anbieter));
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

    // ---------- Konto ----------

    /// <summary>Konto ohne Kontaktangabe (RFC 8555, 7.3), abgelegt wie lego es erwartet. Fragt auch sonst das Verzeichnis ab: So fällt fehlendes Internet sofort auf.</summary>
    private async Task KontoAnlegenAsync(string acmeserver, string ordner, CancellationToken ct)
    {
        var dienst = new Uri(acmeserver).Host;
        using var client = new HttpClient(netz ?? new HttpClientHandler(), disposeHandler: netz is null) { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("tw-erp");
        try
        {
            var verzeichnis = JsonNode.Parse(await client.GetStringAsync(new Uri(acmeserver), ct))!;
            var datei = Path.Combine(ordner, "account.json");
            if (File.Exists(datei))
            {
                return;
            }
            if (verzeichnis["meta"]?["externalAccountRequired"]?.GetValue<bool>() == true)
            {
                throw new BetriebsException($"{dienst} verlangt ein eigenes Kundenkonto; das unterstützt TW-ERP nicht. Ohne --acme-server gilt Let's Encrypt.");
            }
            using var schluessel = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var adresse = await AnmeldenAsync(client, schluessel, verzeichnis["newNonce"]!.GetValue<string>(), verzeichnis["newAccount"]!.GetValue<string>(), dienst, ct);
            Directory.CreateDirectory(Path.Combine(ordner, "keys"));
            Betriebsablauf.Ersetzen(Path.Combine(ordner, "keys", Kontoname + ".key"), Encoding.ASCII.GetBytes(schluessel.ExportECPrivateKeyPem() + "\n"), geheim: true);
            var konto = new JsonObject { ["email"] = Kontoname, ["registration"] = new JsonObject { ["body"] = new JsonObject { ["status"] = "valid" }, ["uri"] = adresse } };
            Betriebsablauf.Ersetzen(datei, Encoding.UTF8.GetBytes(konto.ToJsonString()), geheim: true);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or NullReferenceException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new BetriebsException($"Der Zertifikatsdienst {dienst} antwortet nicht wie erwartet. Hat die Maschine Internet? ({(e is OperationCanceledException ? "keine Antwort" : e.Message)})");
        }
    }

    private static async Task<string> AnmeldenAsync(HttpClient client, ECDsa schluessel, string nonceAdresse, string kontoAdresse, string dienst, CancellationToken ct)
    {
        var punkt = schluessel.ExportParameters(includePrivateParameters: false).Q;
        string? nonce = null;
        for (var versuch = 1; ; versuch++)
        {
            if (nonce is null)
            {
                using var frage = new HttpRequestMessage(HttpMethod.Head, nonceAdresse);
                using var leer = await client.SendAsync(frage, ct);
                nonce = leer.Headers.GetValues("Replay-Nonce").First();
            }
            var kopf = Base64Url(new JsonObject
            {
                ["alg"] = "ES256",
                ["jwk"] = new JsonObject { ["crv"] = "P-256", ["kty"] = "EC", ["x"] = Base64Url(punkt.X!), ["y"] = Base64Url(punkt.Y!) },
                ["nonce"] = nonce,
                ["url"] = kontoAdresse,
            });
            var inhalt = Base64Url(new JsonObject { ["termsOfServiceAgreed"] = true });
            var unterschrift = Base64Url(schluessel.SignData(Encoding.ASCII.GetBytes($"{kopf}.{inhalt}"), HashAlgorithmName.SHA256));
            using var daten = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["protected"] = kopf, ["payload"] = inhalt, ["signature"] = unterschrift }));
            daten.Headers.ContentType = new MediaTypeHeaderValue("application/jose+json");
            using var antwort = await client.PostAsync(new Uri(kontoAdresse), daten, ct);
            if (antwort.IsSuccessStatusCode)
            {
                return antwort.Headers.Location!.ToString();
            }
            var fehler = await antwort.Content.ReadAsStringAsync(ct);
            if (versuch < 4 && fehler.Contains("acme:error:badNonce", StringComparison.Ordinal))
            {
                nonce = null;
                continue;
            }
            throw new BetriebsException(Grenze(fehler, dienst) ?? $"{dienst} hat kein Konto angelegt: {Gekuerzt(fehler)}");
        }
    }

    private static string Base64Url(JsonObject json) => Base64Url(JsonSerializer.SerializeToUtf8Bytes(json));

    private static string Base64Url(byte[] daten) => System.Buffers.Text.Base64Url.EncodeToString(daten);

    // ---------- Meldungen ----------

    /// <summary>Was gescheitert ist und was zu tun ist; am Ende die Zeile von lego, denn jeder Anbieter meldet anders.</summary>
    /// <param name="ausgabe">Ohne Zugangsdaten (<see cref="Dnszugang.Schwaerzen"/>).</param>
    internal static string Fehlertext(string ausgabe, string name, string anbieter)
    {
        var zeilen = ausgabe.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(z => Zeitstempel().Replace(z, "")).ToList();
        var zeile = Gekuerzt(zeilen.LastOrDefault(z => z.StartsWith('[') && !z.StartsWith("[INFO]", StringComparison.Ordinal))
            ?? zeilen.LastOrDefault(z => !z.StartsWith("[INFO]", StringComparison.Ordinal)) ?? "keine Ausgabe");
        bool Steht(string muster) => Regex.IsMatch(ausgabe, muster, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var grund =
            Grenze(ausgabe, "Der Zertifikatsdienst") is { } grenze ? grenze
            : Steht(@"acme:error:(rejectedIdentifier|malformed|unsupportedIdentifier)") ? $"Der Zertifikatsdienst stellt für {name} nichts aus. Nötig ist ein Name unter einer Domain, die Ihnen im Internet gehört."
            : Steht(@"acme:error:caa") ? $"Ein CAA-Eintrag im DNS der Domain erlaubt diesem Zertifikatsdienst keine Zertifikate für {name}."
            : Steht(@"acme:error:(dns|unauthorized|incorrectResponse|connection)") ? "Der Zertifikatsdienst hat den Nachweis im DNS nicht gefunden. Zeigen die Namensserver der Domain wirklich auf diesen Anbieter?"
            : Steht(@"unrecognized DNS provider") ? $"lego kennt den DNS-Anbieter {anbieter} nicht. Kennungen: https://go-acme.github.io/lego/dns/"
            : Steht(@"credentials information are missing|missing credentials|\bmissing\b.*\b(key|token|secret|user|password|nameserver)\b") ? $"Für {anbieter} fehlen Zugangsdaten. Die nötigen Namen stehen unter https://go-acme.github.io/lego/dns/{anbieter}/"
            : Steht(@"NOTAUTH|BADKEY|BADSIG|bad (authentication|signature|key)|unauthori[sz]ed|forbidden|access denied|authentication|invalid (api|access|request headers|credential|token|key)|\b40[13]\b|permission|illegal base64") ? $"{anbieter} hat den Zugang abgelehnt. Ist der Schlüssel richtig, noch gültig und darf er die Einträge dieser Domain ändern?"
            : Steht(@"zone.{0,80}(not be found|not found|no matching)|(find|determine|locate).{0,40}zone|could not find the start of authority|NOTZONE|NXDOMAIN|unexpected response code") ? $"{name} gehört zu keiner Domain, die dieser Zugang verwalten darf. Name und Rechte des Schlüssels prüfen."
            : Steht(@"time limit exceeded|did not return the expected TXT|propagation") ? "Der Nachweis ist im DNS nicht rechtzeitig sichtbar geworden. Später noch einmal versuchen; beantwortet der Namensserver dieses Netzes die Domain selbst, hilft --dns-server mit der Adresse eines öffentlichen."
            : Steht(@"no such host|dial tcp|i/o timeout|network is unreachable|connection refused|TLS handshake") ? "Die Verbindung ins Internet ist abgerissen."
            : "Der Abruf des Zertifikats ist gescheitert.";
        return $"{grund} Meldung: {zeile}";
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

    [GeneratedRegex(@"^\d{4}/\d\d/\d\d \d\d:\d\d:\d\d ")]
    private static partial Regex Zeitstempel();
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
