using FsCheck.Xunit;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Auftrag.Persistenz;

namespace TwErp.Auftrag.Tests;

/// <summary>Rückstand, Termintreue und wer sich kümmert (Konzept Auftrag, 11 und Handrechnungen 11 und 12).</summary>
public sealed class RueckstandTests
{
    private static readonly DateOnly Erster = new(2027, 3, 1);
    private static readonly DateOnly Zweiter = new(2027, 3, 15);

    [Fact]
    public void Handrechnung_11_Rueckstand_und_Termintreue()
    {
        // 500 Stück: 200 zum 01.03., 300 zum 15.03.2027. Geliefert 200 am 26.02. und 250 am 17.03. Stichtag Freitag, 19.03.
        var offen = Lieferregel.Offen(300m, 250m, erledigt: false);
        Assert.Equal(50m, offen);
        Assert.Equal(690.00m, Rueckstandsregel.Wert(offen, 13.80m, 1));
        Assert.Equal(4, Terminregel.ArbeitstageMontagBisFreitag(Zweiter.AddDays(1), new(2027, 3, 19))); // 16., 17., 18., 19.
        var gehalten = new[]
        {
            Rueckstandsregel.Puenktlich(Erster, erledigt: true, new(2027, 2, 26)),
            Rueckstandsregel.Puenktlich(Zweiter, erledigt: false, new(2027, 3, 17)),
        };
        Assert.Equal([true, false], gehalten);
        Assert.Equal(50, Rueckstandsregel.Termintreue(gehalten.Count(x => x), gehalten.Length));
    }

    [Theory] // Ohne Betriebskalender: Montag bis Freitag. Mit Kalender prüft es Stichtag_ist_der_letzte_Arbeitstag_bis_heute.
    [InlineData(18, 18)] // Donnerstag
    [InlineData(19, 19)]
    [InlineData(20, 19)]
    [InlineData(21, 19)]
    [InlineData(22, 22)] // Montag
    public async Task Stichtag_ist_der_letzte_Arbeitstag_bis_heute(int heute, int erwartet)
    {
        await using var ohneKalender = new ServiceCollection().BuildServiceProvider();
        Assert.Equal(new DateOnly(2027, 3, erwartet), await new Termindienst(null!, ohneKalender).StichtagAsync(new(2027, 3, heute), default));
    }

    [Theory] // 300 Stück, 10 % Unterlieferung erlaubt: ab 270 ist die Lieferung erledigt.
    [InlineData(250, 17, false, false)]
    [InlineData(280, 17, true, false)]
    [InlineData(280, 15, true, true)]
    [InlineData(280, 16, true, false)]
    public void Handrechnung_12_Unterlieferung(int geliefert, int tag, bool erledigt, bool puenktlich)
    {
        Assert.Equal(erledigt, Lieferregel.Erledigt(300m, geliefert, 10m));
        Assert.Equal(puenktlich, Rueckstandsregel.Puenktlich(Zweiter, erledigt, new(2027, 3, tag)));
        Assert.Equal(erledigt ? 0m : 50m, Lieferregel.Offen(300m, geliefert, erledigt));
    }

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(0, 3, 0)]
    [InlineData(1, 3, 33)]
    [InlineData(1, 8, 13)] // 12,5 % rundet auf
    [InlineData(3, 3, 100)]
    public void Termintreue_in_ganzen_Prozent(int puenktlich, int alle, int? prozent) => Assert.Equal(prozent, Rueckstandsregel.Termintreue(puenktlich, alle));

    [Theory]
    [InlineData(12.50, 100, 40, 5.00)]
    [InlineData(0.333, 1, 5, 1.67)] // 1,665
    public void Wert_je_Preiseinheit(double preis, int je, int offen, double wert) => Assert.Equal((decimal)wert, Rueckstandsregel.Wert(offen, (decimal)preis, je));

    [Fact]
    public void Ohne_Preis_kein_Wert() => Assert.Null(Rueckstandsregel.Wert(5m, null, 1));

    [Theory]
    [InlineData(0, false, false, Terminstelle.Keine)]
    [InlineData(1, false, false, Terminstelle.Lieferung)] // erst nach der vergessenen Meldung fragen
    [InlineData(2, false, false, Terminstelle.Kunde)]
    [InlineData(0, true, false, Terminstelle.Kunde)] // droht
    [InlineData(1, true, false, Terminstelle.Kunde)] // auf Halt kann nichts hinausgegangen sein
    [InlineData(9, true, true, Terminstelle.Keine)] // die Änderung liegt schon bei jemandem
    public void Wer_sich_kuemmert(int verzug, bool hindernis, bool andere, Terminstelle stelle) => Assert.Equal(stelle, Rueckstandsregel.Stelle(verzug, hindernis, andere));

    [Theory]
    [InlineData("2027-03-19", "2027-03-19", 1)] // Freitag
    [InlineData("2027-03-20", "2027-03-21", 0)] // Wochenende
    [InlineData("2027-03-20", "2027-03-22", 1)]
    [InlineData("2026-12-30", "2027-01-04", 4)] // über den Jahreswechsel, Feiertage kennt nur der Kalender
    [InlineData("2027-03-19", "2027-03-18", 0)]
    public void Arbeitstage_Montag_bis_Freitag(string von, string bis, int tage) =>
        Assert.Equal(tage, Terminregel.ArbeitstageMontagBisFreitag(DateOnly.Parse(von, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(bis, System.Globalization.CultureInfo.InvariantCulture)));

    [Property]
    public bool Arbeitstage_wie_einzeln_gezaehlt(ushort start, byte laenge)
    {
        var von = new DateOnly(2026, 1, 1).AddDays(start % 4000);
        var einzeln = Enumerable.Range(0, laenge).Count(i => von.AddDays(i).DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));
        return Terminregel.ArbeitstageMontagBisFreitag(von, von.AddDays(laenge - 1)) == einzeln;
    }
}
