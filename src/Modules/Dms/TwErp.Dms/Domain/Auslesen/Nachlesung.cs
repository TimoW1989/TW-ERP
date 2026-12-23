using System.Globalization;
using TwErp.Dms.Contracts;

namespace TwErp.Dms.Domain.Auslesen;

/// <summary>Bereich in mm, in dem der Wert eines Feldes steht oder stehen müsste, und wie er zu lesen ist (<see cref="Leserahmen"/>).</summary>
internal sealed record Nachlesestelle(Zeichnungsfeld Feld, Flaeche Bereich, int Art);

/// <summary>Zweite, auf ein Feld beschränkte Lesung.</summary>
/// <param name="Unbedruckt">Im Bereich ist auch als Bild nichts zu sehen; nur dann gilt das Feld als leer.</param>
internal sealed record Nachlesung(Zeichnungsfeld Feld, Flaeche Bereich, string Text, int Sicherheit, bool Unbedruckt)
{
    /// <summary>Wörter aus dem Ergebnistext der Texterkennung; Einzelzeichen ohne Buchstaben und Ziffern zählen für die Sicherheit nicht.</summary>
    public static Nachlesung Aus(Nachlesestelle stelle, string ergebnis, bool unbedruckt)
    {
        var woerter = new List<(string Text, int Sicherheit)>();
        foreach (var zeile in ergebnis.Split('\n'))
        {
            var s = zeile.TrimEnd('\r').Split('\t');
            if (s.Length >= 12 && s[0] == "5" && Rohpruefung.Sauber(s[11], Rohgrenzen.MaxWortlaenge) is { Length: > 0 } wort && woerter.Count < 30
                && double.TryParse(s[10], NumberStyles.Float, CultureInfo.InvariantCulture, out var sicher))
            {
                woerter.Add((wort, (int)Math.Clamp(sicher, 0, 100)));
            }
        }
        var zaehlt = woerter.Where(w => w.Text.Any(char.IsLetterOrDigit)).ToList();
        return new(stelle.Feld, stelle.Bereich, string.Join(' ', woerter.Select(w => w.Text)), zaehlt.Count == 0 ? 0 : zaehlt.Min(w => w.Sicherheit), unbedruckt);
    }
}
