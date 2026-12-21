using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Nicht rechenbare Aufträge werden mit einer Meldung abgelehnt, die der Kalkulator
/// in der Oberfläche liest (die API gibt den Text als ProblemDetails "detail" aus).
/// </summary>
public class KalkulationValidierungTests
{
    private static readonly Kalkulationsauftrag Konsole = Beispielkalkulation.Konsole();

    private static string Meldung(ArgumentException ex) => ex.Message.Split(" (Parameter")[0];

    [Theory]
    [InlineData(-0.01, 0)]
    [InlineData(0, -0.01)]
    public void Negative_Material_oder_Sondereinzelkosten_werden_abgelehnt(double mek, double sekf)
    {
        var auftrag = Konsole with { MaterialeinzelkostenJeStueck = (decimal)mek, SondereinzelkostenFertigungJeLos = (decimal)sekf };

        var ex = Assert.Throws<ArgumentException>(() => Zuschlagskalkulation.Berechne(auftrag));

        Assert.Equal("Material- und Sondereinzelkosten dürfen nicht negativ sein.", Meldung(ex));
        Assert.Equal("auftrag", ex.ParamName);
    }

    [Theory]
    [InlineData(-1, 0.5, 58)]
    [InlineData(5, -0.5, 58)]
    [InlineData(5, 0.5, -58)]
    public void Negativer_Arbeitsgang_wird_mit_seiner_Nummer_gemeldet(double tr, double te, double satz)
    {
        var auftrag = Konsole with
        {
            Arbeitsgaenge =
            [
                new Arbeitsgang("0010", "Laser", 15m, 0.62m, 145m),
                new Arbeitsgang("0020", "Entgraten", (decimal)tr, (decimal)te, (decimal)satz),
            ],
        };

        var ex = Assert.Throws<ArgumentException>(() => Zuschlagskalkulation.Berechne(auftrag));

        Assert.Equal("Arbeitsgang 0020: Zeiten und Stundensatz dürfen nicht negativ sein.", Meldung(ex));
    }

    [Fact]
    public void Negative_Fremdleistung_wird_abgelehnt()
    {
        var auftrag = Konsole with { Fremdleistungen = [new Fremdleistung("Pulvern", 3.99m), new Fremdleistung("Gutschrift", -1m)] };

        var ex = Assert.Throws<ArgumentException>(() => Zuschlagskalkulation.Berechne(auftrag));

        Assert.Equal("Fremdleistungen dürfen nicht negativ sein.", Meldung(ex));
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(100)]
    [InlineData(150)]
    public void Skonto_ausserhalb_null_bis_unter_hundert_Prozent_wird_abgelehnt(double skonto)
    {
        var auftrag = Konsole with { Zuschlaege = Konsole.Zuschlaege with { SkontoProzent = (decimal)skonto } };

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => Zuschlagskalkulation.Berechne(auftrag));

        Assert.Equal("Skonto muss zwischen 0 und unter 100 % liegen.", Meldung(ex));
        Assert.Equal((decimal)skonto, ex.ActualValue);
    }

    [Fact]
    public void Losgroesse_null_meldet_den_falschen_Wert()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => Zuschlagskalkulation.Berechne(Beispielkalkulation.Konsole(0)));

        Assert.Equal("Losgröße muss größer 0 sein.", Meldung(ex));
        Assert.Equal(0, ex.ActualValue);
    }
}
