using System.Security.Cryptography;

namespace TwErp.Betrieb;

/// <summary>Prüfsummen im Format von <c>sha256sum</c> (<c>&lt;hex&gt;  &lt;datei&gt;</c>, optional <c>*</c> vor dem Namen).</summary>
public static class Pruefsummen
{
    public static Dictionary<string, string> Lesen(string inhalt)
    {
        ArgumentNullException.ThrowIfNull(inhalt);
        var summen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var zeile in inhalt.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var teile = zeile.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (teile.Length == 2 && teile[0].Length == 64)
            {
                summen[teile[1].Trim().TrimStart('*')] = teile[0].ToLowerInvariant();
            }
        }
        return summen;
    }

    public static string Berechnen(string datei)
    {
        using var strom = File.OpenRead(datei);
        return Convert.ToHexStringLower(SHA256.HashData(strom));
    }

    /// <summary>Wirft <see cref="BetriebsException"/>, wenn die Datei fehlt in <c>SHA256SUMS</c> oder abweicht.</summary>
    public static void Pruefen(string datei, string summendatei)
    {
        var name = Path.GetFileName(datei);
        if (!File.Exists(summendatei) || !Lesen(File.ReadAllText(summendatei)).TryGetValue(name, out var erwartet))
        {
            throw new BetriebsException($"Keine Prüfsumme für {name} in SHA256SUMS – Abbruch, nichts geändert.", 4);
        }
        if (!string.Equals(Berechnen(datei), erwartet, StringComparison.Ordinal))
        {
            throw new BetriebsException($"Prüfsumme von {name} stimmt nicht mit SHA256SUMS überein – Abbruch, nichts geändert.", 4);
        }
    }
}
