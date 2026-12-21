using System.Globalization;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Eigenschaftstests des Rechenkerns: FsCheck erzeugt gültige Aufträge (deutlich innerhalb der Wertgrenzen
/// <see cref="Rechenkern.Grenzen"/>) und prüft Regeln, die für jede Kalkulation gelten: Rundung nur am Ende, Linearität,
/// Preiseinheit-Invarianz, Mindestpreis, separate Einmalkosten, Nähe zu Regelwerk 1.
/// </summary>
public class RechenkernEigenschaftsTests
{
    private static Gen<decimal> Betrag(int maxCent) => Gen.Choose(0, maxCent).Select(c => c / 100m);

    private static readonly Gen<Arbeitsgang> EigenGen =
        from nr in Gen.Choose(1, 99)
        from tr in Betrag(12_000)
        from te in Betrag(6_000)
        from ms in Betrag(30_000)
        from ls in Betrag(8_000)
        from b in Gen.Elements(0m, 0.5m, 1m, 2m)
        from eb in Betrag(1_000)
        from es in Betrag(300)
        from v in Betrag(500)
        select new Arbeitsgang((nr * 10).ToString("0000", CultureInfo.InvariantCulture), $"AG {nr}", tr, te, ms, ls, null, b, eb, es, v);

    private static readonly Gen<Arbeitsgang> FremdGen =
        from basis in Gen.Elements(Abrechnungsbasis.JeStueck, Abrechnungsbasis.JeKg, Abrechnungsbasis.JeM2, Abrechnungsbasis.Pauschal)
        from preis in Betrag(5_000)
        from mindest in Betrag(20_000)
        from transport in Betrag(5_000)
        select new Arbeitsgang("0900", "Fremd", 0m, 0m, 0m, Fremd: new Fremdbezug(basis, preis, mindest, transport));

    private static readonly Gen<Einmalkosten> EinmalGen =
        from art in Gen.Elements(Enum.GetValues<Einmalkostenart>())
        from betrag in Betrag(100_000)
        from v in Gen.Elements(Verrechnung.Separat, Verrechnung.Umlegen, Verrechnung.Amortisation)
        from n in Gen.Choose(1, 20_000)
        from jeLos in Gen.Elements(true, false)
        select new Einmalkosten(art, "E", betrag, v, v == Verrechnung.Amortisation ? n : null, jeLos);

    private static Gen<Zuschlagssaetze> ZuschlaegeGen(int maxCent) =>
        from mgk in Betrag(maxCent)
        from flz in Betrag(maxCent)
        from vwgk in Betrag(maxCent)
        from vtgk in Betrag(maxCent)
        from gewinn in Betrag(maxCent)
        from skonto in Betrag(Math.Min(maxCent, 5_000))
        from sep in Betrag(maxCent)
        select new Zuschlagssaetze(mgk, flz, vwgk, vtgk, gewinn, skonto, sep);

    internal static Gen<Kalkulationsauftrag> AuftragGen(int maxZuschlagCent = 5_000) =>
        from m in Gen.Choose(1, 20_000)
        from mek in Betrag(100_000)
        from eigen in Gen.Choose(0, 5).SelectMany(k => EigenGen.ArrayOf(k))
        from fremd in Gen.Choose(0, 2).SelectMany(k => FremdGen.ArrayOf(k))
        from einmal in Gen.Choose(0, 3).SelectMany(k => EinmalGen.ArrayOf(k))
        from z in ZuschlaegeGen(maxZuschlagCent)
        from pe in Gen.Elements(1, 10, 100, 1000)
        from gewicht in Gen.Choose(1, 50_000).Select(g => g / 1000m)
        from flaeche in Gen.Choose(1, 10_000).Select(f => f / 10_000m)
        from einstell in Gen.Choose(0, 5)
        from ausschuss in Gen.Elements(0m, 0.5m, 2m, 10m)
        select new Kalkulationsauftrag("Teil", m, mek, null, [.. eigen, .. fremd], einmal, Standardschema.Saetze(z), pe, gewicht, flaeche, einstell, ausschuss);

    private static readonly string[] HkZeilen = ["30", "40", "41", "42", "50", "60", "70"];

    private static Schemazeile Z(Kalkulationsergebnis e, string zeile) => e.Schema.Single(s => s.Zeile == zeile);

    [Property(MaxTest = 200)]
    public Property Gerundet_wird_nur_die_Anzeige_Summen_rechnen_ungerundet() =>
        Prop.ForAll(AuftragGen().ToArbitrary(), a =>
        {
            var e = Rechenkern.Berechne(a);
            return e.Schema.All(z => z.Betrag == Rechenkern.Cent(z.Exakt))
                && Z(e, "30").Exakt == Z(e, "10").Exakt + Z(e, "20").Exakt
                && Z(e, "80").Exakt == HkZeilen.Sum(n => Z(e, n).Exakt)
                && Z(e, "110").Exakt == Z(e, "80").Exakt + Z(e, "90").Exakt + Z(e, "100").Exakt
                && e.VerkaufspreisExakt == Z(e, "110").Exakt + Z(e, "120").Exakt + Z(e, "130").Exakt
                && e.PreisJePreiseinheit == Rechenkern.Cent(e.VerkaufspreisExakt * a.Preiseinheit / a.Losgroesse)
                && e.Positionswert == Rechenkern.Cent(e.PreisJePreiseinheit * a.Losgroesse / a.Preiseinheit);
        });

    [Property(MaxTest = 200)]
    public Property Positionswert_weicht_hoechstens_um_die_Rundung_des_Belegwerts_ab() =>
        Prop.ForAll(AuftragGen().ToArbitrary(), a =>
        {
            var e = Rechenkern.Berechne(a);
            var grenze = (0.005m * a.Losgroesse / a.Preiseinheit) + 0.005m;
            return Math.Abs(e.Positionswert - e.VerkaufspreisExakt) <= grenze;
        });

    [Property(MaxTest = 200)]
    public Property Preiseinheit_aendert_nur_die_Darstellung() =>
        Prop.ForAll(
            (from a in AuftragGen() from pe in Gen.Elements(1, 10, 100, 1000) select (a, pe)).ToArbitrary(),
            t => Rechenkern.Berechne(t.a).VerkaufspreisExakt == Rechenkern.Berechne(t.a with { Preiseinheit = t.pe }).VerkaufspreisExakt);

    [Property(MaxTest = 200)]
    public Property Alle_Kosten_mal_k_ergibt_Verkaufspreis_mal_k() =>
        Prop.ForAll(
            (from a in AuftragGen() from k in Gen.Choose(2, 5) select (a, k: (decimal)k)).ToArbitrary(),
            t =>
            {
                var a = t.a;
                var k = t.k;
                var skaliert = a with
                {
                    MaterialeinzelkostenJeStueck = a.MaterialeinzelkostenJeStueck * k,
                    Arbeitsgaenge = [.. a.Arbeitsgaenge.Select(g => g with
                    {
                        MaschinensatzEuro = g.MaschinensatzEuro * k,
                        LohnsatzEuro = g.LohnsatzEuro * k,
                        EnergieBetriebEuro = g.EnergieBetriebEuro * k,
                        EnergieBereitschaftEuro = g.EnergieBereitschaftEuro * k,
                        VerbrauchJeStueckEuro = g.VerbrauchJeStueckEuro * k,
                        Fremd = g.Fremd is { } f ? f with { PreisEuro = f.PreisEuro * k, MindestpreisEuro = f.MindestpreisEuro * k, TransportEuro = f.TransportEuro * k } : null,
                    })],
                    Einmalkosten = [.. a.Einmalkosten.Select(x => x with { BetragEuro = x.BetragEuro * k })],
                };
                var basis = Rechenkern.Berechne(a).VerkaufspreisExakt;
                // decimal rechnet mit 28 Stellen: Divisionen durch 60 und (1 − Skonto) runden in der letzten Stelle.
                return Math.Abs(Rechenkern.Berechne(skaliert).VerkaufspreisExakt - (basis * k)) <= 0.000_000_01m;
            });

    [Property(MaxTest = 200)]
    public Property Fremdleistung_kostet_mindestens_Mindestpreis_plus_Transport_und_steigt_mit_der_Menge() =>
        Prop.ForAll(
            (from f in FremdGen from m in Gen.Choose(1, 5_000) from mehr in Gen.Choose(0, 5_000) select (f, m, mehr)).ToArbitrary(),
            t =>
            {
                var a = new Kalkulationsauftrag("Teil", t.m, 0m, null, [t.f], [], Standardschema.Saetze(new Zuschlagssaetze(0m, 0m, 0m, 0m, 0m, 0m)), FertiggewichtKg: 0.3m, OberflaecheM2: 0.02m);
                var klein = Rechenkern.Berechne(a).Arbeitsgaenge.Single().Fremdkosten;
                var gross = Rechenkern.Berechne(a with { Losgroesse = t.m + t.mehr }).Arbeitsgaenge.Single().Fremdkosten;
                return klein >= t.f.Fremd!.MindestpreisEuro + t.f.Fremd.TransportEuro && gross >= klein;
            });

    [Property(MaxTest = 200)]
    public Property Separate_Einmalkosten_beruehren_den_Preis_nicht() =>
        Prop.ForAll(AuftragGen().ToArbitrary(), a =>
        {
            var ohne = a with { Einmalkosten = [.. a.Einmalkosten.Where(e => e.Verrechnung != Verrechnung.Separat)] };
            var e = Rechenkern.Berechne(a);
            return e.VerkaufspreisExakt == Rechenkern.Berechne(ohne).VerkaufspreisExakt
                && e.EinmalkostenSeparat.Count == a.Einmalkosten.Count(x => x.Verrechnung == Verrechnung.Separat);
        });

    [Property(MaxTest = 200)]
    public Property Stueckpreis_faellt_nicht_bei_steigender_Menge_ohne_Mindestpreis_und_Ausschuss() =>
        Prop.ForAll(
            (from a in AuftragGen() from mehr in Gen.Choose(0, 5_000) select (a, mehr)).ToArbitrary(),
            t =>
            {
                // Ohne Amortisation (wächst mit m bis N) und ohne aufgerundeten Ausschuss gilt Monotonie je Stück.
                var a = t.a with
                {
                    AusschussProzent = 0m,
                    Einmalkosten = [.. t.a.Einmalkosten.Where(e => e.Verrechnung != Verrechnung.Amortisation)],
                };
                var klein = Rechenkern.Berechne(a);
                var gross = Rechenkern.Berechne(a with { Losgroesse = a.Losgroesse + t.mehr });
                // Toleranz für die letzte der 28 decimal-Stellen (Stückkosten ohne Fixanteil sind gleich, nicht kleiner).
                return gross.VerkaufspreisExakt / gross.Losgroesse <= (klein.VerkaufspreisExakt / klein.Losgroesse) + 0.000_000_000_001m;
            });

    [Property(MaxTest = 200)]
    public Property Altbestand_liegt_nahe_an_Regelwerk_1() =>
        Prop.ForAll(
            (from m in Gen.Choose(1, 5_000)
             from mek in Betrag(100_000)
             from ags in Gen.Choose(0, 4).SelectMany(k => EigenGen.Select(g => g with { LohnsatzEuro = 0m, Bedienanteil = 1m, EnergieBetriebEuro = 0m, EnergieBereitschaftEuro = 0m, VerbrauchJeStueckEuro = 0m, RuestlohnsatzEuro = null }).ArrayOf(k))
             from sekf in Betrag(100_000)
             from fl in Betrag(5_000)
             from z in ZuschlaegeGen(2_000)
             select new Kalkulationsauftrag("Alt", m, mek, null,
                 [.. ags, new Arbeitsgang("0900", "FL", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.JeStueck, fl))],
                 [new Einmalkosten(Einmalkostenart.Sonstiges, "SEKF", sekf, Verrechnung.Umlegen, JeLos: true)], Standardschema.Saetze(z))).ToArbitrary(),
            a =>
            {
                // Regelwerk 1 rundet jede Zeile (≤ 0,5 Cent, bis 14 Zeilen) und rechnet die Zuschläge auf gerundete Basen.
                var neu = Rechenkern.Berechne(a).VerkaufspreisExakt / a.Losgroesse;
                var alt = Regelwerk1.Schnappschuss(a, DateTimeOffset.UnixEpoch).VerkaufspreisJeStueck;
                return Math.Abs(neu - alt) <= 0.10m;
            });

    [Property(MaxTest = 200)]
    public Property Verkaufspreis_ist_Herstellkosten_mal_Faktoren_des_Standardschemas() =>
        Prop.ForAll(AuftragGen().ToArbitrary(), a =>
        {
            var e = Rechenkern.Berechne(a);
            var z = Standardschema.Zuschlaege(a.Saetze);
            var faktor = (1m + ((z.VerwaltungsgemeinkostenProzent + z.VertriebsgemeinkostenProzent) / 100m))
                * (1m + (z.GewinnProzent / 100m)) / (1m - (z.SkontoProzent / 100m));
            return Math.Abs(e.VerkaufspreisExakt - (e.Herstellkosten * faktor)) <= 0.000_000_1m;
        });

    [Property(MaxTest = 200)]
    public Property Fertigungskosten_wie_Regelwerk_1_ungerundet_bei_Lohn_0_und_Bedienanteil_1() =>
        Prop.ForAll(
            (from m in Gen.Choose(1, 20_000)
             from ags in Gen.Choose(1, 5).SelectMany(k => EigenGen.Select(g => g with { LohnsatzEuro = 0m, Bedienanteil = 1m, EnergieBetriebEuro = 0m, EnergieBereitschaftEuro = 0m, VerbrauchJeStueckEuro = 0m }).ArrayOf(k))
             select (m, ags)).ToArbitrary(),
            t =>
            {
                var a = new Kalkulationsauftrag("Alt", t.m, 0m, null, t.ags, [], Standardschema.Saetze(new Zuschlagssaetze(0m, 0m, 0m, 0m, 0m, 0m)));
                var regelwerk1 = t.ags.Sum(g => ((g.RuestzeitMin / t.m) + g.StueckzeitMin) * g.MaschinensatzEuro / 60m) * t.m;
                return Math.Abs(Rechenkern.Berechne(a).Fertigungskosten - regelwerk1) <= 0.000_000_1m;
            });

    [Property(MaxTest = 200)]
    public Property Fremdleistung_ist_stetig_an_der_Grenzmenge_des_Mindestpreises() =>
        Prop.ForAll(
            (from preis in Gen.Choose(1, 500).Select(c => c / 100m)
             from grenze in Gen.Choose(1, 5_000)
             from transport in Betrag(5_000)
             select (preis, grenze, transport)).ToArbitrary(),
            t =>
            {
                // Mindestpreis = Grenzmenge × Preis: darunter greift er, darüber nicht; an der Grenze kein Sprung.
                var mindest = t.grenze * t.preis;
                decimal Kosten(int m) => Rechenkern.Berechne(new Kalkulationsauftrag("Teil", m, 0m, null,
                    [new Arbeitsgang("0900", "Fremd", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.JeStueck, t.preis, mindest, t.transport))],
                    [], Standardschema.Saetze(new Zuschlagssaetze(0m, 0m, 0m, 0m, 0m, 0m)))).Arbeitsgaenge.Single().Fremdkosten;
                return Kosten(t.grenze) == mindest + t.transport
                    && Kosten(t.grenze + 1) == mindest + t.preis + t.transport
                    && (t.grenze == 1 || Kosten(t.grenze - 1) == mindest + t.transport);
            });

    [Property(MaxTest = 200)]
    public Property Umgelegte_Einmalkosten_mit_Amortisation_nie_mehr_als_der_Betrag() =>
        Prop.ForAll(
            (from m in Gen.Choose(1, 20_000) from n in Gen.Choose(1, 20_000) from b in Betrag(1_000_000) select (m, n, b)).ToArbitrary(),
            t =>
            {
                var a = new Kalkulationsauftrag("Teil", t.m, 0m, null, [],
                    [new Einmalkosten(Einmalkostenart.Vorrichtung, "V", t.b, Verrechnung.Amortisation, t.n)], Standardschema.Saetze(new Zuschlagssaetze(0m, 0m, 0m, 0m, 0m, 0m)));
                var umgelegt = Z(Rechenkern.Berechne(a), "50").Exakt;
                return umgelegt <= t.b && (t.n < t.m || umgelegt == t.b * t.m / t.n);
            });

    [Property(MaxTest = 200)]
    public Property Mehrmenge_null_fertigt_die_Losgroesse_und_Kosten_steigen_mit_Ausschuss_und_Einstellteilen() =>
        Prop.ForAll(
            (from a in AuftragGen() from e in Gen.Choose(0, 20) from x in Gen.Elements(0m, 1m, 5m, 25m) select (a, e, x)).ToArbitrary(),
            t =>
            {
                var ohne = t.a with { Einstellteile = 0, AusschussProzent = 0m };
                var mit = t.a with { Einstellteile = t.e, AusschussProzent = t.x };
                var r0 = Rechenkern.Berechne(ohne);
                return r0.Mengen.Fertigungsmenge == t.a.Losgroesse
                    && Rechenkern.Berechne(mit).Herstellkosten >= r0.Herstellkosten;
            });

    [Property]
    public bool Cent_Rundung_ist_idempotent(decimal betrag)
    {
        var einmal = Rechenkern.Cent(betrag);
        return Rechenkern.Cent(einmal) == einmal;
    }

    [Property]
    public bool Cent_Rundung_weicht_hoechstens_einen_halben_Cent_ab(decimal betrag) =>
        Math.Abs(Rechenkern.Cent(betrag) - betrag) <= 0.005m;
}
