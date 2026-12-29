using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Persistenz;
using UglyToad.PdfPig;

namespace TwErp.Druck.Tests;

/// <summary>Etikett am Prüfmittel: Inhalt je Art, Maße und Code.</summary>
public sealed class EtikettTests
{
    private static Pruefetikett Etikett(Etikettart art, DateOnly? naechste = null, string nummer = "PM-00001", string? code = "PMPM-00001") =>
        new(nummer, code, "Messschieber digital 0–150 mm mit einer sehr langen Bezeichnung, die nicht passt", art, naechste, "nur 0–100 mm");

    [Fact]
    public void Jede_Art_zeigt_gross_was_gilt()
    {
        var datei = Etikettdruck.Erzeugen([Etikett(Etikettart.Termin, new(2028, 1, 31)), Etikett(Etikettart.Gesperrt), Etikett(Etikettart.Ungeprueft), Etikett(Etikettart.NichtFuerAbnahme), Etikett(Etikettart.NurZumKalibrieren, new(2028, 12, 31))], demo: true);
        if (Environment.GetEnvironmentVariable("TW_KARTE_ABLEGEN") is { Length: > 0 } ziel)
        {
            File.WriteAllBytes(ziel, datei.Pdf);
        }
        using var pdf = PdfDocument.Open(datei.Pdf);
        string[] erwartet = ["01/28", "GESPERRT", "UNGEPRÜFT", "nicht für Abnahme", "12/28"];
        Assert.Equal(erwartet.Length, pdf.NumberOfPages);
        for (var i = 0; i < erwartet.Length; i++)
        {
            var seite = pdf.GetPage(i + 1);
            Assert.Equal((60.0, 30.0), (Math.Round(seite.Width / 72 * 25.4, 1), Math.Round(seite.Height / 72 * 25.4, 1)));
            var text = string.Join(" ", seite.GetWords().Select(w => w.Text));
            Assert.All(new[] { erwartet[i], "PM-00001", "nur 0–100 mm", "DEMOBELEG" }, t => Assert.Contains(t, text, StringComparison.Ordinal));
            Assert.All(seite.Letters, b => Assert.InRange(b.BoundingBox.Right, 0, seite.Width));
        }
        Assert.Equal(datei.Pdf, Etikettdruck.Erzeugen([Etikett(Etikettart.Termin, new(2028, 1, 31)), Etikett(Etikettart.Gesperrt), Etikett(Etikettart.Ungeprueft), Etikett(Etikettart.NichtFuerAbnahme), Etikett(Etikettart.NurZumKalibrieren, new(2028, 12, 31))], demo: true).Pdf);
    }

    /// <summary>Eine aus den Betriebsmitteln übernommene Frist endet mitten im Monat: Der bloße Monat verspräche bis zu drei Wochen zu viel.</summary>
    [Fact]
    public void Frist_mitten_im_Monat_steht_mit_dem_Tag()
    {
        using var pdf = PdfDocument.Open(Etikettdruck.Erzeugen([Etikett(Etikettart.Termin, new(2031, 3, 10)), Etikett(Etikettart.Termin, new(2028, 2, 29))], demo: false).Pdf);
        Assert.Contains("10.03.2031", pdf.GetPage(1).Text, StringComparison.Ordinal);
        Assert.All(pdf.GetPage(1).Letters, b => Assert.InRange(b.BoundingBox.Right, 0, pdf.GetPage(1).Width));
        Assert.Contains("02/28", pdf.GetPage(2).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Ohne_Code_bleibt_die_Nummer_im_Klartext()
    {
        var datei = Etikettdruck.Erzeugen([Etikett(Etikettart.Termin, new(2028, 1, 31), "Lehre_7", null)], demo: false);
        using var pdf = PdfDocument.Open(datei.Pdf);
        Assert.Contains("Lehre_7", pdf.GetPage(1).Text, StringComparison.Ordinal);
        Assert.Equal("Etikett-Lehre_7.pdf", datei.Dateiname);
    }

    /// <summary>Feldbreite des Codes: Ein Handscanner liest ab 0,5 mm sicher.</summary>
    [Fact]
    public void Code_ist_gross_genug() => Assert.True(Etikettaufbau.Codekante / Qrcode.Erzeugen("PMPM-00001").GetLength(0) >= 0.5);
}
