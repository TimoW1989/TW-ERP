using System.Diagnostics;
using System.Globalization;

namespace TwErp.Dms.Auslesen;

/// <summary>Grenzen eines Leseprozesses samt seiner Kinder.</summary>
internal sealed record Prozessgrenzen(TimeSpan Dauer, int Megabyte);

/// <summary>Laufender Leseprozess: spricht nur über Ein- und Ausgabe. Verwerfen beendet ihn samt Kindern sofort.</summary>
internal abstract class GeschuetzterProzess : IDisposable
{
    public abstract Stream Eingabe { get; }

    public abstract Stream Ausgabe { get; }

    /// <summary>Beendet den Prozess und seine Kinder; danach enden auch die Ströme.</summary>
    public abstract void Beenden();

    /// <summary>Wartet nach dem Ende der Ausgabe auf das Prozessende; null, wenn er nicht endet.</summary>
    public abstract int? Endwert(TimeSpan hoechstens);

    public abstract void Dispose();

    /// <summary>
    /// Startet das Programm mit so wenig Rechten wie möglich. Kann das System den Schutz nicht einrichten, gibt es eine Ausnahme und keinen
    /// ungeschützten Prozess.
    /// </summary>
    /// <param name="nachladen">Der Prozess muss nach dem Start noch Dateien aus dem Programmordner lesen (Texterkennung).</param>
    public static GeschuetzterProzess Starten(string programm, IReadOnlyList<string> argumente, Prozessgrenzen grenzen, bool nachladen = false) =>
        OperatingSystem.IsWindows() ? new WindowsProzess(programm, argumente, grenzen, nachladen)
        : OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() ? new UnixProzess(programm, argumente, grenzen)
        : throw new PlatformNotSupportedException("Das Auslesen gibt es nur unter Windows und Linux.");

    /// <summary>
    /// Nur, was der Prozess braucht. Die Umgebung des Hosts kann Verbindungsdaten enthalten und wird nie weitergegeben.
    /// </summary>
    protected static Dictionary<string, string> Umgebung(Prozessgrenzen grenzen)
    {
        var umgebung = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["DOTNET_EnableDiagnostics"] = "0",
            ["DOTNET_EnableWriteXorExecute"] = "0",
            ["DOTNET_TieredPGO"] = "0",
            // Verwalteter Speicher höchstens die Hälfte, der Rest bleibt den nativen Bibliotheken.
            ["DOTNET_GCHeapHardLimit"] = (grenzen.Megabyte * 512L * 1024).ToString("X", CultureInfo.InvariantCulture),
            ["DOTNET_PROCESSOR_COUNT"] = "2",
            ["OMP_THREAD_LIMIT"] = "1",
        };
        foreach (var name in (string[])["DOTNET_ROOT", "SystemRoot"])
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } wert)
            {
                umgebung[name] = wert;
            }
        }
        return umgebung;
    }
}

/// <summary>
/// Linux: Der Prozess schränkt sich beim Start selbst ein (Landlock, seccomp, Ressourcengrenzen) und liest ohne Schutz nichts. Unter macOS ebenso, mit den Mitteln
/// dort; das Programm dafür gibt es nur im Entwicklungsbuild.
/// </summary>
internal sealed class UnixProzess : GeschuetzterProzess
{
    private readonly Process _prozess;

    public UnixProzess(string programm, IReadOnlyList<string> argumente, Prozessgrenzen grenzen)
    {
        var start = new ProcessStartInfo(programm, argumente)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = "/",
        };
        start.Environment.Clear();
        foreach (var (name, wert) in Umgebung(grenzen))
        {
            start.Environment[name] = wert;
        }
        start.Environment["TWERP_AUSLESEN_SEKUNDEN"] = ((int)Math.Ceiling(grenzen.Dauer.TotalSeconds) * 2).ToString(CultureInfo.InvariantCulture);
        start.Environment["TWERP_AUSLESEN_MEGABYTE"] = grenzen.Megabyte.ToString(CultureInfo.InvariantCulture);
        _prozess = Process.Start(start)!;
        _prozess.ErrorDataReceived += (_, _) => { };
        _prozess.BeginErrorReadLine();
    }

    public override Stream Eingabe => _prozess.StandardInput.BaseStream;

    public override Stream Ausgabe => _prozess.StandardOutput.BaseStream;

    public override void Beenden()
    {
        try
        {
            _prozess.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // schon beendet
        }
    }

    public override int? Endwert(TimeSpan hoechstens) => _prozess.WaitForExit(hoechstens) ? _prozess.ExitCode : null;

    public override void Dispose()
    {
        Beenden();
        _prozess.Dispose();
    }
}
