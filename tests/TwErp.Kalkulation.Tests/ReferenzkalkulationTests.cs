using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Referenzkalkulation "Konsole 3 mm" bei 50 Stück. Diese Werte sind von Hand
/// nachgerechnet und stehen so in den GUI-Entwürfen und im Designsystem.
/// Ändert eine neue Version der Kalkulation einen dieser Beträge, ist das ein Fehler,
/// bis jemand die Referenz bewusst neu festlegt.
/// </summary>
public class ReferenzkalkulationTests
{
    private readonly Kalkulationsergebnis _ergebnis = Zuschlagskalkulation.Berechne(Beispielkalkulation.Konsole(50));

    [Theory]
    [InlineData("10", 4.64)]   // Materialeinzelkosten
    [InlineData("20", 0.37)]   // MGK 8 %
    [InlineData("30", 5.01)]   // Materialkosten
    [InlineData("40", 8.75)]   // Fertigungskosten, 4 Arbeitsgänge
    [InlineData("50", 0.90)]   // SEKF 45 € / 50 Stk
    [InlineData("60", 3.99)]   // Pulverbeschichten
    [InlineData("70", 0.40)]   // FLZ 10 %
    [InlineData("80", 19.05)]  // Herstellkosten
    [InlineData("90", 1.71)]   // VwGK 9 %
    [InlineData("100", 1.14)]  // VtGK 6 %
    [InlineData("110", 21.90)] // Selbstkosten
    [InlineData("120", 2.63)]  // Gewinn 12 %
    [InlineData("130", 0.50)]  // Skonto 2 % im Hundert
    [InlineData("140", 25.03)] // Verkaufspreis je Stück
    public void Schemazeile_entspricht_Referenz(string zeile, double erwartet)
    {
        var z = _ergebnis.Schema.Single(s => s.Zeile == zeile);
        Assert.Equal((decimal)erwartet, z.Betrag);
    }

    [Fact]
    public void Zwischensummen_sind_Summe_der_angezeigten_Zeilen()
    {
        decimal B(string zeile) => _ergebnis.Schema.Single(s => s.Zeile == zeile).Betrag;

        Assert.Equal(B("10") + B("20"), B("30"));
        Assert.Equal(B("30") + B("40") + B("50") + B("60") + B("70"), B("80"));
        Assert.Equal(B("80") + B("90") + B("100"), B("110"));
        Assert.Equal(B("110") + B("120") + B("130"), B("140"));
    }

    [Fact]
    public void Kennzahlen_passen_zum_Schema()
    {
        Assert.Equal(19.05m, _ergebnis.Herstellkosten);
        Assert.Equal(21.90m, _ergebnis.Selbstkosten);
        Assert.Equal(25.03m, _ergebnis.VerkaufspreisJeStueck);
        Assert.Equal(1251.50m, _ergebnis.VerkaufspreisJeLos);
    }

    [Fact]
    public void Arbeitsgangkosten_folgen_tr_durch_n_plus_te()
    {
        var laser = _ergebnis.Arbeitsgaenge.Single(a => a.Nummer == "0010");

        // (15 / 50 + 0,62) min × 145 €/h / 60 = 2,2233 €
        Assert.Equal(0.92m, laser.ZeitJeStueckMin);
        Assert.Equal(2.22m, laser.KostenJeStueck);
    }

    [Fact]
    public void Rechenweg_erklaert_Sondereinzelkosten()
    {
        var sekf = _ergebnis.Schema.Single(s => s.Zeile == "50");
        Assert.Equal("45,00\u00a0€ je Los / 50 Stk", sekf.Rechenweg);
    }

    [Fact]
    public void Schema_zeigt_alle_Zeilen_in_Schemareihenfolge_mit_Bezeichnung_und_Art()
    {
        (string Zeile, string Bezeichnung, ZeilenArt Art)[] erwartet =
        [
            ("10", "Materialeinzelkosten", ZeilenArt.Position),
            ("20", "Materialgemeinkosten", ZeilenArt.Position),
            ("30", "Materialkosten", ZeilenArt.Zwischensumme),
            ("40", "Fertigungskosten", ZeilenArt.Position),
            ("50", "Sondereinzelkosten Fertigung", ZeilenArt.Position),
            ("60", "Fremdleistungen", ZeilenArt.Position),
            ("70", "Fremdleistungszuschlag", ZeilenArt.Position),
            ("80", "Herstellkosten", ZeilenArt.Zwischensumme),
            ("90", "Verwaltungsgemeinkosten", ZeilenArt.Position),
            ("100", "Vertriebsgemeinkosten", ZeilenArt.Position),
            ("110", "Selbstkosten", ZeilenArt.Zwischensumme),
            ("120", "Gewinn", ZeilenArt.Position),
            ("130", "Skonto im Hundert", ZeilenArt.Position),
            ("140", "Verkaufspreis je Stück", ZeilenArt.Ergebnis),
        ];

        Assert.Equal(erwartet, _ergebnis.Schema.Select(z => (z.Zeile, z.Bezeichnung, z.Art)));
    }

    [Theory]
    [InlineData("20", 4.64, 8)]   // MGK auf MEK
    [InlineData("70", 3.99, 10)]  // FLZ auf Fremdleistungen
    [InlineData("90", 19.05, 9)]  // VwGK auf HK
    [InlineData("100", 19.05, 6)] // VtGK auf HK
    [InlineData("120", 21.90, 12)] // Gewinn auf SK
    [InlineData("130", 24.53, 2)] // Skonto auf Barverkaufspreis
    public void Zuschlagszeilen_nennen_Basis_und_Satz(string zeile, double basis, double satz)
    {
        var z = _ergebnis.Schema.Single(s => s.Zeile == zeile);
        Assert.Equal((decimal)basis, z.Basis);
        Assert.Equal((decimal)satz, z.SatzProzent);
    }

    [Fact]
    public void Arbeitsgangliste_entspricht_Referenz()
    {
        (string Nummer, string Bezeichnung, decimal Zeit, decimal Kosten)[] erwartet =
        [
            ("0010", "Laser TruLaser 3030", 0.92m, 2.22m), // (15 / 50 + 0,62) × 145 / 60 = 2,2233
            ("0020", "Entgraten", 0.90m, 0.87m),           // (5 / 50 + 0,8) × 58 / 60 = 0,87
            ("0030", "Kanten", 1.60m, 2.53m),              // (25 / 50 + 1,1) × 95 / 60 = 2,5333
            ("0040", "Schweißen MAG", 2.60m, 3.12m),       // (10 / 50 + 2,4) × 72 / 60 = 3,12
        ];

        Assert.Equal(erwartet, _ergebnis.Arbeitsgaenge.Select(a => (a.Nummer, a.Bezeichnung, a.ZeitJeStueckMin, a.KostenJeStueck)));
    }

    [Fact]
    public void Fertigungskosten_rechnen_mit_ungerundeten_Arbeitsgangkosten()
    {
        // Summe der gerundeten Arbeitsgänge wäre 8,74 €; ungerundet 8,7467 € -> 8,75 €
        Assert.Equal(8.74m, _ergebnis.Arbeitsgaenge.Sum(a => a.KostenJeStueck));
        Assert.Equal(8.75m, _ergebnis.Fertigungskosten);
    }

    [Fact]
    public void Ergebnis_traegt_Teilebezeichnung_und_Fremdleistung_im_Rechenweg()
    {
        Assert.Equal("Konsole 3 mm, gelasert und gekantet", _ergebnis.Bezeichnung);
        Assert.Equal("Pulverbeschichten RAL 7016", _ergebnis.Schema.Single(s => s.Zeile == "60").Rechenweg);
        Assert.Equal(5.01m, _ergebnis.Materialkosten);
    }

    [Fact]
    public void Beispiel_rechnet_ohne_Angabe_mit_Losgroesse_50()
    {
        Assert.Equal(50, Beispielkalkulation.Konsole().Losgroesse);
    }
}
