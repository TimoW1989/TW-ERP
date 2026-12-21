using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Fertigungsplanung.Demo;
using TwErp.Fertigungsplanung.Domain;

namespace TwErp.Fertigungsplanung.Tests;

/// <summary>Kapazitätsübersicht (CM01): Stunden je Arbeitsplatz, Gruppe und KW mit dem Demo-Maschinenpark.</summary>
public class KapazitaetsuebersichtTests
{
    private static readonly Dictionary<string, string> Gruppennamen = Demostamm.Gruppen.ToDictionary(g => g.Nummer, g => g.Bezeichnung);

    private static IEnumerable<UebersichtPlatz> Demo() => Demostamm.Arbeitsplaetze.Select(p => new UebersichtPlatz(
        p.Nummer, p.Bezeichnung, p.Gruppe, Gruppennamen[p.Gruppe],
        new Kapazitaetsparameter(p.Plaetze, p.Nutzungsgrad, Demostamm.Schichtmodelle.Single(m => m.Name == p.Schichtmodell))));

    private static IEnumerable<Kalendertag> Kalender(Bundesland? land = null) =>
        Demostamm.Feiertagsjahre.SelectMany(j => Feiertage.Vorschlag(j, land)).Select(t => new Kalendertag(t.Datum, t.Bezeichnung));

    [Fact]
    public void Acht_Wochen_ab_Weihnachten_2026_mit_Feiertagen()
    {
        var u = Kapazitaetsuebersicht.Berechne(Demo(), Kalender(), new DateOnly(2026, 12, 23));

        Assert.Equal((new DateOnly(2026, 12, 21), new DateOnly(2027, 2, 14)), (u.Von, u.Bis));
        Assert.Equal(["52/2026", "53/2026", "1/2027", "2/2027", "3/2027", "4/2027", "5/2027", "6/2027"], u.Wochen.Select(w => $"{w.Kalenderwoche}/{w.Jahr}"));
        Assert.Equal(["1. Weihnachtstag", "2. Weihnachtstag"], u.Wochen[0].FreieTage.Select(t => t.Bezeichnung));
        Assert.Equal(["Neujahr"], u.Wochen[1].FreieTage.Select(t => t.Bezeichnung));
        Assert.Empty(u.Wochen[2].FreieTage);

        Assert.Equal(["BLE", "NAC", "SWE", "ZER"], u.Gruppen.Select(g => g.Nummer));
        var laser = u.Gruppen[0].Arbeitsplaetze.Single(p => p.Nummer == "3101");
        Assert.Equal([51m, 51m, 63.75m, 63.75m, 63.75m, 63.75m, 63.75m, 63.75m], laser.Stunden);
        Assert.Equal(484.5m, laser.Summe);
        Assert.Null(laser.BelastungStunden);
        Assert.Equal([99m, 99m, 123.75m], u.Gruppen[0].Stunden.Take(3));
        Assert.Equal([277.8m, 277.8m, 347.25m, 347.25m, 347.25m, 347.25m, 347.25m, 347.25m], u.Stunden);
        Assert.Equal(2639.1m, u.Summe);
    }

    [Fact]
    public void Heilige_Drei_Koenige_in_Bayern_kostet_einen_Tag()
    {
        var u = Kapazitaetsuebersicht.Berechne(Demo(), Kalender(Bundesland.BY), new DateOnly(2027, 1, 4), wochen: 1);
        Assert.Equal("Heilige Drei Könige", Assert.Single(u.Wochen[0].FreieTage).Bezeichnung);
        Assert.Equal(51m, u.Gruppen.Single(g => g.Nummer == "BLE").Arbeitsplaetze.Single(p => p.Nummer == "3101").Summe);
        Assert.Equal(277.8m, u.Summe);
    }

    [Fact]
    public void Ohne_Arbeitsplaetze_leer_mit_Wochen()
    {
        var u = Kapazitaetsuebersicht.Berechne([], [], new DateOnly(2027, 3, 24), wochen: 2);
        Assert.Equal(2, u.Wochen.Count);
        Assert.Empty(u.Gruppen);
        Assert.Equal([0m, 0m], u.Stunden);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(27)]
    public void Wochenzahl_ausserhalb_1_bis_26_wird_abgelehnt(int wochen) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Kapazitaetsuebersicht.Berechne([], [], new DateOnly(2027, 3, 24), wochen));

    [Fact]
    public void Lange_Uebersicht_mit_26_Wochen_ueber_den_Jahreswechsel()
    {
        var u = Kapazitaetsuebersicht.Berechne(Demo(), Kalender(), new DateOnly(2026, 10, 1), wochen: Kapazitaetsuebersicht.MaxWochen);
        Assert.Equal(26, u.Wochen.Count);
        Assert.Equal(u.Von.AddDays((26 * 7) - 1), u.Bis);
    }

    private static readonly Gen<UebersichtPlatz> PlatzGen =
        from nr in Gen.Choose(1000, 9999)
        from gruppe in Gen.Elements("A", "B", "C")
        from plaetze in Gen.Choose(1, 5)
        from ng in Gen.Choose(10, 1000)
        from modell in Gen.Elements(Demostamm.Schichtmodelle.ToArray())
        select new UebersichtPlatz(nr.ToString(System.Globalization.CultureInfo.InvariantCulture), "Platz", gruppe, "Gruppe " + gruppe, new Kapazitaetsparameter(plaetze, ng / 10m, modell));

    [Property(MaxTest = 200)]
    public Property Summen_passen_zu_den_Zellen_und_zur_Kapazitaetsrechnung() =>
        Prop.ForAll(
            (from plaetze in PlatzGen.ListOf()
             from start in Gen.Choose(0, 400)
             from wochen in Gen.Choose(1, 12)
             from frei in Gen.Choose(0, 120).ArrayOf()
             select (plaetze, start, wochen, frei)).ToArbitrary(),
            fall =>
            {
                var (plaetze, start, wochen, frei) = fall;
                var ab = new DateOnly(2026, 1, 1).AddDays(start);
                var kalender = frei.Select(f => new Kalendertag(ab.AddDays(f - 7), "frei")).ToList();
                var u = Kapazitaetsuebersicht.Berechne(plaetze, kalender, ab, wochen);
                var zeilen = u.Gruppen.SelectMany(g => g.Arbeitsplaetze).ToList();
                var einzeln = plaetze.Select(p => Kapazitaetsrechnung.Berechne(p.Parameter, kalender, u.Von, u.Bis).Summe).Sum();
                return u.Von.DayOfWeek == DayOfWeek.Monday
                    && u.Wochen.Count == wochen
                    && zeilen.Count == plaetze.Count
                    && u.Gruppen.All(g => g.Stunden.Select((s, i) => s == g.Arbeitsplaetze.Sum(p => p.Stunden[i])).All(x => x) && g.Summe == g.Stunden.Sum())
                    && zeilen.All(z => z.Summe == z.Stunden.Sum() && z.Stunden.All(s => s >= 0))
                    && u.Summe == u.Stunden.Sum()
                    && u.Summe == einzeln;
            });
}
