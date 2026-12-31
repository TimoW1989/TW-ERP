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

    /// <summary>Startet ein Programm und reicht seine Ausgabe stückweise weiter, für Ausgaben, die nicht in den Speicher passen.</summary>
    Task<Prozessergebnis> MitlesenAsync(string programm, IReadOnlyList<string> argumente, Mitleser ausgabe, CancellationToken ct = default);
}

/// <summary>Bekommt das nächste Stück der Ausgabe; es gilt nur während des Aufrufs.</summary>
public delegate void Mitleser(ReadOnlySpan<byte> stueck);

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
            var eingabeGelesen = eingabe is null || await EingebenAsync(prozess, eingabe, ct);
            await prozess.WaitForExitAsync(ct);
            return eingabeGelesen || prozess.ExitCode != 0
                ? new Prozessergebnis(prozess.ExitCode, await ausgabe, await fehler)
                : throw new BetriebsException($"{programm} hat seine Eingabe nicht vollständig gelesen.");
        }
        catch (OperationCanceledException)
        {
            // Sonst liefe z. B. eine Migration weiter, während der Startwächter schon die Sicherung zurückspielt.
            prozess.Kill(entireProcessTree: true);
            await prozess.WaitForExitAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<Prozessergebnis> MitlesenAsync(string programm, IReadOnlyList<string> argumente, Mitleser ausgabe, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ausgabe);
        var start = new ProcessStartInfo(programm, argumente) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using var prozess = Process.Start(start) ?? throw new BetriebsException($"{programm} ließ sich nicht starten.");
        try
        {
            var fehler = prozess.StandardError.ReadToEndAsync(ct);
            var puffer = new byte[1 << 17];
            for (int n; (n = await prozess.StandardOutput.BaseStream.ReadAsync(puffer, ct)) > 0;)
            {
                ausgabe(puffer.AsSpan(0, n));
            }
            await prozess.WaitForExitAsync(ct);
            return new Prozessergebnis(prozess.ExitCode, "", await fehler);
        }
        catch (Exception)
        {
            prozess.Kill(entireProcessTree: true);
            await prozess.WaitForExitAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>Falsch, wenn das Programm vorher endet (psql ohne Server): Warum, steht in seinem Ergebnis, nicht im abgebrochenen Schreiben.</summary>
    private static async Task<bool> EingebenAsync(Process prozess, string eingabe, CancellationToken ct)
    {
        try
        {
            await prozess.StandardInput.WriteAsync(eingabe.AsMemory(), ct);
            prozess.StandardInput.Close();
            return true;
        }
        catch (IOException)
        {
            return false;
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
