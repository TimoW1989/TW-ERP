using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Persistenz;
using UglyToad.PdfPig;

namespace TwErp.Druck.Tests;

/// <summary>Karte am Material: Inhalt, Maße und Code.</summary>
public sealed class KartenTests
{
    private static Materialkarte Karte(int nummer = 1, string? index = "C") => new("4000123", nummer, 3, $"FA4000123-{nummer:00}", "10004711", index, "Lagerbock links mit einer langen Bezeichnung, die umbricht", "S235JR", "Fl 80 × 10", 1200,
        ["ZEUGNIS 3.1", "EIGENTUM KUNDE: MUSTER"], new(2026, 12, 28), 1);

    [Fact]
    public void Eine_Seite_je_Karte_im_Etikettenformat()
    {
        var datei = Kartendruck.Erzeugen([Karte(), Karte(2), Karte(3)], demo: true);
        if (Environment.GetEnvironmentVariable("TW_KARTE_ABLEGEN") is { Length: > 0 } ziel)
        {
            File.WriteAllBytes(ziel, datei.Pdf);
        }
        using var pdf = PdfDocument.Open(datei.Pdf);
        Assert.Equal(3, pdf.NumberOfPages);
        var seite = pdf.GetPage(2);
        Assert.Equal((100.0, 150.0), (Math.Round(seite.Width / 72 * 25.4, 1), Math.Round(seite.Height / 72 * 25.4, 1)));
        var text = string.Join(" ", seite.GetWords().Select(w => w.Text));
        foreach (var teil in new[] { "4000123", "2 / 3", "FA4000123-02", "10004711", "INDEX", "S235JR", "1.200 St", "ZEUGNIS 3.1", "EIGENTUM KUNDE: MUSTER", "28.12.2026", "Kartenstand 1", "DEMOBELEG" })
        {
            Assert.Contains(teil, text, StringComparison.Ordinal);
        }
        Assert.All(seite.Letters, b => Assert.InRange(b.BoundingBox.Right, 0, seite.Width));
        Assert.Equal("DEMOBELEG_Karte-4000123.pdf", datei.Dateiname);
        Assert.Equal(datei.Pdf, Kartendruck.Erzeugen([Karte(), Karte(2), Karte(3)], demo: true).Pdf);
    }

    [Fact]
    public void Echte_Karten_tragen_keinen_Demohinweis_und_ohne_Index_steht_ein_Strich()
    {
        using var pdf = PdfDocument.Open(Kartendruck.Erzeugen([Karte(index: null)], demo: false).Pdf);
        var text = string.Join(" ", pdf.GetPage(1).GetWords().Select(w => w.Text));
        Assert.DoesNotContain("DEMOBELEG", text, StringComparison.Ordinal);
        Assert.Contains("–", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Charge_steht_nur_auf_der_Karte_wenn_es_eine_gibt()
    {
        static string Text(Materialkarte k)
        {
            using var pdf = PdfDocument.Open(Kartendruck.Erzeugen([k], demo: false).Pdf);
            Assert.All(pdf.GetPage(1).Letters, b => Assert.InRange(b.BoundingBox.Right, 0, pdf.GetPage(1).Width));
            return string.Join(" ", pdf.GetPage(1).GetWords().Select(w => w.Text));
        }
        Assert.DoesNotContain("Charge", Text(Karte()), StringComparison.Ordinal);
        Assert.Contains("Charge 26-000013", Text(Karte() with { Charge = "26-000013" }), StringComparison.Ordinal);
        // Drei Chargen in einem Auftrag müssen noch auf die Breite passen.
        Assert.Contains("26-000099", Text(Karte() with { Charge = "26-000013, 26-000014, 26-000015, 26-000099" }), StringComparison.Ordinal);
    }

    /// <summary>Beispiel aus dem Anhang der Norm: „01234567“ in Größe 1-M hat diese Korrekturworte.</summary>
    [Fact]
    public void Korrekturworte_wie_in_der_Norm()
    {
        byte[] daten = [0x10, 0x20, 0x0C, 0x56, 0x61, 0x80, 0xEC, 0x11, 0xEC, 0x11, 0xEC, 0x11, 0xEC, 0x11, 0xEC, 0x11];
        Assert.Equal(new byte[] { 0xA5, 0x24, 0xD4, 0xC1, 0xED, 0x36, 0xC7, 0x87, 0x2C, 0x55 }, Qrcode.Korrektur(daten, 10));
    }

    [Theory]
    [InlineData("CH26", 21)]
    [InlineData("FA4000123-02", 25)]
    [InlineData("LFHALLE-2/REGAL-04/FACH-17", 29)]
    [InlineData("LFHALLE-2/REGAL-04/FACH-17/BEHAELTER-0042", 33)]
    public void Waehlt_die_kleinste_Groesse_mit_festen_Mustern(string text, int seite)
    {
        var code = Qrcode.Erzeugen(text);
        Assert.Equal(seite, code.GetLength(0));
        // Mitte der drei Sucher, der einzelne feste Punkt und die Taktspur.
        Assert.True(code[3, 3] && code[3, seite - 4] && code[seite - 4, 3] && code[seite - 8, 8]);
        Assert.All(Enumerable.Range(8, seite - 16), i => Assert.Equal(i % 2 == 0, code[6, i]));
    }

    [Theory]
    [InlineData("klein")]
    [InlineData("Ä1")]
    [InlineData("A12345678901234567890123456789012345678901234567890")]
    public void Lehnt_ab_was_nicht_hineinpasst(string text) => Assert.Throws<ArgumentException>(() => Qrcode.Erzeugen(text));

    [Fact]
    public void Code_ist_gross_genug_fuer_den_Handscanner() => Assert.True(Kartenaufbau.Codekante >= 25);
}
