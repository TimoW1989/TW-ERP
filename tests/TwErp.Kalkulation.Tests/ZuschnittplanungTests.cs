using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain.Zuschnitt;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;
using TwErp.Material.Domain.Verschnitt;
using Xunit.Abstractions;

namespace TwErp.Kalkulation.Tests;

/// <summary>Verschnittplan (KA31): Plattendicke, Fuge, Rohmaß, Vergleich der Formate und Meldungen; gerechnet mit dem echten Rechenkern.</summary>
public sealed class ZuschnittplanungTests(ITestOutputHelper ausgabe)
{
    private static readonly Zuschnittvorgaben Vorgaben = Zuschnittregeln.Auslieferung;

    private static Plattenangebot Platte(decimal dicke, decimal l, decimal b, string? oberflaeche = "Gehobelt", string sorte = "Neuware", string farbe = "natur") =>
        new($"3{dicke:0000}{l:00000}", $"Platte {dicke} mm", sorte, farbe, oberflaeche, dicke, l, b);

    private static readonly Plattenangebot[] Lager =
    [
        Platte(20m, 2050m, 1020m), Platte(20m, 3050m, 1250m), Platte(20m, 6100m, 2080m),
        Platte(22m, 2050m, 1020m, "Pressblank"), Platte(25m, 3050m, 1250m), Platte(120m, 2050m, 1020m),
    ];

    private static Zuschnittanforderung Frage(decimal dicke, params Zuschnittzeile[] zeilen) => new(Zuschnittnutzung.Zuschnitt, "PE", null, null, dicke, zeilen);

    private static Zuschnittstamm Stamm(Plattenangebot[]? platten = null, Saegeangabe? saege = null, Zuschnittvorgaben? vorgaben = null, decimal? span = null) =>
        new(vorgaben ?? Vorgaben, platten ?? Lager, saege, 0.95m, span);

    private static Zuschnittplan Plan(Zuschnittanforderung a, Zuschnittstamm? stamm = null, IHalbzeugrechner? gewichte = null)
    {
        var (plan, fehler) = Zuschnittplanung.Planen(a, stamm ?? Stamm(), new Verschnittrechner(), gewichte);
        Assert.Empty(fehler);
        return plan!;
    }

    private static IReadOnlyDictionary<string, string> Fehler(Zuschnittanforderung a, Zuschnittstamm? stamm = null)
    {
        var (plan, fehler) = Zuschnittplanung.Planen(a, stamm ?? Stamm(), new Verschnittrechner());
        Assert.Null(plan);
        return fehler;
    }

    [Fact]
    public void Vergleicht_alle_Formate_der_Dicke_und_empfiehlt_genau_eines()
    {
        var plan = Plan(Frage(20m, new Zuschnittzeile(505m, 305m, 24)));

        Assert.Equal((20m, 5m, Fugenherkunft.Staffel), (plan.PlattendickeMm, plan.FugeMm, plan.Fugenherkunft));
        Assert.Null(plan.Hobeln);
        Assert.Equal(["2.050 × 1.020", "3.050 × 1.250", "6.100 × 2.080"], plan.Wege.Select(w => w.Name).Order());
        var empfohlen = Assert.Single(plan.Wege, w => w.Empfohlen);
        Assert.Same(plan.Wege[0], empfohlen);
        Assert.Equal(12, plan.Wege.Single(w => w.LaengeMm == 2050m).Ergebnis.JePlatte!.Hoechstens);
        Assert.Equal(2, plan.Wege.Single(w => w.LaengeMm == 2050m).Ergebnis.Platten);
        Assert.Equal(88.4m, plan.Wege.Single(w => w.LaengeMm == 2050m).AusbeuteProzent);
        Assert.Contains(plan.Hinweise, h => h.StartsWith("Ohne Säge gerechnet", StringComparison.Ordinal));
        // Ohne Säge gilt der größere Klemmrand aus OMB2, damit der Plan auf jeder Säge geht.
        Assert.Equal(new Klemmangabe(150m, Klemmherkunft.Vorgabe, 150m), plan.Klemmrand);
        Assert.Contains("Keine Säge gewählt: Gerechnet ist mit der Vorgabe von 150 mm für den Spanner (OMB2).", plan.Hinweise);
    }

    /// <summary>
    /// Verschnitt für die Kalkulation, 505 × 305 mm mit 5 mm Fuge. 12 Stück aus 2050 × 1020 = 2.091.000 mm²: Zuschnitte 12 × 154.025 = 1.848.300, verwertbarer Rest
    /// 190 × 1020 = 193.800, also Abfall 48.900 und 48.900 / 1.848.300 = 2,6457 %. 22 Stück aus 3050 × 1250 = 3.812.500 mm²: Zuschnitte 3.388.550, Rest 190 × 1250 = 237.500,
    /// Abfall 186.450 und 186.450 / 3.388.550 = 5,5024 %. Der Rest zählt nicht: mit ihm wären es 13,13 % und 12,51 %.
    /// </summary>
    [Theory]
    [InlineData(2050, 1020, 12, 193_800, 48_900, 2.65)]
    [InlineData(3050, 1250, 22, 237_500, 186_450, 5.50)]
    public void Verschnitt_fuer_die_Kalkulation_ohne_verwertbaren_Rest(decimal l, decimal b, int menge, decimal rest, decimal abfall, decimal prozent)
    {
        var weg = Assert.Single(Plan(Frage(20m, new Zuschnittzeile(505m, 305m, menge)), Stamm([Platte(20m, l, b)])).Wege);
        Assert.Equal((1, rest, abfall, prozent), (weg.Ergebnis.Platten, weg.Ergebnis.Flaechen.Reste, weg.Ergebnis.Flaechen.Abfall, weg.VerschnittProzent));
    }

    [Fact]
    public void Andere_Fuge_meldet_weniger_Stueck_und_mehr_Platten()
    {
        var plan = Plan(Frage(20m, new Zuschnittzeile(200m, 200m, 50)), Stamm([Platte(20m, 2050m, 1020m)]));

        Assert.Equal(1, plan.Wege[0].Ergebnis.Platten);
        Assert.Contains("Mit 7 mm statt 5 mm Fuge: 36 statt 50 Stück je Platte, 2 statt 1 Platten.", plan.Wege[0].Meldungen);
        // 5 × 200 + 4 × 5 = 1.020: In der Breite bleibt nichts übrig.
        Assert.Contains(plan.Wege[0].Meldungen, m => m.StartsWith("Passt nur ganz genau: In der Breite bleiben 0 mm Luft.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(100, null, null, 5, Fugenherkunft.Staffel)]
    [InlineData(100.1, null, null, 7, Fugenherkunft.Staffel)]
    [InlineData(20, null, 7.0, 7, Fugenherkunft.FesteFuge)]
    [InlineData(120, 4.0, 7.0, 4, Fugenherkunft.VonHand)]
    public void Fuge_nach_Dicke_fest_oder_von_Hand(double dicke, double? hand, double? fest, double erwartet, Fugenherkunft herkunft) =>
        Assert.Equal(((decimal)erwartet, herkunft), Zuschnittplanung.Fuge((decimal?)hand, (decimal)dicke, Vorgaben with { FesteFugeMm = (decimal?)fest }));

    [Fact]
    public void Gehobelt_braucht_zwei_Millimeter_mehr_und_nimmt_beide_Seiten()
    {
        var plan = Plan(Frage(20m, new Zuschnittzeile(505m, 305m, 5)) with { Hobeln = true });

        Assert.Equal(22m, plan.PlattendickeMm);
        Assert.Equal(new Hobelangabe(2m, 1m, 1, 1m, true), plan.Hobeln);

        // Aus 25 mm sind es 2,5 mm je Seite: bei 1,0 mm Span drei Durchgänge, bei gepflegten 1,5 mm zwei.
        Assert.Equal(new Hobelangabe(5m, 2.5m, 3, 1m, true), Plan(Frage(20m, new Zuschnittzeile(505m, 305m, 5)) with { PlattendickeMm = 25m }).Hobeln);
        Assert.Equal(new Hobelangabe(5m, 2.5m, 2, 1.5m, false), Plan(Frage(20m, new Zuschnittzeile(505m, 305m, 5)) with { PlattendickeMm = 25m }, Stamm(span: 1.5m)).Hobeln);
    }

    [Fact]
    public void Pressblanke_Platte_ist_keine_fertige_Dicke()
    {
        // 22 mm gibt es nur pressblank; fertig 22 mm entsteht aus der 25er.
        Assert.Equal(25m, Plan(Frage(22m, new Zuschnittzeile(505m, 305m, 5))).PlattendickeMm);
        // 19 mm gibt es nicht: nächste ab 21 mm ist die pressblanke 22er, nicht die 20er.
        Assert.Equal(22m, Plan(Frage(19m, new Zuschnittzeile(505m, 305m, 5))).PlattendickeMm);
    }

    [Fact]
    public void Zu_duenne_Platte_von_Hand_wird_abgelehnt()
    {
        Assert.Contains("mindestens 22 mm", Fehler(Frage(20m, new Zuschnittzeile(505m, 305m, 5)) with { Hobeln = true, PlattendickeMm = 21m })["plattendickeMm"], StringComparison.Ordinal);
        Assert.Contains("dünner", Fehler(Frage(20m, new Zuschnittzeile(505m, 305m, 5)) with { PlattendickeMm = 15m })["plattendickeMm"], StringComparison.Ordinal);
    }

    [Fact]
    public void Fertigteil_Rohmass_aus_Aufmass_Teilen_und_Abstand()
    {
        var a = Frage(20m, new Zuschnittzeile(100m, 60m, 25, TeileJeZuschnitt: 4)) with { Nutzung = Zuschnittnutzung.Fertigteil, AufmassMm = 5m, TeileabstandMm = 12m };

        var roh = Assert.Single(Plan(a).Zuschnitte);

        // 25 Teile zu viert: 7 Zuschnitte, 3 Teile übrig.
        Assert.Equal((7, 3), (roh.Stueck, roh.Ueberzaehlig));
        (decimal, decimal, string)[] moeglich = [(110m, 286m, "1 × 4"), (222m, 142m, "2 × 2"), (446m, 70m, "4 × 1")];
        Assert.Contains((roh.LaengeMm, roh.BreiteMm, roh.Anordnung!), moeglich);

        var einzeln = Assert.Single(Plan(a with { Zeilen = [new(100m, 60m, 25)], TeileabstandMm = null }).Zuschnitte);
        Assert.Equal((110m, 70m, 25, null, 0), (einzeln.LaengeMm, einzeln.BreiteMm, einzeln.Stueck, einzeln.Anordnung, einzeln.Ueberzaehlig));
    }

    [Fact]
    public void Gewaehlte_Anordnung_verbraucht_nie_mehr_als_eine_andere()
    {
        var platte = Stamm([Platte(20m, 2050m, 1020m)]);
        var a = Frage(20m, new Zuschnittzeile(180m, 95m, 60, TeileJeZuschnitt: 6)) with { Nutzung = Zuschnittnutzung.Fertigteil, AufmassMm = 4m, TeileabstandMm = 10m };
        var gewaehlt = Plan(a, platte).Wege[0].Ergebnis.Flaechen;
        foreach (var x in new[] { 1, 2, 3, 6 })
        {
            var y = 6 / x;
            var (l, b) = ((x * 180m) + ((x - 1) * 10m) + 8m, (y * 95m) + ((y - 1) * 10m) + 8m);
            var andere = Plan(Frage(20m, new Zuschnittzeile(l, b, 10)), platte).Wege[0].Ergebnis.Flaechen;
            Assert.True(gewaehlt.Einsatz - gewaehlt.Reste <= andere.Einsatz - andere.Reste, $"{x} × {y}");
        }
    }

    [Fact]
    public void Fehlendes_Aufmass_und_fehlender_Abstand_sind_Meldungen_am_Feld()
    {
        var a = Frage(20m, new Zuschnittzeile(100m, 60m, 4, TeileJeZuschnitt: 2)) with { Nutzung = Zuschnittnutzung.Fertigteil };

        Assert.Equal(["aufmassMm", "teileabstandMm"], Fehler(a).Keys.Order());
        Assert.Equal(110m + 2m, Plan(a with { Zeilen = [new(100m, 60m, 4)] }, Stamm(vorgaben: Vorgaben with { AufmassMm = 6m })).Zuschnitte[0].LaengeMm);
    }

    [Fact]
    public void Leere_und_falsche_Eingaben_stehen_am_Feld()
    {
        Assert.Equal(["dickeMm", "zeilen"], Fehler(Frage(0m)).Keys.Order());
        Assert.Equal(["zeilen[0].breiteMm", "zeilen[0].laengeMm", "zeilen[0].menge"], Fehler(Frage(20m, new Zuschnittzeile(null, 0m, 0))).Keys.Order());
        Assert.Contains("zeilen[1].laengeMm", Fehler(Frage(20m, new(505m, 305m, 1), new(505.55m, 305m, 1))).Keys);
        Assert.Contains("fugeMm", Fehler(Frage(20m, new Zuschnittzeile(505m, 305m, 1)) with { FugeMm = 90m }).Keys);
        Assert.Equal("Höchstens 30 Zeilen.", Fehler(Frage(20m, [.. Enumerable.Repeat(new Zuschnittzeile(505m, 305m, 1), 31)]))["zeilen"]);
    }

    [Fact]
    public void Format_von_Hand_rechnet_ohne_Lagerplatte_und_begrenzte_Reste_nennen_die_Fehlmenge()
    {
        var ohne = Frage(33m, new Zuschnittzeile(505m, 305m, 5)) with { Werkstoff = null };
        Assert.Contains("formate", Fehler(ohne, Stamm([])).Keys);
        Assert.Contains("formate[0].breiteMm", Fehler(ohne with { Formate = [new(1000m, null)] }, Stamm([])).Keys);

        var plan = Plan(ohne with { Formate = [new(1000m, 700m, 10m, 1), new(2500m, 1300m, 25m)] }, Stamm([]));

        Assert.Equal((2500m, true, true), (plan.Wege[0].LaengeMm, plan.Wege[0].VonHand, plan.Wege[0].Empfohlen));
        var rest = plan.Wege[1];
        Assert.False(rest.Empfohlen);
        Assert.True(rest.Ergebnis.Fehlmenge > 0);
    }

    [Fact]
    public void Lagerplatte_im_Rest_der_grossen_Pressplatte_wird_genannt()
    {
        var plan = Plan(Frage(20m, new Zuschnittzeile(1000m, 500m, 1)) with { Formate = [new(6100m, 2600m, 0m)] }, Stamm([Platte(20m, 2050m, 1020m)]));

        Assert.Contains(plan.Wege.Single(w => w.VonHand).Meldungen, m => m.StartsWith("Der Rest reicht für ", StringComparison.Ordinal) && m.EndsWith(" 2.050 × 1.020, 20 mm dick; dieses Format führt das Lager.", StringComparison.Ordinal));
    }

    /// <summary>Fertig 18 mm aus der Pressplatte in 20 mm: Gehobelt auf 18 gibt es im Lager nichts, ungehobelt in 20 schon. Beide Sätze nennen, welche Dicke sie meinen.</summary>
    [Fact]
    public void Fertige_und_ungehobelte_Dicke_widersprechen_sich_nicht()
    {
        var plan = Plan(Gepresst(6140m, new Zuschnittzeile(1000m, 500m, 1)) with { DickeMm = 18m }, Stamm([Platte(20m, 2050m, 1020m)], GrosseSaege));

        Assert.Contains("Nicht mit Lagerplatten gefüllt: Fertig 18 mm dick führt das Lager keine passende Platte.", plan.Hinweise);
        Assert.Contains(plan.Wege.Single(w => w.VonHand).Meldungen, m => m.StartsWith("Der Rest reicht für ", StringComparison.Ordinal) && m.Contains("ungehobelt 20 mm dick", StringComparison.Ordinal));
    }

    [Fact]
    public void Grenzen_der_Saege_schliessen_Formate_mit_Grund_aus()
    {
        var saege = new Saegeangabe("2101", "Plattensäge", 60m, 100m, new(3200m, null, null, 3, 120m), true);
        var plan = Plan(Frage(20m, new Zuschnittzeile(505m, 305m, 5)), Stamm(saege: saege), new Gewicht());

        Assert.Contains("wiegt 241,1 kg", plan.Wege.Single(w => w.LaengeMm == 6100m).Ergebnis.Hindernis, StringComparison.Ordinal);
        Assert.Null(plan.Wege.Single(w => w.LaengeMm == 2050m).Ergebnis.Hindernis);
        Assert.Empty(plan.Hinweise);

        var dick = Plan(Frage(120m, new Zuschnittzeile(505m, 305m, 5)), Stamm(saege: saege));
        Assert.Equal("120 mm dick, die Säge 2101 schneidet höchstens 60 mm.", dick.Wege[0].Ergebnis.Hindernis);
        Assert.DoesNotContain(dick.Wege, w => w.Empfohlen);
    }

    // ---- Pressplatten ----

    private static readonly Plattenangebot[] Presslager =
    [
        Platte(20m, 2050m, 1020m), Platte(20m, 3050m, 1250m), Platte(20m, 2050m, 1020m, "Pressblank") with { Artikel = "pb" },
        Platte(22m, 2050m, 1020m, "Pressblank"),
    ];

    private static readonly Saegeangabe GrosseSaege = new("6102", "Große Säge", 200m, 2500m, new(4300m, 4300m, 30m, 3, 150m), true);

    private static Zuschnittanforderung Gepresst(decimal laenge, params Zuschnittzeile[] zeilen) =>
        Frage(20m, zeilen) with { Hobeln = true, Auffuellen = true, Formate = [new(laenge, 2080m, Pressplatte: true)] };

    private static Zuschnittweg Pressweg(Zuschnittplan plan) => plan.Wege.Single(w => w.Pressplatte);

    /// <summary>
    /// 6140 × 2080, 15 mm Rand je Seite: nutzbar 6110 × 2050. Ein Zuschnitt 3050 × 1250 und daneben eine Lagerplatte 3050 × 1250, je 3.812.500 mm². Die Säge schneidet
    /// höchstens 4300 mm, also wird erst quer geteilt: zwei Reste 3050 × 795 = 4.849.500 mm². Abfall 12.771.200 − 7.625.000 − 4.849.500 = 296.700 mm² (Rand 245.700, Fugen
    /// 2 × 5 × 2050 + 2 × 5 × 3050 = 51.000). Nach Fläche geteilt trägt der Zuschnitt die Hälfte, 148.350 mm², und 148.350 / 3.812.500 = 3,89 %. Ohne Teilung wären es 7,78 %. Lagerplatte: 3,05 × 1,25 × 0,020 m × 950 kg/m³ = 72,4 kg.
    /// </summary>
    [Fact]
    public void Lagerplatten_fuellen_auf_und_der_Kunde_traegt_nur_seinen_Abfall()
    {
        var plan = Plan(Gepresst(6140m, new Zuschnittzeile(3050m, 1250m, 1)) with { Lagergrenzen = [new("3002002050", 0)] }, Stamm(Presslager, GrosseSaege), new Gewicht());
        var weg = Pressweg(plan);

        Assert.Equal((22m, 15m), (plan.PlattendickeMm, weg.BesaeumrandMm));
        Assert.Equal((12_771_200m, 3_812_500m, 3_812_500m, 4_849_500m, 296_700m),
            (weg.Ergebnis.Flaechen.Einsatz, weg.Ergebnis.Flaechen.Teile, weg.Ergebnis.Flaechen.Lager, weg.Ergebnis.Flaechen.Reste, weg.Ergebnis.Flaechen.Abfall));
        Assert.Equal((3.89m, 29.9m, 29.9m), (weg.VerschnittProzent, weg.AusbeuteProzent, weg.LagerProzent));
        var zugang = Assert.Single(weg.Lager);
        Assert.Equal(("3002003050", 1, 20m, 72.4375m), (zugang.Artikel, zugang.Anzahl, zugang.DickeMm, zugang.Kg));
        Assert.Equal(["3002003050", "3002002050"], plan.Lagerformate.Select(p => p.Artikel));
        Assert.Equal(new Klemmangabe(150m, Klemmherkunft.Saege, 150m), plan.Klemmrand);
    }

    [Fact]
    public void Auffuellen_aendert_weder_Kundenteile_noch_Pressplatten_noch_Empfehlung()
    {
        var mit = Gepresst(4140m, new(505m, 305m, 40), new(900m, 400m, 7));
        var (a, b) = (Plan(mit with { Auffuellen = false }, Stamm(Presslager, GrosseSaege)), Plan(mit, Stamm(Presslager, GrosseSaege)));

        Assert.Equal((Pressweg(a).Ergebnis.Platten, Pressweg(a).Ergebnis.Flaechen.Teile), (Pressweg(b).Ergebnis.Platten, Pressweg(b).Ergebnis.Flaechen.Teile));
        Assert.Empty(Pressweg(a).Lager);
        Assert.NotEmpty(Pressweg(b).Lager);
        Assert.Equal(a.Wege.Single(w => w.Empfohlen).Name, b.Wege.Single(w => w.Empfohlen).Name);
        Assert.All(b.Wege.Where(w => !w.Pressplatte), w => Assert.Empty(w.Lager));
    }

    [Fact]
    public void Hoechstzahl_und_Abwahl_je_Lagerplatte()
    {
        var a = Gepresst(12250m, new Zuschnittzeile(505m, 305m, 4)) with { Lagergrenzen = [new("3002003050", 0), new("3002002050", 3)] };

        var zugang = Assert.Single(Pressweg(Plan(a, Stamm(Presslager, GrosseSaege))).Lager);
        Assert.Equal(("3002002050", 3), (zugang.Artikel, zugang.Anzahl));
        Assert.Contains("lagergrenzen.x", Fehler(a with { Lagergrenzen = [new("x", -1)] }, Stamm(Presslager)).Keys);
    }

    /// <summary>Gehobelt füllt nur gehobelte Platten in Endstärke, pressblank nur pressblanke; ist die Sorte offen, wird nicht geraten.</summary>
    [Fact]
    public void Nur_gleiche_Platten_fuellen_auf()
    {
        var pressblank = Plan(Gepresst(6140m, new Zuschnittzeile(505m, 305m, 2)) with { Hobeln = false }, Stamm(Presslager, GrosseSaege));
        Assert.Equal("pb", Assert.Single(pressblank.Lagerformate).Artikel);

        var ohnePressblank = Plan(Gepresst(6140m, new Zuschnittzeile(505m, 305m, 2)) with { Hobeln = false }, Stamm(Presslager[..2], GrosseSaege));
        Assert.Contains(ohnePressblank.Hinweise, h => h.Contains("„Beide Seiten hobeln“ wählen", StringComparison.Ordinal));

        Plattenangebot[] gemischt = [.. Presslager, Platte(20m, 2050m, 1020m, farbe: "schwarz") with { Artikel = "sw", Einordnung = "Rezyklat" }];
        var offen = Plan(Gepresst(6140m, new Zuschnittzeile(505m, 305m, 2)), Stamm(gemischt, GrosseSaege));
        Assert.Empty(Pressweg(offen).Lager);
        Assert.Contains("Nicht mit Lagerplatten gefüllt: Bitte erst wählen, was gepresst wird (Farbe, Neuware oder Regenerat).", offen.Hinweise);
        Assert.Equal("sw", Assert.Single(Plan(Gepresst(6140m, new Zuschnittzeile(505m, 305m, 2)) with { Einordnung = "Rezyklat", PlattendickeMm = 22m }, Stamm(gemischt, GrosseSaege)).Lagerformate).Artikel);
    }

    // 6140 − 2 × 3050 − 5 = 35 mm Luft: 17,5 mm je Seite gehen, 18 mm nicht.
    [Theory]
    [InlineData(18, "Mit 17,5 statt 18 mm Besäumrand je Seite passen 2 statt 1 Lagerplatten 3.050 × 1.250 hintereinander.")]
    [InlineData(15, null)]
    public void Kleinerer_Besaeumrand_bringt_eine_Platte_mehr(int rand, string? meldung)
    {
        var a = Gepresst(6140m, new Zuschnittzeile(505m, 305m, 2)) with { Formate = [new(6140m, 2080m, rand, null, true)] };

        Assert.Equal(meldung, Pressweg(Plan(a, Stamm(Presslager[1..2], GrosseSaege))).Meldungen.SingleOrDefault(m => m.Contains("Besäumrand", StringComparison.Ordinal) && m.Contains("Lagerplatten", StringComparison.Ordinal)));
    }

    /// <summary>1000 × 500, Teile 100 × 500, Fuge 5: (1000 − 120) ÷ 105 = 8 mit der kleinen Säge, ohne Spanner 9.</summary>
    [Fact]
    public void Der_Spanner_wird_erklaert_und_eine_Aenderung_von_Hand_bleibt_sichtbar()
    {
        var klein = new Saegeangabe("6101", "Kleine Säge", null, null, new(KlemmrandMm: 120m), true);
        var a = Frage(20m, new Zuschnittzeile(100m, 500m, 8)) with { Formate = [new(1000m, 500m)] };

        var plan = Plan(a, Stamm([], klein));
        Assert.Contains("Der Spanner braucht 120 mm: 8 Stück je Platte, ohne ihn wären es 9.", plan.Wege[0].Meldungen);
        Assert.Contains("Teile unter 120 mm: Je Streifen bleiben mindestens 120 mm im Spanner, als größeres Teil oder als Rest.", plan.Hinweise);

        var hand = Plan(a with { KlemmrandMm = 55m }, Stamm([], klein));
        Assert.Equal(new Klemmangabe(55m, Klemmherkunft.VonHand, 120m), hand.Klemmrand);
        Assert.Equal(9, hand.Wege[0].Ergebnis.JePlatte!.Hoechstens);
        Assert.Contains("Klemmrand von Hand geändert: 55 statt 120 mm.", hand.Hinweise);
        Assert.Contains("klemmrandMm", Fehler(a with { KlemmrandMm = 0m }, Stamm([], klein)).Keys);
    }

    /// <summary>Reicht das eigene Reststück, geht es vor; die neue Platte bleibt im Vergleich. Reicht es nicht, wird die Platte empfohlen.</summary>
    [Fact]
    public void Eigene_Reste_zuerst()
    {
        var a = Frage(20m, new(505m, 305m, 4), new(410m, 220m, 2)) with { Formate = [new(1500m, 900m, 0m, 1)] };
        var plan = Plan(a, Stamm([Platte(20m, 2050m, 1020m)]));

        Assert.Equal((1500m, true), (plan.Wege[0].LaengeMm, plan.Wege[0].Empfohlen));
        Assert.Equal(2050m, plan.Wege[1].LaengeMm);
        Assert.Equal(2050m, Plan(a with { Zeilen = [new(505m, 305m, 12)] }, Stamm([Platte(20m, 2050m, 1020m)])).Wege.Single(w => w.Empfohlen).LaengeMm);
    }

    /// <summary>Größte zulässige Eingabe: 30 Zeilen auf zehn Formaten, dazu die Gegenrechnung mit der anderen Fuge. 
    /// Verglichen wird mit einem Drittel der Zeilen auf zwei Formaten im selben Lauf: Mit mitgemessener Abdeckung rechnet ein beschäftigter Rechner mehr als
    /// zwanzigmal so lange, feste Sekunden messen dann nur ihn.
    /// </summary>
    [Fact]
    public void Groesste_Eingabe_bleibt_begrenzt()
    {
        var zeilen = Enumerable.Range(0, 30).Select(i => new Zuschnittzeile(180m + (i * 23m), 90m + (i * 11m), 10 + i)).ToArray();
        var formate = Enumerable.Range(0, 10).Select(i => new Handformat(2000m + (i * 450m), 1000m + (i * 110m))).ToArray();
        Handformat[] pressplatten = [.. formate.Select(f => f with { LaengeMm = f.LaengeMm + 4000m, Pressplatte = true })];
        var uhr = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan Klein(Func<Zuschnittplan> rechnen) => Enumerable.Range(0, 3).Min(_ =>
        {
            uhr.Restart();
            rechnen();
            return uhr.Elapsed;
        });
        var klein1 = Klein(() => Plan(Frage(20m, zeilen[..10]) with { Formate = formate[..2] }, Stamm([])));
        var klein2 = Klein(() => Plan(Frage(20m, zeilen[..10]) with { Hobeln = true, Auffuellen = true, Formate = pressplatten[..2] }, Stamm(Presslager)));

        uhr.Restart();
        var plan = Plan(Frage(20m, zeilen) with { Formate = formate }, Stamm([]));

        uhr.Stop();
        ausgabe.WriteLine($"30 Zeilen, 10 Formate: {uhr.ElapsedMilliseconds} ms, 10 Zeilen, 2 Formate: {klein1.TotalMilliseconds:0} ms");
        Assert.Equal(10, plan.Wege.Count);
        Assert.True(uhr.Elapsed < Grenze(klein1), $"{uhr.Elapsed}, klein {klein1}");

        uhr.Restart();
        var gefuellt = Plan(Frage(20m, zeilen) with { Hobeln = true, Auffuellen = true, Formate = pressplatten }, Stamm(Presslager));
        ausgabe.WriteLine($"30 Zeilen, 10 Pressplatten mit Auffüllen: {uhr.ElapsedMilliseconds} ms, klein {klein2.TotalMilliseconds:0} ms");
        Assert.Contains(gefuellt.Wege, w => w.Lager.Count > 0);
        Assert.True(uhr.Elapsed < Grenze(klein2), $"{uhr.Elapsed}, klein {klein2}");

        uhr.Restart();
        var klein = Frage(20m, new Zuschnittzeile(60m, 40m, 5000, TeileJeZuschnitt: 12)) with { Nutzung = Zuschnittnutzung.Fertigteil, AufmassMm = 3m, TeileabstandMm = 8m };
        Plan(klein);
        ausgabe.WriteLine($"Fertigteil 60 × 40, zwölf je Zuschnitt, drei Formate: {uhr.ElapsedMilliseconds} ms");

        static TimeSpan Grenze(TimeSpan klein) => (50 * klein) + TimeSpan.FromSeconds(1);
    }

    [Fact]
    public void Gleiche_Eingabe_ergibt_denselben_Plan()
    {
        var a = Frage(20m, new(505m, 305m, 14), new(410m, 220m, 9), new(730m, 118m, 21));
        static string Text(Zuschnittplan p) => System.Text.Json.JsonSerializer.Serialize(p);

        Assert.Equal(Text(Plan(a)), Text(Plan(a)));
    }

    private static readonly Gen<(Zuschnittanforderung Frage, Saegeangabe Saege)> Saegefall =
        from n in Gen.Choose(1, 3)
        from zeilen in (from l in Gen.Choose(60, 3200) from b in Gen.Choose(60, 1300) from m in Gen.Choose(1, 12) from d in Gen.Elements(true, true, false) select new Zuschnittzeile(l, b, m, d)).ArrayOf(n)
        from dicke in Gen.Elements(8m, 20m, 60m, 100m, 118m, 150m, 198m)
        from laenge in Gen.Elements(12250m, 6140m, 4140m)
        from fuellen in Gen.Elements(true, false)
        from schnitt in Gen.Elements<decimal?>(null, 2700m, 3200m, 4300m)
        from hoehe in Gen.Elements<decimal?>(null, 120m, 200m)
        from kg in Gen.Elements<decimal?>(null, 400m, 2500m)
        from anschlag in Gen.Elements<decimal?>(null, 2000m, 3100m, 4300m)
        from stufen in Gen.Choose(1, 4)
        from klemm in Gen.Elements(120m, 150m, 300m)
        select (Frage(dicke, zeilen) with { Hobeln = true, Auffuellen = fuellen, Formate = [new(laenge, 2080m, null, null, true)] },
            new Saegeangabe("6102", "Säge", hoehe, kg, new(schnitt, anschlag, 30m, stufen, klemm), true));

    /// <summary>Alle Grenzen der Säge auf einmal, gelesen an der fertigen Schnittfolge jedes angebotenen Wegs: auch Dicke und Gewicht der Platte.</summary>
    [Property(MaxTest = 150)]
    public Property Kein_angebotener_Weg_verletzt_eine_Grenze_der_Saege() => Prop.ForAll(Saegefall.ToArbitrary(), fall =>
    {
        var (frage, saege) = fall;
        var lager = Lager.Concat([Platte(frage.DickeMm!.Value, 2050m, 1020m), Platte(frage.DickeMm!.Value, 3050m, 1250m)]).ToArray();
        var plan = Plan(frage, Stamm(lager, saege), new Gewicht());
        Assert.All(plan.Wege, w =>
        {
            if (w.Ergebnis.Hindernis is not null)
            {
                Assert.Empty(w.Ergebnis.Plaene);
                Assert.False(w.Empfohlen);
                return;
            }
            Assert.True(plan.PlattendickeMm <= (saege.SchnitthoeheMm ?? decimal.MaxValue), $"{plan.PlattendickeMm} mm dick");
            Assert.True(w.LaengeMm * w.BreiteMm * plan.PlattendickeMm * 0.95m / 1_000_000m <= (saege.PlattenmasseKg ?? decimal.MaxValue), "zu schwer");
            Assert.All(w.Ergebnis.Plaene.SelectMany(p => p.Schnitte), s =>
            {
                Assert.True(s.LaengeMm <= (saege.Grenzen.SchnittlaengeMm ?? decimal.MaxValue), $"Schnitt {s.Nr}: {s.LaengeMm} mm lang");
                Assert.True(s.AnschlagMm <= (saege.Grenzen.AnschlagMm ?? decimal.MaxValue), $"Schnitt {s.Nr}: Anschlag {s.AnschlagMm} mm");
                Assert.True(s.HaltMm >= saege.Grenzen.KlemmrandMm, $"Schnitt {s.Nr}: {s.HaltMm} mm im Spanner");
                Assert.True(s.Stufe <= saege.Grenzen.Schnittstufen, $"Schnitt {s.Nr}: Stufe {s.Stufe}");
            });
        });
    });

    private sealed class Gewicht : IHalbzeugrechner
    {
        public IReadOnlyList<Zuschnittform> Formen => [];

        public Zuschnittgewicht Zuschnitt(string form, Artikelmasse masse, decimal dichteGcm3) =>
            new((masse.Laenge * masse.Breite * masse.Mass1 * dichteGcm3 / 1_000_000m) ?? 0m, "", new Dictionary<string, string>());
    }
}
