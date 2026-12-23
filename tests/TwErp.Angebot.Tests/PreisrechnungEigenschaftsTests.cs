using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Angebot.Domain;

namespace TwErp.Angebot.Tests;

/// <summary>Eigenschaften über zufällige Preise, Mengen und Nachlässe (Konzept Angebot, Abschnitt 11).</summary>
public class PreisrechnungEigenschaftsTests
{
    private sealed record Zeile(decimal Je, int Menge, int Preiseinheit, decimal Nachlass);

    private static readonly Arbitrary<Zeile> Zeilen = (
        from je in Gen.Choose(1, 50_000_000).Select(x => x / 10_000m)
        from menge in Gen.Choose(1, 20_000)
        from pe in Gen.Elements(1, 10, 100, 1000)
        from nachlass in Gen.Choose(-200_000, 1_000_000).Select(x => x / 10_000m)
        select new Zeile(je, menge, pe, nachlass)).ToArbitrary();

    private static readonly Gen<Wertposition> Position =
        from anzahl in Gen.Choose(0, 3)
        from werte in Gen.Choose(0, 1_000_000).ArrayOf(3)
        from weise in Gen.Elements(Zaehlweise.Normal, Zaehlweise.Normal, Zaehlweise.Alternative, Zaehlweise.Optional)
        select new Wertposition([.. werte.Take(anzahl).Select(w => (decimal?)(w / 100m))], weise);

    private static readonly Arbitrary<Wertposition[]> Positionen = Position.ArrayOf().ToArbitrary();

    /// <summary>Der Empfänger kann nachrechnen: Wert = gerundeter Preis × Menge ÷ Preiseinheit, höchstens ein halber Cent daneben.</summary>
    [Property(MaxTest = 1000)]
    public Property Positionswert_ist_Preis_mal_Menge() => Prop.ForAll(Zeilen, z =>
    {
        var preis = Preisrechnung.Ausgang(z.Je, z.Preiseinheit);
        var wert = Preisrechnung.Positionswert(preis, z.Menge, z.Preiseinheit);
        return decimal.Round(wert, 2) == wert && decimal.Round(preis, 2) == preis && Math.Abs(wert - (preis * z.Menge / z.Preiseinheit)) <= 0.005m;
    });

    [Property(MaxTest = 1000)]
    public Property Nachlass_null_aendert_nichts() => Prop.ForAll(Zeilen, z =>
    {
        var ausgang = Preisrechnung.Ausgang(z.Je, z.Preiseinheit);
        return Preisrechnung.MitNachlass(ausgang, 0m) == ausgang;
    });

    /// <summary>Nachlass → Preis → Abweichung → Preis: Wer den Preis statt des Nachlasses eingibt, bekommt denselben Beleg.</summary>
    [Property(MaxTest = 1000)]
    public Property Nachlass_und_Preis_sind_umrechenbar() => Prop.ForAll(Zeilen, z =>
    {
        var ausgang = Preisrechnung.Ausgang(z.Je, z.Preiseinheit);
        if (ausgang == 0)
        {
            return Preisrechnung.Abweichung(ausgang, 1m) is null;
        }
        var preis = Preisrechnung.MitNachlass(ausgang, z.Nachlass);
        var zurueck = Preisrechnung.Abweichung(ausgang, preis)!.Value;
        return Preisrechnung.MitNachlass(ausgang, zurueck) == preis && Math.Abs(zurueck - z.Nachlass) <= 0.5m / ausgang + 0.000001m;
    });

    /// <summary>Eine gemeinsame Preiseinheit: In jeder Zeile rundet sie genug, und keine kleinere täte es. Sonst ist es die größte mögliche.</summary>
    [Property(MaxTest = 1000)]
    public Property Vorgeschlagene_Preiseinheit_rundet_in_jeder_Zeile_genug_oder_ist_die_groesste_moegliche() => Prop.ForAll(Zeilen.Generator.NonEmptyListOf().ToArbitrary(), zeilen =>
    {
        var pe = Preisrechnung.Preiseinheit(zeilen.Select(z => ((decimal?)z.Je, (decimal)z.Menge)));
        var moeglich = Preisrechnung.Preiseinheiten.Where(p => p == 1 || zeilen.Any(z => p <= z.Menge)).ToList();
        bool Genuegt(int p) => zeilen.All(z => Preisrechnung.Rundungsanteil(z.Je, p) < Preisrechnung.MaxRundungsanteil);
        return moeglich.Contains(pe) && (Genuegt(pe) || pe == moeglich[^1]) && !moeglich.Any(p => p < pe && Genuegt(p));
    });

    [Property(MaxTest = 1000)]
    public Property Alternativen_und_Reihenfolge_aendern_die_Summe_nie() => Prop.ForAll(Positionen, p =>
    {
        var alle = Summenregel.Berechne(p, 19m);
        return alle == Summenregel.Berechne(p.Where(x => x.Zaehlweise == Zaehlweise.Normal), 19m) && alle == Summenregel.Berechne(p.Reverse(), 19m);
    });

    [Property(MaxTest = 1000)]
    public Property Summe_nur_ohne_Staffel_und_nie_ueber_dem_Angebotswert() => Prop.ForAll(Positionen, p =>
    {
        var s = Summenregel.Berechne(p, 19m);
        return s.Netto is { } netto ? !s.Staffel && netto == s.Angebotswert && s.Endbetrag == netto + s.Steuer : s.Steuer is null && s.Endbetrag is null;
    });
}
