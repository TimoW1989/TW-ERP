using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Eigenschaften der Geometrie: Masse monoton in jedem Maß, linear in Dichte und Länge; Rohr mit Wand = Ø/2 gleich Rundstange.</summary>
public class HalbzeugEigenschaftsTests
{
    private const decimal Toleranz = 0.000000001m;

    private static bool Nah(decimal a, decimal b, decimal toleranz = Toleranz) => a == b || Math.Abs(a - b) <= toleranz * Math.Max(Math.Abs(a), Math.Abs(b));

    /// <summary>Maße 0,1 bis 2 000 mm in 0,1-Schritten.</summary>
    private static readonly Gen<decimal> Mass = Gen.Choose(1, 20_000).Select(x => x / 10m);

    private static readonly Gen<(decimal, decimal)> Zwei =
        from a in Mass
        from b in Mass
        select (a, b);

    private static readonly Gen<decimal> Dichte = Gen.Choose(500, 22_000).Select(x => x / 1000m);

    private static readonly Halbzeugform[] Stangen = [Halbzeugform.StangeRund, Halbzeugform.StangeSechskant, Halbzeugform.StangeVierkant, Halbzeugform.Flach];

    private static decimal KgJeMeter(Halbzeugform form, Masse m, decimal rho) =>
        Halbzeuggeometrie.Bezugsmassen(form, m, rho).Single(b => b.Einheit == "M").KgJeEinheit;

    [Property]
    public Property Stangenmasse_waechst_mit_jedem_Mass() =>
        Prop.ForAll(Gen.Elements(Stangen).ToArbitrary(), Zwei.ToArbitrary(), Dichte.ToArbitrary(), (form, ab, rho) =>
        {
            var (a, b) = ab;
            var klein = new Masse(Math.Min(a, b), Math.Min(a, b));
            var gross = new Masse(Math.Max(a, b), Math.Max(a, b));
            return KgJeMeter(form, klein, rho) <= KgJeMeter(form, gross, rho);
        });

    [Property]
    public Property Rohrmasse_waechst_mit_Durchmesser_und_Wand() =>
        Prop.ForAll(Mass.ToArbitrary(), Mass.ToArbitrary(), Dichte.ToArbitrary(), (d, s, rho) =>
        {
            var wand = Math.Min(s, d / 2m);
            return KgJeMeter(Halbzeugform.Rohr, new(d, wand / 2m), rho) <= KgJeMeter(Halbzeugform.Rohr, new(d, wand), rho)
                && KgJeMeter(Halbzeugform.Rohr, new(d, wand), rho) <= KgJeMeter(Halbzeugform.Rohr, new(d + 1m, wand), rho);
        });

    [Property]
    public Property Rohr_mit_Wand_halber_Durchmesser_gleich_Rundstange() =>
        Prop.ForAll(Mass.ToArbitrary(), Dichte.ToArbitrary(), (d, rho) =>
            Nah(Halbzeuggeometrie.Querschnitt(Halbzeugform.Rohr, new(d, d / 2m))!.Value, Halbzeuggeometrie.Querschnitt(Halbzeugform.StangeRund, new(d))!.Value, 0.0000000000001m)
            && Nah(KgJeMeter(Halbzeugform.Rohr, new(d, d / 2m), rho), KgJeMeter(Halbzeugform.StangeRund, new(d), rho), 0.0000001m));

    [Property]
    public Property Masse_linear_in_Dichte_und_Laenge() =>
        Prop.ForAll(Zwei.ToArbitrary(), Dichte.ToArbitrary(), Gen.Choose(2, 9).ToArbitrary(), (dl, rho, k) =>
            dl is var (d, l) && Nah(Halbzeuggeometrie.KgJeStueck(l, 1000m, d, rho * k), k * Halbzeuggeometrie.KgJeStueck(l, 1000m, d, rho))
            && Nah(Halbzeuggeometrie.KgJeStueck(l * k, 1000m, d, rho), k * Halbzeuggeometrie.KgJeStueck(l, 1000m, d, rho))
            && Nah(Halbzeuggeometrie.KgJeMeter(d * d, rho * k), k * Halbzeuggeometrie.KgJeMeter(d * d, rho)));

    [Property]
    public Property Platte_kg_Stk_m2_passen_zusammen_und_Basis_aendert_nichts() =>
        Prop.ForAll(Zwei.ToArbitrary(), Mass.ToArbitrary(), Dichte.ToArbitrary(), (dl, b, rho) =>
        {
            var (d, l) = dl;
            var m = new Masse(d, Laenge: l, Breite: b);
            var kg = new Artikelumrechnung("KG", Halbzeuggeometrie.Bruecken(Halbzeugform.Platte, m, rho, "KG").Wert);
            var stk = new Artikelumrechnung("STK", Halbzeuggeometrie.Bruecken(Halbzeugform.Platte, m, rho, "STK").Wert);
            var m2 = new Artikelumrechnung("M2", Halbzeuggeometrie.Bruecken(Halbzeugform.Platte, m, rho, "M2").Wert);
            decimal F(Artikelumrechnung u, string von, string nach) => Umrechner.Umrechnen(new Menge(1m, von), nach, u).Wert.Wert;
            // Fläche je Stück folgt nur aus dem Format (L · B), unabhängig von Dicke und Dichte (bis auf die 9 gespeicherten Stellen).
            return Nah(F(kg, "STK", "M2"), l * b / 1_000_000m, 0.0000001m)
                && Nah(F(kg, "STK", "KG"), F(stk, "STK", "KG"), 0.0000001m)
                && Nah(F(kg, "M2", "STK"), F(m2, "M2", "STK"), 0.0000001m)
                && Nah(F(stk, "M2", "KG"), F(m2, "M2", "KG"), 0.0000001m);
        });
}
