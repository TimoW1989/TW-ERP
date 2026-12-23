using System.Text;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Auslesen;

/// <summary>
/// Prüft im Release, ob Bibliothek, Texterkennung und Sprachdaten auf diesem System laufen: ein eingebautes Blatt wird als Text und, neu als
/// Bild gerechnet, mit der Texterkennung gelesen.
/// </summary>
internal static class Selbsttest
{
    private const string Blatt = """
        %PDF-1.4
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [3 0 R] /Count 1 >>
        endobj
        3 0 obj
        << /Type /Page /Parent 2 0 R /MediaBox [0 0 420 200] /Contents 4 0 R /Resources << /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> >>
        endobj
        4 0 obj
        << /Length 104 >>
        stream
        BT /F 16 Tf 40 120 Td (Zeichnungsnummer 4711 Werkstoff Aluminium) Tj 0 -40 Td (Benennung Halteplatte) Tj ET
        endstream
        endobj
        trailer
        << /Size 5 /Root 1 0 R >>
        %%EOF
        """;

    public static int Laufen()
    {
        var pdf = Encoding.Latin1.GetBytes(Blatt.Replace("\r\n", "\n", StringComparison.Ordinal));
        var text = Gelesen(pdf, immer: false, Textquelle.Text);
        var erkannt = Gelesen(pdf, immer: true, Textquelle.Texterkennung);
        Console.WriteLine($"PDF: {(text ? "gut" : "FEHLER")}, Texterkennung: {(erkannt ? "gut" : "FEHLER")}, Schutz: {(Schutz.IstWirksam() ? "wirksam" : "nur beim Start durch TW-ERP")}");
        return text && erkannt ? Endwert.Gut : Endwert.InternerFehler;
    }

    private static bool Gelesen(byte[] pdf, bool immer, Textquelle quelle) =>
        Programm.Lesen(new("pdf", 1, true, immer), pdf, Texterkennung.Direkt) is { Seiten: [{ } seite] } && seite.Quelle == quelle
        && ((string[])["Zeichnungsnummer", "4711", "Halteplatte"]).All(w => seite.Woerter.Any(x => x.T == w));
}
