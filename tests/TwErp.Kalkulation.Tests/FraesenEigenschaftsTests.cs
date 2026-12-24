using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Tests;

/// <summary>Eigenschaften des Fräsens, die für alle gültigen Eingaben gelten.</summary>
public class FraesenEigenschaftsTests
{
    private static readonly string[] Gruppen = [.. Schnittwerte.Werkstoffgruppen.Select(g => g.Kennung)];

    /// <summary>Elemente mit Zustellung in der Tiefe; die Maße passen zu jedem Fräser bis Ø 20.</summary>
    private static readonly string[] MitZustellung = ["planfraesen", "schulterfraesen", "konturfraesen", "tasche", "kreistasche", "nutfraesen"];

    private static readonly string[] Bahnelemente = [.. MitZustellung, "kantenfase"];

    private static Gen<decimal> Zahl(int min, int max, int teiler = 10) => Gen.Choose(min, max).Select(x => (decimal)x / teiler);

    private static Dictionary<string, decimal?> Werte(string typ, decimal laenge, decimal breite, decimal tiefe) => typ switch
    {
        "planfraesen" => new() { ["laenge"] = laenge, ["breite"] = breite, ["aufmass"] = tiefe },
        "konturfraesen" => new() { ["laenge"] = laenge, ["tiefe"] = tiefe, ["aufmass"] = breite },
        "kreistasche" => new() { ["d"] = breite + 5m, ["tiefe"] = tiefe },
        "kantenfase" => new() { ["laenge"] = laenge },
        "tasche" => new() { ["laenge"] = laenge, ["breite"] = breite + 5m, ["tiefe"] = tiefe },
        "nutfraesen" => new() { ["laenge"] = laenge, ["breite"] = breite, ["tiefe"] = tiefe },
        _ => new() { ["laenge"] = laenge, ["breite"] = breite, ["tiefe"] = tiefe },
    };

    private static Dictionary<string, decimal?> Mit(Dictionary<string, decimal?> werte, string name, decimal wert) => new(werte) { [name] = wert };

    private static Detailergebnis R(string gruppe, IReadOnlyList<Elementeingabe> elemente, Maschinendaten? m = null, decimal? teile = null, decimal? zuschnitte = null, string? spannmittel = null, decimal? wechselS = 20m) =>
        Detailrechner.Berechne(new Detailauftrag(
            Zerspanungskopf.Neu(gruppe, "HM").MitWert("teileJeZuschnitt", teile).MitWert("zuschnitteJeAufspannung", zuschnitte).MitWert("rohteilLMm", 1600m).MitWert("rohteilBMm", 300m).MitAuswahl("spannmittel", spannmittel),
            [new Aufspannung(null, wechselS, 0m, elemente)], Technologie: "fraesen", Regelwerk: 1), m);

    private static Elementergebnis E(string gruppe, string typ, Dictionary<string, decimal?> werte, Maschinendaten? m = null)
    {
        var e = R(gruppe, [new Elementeingabe(typ, null, null, werte)], m).Elemente.Single();
        return e.Rechenbar ? e : throw new InvalidOperationException($"{typ}: {string.Join(" ", e.Meldungen.Select(x => x.Text))}");
    }

    private sealed record Fall(string Gruppe, string Typ, decimal L, decimal B, decimal T)
    {
        public Dictionary<string, decimal?> Eingabe => Werte(Typ, L, B, T);
    }

    private static Gen<Fall> Faelle(string[] typen) =>
        from g in Gen.Elements(Gruppen)
        from typ in Gen.Elements(typen)
        from l in Zahl(500, 10000)
        from b in Zahl(50, 500)
        from t in Zahl(5, 400)
        select new Fall(g, typ, l, b, t);

    [Property(MaxTest = 400)]
    public Property Zeiten_sind_positiv_und_endlich_und_jede_Zeile_hat_einen_Rechenweg() =>
        Prop.ForAll(Faelle(Bahnelemente).ToArbitrary(), f =>
        {
            var e = E(f.Gruppe, f.Typ, f.Eingabe);
            return e.ThMin > 0m && e.ThMin < 100_000m && e.Schnitte >= 1 && e.TnMin > 0m && e.Rechenweg.Any(z => z.StartsWith("vf = fz · z · n", StringComparison.Ordinal));
        });

    [Property(MaxTest = 400)]
    public Property Mehr_Zustellung_braucht_nie_mehr_Schnitte_oder_Zeit() =>
        Prop.ForAll((from f in Faelle(MitZustellung) from ap in Zahl(5, 100) from mehr in Zahl(1, 200) select (f, ap, mehr)).ToArbitrary(), x =>
        {
            var flach = E(x.f.Gruppe, x.f.Typ, Mit(x.f.Eingabe, "ap", x.ap));
            var tief = E(x.f.Gruppe, x.f.Typ, Mit(x.f.Eingabe, "ap", x.ap + x.mehr));
            // Leistung ohne Maschine unbegrenzt; Rundung der Zeit auf 0,0001 min.
            return tief.Schnitte <= flach.Schnitte && tief.ThMin <= flach.ThMin + 0.0001m;
        });

    [Property(MaxTest = 300)]
    public Property Hauptzeit_waechst_mit_Laenge_und_Tiefe() =>
        Prop.ForAll((from f in Faelle(Bahnelemente) from dl in Zahl(0, 5000) from dt in Zahl(0, 300) select (f, dl, dt)).ToArbitrary(), x =>
        {
            var basis = E(x.f.Gruppe, x.f.Typ, x.f.Eingabe).ThMin;
            // Kürzere Länge darf die Breite nicht unterschreiten (sonst tauschen Lang- und Querseite, auch das wird nicht kürzer).
            return E(x.f.Gruppe, x.f.Typ, (x.f with { L = x.f.L + x.dl }).Eingabe).ThMin >= basis && E(x.f.Gruppe, x.f.Typ, (x.f with { T = x.f.T + x.dt }).Eingabe).ThMin >= basis - 0.0001m;
        });

    [Property(MaxTest = 300)]
    public Property Schneller_schneiden_dauert_nie_laenger() =>
        Prop.ForAll((from f in Faelle(Bahnelemente) from feld in Gen.Elements("vc", "fz", "z") from a in Gen.Choose(1, 20) from mehr in Gen.Choose(1, 20) select (f, feld, a, mehr)).ToArbitrary(), x =>
        {
            decimal Wert(int n) => x.feld switch { "vc" => n * 10m, "fz" => n * 0.01m, _ => n };
            return E(x.f.Gruppe, x.f.Typ, Mit(x.f.Eingabe, x.feld, Wert(x.a + x.mehr))).ThMin <= E(x.f.Gruppe, x.f.Typ, Mit(x.f.Eingabe, x.feld, Wert(x.a))).ThMin;
        });

    /// <summary>Anfahrwege: Der Weg ist nie kürzer als die Kante selbst, und mehr An- und Überlauf verkürzt nie.</summary>
    [Property(MaxTest = 300)]
    public Property Anfahrwege_verlaengern_die_Bahn() =>
        Prop.ForAll((from g in Gen.Elements(Gruppen) from typ in Gen.Elements("schulterfraesen", "konturfraesen", "kantenfase", "nutfraesen") from l in Zahl(500, 10000) from lz in Zahl(0, 500) from mehr in Zahl(0, 500) select (g, typ, l, lz, mehr)).ToArbitrary(), x =>
        {
            var werte = Mit(Mit(Mit(Werte(x.typ, x.l, 5m, 1m), "vc", 100m), "fz", 0.1m), "z", 2m);
            if (x.typ != "kantenfase")
            {
                werte = Mit(Mit(werte, "aufmassSchlichten", 0m), "ap", 1m);
            }
            var d = x.typ == "nutfraesen" ? 5m : x.typ == "kantenfase" ? 10m : 12m;
            if (x.typ is "schulterfraesen" or "konturfraesen")
            {
                werte = Mit(werte, "ae", 5m);
            }
            // Ein Schnitt über genau die Länge: L / vf mit vf = 0,1 · 2 · 100 000 / (π · D)
            var ohneAnfahrt = x.l * Detailrechner.Pi * d / 20_000m;
            var kurz = E(x.g, x.typ, Mit(werte, "lz", Math.Min(x.lz, 100m)));
            return kurz.Schnitte == 1 && kurz.ThMin >= ohneAnfahrt - 0.0001m && E(x.g, x.typ, Mit(werte, "lz", Math.Min(x.lz + x.mehr, 100m))).ThMin >= kurz.ThMin;
        });

    [Property(MaxTest = 300)]
    public Property Grenzen_der_Maschine_verkuerzen_nie() =>
        Prop.ForAll((from f in Faelle(Bahnelemente) from n in Gen.Choose(500, 20000) from kw in Zahl(5, 300) from vf in Gen.Choose(200, 20000) select (f, n, kw, vf)).ToArbitrary(), x =>
        {
            var frei = E(x.f.Gruppe, x.f.Typ, x.f.Eingabe).ThMin;
            return new[] { new Maschinendaten(x.n, null, null, "M"), new Maschinendaten(null, x.kw, null, "M"), new Maschinendaten(null, null, null, "M", VorschubMaxMmMin: x.vf), new Maschinendaten(x.n, x.kw, null, "M", VorschubMaxMmMin: x.vf) }
                .All(m => E(x.f.Gruppe, x.f.Typ, x.f.Eingabe, m).ThMin >= frei);
        });

    /// <summary>Tasche: nie schneller als Volumen durch Zeitspanvolumen (Umrechnung ohne Schlichtaufmaß).</summary>
    [Property(MaxTest = 200)]
    public Property Tasche_ist_nie_schneller_als_das_Zeitspanvolumen() =>
        Prop.ForAll((from l in Zahl(300, 3000) from b in Zahl(300, 3000) from t in Zahl(5, 400) from ap in Zahl(5, 100) select (l, b, t, ap)).ToArbitrary(), x =>
        {
            var e = E("P2", "tasche", new() { ["laenge"] = x.l, ["breite"] = x.b, ["tiefe"] = x.t, ["aufmassSchlichten"] = 0m, ["dFraeser"] = 12m, ["ap"] = x.ap, ["ae"] = 4m, ["vc"] = 100m, ["fz"] = 0.1m, ["z"] = 2m });
            var vf = 0.1m * 2m * 100_000m / (Detailrechner.Pi * 12m);
            return e.ThMin >= x.l * x.b * x.t / (4m * x.ap * vf) - 0.0001m && e.Schnitte == (int)Math.Ceiling(x.t / x.ap);
        });

    [Property(MaxTest = 200)]
    public Property Anzahl_k_ist_k_fache_Hauptzeit() =>
        Prop.ForAll((from f in Faelle(Bahnelemente) from k in Gen.Choose(2, 50) select (f, k)).ToArbitrary(), x =>
        {
            var eins = E(x.f.Gruppe, x.f.Typ, x.f.Eingabe);
            var viele = E(x.f.Gruppe, x.f.Typ, Mit(x.f.Eingabe, "anzahl", x.k));
            return viele.Schnitte == x.k * eins.Schnitte && Math.Abs(viele.ThMin - x.k * eins.ThMin) <= 0.00005m * (x.k + 1);
        });

    /// <summary>Mehr Teile je Zuschnitt oder mehr Zuschnitte je Aufspannung verlängern die Stückzeit nie – mit Eingabe wie mit Vorschlag.</summary>
    [Property(MaxTest = 300)]
    public Property Mehr_Teile_je_Aufspannung_verlaengern_die_Stueckzeit_nie() =>
        Prop.ForAll(
            (from f in Faelle(Bahnelemente)
             from teile in Gen.Choose(1, 20)
             from mehrTeile in Gen.Choose(0, 20)
             from zuschnitte in Gen.Choose(1, 10)
             from mehrZuschnitte in Gen.Choose(0, 10)
             from wechsel in Gen.Elements<decimal?>(null, 0m, 15m, 47m, 600m)
             from mittel in Gen.Elements("SB", "VP", "VO", "NP", "PR")
             select (f, teile, mehrTeile, zuschnitte, mehrZuschnitte, wechsel, mittel)).ToArbitrary(),
            x =>
            {
                IReadOnlyList<Elementeingabe> elemente =
                [
                    new("planfraesen", null, null, new Dictionary<string, decimal?>()),
                    new(x.f.Typ, null, null, x.f.Eingabe),
                    new("bohren", null, null, new Dictionary<string, decimal?> { ["d"] = 6m, ["tiefe"] = 10m }),
                    new("anstellen", null, null, new Dictionary<string, decimal?>()),
                ];
                Detailergebnis Bei(int t, int z) => R(x.f.Gruppe, elemente, teile: t, zuschnitte: z, spannmittel: x.mittel, wechselS: x.wechsel);
                var basis = Bei(x.teile, x.zuschnitte);
                var mehr = Bei(x.teile + x.mehrTeile, x.zuschnitte + x.mehrZuschnitte);
                return basis.Rechenbar && mehr.Rechenbar && mehr.TeMin <= basis.TeMin && mehr.TrMin == basis.TrMin;
            });
}
