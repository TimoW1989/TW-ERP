using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Auslesen;

/// <summary>
/// Kopf und Produktsätze einer STEP-Datei. Maße und Volumen werden bewusst nicht geliefert: Aus den Punkten der Datei folgen sie nicht (auch
/// Stützpunkte und Achsen sind Punkte), dafür braucht es einen Geometriekern.
/// </summary>
internal static partial class StepLeser
{
    /// <summary>Längere Sätze (Flächen mit tausenden Verweisen) enthalten keine der gesuchten Angaben.</summary>
    private const int MaxSatz = 4_000;

    private const int MaxText = 200;

    [GeneratedRegex(@"^FILE_NAME\s*\(\s*'((?:[^']|'')*)'", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Name();

    [GeneratedRegex(@"^FILE_SCHEMA\s*\(\s*\(\s*'((?:[^']|'')*)'", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Schema();

    [GeneratedRegex(@"^#\d+\s*=\s*PRODUCT\s*\(\s*'((?:[^']|'')*)'\s*,\s*'((?:[^']|'')*)'", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Produkt();

    [GeneratedRegex(@"SI_UNIT\s*\(\s*(\$|\.[A-Z]+\.)\s*,\s*\.METRE\.\s*\)", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Meter();

    [GeneratedRegex(@"CONVERSION_BASED_UNIT\s*\(\s*'((?:[^']|'')*)'", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Umgerechnet();

    public static Rohdokument Lesen(byte[] datei)
    {
        string? schema = null, name = null;
        var produkte = new List<string>();
        var metrisch = new HashSet<string>(StringComparer.Ordinal);
        var andere = new HashSet<string>(StringComparer.Ordinal);
        foreach (var satz in Saetze(datei))
        {
            if (satz.StartsWith("FILE_NAME", StringComparison.Ordinal))
            {
                name ??= Name().Match(satz) is { Success: true } n ? Text(n.Groups[1].Value) : null;
            }
            else if (satz.StartsWith("FILE_SCHEMA", StringComparison.Ordinal))
            {
                schema ??= Schema().Match(satz) is { Success: true } s ? Text(s.Groups[1].Value) : null;
            }
            else if (satz.Contains("PRODUCT", StringComparison.Ordinal))
            {
                if (Produkt().Match(satz) is { Success: true } p && produkte.Count < 2 * Rohgrenzen.MaxProdukte)
                {
                    produkte.AddRange(new[] { Text(p.Groups[1].Value), Text(p.Groups[2].Value) }.OfType<string>());
                }
            }
            else if (satz.Contains("LENGTH_UNIT", StringComparison.Ordinal))
            {
                if (Umgerechnet().Match(satz) is { Success: true } u)
                {
                    andere.Add(u.Groups[1].Value.Trim().ToUpperInvariant());
                }
                else if (Meter().Match(satz) is { Success: true } m)
                {
                    metrisch.Add(m.Groups[1].Value);
                }
            }
        }
        // Ein Zollmaß ist über Millimeter erklärt; steht beides in der Datei, gilt Zoll.
        var einheit = (andere.Count, metrisch.Count) switch
        {
            (1, _) => andere.First() is "INCH" or "IN" or "INCHES" ? "inch" : null,
            (0, 1) => metrisch.First() switch { ".MILLI." => "mm", ".CENTI." => "cm", "$" => "m", _ => null },
            _ => null,
        };
        return new(schema is null && name is null ? Rohbefund.Beschaedigt : Rohbefund.Gelesen, 0, [],
            new(schema, name, einheit, [.. produkte.Distinct(StringComparer.Ordinal).Take(Rohgrenzen.MaxProdukte)]));
    }

    /// <summary>Sätze bis zum Strichpunkt außerhalb von Zeichenketten, ohne Zeilenumbrüche.</summary>
    private static IEnumerable<string> Saetze(byte[] datei)
    {
        var satz = new List<byte>();
        var inText = false;
        var zuLang = false;
        for (var i = 0; i < datei.Length; i++)
        {
            var b = datei[i];
            if (b == '\'')
            {
                inText = !inText;
            }
            if (b == ';' && !inText)
            {
                if (!zuLang && satz.Count > 0)
                {
                    yield return Dekodiert(satz);
                }
                satz.Clear();
                zuLang = false;
            }
            else if (satz.Count >= MaxSatz)
            {
                zuLang = true;
            }
            else if (b is not ((byte)'\r' or (byte)'\n') && (satz.Count > 0 || b > ' '))
            {
                satz.Add(b);
            }
        }
    }

    private static readonly UTF8Encoding Streng = new(false, throwOnInvalidBytes: true);

    private static string Dekodiert(List<byte> satz)
    {
        var bytes = satz.ToArray();
        try
        {
            return Streng.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    /// <summary>Löst '' und die Umschreibungen \X2\…\X0\, \X\hh und \S\c auf; leer ergibt null.</summary>
    private static string? Text(string roh)
    {
        roh = roh.Replace("''", "'", StringComparison.Ordinal);
        var t = new StringBuilder();
        for (var i = 0; i < roh.Length && t.Length < MaxText;)
        {
            if (roh.AsSpan(i).StartsWith(@"\X2\") && roh.IndexOf(@"\X0\", i, StringComparison.Ordinal) is var ende && ende > 0)
            {
                for (var h = i + 4; h + 4 <= ende; h += 4)
                {
                    t.Append(ushort.TryParse(roh.AsSpan(h, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var z) ? (char)z : '\uFFFD');
                }
                i = ende + 4;
            }
            else if (roh.AsSpan(i).StartsWith(@"\X\") && i + 5 <= roh.Length && byte.TryParse(roh.AsSpan(i + 3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            {
                t.Append((char)b);
                i += 5;
            }
            else if (roh.AsSpan(i).StartsWith(@"\S\") && i + 4 <= roh.Length)
            {
                t.Append((char)(roh[i + 3] + 128));
                i += 4;
            }
            else
            {
                t.Append(roh[i++]);
            }
        }
        return t.ToString().Trim() is { Length: > 0 } text ? text : null;
    }
}
