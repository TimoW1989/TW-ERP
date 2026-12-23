using System.Buffers.Binary;
using System.IO.Compression;

namespace TwErp.Druck.Domain;

/// <summary>
/// Nimmt ein hochgeladenes Logo an. Fremder Inhalt: Entschieden wird nach dem Inhalt, nie nach dem Namen; Maße stehen fest, bevor etwas entpackt
/// wird, und entpackt wird höchstens so viel, wie die Maße verlangen. Ein PNG wird aus seinen Bildpunkten neu geschrieben, ein JPEG verliert alle
/// Zusatzangaben (Ort, Kamera, Vorschaubild). Nur diese Fassung wird gespeichert.
/// </summary>
internal static class Logoleser
{
    public const int MaxBytes = 1024 * 1024;
    public const int MaxKante = 2000;
    public const int MaxPunkte = 2_000_000;

    private static ReadOnlySpan<byte> PngKennung => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Logo oder Meldung.</summary>
    public static (Logo? Logo, string? Fehler) Lesen(byte[] datei)
    {
        if (datei.Length == 0)
        {
            return (null, "Die Datei ist leer.");
        }
        if (datei.Length > MaxBytes)
        {
            return (null, "Das Logo ist größer als 1 MB.");
        }
        try
        {
            return datei.AsSpan().StartsWith(PngKennung) ? (Png(datei), null)
                : datei.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? (Jpeg(datei), null)
                : (null, "Nur PNG oder JPEG.");
        }
        catch (LogofehlerException e)
        {
            return (null, e.Message);
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentOutOfRangeException or IndexOutOfRangeException or EndOfStreamException)
        {
            return (null, "Die Bilddatei ist beschädigt.");
        }
    }

    private static void Masse(long breite, long hoehe)
    {
        if (breite < 1 || hoehe < 1)
        {
            throw new LogofehlerException("Die Bilddatei ist beschädigt.");
        }
        if (breite > MaxKante || hoehe > MaxKante || breite * hoehe > MaxPunkte)
        {
            throw new LogofehlerException($"Das Logo hat {breite} × {hoehe} Bildpunkte. Höchstens {MaxKante} je Seite und {MaxPunkte / 1_000_000} Millionen insgesamt; mehr zeigt der Druck nicht.");
        }
    }

    // ---- PNG ----

    private static Logo Png(ReadOnlySpan<byte> d)
    {
        int breite = 0, hoehe = 0, tiefe = 0, farbart = -1;
        byte[] palette = [];
        byte[] deckung = [];
        using var gepackt = new MemoryStream();
        var ende = false;
        for (var i = PngKennung.Length; !ende;)
        {
            var laenge = BinaryPrimitives.ReadUInt32BigEndian(d[i..]);
            if (laenge > d.Length - i - 12)
            {
                throw new InvalidDataException();
            }
            var art = System.Text.Encoding.ASCII.GetString(d.Slice(i + 4, 4));
            var inhalt = d.Slice(i + 8, (int)laenge);
            if (Crc(d.Slice(i + 4, 4 + (int)laenge)) != BinaryPrimitives.ReadUInt32BigEndian(d[(i + 8 + (int)laenge)..]) || (farbart < 0) != (art == "IHDR"))
            {
                throw new InvalidDataException();
            }
            switch (art)
            {
                case "IHDR":
                    Masse(BinaryPrimitives.ReadUInt32BigEndian(inhalt), BinaryPrimitives.ReadUInt32BigEndian(inhalt[4..]));
                    breite = (int)BinaryPrimitives.ReadUInt32BigEndian(inhalt);
                    hoehe = (int)BinaryPrimitives.ReadUInt32BigEndian(inhalt[4..]);
                    (tiefe, farbart) = (inhalt[8], inhalt[9]);
                    if (inhalt[12] != 0)
                    {
                        throw new LogofehlerException("Verschachtelte PNG-Dateien (Interlace) bitte ohne diese Option speichern.");
                    }
                    if (inhalt[10] != 0 || inhalt[11] != 0 || !Zulaessig(farbart, tiefe))
                    {
                        throw new InvalidDataException();
                    }
                    break;
                case "PLTE":
                    palette = inhalt.ToArray();
                    break;
                case "tRNS":
                    deckung = inhalt.ToArray();
                    break;
                case "IDAT":
                    gepackt.Write(inhalt);
                    break;
                case "IEND":
                    ende = true;
                    break;
                default:
                    // Großbuchstabe vorn heißt „zum Lesen nötig“.
                    if (char.IsAsciiLetterUpper(art[0]))
                    {
                        throw new InvalidDataException();
                    }
                    break;
            }
            i += 12 + (int)laenge;
        }
        if (farbart == 3 && (palette.Length == 0 || palette.Length % 3 != 0))
        {
            throw new InvalidDataException();
        }
        return new(PngSchreiben(Bildpunkte(gepackt, breite, hoehe, tiefe, farbart, palette, deckung), breite, hoehe), true, breite, hoehe);
    }

    private static bool Zulaessig(int farbart, int tiefe) => farbart switch
    {
        0 => tiefe is 1 or 2 or 4 or 8 or 16,
        3 => tiefe is 1 or 2 or 4 or 8,
        2 or 4 or 6 => tiefe is 8 or 16,
        _ => false,
    };

    /// <summary>Entpackt zeilenweise, macht die Zeilenfilter rückgängig und rechnet Transparenz auf weißes Papier. Ergebnis: RGB je Bildpunkt.</summary>
    private static byte[] Bildpunkte(MemoryStream gepackt, int breite, int hoehe, int tiefe, int farbart, byte[] palette, byte[] deckung)
    {
        var kanaele = farbart switch { 0 or 3 => 1, 4 => 2, 2 => 3, _ => 4 };
        var jePunkt = Math.Max(1, kanaele * tiefe / 8);
        var zeile = new byte[((breite * kanaele * tiefe) + 7) / 8];
        var vorige = new byte[zeile.Length];
        var ziel = new byte[breite * hoehe * 3];
        gepackt.Position = 0;
        using var strom = new ZLibStream(gepackt, CompressionMode.Decompress);
        for (var y = 0; y < hoehe; y++)
        {
            var filter = strom.ReadByte();
            strom.ReadExactly(zeile);
            Entfiltern(filter, zeile, vorige, jePunkt);
            for (var x = 0; x < breite; x++)
            {
                Punkt(zeile, x, tiefe, farbart, kanaele, palette, deckung, ziel.AsSpan(((y * breite) + x) * 3, 3));
            }
            (zeile, vorige) = (vorige, zeile);
        }
        return ziel;
    }

    private static void Entfiltern(int filter, byte[] zeile, byte[] vorige, int jePunkt)
    {
        if (filter is < 0 or > 4)
        {
            throw new InvalidDataException();
        }
        for (var i = 0; i < zeile.Length; i++)
        {
            int links = i >= jePunkt ? zeile[i - jePunkt] : 0;
            int oben = vorige[i];
            int linksOben = i >= jePunkt ? vorige[i - jePunkt] : 0;
            zeile[i] += (byte)(filter switch
            {
                1 => links,
                2 => oben,
                3 => (links + oben) / 2,
                4 => Paeth(links, oben, linksOben),
                _ => 0,
            });
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var (pa, pb, pc) = (Math.Abs(p - a), Math.Abs(p - b), Math.Abs(p - c));
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static void Punkt(byte[] zeile, int x, int tiefe, int farbart, int kanaele, byte[] palette, byte[] deckung, Span<byte> ziel)
    {
        int Kanal(int k) => tiefe switch
        {
            16 => zeile[((x * kanaele) + k) * 2],
            8 => zeile[(x * kanaele) + k],
            _ => (zeile[x * tiefe / 8] >> (8 - tiefe - (x * tiefe % 8))) & ((1 << tiefe) - 1),
        };
        // Durchsichtige Farbe aus tRNS (je Kanal zwei Byte); bei 16 Bit genügt das höherwertige.
        bool IstDurchsichtig(int k) => deckung.Length >= (k + 1) * 2 && Kanal(k) == (tiefe == 16 ? deckung[k * 2] : deckung[(k * 2) + 1]);

        int r, g, b, a = 255;
        if (farbart == 3)
        {
            var nr = Kanal(0);
            if ((nr * 3) + 2 >= palette.Length)
            {
                throw new InvalidDataException();
            }
            (r, g, b) = (palette[nr * 3], palette[(nr * 3) + 1], palette[(nr * 3) + 2]);
            a = nr < deckung.Length ? deckung[nr] : 255;
        }
        else if (farbart is 0 or 4)
        {
            r = g = b = tiefe < 8 ? Kanal(0) * 255 / ((1 << tiefe) - 1) : Kanal(0);
            a = farbart == 4 ? Kanal(1) : IstDurchsichtig(0) ? 0 : 255;
        }
        else
        {
            (r, g, b) = (Kanal(0), Kanal(1), Kanal(2));
            a = farbart == 6 ? Kanal(3) : IstDurchsichtig(0) && IstDurchsichtig(1) && IstDurchsichtig(2) ? 0 : 255;
        }
        ziel[0] = AufWeiss(r, a);
        ziel[1] = AufWeiss(g, a);
        ziel[2] = AufWeiss(b, a);
    }

    private static byte AufWeiss(int farbe, int deckung) => (byte)(((farbe * deckung) + (255 * (255 - deckung)) + 127) / 255);

    /// <summary>PNG mit 8 Bit je Farbe ohne Transparenz und ohne Zusatzangaben.</summary>
    internal static byte[] PngSchreiben(byte[] rgb, int breite, int hoehe)
    {
        using var ziel = new MemoryStream();
        ziel.Write(PngKennung);
        var kopf = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(kopf, breite);
        BinaryPrimitives.WriteInt32BigEndian(kopf.AsSpan(4), hoehe);
        (kopf[8], kopf[9]) = (8, 2);
        Abschnitt(ziel, "IHDR", kopf);
        using var gepackt = new MemoryStream();
        using (var strom = new ZLibStream(gepackt, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (var y = 0; y < hoehe; y++)
            {
                strom.WriteByte(0);
                strom.Write(rgb, y * breite * 3, breite * 3);
            }
        }
        Abschnitt(ziel, "IDAT", gepackt.ToArray());
        Abschnitt(ziel, "IEND", []);
        return ziel.ToArray();
    }

    private static void Abschnitt(MemoryStream ziel, string art, byte[] inhalt)
    {
        Span<byte> zahl = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(zahl, inhalt.Length);
        ziel.Write(zahl);
        byte[] teil = [.. System.Text.Encoding.ASCII.GetBytes(art), .. inhalt];
        ziel.Write(teil);
        BinaryPrimitives.WriteUInt32BigEndian(zahl, Crc(teil));
        ziel.Write(zahl);
    }

    private static uint Crc(ReadOnlySpan<byte> daten)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in daten)
        {
            c ^= b;
            for (var i = 0; i < 8; i++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
        }
        return c ^ 0xFFFFFFFFu;
    }

    // ---- JPEG ----

    /// <summary>Prüft den Aufbau und übernimmt nur, was zum Bild gehört. Die Bilddaten selbst liest erst der PDF-Betrachter.</summary>
    private static Logo Jpeg(ReadOnlySpan<byte> d)
    {
        using var ziel = new MemoryStream(d.Length);
        ziel.Write(d[..2]);
        int breite = 0, hoehe = 0;
        var i = 2;
        while (true)
        {
            if (d[i] != 0xFF)
            {
                throw new InvalidDataException();
            }
            var art = d[i + 1];
            if (art == 0xFF)
            {
                i++; // Füllbyte
                continue;
            }
            if (art is 0xD9 or 0x00 or 0x01 or (>= 0xD0 and <= 0xD8))
            {
                throw new InvalidDataException(); // Ende oder Bilddaten vor dem Bildkopf
            }
            var laenge = BinaryPrimitives.ReadUInt16BigEndian(d[(i + 2)..]);
            if (laenge < 2)
            {
                throw new InvalidDataException();
            }
            var abschnitt = d.Slice(i, 2 + laenge);
            var istBildkopf = art is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC);
            if (istBildkopf)
            {
                if (art is not (0xC0 or 0xC1 or 0xC2) || abschnitt[4] != 8 || breite != 0)
                {
                    throw new LogofehlerException("Diese JPEG-Art wird nicht unterstützt. Bitte als gewöhnliches JPEG oder PNG speichern.");
                }
                (hoehe, breite) = (BinaryPrimitives.ReadUInt16BigEndian(abschnitt[5..]), BinaryPrimitives.ReadUInt16BigEndian(abschnitt[7..]));
                Masse(breite, hoehe);
                if (abschnitt[9] is not (1 or 3))
                {
                    throw new LogofehlerException("JPEG mit Druckfarben (CMYK) bitte in RGB umwandeln.");
                }
            }
            // Tabellen (Quantisierung, Huffman, Neustart) und Köpfe bleiben. Von den Zusatzangaben nur Adobes Farbkennung: ohne sie stimmen die Farben nicht.
            if (istBildkopf || art is 0xC4 or 0xDB or 0xDD or 0xDA || (art == 0xEE && laenge == 14 && abschnitt[4..].StartsWith("Adobe"u8)))
            {
                ziel.Write(abschnitt);
            }
            else if (art is not (>= 0xE0 and <= 0xEF or 0xFE))
            {
                throw new InvalidDataException();
            }
            i += 2 + laenge;
            if (art != 0xDA)
            {
                continue;
            }
            if (breite == 0)
            {
                throw new InvalidDataException();
            }
            // Bilddaten bis zum nächsten echten Abschnitt; FF 00 und Neustartmarken gehören dazu.
            var ab = i;
            while (d[i] != 0xFF || d[i + 1] is 0x00 or (>= 0xD0 and <= 0xD7))
            {
                i++;
            }
            ziel.Write(d[ab..i]);
            if (d[i + 1] == 0xD9)
            {
                ziel.Write(d.Slice(i, 2));
                return new(ziel.ToArray(), false, breite, hoehe); // Was dahinter hängt, entfällt.
            }
        }
    }

    private sealed class LogofehlerException(string meldung) : Exception(meldung);
}
