using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace TwErp.Auslesen;

/// <summary>
/// Verpackt ein JPEG oder einfaches PNG unverändert als einseitiges PDF. So entschlüsselt nur eine Bibliothek Bilder, und Scans als
/// Bilddatei gehen denselben Weg wie Scans im PDF.
/// </summary>
internal static class Bildhuelle
{
    private const int MaxKante = 20_000;

    /// <summary>null, wenn die Bauart nicht unterstützt ist (PNG mit Transparenz oder verschränkt, 16 Bit).</summary>
    public static byte[]? AlsPdf(byte[] bild) => bild.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]) ? Jpeg(bild) : Png(bild);

    private static byte[]? Jpeg(byte[] b)
    {
        for (var i = 2; i + 9 < b.Length && b[i] == 0xFF;)
        {
            var laenge = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(i + 2));
            if (b[i + 1] is >= 0xC0 and <= 0xC2)
            {
                var farbe = b[i + 9] switch { 1 => "/DeviceGray", 3 => "/DeviceRGB", _ => null };
                return farbe is null ? null : Seite(BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(i + 7)), BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(i + 5)),
                    $"/ColorSpace {farbe} /BitsPerComponent 8 /Filter /DCTDecode", b);
            }
            i += 2 + laenge;
        }
        return null;
    }

    private static byte[]? Png(byte[] b)
    {
        if (b.Length < 45)
        {
            return null;
        }
        var breite = BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(16));
        var hoehe = BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(20));
        var (tiefe, art, verschraenkt) = (b[24], b[25], b[28]);
        if (tiefe > 8 || art is not (0 or 2 or 3) || verschraenkt != 0)
        {
            return null;
        }
        using var daten = new MemoryStream();
        var farbe = art == 2 ? "/DeviceRGB" : "/DeviceGray";
        for (var i = 8; i + 12 <= b.Length;)
        {
            var laenge = BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(i));
            if (laenge < 0 || laenge > b.Length - i - 12)
            {
                return null;
            }
            var name = Encoding.ASCII.GetString(b, i + 4, 4);
            if (name == "PLTE")
            {
                farbe = art == 3 ? $"[/Indexed /DeviceRGB {(laenge / 3) - 1} <{Convert.ToHexString(b, i + 8, laenge)}>]" : farbe;
            }
            else if (name == "IDAT")
            {
                daten.Write(b, i + 8, laenge);
            }
            i += 12 + laenge;
        }
        return Seite(breite, hoehe, $"/ColorSpace {farbe} /BitsPerComponent {tiefe} /Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors {(art == 2 ? 3 : 1)} /BitsPerComponent {tiefe} /Columns {breite} >>", daten.ToArray());
    }

    private static byte[]? Seite(int breite, int hoehe, string angaben, byte[] daten)
    {
        if (breite is < 1 or > MaxKante || hoehe is < 1 or > MaxKante)
        {
            return null;
        }
        // Ohne verlässliche Auflösung: die lange Kante gilt als A4 quer bzw. ab 3000 Punkten als A3.
        var lang = Math.Max(breite, hoehe);
        var punkte = (lang >= 3000 ? 1190.55 : 841.89) / lang;
        var (b, h) = ((breite * punkte).ToString("F2", CultureInfo.InvariantCulture), (hoehe * punkte).ToString("F2", CultureInfo.InvariantCulture));
        using var pdf = new MemoryStream();
        var stellen = new List<long>();
        void Text(string t) => pdf.Write(Encoding.ASCII.GetBytes(t));
        void Objekt(string t)
        {
            stellen.Add(pdf.Position);
            Text(string.Create(CultureInfo.InvariantCulture, $"{stellen.Count} 0 obj\n{t}"));
        }
        Text("%PDF-1.4\n");
        Objekt("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Objekt("<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
        Objekt($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {b} {h}] /Contents 4 0 R /Resources << /XObject << /B 5 0 R >> >> >>\nendobj\n");
        var inhalt = $"{b} 0 0 {h} 0 0 cm /B Do";
        Objekt($"<< /Length {inhalt.Length} >>\nstream\n{inhalt}\nendstream\nendobj\n");
        Objekt($"<< /Type /XObject /Subtype /Image /Width {breite} /Height {hoehe} {angaben} /Length {daten.Length} >>\nstream\n");
        pdf.Write(daten);
        Text("\nendstream\nendobj\n");
        var verzeichnis = pdf.Position;
        Text($"xref\n0 {stellen.Count + 1}\n0000000000 65535 f \n");
        foreach (var s in stellen)
        {
            Text(s.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        }
        Text($"trailer\n<< /Size {stellen.Count + 1} /Root 1 0 R >>\nstartxref\n{verzeichnis}\n%%EOF\n");
        return pdf.ToArray();
    }
}
