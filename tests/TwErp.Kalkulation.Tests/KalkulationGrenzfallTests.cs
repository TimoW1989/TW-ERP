using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Grenzfälle aus Sicht des Kalkulators: beigestelltes Material, reine Rüstarbeitsgänge, Zuschläge 0 %, Fremdleistung je
/// kg/m²/pauschal mit und ohne Mindestpreis, Bedienanteil, mehrere Lose, Einmalkosten, sehr große Mengen, Preiseinheit.
/// </summary>
public class KalkulationGrenzfallTests
{
    private static readonly Zuschlagssaetze OhneZuschlaege = new(0m, 0m, 0m, 0m, 0m, 0m);

    /// <summary>Teil ohne Material, Arbeitsgänge und Einmalkosten.</summary>
    private static Kalkulationsauftrag Leer(int losgroesse = 1) => new("Teil", losgroesse, 0m, null, [], [], Standardschema.Saetze(OhneZuschlaege));

    private static Arbeitsgang Fremd(Abrechnungsbasis basis, decimal preis, decimal mindest = 0m, decimal transport = 0m) =>
        new("0090", "Fremd", 0m, 0m, 0m, Fremd: new Fremdbezug(basis, preis, mindest, transport));

    private static Schemazeile Zeile(Kalkulationsergebnis e, string zeile) => e.Schema.Single(s => s.Zeile == zeile);

    // ---------- Nullwerte ----------

    [Fact]
    public void Beigestelltes_Material_mit_MEK_null_ist_zulaessig()
    {
        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole() with { MaterialeinzelkostenJeStueck = 0m });

        Assert.Equal(0m, Zeile(e, "10").Betrag);
        Assert.Equal(0m, e.Materialkosten);
    }

    [Fact]
    public void Ohne_Zuschlaege_ist_Verkaufspreis_gleich_Herstellkosten()
    {
        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole() with { Saetze = Standardschema.Saetze(OhneZuschlaege) });

        Assert.Equal(e.Herstellkosten, e.VerkaufspreisExakt);
    }

    [Fact]
    public void Skonto_wird_im_Hundert_aufgeschlagen()
    {
        var e = Rechenkern.Berechne(Leer() with { MaterialeinzelkostenJeStueck = 98m, Saetze = Standardschema.Saetze(OhneZuschlaege with { SkontoProzent = 2m }) });

        Assert.Equal(2m, Zeile(e, "130").Exakt);
        Assert.Equal(100.00m, e.PreisJePreiseinheit);
    }

    [Fact]
    public void Reiner_Ruestarbeitsgang_verteilt_sich_auf_das_Los()
    {
        var e = Rechenkern.Berechne(Leer(10) with { Arbeitsgaenge = [new Arbeitsgang("0005", "Programmierung", 30m, 0m, 80m)] });
        var ag = e.Arbeitsgaenge.Single();

        Assert.Equal(40m, ag.KostenJeLos);
        Assert.Equal(4m, ag.KostenJeStueck);
        Assert.Equal(3m, ag.ZeitJeStueckMin);
    }

    [Fact]
    public void Geteilte_Minuten_kosten_keinen_Cent()
    {
        // (23,5 × 95 + 8,5 × 110 + 23 × 55) ÷ 60 = 4.432,5 ÷ 60 = 73,875 → 73,88 €.
        var e = Rechenkern.Berechne(Leer() with
        {
            Arbeitsgaenge = [new Arbeitsgang("0010", "Einrichten", 23.5m, 0m, 95m), new Arbeitsgang("0020", "Einrichten", 8.5m, 0m, 110m), new Arbeitsgang("0030", "Einrichten", 23m, 0m, 55m)],
        });

        Assert.Equal(73.88m, e.PreisJePreiseinheit);
    }

    [Fact]
    public void Kleinstbetraege_gehen_ohne_Zwischenrundung_nicht_verloren()
    {
        var ag = new Arbeitsgang("0010", "Etikettieren", 0m, 0.004m, 60m);
        var e = Rechenkern.Berechne(Leer() with { Arbeitsgaenge = [ag, ag with { Nummer = "0020" }, ag with { Nummer = "0030" }] });

        Assert.Equal(0.012m, e.Fertigungskosten);
        Assert.Equal(0.01m, e.PreisJePreiseinheit);
    }

    // ---------- Lohn, Bedienanteil, Energie ----------

    [Theory]
    [InlineData(0, 60)]     // mannlos: nur Maschine
    [InlineData(0.5, 80)]   // Mehrmaschinenbedienung
    [InlineData(1, 100)]
    public void Bedienanteil_wirkt_nur_auf_den_Lohn_der_Laufzeit(double b, double laufenJeStunde)
    {
        var ag = new Arbeitsgang("0010", "Drehen", 60m, 60m, 60m, 40m, Bedienanteil: (decimal)b);
        var e = Rechenkern.Berechne(Leer() with { Arbeitsgaenge = [ag] }).Arbeitsgaenge.Single();

        Assert.Equal((decimal)laufenJeStunde, e.Laufkosten);
        Assert.Equal(100m, e.Ruestkosten);   // Rüsten immer mit vollem Rüstlohn
    }

    [Fact]
    public void Ruestlohn_und_Energie_getrennt_fuer_Ruesten_und_Laufen()
    {
        var ag = new Arbeitsgang("0010", "Drehen", 60m, 60m, 50m, 30m, RuestlohnsatzEuro: 40m, EnergieBetriebEuro: 5m, EnergieBereitschaftEuro: 1m);
        var e = Rechenkern.Berechne(Leer() with { Arbeitsgaenge = [ag] }).Arbeitsgaenge.Single();

        Assert.Equal(91m, e.Ruestkosten);   // 50 + 1 + 40
        Assert.Equal(85m, e.Laufkosten);    // 50 + 5 + 30
    }

    [Fact]
    public void Verbrauchsmaterial_je_Stueck_hat_eine_eigene_Zeile()
    {
        var ag = new Arbeitsgang("0010", "Schweißen", 0m, 0m, 0m, VerbrauchJeStueckEuro: 0.35m);
        var e = Rechenkern.Berechne(Leer(20) with { Arbeitsgaenge = [ag] });

        Assert.Equal(7m, Zeile(e, "42").Exakt);
    }

    // ---------- Mengengerüst ----------

    [Fact]
    public void Einstellteile_und_Ausschuss_erhoehen_die_Fertigungsmenge()
    {
        var auftrag = Leer(100) with { MaterialeinzelkostenJeStueck = 1m, Einstellteile = 2, AusschussProzent = 1.5m };
        var e = Rechenkern.Berechne(auftrag);

        Assert.Equal(104, e.Mengen.Fertigungsmenge);   // 100 + 2 + ⌈1,5⌉
        Assert.Equal(104m, Zeile(e, "10").Exakt);
    }

    [Fact]
    public void Zwei_Lose_ruesten_zweimal_und_tragen_Einmalkosten_je_Los_doppelt()
    {
        var auftrag = Leer(100) with
        {
            Arbeitsgaenge = [new Arbeitsgang("0010", "Drehen", 60m, 0m, 60m)],
            Einmalkosten = [new Einmalkosten(Einmalkostenart.Sonstiges, "je Los", 10m, Verrechnung.Umlegen, JeLos: true)],
        };
        var e = Rechenkern.Berechne(auftrag, 100, 60);

        Assert.Equal(2, e.Mengen.Lose);
        Assert.Equal(120m, e.Arbeitsgaenge.Single().Ruestkosten);
        Assert.Equal(20m, Zeile(e, "50").Exakt);
        Assert.Equal([60, 40], Rechenkern.Lose(100, 60));
    }

    // ---------- Fremdleistung ----------

    [Theory]
    [InlineData(Abrechnungsbasis.JeStueck, 0.20, 0, 10, 20.00)]      // 100 Stk × 0,20
    [InlineData(Abrechnungsbasis.JeKg, 1.00, 0, 10, 5.00)]           // 100 × 0,05 kg × 1,00
    [InlineData(Abrechnungsbasis.JeM2, 10.00, 0, 10, 2.00)]          // 100 × 0,002 m² × 10,00
    [InlineData(Abrechnungsbasis.Pauschal, 30.00, 0, 10, 30.00)]
    [InlineData(Abrechnungsbasis.JeKg, 1.00, 25, 10, 25.00)]         // Mindestpreis greift
    public void Fremdleistung_nach_Basis_mit_Mindestpreis_und_Transport(Abrechnungsbasis basis, double preis, double mindest, double transport, double wert)
    {
        var auftrag = Leer(100) with { FertiggewichtKg = 0.05m, OberflaecheM2 = 0.002m, Arbeitsgaenge = [Fremd(basis, (decimal)preis, (decimal)mindest, (decimal)transport)] };
        var e = Rechenkern.Berechne(auftrag);

        Assert.Equal((decimal)wert + (decimal)transport, Zeile(e, "60").Exakt);
        Assert.Equal(mindest > 0, e.Arbeitsgaenge.Single().MindestpreisGreift);
    }

    [Fact]
    public void Fremdleistung_je_kg_ohne_Fertiggewicht_wird_abgelehnt()
    {
        var ex = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(Leer() with { Arbeitsgaenge = [Fremd(Abrechnungsbasis.JeKg, 1m)] }));

        Assert.StartsWith("Arbeitsgang 0090: Abrechnung je kg braucht das Fertiggewicht", ex.Message, StringComparison.Ordinal);
    }

    // ---------- Einmalkosten ----------

    [Fact]
    public void Separate_Einmalkosten_aendern_den_Stueckpreis_nicht()
    {
        var ohne = Rechenkern.Berechne(Beispielkalkulation.Distanzbuchse() with { Einmalkosten = [] });
        var mit = Rechenkern.Berechne(Beispielkalkulation.Distanzbuchse() with
        {
            Einmalkosten = [new Einmalkosten(Einmalkostenart.Werkzeug, "Spannbacken", 180m, Verrechnung.Separat)],
        });

        Assert.Equal(ohne.VerkaufspreisExakt, mit.VerkaufspreisExakt);
        Assert.Equal(198m, mit.EinmalkostenSeparatSumme);
    }

    [Fact]
    public void Amortisation_verteilt_auf_die_Amortisationsmenge()
    {
        var auftrag = Leer(250) with { Einmalkosten = [new Einmalkosten(Einmalkostenart.Vorrichtung, "Vorrichtung", 1000m, Verrechnung.Amortisation, 1000)] };
        var e = Rechenkern.Berechne(auftrag);

        Assert.Equal(250m, Zeile(e, "50").Exakt);
        Assert.Contains(e.Hinweise, h => h.Contains("anteilig umgelegt", StringComparison.Ordinal));
    }

    [Fact]
    public void Amortisation_ohne_Menge_wird_abgelehnt()
    {
        var auftrag = Leer() with { Einmalkosten = [new Einmalkosten(Einmalkostenart.Vorrichtung, "V", 10m, Verrechnung.Amortisation)] };

        Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(auftrag));
    }

    [Theory]
    [InlineData(Einmalkostenart.Werkzeug, Verrechnung.Separat)]
    [InlineData(Einmalkostenart.Vorrichtung, Verrechnung.Separat)]
    [InlineData(Einmalkostenart.Programmierung, Verrechnung.Umlegen)]
    [InlineData(Einmalkostenart.Erstmuster, Verrechnung.Umlegen)]
    public void Vorgabe_der_Verrechnung_je_Art(Einmalkostenart art, Verrechnung erwartet)
    {
        Assert.Equal(erwartet, Einmalkostenvorgaben.Fuer(art));
    }

    // ---------- Preiseinheit und Rundung ----------

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(100)]
    [InlineData(1000)]
    public void Preiseinheit_aendert_den_exakten_Verkaufspreis_nicht(int pe)
    {
        var basis = Rechenkern.Berechne(Beispielkalkulation.Distanzbuchse());
        var e = Rechenkern.Berechne(Beispielkalkulation.Distanzbuchse() with { Preiseinheit = pe });

        Assert.Equal(basis.VerkaufspreisExakt, e.VerkaufspreisExakt);
        Assert.Equal(Rechenkern.Cent(e.VerkaufspreisExakt * pe / 500m), e.PreisJePreiseinheit);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(0)]
    public void Unzulaessige_Preiseinheit_wird_abgelehnt(int pe)
    {
        var ex = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(Beispielkalkulation.Konsole() with { Preiseinheit = pe }));

        Assert.StartsWith("Die Preiseinheit muss 1, 10, 100 oder 1.000 Stück sein.", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.50, 100)]
    [InlineData(0.05, 1000)]
    [InlineData(1.50, null)]
    public void Kleine_Stueckpreise_schlagen_eine_groessere_Preiseinheit_vor(double materialJeStueck, int? vorschlag)
    {
        var e = Rechenkern.Berechne(Leer(1000) with { MaterialeinzelkostenJeStueck = (decimal)materialJeStueck });

        Assert.Equal(vorschlag, e.PreiseinheitVorschlag);
    }

    [Fact]
    public void Vorschlag_nur_zu_groesserer_Preiseinheit()
    {
        var e = Rechenkern.Berechne(Leer(1000) with { MaterialeinzelkostenJeStueck = 0.5m, Preiseinheit = 1000 });

        Assert.Null(e.PreiseinheitVorschlag);
    }

    [Theory]
    [InlineData(0.005, 0.01)]
    [InlineData(0.004, 0.00)]
    [InlineData(2.345, 2.35)]
    public void Rundung_ist_kaufmaennisch(double betrag, double erwartet)
    {
        Assert.Equal((decimal)erwartet, Rechenkern.Cent((decimal)betrag));
    }

    // ---------- Große Mengen und Wertgrenzen ----------

    [Fact]
    public void Sehr_grosses_Los_zeigt_Tausenderpunkte_im_Rechenweg()
    {
        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole(1_000_000));

        Assert.StartsWith("4,64\u00a0€ je Stk × 1.000.000 Stk", Zeile(e, "10").Rechenweg, StringComparison.Ordinal);
    }

    [Fact]
    public void Groesste_zulaessige_Werte_rechnen_ohne_Ueberlauf()
    {
        var ag = new Arbeitsgang("0010", "Max", Rechenkern.Grenzen.ZeitMin, Rechenkern.Grenzen.ZeitMin, Rechenkern.Grenzen.SatzEuro, Rechenkern.Grenzen.SatzEuro,
            Bedienanteil: Rechenkern.Grenzen.Bedienanteil, VerbrauchJeStueckEuro: Rechenkern.Grenzen.Betrag);
        var z = new Zuschlagssaetze(1000m, 1000m, 1000m, 1000m, 1000m, 99m, 1000m);
        var auftrag = new Kalkulationsauftrag("Max", Rechenkern.Grenzen.Menge, Rechenkern.Grenzen.Betrag, null, [ag], [], Standardschema.Saetze(z), 1000,
            Einstellteile: Rechenkern.Grenzen.Einstellteile, AusschussProzent: 99.99m);

        var e = Rechenkern.Berechne(auftrag);

        Assert.True(e.VerkaufspreisExakt > 0m);
    }

    [Fact]
    public void Zu_grosse_Werte_werden_mit_Meldung_abgelehnt()
    {
        var ex = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(Leer() with { MaterialeinzelkostenJeStueck = Rechenkern.Grenzen.Betrag + 1m }));

        Assert.StartsWith("Materialeinzelkosten ist zu groß", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Zu_grosse_Menge_wird_abgelehnt()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Rechenkern.Berechne(Leer(Rechenkern.Grenzen.Menge + 1)));
    }

    // ---------- Staffel ----------

    [Fact]
    public void Staffel_ist_sortiert_ohne_Dubletten()
    {
        var staffel = Rechenkern.Staffel(Beispielkalkulation.Konsole(), [500, 1, 50, 10, 100, 50]);

        Assert.Equal([1, 10, 50, 100, 500], staffel.Select(s => s.Losgroesse));
        for (var i = 1; i < staffel.Count; i++)
        {
            Assert.True(staffel[i].VerkaufspreisExakt / staffel[i].Losgroesse < staffel[i - 1].VerkaufspreisExakt / staffel[i - 1].Losgroesse);
        }
    }

    [Fact]
    public void Staffel_ohne_Mengen_ist_leer()
    {
        Assert.Empty(Rechenkern.Staffel(Beispielkalkulation.Konsole(), []));
    }

    [Fact]
    public void Staffel_mit_Menge_null_wird_abgelehnt()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Rechenkern.Staffel(Beispielkalkulation.Konsole(), [10, 0]));
    }
}
