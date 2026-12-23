using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Fremdleistungen;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Preise für Fremdleistungen (KA12): je Abrechnungsart von Hand gerechnet, an Mindestpreis und Staffelgrenzen, dazu Auswahl mit Begründung, Erkennung der
/// Oberfläche und Eigenschaften gegen den Rechenkern. Teil der Handrechnungen: 0,5 kg und 0,02 m² je Stück.
/// </summary>
public class FremdleistungTests
{
    private static readonly DateOnly Heute = new(2026, 12, 23);
    private static readonly HashSet<string> Keine = [];

    private static Fremdpreis P(Abrechnungsbasis basis, decimal mindest, decimal transport, Preisstufe[] staffel, string? lieferant = "A", int? lieferzeit = 5, DateOnly? stand = null, DateOnly? ab = null, DateOnly? bis = null, string? nummer = null) =>
        new(Guid.NewGuid(), lieferant, nummer, basis, staffel, mindest, transport, lieferzeit, stand ?? Heute, ab, bis);

    private static Fremdpreis JeKg() => P(Abrechnungsbasis.JeKg, 85m, 25m, [new(0m, 0.95m), new(100m, 0.80m), new(500m, 0.65m)]);
    private static Fremdpreis JeStueck() => P(Abrechnungsbasis.JeStueck, 60m, 35m, [new(0m, 0.40m), new(500m, 0.28m)]);
    private static Fremdpreis JeM2() => P(Abrechnungsbasis.JeM2, 90m, 20m, [new(0m, 38m), new(10m, 32m)]);
    private static Fremdpreis Pauschal() => P(Abrechnungsbasis.Pauschal, 0m, 12m, [new(0m, 190m)]);

    private static Fremdbedarf Teil(int menge) => new(menge, FertiggewichtKg: 0.5m, OberflaecheM2: 0.02m);

    private static Kalkulationsauftrag Auftrag(Fremdpreis p, Fremdbedarf b) => new("Teil", b.Losgroesse, 0m, null,
        [new("0010", "Fremd", 0m, 0m, 0m, Fremd: new Fremdbezug(p.Basis, p.Staffel[0].PreisEuro, p.MindestpreisEuro, p.TransportEuro, Staffel: p.Staffel))], [], [],
        FertiggewichtKg: b.FertiggewichtKg, OberflaecheM2: b.OberflaecheM2, Einstellteile: b.Einstellteile, AusschussProzent: b.AusschussProzent);

    // ---------- Handrechnungen je Abrechnungsart ----------

    [Theory]
    [InlineData(100, 0.95, 110.00, true)]     // 50 kg × 0,95 = 47,50 < 85 → 85 + 25
    [InlineData(178, 0.95, 110.00, true)]     // 89 kg × 0,95 = 84,55 < 85
    [InlineData(179, 0.95, 110.025, false)]   // 89,5 kg × 0,95 = 85,025 ≥ 85
    [InlineData(199, 0.95, 119.525, false)]   // 99,5 kg × 0,95 = 94,525; noch erste Stufe
    [InlineData(200, 0.80, 110.00, true)]     // genau 100 kg: 80,00 < 85, der Mindestpreis greift wieder
    [InlineData(999, 0.80, 424.60, false)]    // 499,5 kg × 0,80 = 399,60
    [InlineData(1000, 0.65, 350.00, false)]   // genau 500 kg × 0,65 = 325
    public void Je_kg_mit_Mindestpreis_und_Staffelgrenzen(int menge, double preis, double kosten, bool mindest) => Pruefe(JeKg(), Teil(menge), preis, kosten, mindest);

    [Theory]
    [InlineData(149, 0.40, 95.00, true)]      // 59,60 < 60 → 60 + 35
    [InlineData(150, 0.40, 95.00, false)]     // genau 60,00: der Mindestpreis greift nicht mehr
    [InlineData(499, 0.40, 234.60, false)]    // 199,60 + 35
    [InlineData(500, 0.28, 175.00, false)]    // 140,00 + 35
    public void Je_Stueck_mit_Mindestpreis_und_Staffelgrenzen(int menge, double preis, double kosten, bool mindest) => Pruefe(JeStueck(), Teil(menge), preis, kosten, mindest);

    [Theory]
    [InlineData(100, 38, 110.00, true)]       // 2 m² × 38 = 76 < 90 → 90 + 20
    [InlineData(499, 38, 399.24, false)]      // 9,98 m² × 38 = 379,24
    [InlineData(500, 32, 340.00, false)]      // genau 10 m² × 32 = 320
    public void Je_m2_mit_Mindestpreis_und_Staffelgrenzen(int menge, double preis, double kosten, bool mindest) => Pruefe(JeM2(), Teil(menge), preis, kosten, mindest);

    [Theory]
    [InlineData(1)]
    [InlineData(5000)]
    public void Pauschal_haengt_nicht_an_der_Menge(int menge) => Pruefe(Pauschal(), Teil(menge), 190, 202, false);

    [Fact]
    public void Die_Mehrmenge_zaehlt_mit()
    {
        // 196 Stk + 2 Einstellteile + ⌈1 % von 196⌉ = 2 → 200 Stk = 100 kg: zweite Stufe, 80 € < 85 € → 110 €.
        Pruefe(JeKg(), new Fremdbedarf(196, 2, 1m, 0.5m), 0.80, 110, true);
        // Ohne Mehrmenge 98 kg × 0,95 = 93,10 → 118,10 €.
        Pruefe(JeKg(), new Fremdbedarf(196, 0, 0m, 0.5m), 0.95, 118.10, false);
    }

    /// <summary>Auswahl in KA12 und Rechenkern kommen auf denselben, von Hand gerechneten Betrag.</summary>
    private static void Pruefe(Fremdpreis p, Fremdbedarf b, double preis, double kosten, bool mindest)
    {
        var a = Fremdpreiswahl.Rechne(p, b, Heute, Keine);
        Assert.Equal(((decimal)preis, (decimal)kosten, mindest), (a.PreisEuro!.Value, a.KostenJeLos!.Value, a.MindestpreisGreift));
        var k = Assert.Single(Kalkulationsrechnung.Berechne(Auftrag(p, b)).Arbeitsgaenge);
        Assert.Equal(((decimal)preis, (decimal)kosten, mindest), (k.PreisEuro!.Value, k.Fremdkosten, k.MindestpreisGreift));
    }

    [Fact]
    public void Staffelpreise_je_Menge_bis_zum_Verkaufspreis()
    {
        // STANDARD 1 nur mit der Fremdleistung: × 1,10 (Zuschlag) × 1,15 (VwGK 9 % + VtGK 6 %) × 1,12 (Gewinn) / 0,98 (Skonto).
        // 200 Stk: 110,00 → 121,00 → 139,15 → 155,848 → 159,02857; / 200 = 0,79514 → 0,80 €
        // 1000 Stk: 350,00 → 385,00 → 442,75 → 495,88 → 506,00; / 1000 = 0,506 → 0,51 €
        var staffel = Kalkulationsrechnung.Staffel(Auftrag(JeKg(), Teil(200)), [1000, 200]);
        Assert.Equal([(200, 110.00m, 0.80m), (1000, 350.00m, 0.51m)], staffel.Select(s => (s.Losgroesse, s.Fremdkosten, s.PreisJePreiseinheit)));
        Assert.Equal(506.00m, Math.Round(staffel[1].VerkaufspreisExakt, 10));
    }

    [Fact]
    public void Referenzpreise_bleiben()
    {
        Assert.Equal(25.03m, Kalkulationsrechnung.Berechne(Beispielkalkulation.Konsole()).PreisJePreiseinheit);
        Assert.Equal(217.27m, Kalkulationsrechnung.Berechne(Beispielkalkulation.Distanzbuchse()).PreisJePreiseinheit);
        Assert.Equal(202.35m, Kalkulationsrechnung.Berechne(Beispielkalkulation.Konsole(1)).PreisJePreiseinheit);
        Assert.Equal(29.62m, Kalkulationsrechnung.Berechne(Beispielkalkulation.Konsole(), Beispielkalkulation.FgkProvision()).PreisJePreiseinheit);
        foreach (var a in new[] { Beispielkalkulation.Konsole(), Beispielkalkulation.Distanzbuchse(), Beispielkalkulation.Welle() })
        {
            Assert.Equal(Rechenkern.Staffel(a, a.Staffelmengen!), Kalkulationsrechnung.Staffel(a, a.Staffelmengen!));
        }
    }

    // ---------- Auswahl und Begründung ----------

    [Fact]
    public void Guenstigster_gueltiger_Preis_mit_Begruendung()
    {
        // 100 Stk: je kg 110,00 €, je Stück 95,00 €; der abgelaufene wäre mit 30 € billiger, der gesperrte mit 40 €.
        var zink = JeKg() with { Lieferant = "Demo Verzinkerei" };
        var galvanik = JeStueck() with { Lieferant = "Demo Galvanik Nord" };
        var alt = P(Abrechnungsbasis.Pauschal, 0m, 0m, [new(0m, 30m)], "Alt", bis: Heute.AddDays(-1));
        var zu = P(Abrechnungsbasis.Pauschal, 0m, 0m, [new(0m, 40m)], "Zu", nummer: "100009");
        var v = Fremdpreiswahl.Waehle([zink, alt, galvanik, zu], Teil(100), Heute, new HashSet<string> { "100009" });
        Assert.Equal(galvanik.Id, v.Bestes!.Preis.Id);
        Assert.Equal([galvanik.Id, zink.Id], v.Angebote.Take(2).Select(a => a.Preis.Id));
        Assert.Equal("Günstigster von 2 gültigen Preisen: Demo Galvanik Nord, 95,00\u00a0€ je Los bei 100 Stk, Mindestpreis greift; nächster Demo Verzinkerei mit 110,00\u00a0€. Nicht berücksichtigt: 1 abgelaufen, 1 beim gesperrten Lieferanten.", v.Begruendung);
    }

    [Fact]
    public void Gueltigkeit_gilt_am_ersten_und_letzten_Tag()
    {
        var p = P(Abrechnungsbasis.Pauschal, 0m, 0m, [new(0m, 30m)], ab: Heute, bis: Heute);
        Assert.Null(Fremdpreiswahl.Rechne(p, Teil(1), Heute, Keine).Ausschluss);
        Assert.Equal(Ausschluss.NochNichtGueltig, Fremdpreiswahl.Rechne(p, Teil(1), Heute.AddDays(-1), Keine).Ausschluss);
        Assert.Equal(Ausschluss.Abgelaufen, Fremdpreiswahl.Rechne(p, Teil(1), Heute.AddDays(1), Keine).Ausschluss);
    }

    [Fact]
    public void Ohne_Gewicht_oder_Oberflaeche_ist_der_Preis_nicht_vergleichbar()
    {
        var v = Fremdpreiswahl.Waehle([JeKg(), JeM2()], new Fremdbedarf(10), Heute, Keine);
        Assert.Null(v.Bestes);
        Assert.Equal("Kein gültiger Preis. Nicht berücksichtigt: 1 je kg ohne Fertiggewicht, 1 je m² ohne Oberfläche.", v.Begruendung);
        Assert.Equal("Zu dieser Fremdleistung ist kein Preis gepflegt.", Fremdpreiswahl.Waehle([], Teil(1), Heute, Keine).Begruendung);
    }

    [Fact]
    public void Bei_gleichen_Kosten_entscheidet_erst_die_Lieferzeit_dann_der_Stand()
    {
        Fremdpreis Gleich(string name, int? tage, DateOnly stand) => P(Abrechnungsbasis.Pauschal, 0m, 0m, [new(0m, 30m)], name, tage, stand);
        var v = Fremdpreiswahl.Waehle([Gleich("ohne Angabe", null, Heute), Gleich("alt", 4, Heute.AddDays(-9)), Gleich("neu", 4, Heute), Gleich("langsam", 6, Heute)], Teil(1), Heute, Keine);
        Assert.Equal(["neu", "alt", "langsam", "ohne Angabe"], v.Angebote.Select(a => a.Preis.Lieferant));
        Assert.Contains("jüngerer Preisstand", v.Begruendung, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new double[0], "Der Preis fehlt.")]
    [InlineData(new[] { 10.0 }, "Die erste Stufe beginnt bei 0.")]
    [InlineData(new[] { 0.0, 100, 100 }, "Die Staffelmengen müssen ansteigen (100).")]
    public void Falsche_Staffeln(double[] ab, string meldung) => Assert.Equal(meldung, Fremdstaffel.Pruefe(Abrechnungsbasis.JeKg, [.. ab.Select(a => new Preisstufe((decimal)a, 1m))]));

    [Fact]
    public void Pauschal_hat_keine_Staffel_und_negativ_geht_nicht()
    {
        Assert.Equal("Ein Pauschalpreis hat keine Staffel.", Fremdstaffel.Pruefe(Abrechnungsbasis.Pauschal, [new(0m, 1m), new(5m, 1m)]));
        Assert.NotNull(Fremdstaffel.Pruefe(Abrechnungsbasis.JeKg, [new(0m, -1m)]));
        Assert.Throws<ArgumentException>(() => Kalkulationsrechnung.Berechne(Auftrag(JeKg() with { Staffel = [new(5m, 1m)] }, Teil(10))));
    }

    // ---------- Oberfläche laut Zeichnung ----------

    private static readonly Erkennungsart[] Arten =
    [
        new("VERZINKEN", ["verzink", "galvanisch verzinkt", "zinc plated"]), new("ELOXIEREN", ["elox", "anodiz"]), new("BRUENIEREN", ["brünier", "black oxide"]),
        new("PHOSPHATIEREN", ["phosphat"]), new("PULVERBESCHICHTEN", ["pulverbeschicht", "powder coat"]), new("HAERTEN", ["gehärtet"]),
    ];

    [Theory]
    [InlineData("brüniert", "BRUENIEREN")]
    [InlineData("BRUENIERT", "BRUENIEREN")]
    [InlineData("eloxiert E6/EV1", "ELOXIEREN")]
    [InlineData("phosphatiert", "PHOSPHATIEREN")]
    [InlineData("powder coated RAL 7016", "PULVERBESCHICHTEN")]
    [InlineData("Oberfläche: galvanisch verzinkt 8 µm, blau", "VERZINKEN")]
    [InlineData("gehärtet 58 HRC", "HAERTEN")]
    [InlineData("nicht verzinkt", null)]
    [InlineData("unverzinkt", null)]
    [InlineData("blank, geölt", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Oberflaeche_erkennen(string? text, string? art) => Assert.Equal(art, Oberflaechenerkennung.Finde(text, Arten)?.Kennung);

    // ---------- Eigenschaften ----------

    private static Gen<decimal> Cent(int bis) => Gen.Choose(0, bis).Select(c => c / 100m);

    private static readonly Gen<Fremdpreis> PreisGen =
        from basis in Gen.Elements(Enum.GetValues<Abrechnungsbasis>())
        from stufen in basis == Abrechnungsbasis.Pauschal ? Gen.Constant(1) : Gen.Choose(1, 5)
        from schritte in Gen.Choose(1, 50_000).ArrayOf(stufen)
        from preise in Cent(5_000).ArrayOf(stufen)
        from mindest in Cent(30_000)
        from transport in Cent(10_000)
        select P(basis, mindest, transport, [.. preise.Select((p, i) => new Preisstufe(schritte.Take(i).Sum() / 100m, p))]);

    private static readonly Gen<Fremdbedarf> BedarfGen =
        from m in Gen.Choose(1, 20_000)
        from e in Gen.Choose(0, 5)
        from a in Gen.Elements(0m, 0.5m, 2m, 10m)
        from kg in Gen.Choose(1, 50_000)
        from m2 in Gen.Choose(1, 10_000)
        select new Fremdbedarf(m, e, a, kg / 1000m, m2 / 10_000m);

    [Property(MaxTest = 500)]
    public Property Auswahl_und_Rechenkern_rechnen_dasselbe() =>
        Prop.ForAll((from p in PreisGen from b in BedarfGen select (p, b)).ToArbitrary(), t =>
        {
            var a = Fremdpreiswahl.Rechne(t.p, t.b, Heute, Keine);
            var k = Kalkulationsrechnung.Berechne(Auftrag(t.p, t.b)).Arbeitsgaenge[0];
            return a.KostenJeLos == k.Fremdkosten && a.PreisEuro == k.PreisEuro && a.MindestpreisGreift == k.MindestpreisGreift
                && k.Fremdkosten >= t.p.MindestpreisEuro + t.p.TransportEuro;
        });

    [Property(MaxTest = 300)]
    public Property Der_Vorschlag_ist_nie_teurer_als_ein_anderer_gueltiger_Preis() =>
        Prop.ForAll((from ps in Gen.Choose(1, 6).SelectMany(n => PreisGen.ArrayOf(n)) from b in BedarfGen select (ps, b)).ToArbitrary(), t =>
        {
            var v = Fremdpreiswahl.Waehle(t.ps, t.b, Heute, Keine);
            var kosten = t.ps.Select(p => Fremdpreiswahl.Rechne(p, t.b, Heute, Keine).KostenJeLos!.Value).ToList();
            return v.Angebote.Count == t.ps.Length && v.Bestes!.KostenJeLos == kosten.Min() && v.Angebote.Select(a => a.KostenJeLos!.Value).SequenceEqual(kosten.Order());
        });

    [Property(MaxTest = 300)]
    public Property Die_Stufe_ist_die_hoechste_erreichte() =>
        Prop.ForAll((from p in PreisGen from c in Gen.Choose(0, 20_000_000) select (p, menge: c / 100m)).ToArbitrary(), t =>
        {
            var s = Fremdstaffel.Stufe(t.p.Staffel, t.menge);
            return s.AbMenge <= t.menge && t.p.Staffel.All(x => x.AbMenge <= s.AbMenge || x.AbMenge > t.menge);
        });

    [Property(MaxTest = 300)]
    public Property Ohne_Staffel_aendert_sich_nichts_am_Rechenkern() =>
        Prop.ForAll(RechenkernEigenschaftsTests.AuftragGen().ToArbitrary(), a =>
        {
            var (kern, neu) = (Rechenkern.Berechne(a), Kalkulationsrechnung.Berechne(a));
            return ReferenceEquals(Fremdstaffel.Anwenden(a, a.Losgroesse), a) && kern.VerkaufspreisExakt == neu.VerkaufspreisExakt && kern.Schema.SequenceEqual(neu.Schema)
                && Kalkulationsrechnung.Staffel(a, [a.Losgroesse, 7]).SequenceEqual(Rechenkern.Staffel(a, [a.Losgroesse, 7]));
        });
}
