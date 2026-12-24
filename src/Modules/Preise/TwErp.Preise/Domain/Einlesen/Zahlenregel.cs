using System.Globalization;
using System.Text.RegularExpressions;

namespace TwErp.Preise.Domain.Einlesen;

/// <summary>Was ein einzelner Punkt in den Zahlen einer Datei bedeutet. Das entscheidet ein Mensch für die ganze Datei, nie das Programm.</summary>
public enum Punktbedeutung
{
    Tausenderpunkt,
    Dezimalpunkt,
}

/// <param name="Alternativen">Gefüllt, wenn die Zahl zweierlei heißen kann; dann gibt es keinen Wert.</param>
public readonly record struct Zahlbefund(decimal? Wert, string? Fehler, (decimal Tausender, decimal Dezimal)? Alternativen = null);

/// <summary>
/// Zahlen aus Dateien: dieselbe Regel wie jedes Zahlenfeld der Oberfläche (<c>parseNumber</c> in web/src/lib/format.ts): Komma trennt Dezimalstellen, ein Punkt nur echte Tausendergruppen.
/// „1.250“ kann in einer Datei aber auch 1,25 heißen. Solange niemand gesagt hat, was der Punkt bedeutet, bleibt die Zahl offen.
/// </summary>
public static partial class Zahlenregel
{
    [GeneratedRegex(@"^-?(?:[1-9]\d{0,2}(?:\.\d{3})+|[1-9]\d{0,2}(?:[ \u00A0\u202F]\d{3})+|\d+)(?:,\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Deutsch();

    [GeneratedRegex(@"^-?[1-9]\d{0,2}\.\d{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex Doppeldeutig();

    [GeneratedRegex(@"^-?\d+(?:\.\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex MitPunkt();

    [GeneratedRegex(@"^-?[1-9]\d{0,2}(?:,\d{3})+(?:\.\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Englisch();

    [GeneratedRegex(@"^-?[1-9]\d{0,2},\d{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex EinKomma();

    [GeneratedRegex(@"\s*(?:€|EUR)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Waehrungszeichen();

    public static Zahlbefund Lies(string text, Punktbedeutung? punkt)
    {
        ArgumentNullException.ThrowIfNull(text);
        var s = Waehrungszeichen().Replace(text.Trim(), "");
        if (punkt == Punktbedeutung.Dezimalpunkt)
        {
            // Die Wahl gilt dem Punkt. Ein einzelnes Komma vor drei Stellen kann trotzdem ein Dezimalkomma sein, das jemand stehen ließ.
            if (EinKomma().IsMatch(s))
            {
                return new(null, $"„{text}“ ist mehrdeutig: {Preistext.Zahl(Als(s.Replace(",", "", StringComparison.Ordinal), text).Wert!.Value)} oder {Preistext.Zahl(Als(s.Replace(',', '.'), text).Wert!.Value)}. In der Datei ohne Komma schreiben.");
            }
            return MitPunkt().IsMatch(s) ? Als(s, text) : Englisch().IsMatch(s) ? Als(s.Replace(",", "", StringComparison.Ordinal), text)
                : new(null, s.Contains(',', StringComparison.Ordinal) ? $"„{text}“ enthält ein Komma, für die Datei ist aber der Punkt als Dezimaltrennung gewählt." : $"„{text}“ ist keine Zahl.");
        }
        if (punkt is null && Doppeldeutig().IsMatch(s))
        {
            var (tausend, dezimal) = (Als(Ohne(s), text).Wert!.Value, Als(s, text).Wert!.Value);
            return new(null, $"„{text}“ ist mehrdeutig: {Preistext.Zahl(tausend)} oder {Preistext.Zahl(dezimal)}.", (tausend, dezimal));
        }
        if (Deutsch().IsMatch(s))
        {
            return Als(Ohne(s).Replace(',', '.'), text);
        }
        return new(null, MitPunkt().IsMatch(s) || (Englisch().IsMatch(s) && s.Contains('.', StringComparison.Ordinal)) ? $"„{text}“ hat einen Dezimalpunkt. Ist das in der ganzen Datei so, oben „Punkt ist Dezimaltrennung“ wählen." : $"„{text}“ ist keine Zahl.");
    }

    private static string Ohne(string s) => string.Concat(s.Where(z => z != '.' && !char.IsWhiteSpace(z)));

    private static Zahlbefund Als(string s, string text) =>
        decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var wert) ? new(wert, null) : new(null, $"„{text}“ ist zu groß.");
}
