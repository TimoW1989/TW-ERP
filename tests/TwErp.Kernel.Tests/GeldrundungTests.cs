using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;

namespace TwErp.Kernel.Tests;

/// <summary>Kaufmännische Rundung von Geld; die Beträge sind von Hand gerechnet (Konzept Preise, Abschnitt 11).</summary>
public class GeldrundungTests
{
    [Theory]
    [InlineData("72.075", "72.08")] // Nr. 3: 11,625 kg × 6,20
    [InlineData("75.5625", "75.56")] // Nr. 6: 11,625 kg × 6,50
    [InlineData("7.905", "7.91")] // Nr. 12
    [InlineData("0.005", "0.01")]
    [InlineData("0.0049", "0")]
    [InlineData("-0.005", "-0.01")]
    public void Cent_rundet_kaufmaennisch_von_null_weg(string betrag, string erwartet) =>
        Assert.Equal(Zahl(erwartet), Geldrundung.Cent(Zahl(betrag)));

    [Theory]
    [InlineData(Rundungsstufe.Cent, "75.56")]
    [InlineData(Rundungsstufe.FuenfCent, "75.55")] // Nr. 9: 75,5625 × 20 = 1511,25 → 1511 ÷ 20
    [InlineData(Rundungsstufe.ZehnCent, "75.6")]
    [InlineData(Rundungsstufe.Eins, "76")]
    public void Rundungsstufe_wirkt_auf_den_Preis(Rundungsstufe stufe, string erwartet) =>
        Assert.Equal(Zahl(erwartet), Geldrundung.Runden(75.5625m, stufe));

    [Fact]
    public void Der_Rest_geteilter_Zahlen_kostet_keinen_Cent()
    {
        // Rüsten 23,5 min zu 95 €/h, 8,5 min zu 110 €/h, 23 min zu 55 €/h: (2.232,5 + 935 + 1.265) ÷ 60 = 4.432,5 ÷ 60 = 73,875 → 73,88 €. Einzeln geteilt und addiert ergibt decimal 73,874999….
        var summe = (95m * 23.5m / 60m) + (110m * 8.5m / 60m) + (55m * 23m / 60m);
        Assert.NotEqual(73.875m, summe);
        Assert.Equal(73.88m, Geldrundung.Cent(summe));
        Assert.Equal(73.90m, Geldrundung.Runden(summe, Rundungsstufe.FuenfCent)); // 73,875 × 20 = 1.477,5 → 1.478 ÷ 20
        // Ein echter Unterschied bleibt: 13 Stellen hinter dem Komma sind kein Rechenrest.
        Assert.Equal(73.87m, Geldrundung.Cent(73.8749999999999m));
    }

    [Fact]
    public void Positionswert_rechnet_mit_dem_gerundeten_Preis()
    {
        // Nr. 3: 72,08 × 10 = 720,80 (ungerundet wären es 720,75); 12,50 je 100 Stk × 250 = 31,25.
        Assert.Equal(720.80m, Geldrundung.Positionswert(72.08m, 10m, 1m));
        Assert.Equal(31.25m, Geldrundung.Positionswert(12.50m, 250m, 100m));
        Assert.Throws<ArgumentOutOfRangeException>(() => Geldrundung.Positionswert(1m, 1m, 0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => Geldrundung.Runden(1m, (Rundungsstufe)3));
    }

    [Property]
    public Property Weicht_hoechstens_um_die_halbe_Stufe_ab_und_trifft_ein_Vielfaches() =>
        Prop.ForAll(ArbMap.Default.ArbFor<int>(), Gen.Elements(Enum.GetValues<Rundungsstufe>()).ToArbitrary(), (zehntausendstel, stufe) =>
        {
            var betrag = zehntausendstel / 10_000m;
            var gerundet = Geldrundung.Runden(betrag, stufe);
            var schritt = 1m / (int)stufe;
            return Math.Abs(gerundet - betrag) <= schritt / 2 && gerundet % schritt == 0 && Geldrundung.Runden(gerundet, stufe) == gerundet
                && (gerundet == betrag || Math.Abs(gerundet - betrag) < schritt / 2 || Math.Abs(gerundet) > Math.Abs(betrag));
        });

    private static decimal Zahl(string text) => decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
