using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Tests;

/// <summary>Eigenschaften der Preisfindung über zufällige Listen (Konzept Preise, Abschnitt 11): Vorrang, Staffelgrenzen, Gültigkeit, Rundung.</summary>
public class PreisfindungEigenschaftsTests
{
    private static readonly DateOnly Beginn = new(2027, 1, 1);

    private static readonly Gen<decimal> Betrag = Gen.Choose(1, 200_000).Select(c => c / 100m);

    /// <summary>Eine bis fünf Stufen, erste bei 0; die Preise dürfen auch steigen.</summary>
    private static readonly Gen<IReadOnlyList<Staffelstufe>> Staffel =
        from schritte in Gen.Choose(1, 500_000).Select(x => x / 1000m).ArrayOf(4)
        from anzahl in Gen.Choose(1, 5)
        from preise in Betrag.ArrayOf(5)
        select (IReadOnlyList<Staffelstufe>)[.. Enumerable.Range(0, anzahl).Select(i => new Staffelstufe(schritte.Take(i).Sum(), preise[i]))];

    private static readonly Gen<Blattzeile> Zeile =
        from staffel in Staffel
        from art in Gen.Choose(0, 5)
        from von in Gen.Choose(1, 40)
        from breite in Gen.Choose(0, 30)
        from basis in Gen.Elements("KG", "STK")
        select art == 0
            ? new Blattzeile(0, "A1", null, null, basis, 1m, staffel)
            : new Blattzeile(0, null, null, new("PE1000", null, "Platte", art == 1 ? "natur" : null, null, von, von + breite), basis, 1m, staffel);

    /// <summary>Listen wie nach der Prüfung: eindeutige Zeilen, fortlaufend nummeriert.</summary>
    private static Gen<Preisblatt> Blatt(string nummer, string? kunde) =>
        from zeilen in Zeile.ArrayOf(6)
        from anzahl in Gen.Choose(0, 6)
        from ab in Gen.Choose(-60, 30)
        from dauer in Gen.Choose(0, 120)
        from offen in ArbMap.Default.GeneratorFor<bool>()
        let gueltigAb = Beginn.AddDays(ab)
        let eindeutig = zeilen.Take(anzahl).Aggregate(new List<Blattzeile>(), (liste, z) =>
        {
            var neu = z with { Nr = liste.Count + 1 };
            return Listenregeln.Pruefe(new("x", "EUR", Beginn, null, null), [.. liste, neu]).Count == 0 ? [.. liste, neu] : liste;
        })
        select new Preisblatt(nummer, 1, kunde, "EUR", gueltigAb, offen ? null : gueltigAb.AddDays(dauer), eindeutig);

    private sealed record Lage(IReadOnlyList<Preisblatt> Blaetter, Preisfall Fall);

    private static readonly Arbitrary<Lage> Lagen = (
        from s1 in Blatt("500000", null)
        from s2 in Blatt("500003", null)
        from k1 in Blatt("500001", "K")
        from k2 in Blatt("500002", "K")
        from menge in Gen.Choose(1, 3_000_000)
        from einheit in Gen.Elements("KG", "STK")
        from dicke in Gen.Choose(1, 60)
        from kg in Gen.Choose(1, 500_000)
        let artikel = new Preisartikel("A1", null, "PE1000", null, "Platte", "natur", null, dicke, new("STK", [new("KG", kg / 1000m, 1m)]))
        select new Lage([s1, s2, k1, k2], new(Beginn, new(menge / 1000m, einheit), artikel))).ToArbitrary();

    private static int Rang(Preisergebnis e) => (int)e.Preis!.Herkunft.Quelle;

    [Property(MaxTest = 500)]
    public Property Hoeherer_Rang_gewinnt_immer() => Prop.ForAll(Lagen, l =>
    {
        var alle = Preisfindung.Finde(l.Fall, l.Blaetter);
        // Unabhängig bestimmt: bester Rang, den irgendeine am Stichtag gültige Liste bietet.
        var moeglich = l.Blaetter.Where(b => b.GueltigAb <= Beginn && (b.GueltigBis is null || b.GueltigBis >= Beginn))
            .SelectMany(b => b.Zeilen.Where(z => z.Artikel is not null || (z.Gruppe!.DickeVon <= l.Fall.Artikel.DickeMm && z.Gruppe.DickeBis >= l.Fall.Artikel.DickeMm))
                .Select(z => (b.Kunde, Artikel: z.Artikel is not null) switch { ("K", true) => Preisquelle.KundeArtikel, ("K", false) => Preisquelle.KundePreisgruppe, (_, true) => Preisquelle.StandardArtikel, _ => Preisquelle.StandardPreisgruppe })).ToList();
        return moeglich.Count == 0 ? alle.Preis is null && alle.KeinPreis is not null : alle.Preis is null || Rang(alle) == (int)moeglich.Min();
    });

    [Property(MaxTest = 300)]
    public Property Reihenfolge_von_Listen_und_Zeilen_ist_egal() => Prop.ForAll(Lagen, l =>
    {
        var a = Preisfindung.Finde(l.Fall, l.Blaetter);
        var b = Preisfindung.Finde(l.Fall, [.. l.Blaetter.Reverse().Select(x => x with { Zeilen = [.. x.Zeilen.Reverse()] })]);
        return Equals(a.Preis, b.Preis) && a.KeinPreis == b.KeinPreis && a.Hinweise.SequenceEqual(b.Hinweise);
    });

    [Property(MaxTest = 500)]
    public Property Ergebnis_ist_nie_null_und_haelt_die_Rundungsregeln() => Prop.ForAll(Lagen, l =>
    {
        var e = Preisfindung.Finde(l.Fall, l.Blaetter);
        if (e.Preis is not { } p)
        {
            return !string.IsNullOrEmpty(e.KeinPreis);
        }
        return e.KeinPreis is null && p.Betrag > 0 && p.Positionswert > 0 && Math.Abs(p.Betrag - p.Ungerundet) <= 0.005m
            && p.Positionswert == Math.Round(p.Betrag * l.Fall.Menge.Wert / p.Preismenge, 2, MidpointRounding.AwayFromZero);
    });

    [Property(MaxTest = 300)]
    public Property Ausserhalb_der_Gueltigkeit_gibt_es_keinen_Preis_der_Liste() => Prop.ForAll(Lagen, l =>
        Preisfindung.Finde(l.Fall, l.Blaetter).Preis is not { } p || (p.Herkunft.GueltigAb <= Beginn && (p.Herkunft.GueltigBis is null || p.Herkunft.GueltigBis >= Beginn)));

    [Property(MaxTest = 300)]
    public Property Stufe_gilt_ab_ihrer_Grenze_und_keinen_Hauch_frueher() => Prop.ForAll(Staffel.ToArbitrary(), staffel =>
        staffel.Select((s, i) => (s, i)).All(x => ReferenceEquals(Preisfindung.Stufe(staffel, x.s.AbMenge), x.s)
            && (x.i == 0 || ReferenceEquals(Preisfindung.Stufe(staffel, x.s.AbMenge - 0.000001m), staffel[x.i - 1]))));

    [Property(MaxTest = 300)]
    public Property Innerhalb_einer_Stufe_steigt_der_Positionswert_mit_der_Menge() => Prop.ForAll(Lagen, l =>
    {
        var mehr = l.Fall with { Menge = l.Fall.Menge with { Wert = l.Fall.Menge.Wert + 0.5m } };
        return Preisfindung.Finde(l.Fall, l.Blaetter).Preis is not { } a || Preisfindung.Finde(mehr, l.Blaetter).Preis is not { } b
            || a.Herkunft != b.Herkunft || b.Positionswert >= a.Positionswert;
    });

    [Property(MaxTest = 500)]
    public Property Mengenvorteile_stimmen_mit_der_eigenen_Auskunft_ueberein() => Prop.ForAll(Lagen, l =>
    {
        var e = Preisfindung.Finde(l.Fall, l.Blaetter);
        return e.Preis is not { } p || e.Position!.Groessere.All(g => g.Menge > l.Fall.Menge.Wert && g.Gesamtpreis + g.Ersparnis == p.Positionswert && g.Ersparnis > 0
            && Preisfindung.Finde(l.Fall with { Menge = new(g.Menge, l.Fall.Menge.Einheit) }, l.Blaetter).Preis is { } q && q.Positionswert == g.Gesamtpreis && q.GewichtKg == g.GewichtKg);
    });

    /// <summary>Kurze Staffeln in kg, m² oder Stück, damit sich jede größere Menge durchprobieren lässt.</summary>
    private static readonly Arbitrary<(int Menge, Preisartikel Artikel, Preisblatt Blatt, Rundungsstufe Stufe)> Kleine = (
        from kg in Gen.Choose(500, 9_000)
        from m2 in Gen.Choose(50, 900)
        from basis in Gen.Elements("KG", "M2", "STK")
        from abstaende in Gen.Choose(1, 6_000).ArrayOf(3)
        from preise in Gen.Choose(100, 2_000).ArrayOf(4)
        from anzahl in Gen.Choose(1, 4)
        from mindest in Gen.Choose(0, 40_000)
        from menge in Gen.Choose(1, 60)
        from stufe in Gen.Elements(Enum.GetValues<Rundungsstufe>())
        let staffel = Enumerable.Range(0, anzahl).Select(i => new Staffelstufe(abstaende.Take(i).Sum() / 100m, preise[i] / 100m)).ToList()
        select (menge, new Preisartikel("A1", null, "PE1000", null, "Platte", null, null, 20m, new("STK", [new("KG", kg / 1000m, 1m), new("M2", m2 / 1000m, 1m)])),
            new Preisblatt("500000", 1, null, "EUR", Beginn, null, [new(1, "A1", null, null, basis, 1m, staffel, mindest < 20_000 ? null : mindest / 100m)]), stufe)).ToArbitrary();

    [Property(MaxTest = 500)]
    public Property Der_Mengenvorteil_ist_die_kleinste_guenstigere_Menge_der_Vollsuche() => Prop.ForAll(Kleine, x =>
    {
        Preisergebnis Finde(decimal menge) => Preisfindung.Finde(new(Beginn, new(menge, "STK"), x.Artikel), [x.Blatt], rundung: x.Stufe);
        var e = Finde(x.Menge);
        if (e.Preis is not { } p)
        {
            return true;
        }
        // Über der höchsten Grenze (180) wird es nur noch teurer; das leichteste Stück hat 0,05 m².
        var grenze = (int)Math.Ceiling(x.Blatt.Zeilen[0].Staffel[^1].AbMenge / x.Blatt.Zeilen[0].Basis switch { "KG" => x.Artikel.Umrechnung.Bruecken[0].Zaehler, "M2" => x.Artikel.Umrechnung.Bruecken[1].Zaehler, _ => 1m }) + 1;
        var gesucht = Enumerable.Range(x.Menge + 1, Math.Max(0, grenze - x.Menge)).Select(m => (Menge: (decimal)m, Preis: Finde(m).Preis?.Positionswert)).FirstOrDefault(m => m.Preis < p.Positionswert);
        return e.Position!.Groessere is [var g, ..] ? (g.Menge, (decimal?)g.Gesamtpreis) == gesucht : gesucht.Preis is null;
    });
}
