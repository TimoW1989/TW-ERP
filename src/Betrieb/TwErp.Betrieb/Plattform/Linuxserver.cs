using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace TwErp.Betrieb.Plattform;

/// <summary>Echter Server: systemd, Caddy als Reverse Proxy, Systembenutzer.</summary>
[SupportedOSPlatform("linux")]
public sealed class Linuxserver(IProzess prozess, SystemdDienste dienste) : IServer
{
    private const string Caddyordner = "/etc/caddy";
    private const string Caddydatei = Caddyordner + "/Caddyfile";
    private const string Umgebungsordner = Caddyordner + "/twerp";

    /// <summary>Hier legt der Dienst <c>caddy</c> der Distribution seine Zertifizierungsstelle an.</summary>
    private const string Stammquelle = "/var/lib/caddy/.local/share/caddy/pki/authorities/local/root.crt";

    /// <summary>Damit der Befehl ohne Pfad geht.</summary>
    private const string Befehl = "/usr/local/sbin/twerp-betrieb";

    public string Rechnername => System.Net.Dns.GetHostEntry("").HostName is { Length: > 0 } name && name.Contains('.', StringComparison.Ordinal) && !name.StartsWith("localhost", StringComparison.Ordinal)
        ? name : Environment.MachineName;

    public async Task<bool> KontoAnlegenAsync(string konto, CancellationToken ct = default)
    {
        if (Linux.Konto(konto) is not null)
        {
            return false;
        }
        (await prozess.AusfuehrenAsync("useradd", ["--system", "--user-group", "--no-create-home", "--home-dir", "/nonexistent", "--shell", "/usr/sbin/nologin", konto], ct: ct))
            .Pruefen("useradd " + konto);
        return true;
    }

    public async Task<bool> ProxyAsync(Umgebungsprofil umgebung, string name, string stammzertifikat, string? zertifikat = null, bool neustart = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(umgebung);
        if (!File.Exists("/usr/bin/caddy"))
        {
            throw new BetriebsException("Der Reverse Proxy fehlt. Bitte das Einrichtungsskript benutzen oder ihn nachinstallieren: apt install caddy");
        }
        var geaendert = false;
        var vorhanden = File.Exists(Caddydatei) ? await File.ReadAllTextAsync(Caddydatei, ct) : null;
        if (Proxytexte.Hauptdatei(vorhanden) is { } haupt)
        {
            Betriebsablauf.Ersetzen(Caddydatei, Encoding.UTF8.GetBytes(haupt));
            geaendert = true;
        }
        Directory.CreateDirectory(Umgebungsordner);
        var datei = Path.Combine(Umgebungsordner, umgebung.Kennung + ".caddy");
        var inhalt = Proxytexte.Umgebung(name, umgebung.HostPort, Path.GetDirectoryName(stammzertifikat)!, Path.GetFileName(stammzertifikat), zertifikat);
        if (!File.Exists(datei) || await File.ReadAllTextAsync(datei, ct) != inhalt)
        {
            Betriebsablauf.Ersetzen(datei, Encoding.UTF8.GetBytes(inhalt));
            geaendert = true;
        }
        if (geaendert)
        {
            (await prozess.AusfuehrenAsync("caddy", ["adapt", "--config", Caddydatei, "--adapter", "caddyfile"], ct: ct)).Pruefen("Einstellungen des Reverse Proxy prüfen (caddy adapt)");
            (await prozess.AusfuehrenAsync("systemctl", ["enable", "--quiet", "caddy"], ct: ct)).Pruefen("systemctl enable caddy");
        }
        if (geaendert || neustart)
        {
            await dienste.StoppenAsync("caddy", ct);
        }
        // Gleich nach dem Ende des vorigen Laufs kann ein Anschluss noch kurz belegt sein, und die Unit der Distribution versucht es nur einmal.
        // Vier Versuche in neun Sekunden: Ab dem sechsten in zehn Sekunden sperrte systemd den Dienst.
        for (var versuch = 1; ; versuch++)
        {
            try
            {
                await dienste.StartenAsync("caddy", ct);
                break;
            }
            catch (BetriebsException) when (versuch < 4)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
                continue;
            }
            catch (BetriebsException) when (File.Exists("/usr/bin/ss"))
            {
                var belegt = Proxytexte.FremdeBelegung((await prozess.AusfuehrenAsync("ss", ["-Hltnp", "( sport = :80 or sport = :443 )"], ct: ct)).Ausgabe);
                if (belegt is null)
                {
                    throw;
                }
                throw new BetriebsException($"Der Reverse Proxy startet nicht, weil ein anderes Programm seine Anschlüsse (80, 443) belegt: {belegt}. TW-ERP braucht dafür eine eigene Maschine; sonst das andere Programm beenden und den Befehl wiederholen.");
            }
        }
        for (var i = 0; i < 60 && !File.Exists(Stammquelle); i++)
        {
            await Task.Delay(500, ct);
        }
        if (!File.Exists(Stammquelle))
        {
            throw new BetriebsException("Der Reverse Proxy hat keine Zertifizierungsstelle angelegt. Grund nachlesen: journalctl -u caddy -n 50");
        }
        var stamm = await File.ReadAllBytesAsync(Stammquelle, ct);
        if (!File.Exists(stammzertifikat) || !(await File.ReadAllBytesAsync(stammzertifikat, ct)).AsSpan().SequenceEqual(stamm))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(stammzertifikat)!);
            Betriebsablauf.Ersetzen(stammzertifikat, stamm);
            geaendert = true;
        }
        return geaendert;
    }

    public Task<Gesundheitsantwort?> UeberProxyAsync(string name, string? stammzertifikat, CancellationToken ct = default) =>
        AbfragenAsync(new Uri($"https://{name}/health"), stammzertifikat, ueberDiesenRechner: true, ct);

    public async Task<bool> ZeitplanAsync(Umgebungsprofil umgebung, Layout layout, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(umgebung);
        ArgumentNullException.ThrowIfNull(layout);
        var geaendert = await dienste.SchreibenAsync(umgebung.Selbsttestdienst + ".service",
            SystemdUnits.Selbsttest(umgebung.Selbsttestdienst, umgebung, layout.Aktuell(umgebung.Kennung), layout.Konfig(umgebung.Kennung), layout.Daten(umgebung.Kennung)), ct);
        var programm = Path.Combine(layout.BetriebAktuell, Layout.BetriebExe);
        geaendert |= await dienste.SchreibenAsync(umgebung.Sicherungsdienst + ".service", SystemdUnits.Sicherung(umgebung.Sicherungsdienst, umgebung, programm, layout.Wurzel), ct);
        var zeit = umgebung.Sicherungsdienst + ".timer";
        geaendert |= await dienste.SchreibenAsync(zeit, SystemdUnits.Sicherungszeit(umgebung.Sicherungsdienst, umgebung), ct);
        (await prozess.AusfuehrenAsync("systemctl", ["enable", "--quiet", "--now", zeit], ct: ct)).Pruefen("systemctl enable " + zeit);
        if (new FileInfo(Befehl) is var link && link.LinkTarget != programm && (link.LinkTarget is not null || !link.Exists))
        {
            link.Delete();
            File.CreateSymbolicLink(Befehl, programm);
            geaendert = true;
        }
        return geaendert;
    }

    public async Task<bool> VerlaengerungAsync(Umgebungsprofil umgebung, Layout layout, bool an, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(umgebung);
        ArgumentNullException.ThrowIfNull(layout);
        var (dienst, zeit) = (umgebung.Zertifikatsdienst + ".service", umgebung.Zertifikatsdienst + ".timer");
        if (!an)
        {
            return await dienste.EntfernenAsync(zeit, ct) | await dienste.EntfernenAsync(dienst, ct);
        }
        var geaendert = await dienste.SchreibenAsync(dienst,
            SystemdUnits.Verlaengerung(umgebung.Zertifikatsdienst, umgebung, Path.Combine(layout.BetriebAktuell, Layout.BetriebExe), layout.Wurzel), ct)
            | await dienste.SchreibenAsync(zeit, SystemdUnits.Verlaengerungszeit(umgebung.Zertifikatsdienst, umgebung), ct);
        (await prozess.AusfuehrenAsync("systemctl", ["enable", "--quiet", "--now", zeit], ct: ct)).Pruefen("systemctl enable " + zeit);
        return geaendert;
    }

    public async Task<bool> FuehrtHierherAsync(string name, CancellationToken ct = default)
    {
        try
        {
            var eigene = NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).ToHashSet();
            return (await System.Net.Dns.GetHostAddressesAsync(name, ct)).Any(eigene.Contains);
        }
        catch (Exception e) when (e is SocketException or NetworkInformationException)
        {
            return false;
        }
    }

    public async Task<Leseschutz> LeseschutzAsync(Umgebungsprofil umgebung, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(umgebung);
        var datei = SystemdUnits.Selbsttestausgabe(umgebung.Selbsttestdienst);
        var lauf = await prozess.AusfuehrenAsync("systemctl", ["start", umgebung.Selbsttestdienst], ct: ct);
        var ausgabe = File.Exists(datei) ? await File.ReadAllLinesAsync(datei, ct) : [];
        return new Leseschutz(lauf.ExitCode == 0 && SystemdUnits.SchutzWirksam(ausgabe), string.Join(" / ", ausgabe.Where(z => z.Length > 0).TakeLast(5)));
    }

    public async Task<Gesundheitsantwort?> AndereMaschineAsync(Uri adresse, string stammzertifikat, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(adresse);
        // Zuerst wie ein Browser: Mit öffentlichem Zertifikat braucht es kein gemerktes, auch wenn von früher noch eines da ist.
        if (await AbfragenAsync(new Uri(adresse, "health"), stammzertifikat: null, ueberDiesenRechner: false, ct) is { } oeffentlich)
        {
            return oeffentlich;
        }
        if (!File.Exists(stammzertifikat))
        {
            try
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 64 << 10 };
                using var zertifikat = X509Certificate2.CreateFromPem(await client.GetStringAsync(new Uri($"http://{adresse.Host}/stammzertifikat.crt"), ct));
                Betriebsablauf.Ersetzen(stammzertifikat, Encoding.ASCII.GetBytes(zertifikat.ExportCertificatePem() + "\n"));
            }
            catch (Exception e) when (e is HttpRequestException or CryptographicException or ArgumentException || (e is OperationCanceledException && !ct.IsCancellationRequested))
            {
                return null;
            }
        }
        return await AbfragenAsync(new Uri(adresse, "health"), stammzertifikat, ueberDiesenRechner: false, ct);
    }

    /// <summary>Fragt über HTTPS und vertraut dabei genau einer Zertifizierungsstelle, ohne Angabe denen des Systems.</summary>
    private static async Task<Gesundheitsantwort?> AbfragenAsync(Uri adresse, string? stammzertifikat, bool ueberDiesenRechner, CancellationToken ct)
    {
        try
        {
            using var stamm = stammzertifikat is null ? null : X509CertificateLoader.LoadCertificateFromFile(stammzertifikat);
            using var handler = new SocketsHttpHandler
            {
                UseProxy = false,
                AllowAutoRedirect = false,
            };
            if (stamm is not null)
            {
                handler.SslOptions = new SslClientAuthenticationOptions
                {
                    CertificateChainPolicy = new X509ChainPolicy
                    {
                        TrustMode = X509ChainTrustMode.CustomRootTrust,
                        CustomTrustStore = { stamm },
                        RevocationMode = X509RevocationMode.NoCheck,
                    },
                };
            }
            if (ueberDiesenRechner)
            {
                // Der Name muss auf diesem Rechner noch nicht auflösbar sein; Name und Zertifikat werden trotzdem geprüft.
                handler.ConnectCallback = async (_, abbruch) =>
                {
                    var verbindung = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        await verbindung.ConnectAsync("127.0.0.1", 443, abbruch);
                        return new NetworkStream(verbindung, ownsSocket: true);
                    }
                    catch
                    {
                        verbindung.Dispose();
                        throw;
                    }
                };
            }
            using var gesundheit = new HttpGesundheit(handler);
            return await gesundheit.AbfragenAsync(adresse, ct);
        }
        catch (Exception e) when (e is CryptographicException or IOException)
        {
            return null;
        }
    }
}

/// <summary>Einstellungen des Reverse Proxy; ohne Zugriff auf das System, damit sie sich überall prüfen lassen.</summary>
public static class Proxytexte
{
    private const string Kopf = "# Angelegt von twerp-betrieb; „einrichten“ stellt diesen Inhalt wieder her.\n";
    private const string Einbindung = "import /etc/caddy/twerp/*.caddy";

    /// <summary>Aus der Beispieldatei, die das Paket der Distribution mitbringt.</summary>
    private const string Beispiel = "The Caddyfile is an easy way to configure your Caddy web server";

    /// <summary>
    /// Inhalt der Hauptdatei oder null, wenn die vorhandene bleibt. Ohne Fernsteuerung (<c>admin off</c>): Kein Dienst auf dem Rechner soll den
    /// Proxy umstellen können.
    /// </summary>
    public static string? Hauptdatei(string? vorhanden)
    {
        const string eigene = Kopf + """
            {
            	admin off
            	skip_install_trust
            	pki {
            		ca local {
            			name "TW-ERP"
            			root_cn "TW-ERP Stammzertifikat"
            			intermediate_cn "TW-ERP Zwischenzertifikat"
            		}
            	}
            }


            """ + Einbindung + "\n";
        if (vorhanden == eigene)
        {
            return null;
        }
        if (string.IsNullOrWhiteSpace(vorhanden) || vorhanden.StartsWith(Kopf, StringComparison.Ordinal) || vorhanden.Contains(Beispiel, StringComparison.Ordinal))
        {
            return eigene;
        }
        return vorhanden.Split('\n').Any(z => z.Trim() == Einbindung)
            ? null
            : throw new BetriebsException($"/etc/caddy/Caddyfile gehört zu etwas anderem und bleibt unverändert. Bitte dort diese Zeile ergänzen und den Befehl wiederholen: {Einbindung}");
    }

    /// <summary>Wer laut <c>ss -Hltnp</c> außer dem Proxy lauscht, z. B. „nginx auf 0.0.0.0:443“; null, wenn niemand.</summary>
    public static string? FremdeBelegung(string ausgabe)
    {
        var fremde = ausgabe.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(z => z.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(f => f.Length > 3)
            .Select(f => (Ort: f[3], Wer: f[^1].Split('"') is { Length: > 1 } t ? t[1] : "unbekannt")).Where(f => f.Wer != "caddy").Select(f => $"{f.Wer} auf {f.Ort}").Distinct().ToList();
        return fremde.Count == 0 ? null : string.Join(", ", fremde);
    }

    /// <summary>
    /// Ein Name mit HTTPS vor dem Host. Über HTTP gibt es nur das Stammzertifikat (ohne Schlüssel): Bevor ein Gerät ihm vertraut, könnte es HTTPS
    /// nur mit Warnung öffnen. Mit öffentlichem Zertifikat entfällt es. Dessen Datei enthält auch den Schlüssel und steht deshalb zweimal da.
    /// </summary>
    public static string Umgebung(string name, int port, string stammordner, string stammdatei, string? zertifikat = null) => zertifikat is not null ? Kopf + $$"""
        https://{{name}} {
        	tls {{zertifikat}} {{zertifikat}}
        	reverse_proxy 127.0.0.1:{{port}}
        }

        http://{{name}} {
        	redir https://{{name}}{uri} permanent
        }

        """ : Kopf + $$"""
        https://{{name}} {
        	tls internal
        	reverse_proxy 127.0.0.1:{{port}}
        }

        http://{{name}} {
        	handle /{{stammdatei}} {
        		root * {{stammordner}}
        		header Content-Type application/x-x509-ca-cert
        		file_server
        	}
        	handle {
        		redir https://{{name}}{uri} permanent
        	}
        }

        """;
}
