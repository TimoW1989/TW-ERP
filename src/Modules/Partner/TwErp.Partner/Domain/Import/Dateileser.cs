using System.Globalization;
using System.Text;

namespace TwErp.Partner.Domain.Import;

/// <summary>Zeichensatz einer Textdatei.</summary>
internal enum Zeichensatz
{
    Utf8,

    /// <summary>Windows-1252: „CSV (Trennzeichen-getrennt)“ deutscher Tabellenprogramme.</summary>
    Windows,

    /// <summary>Codepage 850: Ausgaben älterer Programme.</summary>
    Dos,

    Utf16,
}

/// <param name="Nummer">Zeile in der Datei, wie ein Tabellenprogramm sie zählt; Umbrüche in Zellen zählen mit.</param>
internal sealed record Dateizeile(int Nummer, IReadOnlyList<string> Zellen);

/// <param name="Hinweise">Was beim Lesen auffiel und in der Vorschau zu prüfen ist.</param>
/// <param name="Fehler">Die Datei lässt sich so nicht einlesen; dann gibt es keine Zeilen.</param>
internal sealed record Dateiinhalt(Zeichensatz Zeichensatz, string Trennzeichen, IReadOnlyList<Dateizeile> Zeilen, IReadOnlyList<string> Hinweise, string? Fehler);

/// <summary>
/// Liest Tabellen als Text: Semikolon, Tabulator, Komma oder senkrechter Strich, Anführungszeichen mit Umbrüchen, Kennung „sep=“, übliche
/// Zeichensätze. Wirft bei keiner Eingabe; Steuerzeichen, die keine Datenbank speichert, fallen weg.
/// </summary>
internal static class Dateileser
{
    public const int MaxBytes = 10 * 1024 * 1024;
    public const int MaxZeilen = 10_000;
    public const int MaxSpalten = 100;

    /// <summary>Längere Zellen nimmt kein Feld auf; der Rest wird nicht aufgehoben, die Längenprüfung meldet sie trotzdem.</summary>
    public const int MaxZelle = 2_000;

    private static readonly UTF8Encoding StrengUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    static Dateileser() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <param name="vorgabe">Vom Benutzer gewählt; null = erkennen.</param>
    public static Dateiinhalt Lesen(byte[] datei, Zeichensatz? vorgabe = null)
    {
        ArgumentNullException.ThrowIfNull(datei);
        if (datei.Length > MaxBytes)
        {
            return new(vorgabe ?? Zeichensatz.Utf8, ";", [], [], $"Die Datei ist größer als {MaxBytes / 1024 / 1024} MB.");
        }
        if (datei.AsSpan().StartsWith("PK\u0003\u0004"u8))
        {
            return new(vorgabe ?? Zeichensatz.Utf8, ";", [], [], "Das ist eine Arbeitsmappe, keine CSV-Datei. Im Tabellenprogramm „Speichern unter“ und CSV wählen.");
        }
        var hinweise = new List<string>();
        var (satz, text) = Entziffern(datei, vorgabe);
        if (text.Contains('\uFFFD', StringComparison.Ordinal))
        {
            hinweise.Add("Einige Zeichen ließen sich nicht lesen. Einen anderen Zeichensatz wählen.");
        }
        var trenner = Kennung(ref text) ?? Trennung(text);
        var (zeilen, offen, zuviele) = Zerlegen(text, trenner);
        if (offen)
        {
            hinweise.Add("Ein Anführungszeichen ist nicht geschlossen; die letzte Zeile prüfen.");
        }
        return zuviele
            ? new(satz, trenner.ToString(), [], hinweise, $"Die Datei hat mehr als {MaxZeilen.ToString("N0", CultureInfo.GetCultureInfo("de-DE"))} Zeilen. In mehrere Dateien teilen.")
            : new(satz, trenner.ToString(), zeilen, hinweise, zeilen.Count == 0 ? "Die Datei ist leer." : null);
    }

    private static (Zeichensatz, string) Entziffern(byte[] datei, Zeichensatz? vorgabe)
    {
        var satz = vorgabe ?? Erkennen(datei);
        var text = satz switch
        {
            Zeichensatz.Utf16 => (datei is [0xFE, 0xFF, ..] || (datei is not [0xFF, 0xFE, ..] && datei is [0, not 0, ..]) ? Encoding.BigEndianUnicode : Encoding.Unicode).GetString(datei),
            Zeichensatz.Windows => Encoding.GetEncoding(1252).GetString(datei),
            Zeichensatz.Dos => Encoding.GetEncoding(850).GetString(datei),
            _ => Encoding.UTF8.GetString(datei),
        };
        return (satz, text.TrimStart('\uFEFF'));
    }

    private static Zeichensatz Erkennen(byte[] datei)
    {
        if (datei is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..])
        {
            return Zeichensatz.Utf16;
        }
        // Lateinischer Text in UTF-16 ohne Kennung: jedes zweite Byte ist null.
        var anfang = datei.AsSpan(0, Math.Min(datei.Length, 2_000));
        if (anfang.Length >= 4 && anfang.Count((byte)0) > anfang.Length / 3)
        {
            return Zeichensatz.Utf16;
        }
        try
        {
            _ = StrengUtf8.GetCharCount(datei);
            return Zeichensatz.Utf8;
        }
        catch (DecoderFallbackException)
        {
            // Umlaute und ß stehen in beiden alten Codepages an verschiedenen Stellen: Die häufigere gewinnt.
            var dos = datei.Count(b => b is 0x84 or 0x8E or 0x94 or 0x99 or 0x81 or 0x9A or 0xE1);
            var windows = datei.Count(b => b is 0xE4 or 0xC4 or 0xF6 or 0xD6 or 0xFC or 0xDC or 0xDF);
            return dos > windows ? Zeichensatz.Dos : Zeichensatz.Windows;
        }
    }

    /// <summary>Erste Zeile „sep=;“ mancher Tabellenprogramme: Trennzeichen nehmen, Zeile entfernen.</summary>
    private static char? Kennung(ref string text)
    {
        if (!text.StartsWith("sep=", StringComparison.OrdinalIgnoreCase) || text.Length < 5 || text[4] is not (';' or ',' or '\t' or '|') || (text.Length > 5 && text[5] is not ('\r' or '\n')))
        {
            return null;
        }
        var trenner = text[4];
        // Die Zeile bleibt als leere stehen, damit die Zeilennummern stimmen.
        text = text[5..];
        return trenner;
    }

    /// <summary>Häufigstes Trennzeichen der ersten Zeile mit Inhalt außerhalb von Anführungszeichen; bei Gleichstand gewinnt das Semikolon.</summary>
    private static char Trennung(string text)
    {
        Span<int> zahl = stackalloc int[4];
        const string Zeichen = ";\t|,";
        var (inText, inhalt) = (false, false);
        foreach (var z in text)
        {
            if (z == '"')
            {
                (inText, inhalt) = (!inText, true);
            }
            else if (!inText && z is '\r' or '\n')
            {
                if (inhalt)
                {
                    break;
                }
            }
            else if (!inText)
            {
                inhalt |= !char.IsWhiteSpace(z);
                if (Zeichen.IndexOf(z, StringComparison.Ordinal) is >= 0 and var i)
                {
                    zahl[i]++;
                }
            }
        }
        var beste = 0;
        for (var i = 1; i < 4; i++)
        {
            beste = zahl[i] > zahl[beste] ? i : beste;
        }
        return Zeichen[beste];
    }

    private static (List<Dateizeile> Zeilen, bool Offen, bool Zuviele) Zerlegen(string text, char trenner)
    {
        var zeilen = new List<Dateizeile>();
        var zellen = new List<string>();
        var zelle = new StringBuilder();
        // „zu“: Die Zelle stand in Anführungszeichen und ist geschlossen; was bis zum Trennzeichen folgt, gehört dazu.
        var (inText, zu, nummer, beginn, zuviele) = (false, false, 1, 1, false);

        void Zelle()
        {
            if (zellen.Count < MaxSpalten)
            {
                zellen.Add(Saeubern(zelle));
            }
            zelle.Clear();
            zu = false;
        }
        void Zeile()
        {
            Zelle();
            if (zellen.Exists(z => z.Length > 0))
            {
                zuviele |= zeilen.Count >= MaxZeilen + 1;
                if (!zuviele)
                {
                    zeilen.Add(new(beginn, [.. zellen]));
                }
            }
            zellen.Clear();
        }

        for (var i = 0; i < text.Length && !zuviele; i++)
        {
            var z = text[i];
            var umbruch = z == '\n' || (z == '\r' && !(i + 1 < text.Length && text[i + 1] == '\n'));
            nummer += umbruch ? 1 : 0;
            if (inText)
            {
                if (z != '"')
                {
                    Anhaengen(zelle, z);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    Anhaengen(zelle, '"');
                    i++;
                }
                else
                {
                    (inText, zu) = (false, true);
                }
            }
            else if (z == '"' && !zu && NurLeerraum(zelle))
            {
                zelle.Clear();
                inText = true;
            }
            else if (z == trenner)
            {
                Zelle();
            }
            else if (umbruch)
            {
                Zeile();
                beginn = nummer;
            }
            else if (z != '\r')
            {
                Anhaengen(zelle, z);
            }
        }
        if (zelle.Length > 0 || zellen.Count > 0)
        {
            Zeile();
        }
        return (zeilen, inText, zuviele);
    }

    private static bool NurLeerraum(StringBuilder s)
    {
        for (var i = 0; i < s.Length; i++)
        {
            if (!char.IsWhiteSpace(s[i]))
            {
                return false;
            }
        }
        return true;
    }

    private static void Anhaengen(StringBuilder s, char z)
    {
        if (s.Length <= MaxZelle)
        {
            s.Append(z);
        }
    }

    /// <summary>
    /// Umbrüche und Steuerzeichen zu Leerzeichen, mehrfache zu einem, Rand ab. Ein Hochkomma vor =, +, - oder @ schreiben Programme als Schutz vor
    /// Formeln; es gehört nicht zum Wert.
    /// </summary>
    private static string Saeubern(StringBuilder roh)
    {
        var s = new StringBuilder(roh.Length);
        for (var i = 0; i < roh.Length; i++)
        {
            var z = roh[i];
            var paar = char.IsHighSurrogate(z) && i + 1 < roh.Length && char.IsLowSurrogate(roh[i + 1]);
            if (paar)
            {
                s.Append(z).Append(roh[++i]);
            }
            else if (char.IsSurrogate(z))
            {
                s.Append('\uFFFD');
            }
            else if (!char.IsWhiteSpace(z) && !char.IsControl(z))
            {
                s.Append(z);
            }
            else if (s.Length > 0 && s[^1] != ' ')
            {
                s.Append(' ');
            }
        }
        var text = s.ToString().TrimEnd();
        return text.Length > 1 && text[0] == '\'' && text[1] is '=' or '+' or '-' or '@' ? text[1..] : text;
    }
}
