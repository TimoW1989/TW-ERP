using System.Text;

namespace TwErp.Dms.Domain;

/// <summary>Erlaubter Dateityp. <paramref name="Ansicht"/>: der Browser zeigt ihn an, ohne Inhalt der Datei auszuführen.</summary>
internal sealed record Dateityp(string Inhaltstyp, bool Ansicht = false);

/// <summary>
/// Erlaubnisliste. Der Name allein zählt nicht: Der Anfang der Datei muss zur Endung passen, und ausgeliefert wird immer der hier
/// festgelegte Inhaltstyp, nie einer aus der Anfrage. HTML, SVG, Skripte und Programme fehlen bewusst.
/// </summary>
internal static class Dateitypen
{
    public const string Pdf = "application/pdf";
    public const string Png = "image/png";
    public const string Jpeg = "image/jpeg";
    public const string Step = "model/step";
    public const string Eml = "message/rfc822";
    public const string Msg = "application/vnd.ms-outlook";

    /// <summary>So viele Bytes am Anfang genügen jeder Prüfung.</summary>
    public const int Pruefbereich = 4096;

    private delegate bool Kennzeichen(ReadOnlySpan<byte> anfang);

    private static readonly Dictionary<string, (Dateityp Typ, Kennzeichen Passt)> Erlaubt = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = (new(Pdf, Ansicht: true), a => Vorn(a, 1024).IndexOf("%PDF-"u8) >= 0),
        [".png"] = (new(Png, Ansicht: true), a => a.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])),
        [".jpg"] = (new(Jpeg, Ansicht: true), IstJpeg),
        [".jpeg"] = (new(Jpeg, Ansicht: true), IstJpeg),
        [".tif"] = (new("image/tiff"), IstTiff),
        [".tiff"] = (new("image/tiff"), IstTiff),
        [".step"] = (new(Step), IstStep),
        [".stp"] = (new(Step), IstStep),
        [".dxf"] = (new("image/vnd.dxf"), a => a.StartsWith("AutoCAD Binary DXF"u8) || (IstText(a) && a.IndexOf("SECTION"u8) >= 0)),
        [".dwg"] = (new("image/vnd.dwg"), a => a.StartsWith("AC10"u8)),
        [".eml"] = (new(Eml), IstMail),
        [".msg"] = (new(Msg), a => a.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1])),
        [".docx"] = (new("application/vnd.openxmlformats-officedocument.wordprocessingml.document"), IstOffice),
        [".xlsx"] = (new("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"), IstOffice),
        [".txt"] = (new("text/plain"), IstText),
        [".csv"] = (new("text/csv"), IstText),
    };

    public static IReadOnlyList<string> Endungen { get; } = [.. Erlaubt.Keys];

    public static bool HatAnsicht(string inhaltstyp) => inhaltstyp is Pdf or Png or Jpeg;

    public static bool IstErlaubt(string dateiname) => Erlaubt.ContainsKey(Path.GetExtension(dateiname));

    /// <summary>Typ zu Name und Anfang des Inhalts; null, wenn beide nicht zusammenpassen oder die Endung nicht erlaubt ist.</summary>
    public static Dateityp? Erkennen(string dateiname, ReadOnlySpan<byte> anfang) =>
        Erlaubt.TryGetValue(Path.GetExtension(dateiname), out var e) && e.Passt(Vorn(anfang, Pruefbereich)) ? e.Typ : null;

    private static ReadOnlySpan<byte> Vorn(ReadOnlySpan<byte> a, int laenge) => a[..Math.Min(a.Length, laenge)];

    private static bool IstJpeg(ReadOnlySpan<byte> a) => a.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]);

    private static bool IstTiff(ReadOnlySpan<byte> a) => a.StartsWith((ReadOnlySpan<byte>)[0x49, 0x49, 0x2A, 0x00]) || a.StartsWith((ReadOnlySpan<byte>)[0x4D, 0x4D, 0x00, 0x2A]);

    private static bool IstStep(ReadOnlySpan<byte> a) => IstText(a) && a.IndexOf("ISO-10303-21"u8) >= 0;

    private static bool IstOffice(ReadOnlySpan<byte> a) => a.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x03, 0x04]);

    private static bool IstText(ReadOnlySpan<byte> a) => a.IndexOf((byte)0) < 0;

    /// <summary>E-Mail als Text: die erste Zeile ist ein Kopf („Received: …“) oder der Umschlag „From …“.</summary>
    private static bool IstMail(ReadOnlySpan<byte> a)
    {
        if (!IstText(a))
        {
            return false;
        }
        if (a.StartsWith("\uFEFF"u8))
        {
            a = a[3..];
        }
        a = a.TrimStart("\r\n"u8);
        if (a.StartsWith("From "u8))
        {
            return true;
        }
        var ende = a.IndexOf((byte)':');
        return ende is > 0 and <= 76 && Encoding.ASCII.GetString(a[..ende]).All(z => char.IsAsciiLetterOrDigit(z) || z is '-' or '_');
    }
}
