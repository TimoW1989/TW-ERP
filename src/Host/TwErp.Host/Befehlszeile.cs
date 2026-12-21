using System.Runtime.Versioning;
using Microsoft.Extensions.Logging.EventLog;
using TwErp.Kernel.Data.Betrieb;

namespace TwErp.Host;

public enum Befehlsart
{
    Start,
    Version,
    Migrieren,
}

/// <summary>
/// Befehle des Hosts für Installation und Update (docs/konzepte/installation-betrieb.md 4.4):
/// <c>TwErp.Host --version</c>, <c>TwErp.Host migrieren [--marke-setzen] --konfig &lt;pfad&gt;</c>, sonst Webhost.
/// </summary>
/// <param name="Rest">Übrige Argumente für die ASP.NET-Konfiguration (ohne Befehl und eigene Schalter).</param>
public sealed record Befehlszeile(Befehlsart Art, bool MarkeSetzen, string? Konfig, string[] Rest)
{
    /// <summary>Exit-Code, wenn die Umgebungsmarke nicht passt.</summary>
    public const int ExitUmgebung = 3;

    /// <summary>Kalender-Version <c>JJJJ.M.N</c> aus <c>Directory.Build.props</c> bzw. <c>-p:Version</c>.</summary>
    public static string Version { get; } = typeof(Befehlszeile).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public static Befehlszeile Lesen(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var art = Befehlsart.Start;
        var marke = false;
        string? konfig = null;
        var rest = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--version" when i == 0:
                    art = Befehlsart.Version;
                    break;
                case "migrieren" when i == 0:
                    art = Befehlsart.Migrieren;
                    break;
                case "--marke-setzen":
                    marke = true;
                    break;
                case "--konfig" when i + 1 < args.Length:
                    konfig = args[++i];
                    break;
                default:
                    rest.Add(args[i]);
                    break;
            }
        }
        return new Befehlszeile(art, marke, konfig, [.. rest]);
    }

    /// <summary>
    /// Installationskonfiguration (<c>--konfig</c> vor <c>TWERP_KONFIG</c>) einlesen; die Datei muss existieren.
    /// Die Befehlszeile bleibt vorrangig (z. B. <c>--urls</c>).
    /// </summary>
    public string? KonfigurationLaden(IConfigurationBuilder konfiguration, string? umgebungsvariable)
    {
        ArgumentNullException.ThrowIfNull(konfiguration);
        if ((Konfig ?? umgebungsvariable) is not { Length: > 0 } pfad)
        {
            return null;
        }
        var voll = Path.GetFullPath(pfad);
        konfiguration.AddJsonFile(voll, optional: false, reloadOnChange: false);
        konfiguration.AddCommandLine(Rest);
        return voll;
    }

    /// <summary>Quelle in der Ereignisanzeige = Dienstname (z. B. <c>TwErp-dev</c>).</summary>
    [SupportedOSPlatform("windows")]
    public static void EreignisquelleSetzen(IServiceCollection dienste, string quelle) =>
        dienste.Configure<EventLogSettings>(o => o.SourceName = quelle);

    /// <summary>Migrationen anwenden; Ausgabe <c>MIGRATIONEN_ANGEWENDET=n</c> für <c>twerp-betrieb</c>. Exit 0, 3 (Umgebung) oder 1.</summary>
    public static async Task<int> MigrierenAsync(IServiceProvider dienste, bool markeSetzen)
    {
        try
        {
            var ergebnis = await dienste.MigrierenAsync(markeSetzen);
            Console.WriteLine($"MIGRATIONEN_ANGEWENDET={ergebnis.Angewendet}");
            if (ergebnis.MarkeGesetzt)
            {
                Console.WriteLine("UMGEBUNGSMARKE_GESETZT=1");
            }
            return 0;
        }
        catch (UmgebungsmarkeException e)
        {
            await Console.Error.WriteLineAsync(e.Message);
            return ExitUmgebung;
        }
#pragma warning disable CA1031 // Einmal-Befehl: jeder Fehler wird gemeldet und als Exit-Code zurückgegeben.
        catch (Exception e)
#pragma warning restore CA1031
        {
            await Console.Error.WriteLineAsync($"Migration fehlgeschlagen: {e.GetType().Name}: {e.Message}");
            return 1;
        }
    }
}
