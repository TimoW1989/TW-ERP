using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Eigenschaftstests: FsCheck erzeugt zufällige, gültige Kalkulationsaufträge und
/// prüft Regeln, die für jede Kalkulation gelten müssen, nicht nur für die Referenz.
/// </summary>
public class ZuschlagskalkulationEigenschaftsTests
{
    private static Gen<decimal> Betrag(int maxCent) => Gen.Choose(0, maxCent).Select(c => c / 100m);

    private static readonly Gen<Arbeitsgang> ArbeitsgangGen =
        from nr in Gen.Choose(1, 99)
        from tr in Betrag(12_000)
        from te in Betrag(6_000)
        from satz in Betrag(30_000)
        select new Arbeitsgang((nr * 10).ToString("0000", System.Globalization.CultureInfo.InvariantCulture), $"AG {nr}", tr, te, satz);

    private static readonly Gen<Zuschlagssaetze> ZuschlaegeGen =
        from mgk in Betrag(5_000)
        from flz in Betrag(5_000)
        from vwgk in Betrag(5_000)
        from vtgk in Betrag(5_000)
        from gewinn in Betrag(5_000)
        from skonto in Betrag(5_000)
        select new Zuschlagssaetze(mgk, flz, vwgk, vtgk, gewinn, skonto);

    private static readonly Gen<Kalkulationsauftrag> AuftragGen =
        from n in Gen.Choose(1, 10_000)
        from mek in Betrag(100_000)
        from ags in Gen.Choose(0, 6).SelectMany(k => ArbeitsgangGen.ArrayOf(k))
        from sekf in Betrag(500_000)
        from fls in Gen.Choose(0, 3).SelectMany(k => Betrag(5_000).Select(p => new Fremdleistung("FL", p)).ArrayOf(k))
        from z in ZuschlaegeGen
        select new Kalkulationsauftrag("Teil", n, mek, null, ags, sekf, fls, z);

    private static decimal B(Kalkulationsergebnis e, string zeile) => e.Schema.Single(s => s.Zeile == zeile).Betrag;

    [Property]
    public Property Verkaufspreis_je_Stueck_faellt_nicht_bei_steigender_Losgroesse() =>
        Prop.ForAll(
            (from a in AuftragGen
             from mehr in Gen.Choose(0, 10_000)
             select (a, mehr)).ToArbitrary(),
            t =>
            {
                var klein = Zuschlagskalkulation.Berechne(t.a);
                var gross = Zuschlagskalkulation.Berechne(t.a with { Losgroesse = t.a.Losgroesse + t.mehr });
                return gross.VerkaufspreisJeStueck <= klein.VerkaufspreisJeStueck
                    && gross.Herstellkosten <= klein.Herstellkosten;
            });

    [Property]
    public Property Zwischensummen_sind_immer_Summe_der_Zeilen() =>
        Prop.ForAll(AuftragGen.ToArbitrary(), a =>
        {
            var e = Zuschlagskalkulation.Berechne(a);
            return B(e, "30") == B(e, "10") + B(e, "20")
                && B(e, "80") == B(e, "30") + B(e, "40") + B(e, "50") + B(e, "60") + B(e, "70")
                && B(e, "110") == B(e, "80") + B(e, "90") + B(e, "100")
                && B(e, "140") == B(e, "110") + B(e, "120") + B(e, "130")
                && e.VerkaufspreisJeStueck == B(e, "140");
        });

    [Property]
    public Property Alle_Schemabetraege_sind_auf_Cent_gerundet_und_nicht_negativ() =>
        Prop.ForAll(AuftragGen.ToArbitrary(), a =>
            Zuschlagskalkulation.Berechne(a).Schema.All(z => z.Betrag >= 0 && z.Betrag == Math.Round(z.Betrag, 2)));

    [Property]
    public Property Staffel_ist_sortiert_ohne_Dubletten_und_je_Los_konsistent() =>
        Prop.ForAll(
            (from a in AuftragGen
             from ns in Gen.Choose(1, 5_000).ArrayOf()
             select (a, ns)).ToArbitrary(),
            t =>
            {
                var staffel = Zuschlagskalkulation.Staffel(t.a, t.ns);
                var losgroessen = staffel.Select(s => s.Losgroesse).ToList();
                return losgroessen.SequenceEqual(t.ns.Distinct().Order())
                    && staffel.All(s => s.VerkaufspreisJeLos == s.VerkaufspreisJeStueck * s.Losgroesse);
            });

    [Property]
    public bool Cent_Rundung_ist_idempotent(decimal betrag)
    {
        var einmal = Zuschlagskalkulation.Cent(betrag);
        return Zuschlagskalkulation.Cent(einmal) == einmal;
    }

    [Property]
    public bool Cent_Rundung_weicht_hoechstens_einen_halben_Cent_ab(decimal betrag) =>
        Math.Abs(Zuschlagskalkulation.Cent(betrag) - betrag) <= 0.005m;
}
