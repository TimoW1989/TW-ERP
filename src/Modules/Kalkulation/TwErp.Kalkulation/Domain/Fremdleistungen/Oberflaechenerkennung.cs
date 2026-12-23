using System.Text;

namespace TwErp.Kalkulation.Domain.Fremdleistungen;

/// <summary>Fremdleistungsart mit den Wörtern, an denen sie in der Oberflächenangabe einer Zeichnung zu erkennen ist.</summary>
public sealed record Erkennungsart(string Kennung, IReadOnlyList<string> Suchbegriffe);

/// <param name="Begriff">Suchbegriff, der getroffen hat.</param>
public sealed record Erkennung(string Kennung, string Begriff);

/// <summary>
/// Findet zur Oberfläche laut Zeichnung („galvanisch verzinkt 8 µm“, „powder coated RAL 7016“) die gepflegte Fremdleistungsart. Ein Begriff zählt am Wortanfang;
/// der längste Treffer gewinnt. Eine Verneinung davor („nicht“, „ohne“, „un…“) zählt nicht als Treffer. Es bleibt ein Vorschlag.
/// </summary>
public static class Oberflaechenerkennung
{
    private static readonly string[] Verneinung = ["nicht", "ohne", "kein", "keine", "not", "no", "without"];

    public static Erkennung? Finde(string? oberflaeche, IEnumerable<Erkennungsart> arten)
    {
        ArgumentNullException.ThrowIfNull(arten);
        var woerter = Woerter(oberflaeche);
        return woerter.Count == 0 ? null
            : arten.SelectMany(a => a.Suchbegriffe.Select(b => (a.Kennung, Begriff: b.Trim(), Teile: Woerter(b))))
                .Where(x => x.Teile.Count > 0 && Trifft(woerter, x.Teile))
                .OrderByDescending(x => x.Teile.Sum(t => t.Length)).ThenBy(x => x.Kennung, StringComparer.Ordinal)
                .Select(x => new Erkennung(x.Kennung, x.Begriff)).FirstOrDefault();
    }

    /// <summary>Alle Wörter des Begriffs stehen hintereinander, jedes am Anfang eines Worts der Zeichnung.</summary>
    private static bool Trifft(List<string> woerter, List<string> begriff)
    {
        for (var i = 0; i + begriff.Count <= woerter.Count; i++)
        {
            if (begriff.Select((t, j) => woerter[i + j].StartsWith(t, StringComparison.Ordinal)).All(x => x) && !(i > 0 && Verneinung.Contains(woerter[i - 1])))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Kleinschreibung, Umlaute und ß aufgelöst, getrennt an allem außer Buchstaben und Ziffern.</summary>
    private static List<string> Woerter(string? text)
    {
        var s = new StringBuilder();
        foreach (var c in (text ?? "").Normalize(NormalizationForm.FormC).ToLowerInvariant())
        {
            _ = c switch
            {
                'ä' => s.Append("ae"),
                'ö' => s.Append("oe"),
                'ü' => s.Append("ue"),
                'ß' => s.Append("ss"),
                _ => s.Append(char.IsLetterOrDigit(c) ? c : ' '),
            };
        }
        return [.. s.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }
}
