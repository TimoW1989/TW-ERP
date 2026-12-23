using System.Globalization;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Dms.Tests;

/// <summary>Einzelregeln des Auslesens: Beschriftungen, Werteformen, Gewicht, Dateiname, Grenzkontrolle.</summary>
public class AusleseregelnTests
{
    [Theory]
    [InlineData("Zeichnungsnummer", Zeichnungsfeld.Zeichnungsnummer, "")]
    [InlineData("Zeichn.-Nr.: 4711", Zeichnungsfeld.Zeichnungsnummer, "4711")]
    [InlineData("DWG NO.", Zeichnungsfeld.Zeichnungsnummer, "")]
    [InlineData("Änd.-Index", Zeichnungsfeld.Index, "")]
    [InlineData("Werkstoff / Material", Zeichnungsfeld.Werkstoff, "")]
    [InlineData("Material: EN AW-6082 T6", Zeichnungsfeld.Werkstoff, "EN AW-6082 T6")]
    [InlineData("General tolerances", Zeichnungsfeld.Allgemeintoleranz, "")]
    [InlineData("MASSSTAB 1:2", Zeichnungsfeld.Massstab, "1:2")]
    [InlineData("Oberfläche: -", Zeichnungsfeld.Oberflaeche, "-")]
    public void Beschriftung(string text, Zeichnungsfeld feld, string rest)
    {
        var t = Beschriftungen.Erkennen(text, unscharf: false)!;
        Assert.Equal((feld, rest), (t.Art.Feld, t.Rest));
    }

    [Theory]
    [InlineData("Halteplatte")]
    [InlineData("Indexplatte")]
    [InlineData("Titelhalter")]
    [InlineData("Allgemeintolerunz")]
    public void Keine_Beschriftung(string text) => Assert.Null(Beschriftungen.Erkennen(text, unscharf: false));

    [Fact]
    public void Lesefehler_nur_bei_Texterkennung_und_nur_in_langen_Woertern()
    {
        Assert.Equal(Zeichnungsfeld.Allgemeintoleranz, Beschriftungen.Erkennen("Allgemeintolerunz", unscharf: true)!.Art.Feld);
        Assert.Equal(Zeichnungsfeld.Werkstoff, Beschriftungen.Erkennen("Werkatoft", unscharf: true)!.Art.Feld);
        Assert.Null(Beschriftungen.Erkennen("Welle", unscharf: true));
        Assert.Null(Beschriftungen.Erkennen("Halteplatte", unscharf: true));
    }

    [Theory]
    [InlineData(Zeichnungsfeld.Zeichnungsnummer, "MA-4711-01", "Gut")]
    [InlineData(Zeichnungsfeld.Zeichnungsnummer, "SM/88-120", "Gut")]
    [InlineData(Zeichnungsfeld.Zeichnungsnummer, "123 456 789", "Gut")]
    [InlineData(Zeichnungsfeld.Zeichnungsnummer, "12.03.2024", "Ungueltig")]
    [InlineData(Zeichnungsfeld.Zeichnungsnummer, "1/2", "Ungueltig")]
    [InlineData(Zeichnungsfeld.Zeichnungsnummer, "1:2", "Ungueltig")]
    [InlineData(Zeichnungsfeld.Zeichnungsnummer, "ISO 2768-mK", "Ungueltig")]
    [InlineData(Zeichnungsfeld.Zeichnungsnummer, "Halteplatte", "Ungueltig")]
    [InlineData(Zeichnungsfeld.Index, "B", "Gut")]
    [InlineData(Zeichnungsfeld.Index, "03", "Gut")]
    [InlineData(Zeichnungsfeld.Index, "279", "Ungewoehnlich")]
    [InlineData(Zeichnungsfeld.Index, "Bl", "Ungewoehnlich")]
    [InlineData(Zeichnungsfeld.Index, "-", "Leer")]
    [InlineData(Zeichnungsfeld.Index, "12.03.2024", "Ungueltig")]
    [InlineData(Zeichnungsfeld.Gewicht, "1,41 kg", "Gut")]
    [InlineData(Zeichnungsfeld.Gewicht, "1,41", "Ungewoehnlich")]
    [InlineData(Zeichnungsfeld.Gewicht, "12.03.2024", "Ungueltig")]
    [InlineData(Zeichnungsfeld.Massstab, "M 1 : 2,5", "Gut")]
    [InlineData(Zeichnungsfeld.Massstab, "125", "Ungueltig")]
    [InlineData(Zeichnungsfeld.Werkstoff, "siehe Stückliste", "Ungewoehnlich")]
    [InlineData(Zeichnungsfeld.Werkstoff, "C45\uFFFD", "Ungewoehnlich")]
    [InlineData(Zeichnungsfeld.Allgemeintoleranz, "DIN ISO 2768-1 m", "Gut")]
    public void Werteform(Zeichnungsfeld feld, string text, string guete) => Assert.Equal(guete, Feldregeln.Pruefen(feld, text).Guete.ToString());

    [Fact]
    public void Index_hinter_der_Nummer_wird_getrennt()
    {
        Assert.Equal(("4711-01", "B"), (Feldregeln.Pruefen(Zeichnungsfeld.Zeichnungsnummer, "4711-01 Rev. B").Wert, Feldregeln.Pruefen(Zeichnungsfeld.Zeichnungsnummer, "4711-01 Rev. B").Index));
        Assert.Null(Feldregeln.Pruefen(Zeichnungsfeld.Zeichnungsnummer, "K-2231-A5").Index);
    }

    // Von Hand: 777 g = 0,777 kg; 1,2 t = 1200 kg; „1.250 kg“ ist deutsch Tausendertrennung, englisch Dezimalpunkt – unter deutscher
    // Beschriftung bleibt es offen, ebenso „1,250 kg“ unter englischer.
    [Theory]
    [InlineData("0,150 kg", true, "0.150")]
    [InlineData("1.41 kg", false, "1.41")]
    [InlineData("1.41 kg", true, "1.41")]
    [InlineData("777 g", true, "0.777")]
    [InlineData("1,2 t", true, "1200")]
    [InlineData("1,250 kg", true, "1.250")]
    [InlineData("1.250 kg", true, null)]
    [InlineData("1.250 kg", false, "1.250")]
    [InlineData("1,250 kg", false, null)]
    [InlineData("1.234,5 kg", true, null)]
    [InlineData("12 kg", true, "12")]
    [InlineData("12", true, null)]
    [InlineData("3 lbs", false, null)]
    [InlineData("0 kg", true, null)]
    public void Gewicht_nur_wenn_eindeutig(string text, bool deutsch, string? kg) =>
        Assert.Equal(kg is null ? null : decimal.Parse(kg, CultureInfo.InvariantCulture), Feldregeln.Kilogramm(text, deutsch));

    [Theory]
    [InlineData(Zeichnungsfeld.Allgemeintoleranz, "1SO 2768-m", "ISO 2768-m")]
    [InlineData(Zeichnungsfeld.Allgemeintoleranz, "150 22081", "ISO 22081")]
    [InlineData(Zeichnungsfeld.Werkstoff, "1,2379", "1.2379")]
    [InlineData(Zeichnungsfeld.Werkstoff, "X5CrNil8-10", "X5CrNi18-10")]
    [InlineData(Zeichnungsfeld.Werkstoff, "(EN AW-5083", "EN AW-5083")]
    [InlineData(Zeichnungsfeld.Oberflaeche, "chem. vernickelt 10 um", "chem. vernickelt 10 µm")]
    [InlineData(Zeichnungsfeld.Zeichnungsnummer, "150 2768-1", "150 2768-1")]
    public void Lesefehler_mit_nur_einer_Deutung(Zeichnungsfeld feld, string text, string erwartet) => Assert.Equal(erwartet, Feldregeln.OhneLesefehler(feld, text));

    [Theory]
    [InlineData("SM_88-120.pdf", "SM/88-120", "Bestaetigt")]
    [InlineData("Flansch 10023456 neu.pdf", "10023456", "Bestaetigt")]
    [InlineData("100234567.pdf", "10023456", "Widerspruch")]
    [InlineData("10023457.pdf", "10023456", "Widerspruch")]
    [InlineData("scan.pdf", "10023456", "Neutral")]
    [InlineData("4711.pdf", "471", "Neutral")]
    public void Dateiname_als_zweite_Quelle(string name, string nummer, string befund) => Assert.Equal(befund, Dateinamensquelle.Nummer(name, nummer).ToString());

    // Fall aus der Messung: „986 486 405“ als „986.486 405“ gelesen, Dateiname 986_486_405.
    [Theory]
    [InlineData("986_486_405_Rev12.pdf", "986.486 405", true, false)]
    [InlineData("986_486_405_Rev12.pdf", "986 486 405", true, true)]
    [InlineData("986_486_405_Rev12.pdf", "986 486 405", false, false)]
    [InlineData("986486405.pdf", "986 486 405", true, false)]
    [InlineData("MA-4711-01.pdf", "MA-4711-01", false, true)]
    [InlineData("MA-4711-01.pdf", "MA-4711.01", true, false)]
    [InlineData("SM_88-120.pdf", "SM/88-120", true, true)]
    [InlineData("scan.pdf", "SM/88-120", true, false)]
    public void Trennzeichen_der_Nummer_im_Dateinamen(string name, string nummer, bool zweimal, bool belegt) => Assert.Equal(belegt, Dateinamensquelle.GleicheTrennzeichen(name, nummer, zweimal));

    [Theory]
    [InlineData("4711-01_RevB.pdf", "B", "Bestaetigt")]
    [InlineData("4711-01-03.pdf", "3", "Bestaetigt")]
    [InlineData("4711-01_C.pdf", "B", "Widerspruch")]
    [InlineData("4711-01_2.pdf", "B", "Neutral")]
    [InlineData("4711-01 Halter.pdf", "B", "Neutral")]
    [InlineData("4711-01.pdf", "B", "Neutral")]
    public void Index_im_Dateinamen(string name, string index, string befund) => Assert.Equal(befund, Dateinamensquelle.Index(name, "4711-01", index).ToString());

    // --- Grenzkontrolle ---

    private static Rohseite Seite(params Rohwort[] woerter) => new(1, 297, 210, 0, 0, Textquelle.Text, woerter, []);

    [Fact]
    public void Unsinnige_Antworten_des_Leseprozesses_werden_verworfen()
    {
        static Rohdokument D(params Rohseite[] s) => new(Rohbefund.Gelesen, 1, s);
        Assert.Null(Rohpruefung.Geprueft(null, 5));
        Assert.Null(Rohpruefung.Geprueft(new((Rohbefund)99, 1, []), 5));
        Assert.Null(Rohpruefung.Geprueft(D(Seite(), Seite()), 1));
        Assert.Null(Rohpruefung.Geprueft(D(Seite() with { Breite = double.NaN }), 5));
        Assert.Null(Rohpruefung.Geprueft(D(Seite() with { Drehung = 45 }), 5));
        Assert.Null(Rohpruefung.Geprueft(D(Seite() with { Woerter = null! }), 5));

        var gut = Rohpruefung.Geprueft(D(Seite(new("A\u202Eb\u0007", 1, 1, 5, 3, 500), new("weit", 9e9, 1, 1, 1), new("nan", double.NaN, 1, 1, 1), new("\u0001", 1, 1, 1, 1))), 5)!;
        Assert.Equal(("Ab", 100), (Assert.Single(gut.Seiten[0].Woerter).T, gut.Seiten[0].Woerter[0].S));
    }

    [Fact]
    public void Step_nennt_keine_sichere_Nummer_und_keine_Masse()
    {
        var baugruppe = Stepregeln.Auswerten(new("AP214", "x.stp", "mm", ["4711-01 Rev. B", "4711-02", "Schraube"]), "4711-01.stp");
        Assert.Equal((Verlaesslichkeit.Unsicher, "B"), (baugruppe.Felder[0].Vorschlag!.Verlaesslichkeit, baugruppe.Felder[1].Vorschlag!.Wert));
        Assert.Equal("4711-02", Assert.Single(baugruppe.Felder[0].Weitere).Wert);
        Assert.Null(baugruppe.GewichtKg);
        Assert.Equal(Feldstand.NichtGefunden, Stepregeln.Auswerten(new("AP242", null, null, ["Teil"]), "x.stp").Felder[0].Stand);
    }
}
