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
}
