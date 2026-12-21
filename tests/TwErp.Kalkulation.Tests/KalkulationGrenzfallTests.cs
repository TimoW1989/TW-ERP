using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Grenzfälle aus Sicht des Kalkulators: Werte, die in der Praxis vorkommen und
/// trotzdem selten durchgerechnet werden (beigestelltes Material, reine Rüstarbeitsgänge,
/// Zuschlagssatz 0 %, sehr große Lose, Rundung genau auf den halben Cent).
/// </summary>
public class KalkulationGrenzfallTests
{
    private static readonly Zuschlagssaetze OhneZuschlaege = new(0m, 0m, 0m, 0m, 0m, 0m);

    private static readonly string[] Zuschlagszeilen = ["20", "70", "90", "100", "120", "130"];

    /// <summary>Teil ohne Material, Arbeitsgänge, Sonderkosten und Fremdleistungen.</summary>
    private static Kalkulationsauftrag Leer(int losgroesse = 1) =>
        new("Teil", losgroesse, 0m, null, [], 0m, [], OhneZuschlaege);

    private static Schemazeile Zeile(Kalkulationsergebnis e, string zeile) => e.Schema.Single(s => s.Zeile == zeile);

    // ---------- Zulässige Nullwerte ----------

    [Fact]
    public void Beigestelltes_Material_mit_MEK_null_ist_zulaessig()
    {
        var e = Zuschlagskalkulation.Berechne(Beispielkalkulation.Konsole() with { MaterialeinzelkostenJeStueck = 0m });

        Assert.Equal(0m, Zeile(e, "10").Betrag);
        Assert.Equal(0m, Zeile(e, "20").Betrag);
        Assert.Equal(0m, e.Materialkosten);
    }

    [Fact]
    public void Ohne_Sondereinzelkosten_ist_Zeile_50_null()
    {
        var e = Zuschlagskalkulation.Berechne(Beispielkalkulation.Konsole() with { SondereinzelkostenFertigungJeLos = 0m });

        Assert.Equal(0m, Zeile(e, "50").Betrag);
        Assert.Equal("0,00\u00a0€ je Los / 50 Stk", Zeile(e, "50").Rechenweg);
    }

    [Fact]
    public void Ohne_Ruestzeit_haengen_Arbeitsgangkosten_nicht_von_der_Losgroesse_ab()
    {
        var auftrag = Leer() with { Arbeitsgaenge = [new Arbeitsgang("0010", "Sägen", 0m, 1.5m, 60m)] };

        var einzeln = Zuschlagskalkulation.Berechne(auftrag);
        var serie = Zuschlagskalkulation.Berechne(auftrag with { Losgroesse = 1_000 });

        // 1,5 min × 60 €/h / 60 = 1,50 € unabhängig vom Los
        Assert.Equal(1.50m, einzeln.Fertigungskosten);
        Assert.Equal(1.50m, serie.Fertigungskosten);
    }

    [Fact]
    public void Reiner_Ruestarbeitsgang_ohne_Stueckzeit_verteilt_sich_auf_das_Los()
    {
        var auftrag = Leer(10) with { Arbeitsgaenge = [new Arbeitsgang("0005", "Programmierung", 30m, 0m, 80m)] };

        var ag = Zuschlagskalkulation.Berechne(auftrag).Arbeitsgaenge.Single();

        // 30 min / 10 Stk = 3 min × 80 €/h / 60 = 4,00 €
        Assert.Equal(3m, ag.ZeitJeStueckMin);
        Assert.Equal(4.00m, ag.KostenJeStueck);
    }

    [Fact]
    public void Arbeitsgang_ohne_Stundensatz_ist_zulaessig_und_kostet_nichts()
    {
        var auftrag = Leer() with { Arbeitsgaenge = [new Arbeitsgang("0090", "Sichtprüfung durch Kunde", 5m, 1m, 0m)] };

        var e = Zuschlagskalkulation.Berechne(auftrag);

        Assert.Equal(6m, e.Arbeitsgaenge.Single().ZeitJeStueckMin);
        Assert.Equal(0m, e.Fertigungskosten);
    }

    [Fact]
    public void Fremdleistung_zum_Preis_null_ist_zulaessig()
    {
        var auftrag = Leer() with { Fremdleistungen = [new Fremdleistung("Verzinken, vom Kunden beigestellt", 0m)] };

        var e = Zuschlagskalkulation.Berechne(auftrag);

        Assert.Equal(0m, Zeile(e, "60").Betrag);
        Assert.Equal("Verzinken, vom Kunden beigestellt", Zeile(e, "60").Rechenweg);
    }

    [Fact]
    public void Fremdleistung_ohne_Zuschlag_geht_zum_Einkaufspreis_in_die_Herstellkosten()
    {
        var konsole = Beispielkalkulation.Konsole();
        var e = Zuschlagskalkulation.Berechne(konsole with { Zuschlaege = konsole.Zuschlaege with { FremdleistungszuschlagProzent = 0m } });

        Assert.Equal(3.99m, Zeile(e, "60").Betrag);
        Assert.Equal(0m, Zeile(e, "70").Betrag);
        Assert.Equal(19.05m - 0.40m, e.Herstellkosten);
    }

    [Fact]
    public void Ohne_Zuschlaege_ist_Verkaufspreis_gleich_Herstellkosten()
    {
        var konsole = Beispielkalkulation.Konsole();
        var e = Zuschlagskalkulation.Berechne(konsole with { Zuschlaege = OhneZuschlaege });

        Assert.All(Zuschlagszeilen, z => Assert.Equal(0m, Zeile(e, z).Betrag));
        Assert.Equal(e.Herstellkosten, e.Selbstkosten);
        Assert.Equal(e.Herstellkosten, e.VerkaufspreisJeStueck);
    }

    [Fact]
    public void Ohne_Skonto_ist_Verkaufspreis_gleich_Barverkaufspreis()
    {
        var konsole = Beispielkalkulation.Konsole();
        var e = Zuschlagskalkulation.Berechne(konsole with { Zuschlaege = konsole.Zuschlaege with { SkontoProzent = 0m } });

        Assert.Equal(0m, Zeile(e, "130").Betrag);
        Assert.Equal(21.90m + 2.63m, e.VerkaufspreisJeStueck);
    }

    // ---------- Skonto im Hundert und Rundung ----------

    [Fact]
    public void Skonto_wird_im_Hundert_aufgeschlagen_nicht_vom_Hundert()
    {
        // Barverkaufspreis 98,00 €, 2 % Skonto im Hundert: 98 / 0,98 = 100,00 € (vom Hundert wären es 99,96 €)
        var auftrag = Leer() with
        {
            MaterialeinzelkostenJeStueck = 98m,
            Zuschlaege = OhneZuschlaege with { SkontoProzent = 2m },
        };

        var e = Zuschlagskalkulation.Berechne(auftrag);

        Assert.Equal(2.00m, Zeile(e, "130").Betrag);
        Assert.Equal(100.00m, e.VerkaufspreisJeStueck);
    }

    [Fact]
    public void Zuschlag_genau_auf_halben_Cent_wird_aufgerundet()
    {
        // 10,25 € × 10 % = 1,025 € -> 1,03 € (kaufmännisch, nicht 1,02 € wie bei Bankrundung)
        var auftrag = Leer() with
        {
            MaterialeinzelkostenJeStueck = 10.25m,
            Zuschlaege = OhneZuschlaege with { MaterialgemeinkostenProzent = 10m },
        };

        var e = Zuschlagskalkulation.Berechne(auftrag);

        Assert.Equal(1.03m, Zeile(e, "20").Betrag);
        Assert.Equal(11.28m, e.Materialkosten);
    }

    [Fact]
    public void Kleinstbetraege_der_Arbeitsgaenge_gehen_in_den_Fertigungskosten_nicht_verloren()
    {
        // je Arbeitsgang 0,004 € -> gerundet 0,00 €, zusammen aber 0,012 € -> 0,01 €
        var ag = new Arbeitsgang("0010", "Etikettieren", 0m, 0.004m, 60m);
        var auftrag = Leer() with { Arbeitsgaenge = [ag, ag with { Nummer = "0020" }, ag with { Nummer = "0030" }] };

        var e = Zuschlagskalkulation.Berechne(auftrag);

        Assert.All(e.Arbeitsgaenge, a => Assert.Equal(0m, a.KostenJeStueck));
        Assert.Equal(0.01m, e.Fertigungskosten);
    }

    // ---------- Losgrößen ----------

    [Fact]
    public void Losgroesse_eins_traegt_die_vollen_Sondereinzelkosten()
    {
        var e = Zuschlagskalkulation.Berechne(Beispielkalkulation.Konsole(1));

        Assert.Equal(45.00m, Zeile(e, "50").Betrag);
        Assert.Equal("45,00\u00a0€ je Los / 1 Stk", Zeile(e, "50").Rechenweg);
    }

    [Fact]
    public void Sehr_grosses_Los_zeigt_Tausenderpunkte_im_Rechenweg_und_Sonderkosten_unter_einem_Cent()
    {
        var e = Zuschlagskalkulation.Berechne(Beispielkalkulation.Konsole(1_000_000) with { SondereinzelkostenFertigungJeLos = 1_200m });

        // 1.200 € / 1.000.000 Stk = 0,0012 € -> 0,00 €
        Assert.Equal(0m, Zeile(e, "50").Betrag);
        Assert.Equal("1.200,00\u00a0€ je Los / 1.000.000 Stk", Zeile(e, "50").Rechenweg);
        Assert.Equal(1_000_000 * e.VerkaufspreisJeStueck, e.VerkaufspreisJeLos);
    }

    // ---------- Rechenweg-Texte ----------

    [Theory]
    [InlineData(0, "Summe (tr / n + te) × Stundensatz, 0 Arbeitsgänge")]
    [InlineData(1, "Summe (tr / n + te) × Stundensatz, 1 Arbeitsgang")]
    [InlineData(2, "Summe (tr / n + te) × Stundensatz, 2 Arbeitsgänge")]
    public void Rechenweg_Fertigung_nennt_Anzahl_der_Arbeitsgaenge(int anzahl, string erwartet)
    {
        var ags = Enumerable.Range(1, anzahl).Select(i => new Arbeitsgang($"00{i}0", $"AG {i}", 1m, 1m, 60m)).ToList();

        var e = Zuschlagskalkulation.Berechne(Leer() with { Arbeitsgaenge = ags });

        Assert.Equal(erwartet, Zeile(e, "40").Rechenweg);
    }

    [Fact]
    public void Rechenweg_Fremdleistung_zaehlt_alle_Fremdleistungen_auf()
    {
        var auftrag = Leer() with
        {
            Fremdleistungen = [new Fremdleistung("Verzinken", 1.20m), new Fremdleistung("Pulverbeschichten RAL 7016", 3.99m)],
        };

        var e = Zuschlagskalkulation.Berechne(auftrag);

        Assert.Equal(5.19m, Zeile(e, "60").Betrag);
        Assert.Equal("Verzinken, Pulverbeschichten RAL 7016", Zeile(e, "60").Rechenweg);
    }

    [Fact]
    public void Ohne_Fremdleistung_hat_Zeile_60_keinen_Rechenweg()
    {
        var e = Zuschlagskalkulation.Berechne(Leer());

        Assert.Null(Zeile(e, "60").Rechenweg);
    }

    [Fact]
    public void Rechenweg_Material_uebernimmt_den_Materialhinweis()
    {
        var e = Zuschlagskalkulation.Berechne(Beispielkalkulation.Konsole());

        Assert.Equal("S235JR 3 mm, 0,59 kg inkl. Verschnitt", Zeile(e, "10").Rechenweg);
    }

    // ---------- Staffel ----------

    [Fact]
    public void Staffel_ohne_Losgroessen_ist_leer()
    {
        Assert.Empty(Zuschlagskalkulation.Staffel(Beispielkalkulation.Konsole(), []));
    }

    [Fact]
    public void Staffelstufe_entspricht_der_Einzelkalkulation_dieser_Losgroesse()
    {
        var stufe = Zuschlagskalkulation.Staffel(Beispielkalkulation.Konsole(1), [50, 50]).Single();

        Assert.Equal(new Staffelstufe(50, 19.05m, 25.03m, 1251.50m), stufe);
    }

    [Fact]
    public void Staffel_mit_Losgroesse_null_wird_abgelehnt()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Zuschlagskalkulation.Staffel(Beispielkalkulation.Konsole(), [10, 0]));
    }
}
