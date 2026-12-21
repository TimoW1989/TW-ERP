using TwErp.Fertigungsplanung.Domain;

namespace TwErp.Fertigungsplanung.Tests;

/// <summary>Betriebskalender (Kern-Schnittstelle IBetriebskalender): Montag bis Freitag ohne Feiertage und Betriebsurlaub.</summary>
public class ArbeitstageTests
{
    private static readonly HashSet<DateOnly> Frei = [new(2026, 12, 25), new(2026, 12, 28), new(2026, 12, 29), new(2026, 12, 30), new(2026, 12, 31), new(2027, 1, 1)];

    [Theory]
    [InlineData("2026-12-21", true)]
    [InlineData("2026-12-24", true)]
    [InlineData("2026-12-25", false)]
    [InlineData("2026-12-26", false)]
    [InlineData("2026-12-27", false)]
    [InlineData("2026-12-29", false)]
    [InlineData("2027-01-04", true)]
    public void Arbeitstag_ist_Montag_bis_Freitag_ohne_Kalendertage(string tag, bool erwartet) =>
        Assert.Equal(erwartet, Arbeitstage.IstArbeitstag(DateOnly.Parse(tag, System.Globalization.CultureInfo.InvariantCulture), Frei));

    [Theory]
    [InlineData("2026-12-24", 0, "2026-12-24")]
    [InlineData("2026-12-25", 0, "2027-01-04")]
    [InlineData("2026-12-24", 1, "2027-01-04")]
    [InlineData("2026-12-21", 3, "2026-12-24")]
    [InlineData("2027-01-04", -1, "2026-12-24")]
    [InlineData("2026-12-27", -1, "2026-12-23")]
    [InlineData("2026-12-27", 0, "2027-01-04")]
    public void Verschieben_ueberspringt_freie_Tage(string ab, int anzahl, string erwartet) =>
        Assert.Equal(DateOnly.Parse(erwartet, System.Globalization.CultureInfo.InvariantCulture),
            Arbeitstage.Verschieben(DateOnly.Parse(ab, System.Globalization.CultureInfo.InvariantCulture), anzahl, Frei));

    [Fact]
    public void Zaehlen_schliesst_beide_Enden_ein()
    {
        Assert.Equal(4, Arbeitstage.Zaehlen(new(2026, 12, 21), new(2026, 12, 27), Frei));
        Assert.Equal(0, Arbeitstage.Zaehlen(new(2026, 12, 28), new(2027, 1, 3), Frei));
        Assert.Equal(0, Arbeitstage.Zaehlen(new(2026, 12, 22), new(2026, 12, 21), Frei));
        Assert.Equal(1, Arbeitstage.Zaehlen(new(2026, 12, 22), new(2026, 12, 22), Frei));
    }

    [Fact]
    public void Kalender_ohne_Arbeitstage_bricht_ab_statt_endlos_zu_suchen()
    {
        var alle = Enumerable.Range(0, 5000).Select(i => new DateOnly(2026, 1, 1).AddDays(i)).ToHashSet();
        Assert.Throws<InvalidOperationException>(() => Arbeitstage.Verschieben(new DateOnly(2026, 1, 1), 1, alle));
    }
}
