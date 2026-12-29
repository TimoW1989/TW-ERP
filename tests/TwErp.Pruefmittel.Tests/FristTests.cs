using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Tests;

/// <summary>Fälligkeit und Einsetzbarkeit; Referenzwerte aus dem Konzept, Abschnitt 6.</summary>
public sealed class FristTests
{
    private const int Vorlauf = 30;

    [Theory]
    [InlineData("2027-01-15", 12, "2028-01-31")]
    [InlineData("2028-02-29", 12, "2029-02-28")]
    [InlineData("2027-02-28", 12, "2028-02-29")]
    [InlineData("2026-12-31", 1, "2027-01-31")]
    [InlineData("2027-01-31", 1, "2027-02-28")]
    [InlineData("2028-01-31", 1, "2028-02-29")]
    [InlineData("2026-11-01", 2, "2027-01-31")]
    [InlineData("2026-12-01", 24, "2028-12-31")]
    public void Faellig_am_Monatsende(string kalibriert, int monate, string erwartet) =>
        Assert.Equal(DateOnly.Parse(erwartet, null), Pruefmittelregeln.Faelligkeit(DateOnly.Parse(kalibriert, null), monate));

    [Property]
    public Property Faellig_ist_immer_ein_Monatsende_im_richtigen_Monat() => Prop.ForAll(Gen.Choose(0, 40_000).ToArbitrary(), Gen.Choose(1, Pruefmittelregeln.IntervallMax).ToArbitrary(), (tage, monate) =>
    {
        var k = new DateOnly(1990, 1, 1).AddDays(tage);
        var f = Pruefmittelregeln.Faelligkeit(k, monate);
        return f.AddDays(1).Day == 1 && ((f.Year - k.Year) * 12) + f.Month - k.Month == monate;
    });

    [Theory]
    [InlineData("2027-12-31", Kalibrierfrist.InOrdnung)]
    [InlineData("2028-01-01", Kalibrierfrist.BaldFaellig)]
    [InlineData("2028-01-31", Kalibrierfrist.BaldFaellig)]
    [InlineData("2028-02-01", Kalibrierfrist.Ueberfaellig)]
    public void Frist_kippt_an_festen_Tagen(string stichtag, Kalibrierfrist erwartet) => Assert.Equal(erwartet, Pruefmittelregeln.Frist(new(2028, 1, 31), DateOnly.Parse(stichtag, null), Vorlauf));

    [Fact]
    public void Ueberfaellig_sperrt_ab_dem_Tag_danach_und_nur_mit_Frist()
    {
        var stand = new Pruefmittelstand(Pruefmittelklasse.Ueberwacht, Pruefmittelstatus.Frei, null, new(2028, 1, 31), null);
        Assert.Null(Pruefmittelregeln.Hindernis(stand, new(2028, 1, 31)));
        Assert.Equal("Die Kalibrierung ist seit dem 01.02.2028 überfällig.", Pruefmittelregeln.Hindernis(stand, new(2028, 2, 1)));
        Assert.Null(Pruefmittelregeln.Hindernis(stand with { Klasse = Pruefmittelklasse.Hilfsmittel }, new(2028, 2, 1)));
    }

    [Fact]
    public void Uebersteuern_gilt_bis_zum_letzten_Tag_und_nie_gegen_eine_Sperre()
    {
        var stand = new Pruefmittelstand(Pruefmittelklasse.Ueberwacht, Pruefmittelstatus.Frei, null, new(2028, 1, 31), new(2028, 2, 14));
        Assert.Null(Pruefmittelregeln.Hindernis(stand, new(2028, 2, 14)));
        Assert.NotNull(Pruefmittelregeln.Hindernis(stand, new(2028, 2, 15)));
        Assert.Equal("Gesperrt: Heruntergefallen", Pruefmittelregeln.Hindernis(stand with { Status = Pruefmittelstatus.Gesperrt, Sperrtext = "Heruntergefallen" }, new(2028, 2, 1)));
    }

    [Theory]
    [InlineData(14, "2028-02-28")]
    [InlineData(99, "2028-02-28")]
    [InlineData(3, "2028-02-17")]
    [InlineData(0, "2028-02-14")]
    public void Verlaengern_verschafft_keine_weiteren_Tage(int tage, string erwartet)
    {
        var seit = new DateOnly(2028, 2, 14);
        Assert.Equal(DateOnly.Parse(erwartet, null), Pruefmittelregeln.UebersteuernBisHoechstens(seit.AddDays(10), seit, tage));
        Assert.Equal(DateOnly.Parse(erwartet, null), Pruefmittelregeln.UebersteuernBisHoechstens(seit, null, tage));
    }

    /// <summary>G = 0,02 + 0,00005 · 300 = 0,035; auf der Grenze gilt als eingehalten.</summary>
    [Fact]
    public void Fehlergrenze_mit_Laengenanteil()
    {
        var g = new Fehlergrenze(0.02m, 0.00005m);
        Assert.Equal(0.035m, g.Bei(300m));
        Assert.False(Pruefmittelregeln.UeberGrenze(-0.035m, g, 300m));
        Assert.True(Pruefmittelregeln.UeberGrenze(0.036m, g, 300m));
        // Mit Gleitkomma läge 1,03 − 1,00 über 0,03.
        Assert.False(Pruefmittelregeln.UeberGrenze(1.03m - 1.00m, new(0.03m), null));
    }

    [Fact]
    public void Katalog_ist_schluessig()
    {
        Assert.Equal(Typkatalog.AbWerk.Count, Typkatalog.AbWerk.Select(t => t.Schluessel).Distinct().Count());
        Assert.All(Typkatalog.AbWerk, t =>
        {
            Assert.Matches("^[A-Z0-9_]{1,40}$", t.Schluessel);
            Assert.Equal(t.Klasse == Pruefmittelklasse.Hilfsmittel, t.IntervallMonate is null && t.Weg == Kalibrierweg.Keiner);
            Assert.True(t.Einheit is null || Pruefmittelregeln.Einheiten.Contains(t.Einheit));
            Assert.True(t.Von is null || t.Bis > t.Von);
        });
    }

    [Fact]
    public void Eigene_Zeilen_ersetzen_den_Katalog_und_kommen_dazu()
    {
        var typen = Typkatalog.Mit([Typkatalog.AbWerk[0] with { IntervallMonate = 6 }, new("EIGEN", "Ätzlehre", "Tiefe", Pruefmittelklasse.Hilfsmittel, Kalibrierweg.Keiner, null)]);
        Assert.Equal(Typkatalog.AbWerk.Count + 1, typen.Count);
        Assert.Equal(6, typen.Single(t => t.Schluessel == Typkatalog.AbWerk[0].Schluessel).IntervallMonate);
        Assert.Equal("EIGEN", typen[0].Schluessel);
    }
}
