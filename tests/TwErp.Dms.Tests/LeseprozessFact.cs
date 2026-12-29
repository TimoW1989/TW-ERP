using System.ComponentModel;
using System.Diagnostics;

namespace TwErp.Dms.Tests;

/// <summary>
/// Läuft der Leseprozess auf diesem System überhaupt? Unter Windows immer (sonst sind die Tests zu Recht rot). Unter Linux hängt er an nativen
/// Bibliotheken und am Schutz des Kerns (Landlock, seccomp): Fehlt etwas, werden die Tests mit Grund übersprungen, statt die Prüfung aus einem
/// Grund rot zu machen, der nicht im Code liegt. Im Release bleibt der Selbsttest Pflicht (release.yml).
/// </summary>
internal static class Leseprozessprobe
{
    public static string? Hindernis { get; } = OperatingSystem.IsWindows() ? null : Pruefen();

    private static string? Pruefen()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "twerp-auslesen"), "selbsttest") { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var (aus, fehler) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
            if (!p.WaitForExit(TimeSpan.FromSeconds(60)))
            {
                p.Kill(entireProcessTree: true);
                return "Der Leseprozess antwortet auf diesem System nicht (Selbsttest nach 60 s abgebrochen).";
            }
            return p.ExitCode == 0 ? null : $"Der Leseprozess läuft auf diesem System nicht (Selbsttest endet mit {p.ExitCode}{(p.ExitCode == 77 ? ", Schutz nicht einrichtbar" : "")}): {aus.Result.Trim()} {fehler.Result.Trim()}".Trim();
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            return $"Der Leseprozess startet auf diesem System nicht: {e.Message}";
        }
    }
}

[AttributeUsage(AttributeTargets.Method)]
internal sealed class LeseprozessFactAttribute : FactAttribute
{
    public LeseprozessFactAttribute() => Skip = Leseprozessprobe.Hindernis;
}

[AttributeUsage(AttributeTargets.Method)]
internal sealed class LeseprozessTheoryAttribute : TheoryAttribute
{
    public LeseprozessTheoryAttribute() => Skip = Leseprozessprobe.Hindernis;
}

[AttributeUsage(AttributeTargets.Method)]
internal sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute() => Skip = OperatingSystem.IsWindows() ? null : "Prüft ein Verhalten, das es nur unter Windows gibt.";
}
