using System.Text.RegularExpressions;

namespace TwErp.Kalkulation.Domain.Anfragen;

/// <summary>
/// Erkennt Summen-, Übertrags- und Fußzeilen einer Positionstabelle. Aus ihnen darf nie ein Teil „neu ohne Zeichnung“ werden. Es zählt nur die ganze
/// Zelle: „Gesamtlänge 300“ oder „Übertragungswelle“ sind Benennungen.
/// </summary>
public static partial class Summenzeilen
{
    private const string Zusatz = @"(\s*(netto|brutto|menge|stückzahl|gewicht|positionen|amount|qty|quantity|weight|price|net|gross|pcs|pieces|items|parts|stück|stk\.?|teile|eur|euro|€|kg|%|\d[\d.,']*|[:=()\-–]))*";

    [GeneratedRegex(@"^(" +
        @"(zwischen|gesamt|end|netto|brutto|teil|positions)?[- ]?summen?" + Zusatz +
        @"|(ins)?gesamt([- ]?(betrag|preis|wert|menge|gewicht|stückzahl|anzahl|stück|netto|brutto))?" + Zusatz +
        @"|(grand |sub[- ]?|net |gross |in |overall )?totals?" + Zusatz + @"|sum" + Zusatz +
        @"|(übertrag|uebertrag|vortrag|carried forward|brought forward|carry[- ]?over|carried over|balance (carried|brought) forward)( (von|auf|aus|from|to))?( (seite|blatt|page))?" + Zusatz +
        @"|(seite|blatt|page|sheet)\s*\d+(\s*(von|of|/)\s*\d+)?" +
        @"|(fortsetzung|continued|continuation)\b.*|wird fortgesetzt|ende der (liste|tabelle|positionen|aufstellung)|end of (list|table)" +
        @"|((zzgl|plus|inkl|incl|excl|exkl|zuzüglich)\.?\s*)?((gesetzl\w*\.?|ges\.)\s*)?(\d+([.,]\d+)?\s*%\s*)?(mwst|ust|mehrwertsteuer|umsatzsteuer|vat)\.?" + Zusatz +
        @"|(netto|brutto|net|gross)([- ]?(betrag|preis|wert|amount|price|value))?" + Zusatz +
        @")\s*[.:]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Form();

    /// <summary>Steht in der Zelle nichts als eine Summen- oder Fußangabe?</summary>
    public static bool IstWort(string? zelle) => zelle is { Length: > 0 and <= 80 } && Form().IsMatch(zelle.Trim());

    /// <summary>
    /// Ist die Zeile eine Summen- oder Fußzeile? Eine Zelle ist das Summenwort, und keine andere trägt noch eine Teilenummer (Buchstaben und Ziffern
    /// gemischt oder mit Bindestrich): Eine echte Position mit der Benennung „Total“ bleibt stehen.
    /// </summary>
    public static bool Ist(IReadOnlyList<string> zellen)
    {
        ArgumentNullException.ThrowIfNull(zellen);
        return zellen.Any(IstWort) && !zellen.Any(c => c.Length is >= 4 and <= 60 && !IstWort(c) && c.Count(char.IsAsciiDigit) >= 2 && !Betrag().IsMatch(c) && (c.Any(char.IsLetter) || c.Contains('-', StringComparison.Ordinal)));
    }

    [GeneratedRegex(@"^[\d.,' ]+\s*(,-|\.-)?\s*(stk\.?|stück|pcs|kg|g|t|eur|euro|€|\$|usd|teile|parts|items|positionen|pos\.?|%)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Betrag();
}
