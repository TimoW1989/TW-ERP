using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Fertigungsplanung.Domain;

namespace TwErp.Fertigungsplanung.Tests;

/// <summary>
/// Eigenschaftstests: FsCheck erzeugt zufällige gültige Schichtmodelle, Arbeitsplätze, Kalender und
/// Zeiträume und prüft Regeln, die für jede Kapazitätsrechnung gelten müssen.
/// </summary>
public class KapazitaetsEigenschaftsTests
{
    /// <summary>Schichten eines Tages: Viertelstunden-Raster, nacheinander ohne Überschneidung, zusammen höchstens 24 h.</summary>
    private static Gen<Schicht[]> TagGen(DayOfWeek tag) =>
        from anzahl in Gen.Choose(0, 3)
        from start in Gen.Choose(0, 40)
        from dauern in Gen.Choose(4, 40).ArrayOf(3)
        from luecken in Gen.Choose(0, 8).ArrayOf(3)
        from pausen in Gen.Choose(0, 3).ArrayOf(3)
        select Baue(tag, anzahl, start, dauern, luecken, pausen);

    private static Schicht[] Baue(DayOfWeek tag, int anzahl, int start, int[] dauern, int[] luecken, int[] pausen)
    {
        var schichten = new List<Schicht>();
        var beginn = start * 15;
        var summe = 0;
        for (var i = 0; i < anzahl && beginn < Schicht.MinutenJeTag; i++)
        {
            var dauer = dauern[i] * 15;
            if (summe + dauer > Schicht.MinutenJeTag)
            {
                break;
            }
            var ende = (beginn + dauer) % Schicht.MinutenJeTag;
            schichten.Add(new Schicht(tag, new TimeOnly(beginn / 60, beginn % 60), new TimeOnly(ende / 60, ende % 60), pausen[i] * 15));
            summe += dauer;
            beginn += dauer + (luecken[i] * 15);
        }
        return [.. schichten];
    }

    private static readonly Gen<Schichtmodell> ModellGen =
        from mo in TagGen(DayOfWeek.Monday)
        from di in TagGen(DayOfWeek.Tuesday)
        from mi in TagGen(DayOfWeek.Wednesday)
        from do_ in TagGen(DayOfWeek.Thursday)
        from fr in TagGen(DayOfWeek.Friday)
        from sa in TagGen(DayOfWeek.Saturday)
        from so in TagGen(DayOfWeek.Sunday)
        select new Schichtmodell("Zufall", [.. mo, .. di, .. mi, .. do_, .. fr, .. sa, .. so]);

    private static readonly Gen<Kapazitaetsparameter> ParameterGen =
        from plaetze in Gen.Choose(1, Kapazitaetsrechnung.MaxPlaetze)
        from ng in Gen.Choose(10, 1000)
        from modell in ModellGen
        select new Kapazitaetsparameter(plaetze, ng / 10m, modell);

    private static readonly DateOnly Basis = new(2026, 1, 1);

    private static readonly Gen<(DateOnly Von, DateOnly Bis, Kalendertag[] Kalender)> ZeitraumGen =
        from start in Gen.Choose(0, 1500)
        from laenge in Gen.Choose(1, Kapazitaetsrechnung.MaxTage)
        from frei in Gen.Choose(0, Kapazitaetsrechnung.MaxTage + 30).ArrayOf()
        select (Basis.AddDays(start), Basis.AddDays(start + laenge - 1), frei.Distinct().Select(f => new Kalendertag(Basis.AddDays(start + f - 15), "frei")).ToArray());

    private static readonly Arbitrary<(Kapazitaetsparameter P, (DateOnly Von, DateOnly Bis, Kalendertag[] Kalender) Z)> Fall =
        (from p in ParameterGen from z in ZeitraumGen select (p, z)).ToArbitrary();

    [Property]
    public Property Erzeugte_Schichtmodelle_sind_gueltig() =>
        Prop.ForAll(ModellGen.ToArbitrary(), m => m.Pruefe() is null);

    [Property]
    public Property Summe_gleich_Summe_der_Wochen_gleich_Summe_der_Tage() =>
        Prop.ForAll(Fall, f =>
        {
            var k = Kapazitaetsrechnung.Berechne(f.P, f.Z.Kalender, f.Z.Von, f.Z.Bis);
            return k.Summe == k.Wochen.Sum(w => w.Stunden)
                && k.Summe == k.Tage.Sum(t => t.Stunden)
                && k.Tage.Count == f.Z.Bis.DayNumber - f.Z.Von.DayNumber + 1
                && k.Wochen.Sum(w => w.Bis.DayNumber - w.Von.DayNumber + 1) == k.Tage.Count;
        });

    [Property]
    public Property Kalendertage_haben_keine_Kapazitaet_alle_anderen_den_Wochentagswert() =>
        Prop.ForAll(Fall, f =>
        {
            var frei = f.Z.Kalender.Select(t => t.Datum).ToHashSet();
            return Kapazitaetsrechnung.Berechne(f.P, f.Z.Kalender, f.Z.Von, f.Z.Bis).Tage.All(t =>
                frei.Contains(t.Datum)
                    ? t.Stunden == 0 && t.Kalendertag == "frei"
                    : t.Stunden == Kapazitaetsrechnung.Tagesstunden(f.P, t.Datum.DayOfWeek) && t.Kalendertag is null);
        });

    [Property]
    public Property Tageswerte_liegen_zwischen_0_und_24_h_je_Platz_und_haben_hoechstens_2_Nachkommastellen() =>
        Prop.ForAll(Fall, f => Kapazitaetsrechnung.Berechne(f.P, f.Z.Kalender, f.Z.Von, f.Z.Bis).Tage.All(t =>
            t.Stunden >= 0 && t.Stunden <= 24m * f.P.Plaetze && decimal.Round(t.Stunden, 2) == t.Stunden));

    [Property]
    public Property Wochen_sind_ISO_Kalenderwochen_von_hoechstens_7_Tagen() =>
        Prop.ForAll(Fall, f => Kapazitaetsrechnung.Berechne(f.P, f.Z.Kalender, f.Z.Von, f.Z.Bis).Wochen.All(w =>
            w.Bis.DayNumber - w.Von.DayNumber < 7
            && Kapazitaetsrechnung.Wochenbeginn(w.Von) == Kapazitaetsrechnung.Wochenbeginn(w.Bis)
            && w.Arbeitstage <= w.Bis.DayNumber - w.Von.DayNumber + 1));

    [Property]
    public Property Hoeherer_Nutzungsgrad_senkt_die_Kapazitaet_nie() =>
        Prop.ForAll(
            (from p in ParameterGen from mehr in Gen.Choose(0, 990) select (p, mehr)).ToArbitrary(),
            t =>
            {
                var hoeher = t.p with { NutzungsgradProzent = Math.Min(100m, t.p.NutzungsgradProzent + (t.mehr / 10m)) };
                return Enum.GetValues<DayOfWeek>().All(d => Kapazitaetsrechnung.Tagesstunden(hoeher, d) >= Kapazitaetsrechnung.Tagesstunden(t.p, d));
            });

    [Property]
    public Property Doppelte_Platzzahl_verdoppelt_die_Kapazitaet_bis_auf_Rundung() =>
        Prop.ForAll(
            ParameterGen.Where(p => p.Plaetze * 2 <= Kapazitaetsrechnung.MaxPlaetze).ToArbitrary(),
            p =>
            {
                var doppelt = p with { Plaetze = p.Plaetze * 2 };
                return Enum.GetValues<DayOfWeek>().All(d =>
                    Math.Abs(Kapazitaetsrechnung.Tagesstunden(doppelt, d) - (2 * Kapazitaetsrechnung.Tagesstunden(p, d))) <= 0.01m);
            });

    [Property]
    public Property Ostersonntag_ist_ein_Sonntag_zwischen_22_Maerz_und_25_April() =>
        Prop.ForAll(Gen.Choose(Feiertage.MinJahr, Feiertage.MaxJahr).ToArbitrary(), jahr =>
        {
            var ostern = Feiertage.Ostersonntag(jahr);
            return ostern.DayOfWeek == DayOfWeek.Sunday && ostern >= new DateOnly(jahr, 3, 22) && ostern <= new DateOnly(jahr, 4, 25);
        });

    [Property]
    public Property Bundesweite_Feiertage_sind_neun_sortierte_Tage_im_Jahr() =>
        Prop.ForAll(Gen.Choose(Feiertage.MinJahr, Feiertage.MaxJahr).ToArbitrary(), jahr =>
        {
            var tage = Feiertage.Bundesweit(jahr);
            return tage.Count == 9
                && tage.All(t => t.Datum.Year == jahr)
                && tage.Zip(tage.Skip(1)).All(p => p.First.Datum <= p.Second.Datum);
        });
}
