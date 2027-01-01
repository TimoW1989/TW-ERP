using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Auslesen;

/// <summary>
/// Liest eine gespeicherte Outlook-Nachricht (.msg): Betreff, Absender, Datum, Text und Anhänge. Der Behälter ist ein kleines Dateisystem
/// (<see cref="Behaelter"/>), jede Eigenschaft ein Strom darin. Text, der nur als RTF vorliegt, wird nicht gelesen; angehängte Nachrichten werden genannt, nicht geöffnet.
/// </summary>
internal static class MsgLeser
{
    private const string Eigenschaft = "__substg1.0_";

    /// <summary>Text der Eigenschaft; Unicode (001F) oder in der Codepage der Nachricht (001E).</summary>
    private static string? Text(Behaelter b, Eintrag ort, string kennung, int codepage)
    {
        if (b.Strom(ort, Eigenschaft + kennung + "001F") is { } breit)
        {
            return Encoding.Unicode.GetString(breit).TrimEnd('\0');
        }
        return b.Strom(ort, Eigenschaft + kennung + "001E") is { } schmal ? (Zeichensatz.Zu(codepage) is { } e ? e.GetString(schmal) : Zeichensatz.Lesen(schmal, null)).TrimEnd('\0') : null;
    }

    /// <summary>Feste Eigenschaften (Zahlen, Zeiten) stehen gesammelt in einem Strom: Kennung und Art, Merkmale, 8 Bytes Wert.</summary>
    private static long? Fest(Behaelter b, Eintrag ort, uint marke, int kopf)
    {
        if (b.Strom(ort, "__properties_version1.0") is not { } p)
        {
            return null;
        }
        for (var i = kopf; i + 16 <= p.Length; i += 16)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(i)) == marke)
            {
                return BinaryPrimitives.ReadInt64LittleEndian(p.AsSpan(i + 8));
            }
        }
        return null;
    }

    public static Rohdokument Lesen(byte[] datei)
    {
        if (Behaelter.Oeffnen(datei) is not { } b || b.Strom(b.Wurzel, "__properties_version1.0") is null)
        {
            return new(Rohbefund.Beschaedigt, 0, []);
        }
        var w = b.Wurzel;
        var codepage = (int)(Fest(b, w, 0x3FFD0003, 32) ?? 1252) & 0xFFFF;
        if (Text(b, w, "001A", codepage) is { } klasse && klasse.Contains("SMIME", StringComparison.OrdinalIgnoreCase) && !klasse.EndsWith("MultipartSigned", StringComparison.OrdinalIgnoreCase))
        {
            return new(Rohbefund.Geschuetzt, 0, []);
        }
        // Die Kopfzeilen des Transports kennen die echte Adresse; im eigenen Haus steht statt ihrer ein Verzeichnispfad.
        var transport = Text(b, w, "007D", codepage);
        var (kopfname, kopfadresse) = MimeLeser.Absender(Kopfzeile(transport, "from"));
        var adresse = new[] { Text(b, w, "5D01", codepage), Text(b, w, "0C1F", codepage), kopfadresse }.FirstOrDefault(a => a?.Contains('@', StringComparison.Ordinal) == true);

        var gekuerzt = false;
        IReadOnlyList<Rohzeile> zeilen = [];
        var html = b.Strom(w, Eigenschaft + "10130102") is { } roh
            ? (Fest(b, w, 0x3FDE0003, 32) is { } cp && Zeichensatz.Zu((int)cp & 0xFFFF) is { } satz ? satz.GetString(roh) : Zeichensatz.LesenHtml(roh, null))
            : Text(b, w, "1013", codepage);
        var text = Text(b, w, "1000", codepage);
        var mitTabelle = false;
        if (html is not null)
        {
            (zeilen, gekuerzt, mitTabelle) = HtmlZeilen.Lesen(html);
        }
        if (!mitTabelle && !string.IsNullOrWhiteSpace(text))
        {
            (zeilen, gekuerzt) = MimeLeser.Textzeilen(text);
        }
        var anhaenge = Anhangsorte(b);
        return new(Rohbefund.Gelesen, 0, [], Mail: new(Text(b, w, "0037", codepage), kopfname ?? Text(b, w, "0C1A", codepage), adresse,
            MimeLeser.Tag(Kopfzeile(transport, "date")) ?? Zeitpunkt(Fest(b, w, 0x00390040, 32) ?? Fest(b, w, 0x0E060040, 32)), zeilen,
            [.. anhaenge.Take(Rohgrenzen.MaxAnhaenge).Select((a, i) => Anhang(b, a, i, codepage))],
            NurFormatiert: zeilen.Count == 0 && b.Finde(w, Eigenschaft + "10090102") is not null, Gekuerzt: gekuerzt || anhaenge.Count > Rohgrenzen.MaxAnhaenge));
    }

    public static byte[]? Anhang(byte[] datei, int nummer) =>
        Behaelter.Oeffnen(datei) is { } b && Anhangsorte(b) is var orte && nummer <= orte.Count ? b.Strom(orte[nummer - 1], Eigenschaft + "37010102") : null;

    private static List<Eintrag> Anhangsorte(Behaelter b) =>
        [.. b.Kinder(b.Wurzel).Where(e => e.IstOrdner && e.Name.StartsWith("__attach_version1.0_", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)];

    private static Rohanhang Anhang(Behaelter b, Eintrag ort, int stelle, int codepage)
    {
        var name = Text(b, ort, "3707", codepage) ?? Text(b, ort, "3704", codepage) ?? Text(b, ort, "3001", codepage);
        var art = Text(b, ort, "370E", codepage);
        var inhalt = b.Finde(ort, Eigenschaft + "37010102");
        // Methode 5: eine Nachricht im eigenen Format; sie hat keine Bytes, die sich als Datei ablegen ließen.
        var bild = name is not null && (name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase));
        return new(stelle + 1, inhalt is null ? (name ?? "Angehängte Mail") + " (Outlook-Element)" : name, art, inhalt?.Groesse ?? 0, inhalt is not null && bild && Text(b, ort, "3712", codepage) is { Length: > 0 });
    }

    private static string? Kopfzeile(string? transport, string name)
    {
        if (transport is null)
        {
            return null;
        }
        string? wert = null;
        foreach (var zeile in transport.ReplaceLineEndings("\n").Split('\n', 2000))
        {
            if (wert is not null)
            {
                if (zeile.Length > 0 && zeile[0] is ' ' or '\t' && wert.Length < 2000)
                {
                    wert += " " + zeile.Trim();
                    continue;
                }
                return wert;
            }
            if (zeile.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))
            {
                wert = zeile[(name.Length + 1)..].Trim();
            }
        }
        return wert;
    }

    /// <summary>In UTC; den Tag nach der Uhr des Betriebs bestimmt das Modul, hier im Leseprozess gibt es keine Zeitzonen.</summary>
    private static string? Zeitpunkt(long? dateizeit)
    {
        if (dateizeit is not > 0)
        {
            return null;
        }
        try
        {
            return DateTime.FromFileTimeUtc(dateizeit.Value).ToString("yyyy-MM-dd'T'HH:mm'Z'", CultureInfo.InvariantCulture);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    internal sealed record Eintrag(int Nummer, string Name, bool IstOrdner, int Kind, int Beginn, long Groesse);

    /// <summary>
    /// Verbunddatei (Compound File Binary): Sektoren, verkettet über eine Zuordnungstabelle. Ketten und Verzeichnis können in einer böswilligen Datei im
    /// Kreis laufen; jede Schleife ist deshalb durch die Zahl der Sektoren bzw. Einträge begrenzt.
    /// </summary>
    internal sealed class Behaelter
    {
        private const int MaxEintraege = 20_000;
        private const uint KetteEnde = 0xFFFFFFFE;

        private readonly byte[] _datei;
        private readonly int _sektor;
        private readonly int _kleingrenze;
        private readonly List<uint> _fat = [];
        private readonly uint[] _klein;
        private readonly byte[] _kleinstrom;
        private readonly (Eintrag Eintrag, int Links, int Rechts)[] _verzeichnis;

        public Eintrag Wurzel => _verzeichnis[0].Eintrag;

        public static Behaelter? Oeffnen(byte[] datei)
        {
            try
            {
                return new(datei);
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException)
            {
                return null;
            }
        }

        private Behaelter(byte[] datei)
        {
            _datei = datei;
            if (datei.Length < 1024 || !datei.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]))
            {
                throw new InvalidDataException();
            }
            var groesse = Kurz(30);
            if (groesse is not (9 or 12) || Kurz(32) != 6)
            {
                throw new InvalidDataException();
            }
            _sektor = 1 << groesse;
            _kleingrenze = (int)Math.Min(1 << 20, Lang(56));
            // Zuordnungstabelle: 109 Einträge im Kopf, weitere in einer eigenen Kette.
            var tabellen = new List<uint>();
            for (var i = 0; i < 109; i++)
            {
                tabellen.Add(Lang(76 + (4 * i)));
            }
            var (weiter, hoechstens) = (Lang(68), datei.Length / _sektor);
            for (var n = 0; weiter < KetteEnde - 3 && n < hoechstens; n++)
            {
                var ort = Ort(weiter);
                for (var i = 0; i < (_sektor / 4) - 1; i++)
                {
                    tabellen.Add(Lang(ort + (4 * i)));
                }
                weiter = Lang(ort + _sektor - 4);
            }
            foreach (var t in tabellen.Where(t => t < KetteEnde - 3).Take(hoechstens))
            {
                var ort = Ort(t);
                for (var i = 0; i < _sektor / 4; i++)
                {
                    _fat.Add(Lang(ort + (4 * i)));
                }
            }
            var verzeichnis = Kette(Lang(48), long.MaxValue);
            _verzeichnis = [.. Enumerable.Range(0, Math.Min(MaxEintraege, verzeichnis.Length / 128)).Select(i => Eintraege(verzeichnis.AsSpan(i * 128, 128), i))];
            if (_verzeichnis.Length == 0)
            {
                throw new InvalidDataException();
            }
            var kleintabelle = Kette(Lang(60), long.MaxValue);
            _klein = [.. Enumerable.Range(0, kleintabelle.Length / 4).Select(i => BinaryPrimitives.ReadUInt32LittleEndian(kleintabelle.AsSpan(i * 4)))];
            _kleinstrom = Kette((uint)Wurzel.Beginn, Wurzel.Groesse);
        }

        private static (Eintrag, int, int) Eintraege(ReadOnlySpan<byte> e, int nummer)
        {
            var laenge = Math.Clamp(BinaryPrimitives.ReadUInt16LittleEndian(e[64..]) - 2, 0, 62);
            int Zahl(ReadOnlySpan<byte> s, int stelle) => BinaryPrimitives.ReadInt32LittleEndian(s[stelle..]);
            return (new(nummer, Encoding.Unicode.GetString(e[..laenge]), e[66] is 1 or 5, Zahl(e, 76), Zahl(e, 116), BinaryPrimitives.ReadUInt32LittleEndian(e[120..])), Zahl(e, 68), Zahl(e, 72));
        }

        public List<Eintrag> Kinder(Eintrag ordner)
        {
            var gefunden = new List<Eintrag>();
            var gesehen = new HashSet<int>();
            var offen = new Stack<int>([ordner.Kind]);
            while (offen.TryPop(out var i))
            {
                if (i < 0 || i >= _verzeichnis.Length || !gesehen.Add(i))
                {
                    continue;
                }
                var (e, links, rechts) = _verzeichnis[i];
                gefunden.Add(e);
                offen.Push(links);
                offen.Push(rechts);
            }
            return gefunden;
        }

        public Eintrag? Finde(Eintrag ordner, string name) => Kinder(ordner).Find(e => !e.IstOrdner && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

        public byte[]? Strom(Eintrag ordner, string name) => Finde(ordner, name) is { } e ? e.Groesse < _kleingrenze ? Kleine((uint)e.Beginn, e.Groesse) : Kette((uint)e.Beginn, e.Groesse) : null;

        private ushort Kurz(int stelle) => BinaryPrimitives.ReadUInt16LittleEndian(_datei.AsSpan(stelle));

        private uint Lang(int stelle) => BinaryPrimitives.ReadUInt32LittleEndian(_datei.AsSpan(stelle));

        private int Ort(uint sektor) => checked((int)((sektor + 1L) * _sektor));

        /// <summary>Inhalt einer Kette; bricht sie ab oder läuft sie im Kreis, bleibt es bei dem, was da ist.</summary>
        private byte[] Kette(uint beginn, long groesse)
        {
            using var aus = new MemoryStream();
            var hoechstens = (_datei.Length / _sektor) + 1;
            for (var n = 0; beginn < KetteEnde - 3 && n < hoechstens && aus.Length < groesse; n++)
            {
                var ort = Ort(beginn);
                if (ort >= _datei.Length)
                {
                    break;
                }
                aus.Write(_datei, ort, Math.Min(_sektor, _datei.Length - ort));
                beginn = beginn < _fat.Count ? _fat[(int)beginn] : KetteEnde;
            }
            var b = aus.ToArray();
            return b.Length > groesse ? b[..(int)groesse] : b;
        }

        private byte[] Kleine(uint beginn, long groesse)
        {
            using var aus = new MemoryStream();
            for (var n = 0; beginn < _klein.Length && n < _klein.Length && aus.Length < groesse; n++)
            {
                var ort = beginn * 64L;
                if (ort + 64 > _kleinstrom.Length)
                {
                    break;
                }
                aus.Write(_kleinstrom, (int)ort, 64);
                beginn = _klein[beginn];
            }
            var b = aus.ToArray();
            return b.Length > groesse ? b[..(int)groesse] : b;
        }
    }
}
