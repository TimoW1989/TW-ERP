using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Auslesen;

/// <summary>
/// Liest eine E-Mail im Internetformat (.eml): Betreff, Absender, Datum, Text und die Liste der Anhänge. Selbst geschrieben, weil nur dieser Ausschnitt
/// gebraucht wird und der Leseprozess ohne fremde Bibliothek auskommt. Größe, Teile und Verschachtelung sind begrenzt; angehängte Mails werden nicht geöffnet.
/// </summary>
internal static partial class MimeLeser
{
    private const int MaxKopfBytes = 512 * 1024;

    /// <summary>Knoten des Baums; Bereich ist der noch verschlüsselte Inhalt.</summary>
    private sealed record Teil(Dictionary<string, string> Kopf, int Ab, int Bis, string Art, Dictionary<string, string> Angaben, List<Teil> Kinder)
    {
        public string? Dateiname { get; init; }

        public bool AlsAnhang { get; init; }

        public bool Eingebettet { get; init; }
    }

    private sealed class Baum(byte[] datei)
    {
        public int Teile { get; private set; }

        public bool Gekuerzt { get; private set; }

        public Teil Lesen(int ab, int bis, int tiefe, string vorgabe = "text/plain")
        {
            Teile++;
            var (kopf, inhalt) = Kopfzeilen(datei, ab, bis);
            var (art, angaben) = Angaben(kopf.GetValueOrDefault("content-type"));
            if (!art.Contains('/', StringComparison.Ordinal))
            {
                art = vorgabe;
            }
            var (ablage, ablageangaben) = Angaben(kopf.GetValueOrDefault("content-disposition"));
            var name = ablageangaben.GetValueOrDefault("filename") ?? angaben.GetValueOrDefault("name");
            var kinder = new List<Teil>();
            if (art.StartsWith("multipart/", StringComparison.Ordinal) && angaben.GetValueOrDefault("boundary") is { Length: > 0 and <= 200 } grenze)
            {
                if (tiefe >= Rohgrenzen.MaxTiefe)
                {
                    Gekuerzt = true;
                }
                else
                {
                    foreach (var (a, b) in Abschnitte(inhalt, bis, grenze))
                    {
                        if (Teile >= Rohgrenzen.MaxTeile)
                        {
                            Gekuerzt = true;
                            break;
                        }
                        kinder.Add(Lesen(a, b, tiefe + 1, art == "multipart/digest" ? "message/rfc822" : "text/plain"));
                    }
                }
            }
            return new(kopf, inhalt, bis, art, angaben, kinder)
            {
                Dateiname = name,
                AlsAnhang = ablage == "attachment",
                Eingebettet = ablage != "attachment" && art.StartsWith("image/", StringComparison.Ordinal) && (kopf.ContainsKey("content-id") || ablage == "inline"),
            };
        }

        /// <summary>Bereiche zwischen den Trennzeilen; ohne Schlusszeile (abgeschnittene Mail) zählt der Rest mit.</summary>
        private List<(int Ab, int Bis)> Abschnitte(int ab, int bis, string grenze)
        {
            var marke = Encoding.Latin1.GetBytes("--" + grenze);
            var bereiche = new List<(int, int)>();
            var beginn = -1;
            for (var i = ab; i < bis;)
            {
                var rest = datei.AsSpan(i, bis - i);
                var stelle = rest.IndexOf(marke);
                if (stelle < 0)
                {
                    break;
                }
                var p = i + stelle;
                var danach = p + marke.Length;
                var schluss = danach + 1 < bis && datei[danach] == '-' && datei[danach + 1] == '-';
                var q = danach;
                while (q < bis && datei[q] is (byte)' ' or (byte)'\t' or (byte)'\r')
                {
                    q++;
                }
                // Nur am Zeilenanfang und allein auf der Zeile: Sonst träfe eine Marke, die mit einer anderen beginnt.
                if ((p > ab && datei[p - 1] != '\n') || (!schluss && q < bis && datei[q] != '\n'))
                {
                    i = danach;
                    continue;
                }
                if (beginn >= 0)
                {
                    var e = p > beginn && datei[p - 1] == '\n' ? p - 1 : p;
                    bereiche.Add((beginn, e > beginn && datei[e - 1] == '\r' ? e - 1 : e));
                    beginn = -1;
                }
                if (schluss || bereiche.Count > Rohgrenzen.MaxTeile)
                {
                    return bereiche;
                }
                beginn = i = Math.Min(bis, q + 1);
            }
            if (beginn >= 0 && beginn < bis)
            {
                bereiche.Add((beginn, bis));
            }
            return bereiche;
        }

        public byte[] Inhalt(Teil t) => Entschluesselt(datei.AsSpan(t.Ab, t.Bis - t.Ab), t.Kopf.GetValueOrDefault("content-transfer-encoding"));
    }

    private static readonly string[] Bekannt = ["from", "subject", "date", "to", "content-type", "received", "message-id", "mime-version", "sender", "return-path"];

    public static Rohdokument Lesen(byte[] datei)
    {
        var baum = new Baum(datei);
        var wurzel = baum.Lesen(Anfang(datei), datei.Length, 0);
        if (!wurzel.Kopf.Keys.Any(Bekannt.Contains))
        {
            return new(Rohbefund.Beschaedigt, 0, []);
        }
        if (wurzel.Art == "multipart/encrypted" || wurzel.Art is "application/pkcs7-mime" or "application/x-pkcs7-mime")
        {
            return new(Rohbefund.Geschuetzt, 0, []);
        }
        var texte = new List<Teil>();
        var anhaenge = Anhaenge(wurzel, texte);
        var zeilen = new List<Rohzeile>();
        var gekuerzt = baum.Gekuerzt || anhaenge.Count > Rohgrenzen.MaxAnhaenge;
        foreach (var text in texte)
        {
            var (neu, abgeschnitten) = Zeilen(baum, text);
            gekuerzt |= abgeschnitten;
            var tabellen = zeilen.Count == 0 ? 0 : zeilen.Max(z => z.Tab);
            if (zeilen.Count > 0 && neu.Count > 0)
            {
                zeilen.Add(new(""));
            }
            zeilen.AddRange(neu.Select(z => z.Tab > 0 ? z with { Tab = z.Tab + tabellen } : z));
        }
        if (zeilen.Count > Rohgrenzen.MaxZeilen)
        {
            zeilen.RemoveRange(Rohgrenzen.MaxZeilen, zeilen.Count - Rohgrenzen.MaxZeilen);
            gekuerzt = true;
        }
        var (name, adresse) = Absender(wurzel.Kopf.GetValueOrDefault("from") ?? wurzel.Kopf.GetValueOrDefault("sender"));
        return new(Rohbefund.Gelesen, 0, [], Mail: new(Kopftext(wurzel.Kopf.GetValueOrDefault("subject")), name, adresse, Tag(wurzel.Kopf.GetValueOrDefault("date")), zeilen,
            [.. anhaenge.Take(Rohgrenzen.MaxAnhaenge).Select((a, i) => new Rohanhang(i + 1, Name(a, i), a.Art, baum.Inhalt(a).Length, a.Eingebettet))], Gekuerzt: gekuerzt));
    }

    public static byte[]? Anhang(byte[] datei, int nummer)
    {
        var baum = new Baum(datei);
        var anhaenge = Anhaenge(baum.Lesen(Anfang(datei), datei.Length, 0), []);
        return nummer <= anhaenge.Count ? baum.Inhalt(anhaenge[nummer - 1]) : null;
    }

    /// <summary>Umschlagzeile „From …“ und leere Zeilen am Anfang überspringen.</summary>
    private static int Anfang(byte[] datei)
    {
        var i = datei.AsSpan().StartsWith("\uFEFF"u8) ? 3 : 0;
        while (i < datei.Length && datei[i] is (byte)'\r' or (byte)'\n')
        {
            i++;
        }
        return datei.AsSpan(i).StartsWith("From "u8) && datei.AsSpan(i).IndexOf((byte)'\n') is var n and >= 0 ? i + n + 1 : i;
    }

    /// <summary>Anhänge in fester Reihenfolge; die Textteile, die zusammen die Nachricht ergeben, landen in <paramref name="texte"/>.</summary>
    private static List<Teil> Anhaenge(Teil t, List<Teil> texte)
    {
        var anhaenge = new List<Teil>();
        void Gehe(Teil x)
        {
            if (x.Art == "multipart/alternative" && x.Kinder.Count > 0)
            {
                // Dieselbe Nachricht mehrfach: Alle Fassungen sammeln, eine wählen; was darin angehängt ist, zählt trotzdem.
                var fassungen = new List<Teil>();
                foreach (var kind in x.Kinder)
                {
                    var innen = new List<Teil>();
                    anhaenge.AddRange(Anhaenge(kind, innen));
                    fassungen.AddRange(innen);
                }
                if (fassungen.Count > 0)
                {
                    texte.Add(fassungen[0] with { Kinder = fassungen });
                }
            }
            else if (x.Kinder.Count > 0)
            {
                x.Kinder.ForEach(Gehe);
            }
            else if (x.Art is "text/plain" or "text/html" && !x.AlsAnhang && x.Dateiname is null)
            {
                texte.Add(x);
            }
            else if (!x.Art.StartsWith("multipart/", StringComparison.Ordinal) && x.Art is not ("application/pgp-signature" or "application/pkcs7-signature" or "application/x-pkcs7-signature" or "message/delivery-status") && x.Bis > x.Ab)
            {
                anhaenge.Add(x);
            }
        }
        Gehe(t);
        return anhaenge;
    }

    /// <summary>Aus mehreren Fassungen: HTML, wenn es eine Tabelle hat, denn im reinen Text sind ihre Spalten verloren; sonst der reine Text.</summary>
    private static (IReadOnlyList<Rohzeile> Zeilen, bool Gekuerzt) Zeilen(Baum baum, Teil t)
    {
        var fassungen = t.Kinder.Count > 0 ? t.Kinder : [t];
        (IReadOnlyList<Rohzeile> Zeilen, bool Gekuerzt)? html = null;
        foreach (var h in fassungen.Where(f => f.Art == "text/html").Take(1))
        {
            var (zeilen, gekuerzt, mitTabelle) = HtmlZeilen.Lesen(Zeichensatz.LesenHtml(baum.Inhalt(h), h.Angaben.GetValueOrDefault("charset")));
            html = (zeilen, gekuerzt);
            if (mitTabelle)
            {
                return html.Value;
            }
        }
        foreach (var p in fassungen.Where(f => f.Art == "text/plain"))
        {
            var text = Zeichensatz.Lesen(baum.Inhalt(p), p.Angaben.GetValueOrDefault("charset"));
            if (!string.IsNullOrWhiteSpace(text))
            {
                return Textzeilen(text, p.Angaben.GetValueOrDefault("format") is { } f && f.Equals("flowed", StringComparison.OrdinalIgnoreCase));
            }
        }
        return html ?? ([], false);
    }

    /// <param name="fliessend">format=flowed: Eine Zeile mit Leerzeichen am Ende geht in der nächsten weiter.</param>
    public static (IReadOnlyList<Rohzeile> Zeilen, bool Gekuerzt) Textzeilen(string text, bool fliessend = false)
    {
        var zeilen = new List<Rohzeile>();
        var offen = new StringBuilder();
        foreach (var roh in text.ReplaceLineEndings("\n").Split('\n', Rohgrenzen.MaxZeilen * 4))
        {
            if (zeilen.Count >= Rohgrenzen.MaxZeilen)
            {
                return (zeilen, true);
            }
            offen.Append(roh);
            if (fliessend && roh.EndsWith(' ') && roh != "-- " && offen.Length < Rohgrenzen.MaxZeilenlaenge)
            {
                continue;
            }
            zeilen.Add(new(offen.Length <= Rohgrenzen.MaxZeilenlaenge ? offen.ToString() : offen.ToString(0, Rohgrenzen.MaxZeilenlaenge)));
            offen.Clear();
        }
        if (offen.Length > 0)
        {
            zeilen.Add(new(offen.ToString(0, Math.Min(offen.Length, Rohgrenzen.MaxZeilenlaenge))));
        }
        return (zeilen, false);
    }

    private static string? Name(Teil t, int stelle)
    {
        if (Kopftext(t.Dateiname) is { Length: > 0 } name)
        {
            return name;
        }
        return t.Art switch
        {
            "message/rfc822" => $"Angehängte Mail {stelle + 1}.eml",
            "application/pdf" => $"Anhang {stelle + 1}.pdf",
            "image/png" => $"Bild {stelle + 1}.png",
            "image/jpeg" => $"Bild {stelle + 1}.jpg",
            "text/csv" => $"Tabelle {stelle + 1}.csv",
            _ => null,
        };
    }

    // ---------- Kopfzeilen ----------

    private static (Dictionary<string, string> Kopf, int Inhalt) Kopfzeilen(byte[] datei, int ab, int bis)
    {
        var kopf = new Dictionary<string, string>(StringComparer.Ordinal);
        var ende = Math.Min(bis, ab + MaxKopfBytes);
        string? name = null;
        var wert = new StringBuilder();
        void Fertig()
        {
            if (name is not null)
            {
                kopf.TryAdd(name, wert.ToString().Trim()); // die erste zählt
            }
            name = null;
            wert.Clear();
        }
        var i = ab;
        while (i < ende)
        {
            var n = datei.AsSpan(i, ende - i).IndexOf((byte)'\n');
            var zu = n < 0 ? ende : i + n;
            var zeile = datei.AsSpan(i, zu - i).TrimEnd((byte)'\r');
            i = Math.Min(ende, zu + 1);
            if (zeile.Length == 0)
            {
                break;
            }
            if (zeile[0] is (byte)' ' or (byte)'\t')
            {
                if (wert.Length < 64 * 1024)
                {
                    wert.Append(' ').Append(Zeichensatz.Lesen(zeile, null).Trim());
                }
                continue;
            }
            Fertig();
            var doppelpunkt = zeile.IndexOf((byte)':');
            if (doppelpunkt is <= 0 or > 76)
            {
                continue;
            }
            name = Encoding.Latin1.GetString(zeile[..doppelpunkt]).Trim().ToLowerInvariant();
            wert.Append(Zeichensatz.Lesen(zeile[(doppelpunkt + 1)..], null).Trim());
        }
        Fertig();
        return (kopf, i);
    }

    /// <summary>„application/pdf; name="…"“ samt fortgesetzten und kodierten Angaben (RFC 2231).</summary>
    private static (string Wert, Dictionary<string, string> Angaben) Angaben(string? kopf)
    {
        var angaben = new Dictionary<string, string>(StringComparer.Ordinal);
        if (kopf is null)
        {
            return ("", angaben);
        }
        var teile = new List<string>();
        var (offen, zitat) = (new StringBuilder(), false);
        for (var i = 0; i < kopf.Length; i++)
        {
            var z = kopf[i];
            if (z == '\\' && zitat && i + 1 < kopf.Length)
            {
                offen.Append(kopf[++i]);
            }
            else if (z == '"')
            {
                zitat = !zitat;
            }
            else if (z == ';' && !zitat)
            {
                teile.Add(offen.ToString());
                offen.Clear();
            }
            else
            {
                offen.Append(z);
            }
        }
        teile.Add(offen.ToString());
        var stuecke = new SortedDictionary<(string Name, int Nummer), (string Wert, bool Kodiert)>();
        foreach (var teil in teile.Skip(1).Take(200))
        {
            var gleich = teil.IndexOf('=', StringComparison.Ordinal);
            if (gleich <= 0)
            {
                continue;
            }
            var (name, wert) = (teil[..gleich].Trim().ToLowerInvariant(), teil[(gleich + 1)..].Trim());
            if (!name.Contains('*', StringComparison.Ordinal))
            {
                angaben.TryAdd(name, wert);
                continue;
            }
            var s = name.Split('*');
            _ = int.TryParse(s[1], NumberStyles.None, CultureInfo.InvariantCulture, out var nummer);
            stuecke.TryAdd((s[0], nummer), (wert, name.EndsWith('*')));
        }
        foreach (var gruppe in stuecke.GroupBy(s => s.Key.Name))
        {
            string? satz = null;
            var bytes = new List<byte>();
            foreach (var (schluessel, (wert, kodiert)) in gruppe)
            {
                var w = wert;
                if (kodiert && schluessel.Nummer == 0 && w.Split('\'') is [var cs, _, ..] k && k.Length >= 3)
                {
                    satz = cs;
                    w = string.Join('\'', k.Skip(2));
                }
                for (var i = 0; i < w.Length; i++)
                {
                    if (kodiert && w[i] == '%' && i + 2 < w.Length && byte.TryParse(w.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var b))
                    {
                        bytes.Add(b);
                        i += 2;
                    }
                    else
                    {
                        bytes.AddRange(Encoding.UTF8.GetBytes(w, i, 1));
                    }
                }
            }
            angaben[gruppe.Key] = Zeichensatz.Lesen(bytes.ToArray(), satz);
        }
        return (teile[0].Trim().ToLowerInvariant(), angaben);
    }

    [GeneratedRegex(@"=\?([^?\s]{1,60})\?([BbQq])\?([^?]*)\?=(\s+(?==\?))?", RegexOptions.CultureInvariant)]
    private static partial Regex Kodiert();

    /// <summary>Kodierte Wörter (RFC 2047); aufeinanderfolgende gleichen Satzes werden zusammen gewandelt, weil Zeichen darin geteilt sein können.</summary>
    public static string? Kopftext(string? text)
    {
        if (text is null || !text.Contains("=?", StringComparison.Ordinal))
        {
            return text;
        }
        var aus = new StringBuilder();
        var (bytes, satz, ab) = (new List<byte>(), (string?)null, 0);
        void Leeren()
        {
            if (bytes.Count > 0)
            {
                aus.Append(Zeichensatz.Lesen(bytes.ToArray(), satz));
                bytes.Clear();
            }
        }
        foreach (Match m in Kodiert().Matches(text))
        {
            if (m.Index > ab)
            {
                Leeren();
                aus.Append(text, ab, m.Index - ab);
            }
            var cs = m.Groups[1].Value.Split('*')[0];
            if (!string.Equals(cs, satz, StringComparison.OrdinalIgnoreCase))
            {
                Leeren();
                satz = cs;
            }
            var inhalt = Encoding.Latin1.GetBytes(m.Groups[3].Value);
            bytes.AddRange(m.Groups[2].Value is "B" or "b" ? Base64(inhalt) : QuotedPrintable(inhalt, imKopf: true));
            ab = m.Index + m.Length;
        }
        Leeren();
        return aus.Append(text, ab, text.Length - ab).ToString();
    }

    [GeneratedRegex(@"([A-Za-z0-9.!#$%&'*+/=?^_`{|}~\-]{1,64}@[A-Za-z0-9.\-]{1,190})", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Adressform();

    /// <summary>„"Muster, Erika" &lt;e.muster@example.com&gt;“ oder „e.muster@example.com (Erika Muster)“; zählt nur der erste.</summary>
    public static (string? Name, string? Adresse) Absender(string? kopf)
    {
        if (string.IsNullOrWhiteSpace(kopf))
        {
            return (null, null);
        }
        // Erst zerlegen, dann entschlüsseln: Ein kodierter Name kann selbst Klammern enthalten.
        var spitz = kopf.LastIndexOf('<');
        var adresse = Adressform().Match(spitz >= 0 ? kopf[spitz..] : kopf) is { Success: true } m ? m.Value.TrimEnd('.') : null;
        var name = spitz >= 0 ? kopf[..spitz] : kopf.IndexOf('(', StringComparison.Ordinal) is var k and > 0 ? kopf[(k + 1)..].TrimEnd(')', ' ') : adresse is null ? kopf : "";
        name = Kopftext(name.Trim())!.Trim().Trim('"', '\'').Replace("\\\"", "\"", StringComparison.Ordinal).Trim();
        return (name.Length == 0 || name.Contains('@', StringComparison.Ordinal) ? null : name, adresse);
    }

    [GeneratedRegex(@"(\d{1,2})\s+(Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\.?\s+(\d{4})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Datumsform();

    /// <summary>Tag, wie ihn der Absender sieht.</summary>
    public static string? Tag(string? kopf) =>
        kopf is { Length: <= 200 } && Datumsform().Match(kopf) is { Success: true } m
        && DateOnly.TryParseExact($"{m.Groups[1].Value} {m.Groups[2].Value} {m.Groups[3].Value}", "d MMM yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var tag)
            ? tag.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;

    // ---------- Übertragungsformen ----------

    private static byte[] Entschluesselt(ReadOnlySpan<byte> roh, string? form) => form?.Trim().ToLowerInvariant() switch
    {
        "base64" => Base64(roh),
        "quoted-printable" => QuotedPrintable(roh),
        _ => roh.ToArray(),
    };

    /// <summary>Überliest alles, was nicht zum Alphabet gehört; beim ersten „=“ ist Schluss.</summary>
    private static byte[] Base64(ReadOnlySpan<byte> roh)
    {
        var aus = new byte[(roh.Length * 3 / 4) + 3];
        var (n, puffer, bits) = (0, 0, 0);
        foreach (var b in roh)
        {
            var wert = b switch
            {
                >= (byte)'A' and <= (byte)'Z' => b - 'A',
                >= (byte)'a' and <= (byte)'z' => b - 'a' + 26,
                >= (byte)'0' and <= (byte)'9' => b - '0' + 52,
                (byte)'+' or (byte)'-' => 62,
                (byte)'/' or (byte)'_' => 63,
                (byte)'=' => -2,
                _ => -1,
            };
            if (wert == -2)
            {
                break;
            }
            if (wert < 0)
            {
                continue;
            }
            puffer = (puffer << 6) | wert;
            bits += 6;
            if (bits >= 8)
            {
                bits -= 8;
                aus[n++] = (byte)(puffer >> bits);
                puffer &= (1 << bits) - 1;
            }
        }
        return aus[..n];
    }

    private static byte[] QuotedPrintable(ReadOnlySpan<byte> roh, bool imKopf = false)
    {
        var aus = new byte[roh.Length];
        var n = 0;
        for (var i = 0; i < roh.Length; i++)
        {
            if (roh[i] == '=' && i + 2 < roh.Length && Hex(roh[i + 1]) is var hoch and >= 0 && Hex(roh[i + 2]) is var tief and >= 0)
            {
                aus[n++] = (byte)((hoch << 4) | tief);
                i += 2;
            }
            else if (roh[i] == '=')
            {
                // Weicher Umbruch: bis zum Zeilenende überlesen.
                var j = i + 1;
                while (j < roh.Length && roh[j] is (byte)' ' or (byte)'\t' or (byte)'\r')
                {
                    j++;
                }
                if (j < roh.Length && roh[j] == '\n')
                {
                    i = j;
                }
                else if (j < roh.Length)
                {
                    aus[n++] = roh[i];
                }
                else
                {
                    i = j;
                }
            }
            else
            {
                aus[n++] = imKopf && roh[i] == '_' ? (byte)' ' : roh[i];
            }
        }
        return aus[..n];
    }

    private static int Hex(byte b) => b switch
    {
        >= (byte)'0' and <= (byte)'9' => b - '0',
        >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
        >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
        _ => -1,
    };
}
