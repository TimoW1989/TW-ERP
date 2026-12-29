namespace TwErp.Druck.Domain;

/// <summary>
/// QR-Code nach ISO/IEC 18004 für kurze Schlüssel: Zeichensatz „alphanumerisch“, höchste Fehlerkorrektur H (rund 30 % der Fläche dürfen fehlen), Größe 1 bis 4. Mehr braucht kein Etikett, und eine
/// Bibliothek nur dafür wäre eine Abhängigkeit mehr.
/// </summary>
internal static class Qrcode
{
    private const string Zeichen = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";

    /// <summary>Je Größe: Zeichen, die hineinpassen, Blöcke, Nutz- und Korrekturworte je Block.</summary>
    private static readonly (int Fasst, int Bloecke, int Daten, int Korrektur)[] Groessen = [(10, 1, 9, 17), (20, 1, 16, 28), (35, 2, 13, 22), (50, 4, 9, 16)];

    /// <summary>Dunkle Felder, Zeile zuerst; ohne Ruhezone.</summary>
    public static bool[,] Erzeugen(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        var version = Array.FindIndex(Groessen, g => text.Length <= g.Fasst) + 1;
        if (version == 0 || text.Any(z => !Zeichen.Contains(z)))
        {
            throw new ArgumentException($"„{text}“ passt nicht in den Code: höchstens 50 Großbuchstaben, Ziffern und Bindestriche.", nameof(text));
        }
        var bits = Verschraenkt(Daten(text, version), version);
        var seite = 17 + (4 * version);
        var (grund, fest) = Muster(version, seite);
        Fuellen(grund, fest, bits, seite);
        return Enumerable.Range(0, 8).Select(m => Maskiert(grund, fest, m, seite)).MinBy(Strafe)!;
    }

    private static byte[] Daten(string text, int version)
    {
        var (_, bloecke, daten, _) = Groessen[version - 1];
        var ziel = new List<bool>();
        void Schreibe(int wert, int laenge)
        {
            for (var i = laenge - 1; i >= 0; i--)
            {
                ziel.Add((wert >> i & 1) == 1);
            }
        }
        Schreibe(0b0010, 4);
        Schreibe(text.Length, 9);
        for (var i = 0; i < text.Length; i += 2)
        {
            if (i + 1 < text.Length)
            {
                Schreibe((Zeichen.IndexOf(text[i], StringComparison.Ordinal) * 45) + Zeichen.IndexOf(text[i + 1], StringComparison.Ordinal), 11);
            }
            else
            {
                Schreibe(Zeichen.IndexOf(text[i], StringComparison.Ordinal), 6);
            }
        }
        var platz = bloecke * daten * 8;
        Schreibe(0, Math.Min(4, platz - ziel.Count));
        Schreibe(0, (8 - (ziel.Count % 8)) % 8);
        for (var fuell = 0xEC; ziel.Count < platz; fuell ^= 0xEC ^ 0x11)
        {
            Schreibe(fuell, 8);
        }
        return [.. ziel.Chunk(8).Select(b => (byte)b.Aggregate(0, (w, x) => (w << 1) | (x ? 1 : 0)))];
    }

    /// <summary>Nutz- und Korrekturworte der Blöcke im Wechsel, damit ein Fleck keinen Block ganz trifft.</summary>
    private static List<bool> Verschraenkt(byte[] daten, int version)
    {
        var (_, _, je, korrektur) = Groessen[version - 1];
        var bloecke = daten.Chunk(je).ToArray();
        var pruefung = Array.ConvertAll(bloecke, b => Korrektur(b, korrektur));
        List<byte> folge = [.. Enumerable.Range(0, je).SelectMany(i => bloecke.Select(b => b[i])), .. Enumerable.Range(0, korrektur).SelectMany(i => pruefung.Select(b => b[i]))];
        return [.. folge.SelectMany(w => Enumerable.Range(0, 8).Select(i => (w >> (7 - i) & 1) == 1))];
    }

    /// <summary>Rest der Teilung durch das Erzeugerpolynom (Reed-Solomon über GF(256), 0x11D).</summary>
    internal static byte[] Korrektur(byte[] daten, int anzahl)
    {
        var teiler = new byte[anzahl];
        teiler[^1] = 1;
        byte wurzel = 1;
        for (var i = 0; i < anzahl; i++)
        {
            for (var j = 0; j < anzahl; j++)
            {
                teiler[j] = (byte)(Mal(teiler[j], wurzel) ^ (j + 1 < anzahl ? teiler[j + 1] : 0));
            }
            wurzel = Mal(wurzel, 2);
        }
        var rest = new byte[anzahl];
        foreach (var d in daten)
        {
            var faktor = (byte)(d ^ rest[0]);
            Array.Copy(rest, 1, rest, 0, anzahl - 1);
            rest[^1] = 0;
            for (var j = 0; j < anzahl; j++)
            {
                rest[j] ^= Mal(teiler[j], faktor);
            }
        }
        return rest;
    }

    private static byte Mal(byte a, byte b)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= (b >> i & 1) * a;
        }
        return (byte)z;
    }

    private static (bool[,] Grund, bool[,] Fest) Muster(int version, int seite)
    {
        var (grund, fest) = (new bool[seite, seite], new bool[seite, seite]);
        void Setze(int z, int s, bool dunkel)
        {
            if (z >= 0 && s >= 0 && z < seite && s < seite)
            {
                (grund[z, s], fest[z, s]) = (dunkel, true);
            }
        }
        for (var i = 0; i < seite; i++)
        {
            Setze(6, i, i % 2 == 0);
            Setze(i, 6, i % 2 == 0);
        }
        foreach (var (mz, ms) in new[] { (3, 3), (3, seite - 4), (seite - 4, 3) })
        {
            for (var z = -4; z <= 4; z++)
            {
                for (var s = -4; s <= 4; s++)
                {
                    var abstand = Math.Max(Math.Abs(z), Math.Abs(s));
                    Setze(mz + z, ms + s, abstand is not (2 or 4));
                }
            }
        }
        if (version > 1)
        {
            for (var z = -2; z <= 2; z++)
            {
                for (var s = -2; s <= 2; s++)
                {
                    Setze(seite - 7 + z, seite - 7 + s, Math.Max(Math.Abs(z), Math.Abs(s)) != 1);
                }
            }
        }
        // Platz für die Angaben zu Maske und Fehlerkorrektur freihalten.
        Format(0, seite, Setze);
        return (grund, fest);
    }

    private static void Format(int maske, int seite, Action<int, int, bool> setze)
    {
        // Fehlerkorrektur H trägt die Kennung 2.
        var daten = (2 << 3) | maske;
        var rest = daten;
        for (var i = 0; i < 10; i++)
        {
            rest = (rest << 1) ^ ((rest >> 9) * 0x537);
        }
        var bits = ((daten << 10) | rest) ^ 0x5412;
        bool Bit(int i) => (bits >> i & 1) == 1;
        for (var i = 0; i <= 5; i++)
        {
            setze(i, 8, Bit(i));
        }
        setze(7, 8, Bit(6));
        setze(8, 8, Bit(7));
        setze(8, 7, Bit(8));
        for (var i = 9; i < 15; i++)
        {
            setze(8, 14 - i, Bit(i));
        }
        for (var i = 0; i < 8; i++)
        {
            setze(8, seite - 1 - i, Bit(i));
        }
        for (var i = 8; i < 15; i++)
        {
            setze(seite - 15 + i, 8, Bit(i));
        }
        setze(seite - 8, 8, true);
    }

    /// <summary>In Doppelspalten von rechts, abwechselnd nach oben und unten; Restfelder bleiben hell.</summary>
    private static void Fuellen(bool[,] feld, bool[,] fest, List<bool> bits, int seite)
    {
        var i = 0;
        for (var rechts = seite - 1; rechts >= 1; rechts -= 2)
        {
            if (rechts == 6)
            {
                rechts = 5;
            }
            for (var v = 0; v < seite; v++)
            {
                for (var j = 0; j < 2; j++)
                {
                    var s = rechts - j;
                    var z = ((rechts + 1) & 2) == 0 ? seite - 1 - v : v;
                    if (!fest[z, s] && i < bits.Count)
                    {
                        feld[z, s] = bits[i++];
                    }
                }
            }
        }
    }

    private static bool[,] Maskiert(bool[,] grund, bool[,] fest, int maske, int seite)
    {
        var feld = (bool[,])grund.Clone();
        for (var z = 0; z < seite; z++)
        {
            for (var s = 0; s < seite; s++)
            {
                var kippen = maske switch
                {
                    0 => (z + s) % 2 == 0,
                    1 => z % 2 == 0,
                    2 => s % 3 == 0,
                    3 => (z + s) % 3 == 0,
                    4 => ((z / 2) + (s / 3)) % 2 == 0,
                    5 => (z * s % 2) + (z * s % 3) == 0,
                    6 => ((z * s % 2) + (z * s % 3)) % 2 == 0,
                    _ => (((z + s) % 2) + (z * s % 3)) % 2 == 0,
                };
                feld[z, s] ^= kippen && !fest[z, s];
            }
        }
        Format(maske, seite, (z, s, dunkel) => feld[z, s] = dunkel);
        return feld;
    }

    /// <summary>Strafpunkte der Norm: lange Reihen, Blöcke, sucherähnliche Folgen, Ungleichgewicht. Die Maske mit den wenigsten gewinnt.</summary>
    private static int Strafe(bool[,] feld)
    {
        var seite = feld.GetLength(0);
        var punkte = 0;
        var dunkel = 0;
        bool[] sucher = [true, false, true, true, true, false, true];
        for (var quer = 0; quer < 2; quer++)
        {
            for (var a = 0; a < seite; a++)
            {
                bool Bei(int b) => quer == 0 ? feld[a, b] : feld[b, a];
                var laenge = 1;
                for (var b = 1; b <= seite; b++)
                {
                    if (b < seite && Bei(b) == Bei(b - 1))
                    {
                        laenge++;
                        continue;
                    }
                    punkte += laenge >= 5 ? laenge - 2 : 0;
                    laenge = 1;
                }
                for (var b = 0; b + 7 <= seite; b++)
                {
                    if (!Enumerable.Range(0, 7).All(i => Bei(b + i) == sucher[i]))
                    {
                        continue;
                    }
                    bool Hell(int ab) => Enumerable.Range(ab, 4).All(i => i < 0 || i >= seite || !Bei(i));
                    punkte += (Hell(b - 4) ? 40 : 0) + (Hell(b + 7) ? 40 : 0);
                }
            }
        }
        for (var z = 0; z < seite; z++)
        {
            for (var s = 0; s < seite; s++)
            {
                dunkel += feld[z, s] ? 1 : 0;
                punkte += z + 1 < seite && s + 1 < seite && feld[z, s] == feld[z, s + 1] && feld[z, s] == feld[z + 1, s] && feld[z, s] == feld[z + 1, s + 1] ? 3 : 0;
            }
        }
        return punkte + (Math.Abs((dunkel * 20) - (seite * seite * 10)) / (seite * seite) * 10);
    }
}
