using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Persistenz;
using UglyToad.PdfPig;

namespace TwErp.Druck.Tests;

/// <summary>Aufkleber am Material und Sperrkarte: Inhalt, Maße und Code.</summary>
public sealed class AufkleberTests
{
    private static readonly Materialaufkleber Rest = new("Reststück", "26-000417", "CH26-000417", "30000001", "Platte PE 1000 natur REIN 20 mm, 3050 × 1250", "1200 × 800 × 19,6 mm", "1 Stk", "Schmelze 48213",
        "Neuware", "aus Fertigungsauftrag 4000123", new(2026, 12, 29));

    private static readonly Sperrkarte Karte = new("Charge 26-000417", "CH26-000417", "20000001", null, "Rundstahl Ø 40 C45", "Härte zu niedrig, Rückfrage beim Werk läuft, bitte bis zur Klärung getrennt lagern und nicht einsetzen", new(2026, 12, 28), new(2026, 12, 29));

    private static (string Text, double Breite, double Hoehe, int Seiten) Lesen(byte[] datei)
    {
        using var pdf = PdfDocument.Open(datei);
        var seite = pdf.GetPage(1);
        // Nichts ragt über den Rand, auch nicht bei langen Texten.
        Assert.All(seite.Letters, b => Assert.InRange(b.BoundingBox.Right, 0, seite.Width));
        Assert.All(seite.Letters, b => Assert.InRange(b.BoundingBox.Bottom, 0, seite.Height));
        return (string.Join(" ", seite.GetWords().Select(w => w.Text)), Math.Round(seite.Width / 72 * 25.4, 1), Math.Round(seite.Height / 72 * 25.4, 1), pdf.NumberOfPages);
    }

    private static void Ablegen(string name, byte[] pdf)
    {
        if (Environment.GetEnvironmentVariable("TW_AUFKLEBER_ABLEGEN") is { Length: > 0 } ordner)
        {
            File.WriteAllBytes(Path.Combine(ordner, name), pdf);
        }
    }

    [Fact]
    public void Aufkleber_nennt_Charge_Mass_und_tatsaechliche_Dicke()
    {
        var datei = Aufkleberdruck.Erzeugen([Rest, Rest with { Nummer = "26-000418", Code = "CH26-000418" }], demo: true);
        Ablegen("aufkleber.pdf", datei.Pdf);
        var (text, breite, hoehe, seiten) = Lesen(datei.Pdf);
        Assert.Equal((100.0, 50.0, 2), (breite, hoehe, seiten));
        foreach (var teil in new[] { "Reststück", "26-000417", "CH26-000417", "30000001", "1200 × 800 × 19,6 mm", "Schmelze 48213", "Neuware", "4000123", "29.12.2026", "DEMOBELEG" })
        {
            Assert.Contains(teil, text, StringComparison.Ordinal);
        }
        Assert.Equal("DEMOBELEG_Aufkleber-2-Stueck.pdf", datei.Dateiname);
    }

    [Fact]
    public void Ohne_Charge_kein_Code_und_gesperrt_steht_darauf()
    {
        var ohne = Aufkleberdruck.Erzeugen([Rest with { Nummer = "30000001", Code = null, Schmelze = null }], demo: false);
        Assert.DoesNotContain("CH", Lesen(ohne.Pdf).Text, StringComparison.Ordinal);
        Assert.DoesNotContain("DEMOBELEG", Lesen(ohne.Pdf).Text, StringComparison.Ordinal);
        Assert.Equal("Aufkleber-30000001.pdf", ohne.Dateiname);
        Assert.Contains("GESPERRT", Lesen(Aufkleberdruck.Erzeugen([Rest with { Gesperrt = true }], demo: false).Pdf).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Sperrkarte_nennt_Grund_und_Tag()
    {
        var datei = Aufkleberdruck.Erzeugen(Karte, demo: true);
        Ablegen("sperrkarte.pdf", datei.Pdf);
        var (text, breite, hoehe, _) = Lesen(datei.Pdf);
        Assert.Equal((100.0, 150.0), (breite, hoehe));
        foreach (var teil in new[] { "GESPERRT", "Charge 26-000417", "CH26-000417", "Härte zu niedrig", "28.12.2026" })
        {
            Assert.Contains(teil, text, StringComparison.Ordinal);
        }
        Assert.Equal("Sperrkarte-Charge-26-000417.pdf", Aufkleberdruck.Erzeugen(Karte, demo: false).Dateiname);
    }

    [Fact]
    public void Code_ist_mindestens_25_mm_gross() => Assert.True(Aufkleberaufbau.Codekante >= 25);
}
