using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Rezyklatanteil, Rezyklatsperre, Chargenmasse und Nummern: von Hand gerechnete Referenzfälle (Konzept 8, Paket B).</summary>
public class ChargenTests
{
    private static readonly Abnehmer OhneRezyklat = new("K1", "Kunde ohne Rezyklat", Rezyklatvorgabe.KeinRezyklat);

    private static Rezyklatweg Rechne(Chargenstufe stufe, Rezyklatart artikel, decimal? eingabe, params Elternanteil[] eltern)
    {
        var r = Rezyklatrechnung.Rechne(stufe, artikel, eltern, eingabe);
        Assert.True(r.Ok, r.Fehler);
        return r.Wert;
    }

    [Fact]
    public void Pressung_aus_80_kg_Neuware_und_20_kg_Mahlgut_hat_20_Prozent_mit_Rechenweg()
    {
        // (80 × 0 + 20 × 100) ÷ 100 = 20 %
        var weg = Rechne(Chargenstufe.Pressung, Rezyklatart.Rezyklat, null, new Elternanteil("26-1", Chargenstufe.Zukauf, 80m, 0m), new("26-2", Chargenstufe.Mahlgut, 20m, 100m));
        Assert.Equal(20m, weg.AnteilProzent);
        Assert.Equal((100m, 20m, "Gewichtet"), (weg.SummeMasseKg, weg.SummeRezyklatKg, weg.Art));
        Assert.Equal("Σ(m · a) ÷ Σ m = (80 kg × 0 % + 20 kg × 100 %) ÷ 100 kg = 20 kg Rezyklat ÷ 100 kg = 20 %", weg.Text);
        Assert.Equal([0m, 20m], weg.Zeilen.Select(z => z.RezyklatKg));
    }

    [Fact]
    public void Zuschnitt_erbt_20_Prozent_Mahlgut_aus_Neuware_ist_100_Zukauf_traegt_Eingabe_oder_Kennzeichen()
    {
        Assert.Equal(20m, Rechne(Chargenstufe.Zuschnitt, Rezyklatart.Rezyklat, null, new Elternanteil("26-3", Chargenstufe.Platte, 27.9m, 20m)).AnteilProzent);
        var mahlgut = Rechne(Chargenstufe.Mahlgut, Rezyklatart.Mahlgut, null, new Elternanteil("26-11", Chargenstufe.Platte, 43m, 0m));
        Assert.Equal((100m, "Mahlgut"), (mahlgut.AnteilProzent, mahlgut.Art));
        // Direkt zurückgeführter Anguss: Mahlgut-Artikel in einer anderen Stufe zählt ebenfalls 100 %.
        Assert.Equal(100m, Rechne(Chargenstufe.Mischung, Rezyklatart.Mahlgut, null, new Elternanteil("26-12", Chargenstufe.Pressung, 2m, 0m)).AnteilProzent);
        Assert.Equal(12.5m, Rechne(Chargenstufe.Zukauf, Rezyklatart.Rezyklat, 12.5m).AnteilProzent);
        Assert.Equal((100m, "Kennzeichen"), (Rechne(Chargenstufe.Zukauf, Rezyklatart.Rezyklat, null).AnteilProzent, Rechne(Chargenstufe.Zukauf, Rezyklatart.Rezyklat, null).Art));
        Assert.Equal(0m, Rechne(Chargenstufe.Zukauf, Rezyklatart.Neuware, null).AnteilProzent);
    }

    [Theory]
    [InlineData(Chargenstufe.Zukauf, Rezyklatart.Neuware, 5.0, false, "Neuware (Sorte REIN)")]
    [InlineData(Chargenstufe.Pressung, Rezyklatart.Neuware, null, true, "Neuware (Sorte REIN) und nimmt keine Charge mit Rezyklat an: 50 % aus 26-2.")]
    [InlineData(Chargenstufe.Pressung, Rezyklatart.Rezyklat, 5.0, true, "aus den Eltern-Chargen berechnet")]
    [InlineData(Chargenstufe.Mahlgut, Rezyklatart.Mahlgut, 100.0, false, "Mahlgut zählt immer")]
    [InlineData(Chargenstufe.Zukauf, Rezyklatart.Rezyklat, 100.5, false, "zwischen 0 und 100 %")]
    [InlineData(Chargenstufe.Zukauf, Rezyklatart.Rezyklat, -1.0, false, "zwischen 0 und 100 %")]
    public void Unzulaessige_Anteile_melden_Klartext(Chargenstufe stufe, Rezyklatart artikel, double? eingabe, bool mitEltern, string meldung)
    {
        Elternanteil[] eltern = mitEltern ? [new("26-1", Chargenstufe.Zukauf, 1m, 0m), new("26-2", Chargenstufe.Mahlgut, 1m, 100m)] : [];
        var r = Rezyklatrechnung.Rechne(stufe, artikel, eltern, eingabe is { } e ? (decimal)e : null);
        Assert.False(r.Ok);
        Assert.Contains(meldung, r.Fehler, StringComparison.Ordinal);
    }

    [Fact]
    public void Bezugsmasse_null_oder_Anteil_ausserhalb_ist_ein_Fehler()
    {
        Assert.False(Rezyklatrechnung.Rechne(Chargenstufe.Mischung, Rezyklatart.Rezyklat, [new("x", Chargenstufe.Zukauf, 0m, 0m)], null).Ok);
        Assert.False(Rezyklatrechnung.Rechne(Chargenstufe.Mischung, Rezyklatart.Rezyklat, [new("x", Chargenstufe.Zukauf, 1m, 101m)], null).Ok);
    }

    [Fact]
    public void KeinRezyklat_weist_Zuschnitt_ab_nennt_Mahlgut_und_laesst_reine_Kette_zu()
    {
        var zuschnitt = new Rezyklatknoten("26-6", Chargenstufe.Zuschnitt, Rezyklatart.Rezyklat, 20m, true);
        List<Rezyklatknoten> vorfahren =
        [
            new("26-1", Chargenstufe.Zukauf, Rezyklatart.Neuware, 0m, false),
            new("26-2", Chargenstufe.Mahlgut, Rezyklatart.Mahlgut, 100m, false),
            new("26-3", Chargenstufe.Pressung, Rezyklatart.Rezyklat, 20m, true),
        ];
        var befund = Rezyklatregel.PruefeCharge(OhneRezyklat, zuschnitt, vorfahren);
        Assert.False(befund.Zulaessig);
        Assert.Equal(["26-2"], befund.Ursachen);
        Assert.Equal("Gesperrt für Kunde ohne Rezyklat (kein Rezyklat): Charge 26-6 enthält 20 % Rezyklat aus 26-2.", befund.Begruendung);

        var rein = Rezyklatregel.PruefeCharge(OhneRezyklat, new("26-12", Chargenstufe.Zuschnitt, Rezyklatart.Neuware, 0m, true), [new("26-1", Chargenstufe.Zukauf, Rezyklatart.Neuware, 0m, false)]);
        Assert.True(rein.Zulaessig);
        Assert.Empty(rein.Ursachen);
        Assert.True(Rezyklatregel.PruefeCharge(OhneRezyklat with { Vorgabe = Rezyklatvorgabe.Keine }, zuschnitt, vorfahren).Zulaessig);
        // Kennzeichen genügt: Rezyklat-Sorte mit 0 % (z. B. Anfahrware aus Neuware) ist trotzdem gesperrt.
        var schwarz = Rezyklatregel.PruefeCharge(OhneRezyklat, new("26-20", Chargenstufe.Platte, Rezyklatart.Rezyklat, 0m, true), [new("26-1", Chargenstufe.Zukauf, Rezyklatart.Neuware, 0m, false)]);
        Assert.False(schwarz.Zulaessig);
        Assert.Equal(["26-20"], schwarz.Ursachen);
    }

    [Fact]
    public void Artikelpruefung_nach_Kennzeichen()
    {
        Assert.True(Rezyklatregel.PruefeArtikel(OhneRezyklat, "30000001", Rezyklatart.Neuware).Zulaessig);
        var rc = Rezyklatregel.PruefeArtikel(OhneRezyklat, "30000003", Rezyklatart.Rezyklat);
        Assert.False(rc.Zulaessig);
        Assert.Equal(["30000003"], rc.Ursachen);
        Assert.Contains("Mahlgut", Rezyklatregel.PruefeArtikel(OhneRezyklat, "10000005", Rezyklatart.Mahlgut).Begruendung, StringComparison.Ordinal);
        Assert.True(Rezyklatregel.PruefeArtikel(OhneRezyklat with { Vorgabe = Rezyklatvorgabe.Keine }, "30000003", Rezyklatart.Rezyklat).Zulaessig);
    }

    private static readonly Artikelumrechnung KgBasis = new("KG", []);

    [Fact]
    public void Zuschnitt_aus_Mass_und_Dichte_nicht_gewogen()
    {
        // 500 × 300 × 20 mm × 0,93 g/cm³ ÷ 10⁶ = 2,79 kg/Stk; 10 Stk = 27,9 kg
        var m = Chargenmassen.Rechne(Halbzeugform.Platte, new Masse(20m), 0.93m, KgBasis, new Menge(10m, "STK"), 500m, 300m, null, null);
        Assert.True(m.Ok, m.Fehler);
        Assert.Equal((27.9m, "Berechnet"), (m.Wert.MasseKg, m.Wert.Herkunft));
        Assert.Equal("500 × 300 × 20 mm × 0,93 g/cm³ ÷ 10⁶ = 2,79 kg/Stk; 10 Stk × 2,79 kg = 27,9 kg", m.Wert.Rechenweg);
        var gewogen = Chargenmassen.Rechne(Halbzeugform.Platte, new Masse(20m), 0.93m, KgBasis, new Menge(10m, "STK"), 500m, 300m, null, 28m);
        Assert.Contains("aus Maß und Dichte berechnet (27,9 kg)", gewogen.Fehler, StringComparison.Ordinal);
        // Eigene Dicke an der Charge übersteuert die Artikeldicke: 500 × 300 × 10 × 0,93 ÷ 10⁶ = 1,395 kg
        Assert.Equal(1.395m, Chargenmassen.Rechne(Halbzeugform.Platte, new Masse(20m), 0.93m, KgBasis, new Menge(1m, "STK"), 500m, 300m, 10m, null).Wert.MasseKg);
    }

    [Fact]
    public void Stangenabschnitt_Umrechnung_und_Handeingabe()
    {
        // Ø 40: π/4 · 1600 · 7,85 ÷ 1 000 = 9,8646 kg/m; 120 mm ⇒ 1,18376 kg je Stück, 50 Stk ⇒ 59,188 kg
        var abschnitt = Chargenmassen.Rechne(Halbzeugform.StangeRund, new Masse(40m), 7.85m, KgBasis, new Menge(50m, "STK"), 120m, null, null, null);
        Assert.Equal(59.188m, Math.Round(abschnitt.Wert.MasseKg, 3));
        var umrechnung = new Artikelumrechnung("KG", [new Bruecke("M", 1m, 9.8646m)]);
        var meter = Chargenmassen.Rechne(Halbzeugform.StangeRund, new Masse(40m), 7.85m, umrechnung, new Menge(36m, "M"), null, null, null, null);
        Assert.Equal((355.1256m, "Umrechnung"), (meter.Wert.MasseKg, meter.Wert.Herkunft));
        Assert.Equal("36 m × 9,8646 kg/m = 355,1256 kg (Umrechnung des Artikels)", meter.Wert.Rechenweg);
        Assert.Equal(0.5m, Chargenmassen.Rechne(Halbzeugform.Granulat, new Masse(), 0m, KgBasis, new Menge(500m, "G"), null, null, null, null).Wert.MasseKg);
        var teil = Chargenmassen.Rechne(Halbzeugform.Teil, new Masse(), 0m, new Artikelumrechnung("STK", []), new Menge(5m, "STK"), null, null, null, 3.5m);
        Assert.Equal((3.5m, "Eingegeben"), (teil.Wert.MasseKg, teil.Wert.Herkunft));
        Assert.Contains("Länge und Breite", Chargenmassen.Rechne(Halbzeugform.Teil, new Masse(), 0m, new Artikelumrechnung("STK", []), new Menge(5m, "STK"), null, null, null, null).Fehler, StringComparison.Ordinal);
        Assert.False(Chargenmassen.Rechne(Halbzeugform.Teil, new Masse(), 0m, KgBasis, new Menge(0m, "KG"), null, null, null, null).Ok);
        Assert.False(Chargenmassen.Rechne(Halbzeugform.Platte, new Masse(20m), 0.93m, KgBasis, new Menge(1m, "STK"), -5m, 300m, null, null).Ok);
    }

    [Fact]
    public void Bezugsmasse_Masseeinheit_anteilig_Umrechnung_Eingabe()
    {
        var u = new Artikelumrechnung("KG", [new Bruecke("M", 1m, 9.8646m)]);
        Assert.Equal(1.5m, Chargenmassen.Bezug(new Menge(1500m, "G"), new Menge(2m, "STK"), 141.825m, u, null).Wert);
        Assert.Equal(70.9125m, Chargenmassen.Bezug(new Menge(1m, "STK"), new Menge(2m, "STK"), 141.825m, u, null).Wert);
        Assert.Equal(64.1199m, Chargenmassen.Bezug(new Menge(6.5m, "M"), new Menge(355.1256m, "KG"), 355.1256m, u, null).Wert);
        Assert.Equal(3m, Chargenmassen.Bezug(new Menge(1m, "M2"), new Menge(1m, "STK"), 1m, u, 3m).Wert);
        Assert.False(Chargenmassen.Bezug(new Menge(1m, "M2"), new Menge(1m, "STK"), 1m, u, null).Ok);
        Assert.False(Chargenmassen.Bezug(new Menge(0m, "KG"), new Menge(1m, "KG"), 1m, u, null).Ok);
        Assert.False(Chargenmassen.Bezug(new Menge(1m, "KG"), new Menge(1m, "KG"), 1m, u, 0m).Ok);
    }

    [Fact]
    public void Nummernvorschlag_und_Nummernregel()
    {
        Assert.Equal(9, Chargenregeln.HoechsteLaufnummer(2026, ["26-000001", "26-000009", "25-000100", "26-abc", "26-0000001", "26-00007"]));
        Assert.Equal(0, Chargenregeln.HoechsteLaufnummer(2027, ["26-000009"]));
        Assert.Equal("27-000001", TwErp.Kernel.Nummern.Nummernformat.Formatieren(Chargenregeln.Nummernformat, 2027, 1));
        Assert.Null(Chargenregeln.NummerFehler("26-000001"));
        Assert.NotNull(Chargenregeln.NummerFehler("26 1"));
        Assert.NotNull(Chargenregeln.NummerFehler("26/1"));
        Assert.NotNull(Chargenregeln.NummerFehler(" "));
        Assert.NotNull(Chargenregeln.NummerFehler(new string('9', 21)));
        Assert.Equal(("Zugang", "Mahlgut", "Produktion"), (Chargentexte.Herkunft(Chargenstufe.Zukauf).ToString(), Chargentexte.Herkunft(Chargenstufe.Mahlgut).ToString(), Chargentexte.Herkunft(Chargenstufe.Zuschnitt).ToString()));
        Assert.Equal("Reststück", Chargentexte.Stufe(Chargenstufe.Reststueck));
    }

    [Theory]
    [InlineData("REIN", true)]
    [InlineData("rein", true)]
    [InlineData("PE REIN natur", true)]
    [InlineData("Reinweiß", false)]
    [InlineData("Schwarz", false)]
    [InlineData("Confetti-Bunt", false)]
    [InlineData(null, false)]
    public void Sorte_REIN_ist_Neuware(string? sorte, bool rein)
    {
        Assert.Equal(rein, Artikelregeln.IstRein(sorte));
        var w = new Artikelwerte("A1", "Granulat", Artikelart.Rohstoff, Halbzeugform.Granulat, new Masse(), null, 0.93m, "KG", "KG", null, null, [], Sorte: sorte, Rezyklat: Rezyklatart.Rezyklat);
        Assert.Equal(rein, Artikelregeln.Pruefe(w, _ => false).Fehler.ContainsKey("rezyklat"));
    }
}

/// <summary>Eigenschaften (FsCheck): Rezyklat-Mischung 0–100 %, Massenerhaltung, Mahlgut = 100 %; Genealogie ohne Ringe.</summary>
public class ChargenEigenschaftsTests
{
    /// <summary>Masse 0,001 bis 10 000 kg in Gramm-Schritten, Anteil 0 bis 100 % in 0,01-Schritten.</summary>
    private static readonly Gen<Elternanteil> Eltern =
        from g in Gen.Choose(1, 10_000_000)
        from a in Gen.Choose(0, 10_000)
        from s in Gen.Elements(Enum.GetValues<Chargenstufe>())
        select new Elternanteil($"E{g}", s, g / 1000m, a / 100m);

    private static readonly Gen<Elternanteil[]> Mehrere = Gen.ArrayOf(Eltern).Where(x => x.Length is > 0 and <= 12);

    private static readonly Chargenstufe[] OhneMahlgut = [.. Enum.GetValues<Chargenstufe>().Where(s => s != Chargenstufe.Mahlgut)];

    [Property]
    public Property Anteil_liegt_zwischen_0_und_100_und_zwischen_Minimum_und_Maximum_der_Eltern() =>
        Prop.ForAll(Mehrere.ToArbitrary(), Gen.Elements(OhneMahlgut).ToArbitrary(), (eltern, stufe) =>
        {
            var a = Rezyklatrechnung.Rechne(stufe, Rezyklatart.Rezyklat, eltern, null).Wert.AnteilProzent;
            return a is >= 0m and <= 100m && a >= eltern.Min(e => e.AnteilProzent) && a <= eltern.Max(e => e.AnteilProzent);
        });

    [Property]
    public Property Massenerhaltung_Rezyklat_kg_gleich_Anteil_mal_Summe() =>
        Prop.ForAll(Mehrere.ToArbitrary(), eltern =>
        {
            var w = Rezyklatrechnung.Rechne(Chargenstufe.Mischung, Rezyklatart.Rezyklat, eltern, null).Wert;
            var summe = eltern.Sum(e => e.MasseKg);
            return w.SummeMasseKg == summe
                && w.SummeRezyklatKg == eltern.Sum(e => e.MasseKg * e.AnteilProzent / 100m)
                && Math.Abs(w.AnteilProzent * summe / 100m - w.SummeRezyklatKg) <= 0.000000001m * Math.Max(1m, summe)
                && w.SummeRezyklatKg <= summe;
        });

    [Property]
    public Property Nur_Neuware_Eltern_ergeben_exakt_0_und_Neuware_Artikel_nimmt_sie_an() =>
        Prop.ForAll(Mehrere.ToArbitrary(), eltern =>
        {
            var rein = eltern.Select(e => e with { AnteilProzent = 0m }).ToArray();
            var r = Rezyklatrechnung.Rechne(Chargenstufe.Pressung, Rezyklatart.Neuware, rein, null);
            return r.Ok && r.Wert.AnteilProzent == 0m;
        });

    [Property]
    public Property Mahlgut_ist_immer_100_Prozent() =>
        Prop.ForAll(Gen.ArrayOf(Eltern).Where(x => x.Length <= 12).ToArbitrary(), eltern =>
            Rezyklatrechnung.Rechne(Chargenstufe.Mahlgut, Rezyklatart.Mahlgut, eltern, null).Wert.AnteilProzent == 100m
            && Rezyklatrechnung.Rechne(Chargenstufe.Mischung, Rezyklatart.Mahlgut, eltern, null).Wert.AnteilProzent == 100m);

    [Property]
    public Property Teilung_erhaelt_den_Anteil_und_gleiche_Eltern_ergeben_denselben_Anteil() =>
        Prop.ForAll(Eltern.ToArbitrary(), Gen.Choose(1, 6).ToArbitrary(), (e, n) =>
        {
            var teilung = Rezyklatrechnung.Rechne(Chargenstufe.Zuschnitt, Rezyklatart.Rezyklat, [e], null).Wert.AnteilProzent;
            var gleich = Rezyklatrechnung.Rechne(Chargenstufe.Mischung, Rezyklatart.Rezyklat, [.. Enumerable.Range(0, n).Select(i => e with { Charge = $"{e.Charge}-{i}", MasseKg = e.MasseKg * (i + 1) })], null).Wert.AnteilProzent;
            return teilung == e.AnteilProzent && gleich == e.AnteilProzent;
        });

    /// <summary>Zufälliger azyklischer Graph: Kanten nur von kleinerem zu größerem Index (Eltern vor Kind).</summary>
    private static readonly Gen<(Guid[] Knoten, Chargenkante[] Kanten)> Graph =
        from n in Gen.Choose(2, 12)
        from kanten in Gen.ListOf(from i in Gen.Choose(0, n - 2) from d in Gen.Choose(1, n - 1) select (i, Math.Min(n - 1, i + d))).Where(l => l.Count <= 30)
        let knoten = Enumerable.Range(0, n).Select(i => new Guid(i + 1, 0, 0, new byte[8])).ToArray()
        select (knoten, kanten.Distinct().Select(k => new Chargenkante(knoten[k.Item1], knoten[k.Item2], 1m, "KG", 1m)).ToArray());

    [Property]
    public Property Vorfahren_und_Nachfahren_sind_zueinander_invers_und_keine_Charge_ist_ihr_eigener_Vorfahre() =>
        Prop.ForAll(Graph.ToArbitrary(), g =>
        {
            var vor = g.Knoten.ToDictionary(k => k, k => Genealogie.Rueckwaerts(k, g.Kanten).Chargen);
            var nach = g.Knoten.ToDictionary(k => k, k => Genealogie.Vorwaerts(k, g.Kanten).Chargen);
            return g.Knoten.All(a => !vor[a].Contains(a) && !nach[a].Contains(a)
                && g.Knoten.All(b => nach[a].Contains(b) == vor[b].Contains(a)));
        });

    [Property]
    public Property Ergebnis_unabhaengig_von_der_Einfuegereihenfolge() =>
        Prop.ForAll(Graph.ToArbitrary(), Gen.Choose(0, 1000).ToArbitrary(), (g, saat) =>
        {
            var gemischt = g.Kanten.OrderBy(k => HashCode.Combine(k.Eltern, k.Kind, saat)).ToArray();
            static List<(Guid, int, Guid)> Bild(Genealogieergebnis e) => [.. e.Knoten.Select(k => (k.Charge, k.Ebene, k.Ueber)).Order()];
            return g.Knoten.All(k => Bild(Genealogie.Rueckwaerts(k, g.Kanten)).SequenceEqual(Bild(Genealogie.Rueckwaerts(k, gemischt)))
                && Bild(Genealogie.Vorwaerts(k, g.Kanten)).SequenceEqual(Bild(Genealogie.Vorwaerts(k, gemischt))));
        });

    [Property]
    public Property Ring_wird_erkannt_Vorwaertskanten_bilden_keinen() =>
        Prop.ForAll(Graph.ToArbitrary(), g =>
            g.Knoten.All(a => g.Knoten.All(b =>
                Genealogie.WuerdeRingBilden(b, a, g.Kanten) == (a == b || Genealogie.Vorwaerts(a, g.Kanten).Chargen.Contains(b))))
            && g.Kanten.All(k => !Genealogie.WuerdeRingBilden(k.Eltern, k.Kind, g.Kanten.Where(x => x != k).ToArray()) || Genealogie.Vorwaerts(k.Kind, g.Kanten).Chargen.Contains(k.Eltern) == false));

    [Property]
    public Property KeinRezyklat_zulaessig_genau_ohne_Mahlgut_und_ohne_Zugang_mit_Rezyklat() =>
        Prop.ForAll(Graph.ToArbitrary(), Gen.ArrayOf(Gen.Choose(0, 3)).Where(x => x.Length >= 12).ToArbitrary(), (g, wahl) =>
        {
            // Knoten in Reihenfolge rechnen (Eltern haben kleineren Index): Wurzeln Zukauf 0 %, Zukauf mit Anteil oder Mahlgut.
            var werte = new Dictionary<Guid, Rezyklatknoten>();
            foreach (var (k, i) in g.Knoten.Select((k, i) => (k, i)))
            {
                var eltern = g.Kanten.Where(x => x.Kind == k).Select(x => werte[x.Eltern]).ToList();
                var stufe = wahl[i] == 3 ? Chargenstufe.Mahlgut : eltern.Count == 0 ? Chargenstufe.Zukauf : Chargenstufe.Mischung;
                decimal? eingabe = eltern.Count == 0 && stufe == Chargenstufe.Zukauf ? (wahl[i] == 2 ? 15m : 0m) : null;
                var anteil = Rezyklatrechnung.Rechne(stufe, Rezyklatart.Rezyklat, [.. eltern.Select(e => new Elternanteil(e.Charge, e.Stufe, 1m, e.AnteilProzent))], eingabe).Wert.AnteilProzent;
                var kennzeichen = stufe == Chargenstufe.Mahlgut ? Rezyklatart.Mahlgut : anteil > 0m ? Rezyklatart.Rezyklat : Rezyklatart.Neuware;
                werte[k] = new Rezyklatknoten(k.ToString(), stufe, kennzeichen, anteil, eltern.Count > 0);
            }
            return g.Knoten.All(k =>
            {
                var vorfahren = Genealogie.Rueckwaerts(k, g.Kanten).Chargen.Select(v => werte[v]).ToList();
                var befund = Rezyklatregel.PruefeCharge(new("K", "Kunde", Rezyklatvorgabe.KeinRezyklat), werte[k], vorfahren);
                var erwartet = vorfahren.Append(werte[k]).All(x => x.Stufe != Chargenstufe.Mahlgut && !(x.Stufe == Chargenstufe.Zukauf && x.AnteilProzent > 0m));
                return befund.Zulaessig == erwartet && (befund.Zulaessig || befund.Ursachen.Count > 0);
            });
        });

    [Fact]
    public void Tiefe_50_wird_sauber_gemeldet()
    {
        var knoten = Enumerable.Range(0, 60).Select(i => new Guid(i + 1, 0, 0, new byte[8])).ToArray();
        var kanten = knoten.Zip(knoten.Skip(1), (e, k) => new Chargenkante(e, k, 1m, "KG", 1m)).ToArray();
        var rueck = Genealogie.Rueckwaerts(knoten[^1], kanten);
        Assert.True(rueck.Abgeschnitten);
        Assert.Equal(50, rueck.Knoten.Max(k => k.Ebene));
        Assert.Equal(50, rueck.Knoten.Count);
        Assert.False(Genealogie.Rueckwaerts(knoten[50], kanten).Abgeschnitten);
        Assert.Equal(59, Genealogie.Vorwaerts(knoten[0], kanten, int.MaxValue).Knoten.Count);
        // Ein Ring in den Daten (z. B. von Hand eingespielt) wird nicht endlos verfolgt.
        Chargenkante[] ring = [.. kanten.Take(3), new(knoten[3], knoten[0], 1m, "KG", 1m)];
        Assert.Equal(3, Genealogie.Vorwaerts(knoten[0], ring).Knoten.Count);
        Assert.True(Genealogie.WuerdeRingBilden(knoten[2], knoten[0], kanten));
        Assert.True(Genealogie.WuerdeRingBilden(knoten[0], knoten[0], []));
        Assert.False(Genealogie.WuerdeRingBilden(knoten[0], knoten[2], kanten));
    }
}
