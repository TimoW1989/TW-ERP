using System.Text;

namespace TwErp.Preise.Domain.Einlesen;

/// <param name="Nummer">Zeile in der Datei, wie ein Tabellenprogramm sie zählt; Umbrüche in Zellen zählen mit.</param>
public sealed record Dateizeile(int Nummer, IReadOnlyList<string> Zellen);

/// <summary>Liest CSV: Semikolon, Tabulator oder Komma, Anführungszeichen, Kennung „sep=“, UTF-8, UTF-16 mit Kennung und Windows-1252. Wirft bei keiner Eingabe.</summary>
public static class Tabellenleser
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxZeilen = 10_000;
    public const int MaxSpalten = 60;
    private const int MaxZelle = 500;

    private static readonly UTF8Encoding StrengUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    static Tabellenleser() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <returns>Zeilen mit Inhalt oder der Grund, warum sich die Datei nicht lesen lässt.</returns>
    public static (IReadOnlyList<Dateizeile> Zeilen, string? Fehler) Lies(byte[] datei)
    {
        ArgumentNullException.ThrowIfNull(datei);
        if (datei.Length > MaxBytes)
        {
            return ([], $"Die Datei ist größer als {MaxBytes / 1024 / 1024} MB.");
        }
        if (datei.AsSpan().StartsWith("PK\u0003\u0004"u8))
        {
            return ([], "Das ist eine Arbeitsmappe, keine CSV-Datei. Im Tabellenprogramm „Speichern unter“ und CSV wählen.");
        }
        var text = Entziffere(datei).TrimStart('\uFEFF');
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            return ([], "Das ist keine Textdatei.");
        }
        var kennung = text.StartsWith("sep=", StringComparison.OrdinalIgnoreCase) && text.Length > 4 && text[4] is ';' or ',' or '\t';
        var trenner = kennung ? text[4] : Trenner(text);
        var zeilen = Zerlege(kennung ? text[5..] : text, trenner);
        return zeilen.Count > MaxZeilen ? ([], "Die Datei hat mehr als 10.000 Zeilen.") : zeilen.Count == 0 ? ([], "Die Datei ist leer.") : (zeilen, null);
    }

    private static string Entziffere(byte[] datei)
    {
        if (datei is [0xFF, 0xFE, ..])
        {
            return Encoding.Unicode.GetString(datei);
        }
        if (datei is [0xFE, 0xFF, ..])
        {
            return Encoding.BigEndianUnicode.GetString(datei);
        }
        try
        {
            return StrengUtf8.GetString(datei);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(1252).GetString(datei);
        }
    }

    /// <summary>Häufigstes Zeichen der ersten Zeile mit Inhalt außerhalb von Anführungszeichen; bei Gleichstand das Semikolon.</summary>
    private static char Trenner(string text)
    {
        var kopf = text.TrimStart('\r', '\n', ' ');
        var (inText, semikolon, tab, komma) = (false, 0, 0, 0);
        foreach (var z in kopf)
        {
            if (z == '"')
            {
                inText = !inText;
            }
            else if (!inText)
            {
                if (z is '\r' or '\n')
                {
                    break;
                }
                semikolon += z == ';' ? 1 : 0;
                tab += z == '\t' ? 1 : 0;
                komma += z == ',' ? 1 : 0;
            }
        }
        return semikolon >= tab && semikolon >= komma ? ';' : tab >= komma ? '\t' : ',';
    }

    private static List<Dateizeile> Zerlege(string text, char trenner)
    {
        var zeilen = new List<Dateizeile>();
        var zellen = new List<string>();
        var zelle = new StringBuilder();
        var (inText, nummer, beginn) = (false, 1, 1);
        void Zelle()
        {
            if (zellen.Count < MaxSpalten)
            {
                zellen.Add(Saeubere(zelle));
            }
            zelle.Clear();
        }
        void Zeile()
        {
            Zelle();
            if (zellen.Exists(z => z.Length > 0))
            {
                zeilen.Add(new(beginn, [.. zellen]));
            }
            zellen.Clear();
        }
        for (var i = 0; i < text.Length && zeilen.Count <= MaxZeilen; i++)
        {
            var z = text[i];
            var umbruch = z == '\n' || (z == '\r' && !(i + 1 < text.Length && text[i + 1] == '\n'));
            nummer += umbruch ? 1 : 0;
            if (inText && z == '"' && i + 1 < text.Length && text[i + 1] == '"')
            {
                zelle.Append('"');
                i++;
            }
            else if (z == '"' && (inText || zelle.ToString().Trim().Length == 0))
            {
                inText = !inText;
            }
            else if (inText)
            {
                zelle.Append(z);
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
                zelle.Append(z);
            }
        }
        if (zelle.Length > 0 || zellen.Count > 0)
        {
            Zeile();
        }
        return zeilen;
    }

    /// <summary>Umbrüche und Steuerzeichen zu Leerzeichen, Rand ab; das Hochkomma vor =, +, - oder @ schreiben Programme als Schutz vor Formeln.</summary>
    private static string Saeubere(StringBuilder roh)
    {
        var text = string.Join(' ', new string([.. roh.ToString().Select(z => char.IsControl(z) ? ' ' : z)]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        text = text.Length > 1 && text[0] == '\'' && text[1] is '=' or '+' or '-' or '@' ? text[1..] : text;
        return text.Length > MaxZelle ? text[..MaxZelle] : text;
    }
}
