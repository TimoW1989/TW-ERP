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

    [Fact]
    public void Negative_Materialkosten_werden_abgelehnt()
    {
        var ex = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(Konsole with { MaterialeinzelkostenJeStueck = -0.01m }));

        Assert.Equal("Materialeinzelkosten darf nicht negativ sein.", Meldung(ex));
    }

    [Theory]
    [InlineData(-1, 0.5, 58, "Rüstzeit")]
    [InlineData(5, -0.5, 58, "Stückzeit")]
    [InlineData(5, 0.5, -58, "Maschinensatz")]
    public void Negativer_Arbeitsgang_wird_mit_seiner_Nummer_gemeldet(double tr, double te, double satz, string feld)
    {
        var auftrag = Konsole with
        {
            Arbeitsgaenge =
            [
                new Arbeitsgang("0010", "Laser", 15m, 0.62m, 145m),
                new Arbeitsgang("0020", "Entgraten", (decimal)tr, (decimal)te, (decimal)satz),
            ],
        };

        var ex = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(auftrag));

        Assert.Equal($"Arbeitsgang 0020: {feld} darf nicht negativ sein.", Meldung(ex));
    }

    [Fact]
    public void Negativer_Fremdpreis_wird_abgelehnt()
    {
        var auftrag = Konsole with { Arbeitsgaenge = [new Arbeitsgang("0050", "Pulvern", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.JeStueck, -1m))] };

        var ex = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(auftrag));

        Assert.Equal("Arbeitsgang 0050: Preis darf nicht negativ sein.", Meldung(ex));
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(100)]
    [InlineData(150)]
    public void Skonto_ausserhalb_null_bis_unter_hundert_Prozent_wird_abgelehnt(double skonto)
    {
        var auftrag = Konsole with { Zuschlaege = Konsole.Zuschlaege with { SkontoProzent = (decimal)skonto } };

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => Rechenkern.Berechne(auftrag));

        Assert.Equal("Skonto muss zwischen 0 und unter 100 % liegen.", Meldung(ex));
        Assert.Equal((decimal)skonto, ex.ActualValue);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100)]
    public void Ausschuss_ausserhalb_null_bis_unter_hundert_Prozent_wird_abgelehnt(double ausschuss)
    {
        var ex = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(Konsole with { AusschussProzent = (decimal)ausschuss }));

        Assert.Equal("Ausschuss muss zwischen 0 und unter 100 % liegen.", Meldung(ex));
    }

    [Fact]
    public void Losgroesse_null_meldet_den_falschen_Wert()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => Rechenkern.Berechne(Beispielkalkulation.Konsole(0)));

        Assert.Equal("Losgröße muss größer 0 sein.", Meldung(ex));
        Assert.Equal(0, ex.ActualValue);
    }
}
