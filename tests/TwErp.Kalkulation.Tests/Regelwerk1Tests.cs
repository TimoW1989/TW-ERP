using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Regelwerk 1 ist eingefroren (Annahme A7): es rechnet die Schnappschüsse des Altbestands. Die Werte sind die bis
/// v2026.12.5 gültigen Referenzen der Konsole; ändert sich einer, ändern sich die Preise alter Kalkulationen.
/// </summary>
public class Regelwerk1Tests
{
    private static readonly Regelwerk1.Auftrag Konsole = Regelwerk1.Aus(Beispielkalkulation.Konsole(50));

    private static decimal B(IReadOnlyList<Schemazeile> zeilen, string zeile) => zeilen.Single(s => s.Zeile == zeile).Betrag;

    [Theory]
    [InlineData("10", 4.64)]
    [InlineData("20", 0.37)]
    [InlineData("30", 5.01)]
    [InlineData("40", 8.75)]
    [InlineData("50", 0.90)]
    [InlineData("60", 3.99)]
    [InlineData("70", 0.40)]
    [InlineData("80", 19.05)]
    [InlineData("90", 1.71)]
    [InlineData("100", 1.14)]
    [InlineData("110", 21.90)]
    [InlineData("120", 2.63)]
    [InlineData("130", 0.50)]
    [InlineData("140", 25.03)]
    public void Konsole_50_Stk_wie_bis_v2026_12_5(string zeile, double erwartet)
    {
        Assert.Equal((decimal)erwartet, B(Regelwerk1.Berechne(Konsole), zeile));
    }

    [Fact]
    public void Migrierter_Auftrag_wird_ins_alte_Format_zurueckgefuehrt()
    {
        Assert.Equal(45m, Konsole.SondereinzelkostenFertigungJeLos);
        Assert.Equal([145m, 58m, 95m, 72m], Konsole.Arbeitsgaenge.Select(a => a.StundensatzEuro));
        Assert.Equal(3.99m, Assert.Single(Konsole.Fremdleistungen).PreisJeStueck);
    }

    [Fact]
    public void Schnappschuss_Konsole_1_Stk_behaelt_den_alten_Preis()
    {
        var s = Regelwerk1.Schnappschuss(Beispielkalkulation.Konsole(1), DateTimeOffset.UnixEpoch);

        Assert.Equal(Regelwerk1.Nummer, s.Regelwerk);
        Assert.Equal(202.36m, s.VerkaufspreisJeStueck);
        Assert.Equal(202.36m, s.PreisJePreiseinheit);
        Assert.Equal(1, s.Preiseinheit);
    }

    [Fact]
    public void Schnappschuss_Konsole_50_Stk()
    {
        var s = Regelwerk1.Schnappschuss(Beispielkalkulation.Konsole(50), DateTimeOffset.UnixEpoch);

        Assert.Equal(19.05m, s.HerstellkostenJeStueck);
        Assert.Equal(25.03m, s.VerkaufspreisJeStueck);
        Assert.Equal(1251.50m, s.Positionswert);
        Assert.Equal(14, s.Schema.Count);
    }

    [Fact]
    public void Zuschlag_genau_auf_halben_Cent_wird_aufgerundet()
    {
        var auftrag = new Regelwerk1.Auftrag("Teil", 1, 10.25m, null, [], 0m, [], new Zuschlagssaetze(10m, 0m, 0m, 0m, 0m, 0m));

        Assert.Equal(1.03m, B(Regelwerk1.Berechne(auftrag), "20"));
    }

    [Fact]
    public void Losgroesse_null_wird_abgelehnt()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Regelwerk1.Berechne(Konsole with { Losgroesse = 0 }));
    }
}
