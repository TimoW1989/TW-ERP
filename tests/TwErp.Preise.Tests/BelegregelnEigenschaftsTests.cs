using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Tests;

/// <summary>Eigenschaften der Belegregeln, der Rundungsstufe und des Zuschnitts über zufällige Werte: Reihenfolge, Rundung, Grenzen.</summary>
public class BelegregelnEigenschaftsTests
{
    private static readonly DateOnly Tag = new(2027, 3, 15);

    private static Gen<decimal> Cent(int hoechstens) => Gen.Choose(0, hoechstens).Select(c => c / 100m);

    private static readonly Gen<Belegposition> Position =
        from wert in Cent(50_000)
        from kg in Gen.Choose(0, 200_000)
        from ohneKg in Gen.Choose(0, 5)
        from material in Gen.Elements<Belegmaterial?>(null, new("PE1000", "REIN", "Platte", "natur", "Gehobelt", 20m), new("PE500", "Schwarz-Bunt", "Platte", "schwarz", "Gehobelt", 30m))
        from zuschnitte in Gen.Choose(0, 20)
        from gehobelt in ArbMap.Default.GeneratorFor<bool>()
        select new Belegposition(0, wert, ohneKg == 0 ? null : kg / 1000m, material, zuschnitte, gehobelt);

    private static readonly Gen<Zuschlagsregel> Regel =
        from art in Gen.Elements(Zuschlagsart.Materialteuerung, Zuschlagsart.Energie, Zuschlagsart.Hobelpauschale, Zuschlagsart.Zuschnittpauschale)
        from bezug in Gen.Elements<Zuschlagsbezug>([.. Zuschlagsregeln.Arten[art]])
        from wert in Gen.Choose(0, 50_000).Select(w => w / 10_000m)
        from kunde in Gen.Elements(null, "K", "FREMD")
        from bereich in Gen.Elements<Geltungsbereich?>(null, new("PE1000"), new("PE1000", "REIN"), new("PE500", DickeVon: 10m, DickeBis: 30m))
        from ab in Gen.Choose(-30, 10)
        select new Zuschlagsregel(art, bezug, wert, kunde, art == Zuschlagsart.Energie ? null : bereich, Tag.AddDays(ab));

    private sealed record Lage(Beleganfrage Beleg, IReadOnlyList<Zuschlagsregel> Regeln, decimal Mindest);

    private static readonly Arbitrary<Lage> Lagen = (
        from positionen in Position.ArrayOf(5)
        from anzahl in Gen.Choose(0, 5)
        from regeln in Regel.ArrayOf(8)
        from mindest in Cent(100_000)
        select new Lage(new(Tag, [.. positionen.Take(anzahl).Select((p, i) => p with { Nr = i + 1 })], "K"), [.. regeln.DistinctBy(Zuschlagsregeln.Schluessel)], mindest)).ToArbitrary();

    private static Belegregeln Rechne(Lage l, decimal? mindest = null) => Belegrechnung.Rechne(l.Beleg, ["K"], l.Regeln, new(mindest ?? l.Mindest));

    [Property(MaxTest = 500)]
    public Property Der_Mindestauftragswert_haengt_nie_an_den_Zuschlaegen() => Prop.ForAll(Lagen, l =>
    {
        var mit = Rechne(l);
        var ohne = Belegrechnung.Rechne(l.Beleg, ["K"], [], new(l.Mindest));
        decimal? Fuellung(Belegregeln b) => b.Zeilen.SingleOrDefault(z => z.Art == Zuschlagsart.Mindermenge)?.Betrag;
        var erwartet = mit.Warenwert > 0 && mit.Warenwert < l.Mindest ? l.Mindest - mit.Warenwert : (decimal?)null;
        return Fuellung(mit) == erwartet && Fuellung(ohne) == erwartet && (erwartet is null || ohne.Summe == l.Mindest);
    });

    [Property(MaxTest = 500)]
    public Property Jede_Zeile_steht_auf_Cent_und_die_Summe_geht_auf() => Prop.ForAll(Lagen, l =>
    {
        var e = Rechne(l);
        return e.Zeilen.All(z => z.Betrag > 0 && decimal.Round(z.Betrag, 2) == z.Betrag) && e.Warenwert == l.Beleg.Positionen.Sum(p => p.Positionswert) && e.Summe == e.Warenwert + e.Zeilen.Sum(z => z.Betrag)
            // Feste Reihenfolge: erst je Position, dann Beleg, die Mindermenge zuletzt.
            && e.Zeilen.Select(z => z.Position ?? int.MaxValue).SequenceEqual(e.Zeilen.Select(z => z.Position ?? int.MaxValue).Order())
            && e.Zeilen.Take(Math.Max(0, e.Zeilen.Count - 1)).All(z => z.Art != Zuschlagsart.Mindermenge);
    });

    [Property(MaxTest = 300)]
    public Property Reihenfolge_der_Regeln_ist_egal() => Prop.ForAll(Lagen, l =>
    {
        var (a, b) = (Rechne(l), Rechne(l with { Regeln = [.. l.Regeln.Reverse()] }));
        return a.Zeilen.SequenceEqual(b.Zeilen) && a.Summe == b.Summe && a.Hinweise.SequenceEqual(b.Hinweise);
    });

    [Property(MaxTest = 500)]
    public Property Rundungsstufe_trifft_das_naechste_Vielfache() => Prop.ForAll(
        (from preis in Gen.Choose(1, 9_000_000) from kg in Gen.Choose(1, 90_000) from stufe in Gen.Elements(Enum.GetValues<Rundungsstufe>()) from menge in Gen.Choose(1, 500) select (preis / 10_000m, kg / 1000m, stufe, menge)).ToArbitrary(), x =>
    {
        var (preis, kg, stufe, menge) = x;
        var artikel = new Preisartikel("A", null, "PE1000", null, "Platte", null, null, 20m, new("STK", [new("KG", kg, 1m)]));
        var e = Preisfindung.Finde(new(Tag, new(menge, "STK"), artikel), [new("500000", 1, null, "EUR", Tag, null, [new(1, null, null, new("PE1000", null, "Platte", null, null, null, null), "KG", 1m, [new(0, preis)])])], rundung: stufe);
        var schritt = 1m / (int)stufe;
        return e.Preis is { } p
            ? p.Betrag % schritt == 0 && Math.Abs(p.Betrag - (preis * kg)) <= schritt / 2 && p.Positionswert == p.Betrag * menge
            : preis * kg < schritt / 2;
    });

    [Property(MaxTest = 500)]
    public Property Mindestpreis_ist_untere_Grenze_und_aendert_sonst_nichts() => Prop.ForAll(
        (from preis in Gen.Choose(1, 90_000) from menge in Gen.Choose(1, 500_000) from mindest in Gen.Choose(1, 100_000) from grenze in Gen.Choose(1, 300) select (preis / 100m, menge / 1000m, mindest / 100m, grenze)).ToArbitrary(), x =>
    {
        var (preis, menge, mindest, grenze) = x;
        var artikel = new Preisartikel("A", null, "PE1000", null, "Platte", null, null, 20m, new("KG", []));
        Preisangabe? Preis(decimal? m) => Preisfindung.Finde(new(Tag, new(menge, "KG"), artikel),
            [new("500000", 1, null, "EUR", Tag, null, [new(1, null, null, new("PE1000", null, "Platte", null, null, null, null), "KG", 1m, [new(0, preis), new(grenze, preis * 0.9m)], m)])]).Preis;
        return (Preis(null), Preis(mindest)) is not ({ } ohne, { } mit)
            || (mit.Positionswert == Math.Max(ohne.Positionswert, mindest) && mit.Betrag == ohne.Betrag && mit.Mindestpreis is not null == ohne.Positionswert < mindest && mit.Herkunft.AbMenge == ohne.Herkunft.AbMenge);
    });

    [Property(MaxTest = 500)]
    public Property Ganze_Zuschnitte_reichen_und_keiner_ist_zu_viel() => Prop.ForAll((from t in Gen.Choose(1, 1_000_000) from je in Gen.Choose(1, 500) select (t, je)).ToArbitrary(), x =>
    {
        var (anzahl, frei) = Zuschnittregeln.Anzahl(x.t, x.je);
        return anzahl * (long)x.je - frei == x.t && frei >= 0 && frei < x.je;
    });

    [Property(MaxTest = 500)]
    public Property Die_gewaehlte_Platte_ist_die_duennste_die_reicht() => Prop.ForAll(
        (from dicken in Gen.Choose(10, 1000).ArrayOf(6) from press in ArbMap.Default.GeneratorFor<bool>().ArrayOf(6) from s in Gen.Choose(10, 1000) select (dicken, press, s)).ToArbitrary(), x =>
    {
        var platten = x.dicken.Select((d, i) => new Platte($"{i}", d / 10m, null, x.press[i], true, null, null)).ToList();
        var gewaehlt = Zuschnittregeln.Waehle(platten, new(100m, 100m, x.s / 10m, Werkstoff: "PE1000"));
        var moeglich = platten.Where(p => !p.Pressblank && p.DickeMm >= x.s / 10m).Select(p => (decimal?)p.DickeMm).Min();
        return gewaehlt?.DickeMm == moeglich && gewaehlt?.Pressblank != true;
    });

    [Property(MaxTest = 300)]
    public Property Mengenvorteil_mit_Auffuellen_gleicht_der_Vollsuche() => Prop.ForAll(
        (from kg in Gen.Choose(500, 6_000)
         from ab in Gen.Choose(10, 150)
         from preis in Gen.Choose(200, 1_500)
         from nachlass in Gen.Choose(1, 60)
         from menge in Gen.Choose(1, 60)
         from mindest in Gen.Choose(0, 80_000)
         from regeln in Regel.ArrayOf(4)
         select (kg / 1000m, ab, preis / 100m, nachlass, menge, mindest / 100m, regeln.DistinctBy(Zuschlagsregeln.Schluessel).ToList())).ToArbitrary(), x =>
    {
        var (kg, ab, preis, nachlass, menge, mindest, regeln) = x;
        var artikel = new Preisartikel("A", null, "PE1000", "REIN", "Platte", null, null, 20m, new("STK", [new("KG", kg, 1m)]));
        Belegposition? Position(int m) => Preisfindung.Finde(new(Tag, new(m, "STK"), artikel),
            [new("500000", 1, null, "EUR", Tag, null, [new(1, "A", null, null, "KG", 1m, [new(0, preis), new(ab, preis * (100 - nachlass) / 100m)])])]).Position;
        Belegregeln Beleg(Belegposition p) => Belegrechnung.Rechne(new(Tag, [p], "K"), ["K"], regeln, new(mindest));
        var jetzt = Beleg(Position(menge)!);
        var gesucht = Enumerable.Range(menge + 1, Math.Max(0, (int)Math.Ceiling(ab / kg) + 1 - menge)).FirstOrDefault(m => Beleg(Position(m)!).Summe < jetzt.Summe);
        return gesucht == (jetzt.Mengenvorteile.SingleOrDefault()?.Menge ?? 0m);
    });
}
