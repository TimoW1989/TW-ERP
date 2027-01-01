using System.Globalization;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TwErp.Betrieb.Plattform;

/// <summary><c>TwErp.Host --version</c> und <c>TwErp.Host migrieren</c> aus einem Release-Ordner.</summary>
public sealed partial class HostProgramm(IProzess prozess) : IHostProgramm
{
    public async Task<string> VersionAsync(string releaseOrdner, CancellationToken ct = default)
    {
        var exe = Path.Combine(releaseOrdner, Layout.HostExe);
        if (!File.Exists(exe))
        {
            throw new BetriebsException($"{exe} fehlt – kein vollständiges Release.");
        }
        return (await prozess.AusfuehrenAsync(exe, ["--version"], ct: ct)).Pruefen("TwErp.Host --version").Ausgabe.Trim();
    }

    public async Task<Migrationslauf> MigrierenAsync(string releaseOrdner, string konfig, bool markeSetzen, CancellationToken ct = default)
    {
        List<string> argumente = [];
        var programm = Path.Combine(releaseOrdner, Layout.HostExe);
        if (OperatingSystem.IsLinux() && Environment.IsPrivilegedProcess)
        {
            // Als Dienstbenutzer: Was im Release steht, bekommt beim Migrieren nicht mehr Rechte als im Betrieb.
            var kennung = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(konfig))))!;
            var konto = Umgebungsprofil.Fuer(kennung).Dienstkonto;
            argumente = ["-C", releaseOrdner, "LANG=de_DE.UTF-8", "setpriv", $"--reuid={konto}", $"--regid={konto}", "--clear-groups", "--no-new-privs", programm];
            programm = "env";
        }
        argumente.AddRange(markeSetzen ? ["migrieren", "--marke-setzen", "--konfig", konfig] : ["migrieren", "--konfig", konfig]);
        var ergebnis = await prozess.AusfuehrenAsync(programm, argumente,
            new Dictionary<string, string> { ["ASPNETCORE_ENVIRONMENT"] = "Production" }, ct: ct);
        var treffer = Angewendet().Match(ergebnis.Ausgabe);
        return new Migrationslauf(
            ergebnis.ExitCode,
            treffer.Success ? int.Parse(treffer.Groups[1].Value, CultureInfo.InvariantCulture) : 0,
            ergebnis.Fehler.Trim());
    }

    public async Task<string> BetriebsversionAsync(string ordner, CancellationToken ct = default) =>
        (await prozess.AusfuehrenAsync(Path.Combine(ordner, Layout.BetriebExe), ["version"], ct: ct)).Pruefen("twerp-betrieb version").Ausgabe.Trim();

    [GeneratedRegex(@"MIGRATIONEN_ANGEWENDET=(\d+)")]
    private static partial Regex Angewendet();
}

/// <summary><c>GET /health</c> mit kurzer Zeitgrenze.</summary>
/// <param name="handler">Für HTTPS mit eigener Zertifizierungsstelle; sonst Standard.</param>
public sealed class HttpGesundheit(HttpMessageHandler? handler = null) : IGesundheit, IDisposable
{
    private readonly HttpClient _client = new(handler ?? new HttpClientHandler()) { Timeout = TimeSpan.FromSeconds(3) };

    private sealed record Antwort(
        [property: JsonPropertyName("version")] string? Version,
        [property: JsonPropertyName("umgebung")] string? Umgebung,
        [property: JsonPropertyName("datenbank")] string? Datenbank,
        [property: JsonPropertyName("ausstehendeMigrationen")] int AusstehendeMigrationen);

    public async Task<Gesundheitsantwort?> AbfragenAsync(Uri adresse, CancellationToken ct = default)
    {
        try
        {
            using var antwort = await _client.GetAsync(adresse, ct);
            var inhalt = await antwort.Content.ReadFromJsonAsync<Antwort>(ct);
            return new Gesundheitsantwort((int)antwort.StatusCode, inhalt?.Version, inhalt?.Umgebung, inhalt?.Datenbank, inhalt?.AusstehendeMigrationen ?? 0);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or NotSupportedException)
        {
            return null;
        }
    }

    public void Dispose() => _client.Dispose();
}

/// <summary>Pakete aus einem lokalen Ordner (z. B. vorher heruntergeladen oder vom Build).</summary>
public sealed class OrdnerQuelle(string ordner) : IReleaseQuelle
{
    public Task<string> HolenAsync(string version, string paketname, string zielordner, CancellationToken ct = default)
    {
        foreach (var name in new[] { paketname, "SHA256SUMS" })
        {
            var quelle = Path.Combine(ordner, name);
            if (!File.Exists(quelle))
            {
                throw new BetriebsException($"{quelle} fehlt.");
            }
            File.Copy(quelle, Path.Combine(zielordner, name), overwrite: true);
        }
        return Task.FromResult(Path.Combine(zielordner, paketname));
    }
}

/// <summary>Pakete von GitHub über die angemeldete GitHub-CLI (<c>gh auth login</c>).</summary>
public sealed class GitHubQuelle(IProzess prozess, string repository) : IReleaseQuelle
{
    public async Task<string> HolenAsync(string version, string paketname, string zielordner, CancellationToken ct = default)
    {
        (await prozess.AusfuehrenAsync("gh", ["release", "download", "v" + version, "-R", repository, "-p", paketname, "-p", "SHA256SUMS", "-D", zielordner, "--clobber"], ct: ct))
            .Pruefen("gh release download");
        return Path.Combine(zielordner, paketname);
    }
}

/// <summary>Windows: Junction (<c>mklink /J</c>, ohne Adminrechte); Linux: symbolischer Link.</summary>
public sealed class Verknuepfung(IProzess prozess) : IVerknuepfung
{
    public void Setzen(string link, string ziel)
    {
        Entfernen(link);
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            prozess.AusfuehrenAsync(cmd, ["/d", "/c", "mklink", "/J", link, ziel]).GetAwaiter().GetResult().Pruefen("mklink /J " + link);
        }
        else
        {
            Directory.CreateSymbolicLink(link, ziel);
        }
    }

    public string? Ziel(string link)
    {
        var info = new DirectoryInfo(link);
        if (!info.Exists && !File.Exists(link) && info.LinkTarget is null)
        {
            return null;
        }
        return info.LinkTarget is { } ziel
            ? Path.GetFullPath(ziel, Path.GetDirectoryName(link)!)
            : throw new BetriebsException($"{link} ist ein normaler Ordner, keine Verknüpfung – bitte prüfen.");
    }

    public void Entfernen(string link)
    {
        var info = new DirectoryInfo(link);
        if (info.LinkTarget is not null)
        {
            // Löscht nur die Verknüpfung, nie das Ziel.
            info.Delete();
        }
    }
}

public sealed class Warten : IWarten
{
    public Task WartenAsync(TimeSpan dauer, CancellationToken ct = default) => Task.Delay(dauer, ct);
}

/// <summary>Echte Adapter für die laufende Plattform.</summary>
public static class Werkzeugkasten
{
    public static Werkzeuge Erzeugen(IProzess prozess, string pgBin, IReleaseQuelle quelle, IGesundheit gesundheit) => new(
        OperatingSystem.IsWindows() ? new WindowsDienste(prozess) : new SystemdDienste(prozess),
        new Postgres(prozess, pgBin),
        new HostProgramm(prozess),
        gesundheit,
        quelle,
        OperatingSystem.IsWindows() ? new WindowsRechte() : OperatingSystem.IsLinux() ? new LinuxRechte() : throw new PlatformNotSupportedException(),
        new Verknuepfung(prozess),
        new Warten(),
        TimeProvider.System)
    {
        PgBin = Path.GetFullPath(pgBin),
        Server = OperatingSystem.IsLinux() ? new Linuxserver(prozess, new SystemdDienste(prozess)) : null,
        Zertifikate = OperatingSystem.IsLinux() ? new Legoquelle(prozess) : null,
    };
}
