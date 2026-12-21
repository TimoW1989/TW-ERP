using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Fertigungsplanung.Domain;

namespace TwErp.Fertigungsplanung.Tests;

/// <summary>Feiertagsvorschlag je Bundesland, Buß- und Bettag, Heiligabend/Silvester, Kürzel.</summary>
public class LandesfeiertageTests
{
    [Theory]
    [InlineData("BW", 12)]
    [InlineData("BY", 13)]
    [InlineData("BE", 10)]
    [InlineData("BB", 12)]
    [InlineData("HB", 10)]
    [InlineData("HH", 10)]
    [InlineData("HE", 12)]
    [InlineData("MV", 11)]
    [InlineData("NI", 10)]
    [InlineData("NW", 11)]
    [InlineData("RP", 11)]
    [InlineData("SL", 12)]
    [InlineData("SN", 11)]
    [InlineData("ST", 11)]
    [InlineData("SH", 10)]
    [InlineData("TH", 11)]
    public void Anzahl_der_Feiertage_2027_je_Bundesland(string kuerzel, int anzahl)
    {
        Assert.True(Bundeslaender.TryLesen(kuerzel, out var land));
        var tage = Feiertage.Vorschlag(2027, land);
        Assert.Equal(anzahl, tage.Count);
        Assert.Superset(Feiertage.Bundesweit(2027).Select(t => t.Datum).ToHashSet(), tage.Select(t => t.Datum).ToHashSet());
        Assert.All(tage, t => Assert.Equal(Feiertage.Feiertag, t.Art));
        Assert.Equal(tage.OrderBy(t => t.Datum).Select(t => t.Datum), tage.Select(t => t.Datum));
    }

    [Fact]
    public void Ohne_Bundesland_nur_die_neun_bundesweiten() =>
        Assert.Equal(Feiertage.Bundesweit(2027).Select(t => (t.Datum, t.Bezeichnung)), Feiertage.Vorschlag(2027).Select(t => (t.Datum, t.Bezeichnung)));

    [Fact]
    public void Bayern_2027_mit_Mariae_Himmelfahrt_und_Hinweis()
    {
        var land = Feiertage.Landesfeiertage(2027, Bundesland.BY).Select(t => $"{t.Datum:dd.MM.} {t.Bezeichnung}");
        Assert.Equal(["06.01. Heilige Drei Könige", "27.05. Fronleichnam", "15.08. Mariä Himmelfahrt", "01.11. Allerheiligen"], land);
        Assert.Contains("katholisch", Feiertage.Landesfeiertage(2027, Bundesland.BY).Single(t => t.Bezeichnung == "Mariä Himmelfahrt").Hinweis, StringComparison.Ordinal);
        Assert.Null(Feiertage.Landesfeiertage(2027, Bundesland.SL).Single(t => t.Bezeichnung == "Mariä Himmelfahrt").Hinweis);
    }

    [Fact]
    public void Sachsen_mit_Reformationstag_und_Buss_und_Bettag() =>
        Assert.Equal(["31.10. Reformationstag", "17.11. Buß- und Bettag"], Feiertage.Landesfeiertage(2027, Bundesland.SN).Select(t => $"{t.Datum:dd.MM.} {t.Bezeichnung}"));

    [Fact]
    public void Brandenburg_und_Hessen_mit_Oster_und_Pfingstsonntag()
    {
        foreach (var land in new[] { Bundesland.BB, Bundesland.HE })
        {
            var tage = Feiertage.Landesfeiertage(2027, land);
            Assert.Contains(tage, t => t.Datum == new DateOnly(2027, 3, 28) && t.Bezeichnung == "Ostersonntag");
            Assert.Contains(tage, t => t.Datum == new DateOnly(2027, 5, 16) && t.Bezeichnung == "Pfingstsonntag");
        }
    }

    [Theory]
    [InlineData(2026, 11, 18)]
    [InlineData(2027, 11, 17)]
    [InlineData(2028, 11, 22)]
    [InlineData(2029, 11, 21)]
    public void Buss_und_Bettag(int jahr, int monat, int tag) =>
        Assert.Equal(new DateOnly(jahr, monat, tag), Feiertage.BussUndBettag(jahr));

    [Property]
    public Property Buss_und_Bettag_ist_ein_Mittwoch_vom_16_bis_22_November() =>
        Prop.ForAll(Gen.Choose(Feiertage.MinJahr, Feiertage.MaxJahr).ToArbitrary(), jahr =>
        {
            var d = Feiertage.BussUndBettag(jahr);
            return d.DayOfWeek == DayOfWeek.Wednesday && d.Month == 11 && d.Day is >= 16 and <= 22;
        });

    [Theory]
    [InlineData(Bundesland.BE, 2018, "Internationaler Frauentag", false)]
    [InlineData(Bundesland.BE, 2019, "Internationaler Frauentag", true)]
    [InlineData(Bundesland.MV, 2022, "Internationaler Frauentag", false)]
    [InlineData(Bundesland.MV, 2023, "Internationaler Frauentag", true)]
    [InlineData(Bundesland.TH, 2018, "Weltkindertag", false)]
    [InlineData(Bundesland.TH, 2019, "Weltkindertag", true)]
    [InlineData(Bundesland.NI, 2017, "Reformationstag", false)]
    [InlineData(Bundesland.NI, 2018, "Reformationstag", true)]
    [InlineData(Bundesland.SN, 2000, "Reformationstag", true)]
    public void Einfuehrungsjahre(Bundesland land, int jahr, string bezeichnung, bool erwartet) =>
        Assert.Equal(erwartet, Feiertage.Landesfeiertage(jahr, land).Any(t => t.Bezeichnung == bezeichnung));

    [Fact]
    public void Heiligabend_und_Silvester_optional_als_betriebsfrei()
    {
        var tage = Feiertage.Vorschlag(2026, Bundesland.NW, heiligabendSilvester: true);
        Assert.Equal(13, tage.Count);
        var frei = tage.Where(t => t.Art == Feiertage.Betriebsfrei).Select(t => $"{t.Datum:dd.MM.} {t.Bezeichnung}");
        Assert.Equal(["24.12. Heiligabend", "31.12. Silvester"], frei);
        Assert.Equal(new DateOnly(2026, 12, 31), tage[^1].Datum);
    }

    [Theory]
    [InlineData("BY", true)]
    [InlineData(" by ", true)]
    [InlineData("Sh", true)]
    [InlineData("XX", false)]
    [InlineData("10", false)]
    [InlineData("BAY", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Kuerzel_lesen(string? kuerzel, bool gueltig) => Assert.Equal(gueltig, Bundeslaender.TryLesen(kuerzel, out _));

    [Fact]
    public void Sechzehn_Bundeslaender_nach_Namen()
    {
        Assert.Equal(16, Bundeslaender.Alle.Count);
        Assert.Equal(("BW", "Baden-Württemberg"), (Bundeslaender.Alle[0].Kuerzel, Bundeslaender.Alle[0].Name));
        Assert.Equal("Thüringen", Bundeslaender.Alle[^1].Name);
        Assert.Equal("Bayern", Bundeslaender.Name(Bundesland.BY));
    }
}
