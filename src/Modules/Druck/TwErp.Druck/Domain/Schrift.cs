using System.Buffers.Binary;
using System.Reflection;

namespace TwErp.Druck.Domain;

/// <summary>Ein Zeichenbereich einer Schrift (TrueType): welche Zeichen es gibt und wie breit sie sind.</summary>
internal sealed class Schriftdatei
{
    private readonly Dictionary<char, double> _breiten = [];

    public Schriftdatei(string name, byte[] ttf)
    {
        Name = name;
        Ttf = ttf;
        var kopf = Tabelle("head");
        var einheiten = (double)BinaryPrimitives.ReadUInt16BigEndian(kopf[18..]);
        var anzahlBreiten = BinaryPrimitives.ReadUInt16BigEndian(Tabelle("hhea")[34..]);
        var masse = Tabelle("hmtx");
        foreach (var (zeichen, glyphe) in Zeichentabelle())
        {
            _breiten[zeichen] = BinaryPrimitives.ReadUInt16BigEndian(masse[(4 * Math.Min(glyphe, anzahlBreiten - 1))..]) / einheiten;
        }
    }

    public string Name { get; }

    public byte[] Ttf { get; }

    public bool Hat(char zeichen) => _breiten.ContainsKey(zeichen);

    /// <summary>Breite bei Schriftgröße 1.</summary>
    public double Breite(char zeichen) => _breiten[zeichen];

    private ReadOnlySpan<byte> Tabelle(string kennung)
    {
        var d = Ttf.AsSpan();
        var anzahl = BinaryPrimitives.ReadUInt16BigEndian(d[4..]);
        for (var i = 0; i < anzahl; i++)
        {
            var eintrag = d[(12 + (16 * i))..];
            if (System.Text.Encoding.ASCII.GetString(eintrag[..4]) == kennung)
            {
                return d.Slice((int)BinaryPrimitives.ReadUInt32BigEndian(eintrag[8..]), (int)BinaryPrimitives.ReadUInt32BigEndian(eintrag[12..]));
            }
        }
        throw new InvalidOperationException($"Schrift {Name}: Tabelle {kennung} fehlt.");
    }

    /// <summary>Zeichen und Glyphen aus der Windows-Unicode-Tabelle (Format 4).</summary>
    private Dictionary<char, int> Zeichentabelle()
    {
        var c = Tabelle("cmap");
        var anzahl = BinaryPrimitives.ReadUInt16BigEndian(c[2..]);
        for (var i = 0; i < anzahl; i++)
        {
            var e = c[(4 + (8 * i))..];
            var t = c[(int)BinaryPrimitives.ReadUInt32BigEndian(e[4..])..];
            if (BinaryPrimitives.ReadUInt16BigEndian(e) == 3 && BinaryPrimitives.ReadUInt16BigEndian(e[2..]) == 1 && BinaryPrimitives.ReadUInt16BigEndian(t) == 4)
            {
                return Format4(t);
            }
        }
        throw new InvalidOperationException($"Schrift {Name}: keine Unicode-Zeichentabelle.");
    }

    private static Dictionary<char, int> Format4(ReadOnlySpan<byte> t)
    {
        var ergebnis = new Dictionary<char, int>();
        var doppelt = BinaryPrimitives.ReadUInt16BigEndian(t[6..]);
        for (var s = 0; s < doppelt; s += 2)
        {
            var ende = BinaryPrimitives.ReadUInt16BigEndian(t[(14 + s)..]);
            var anfang = BinaryPrimitives.ReadUInt16BigEndian(t[(16 + doppelt + s)..]);
            var versatz = BinaryPrimitives.ReadUInt16BigEndian(t[(16 + (2 * doppelt) + s)..]);
            var ort = 16 + (3 * doppelt) + s;
            var bereich = BinaryPrimitives.ReadUInt16BigEndian(t[ort..]);
            for (int z = anfang; z <= ende && z < 0xFFFF; z++)
            {
                var g = bereich == 0 ? z : BinaryPrimitives.ReadUInt16BigEndian(t[(ort + bereich + (2 * (z - anfang)))..]);
                g = bereich != 0 && g == 0 ? 0 : (g + versatz) & 0xFFFF;
                if (g != 0)
                {
                    ergebnis[(char)z] = g;
                }
            }
        }
        return ergebnis;
    }
}

/// <summary>Schriftschnitt des Belegs; ein Zeichen kommt aus dem ersten Bereich, der es enthält (Latein, Mittel-/Osteuropa, Griechisch, Kyrillisch).</summary>
internal sealed class Schrift
{
    public static Schrift Normal { get; } = new(400);

    public static Schrift Fett { get; } = new(600);

    private Schrift(int staerke) => Bereiche = [Laden($"latin-{staerke}"), Laden($"latin-ext-{staerke}"), Laden($"greek-{staerke}"), Laden($"cyrillic-{staerke}")];

    public IReadOnlyList<Schriftdatei> Bereiche { get; }

    public Schriftdatei? Fuer(char zeichen)
    {
        foreach (var b in Bereiche)
        {
            if (b.Hat(zeichen))
            {
                return b;
            }
        }
        return null;
    }

    /// <summary>Breite in Punkt; unbekannte Zeichen kommen nach <see cref="Belegsatz.Saeubern"/> nicht mehr vor.</summary>
    public double Breite(ReadOnlySpan<char> text, double groesse)
    {
        var summe = 0d;
        foreach (var z in text)
        {
            summe += Fuer(z)?.Breite(z) ?? 0;
        }
        return summe * groesse;
    }

    private static Schriftdatei Laden(string name)
    {
        using var strom = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".ttf") ?? throw new InvalidOperationException($"Schrift {name} fehlt.");
        using var puffer = new MemoryStream();
        strom.CopyTo(puffer);
        return new(name, puffer.ToArray());
    }
}
