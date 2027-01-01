namespace TwErp.Betrieb;

/// <summary>Befehl und Schalter (<c>--name wert</c> bzw. <c>--schalter</c>).</summary>
public sealed class Argumente
{
    private static readonly HashSet<string> Schalterliste = ["--ohne-dev", "--erneut", "--bestaetigt", "--naechtlich", "--probe"];

    private readonly Dictionary<string, string> _werte = new(StringComparer.Ordinal);

    private readonly HashSet<string> _schalter = new(StringComparer.Ordinal);

    public string? Befehl { get; private init; }

    public static Argumente Lesen(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var ergebnis = new Argumente { Befehl = args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0].ToLowerInvariant() : null };
        for (var i = ergebnis.Befehl is null ? 0 : 1; i < args.Length; i++)
        {
            if (Schalterliste.Contains(args[i]))
            {
                ergebnis._schalter.Add(args[i]);
            }
            else if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length)
            {
                ergebnis._werte[args[i]] = args[++i];
            }
            else
            {
                throw new BetriebsException($"Unbekanntes Argument '{args[i]}'.", 2);
            }
        }
        return ergebnis;
    }

    public string? Wert(string name) => _werte.GetValueOrDefault(name);

    public bool Schalter(string name) => _schalter.Contains(name);
}
