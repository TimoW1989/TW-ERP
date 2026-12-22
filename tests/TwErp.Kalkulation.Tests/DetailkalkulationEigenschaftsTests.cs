using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Tests;

/// <summary>Eigenschaften der Detailkalkulation, die für alle gültigen Eingaben gelten.</summary>
public class DetailkalkulationEigenschaftsTests
{
    private static readonly Detailkopf Kopf = Zerspanungskopf.Neu("P2", "HM", 200m);

    private static decimal Th(string typ, IReadOnlyDictionary<string, decimal?> werte, Maschinendaten? m = null) =>
        Detailrechner.Berechne(new Detailauftrag(Kopf, [new Aufspannung(null, 20m, 0m, [new Elementeingabe(typ, null, null, werte)])]), m).Elemente.Single().ThMin;

    private static Gen<decimal> Zahl(int min, int max, int teiler = 10) => Gen.Choose(min, max).Select(x => (decimal)x / teiler);

    [Property(MaxTest = 200)]
    public Property Hauptzeit_waechst_mit_der_Laenge() =>
        Prop.ForAll(
            (from d in Zahl(100, 1800)
             from tiefe in Zahl(1, 150)
             from l in Zahl(10, 3000)
             from mehr in Zahl(10, 3000)
             select (d, tiefe, l, mehr)).ToArbitrary(),
            x =>
            {
                var basis = new Dictionary<string, decimal?> { ["dVon"] = x.d + x.tiefe, ["dBis"] = x.d, ["laenge"] = x.l };
                var laenger = new Dictionary<string, decimal?>(basis) { ["laenge"] = x.l + x.mehr };
                return Th("laengsdrehen", laenger) >= Th("laengsdrehen", basis);
            });

    [Property(MaxTest = 200)]
    public Property Hauptzeit_sinkt_mit_dem_Vorschub() =>
        Prop.ForAll(
            (from d in Zahl(20, 500)
             from t in Zahl(10, 1000)
             from f in Gen.Choose(5, 300).Select(x => x / 1000m)
             from mehr in Gen.Choose(1, 300).Select(x => x / 1000m)
             select (d, t, f, mehr)).ToArbitrary(),
            x =>
            {
                Dictionary<string, decimal?> Werte(decimal f) => new() { ["d"] = x.d, ["tiefe"] = x.t, ["f"] = f };
                return Th("bohren", Werte(x.f + x.mehr)) <= Th("bohren", Werte(x.f));
            });

    [Property(MaxTest = 300)]
    public Property Drehzahl_ist_nie_groesser_als_n_max() =>
        Prop.ForAll(
            (from vc in Gen.Choose(1, 2000)
             from d in Zahl(1, 5000)
             from max in Gen.Choose(50, 20000)
             select (vc, d, max)).ToArbitrary(),
            x =>
            {
                var r = new Elementrechnung(1, new Laengsdrehen(), new Laengsdrehen().Parameter, new Elementeingabe("laengsdrehen", null, null, new Dictionary<string, decimal?>()), Kopf, new Maschinendaten(x.max, null, null, "T"), new Richtwertbestand(Schnittwerte.Richtwertquelle));
                var n = r.Drehzahl(x.vc, x.d);
                return n <= x.max && n > 0m;
            });

    [Property(MaxTest = 100)]
    public Property n_max_verlaengert_die_Zeit_nie_zu_kurz() =>
        Prop.ForAll(
            (from d in Zahl(20, 800)
             from max in Gen.Choose(100, 6000)
             select (d, max)).ToArbitrary(),
            x =>
            {
                var werte = new Dictionary<string, decimal?> { ["d"] = x.d };
                return Th("abstechen", werte, new Maschinendaten(x.max, null, null, "T")) >= Th("abstechen", werte);
            });

    [Property(MaxTest = 100)]
    public Property te_ist_mindestens_Summe_th_plus_tn_und_waechst_mit_zv() =>
        Prop.ForAll(
            (from zv in Gen.Choose(0, 50)
             from laenge in Zahl(10, 2000)
             select (zv, laenge)).ToArbitrary(),
            x =>
            {
                Detailergebnis R(decimal zv) => Detailrechner.Berechne(new Detailauftrag(Kopf with { VerteilzeitProzent = zv },
                    [new Aufspannung(null, 20m, 0m, [new Elementeingabe("laengsdrehen", null, null, new Dictionary<string, decimal?> { ["dBis"] = 150m, ["laenge"] = x.laenge })])]));
                var a = R(x.zv);
                var b = R(x.zv + 10);
                return a.TeMin >= Math.Round(a.ThMin + a.TnMin, 2, MidpointRounding.AwayFromZero) - 0.01m && b.TeMin >= a.TeMin;
            });
}
