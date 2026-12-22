using System.Diagnostics;

namespace TwErp.Betrieb.Plattform;

public sealed record Prozessergebnis(int ExitCode, string Ausgabe, string Fehler);

/// <summary>Externe Programme starten. Argumente einzeln (keine Shell), Passwörter nur über Umgebung oder Standardeingabe.</summary>
public interface IProzess
{
    Task<Prozessergebnis> AusfuehrenAsync(
        string programm,
        IReadOnlyList<string> argumente,
        IReadOnlyDictionary<string, string>? umgebung = null,
        string? eingabe = null,
        CancellationToken ct = default);
}

public sealed class Prozess : IProzess
{
    public async Task<Prozessergebnis> AusfuehrenAsync(
        string programm,
        IReadOnlyList<string> argumente,
        IReadOnlyDictionary<string, string>? umgebung = null,
        string? eingabe = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(argumente);
        var start = new ProcessStartInfo(programm)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = eingabe is not null,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in argumente)
        {
            start.ArgumentList.Add(argument);
        }
        foreach (var (name, wert) in umgebung ?? new Dictionary<string, string>())
        {
            start.Environment[name] = wert;
        }
        using var prozess = Process.Start(start) ?? throw new BetriebsException($"{programm} ließ sich nicht starten.");
        try
        {
            var ausgabe = prozess.StandardOutput.ReadToEndAsync(ct);
            var fehler = prozess.StandardError.ReadToEndAsync(ct);
            if (eingabe is not null)
            {
                await prozess.StandardInput.WriteAsync(eingabe.AsMemory(), ct);
                prozess.StandardInput.Close();
            }
            await prozess.WaitForExitAsync(ct);
            return new Prozessergebnis(prozess.ExitCode, await ausgabe, await fehler);
        }
        catch (OperationCanceledException)
        {
            // Sonst liefe z. B. eine Migration weiter, während der Startwächter schon die Sicherung zurückspielt.
            prozess.Kill(entireProcessTree: true);
            await prozess.WaitForExitAsync(CancellationToken.None);
            throw;
        }
    }
}

internal static class ProzessErweiterungen
{
    /// <summary>Wirft mit der letzten Fehlerzeile, wenn das Programm nicht mit 0 endet.</summary>
    public static Prozessergebnis Pruefen(this Prozessergebnis ergebnis, string was)
    {
        if (ergebnis.ExitCode != 0)
        {
            var zeile = (ergebnis.Fehler.Length > 0 ? ergebnis.Fehler : ergebnis.Ausgabe).Trim().Split('\n').LastOrDefault()?.Trim();
            throw new BetriebsException($"{was} fehlgeschlagen (Exit {ergebnis.ExitCode}): {zeile}");
        }
        return ergebnis;
    }
}
