using TwErp.Material.Contracts;
using TwErp.Material.Domain.Verschnitt;

namespace TwErp.Material.Tests;

/// <summary>
/// Sollwerte aus dem Konzept Verschnittplan, Abschnitt 6, von Hand gerechnet und durch eine unabhängige vollständige Suche bestätigt. Rechenhilfe: Teil und Platte
/// je um die Fuge vergrößern (505 × 305 bei 5 mm: 510 × 310 auf 2055 × 1025).
/// </summary>
public class VerschnittTests
{
    private static readonly Verschnittrechner Rechner = new();

    internal static Verschnittauftrag Auftrag(decimal l, decimal b, decimal fuge, params Verschnittteil[] teile) => new(teile, new(l, b), fuge, 150m, 500m);

    private static Verschnittteil Teil(int menge, decimal l = 505m, decimal b = 305m, bool drehen = true, string kennung = "1") => new(kennung, l, b, menge, drehen);

    private static Verschnittergebnis Rechnen(Verschnittauftrag a)
    {
        var e = Rechner.Rechnen(a);
        Assert.Null(e.Hindernis);
        foreach (var p in e.Plaene)
        {
            Verschnittpruefung.Pruefen(p, a);
        }
        return e;
    }

    // 1: gerade 2055÷510 = 4 × 1025÷310 = 3; gedreht 6 × 2; gemischt nicht mehr. 2: gerade 5 × 4, gemischt 5 Spalten + 1 gedrehte = 22.
    // 3: gedreht 19 × 4 = 76, gemischt 18 × 4 + 6 = 78. 11: 10 × 5 = 50 bei 5 mm (geht in der Breite genau auf), 9 × 4 = 36 bei 7 mm.
    [Theory]
    [InlineData(2050, 1020, 5, 505, 305, 12, 12, 12, 88.39)]
    [InlineData(2050, 1020, 7, 505, 305, 12, 12, 12, 88.39)]
    [InlineData(3050, 1250, 5, 505, 305, 22, 20, 18, 88.88)]
    [InlineData(6100, 2080, 5, 505, 305, 78, 66, 76, 94.69)]
    [InlineData(2050, 1020, 5, 200, 200, 50, 50, 50, 95.65)]
    [InlineData(2050, 1020, 7, 200, 200, 36, 36, 36, 68.87)]
    public void Groesste_Stueckzahl(int l, int b, int fuge, int tl, int tb, int hoechstens, int gerade, int gedreht, double ausbeute)
    {
        var e = Rechnen(Auftrag(l, b, fuge, Teil(hoechstens, tl, tb)));

        Assert.Equal(new Stueckzahl(hoechstens, gerade, gedreht, true), e.JePlatte);
        Assert.Equal((1, 1, true), (e.Platten, e.Mindestplatten, e.Bestmoeglich));
        Assert.Equal((decimal)ausbeute, decimal.Round(e.Flaechen.Teile / e.Flaechen.Einsatz * 100m, 2));
    }

    [Fact]
    public void Nur_gerade_ohne_Drehen()
    {
        Assert.Equal(new Stueckzahl(20, 20, 0, true), Rechnen(Auftrag(3050m, 1250m, 5m, Teil(20, drehen: false))).JePlatte);
        Assert.Equal(new Stueckzahl(66, 66, 0, true), Rechnen(Auftrag(6100m, 2080m, 5m, Teil(66, drehen: false))).JePlatte);
    }

    /// <summary>Beispiel 1b: gedreht 6 × 305 + 6 × 5 = 1860, Rest 190 × 1020 = 193.800 mm²; Abfall nur Fugen: 6 × 5 × 1020 + 12 × 5 × 305 = 48.900 mm²; 6 + 12 Schnitte.</summary>
    [Fact]
    public void Bei_gleicher_Stueckzahl_gewinnt_der_brauchbare_Rest()
    {
        var e = Rechnen(Auftrag(2050m, 1020m, 5m, Teil(12)));

        var plan = Assert.Single(e.Plaene);
        var rest = Assert.Single(plan.Reste, r => r.Verwertbar);
        Assert.Equal((190m, 1020m), (rest.Laenge, rest.Breite));
        Assert.Equal(new Flaechenbilanz(2_091_000m, 1_848_300m, 193_800m, 48_900m, 48_900m), plan.Flaechen);
        Assert.Equal((18, 2), (plan.Schnitte.Count, plan.Schnittstufen));
        Assert.All(plan.Schnitte.Take(6), s => Assert.Equal((Schnittart.Quer, 305m, 1020m, "Platte"), (s.Art, s.AnschlagMm, s.LaengeMm, s.Stueck)));
        Assert.All(plan.Schnitte.Skip(6), s => Assert.Equal((Schnittart.Laengs, 505m, 305m), (s.Art, s.AnschlagMm, s.LaengeMm)));
    }

    /// <summary>Beispiel 2: Rest 3055 − 2860 − 5 = 190 breit, 190 × 1250 = 237.500 mm².</summary>
    [Fact]
    public void Gemischte_Ausrichtung_auf_3050_mal_1250()
    {
        var e = Rechnen(Auftrag(3050m, 1250m, 5m, Teil(22)));

        Assert.Equal(237_500m, e.Flaechen.Reste);
        Assert.Equal(186_450m, e.Flaechen.Abfall);
        Assert.Equal(2, Assert.Single(e.Plaene).Schnittstufen);
    }

    /// <summary>Beispiel 4: 20 mm Rand je Seite, 6065÷310 = 19, 2045÷510 = 4.</summary>
    [Fact]
    public void Besaeumte_Pressplatte()
    {
        var a = Auftrag(6100m, 2080m, 5m, Teil(76)) with { Platte = new(6100m, 2080m, 20m) };
        var e = Rechnen(a);

        Assert.Equal((76, 1), (e.JePlatte!.Hoechstens, e.Platten));
        Assert.Equal(92.26m, decimal.Round(e.Flaechen.Teile / e.Flaechen.Einsatz * 100m, 2));
        Assert.Equal([6100m, 6100m, 2040m, 2040m], e.Plaene[0].Schnitte.Take(4).Select(s => s.LaengeMm));
        Assert.All(e.Plaene[0].Schnitte.Take(4), s => Assert.Equal(Schnittart.Besaeumen, s.Art));
    }

    /// <summary>Beispiel 5: A 12 + 12 + 6 mit Rest 1120 × 1020, Abfall 122.250 mm²; B 22 + 8 mit Rest 2030 × 1250, Abfall 229.250 mm².</summary>
    [Fact]
    public void Dreissig_Stueck_auf_zwei_Formaten()
    {
        var a = Rechnen(Auftrag(2050m, 1020m, 5m, Teil(30)));
        Assert.Equal((3, 3, true), (a.Platten, a.Mindestplatten, a.Bestmoeglich));
        Assert.Equal([2, 1], a.Plaene.Select(p => p.Anzahl));
        Assert.Contains(a.Plaene[1].Reste, r => (r.Laenge, r.Breite) == (1120m, 1020m));
        Assert.Equal((1_530_000m, 122_250m), (a.Flaechen.Reste, a.Flaechen.Abfall));

        var b = Rechnen(Auftrag(3050m, 1250m, 5m, Teil(30)));
        Assert.Equal((2, 2, true), (b.Platten, b.Mindestplatten, b.Bestmoeglich));
        Assert.Contains(b.Plaene[1].Reste, r => (r.Laenge, r.Breite) == (2030m, 1250m));
        Assert.Equal((2_775_000m, 229_250m), (b.Flaechen.Reste, b.Flaechen.Abfall));
    }

    /// <summary>Beispiel 6: 1125÷310 = 3 Spalten, 1025÷510 = 2 → 6 Plätze für 5 Teile; von Hand Reste 190 × 1020 und 305 × 510 (349.350 mm²). Reihenweise bleiben
    /// 190 × 505 und 500 × 505 (348.450 mm²): gleich viel in ganzen Prozent, aber der größere Einzelrest, also dieser Plan.</summary>
    [Fact]
    public void Fuenf_Stueck_aus_einem_Rest()
    {
        var a = Auftrag(1120m, 1020m, 5m, Teil(5)) with { Platte = new(1120m, 1020m, 0m, 1) };
        var e = Rechnen(a);

        Assert.Equal((1, 0, 6), (e.Platten, e.Fehlmenge, e.JePlatte!.Hoechstens));
        Assert.Equal([(190m, 505m), (500m, 505m)], e.Plaene[0].Reste.Where(r => r.Verwertbar).Select(r => (r.Laenge, r.Breite)).Order());
    }

    [Fact]
    public void Zu_wenig_Platten_ergibt_eine_Fehlmenge()
    {
        var e = Rechnen(Auftrag(1120m, 1020m, 5m, Teil(30)) with { Platte = new(1120m, 1020m, 0m, 1) });

        Assert.Equal((1, 24, false), (e.Platten, e.Fehlmenge, e.Bestmoeglich));
    }

    /// <summary>Beispiel 7: oben zwei große, darunter 415 mm hoch sechs kleine gedreht (6 × 305 = 1830 ≤ 2055).</summary>
    [Fact]
    public void Kleine_Teile_fuellen_die_Luecke_der_grossen()
    {
        var a = Auftrag(2050m, 1020m, 5m, Teil(2, 1000m, 600m, kennung: "gross"), Teil(6, 400m, 300m, kennung: "klein"));
        var e = Rechnen(a);

        Assert.Equal((1, true), (e.Platten, e.Bestmoeglich));
        Assert.Equal(91.82m, decimal.Round(e.Flaechen.Teile / e.Flaechen.Einsatz * 100m, 2));
        Assert.Equal((2, 6), (e.Plaene[0].Teile.Count(t => t.Kennung == "gross"), e.Plaene[0].Teile.Count(t => t.Kennung == "klein")));
    }

    /// <summary>Beispiel 8: 120 mm dick, Fuge 7, 4060 × 2040 nutzbar: 48 Stück mit vier Schnittstufen, 47 mit zwei; mit 5 mm wären es 52.</summary>
    [Theory]
    [InlineData(7, 4, 48)]
    [InlineData(7, 2, 47)]
    [InlineData(5, 4, 52)]
    public void Dicke_Platte_und_Schnittstufen(int fuge, int stufen, int stueck)
    {
        var a = Auftrag(4100m, 2080m, fuge, Teil(stueck)) with { Platte = new(4100m, 2080m, 20m), Grenzen = new(Schnittstufen: stufen) };

        Assert.Equal((stueck, true), (Rechnen(a).JePlatte!.Hoechstens, Rechnen(a).JePlatte!.Bewiesen));
    }

    /// <summary>Beispiel 11: 5 × 200 + 4 × 5 = 1020, in der Breite bleibt nichts übrig.</summary>
    [Fact]
    public void Passt_nur_ganz_genau()
    {
        var plan = Rechnen(Auftrag(2050m, 1020m, 5m, Teil(50, 200m, 200m))).Plaene[0];

        Assert.Equal((5m, 0m), (plan.LuftLaengeMm, plan.LuftBreiteMm));
    }

    [Fact]
    public void Gleiches_Mass_aus_zwei_Zeilen_behaelt_seine_Herkunft()
    {
        var e = Rechnen(Auftrag(2050m, 1020m, 5m, Teil(20, kennung: "a"), Teil(16, 305m, 505m, kennung: "b")));

        Assert.Equal((3, 3), (e.Platten, e.Mindestplatten));
        Assert.Equal((20, 16), (Zahl(e, "a"), Zahl(e, "b")));
        // Platte 1 nur a, Platte 2 gemischt, Platte 3 nur b: drei verschiedene Pläne.
        Assert.Equal([1, 1, 1], e.Plaene.Select(p => p.Anzahl));

        static int Zahl(Verschnittergebnis e, string kennung) => e.Plaene.Sum(p => p.Anzahl * p.Teile.Count(t => t.Kennung == kennung));
    }

    [Fact]
    public void Grenzen_der_Saege()
    {
        var a = Auftrag(6100m, 2080m, 5m, Teil(10));
        Assert.Contains("schneidet höchstens 1.500 mm", Rechner.Rechnen(a with { Grenzen = new(SchnittlaengeMm: 1500m) }).Hindernis);
        Assert.Contains("kleinste Teil", Rechner.Rechnen(a with { Grenzen = new(TeilMinMm: 400m) }).Hindernis);
        Assert.Contains("Besäumen", Rechner.Rechnen(a with { Grenzen = new(SchnittlaengeMm: 4200m), Platte = new(6100m, 2080m, 20m) }).Hindernis);
        Assert.Contains("größer als die Platte", Rechner.Rechnen(Auftrag(2050m, 1020m, 5m, Teil(1, 2100m, 300m))).Hindernis);
        Assert.Contains("gedreht würde er passen", Rechner.Rechnen(Auftrag(2050m, 1020m, 5m, Teil(1, 300m, 1500m, drehen: false))).Hindernis);
        Assert.Contains("Besäumrand", Rechner.Rechnen(a with { Platte = new(6100m, 200m, 100m) }).Hindernis);

        // Länger als der längste Schnitt: Der erste Schnitt geht quer.
        var plan = Rechnen(a with { Grenzen = new(SchnittlaengeMm: 4200m) }).Plaene[0];
        Assert.Equal(Schnittart.Quer, plan.Schnitte[0].Art);
        Assert.All(plan.Schnitte, s => Assert.True(s.LaengeMm <= 4200m));

        var knapp = Rechnen(a with { Grenzen = new(AnschlagMm: 700m) }).Plaene[0];
        Assert.All(knapp.Schnitte, s => Assert.True(s.AnschlagMm <= 700m));
    }

    [Fact]
    public void Eingaben_werden_am_Feld_gemeldet()
    {
        var f = Rechner.Pruefen(new([new("1", 0m, 305.55m, 0)], new(2050m, 1020m, -1m, 0), 0m, 150m, 500m, new(Schnittstufen: 9)));

        Assert.Equal(["fugeMm", "grenzen.schnittstufen", "platte.anzahl", "platte.besaeumrandMm", "teile[0].breiteMm", "teile[0].laengeMm", "teile[0].menge"], f.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("Schnittfuge: 0,1 bis 20 mm, höchstens eine Nachkommastelle.", f["fugeMm"]);
        Assert.Contains("Mindestens einen", Rechner.Pruefen(Auftrag(2050m, 1020m, 5m))["teile"]);
        Assert.Throws<ArgumentException>(() => Rechner.Rechnen(Auftrag(2050m, 1020m, 0m, Teil(1))));
        Assert.Contains("höchstens 2.000", Rechner.Rechnen(Auftrag(2050m, 1020m, 5m, Teil(100_000))).Hindernis);
    }
}
