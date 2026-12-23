using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using TwErp.Druck.Domain;

namespace TwErp.Druck.Tests;

/// <summary>Hochgeladene Logos: gültige Fassungen, Grenzen, Entpackbomben und beschädigte Dateien.</summary>
public sealed class LogoTests
{
    private static readonly string[] Zusatzangaben = ["Exif", "GPS", "Geheim", "Anhang"];

    private static byte[] Abschnitt(string art, byte[] inhalt)
    {
        byte[] teil = [.. Encoding.ASCII.GetBytes(art), .. inhalt];
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(teil));
        var laenge = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(laenge, inhalt.Length);
        return [.. laenge, .. teil, .. crc];
    }

    private static uint Crc32(byte[] d)
    {
        var c = uint.MaxValue;
        foreach (var b in d)
        {
            c ^= b;
            for (var i = 0; i < 8; i++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
        }
        return ~c;
    }

    private static byte[] Gepackt(byte[] roh)
    {
        using var ziel = new MemoryStream();
        using (var z = new ZLibStream(ziel, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(roh);
        }
        return ziel.ToArray();
    }

    private static byte[] Png(int breite, int hoehe, byte tiefe, byte farbart, byte[] zeilen, byte interlace = 0, params byte[][] mehr)
    {
        var kopf = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(kopf, breite);
        BinaryPrimitives.WriteInt32BigEndian(kopf.AsSpan(4), hoehe);
        (kopf[8], kopf[9], kopf[12]) = (tiefe, farbart, interlace);
        return [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Abschnitt("IHDR", kopf), .. mehr.SelectMany(m => m), .. Abschnitt("IDAT", Gepackt(zeilen)), .. Abschnitt("IEND", [])];
    }

    /// <summary>Bildpunkte der gespeicherten Fassung, unabhängig von der eigenen Leseroutine entpackt.</summary>
    private static byte[] Punkte(Logo l)
    {
        var d = l.Inhalt.AsSpan();
        var ab = d.IndexOf("IDAT"u8);
        using var z = new ZLibStream(new MemoryStream(d.Slice(ab + 4, BinaryPrimitives.ReadInt32BigEndian(d[(ab - 4)..])).ToArray()), CompressionMode.Decompress);
        using var ziel = new MemoryStream();
        z.CopyTo(ziel);
        return ziel.ToArray();
    }

    private static Logo Gut(byte[] datei)
    {
        var (logo, fehler) = Logoleser.Lesen(datei);
        Assert.Null(fehler);
        return logo!;
    }

    private static string Fehler(byte[] datei)
    {
        var (logo, fehler) = Logoleser.Lesen(datei);
        Assert.Null(logo);
        return fehler!;
    }

    [Fact]
    public void Png_aller_Farbarten_wird_auf_Weiss_gerechnet()
    {
        Assert.Equal([0, 10, 20, 30, 40, 50, 60], Punkte(Gut(Png(2, 1, 8, 2, [0, 10, 20, 30, 40, 50, 60]))));
        // Halb durchsichtiges Schwarz wird Grau, voll durchsichtig Weiß.
        Assert.Equal([0, 127, 127, 127, 255, 255, 255], Punkte(Gut(Png(2, 1, 8, 6, [0, 0, 0, 0, 128, 0, 0, 0, 0]))));
        Assert.Equal([0, 255, 255, 255, 0, 0, 0], Punkte(Gut(Png(2, 1, 1, 0, [0, 0b1000_0000]))));
        Assert.Equal([0, 7, 7, 7], Punkte(Gut(Png(1, 1, 16, 0, [0, 7, 99]))));
        Assert.Equal([0, 100, 100, 100], Punkte(Gut(Png(1, 1, 8, 4, [0, 100, 255]))));
        Assert.Equal([0, 4, 5, 6, 255, 255, 255], Punkte(Gut(Png(2, 1, 4, 3, [0, 0x10], 0, Abschnitt("PLTE", [1, 2, 3, 4, 5, 6]), Abschnitt("tRNS", [0])))));
        Assert.Equal([0, 255, 255, 255], Punkte(Gut(Png(1, 1, 8, 2, [0, 9, 8, 7], 0, Abschnitt("tRNS", [0, 9, 0, 8, 0, 7])))));
    }

    [Fact]
    public void Png_Zeilenfilter_werden_zurueckgerechnet()
    {
        // Zeile 1: links (1), Zeile 2: oben (2), Zeile 3: Mittel (3), Zeile 4: Paeth (4); Graustufen 2 × 4.
        var punkte = Punkte(Gut(Png(2, 4, 8, 0, [1, 10, 5, 2, 1, 1, 3, 5, 0, 4, 2, 2])));
        Assert.Equal([10, 15, 11, 16, 10, 13, 12, 15], Enumerable.Range(0, 4).SelectMany(z => new[] { punkte[(z * 7) + 1], punkte[(z * 7) + 4] }));
    }

    [Fact]
    public void Zusatzangaben_verschwinden()
    {
        var logo = Gut(Png(1, 1, 8, 2, [0, 1, 2, 3], 0, Abschnitt("tEXt", Encoding.ASCII.GetBytes("Author\0Geheim")), Abschnitt("eXIf", Encoding.ASCII.GetBytes("Ort"))));
        Assert.DoesNotContain("Geheim", Encoding.Latin1.GetString(logo.Inhalt), StringComparison.Ordinal);
        Assert.Equal((true, 1, 1), (logo.Png, logo.Breite, logo.Hoehe));
    }

    [Fact]
    public void Zu_grosse_und_vorgetaeuschte_Bilder_werden_vor_dem_Entpacken_abgelehnt()
    {
        Assert.Contains("50000 × 50000", Fehler(Png(50000, 50000, 8, 2, [0])), StringComparison.Ordinal);
        Assert.Contains("Millionen", Fehler(Png(2000, 1500, 8, 2, [0])), StringComparison.Ordinal);
        Assert.Equal("Das Logo ist größer als 1 MB.", Fehler(new byte[Logoleser.MaxBytes + 1]));
        // Bombe: 1 × 1 angekündigt, 200 MB gepackt. Gelesen wird nur die eine Zeile.
        var bombe = Png(1, 1, 8, 2, new byte[200_000_000]);
        var vorher = GC.GetAllocatedBytesForCurrentThread();
        Gut(bombe);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - vorher < 5_000_000);
    }

    [Fact]
    public void Fremde_und_beschaedigte_Dateien()
    {
        Assert.Equal("Die Datei ist leer.", Fehler([]));
        Assert.Equal("Nur PNG oder JPEG.", Fehler("<svg xmlns=\"http://www.w3.org/2000/svg\"><image href=\"http://example.com/x\"/></svg>"u8.ToArray()));
        Assert.Contains("Interlace", Fehler(Png(1, 1, 8, 2, [0, 1, 2, 3], interlace: 1)), StringComparison.Ordinal);
        const string beschaedigt = "Die Bilddatei ist beschädigt.";
        Assert.Equal(beschaedigt, Fehler(Png(2, 2, 8, 2, [0, 1])));
        Assert.Equal(beschaedigt, Fehler(Png(1, 1, 8, 2, [9, 1, 2, 3])));
        Assert.Equal(beschaedigt, Fehler(Png(1, 1, 8, 3, [0, 5], 0, Abschnitt("PLTE", [1, 2, 3]))));
        Assert.Equal(beschaedigt, Fehler(Png(0, 1, 8, 2, [0])));
        var crc = Png(1, 1, 8, 2, [0, 1, 2, 3]);
        crc[20] ^= 1;
        Assert.Equal(beschaedigt, Fehler(crc));
    }

    // 8 × 8, einfarbig, mit EXIF, Kommentar und Anhang hinter dem Bildende.
    private static byte[] Jpeg(byte komponenten = 3, byte sof = 0xC0, ushort breite = 8) =>
    [
        0xFF, 0xD8,
        0xFF, 0xE1, 0, 12, .. "Exif\0\0GPS!"u8,
        0xFF, 0xFE, 0, 8, .. "Geheim"u8,
        0xFF, 0xDB, 0, 67, 0, .. Enumerable.Repeat((byte)1, 64),
        0xFF, sof, 0, (byte)(8 + (3 * komponenten)), 8, 0, 8, (byte)(breite >> 8), (byte)breite, komponenten, .. Enumerable.Range(1, komponenten).SelectMany(k => new byte[] { (byte)k, 0x11, 0 }),
        0xFF, 0xDA, 0, 8, 1, 1, 0, 0, 63, 0, 0x12, 0xFF, 0x00, 0x34, 0xFF, 0xD0, 0x56,
        0xFF, 0xD9, .. "Anhang"u8,
    ];

    [Fact]
    public void Jpeg_behaelt_nur_das_Bild()
    {
        var logo = Gut(Jpeg());
        Assert.Equal((false, 8, 8), (logo.Png, logo.Breite, logo.Hoehe));
        var text = Encoding.Latin1.GetString(logo.Inhalt);
        Assert.All(Zusatzangaben, w => Assert.DoesNotContain(w, text, StringComparison.Ordinal));
        Assert.Equal([0x56, 0xFF, 0xD9], logo.Inhalt[^3..]);
        Assert.Contains("CMYK", Fehler(Jpeg(komponenten: 4)), StringComparison.Ordinal);
        Assert.Contains("nicht unterstützt", Fehler(Jpeg(sof: 0xC3)), StringComparison.Ordinal);
        Assert.Contains("60000", Fehler(Jpeg(breite: 60000)), StringComparison.Ordinal);
    }

    [Fact]
    public void Beliebig_verfaelschte_Dateien_werfen_nie()
    {
        var zufall = new Random(4711);
        byte[][] vorlagen = [Jpeg(), Png(4, 4, 8, 2, new byte[4 * 13]), Png(3, 3, 4, 3, new byte[9], 0, Abschnitt("PLTE", [1, 2, 3]))];
        for (var i = 0; i < 20_000; i++)
        {
            var d = vorlagen[i % 3].ToArray();
            for (var k = zufall.Next(1, 5); k > 0; k--)
            {
                d[zufall.Next(d.Length)] = (byte)zufall.Next(256);
            }
            var (logo, fehler) = Logoleser.Lesen(d[..zufall.Next(1, d.Length + 1)]);
            Assert.True(logo is null != (fehler is null));
        }
    }
}
