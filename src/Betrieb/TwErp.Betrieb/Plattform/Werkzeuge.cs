using System.Globalization;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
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
        List<string> argumente = markeSetzen ? ["migrieren", "--marke-setzen", "--konfig", konfig] : ["migrieren", "--konfig", konfig];
        var ergebnis = await prozess.AusfuehrenAsync(Path.Combine(releaseOrdner, Layout.HostExe), argumente,
            new Dictionary<string, string> { ["ASPNETCORE_ENVIRONMENT"] = "Production" }, ct: ct);
        var treffer = Angewendet().Match(ergebnis.Ausgabe);
        return new Migrationslauf(
            ergebnis.ExitCode,
            treffer.Success ? int.Parse(treffer.Groups[1].Value, CultureInfo.InvariantCulture) : 0,
            ergebnis.Fehler.Trim());
    }

    [GeneratedRegex(@"MIGRATIONEN_ANGEWENDET=(\d+)")]
    private static partial Regex Angewendet();
}

/// <summary><c>GET /health</c> mit kurzer Zeitgrenze.</summary>
public sealed class HttpGesundheit : IGesundheit, IDisposable
{
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(3) };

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

/// <summary>icacls mit SIDs (sprachunabhängig: Administratoren S-1-5-32-544, SYSTEM S-1-5-18, Netzwerkdienst S-1-5-20).</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRechte(IProzess prozess) : IRechte
{
    private static string Icacls => Path.Combine(Environment.SystemDirectory, "icacls.exe");

    public async Task SchuetzenAsync(string ordner, CancellationToken ct = default) =>
        (await prozess.AusfuehrenAsync(Icacls, [ordner, "/inheritance:r", "/grant:r", "*S-1-5-32-544:(OI)(CI)F", "/grant:r", "*S-1-5-18:(OI)(CI)F"], ct: ct))
            .Pruefen("icacls " + ordner);

    public async Task ErlaubenAsync(string ordner, string konto, bool schreiben, CancellationToken ct = default) =>
        (await prozess.AusfuehrenAsync(Icacls, [ordner, "/grant:r", $"{konto}:(OI)(CI){(schreiben ? "M" : "RX")}"], ct: ct)).Pruefen("icacls " + ordner);

    public async Task PgOrdnerFreigebenAsync(string ordner, CancellationToken ct = default) =>
        (await prozess.AusfuehrenAsync(Icacls, [ordner, "/grant", "*S-1-5-20:(OI)(CI)F"], ct: ct)).Pruefen("icacls " + ordner);
}

/// <summary>Linux (Paket 3): nur Besitzer darf lesen; Dienstkonten richtet das Einrichtungsskript ein.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class LinuxRechte : IRechte
{
    public Task SchuetzenAsync(string ordner, CancellationToken ct = default)
    {
        File.SetUnixFileMode(ordner, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return Task.CompletedTask;
    }

    public Task ErlaubenAsync(string ordner, string konto, bool schreiben, CancellationToken ct = default) => Task.CompletedTask;

    public Task PgOrdnerFreigebenAsync(string ordner, CancellationToken ct = default) => Task.CompletedTask;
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
        OperatingSystem.IsWindows() ? new WindowsRechte(prozess) : new LinuxRechte(),
        new Verknuepfung(prozess),
        new Warten(),
        TimeProvider.System);
}
