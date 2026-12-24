using System.Globalization;
using System.Text;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Mengen;

namespace TwErp.Druck.Domain;

/// <summary>Text für den Beleg: säubern, umbrechen, Zahlen und Datum schreiben. Ohne Ländereinstellungen des Betriebssystems, damit jeder Rechner dasselbe druckt.</summary>
internal static class Belegsatz
{
    /// <summary>Zeichen, die die Schrift nicht hat, mit eindeutigem Ersatz.</summary>
    private static readonly Dictionary<char, string> Ersatz = new()
    {
        ['\u2300'] = "Ø",
        ['\u202F'] = "\u00A0",
        ['\u2007'] = "\u00A0",
        ['\u2009'] = " ",
        ['\u2010'] = "-",
        ['\u2011'] = "-",
        ['\u2264'] = "<=",
        ['\u2265'] = ">=",
        ['\u2260'] = "<>",
        ['\u2248'] = "~",
        ['\u2190'] = "<-",
        ['\u2192'] = "->",
        ['\u2103'] = "°C",
        ['\uFB01'] = "fi",
        ['\uFB02'] = "fl",
        ['\t'] = " ",
    };

    /// <summary>
    /// Zusammengesetzte Zeichen vereinen, Steuer- und Richtungszeichen entfernen, Unbekanntes durch „?“ ersetzen und in <paramref name="unbekannt"/>
    /// sammeln. Zeilenumbrüche werden zu <c>\n</c>.
    /// </summary>
    public static string Saeubern(string? text, ICollection<string> unbekannt)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }
        var ziel = new StringBuilder(text.Length);
        foreach (var rune in Vereint(text).EnumerateRunes())
        {
            var z = rune.IsBmp ? (char)rune.Value : '\0';
            if (z == '\n')
            {
                ziel.Append('\n');
            }
            else if (rune.IsBmp && Ersatz.TryGetValue(z, out var ersatz))
            {
                ziel.Append(ersatz);
            }
            else if (z == '\u00AD' || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                continue;
            }
            else if (rune.IsBmp && z != '\uFFFD' && Schrift.Normal.Fuer(z) is not null && Schrift.Fett.Fuer(z) is not null)
            {
                ziel.Append(z);
            }
            else
            {
                ziel.Append('?');
                unbekannt.Add(rune.ToString());
            }
        }
        return ziel.ToString();
    }

    /// <summary>Einzelne Ersatzzeichenhälften machen <see cref="string.Normalize()"/> ungültig; sie werden vorher zu U+FFFD.</summary>
    private static string Vereint(string text)
    {
        var gueltig = new StringBuilder(text.Length);
        foreach (var rune in text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').EnumerateRunes())
        {
            gueltig.Append(rune.ToString());
        }
        return gueltig.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Zeilen bis <paramref name="breite"/>: an Leerzeichen, sonst nach Bindestrich, Schräg- oder Unterstrich, im Notfall mitten im Wort. Leerzeilen bleiben. Ein Trennpunkt „·“ an der Umbruchstelle entfällt.</summary>
    public static List<string> Umbrechen(string text, Schrift schrift, double groesse, double breite)
    {
        var zeilen = new List<string>();
        foreach (var absatz in text.Split('\n'))
        {
            var rest = absatz.TrimEnd(' ').AsSpan();
            do
            {
                var ende = Umbruchstelle(rest, schrift, groesse, breite);
                var zeile = rest[..ende].TrimEnd(' ');
                var danach = rest[ende..].TrimStart(' ');
                if (danach.Length > 0)
                {
                    // Die neue Zeile trennt schon; ein Punkt am Anfang oder Ende sähe aus wie ein Rest.
                    zeile = zeile.Length > 2 && zeile.EndsWith(" ·") ? zeile[..^2].TrimEnd(' ') : zeile;
                    danach = danach.Length > 2 && danach.StartsWith("· ") ? danach[2..].TrimStart(' ') : danach;
                }
                zeilen.Add(zeile.ToString());
                rest = danach;
            }
            while (rest.Length > 0);
        }
        return zeilen;
    }

    private static int Umbruchstelle(ReadOnlySpan<char> text, Schrift schrift, double groesse, double breite)
    {
        var summe = 0d;
        var leer = 0;
        var trenner = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == ' ')
            {
                // Ein Leerzeichen am Zeilenende darf überstehen; führende (Einrückung) sind keine Umbruchstelle.
                leer = text[..i].TrimStart(' ').Length > 0 && !VorNummer(text, i) ? i + 1 : leer;
            }
            summe += (schrift.Fuer(text[i])?.Breite(text[i]) ?? 0) * groesse;
            if (summe > breite && text[i] != ' ')
            {
                // Mindestens ein Zeichen, sonst käme eine zu schmale Spalte nie voran.
                return leer > 0 ? leer : trenner > 0 ? trenner : Math.Max(1, i);
            }
            if (text[i] is '-' or '/' or '_' && i > 0)
            {
                trenner = i + 1;
            }
        }
        return text.Length;
    }

    /// <summary>„Art. no. 30000001“ und „Art.-Nr. 30000001“ bleiben in einer Zeile.</summary>
    private static bool VorNummer(ReadOnlySpan<char> text, int i) =>
        text[..i].EndsWith("no.", StringComparison.OrdinalIgnoreCase) || text[..i].EndsWith("Nr.", StringComparison.Ordinal) || (text[..i].EndsWith("Art.", StringComparison.Ordinal) && text[(i + 1)..].StartsWith("no.", StringComparison.Ordinal));

    public static string Datum(DateOnly d, Belegsprache sprache) => sprache == Belegsprache.De
        ? d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
        : d.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>Zahl mit Tausendertrennung; Nachkommastellen über <paramref name="mindestens"/> hinaus nur, wenn sie zählen.</summary>
    public static string Zahl(decimal wert, int mindestens, int hoechstens, Belegsprache sprache, bool gruppen = true)
    {
        var text = wert.ToString((gruppen ? "#,##0." : "0.") + new string('0', mindestens) + new string('#', hoechstens - mindestens), CultureInfo.InvariantCulture);
        return sprache == Belegsprache.En ? text : text.Replace(',', '\0').Replace('.', ',').Replace('\0', '.');
    }

    public static string Geld(decimal wert, string waehrung, Belegsprache sprache, int hoechstens = 2) =>
        $"{Zahl(wert, 2, hoechstens, sprache)}\u00A0{(waehrung == "EUR" ? "€" : waehrung)}";

    /// <summary>Menge ungerundet (bis sechs Stellen): Der Empfänger rechnet damit nach.</summary>
    public static string Menge(Menge m, IReadOnlyDictionary<string, string> zaehleinheiten, Belegsprache sprache) =>
        $"{Zahl(m.Wert, 0, 6, sprache)}\u00A0{Einheit(m.Einheit, zaehleinheiten, sprache, einzahl: m.Wert == 1)}";

    /// <summary>„je Stk“, „je 100 Stk“.</summary>
    public static string JePreiseinheit(Preis p, IReadOnlyDictionary<string, string> zaehleinheiten, Belegsprache sprache) =>
        $"{(sprache == Belegsprache.De ? "je" : "per")} {(p.Preismenge == 1 ? "" : Zahl(p.Preismenge, 0, 6, sprache) + "\u00A0")}{Einheit(p.Einheit, zaehleinheiten, sprache, einzahl: p.Preismenge == 1)}";

    private static string Einheit(string kennung, IReadOnlyDictionary<string, string> zaehleinheiten, Belegsprache sprache, bool einzahl = false) =>
        sprache == Belegsprache.En && string.Equals(kennung, "STK", StringComparison.OrdinalIgnoreCase) ? einzahl ? "pc" : "pcs"
        : zaehleinheiten.GetValueOrDefault(kennung) ?? Einheiten.Anzeige(kennung);
}
