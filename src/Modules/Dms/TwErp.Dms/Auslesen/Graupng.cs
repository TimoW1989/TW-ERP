using System.Buffers.Binary;
using System.IO.Compression;

namespace TwErp.Dms.Auslesen;

/// <summary>
/// Schreibt Bildpunkte als PNG mit 256 Graustufen. Der Browser bekommt damit nie ein Byte der fremden Datei, nur ein Bild, das der Host selbst
/// aus gerechneten Punkten erzeugt.
/// </summary>
internal static class Graupng
{
    private static readonly uint[] Pruefwerte = [.. Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var i = 0; i < 8; i++)
        {
            c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }
        return c;
    })];

    public static byte[] Schreiben(ReadOnlySpan<byte> punkte, int breite, int hoehe)
    {
        using var daten = new MemoryStream();
        using (var gepackt = new ZLibStream(daten, CompressionLevel.Fastest, leaveOpen: true))
        {
            for (var y = 0; y < hoehe; y++)
            {
                gepackt.WriteByte(0); // Zeile ungefiltert: Zeichnungen sind fast überall weiß
                gepackt.Write(punkte.Slice(y * breite, breite));
            }
        }
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Span<byte> kopf = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(kopf, breite);
        BinaryPrimitives.WriteInt32BigEndian(kopf[4..], hoehe);
        kopf[8] = 8; // Bit je Punkt; die übrigen Angaben sind 0 (Grau, üblich gepackt, nicht verschränkt)
        Abschnitt(png, "IHDR"u8, kopf);
        Abschnitt(png, "IDAT"u8, daten.GetBuffer().AsSpan(0, (int)daten.Length));
        Abschnitt(png, "IEND"u8, []);
        return png.ToArray();
    }

    private static void Abschnitt(MemoryStream png, ReadOnlySpan<byte> art, ReadOnlySpan<byte> inhalt)
    {
        Span<byte> zahl = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(zahl, inhalt.Length);
        png.Write(zahl);
        png.Write(art);
        png.Write(inhalt);
        BinaryPrimitives.WriteUInt32BigEndian(zahl, ~Weiter(Weiter(0xFFFFFFFF, art), inhalt));
        png.Write(zahl);
    }

    private static uint Weiter(uint c, ReadOnlySpan<byte> bytes)
    {
        foreach (var b in bytes)
        {
            c = Pruefwerte[(c ^ b) & 0xFF] ^ (c >> 8);
        }
        return c;
    }
}
