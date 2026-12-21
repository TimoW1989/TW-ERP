using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;

namespace TwErp.Kernel.Tests;

/// <summary>
/// Eigenschaften der Umrechnung (Konzept Kern-Datenmodell 8, Paket A): Hin- und Rückweg bis 10⁻⁹ relativ, linear,
/// transitiv, monoton, ohne Rundungsdrift; Preis unabhängig von der Einheit der Menge.
/// </summary>
public class MengenEigenschaftsTests
{
    private const decimal Toleranz = 0.000000001m;

    private static bool Nah(decimal a, decimal b) => a == b || Math.Abs(a - b) <= Toleranz * Math.Max(Math.Abs(a), Math.Abs(b));

    private static decimal Zehnerpotenz(int n) => Enumerable.Repeat(10m, n).Aggregate(1m, (x, y) => x * y);

    /// <summary>Positive Werte von 10⁻⁶ bis 10⁶ mit bis zu 6 Nachkommastellen.</summary>
    private static readonly Gen<decimal> Wert =
        from a in Gen.Choose(1, 1_000_000)
        from s in Gen.Choose(0, 6)
        select a / Zehnerpotenz(s);

    /// <summary>Brückenwerte wie aus der Geometrie: 10⁻⁶ bis 10⁶, bis zu 9 Nachkommastellen.</summary>
    private static readonly Gen<decimal> Faktor =
        from a in Gen.Choose(1, 999_999_999)
        from s in Gen.Choose(3, 9)
        select a / Zehnerpotenz(s);

    private static readonly Gen<(decimal X, decimal Y)> Zwei =
        from x in Wert
        from y in Wert
        select (x, y);

    private static readonly Gen<(Einheit A, Einheit B)> FestesPaar =
        from d in Gen.Elements(Enum.GetValues<Dimension>())
        from a in Gen.Elements(Einheiten.Alle.Where(e => e.Dimension == d).ToArray())
        from b in Gen.Elements(Einheiten.Alle.Where(e => e.Dimension == d).ToArray())
        select (a, b);

    /// <summary>Stern um kg oder Stk mit Brücken für Länge, Fläche, Stück bzw. Masse und eine Zähleinheit.</summary>
    private static readonly Gen<Artikelumrechnung> Umrechnung =
        from basisKg in Gen.Elements(true, false)
        from z in Faktor.ArrayOf(4)
        from n in Faktor.ArrayOf(4)
        select basisKg
            ? new Artikelumrechnung("KG", [new("M", z[0], n[0]), new("M2", z[1], n[1]), new("STK", z[2], n[2]), new("PLATTE", z[3], n[3])])
            : new Artikelumrechnung("STK", [new("KG", z[0], n[0]), new("M", z[1], n[1]), new("M2", z[2], n[2]), new("PLATTE", z[3], n[3])]);

    private static readonly string[] Erreichbar = ["G", "KG", "T", "MM", "CM", "M", "MM2", "CM2", "M2", "STK", "PLATTE"];

    private static readonly Gen<(Artikelumrechnung U, string A, string B, string C)> Artikelfall =
        from u in Umrechnung
        from a in Gen.Elements(Erreichbar)
        from b in Gen.Elements(Erreichbar)
        from c in Gen.Elements(Erreichbar)
        select (u, a, b, c);

    private static decimal F(decimal x, string von, string nach, Artikelumrechnung? u = null)
    {
        var e = Umrechner.Umrechnen(new Menge(x, von), nach, u);
        return e.Ok ? e.Wert.Wert : throw new InvalidOperationException(e.Fehler);
    }

    [Property]
    public Property Fest_hin_und_zurueck_bis_1e9_relativ() =>
        Prop.ForAll(FestesPaar.ToArbitrary(), Wert.ToArbitrary(), (p, x) => Nah(F(F(x, p.A.Kennung, p.B.Kennung), p.B.Kennung, p.A.Kennung), x));

    [Property]
    public Property Fest_mit_Zehnerpotenzen_ohne_jede_Rundung() =>
        Prop.ForAll(FestesPaar.Where(p => p.A.Dimension != Dimension.Zeit).ToArbitrary(), Wert.ToArbitrary(), (p, x) =>
            F(F(x, p.A.Kennung, p.B.Kennung), p.B.Kennung, p.A.Kennung) == x);

    [Property]
    public Property Ueber_Bruecken_hin_und_zurueck_bis_1e9_relativ() =>
        Prop.ForAll(Artikelfall.ToArbitrary(), Wert.ToArbitrary(), (f, x) => Nah(F(F(x, f.A, f.B, f.U), f.B, f.A, f.U), x));

    [Property]
    public Property Keine_Rundungsdrift_nach_50_Rundreisen() =>
        Prop.ForAll(Artikelfall.ToArbitrary(), Wert.ToArbitrary(), (f, x) =>
        {
            var y = x;
            for (var i = 0; i < 50; i++)
            {
                y = F(F(y, f.A, f.B, f.U), f.B, f.A, f.U);
            }
            return Nah(y, x);
        });

    [Property]
    public Property Transitiv_a_b_c_gleich_a_c() =>
        Prop.ForAll(Artikelfall.ToArbitrary(), Wert.ToArbitrary(), (f, x) => Nah(F(F(x, f.A, f.B, f.U), f.B, f.C, f.U), F(x, f.A, f.C, f.U)));

    [Property]
    public Property Linear_in_Summe_und_Vielfachem() =>
        Prop.ForAll(Artikelfall.ToArbitrary(), Zwei.ToArbitrary(), Gen.Choose(1, 1000).ToArbitrary(), (f, xy, k) =>
            Nah(F(xy.X + xy.Y, f.A, f.B, f.U), F(xy.X, f.A, f.B, f.U) + F(xy.Y, f.A, f.B, f.U))
            && Nah(F(k * xy.X, f.A, f.B, f.U), k * F(xy.X, f.A, f.B, f.U)));

    [Property]
    public Property Monoton() =>
        Prop.ForAll(Artikelfall.ToArbitrary(), Wert.ToArbitrary(), Wert.ToArbitrary(), (f, x, y) =>
            x > y || F(x, f.A, f.B, f.U) <= F(y, f.A, f.B, f.U));

    [Property]
    public Property Preis_haengt_nicht_von_der_Einheit_der_Menge_ab() =>
        Prop.ForAll(Artikelfall.ToArbitrary(), Zwei.ToArbitrary(), Gen.Elements(1m, 100m, 1000m).ToArbitrary(), (f, xy, preismenge) =>
        {
            var preis = new Preis(xy.Y, preismenge, f.C);
            var direkt = preis.Je(new Menge(xy.X, f.A), f.U);
            var umgerechnet = preis.Je(new Menge(F(xy.X, f.A, f.B, f.U), f.B), f.U);
            // Sehr große Umrechnungen (z. B. Tonnen → mm²) dürfen die Wertgrenze überschreiten; dann müssen beide
            // Wege das gleich melden statt zu werfen (Seed 11558123289526603917,15957875040008329911,22).
            if (!direkt.Ok || !umgerechnet.Ok)
            {
                return !direkt.Ok && !umgerechnet.Ok && direkt.Fehler == umgerechnet.Fehler
                    && direkt.Fehler!.Contains("zu groß", StringComparison.Ordinal);
            }
            return Nah(direkt.Wert, umgerechnet.Wert);
        });

    [Property]
    public Property Weg_endet_im_Ergebnis_und_jede_Station_ist_die_umgerechnete_Menge() =>
        Prop.ForAll(Artikelfall.ToArbitrary(), Wert.ToArbitrary(), (f, x) =>
        {
            var weg = Umrechner.Weg(new Menge(x, f.A), f.B, f.U).Wert;
            return weg[^1].Wert == F(x, f.A, f.B, f.U) && weg[0].Wert == x && weg.All(m => m.Wert == F(x, f.A, m.Einheit, f.U));
        });
}
