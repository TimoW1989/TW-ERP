using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Regelwerk 2 an einem kleinen, von Hand gerechneten Fall: jeder Betrag, jeder Rechenweg und jede Prüfmeldung,
/// die der Kalkulator liest (Q5: Rechenweg ist Teil des Ergebnisses, Mutationstests sollen ihn treffen).
/// </summary>
public class RechenkernRechenwegTests
{
    private const string E = "\u00a0€";

    private static readonly Zuschlagssaetze Saetze = new(10m, 10m, 10m, 5m, 10m, 2m, 10m);

    /// <summary>
    /// 10 Stk, MEK 2 €; 0010 Fräsen tr 30, te 3, MS 60, LS 30, b 0,5, Energie 6/3, Verbrauch 0,50 €;
    /// 0020 Verzinken je kg (0,5 kg, 2 €/kg, Mindest 15 €, Transport 5 €); 0030 Prüfen pauschal 30 €;
    /// Programmierung 50 € umgelegt, Vorrichtung 100 € auf 40 Stk amortisiert, Werkzeug 200 € separat.
    /// </summary>
    private static Kalkulationsauftrag Teil(int preiseinheit = 1) => new(
        "Testteil", 10, 2m, "  S235 ",
        [
            new Arbeitsgang("0010", "Fräsen", 30m, 3m, 60m, 30m, Bedienanteil: 0.5m, EnergieBetriebEuro: 6m, EnergieBereitschaftEuro: 3m, VerbrauchJeStueckEuro: 0.5m),
            new Arbeitsgang("0020", "Verzinken", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.JeKg, 2m, 15m, 5m)),
            new Arbeitsgang("0030", "Prüfen", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.Pauschal, 30m)),
        ],
        [
            new Einmalkosten(Einmalkostenart.Programmierung, "Programm", 50m, Verrechnung.Umlegen),
            new Einmalkosten(Einmalkostenart.Vorrichtung, "Vorrichtung", 100m, Verrechnung.Amortisation, 40),
            new Einmalkosten(Einmalkostenart.Werkzeug, "Werkzeug", 200m, Verrechnung.Separat, Eigentum: Eigentum.Kunde),
        ],
        Standardschema.Saetze(Saetze), preiseinheit, FertiggewichtKg: 0.5m);

    private static Schemazeile Zeile(Kalkulationsergebnis e, string nr) => e.Schema.Single(z => z.Zeile == nr);

    private static string Meldung(ArgumentException ex) => ex.Message.Split(" (Parameter")[0];

    [Fact]
    public void Kleiner_Fall_stimmt_in_jeder_Zeile_und_jedem_Rechenweg()
    {
        var e = Rechenkern.Berechne(Teil());

        // Material 10 × 2 = 20; MGK 10 % = 2.
        Assert.Equal($"2,00{E} je Stk × 10 Stk (S235)", Zeile(e, "10").Rechenweg);
        Assert.Equal("10 % von Zeile 10", Zeile(e, "20").Rechenweg);
        Assert.Equal("10 + 20", Zeile(e, "30").Rechenweg);
        // Rüsten 30 × (60 + 3 + 30) / 60 = 46,50; Laufen 10 × 3 × (60 + 6 + 30 × 0,5) / 60 = 40,50; Verbrauch 10 × 0,50 = 5.
        Assert.Equal(46.5m, Zeile(e, "40").Exakt);
        Assert.Equal("0010: 30 min / 60 × (60,00 + 3,00 + 30,00) €/h", Zeile(e, "40").Rechenweg);
        Assert.Equal(40.5m, Zeile(e, "41").Exakt);
        Assert.Equal("0010: 10 × 3 min / 60 × (60,00 + 6,00 + 30,00 × 0,5) €/h", Zeile(e, "41").Rechenweg);
        Assert.Equal(5m, Zeile(e, "42").Exakt);
        Assert.Equal($"0010: 10 × 0,50{E}", Zeile(e, "42").Rechenweg);
        // Einmalkosten umgelegt: 50 + 100 × 10 / 40 = 75.
        Assert.Equal(75m, Zeile(e, "50").Exakt);
        Assert.Equal($"Programm: 50,00{E} × 10 Stk / 10 Stk; Vorrichtung: 100,00{E} × 10 Stk / 40 Stk", Zeile(e, "50").Rechenweg);
        // Fremd: max(10 × 0,5 × 2 = 10; 15) + 5 = 20 und pauschal 30.
        Assert.Equal(50m, Zeile(e, "60").Exakt);
        Assert.Equal(
            $"0020 Verzinken: max(10 × 0,5 kg × 2,00{E} = 10,00{E}; 15,00{E}) + 5,00{E} → Mindestpreis; " +
            $"0030 Prüfen: max(pauschal × 30,00{E} = 30,00{E}; 0,00{E}) + 0,00{E}",
            Zeile(e, "60").Rechenweg);
        Assert.Equal(5m, Zeile(e, "70").Exakt);
        // HK 22 + 46,5 + 40,5 + 5 + 75 + 50 + 5 = 244; VwGK 24,40; VtGK 12,20; SK 280,60; Gewinn 28,06.
        Assert.Equal(244m, e.Herstellkosten);
        Assert.Equal(24.4m, e.HerstellkostenJeStueck);
        Assert.Equal(92m, e.Fertigungskosten);
        Assert.Equal("30 + 40 + 41 + 42 + 50 + 60 + 70", Zeile(e, "80").Rechenweg);
        Assert.Null(Zeile(e, "80").Rundungsdifferenz);
        Assert.Equal(280.6m, e.Selbstkosten);
        // Skonto im Hundert: 308,66 / 0,98 − 308,66.
        Assert.Equal($"2 % im Hundert: 308,66{E} / 0,98 − 308,66{E}", Zeile(e, "130").Rechenweg);
        Assert.Equal(Math.Round(308.66m / 0.98m, 12), Math.Round(e.VerkaufspreisExakt, 12));
        Assert.Equal(31.50m, e.PreisJePreiseinheit);
        Assert.Equal(315.00m, e.Positionswert);
        Assert.Null(e.PreiseinheitVorschlag);
        Assert.Equal("STANDARD 1", e.SchemaKennung);
        Assert.Equal(new Mengenangabe(10, 10, 1, 10), e.Mengen);

        var ag = e.Arbeitsgaenge;
        Assert.False(ag[0].Fremd);
        Assert.Equal(6m, ag[0].ZeitJeStueckMin);
        Assert.Equal(92m, ag[0].KostenJeLos);
        Assert.Equal(9.2m, ag[0].KostenJeStueck);
        Assert.Equal(
            "Rüsten 30 min / 60 × (60,00 + 3,00 + 30,00) €/h; Laufen 10 × 3 min / 60 × (60,00 + 6,00 + 30,00 × 0,5) €/h; " +
            $"Verbrauch 10 × 0,50{E}",
            ag[0].Kostenweg);
        Assert.True(ag[1].Fremd);
        Assert.True(ag[1].MindestpreisGreift);
        Assert.Equal(20m, ag[1].KostenJeLos);
        Assert.Equal(2m, ag[1].KostenJeStueck);
        Assert.False(ag[2].MindestpreisGreift);

        var werkzeug = Assert.Single(e.EinmalkostenSeparat);
        Assert.Equal(new EinmalkostenAusweis(Einmalkostenart.Werkzeug, "Werkzeug", Eigentum.Kunde, 200m, 10m, 20m, 220m), werkzeug);
        Assert.Equal(
            [
                "Fremdarbeitsgang 0020 Verzinken: Mindestpreis greift.",
                "Einmalkosten „Vorrichtung“ anteilig umgelegt (10 Stk von 40 Stk); der Rest bleibt Risiko des Hauses.",
            ],
            e.Hinweise);
        Assert.Equal(50m, Assert.Single(Rechenkern.Staffel(Teil(), [10])).Fremdkosten);
    }

    [Fact]
    public void Betrag_je_Preiseinheit_steht_in_jeder_Zeile()
    {
        var e = Rechenkern.Berechne(Teil(10));

        Assert.Equal(20m, Zeile(e, "10").JePreiseinheit);
        Assert.Equal(314.96m, e.PreisJePreiseinheit);
    }

    [Fact]
    public void Ohne_Verbrauch_und_Materialhinweis_entfallen_die_Textteile()
    {
        var a = Teil() with
        {
            MaterialHinweis = "   ",
            Arbeitsgaenge = [new Arbeitsgang("0010", "Fräsen", 30m, 3m, 60m, 30m)],
            Einmalkosten = [],
        };

        var e = Rechenkern.Berechne(a);

        Assert.Equal($"2,00{E} je Stk × 10 Stk", Zeile(e, "10").Rechenweg);
        Assert.Null(Zeile(e, "42").Rechenweg);
        Assert.Null(Zeile(e, "50").Rechenweg);
        Assert.Equal("Rüsten 30 min / 60 × (60,00 + 0,00 + 30,00) €/h; Laufen 10 × 3 min / 60 × (60,00 + 0,00 + 30,00 × 1) €/h", e.Arbeitsgaenge[0].Kostenweg);
    }

    [Fact]
    public void Mehrere_Lose_rechnen_Ruesten_Fremd_und_Einmalkosten_je_Los()
    {
        var a = Teil() with
        {
            Einmalkosten = [new Einmalkosten(Einmalkostenart.Sonstiges, "Prüfplan", 10m, Verrechnung.Umlegen, JeLos: true)],
            Arbeitsgaenge =
            [
                new Arbeitsgang("0010", "Fräsen", 30m, 3m, 60m, 30m),
                new Arbeitsgang("0020", "Härten", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.JeStueck, 1m, 50m)),
            ],
        };

        // 10 Stk in Losen zu 4: 4 + 4 + 2.
        var e = Rechenkern.Berechne(a, 10, 4);

        Assert.Equal(new Mengenangabe(10, 4, 3, 10), e.Mengen);
        Assert.StartsWith("0010: 3 × 30 min / 60", Zeile(e, "40").Rechenweg, StringComparison.Ordinal);
        Assert.Equal(3m * 30m * 90m / 60m, Zeile(e, "40").Exakt);
        Assert.Equal($"Prüfplan: 10,00{E} × 3 Lose × 10 Stk / 10 Stk", Zeile(e, "50").Rechenweg);
        Assert.Equal(30m, Zeile(e, "50").Exakt);
        // Jedes Los unter dem Mindestpreis: 3 × 50.
        Assert.Equal(150m, e.Arbeitsgaenge[1].Fremdkosten);
        Assert.True(e.Arbeitsgaenge[1].MindestpreisGreift);
        Assert.Equal(
            $"max(4 Stk × 1,00{E} = 4,00{E}; 50,00{E}) + 0,00{E} → Mindestpreis | max(4 Stk × 1,00{E} = 4,00{E}; 50,00{E}) + 0,00{E} → Mindestpreis | " +
            $"max(2 Stk × 1,00{E} = 2,00{E}; 50,00{E}) + 0,00{E} → Mindestpreis",
            e.Arbeitsgaenge[1].Kostenweg);

        var einLos = Rechenkern.Berechne(a);
        Assert.Equal($"Prüfplan: 10,00{E} × 1 Los × 10 Stk / 10 Stk", Zeile(einLos, "50").Rechenweg);
        Assert.Equal(10m, Zeile(einLos, "50").Exakt);
    }

    [Fact]
    public void Mindestpreis_genau_erreicht_greift_nicht()
    {
        var a = Teil() with { Arbeitsgaenge = [new Arbeitsgang("0020", "Verzinken", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.JeKg, 3m, 15m))] };

        var e = Rechenkern.Berechne(a);

        Assert.False(e.Arbeitsgaenge[0].MindestpreisGreift);
        Assert.Equal(15m, e.Arbeitsgaenge[0].Fremdkosten);
        Assert.DoesNotContain(e.Hinweise, h => h.Contains("Mindestpreis", StringComparison.Ordinal));
    }

    [Fact]
    public void Fremd_je_m2_zeigt_die_Flaeche_im_Rechenweg()
    {
        var a = Teil() with
        {
            OberflaecheM2 = 0.25m,
            Arbeitsgaenge = [new Arbeitsgang("0040", "Pulvern", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.JeM2, 8m))],
        };

        var e = Rechenkern.Berechne(a);

        Assert.Equal($"max(10 × 0,25 m² × 8,00{E} = 20,00{E}; 0,00{E}) + 0,00{E}", e.Arbeitsgaenge[0].Kostenweg);
    }

    [Fact]
    public void Amortisationsmenge_gleich_der_Menge_legt_voll_um()
    {
        var a = Teil() with { Einmalkosten = [new Einmalkosten(Einmalkostenart.Vorrichtung, "Vorrichtung", 100m, Verrechnung.Amortisation, 10)] };

        var e = Rechenkern.Berechne(a);

        Assert.Equal(100m, Zeile(e, "50").Exakt);
        Assert.Equal($"Vorrichtung: 100,00{E} (Amortisationsmenge erreicht)", Zeile(e, "50").Rechenweg);
        Assert.Contains("Einmalkosten „Vorrichtung“: Amortisationsmenge nicht größer als die Menge, voll umgelegt.", e.Hinweise);
    }

    [Theory]
    [InlineData(0.5, 100, "Preis unter 1,00\u00a0€ je Stück: Preiseinheit 100 Stk vorgeschlagen.")]
    [InlineData(0.01, 1000, "Preis unter 0,10\u00a0€ je Stück: Preiseinheit 1.000 Stk vorgeschlagen.")]
    public void Kleinteil_bekommt_einen_Hinweis_zur_Preiseinheit(double mek, int vorschlag, string hinweis)
    {
        var a = Teil() with { MaterialeinzelkostenJeStueck = (decimal)mek, Arbeitsgaenge = [], Einmalkosten = [], Losgroesse = 10_000 };

        var e = Rechenkern.Berechne(a);

        Assert.Equal(vorschlag, e.PreiseinheitVorschlag);
        Assert.Contains(hinweis, e.Hinweise);
    }

    [Theory]
    [InlineData(0.0999, 1000)]
    [InlineData(0.10, 100)]
    [InlineData(0.9999, 100)]
    [InlineData(1.00, 1)]
    public void Vorschlag_der_Preiseinheit_an_den_Grenzen(double preis, int erwartet) =>
        Assert.Equal(erwartet, Rechenkern.PreiseinheitVorschlag((decimal)preis));

    [Fact]
    public void Fertigungsmenge_laeuft_nicht_still_ueber() =>
        Assert.Throws<OverflowException>(() => Rechenkern.Fertigungsmenge(int.MaxValue, 1, 0m));

    [Fact]
    public void Ohne_Auftrag_oder_Mengen_gibt_es_eine_klare_Ausnahme()
    {
        Assert.Throws<ArgumentNullException>(() => Rechenkern.Berechne(null!, 10, 10));
        Assert.Throws<ArgumentNullException>(() => Rechenkern.Staffel(Teil(), null!));
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(10, 11)]
    public void Fertigungslos_ausserhalb_eins_bis_Menge_wird_abgelehnt(int menge, int los)
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => Rechenkern.Berechne(Teil(), menge, los));

        Assert.Equal("Das Fertigungslos muss größer 0 und höchstens die Menge sein.", Meldung(ex));
    }

    [Fact]
    public void Zu_grosse_Menge_nennt_die_Grenze()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => Rechenkern.Berechne(Teil(), 10_000_001, 1));

        Assert.Equal("Losgröße darf höchstens 10.000.000 Stück sein.", Meldung(ex));
    }

    public static TheoryData<string> FehlendeListen => ["Arbeitsgaenge", "Einmalkosten", "Saetze"];

    [Theory]
    [MemberData(nameof(FehlendeListen))]
    public void Fehlende_Listen_werden_abgelehnt(string feld)
    {
        var a = feld switch
        {
            "Arbeitsgaenge" => Teil() with { Arbeitsgaenge = null! },
            "Einmalkosten" => Teil() with { Einmalkosten = null! },
            _ => Teil() with { Saetze = null! },
        };

        var ex = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(a));

        Assert.Equal("Arbeitsgänge, Einmalkosten und Sätze müssen angegeben sein (Listen dürfen leer sein).", Meldung(ex));
    }

    public static TheoryData<string, string> Negative => new()
    {
        { "Fertiggewicht", "Fertiggewicht darf nicht negativ sein." },
        { "Oberflaeche", "Oberfläche darf nicht negativ sein." },
        { "Einstellteile", "Einstellteile müssen zwischen 0 und 1.000.000 liegen." },
        { "EinstellteileZuViel", "Einstellteile müssen zwischen 0 und 1.000.000 liegen." },
        { "Lohnsatz", "Arbeitsgang 0010: Lohnsatz darf nicht negativ sein." },
        { "Ruestlohnsatz", "Arbeitsgang 0010: Rüstlohnsatz darf nicht negativ sein." },
        { "EnergieBetrieb", "Arbeitsgang 0010: Energie Betrieb darf nicht negativ sein." },
        { "EnergieBereitschaft", "Arbeitsgang 0010: Energie Bereitschaft darf nicht negativ sein." },
        { "Verbrauch", "Arbeitsgang 0010: Verbrauchsmaterial darf nicht negativ sein." },
        { "Bedienanteil", "Arbeitsgang 0010: Bedienanteil darf nicht negativ sein." },
        { "Mindestpreis", "Arbeitsgang 0020: Mindestpreis darf nicht negativ sein." },
        { "Transport", "Arbeitsgang 0020: Transport darf nicht negativ sein." },
        { "Lieferzeit", "Arbeitsgang 0020: Die Lieferzeit darf nicht negativ sein." },
        { "OhneGewicht", "Arbeitsgang 0020: Abrechnung je kg braucht das Fertiggewicht je Stück." },
        { "OhneFlaeche", "Arbeitsgang 0020: Abrechnung je m² braucht die Oberfläche je Stück." },
        { "Einmalkosten", "Einmalkosten „Programm“ darf nicht negativ sein." },
        { "Amortisation", "Einmalkosten „Vorrichtung“: Amortisation braucht eine Amortisationsmenge größer 0." },
        { "MGK", "Zeile 20 Materialgemeinkosten: Satz darf nicht negativ sein." },
        { "MGKZuGross", "Zeile 20 Materialgemeinkosten: Satz ist zu groß (höchstens 1.000)." },
        { "Fremdzuschlag", "Zeile 70 Fremdleistungszuschlag: Satz darf nicht negativ sein." },
        { "VwGK", "Zeile 90 Verwaltungsgemeinkosten: Satz darf nicht negativ sein." },
        { "VtGK", "Zeile 100 Vertriebsgemeinkosten: Satz darf nicht negativ sein." },
        { "Gewinn", "Zeile 120 Gewinn: Satz darf nicht negativ sein." },
        { "EkZuschlag", "Zeile 150 Einmalkosten separat: Satz darf nicht negativ sein." },
    };

    [Theory]
    [MemberData(nameof(Negative))]
    public void Ungueltige_Werte_nennen_Feld_und_Arbeitsgang(string fall, string meldung)
    {
        var t = Teil();
        var eigen = t.Arbeitsgaenge[0];
        Kalkulationsauftrag MitEigen(Arbeitsgang ag) => t with { Arbeitsgaenge = [ag, .. t.Arbeitsgaenge.Skip(1)] };
        Kalkulationsauftrag MitFremd(Fremdbezug f) => t with { Arbeitsgaenge = [eigen, t.Arbeitsgaenge[1] with { Fremd = f }, t.Arbeitsgaenge[2]] };
        var f0 = t.Arbeitsgaenge[1].Fremd!;
        var a = fall switch
        {
            "Fertiggewicht" => t with { FertiggewichtKg = -0.1m },
            "Oberflaeche" => t with { OberflaecheM2 = -0.1m },
            "Einstellteile" => t with { Einstellteile = -1 },
            "EinstellteileZuViel" => t with { Einstellteile = 1_000_001 },
            "Lohnsatz" => MitEigen(eigen with { LohnsatzEuro = -1m }),
            "Ruestlohnsatz" => MitEigen(eigen with { RuestlohnsatzEuro = -1m }),
            "EnergieBetrieb" => MitEigen(eigen with { EnergieBetriebEuro = -1m }),
            "EnergieBereitschaft" => MitEigen(eigen with { EnergieBereitschaftEuro = -1m }),
            "Verbrauch" => MitEigen(eigen with { VerbrauchJeStueckEuro = -1m }),
            "Bedienanteil" => MitEigen(eigen with { Bedienanteil = -0.5m }),
            "Mindestpreis" => MitFremd(f0 with { MindestpreisEuro = -1m }),
            "Transport" => MitFremd(f0 with { TransportEuro = -1m }),
            "Lieferzeit" => MitFremd(f0 with { LieferzeitAt = -1 }),
            "OhneGewicht" => t with { FertiggewichtKg = 0m },
            "OhneFlaeche" => MitFremd(f0 with { Basis = Abrechnungsbasis.JeM2 }) with { OberflaecheM2 = 0m },
            "Einmalkosten" => t with { Einmalkosten = [t.Einmalkosten[0] with { BetragEuro = -1m }] },
            "Amortisation" => t with { Einmalkosten = [t.Einmalkosten[1] with { Amortisationsmenge = 0 }] },
            "MGK" => t with { Saetze = Standardschema.Saetze(Saetze with { MaterialgemeinkostenProzent = -1m }) },
            "MGKZuGross" => t with { Saetze = Standardschema.Saetze(Saetze with { MaterialgemeinkostenProzent = 1_000.01m }) },
            "Fremdzuschlag" => t with { Saetze = Standardschema.Saetze(Saetze with { FremdleistungszuschlagProzent = -1m }) },
            "VwGK" => t with { Saetze = Standardschema.Saetze(Saetze with { VerwaltungsgemeinkostenProzent = -1m }) },
            "VtGK" => t with { Saetze = Standardschema.Saetze(Saetze with { VertriebsgemeinkostenProzent = -1m }) },
            "Gewinn" => t with { Saetze = Standardschema.Saetze(Saetze with { GewinnProzent = -1m }) },
            _ => t with { Saetze = Standardschema.Saetze(Saetze with { EinmalkostenSeparatProzent = -1m }) },
        };

        var ex = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(a));

        Assert.Equal(meldung, Meldung(ex));
    }

    [Fact]
    public void Grenzwerte_selbst_sind_erlaubt()
    {
        var t = Teil();
        var a = t with
        {
            Einstellteile = 1_000_000,
            Arbeitsgaenge =
            [
                t.Arbeitsgaenge[0],
                // Eigene Zeiten eines Fremdarbeitsgangs zählen nicht und werden nicht geprüft; Lieferzeit 0 ist erlaubt.
                t.Arbeitsgaenge[1] with { RuestzeitMin = -1m, Fremd = t.Arbeitsgaenge[1].Fremd! with { LieferzeitAt = 0 } },
            ],
        };

        var e = Rechenkern.Berechne(a);

        Assert.Equal(1_000_010, e.Mengen.Fertigungsmenge);
    }
}
