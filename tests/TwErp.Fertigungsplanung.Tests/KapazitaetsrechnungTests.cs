using TwErp.Fertigungsplanung.Demo;
using TwErp.Fertigungsplanung.Domain;

namespace TwErp.Fertigungsplanung.Tests;

public class KapazitaetsrechnungTests
{
    private static readonly Schichtmodell ZweiSchicht = Demostamm.Schichtmodelle.Single(m => m.Name == Demostamm.ZweiSchicht);
    private static readonly Schichtmodell EinSchicht = Demostamm.Schichtmodelle.Single(m => m.Name == Demostamm.EinSchicht);
    private static readonly Kapazitaetsparameter Laser = new(1, 85m, ZweiSchicht);

    private static Schichtmodell Modell(params Schicht[] schichten) => new("Test", schichten);

    private static Schicht S(DayOfWeek tag, int vonH, int vonM, int bisH, int bisM, int pause) => new(tag, new TimeOnly(vonH, vonM), new TimeOnly(bisH, bisM), pause);

    [Fact]
    public void Demo_Schichtmodelle_haben_15_bzw_8_Stunden_je_Werktag()
    {
        Assert.Null(ZweiSchicht.Pruefe());
        Assert.Equal(15m, ZweiSchicht.NettoStunden(DayOfWeek.Monday));
        Assert.Equal(0m, ZweiSchicht.NettoStunden(DayOfWeek.Saturday));
        Assert.Equal(75m, ZweiSchicht.StundenJeWoche);
        Assert.Equal(40m, EinSchicht.StundenJeWoche);
    }

    [Fact]
    public void Laser_mit_85_Prozent_hat_12_75_h_je_Tag_und_63_75_h_je_Woche()
    {
        Assert.Equal(12.75m, Kapazitaetsrechnung.Tagesstunden(Laser, DayOfWeek.Friday));
        Assert.Equal(63.75m, Kapazitaetsrechnung.Standardwoche(Laser));
    }

    [Fact]
    public void Schweissplatz_mit_2_Plaetzen_1_Schicht_75_Prozent_hat_60_h_je_Woche() =>
        Assert.Equal(60m, Kapazitaetsrechnung.Standardwoche(new Kapazitaetsparameter(2, 75m, EinSchicht)));

    [Fact]
    public void Osterwochen_2027_verlieren_je_einen_Tag()
    {
        var kalender = Feiertage.Bundesweit(2027);
        var k = Kapazitaetsrechnung.Berechne(Laser, kalender, new DateOnly(2027, 3, 22), new DateOnly(2027, 4, 18));

        Assert.Equal([12, 13, 14, 15], k.Wochen.Select(w => w.Kalenderwoche));
        Assert.Equal([51m, 51m, 63.75m, 63.75m], k.Wochen.Select(w => w.Stunden));
        Assert.Equal([4, 4, 5, 5], k.Wochen.Select(w => w.Arbeitstage));
        Assert.Equal(229.5m, k.Summe);
        var karfreitag = k.Tage.Single(t => t.Datum == new DateOnly(2027, 3, 26));
        Assert.Equal(("Karfreitag", 0m, 15m, 5), (karfreitag.Kalendertag, karfreitag.Stunden, karfreitag.Schichtstunden, karfreitag.Wochentag));
    }

    [Fact]
    public void Wochen_am_Rand_des_Zeitraums_werden_beschnitten_und_Jahreswechsel_nach_ISO_gezaehlt()
    {
        // 31.12.2026 ist ein Donnerstag: KW 53/2026 reicht bis Sonntag, 03.01.2027.
        var k = Kapazitaetsrechnung.Berechne(Laser, [], new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 5));

        Assert.Equal([(2026, 53), (2027, 1)], k.Wochen.Select(w => (w.Jahr, w.Kalenderwoche)));
        Assert.Equal((new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 3), 2, 25.5m), (k.Wochen[0].Von, k.Wochen[0].Bis, k.Wochen[0].Arbeitstage, k.Wochen[0].Stunden));
        Assert.Equal(25.5m, k.Wochen[1].Stunden);
    }

    [Fact]
    public void Nachtschicht_ueber_Mitternacht_zaehlt_zum_Tag_des_Beginns()
    {
        var modell = Modell(S(DayOfWeek.Monday, 22, 0, 6, 0, 30));
        var k = Kapazitaetsrechnung.Berechne(new(1, 100m, modell), [], new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 5));

        Assert.Equal([7.5m, 0m], k.Tage.Select(t => t.Stunden));
    }

    [Fact]
    public void Tageswerte_werden_kaufmaennisch_auf_2_Nachkommastellen_gerundet()
    {
        // 1 h × 50,5 % = 0,505 h → 0,51 (nicht 0,50 wie bei Banker's Rounding)
        Assert.Equal(0.51m, Kapazitaetsrechnung.Tagesstunden(new(1, 50.5m, Modell(S(DayOfWeek.Monday, 8, 0, 9, 0, 0))), DayOfWeek.Monday));
        // 7:20 h × 85 % = 6,2333… → 6,23
        Assert.Equal(6.23m, Kapazitaetsrechnung.Tagesstunden(new(1, 85m, Modell(S(DayOfWeek.Monday, 6, 0, 13, 50, 30))), DayOfWeek.Monday));
    }

    [Theory]
    [InlineData(0, 85, "Plätze")]
    [InlineData(100, 85, "Plätze")]
    [InlineData(1, 0, "Nutzungsgrad")]
    [InlineData(1, 100.1, "Nutzungsgrad")]
    public void Ungueltige_Parameter_werden_mit_deutscher_Meldung_abgelehnt(int plaetze, double nutzungsgrad, string erwartet)
    {
        var ex = Assert.Throws<ArgumentException>(() => Kapazitaetsrechnung.Standardwoche(new(plaetze, (decimal)nutzungsgrad, ZweiSchicht)));
        Assert.Contains(erwartet, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Zeitraum_rueckwaerts_oder_laenger_als_366_Tage_wird_abgelehnt()
    {
        var von = new DateOnly(2027, 1, 1);
        Assert.Contains("vor dem Beginn", Assert.Throws<ArgumentException>(() => Kapazitaetsrechnung.Berechne(Laser, [], von, von.AddDays(-1))).Message, StringComparison.Ordinal);
        Assert.Contains("366", Assert.Throws<ArgumentException>(() => Kapazitaetsrechnung.Berechne(Laser, [], von, von.AddDays(366))).Message, StringComparison.Ordinal);
        Assert.Equal(366, Kapazitaetsrechnung.Berechne(Laser, [], von, von.AddDays(365)).Tage.Count);
    }

    [Fact]
    public void Doppelter_Kalendereintrag_fuer_denselben_Tag_stoert_nicht()
    {
        var tag = new DateOnly(2027, 1, 4);
        var k = Kapazitaetsrechnung.Berechne(Laser, [new(tag, "A"), new(tag, "B")], tag, tag);
        Assert.Equal(("A", 0m), (k.Tage[0].Kalendertag, k.Summe));
    }

    [Fact]
    public void Wochenbeginn_ist_der_Montag()
    {
        Assert.Equal(new DateOnly(2027, 3, 22), Kapazitaetsrechnung.Wochenbeginn(new DateOnly(2027, 3, 28)));
        Assert.Equal(new DateOnly(2027, 3, 22), Kapazitaetsrechnung.Wochenbeginn(new DateOnly(2027, 3, 22)));
    }
}
