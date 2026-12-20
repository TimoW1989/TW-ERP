using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

public class ZuschlagskalkulationTests
{
    [Fact]
    public void Staffel_wird_mit_steigender_Losgroesse_guenstiger()
    {
        var staffel = Zuschlagskalkulation.Staffel(Beispielkalkulation.Konsole(), [500, 1, 50, 10, 100, 50]);

        Assert.Equal([1, 10, 50, 100, 500], staffel.Select(s => s.Losgroesse));
        for (var i = 1; i < staffel.Count; i++)
        {
            Assert.True(staffel[i].VerkaufspreisJeStueck < staffel[i - 1].VerkaufspreisJeStueck,
                $"Preis bei {staffel[i].Losgroesse} Stk ist nicht niedriger als bei {staffel[i - 1].Losgroesse} Stk.");
        }
    }

    [Fact]
    public void Losgroesse_eins_traegt_die_volle_Ruestzeit()
    {
        var e = Zuschlagskalkulation.Berechne(Beispielkalkulation.Konsole(1));
        var kanten = e.Arbeitsgaenge.Single(a => a.Nummer == "0030");

        // (25 / 1 + 1,1) min × 95 €/h / 60 = 41,325 € -> 41,33 €
        Assert.Equal(41.33m, kanten.KostenJeStueck);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Losgroesse_muss_positiv_sein(int n)
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => Zuschlagskalkulation.Berechne(Beispielkalkulation.Konsole(n)));
        Assert.StartsWith("Losgröße muss größer 0 sein.", ex.Message);
    }

    [Fact]
    public void Negative_Zeiten_werden_abgelehnt()
    {
        var auftrag = Beispielkalkulation.Konsole() with
        {
            Arbeitsgaenge = [new Arbeitsgang("0010", "Laser", -1m, 0.5m, 145m)],
        };

        Assert.Throws<ArgumentException>(() => Zuschlagskalkulation.Berechne(auftrag));
    }

    [Fact]
    public void Ohne_Fremdleistung_entfallen_FL_und_FLZ()
    {
        var e = Zuschlagskalkulation.Berechne(Beispielkalkulation.Konsole() with { Fremdleistungen = [] });

        Assert.Equal(0m, e.Schema.Single(s => s.Zeile == "60").Betrag);
        Assert.Equal(0m, e.Schema.Single(s => s.Zeile == "70").Betrag);
        Assert.Equal(19.05m - 3.99m - 0.40m, e.Herstellkosten);
    }

    [Theory]
    [InlineData(0.005, 0.01)]
    [InlineData(0.004, 0.00)]
    [InlineData(2.345, 2.35)]
    public void Rundung_ist_kaufmaennisch(double betrag, double erwartet)
    {
        Assert.Equal((decimal)erwartet, Zuschlagskalkulation.Cent((decimal)betrag));
    }
}
