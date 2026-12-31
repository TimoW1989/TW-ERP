using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain.Verschnitt;
using TwErp.Testhilfen;
using Xunit.Abstractions;

namespace TwErp.Material.Tests;

/// <summary>Eigenschaften, die für jeden Plan gelten müssen. <see cref="Verschnittpruefung"/> sägt jeden Plan an einer gedachten Platte nach.</summary>
public class VerschnittEigenschaftsTests(ITestOutputHelper ausgabe)
{
    private static readonly Verschnittrechner Rechner = new();

    private static readonly Gen<Verschnittteil> Teil =
        from l in Gen.Choose(300, 15_000)
        from b in Gen.Choose(300, 9_000)
        from menge in Gen.Choose(1, 40)
        from drehen in Gen.Elements(true, false)
        select new Verschnittteil("", l / 10m, b / 10m, menge, drehen);

    private static readonly Gen<Verschnittplatte> Platte =
        from format in Gen.Elements((2050m, 1020m), (3050m, 1250m), (1120m, 1020m), (4140m, 2080m), (6140m, 2080m), (12_250m, 2080m))
        from rand in Gen.Elements(0m, 0m, 20m, 7.5m)
        from anzahl in Gen.Elements<int?>(null, null, 1, 3)
        select new Verschnittplatte(format.Item1, format.Item2, rand, anzahl);

    private static readonly Gen<Verschnittgrenzen?> Grenzen = Gen.OneOf(
        Gen.Constant<Verschnittgrenzen?>(null),
        from stufen in Gen.Choose(2, 4)
        from laenge in Gen.Elements<decimal?>(null, 4300m, 3100m)
        from anschlag in Gen.Elements<decimal?>(null, 1500m, 3000m)
        from klemmrand in Gen.Elements<decimal?>(null, 120m, 150m)
        select (Verschnittgrenzen?)new Verschnittgrenzen(laenge, anschlag, null, stufen, klemmrand));

    private static Gen<Verschnittauftrag> Auftrag(int teileHoechstens) =>
        from n in Gen.Choose(1, teileHoechstens)
        from teile in Teil.ArrayOf(n)
        from platte in Platte
        from fuge in Gen.Elements(3.2m, 5m, 7m)
        from grenzen in Grenzen
        select new Verschnittauftrag([.. teile.Select((t, i) => t with { Kennung = $"{i + 1}" })], platte, fuge, 150m, 500m, grenzen);

    [Property(MaxTest = 150)]
    public Property Jeder_Plan_laesst_sich_nachsaegen() => Prop.ForAll(Auftrag(5).ToArbitrary(), a =>
    {
        var e = Rechner.Rechnen(a);
        if (e.Hindernis is not null)
        {
            Assert.Empty(e.Plaene);
            return;
        }
        Assert.All(e.Plaene, p => Verschnittpruefung.Pruefen(p, a));
        Assert.All(e.Plaene.SelectMany(p => p.Schnitte), s => Assert.True(s.LaengeMm <= (a.Grenzen?.SchnittlaengeMm ?? decimal.MaxValue) && s.AnschlagMm <= (a.Grenzen?.AnschlagMm ?? decimal.MaxValue)));

        // Jede Zeile bekommt genau ihre Menge; nur bei begrenzter Plattenzahl darf etwas fehlen.
        var jeZeile = a.Teile.ToDictionary(t => t.Kennung, t => e.Plaene.Sum(p => p.Anzahl * p.Teile.Count(x => x.Kennung == t.Kennung)));
        Assert.All(a.Teile, t => Assert.True(jeZeile[t.Kennung] <= t.Menge));
        Assert.Equal(a.Teile.Sum(t => t.Menge), jeZeile.Values.Sum() + e.Fehlmenge);
        Assert.True(e.Fehlmenge == 0 || e.Platten == a.Platte.Anzahl);
        Assert.True(e.Fehlmenge > 0 || e.Platten >= e.Mindestplatten);
        Assert.Equal(e.Platten, e.Plaene.Sum(p => p.Anzahl));
        Assert.Equal(e.Platten * a.Platte.LaengeMm * a.Platte.BreiteMm, e.Flaechen.Einsatz);
    });

    /// <summary>Lagerplatten füllen nur: gleich viele Platten, je Platte genau dieselben Teile, keine Höchstzahl überschritten.</summary>
    [Property(MaxTest = 80)]
    public Property Auffuellen_nimmt_keinem_Teil_den_Platz() => Prop.ForAll(Auftrag(4).ToArbitrary(), Gen.Choose(1, 30).ToArbitrary(), (a, hoechstens) =>
    {
        var voll = a with { Lagerplatten = [new("L1", 2050m, 1020m, hoechstens), new("L2", 3050m, 1250m, 5), new("L3", 1000m, 500m, 3)] };
        var (ohne, mit) = (Rechner.Rechnen(a), Rechner.Rechnen(voll));

        Assert.All(mit.Plaene, p => Verschnittpruefung.Pruefen(p, voll));
        Assert.Equal((ohne.Hindernis, ohne.Platten, ohne.Fehlmenge, ohne.Mindestplatten, ohne.JePlatte), (mit.Hindernis, mit.Platten, mit.Fehlmenge, mit.Mindestplatten, mit.JePlatte));
        Assert.Equal((ohne.Flaechen.Einsatz, ohne.Flaechen.Teile, ohne.Flaechen.Rand), (mit.Flaechen.Einsatz, mit.Flaechen.Teile, mit.Flaechen.Rand));
        Assert.All(a.Teile, t => Assert.Equal(Zahl(ohne, t.Kennung), Zahl(mit, t.Kennung)));
        Assert.All(voll.Lagerplatten!, t => Assert.True(Zahl(mit, t.Kennung) <= t.Menge));

        static int Zahl(Verschnittergebnis e, string kennung) => e.Plaene.Sum(p => p.Anzahl * p.Teile.Count(t => t.Kennung == kennung));
    });

    /// <summary>Der Spanner nimmt höchstens Teile weg, nie kommen welche dazu. Das gilt auch für unbewiesene Zahlen, denn der Anwender sieht sie nebeneinander.</summary>
    [Property(MaxTest = 60)]
    public Property Mehr_Klemmrand_nie_mehr_Teile() => Prop.ForAll(Auftrag(1).ToArbitrary(), a => KlemmrandNimmtNurTeileWeg(a, 120m, 150m, 200m));

    /// <summary>
    /// Fall aus dem Zufallstest vom 30.12.2026: (12250 + 3,2) × (2080 + 3,2) ÷ (49,5 × 45,7) = 11.284 Teile. Über 10.000 nennt der Rechner keine Stückzahl, bei keinem Klemmrand.
    /// </summary>
    [Fact]
    public void Ohne_Stueckzahl_bleibt_sie_bei_jedem_Klemmrand_leer()
    {
        var a = new Verschnittauftrag([new("1", 46.3m, 42.5m, 25)], new(12_250m, 2080m), 3.2m, 150m, 500m);
        KlemmrandNimmtNurTeileWeg(a, 120m, 150m);
        Assert.All(new decimal?[] { null, 120m, 150m }, k =>
        {
            var e = Rechner.Rechnen(a with { Grenzen = new(KlemmrandMm: k) });
            Assert.Equal((null, 1, 0), (e.Hindernis, e.Platten, e.Fehlmenge));
            Assert.Null(e.JePlatte);
        });
    }

    /// <summary>
    /// Hier liegt die Schrittgrenze der Suche zwischen zwei Klemmrändern: Mit 200 mm wurde die dritte Schnittstufe noch fertig (1.045 Teile), mit 150 mm nicht mehr (1.032).
    /// </summary>
    [Fact]
    public void Schrittgrenze_greift_bei_jedem_Klemmrand_gleich() =>
        KlemmrandNimmtNurTeileWeg(new([new("1", 201m, 36.8m, 25)], new(4140m, 2080m), 3.2m, 150m, 500m), 120m, 150m, 200m);

    /// <summary>Vergleicht die Stückzahl je Platte ohne Klemmrand und mit jedem der aufsteigenden Klemmränder.</summary>
    private static void KlemmrandNimmtNurTeileWeg(Verschnittauftrag a, params decimal[] klemmraender)
    {
        var (t, p, f) = (a.Teile[0], a.Platte, a.FugeMm);
        List<(string Rand, int? Stueck, string Zahl)> reihe = [.. klemmraender.Select(k => (decimal?)k).Prepend(null).Select(k =>
        {
            var e = Rechner.Rechnen(a with { Grenzen = (a.Grenzen ?? new()) with { KlemmrandMm = k }, Platte = p with { Anzahl = null } });
            int? stueck = e.Hindernis is not null ? 0 : e.JePlatte?.Hoechstens;
            return (k is null ? "ohne" : $"{k} mm", stueck, e.Hindernis is not null ? "0 (Hindernis)" : e.JePlatte is { } s ? $"{s.Hoechstens} ({(s.Bewiesen ? "bewiesen" : "unbewiesen")})" : "keine Zahl");
        })];
        var fall = $"Teil {t.LaengeMm} × {t.BreiteMm}{(t.Drehen ? "" : ", nicht drehen")}, Platte {p.LaengeMm} × {p.BreiteMm}, Besäumrand {p.BesaeumrandMm}, Fuge {f}, Klemmrand "
            + string.Join(", ", reihe.Select(r => $"{r.Rand}: {r.Zahl}"));

        // Eine Zahl fehlt nur, wenn nach der Fläche mehr als 10.000 Teile auf die Platte gehen. Ein Vergleich mit einer fehlenden Zahl wäre immer falsch.
        var zuViele = decimal.Floor((p.LaengeMm - (2 * p.BesaeumrandMm) + f) * (p.BreiteMm - (2 * p.BesaeumrandMm) + f) / ((t.LaengeMm + f) * (t.BreiteMm + f))) > 10_000;
        Assert.True(reihe.TrueForAll(r => r.Stueck is null == zuViele || (zuViele && r.Stueck == 0)), $"Zahl fehlt oder ist zu viel. {fall}");
        Assert.True(zuViele || reihe.Zip(reihe.Skip(1)).All(x => x.Second.Stueck <= x.First.Stueck), $"Mehr Klemmrand, mehr Teile. {fall}");
    }

    [Property(MaxTest = 60)]
    public Property Reihenfolge_der_Zeilen_aendert_nichts() => Prop.ForAll(Auftrag(5).ToArbitrary(), a =>
        Bild(Rechner.Rechnen(a)) == Bild(Rechner.Rechnen(a with { Teile = [.. a.Teile.Reverse()] })));

    [Property(MaxTest = 60)]
    public Property Zweimal_gerechnet_ergibt_dasselbe() => Prop.ForAll(Auftrag(4).ToArbitrary(), a => Bild(Rechner.Rechnen(a)) == Bild(Rechner.Rechnen(a)));

    [Property(MaxTest = 80)]
    public Property Stueckzahl_je_Platte_ist_plausibel() => Prop.ForAll(Auftrag(1).ToArbitrary(), auftrag =>
    {
        var a = auftrag with { Grenzen = null, Platte = auftrag.Platte with { Anzahl = null } };
        var t = a.Teile[0];
        // Nur bewiesene Zahlen lassen sich vergleichen; ohne Beweis null, dann ist jeder Vergleich erfüllt.
        int? Stueck(Verschnittauftrag x) => Rechner.Rechnen(x) is var e && e.Hindernis is not null ? 0 : e.JePlatte is { Bewiesen: true } s ? s.Hoechstens : null;
        static bool Hoechstens(int? a, int? b) => a is null || b is null || a <= b;
        var hier = Stueck(a);
        var f = a.FugeMm;
        var (l, b) = (a.Platte.LaengeMm - (2 * a.Platte.BesaeumrandMm), a.Platte.BreiteMm - (2 * a.Platte.BesaeumrandMm));

        Assert.True((hier ?? 0) <= (l + f) * (b + f) / ((t.LaengeMm + f) * (t.BreiteMm + f)));
        Assert.True(Hoechstens(Stueck(a with { FugeMm = f + 1m }), hier));
        Assert.True(Hoechstens(Stueck(a with { Platte = a.Platte with { BesaeumrandMm = a.Platte.BesaeumrandMm + 5m } }), hier));
        Assert.True(Hoechstens(Stueck(a with { Teile = [t with { Drehen = false }] }), Stueck(a with { Teile = [t with { Drehen = true }] })));
        Assert.True(Hoechstens(Stueck(a with { Grenzen = new(Schnittstufen: 2) }), hier));
        Assert.True(Hoechstens(hier, Stueck(a with { Grenzen = new(Schnittstufen: 4) })));
        if (Rechner.Rechnen(a).JePlatte is { } s)
        {
            Assert.True(Math.Max(s.Gerade, s.Gedreht) <= s.Hoechstens);
        }
    });

    /// <summary>
    /// Gegenprobe mit einem zweiten, einfachen Verfahren: alle durchgehenden Schnitte an jeder Millimeterstelle, ohne Grenze der Stufen, auf kleinen Rechtecken.
    /// </summary>
    [Property(MaxTest = 60)]
    public Property Stueckzahl_wie_bei_der_Suche_an_jeder_Stelle() => Prop.ForAll(
        (from w in Gen.Choose(30, 90) from h in Gen.Choose(30, 90) from l in Gen.Choose(10, 35) from b in Gen.Choose(10, 35) from f in Gen.Choose(1, 3) select (w, h, l, b, f)).ToArbitrary(), x =>
    {
        var (w, h, l, b, f) = x;
        var bekannt = new Dictionary<(int, int), int>();
        int Suche(int p, int q)
        {
            if (p <= 0 || q <= 0 || !((l <= p && b <= q) || (b <= p && l <= q)))
            {
                return 0;
            }
            if (bekannt.TryGetValue((p, q), out var schon))
            {
                return schon;
            }
            var bestes = 1;
            for (var c = 1; c < p; c++)
            {
                bestes = Math.Max(bestes, Suche(c, q) + Suche(p - c - f, q));
            }
            for (var c = 1; c < q; c++)
            {
                bestes = Math.Max(bestes, Suche(p, c) + Suche(p, q - c - f));
            }
            return bekannt[(p, q)] = bestes;
        }
        var soll = Suche(w, h);
        var e = Rechner.Rechnen(new([new("1", l, b, 1)], new(w, h), f, 5m, 5m, new(Schnittstufen: 5)));
        return soll == 0 ? e.Hindernis is not null : e.JePlatte == new Stueckzahl(soll, e.JePlatte!.Gerade, e.JePlatte.Gedreht, true);
    });

    /// <summary>Auch ungünstige Eingaben bleiben im Rahmen: Die Schrittgrenze greift, bevor jemand wartet. Gemessen an <see cref="Einfach"/>.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(30)]
    public void Laufzeit_bleibt_begrenzt(int zeilen)
    {
        var teile = Enumerable.Range(0, zeilen).Select(i => new Verschnittteil($"{i}", 120.5m + (i * 37m), 61.3m + (i * 19m), 40)).ToList();
        Verschnittergebnis? e = null;
        Laufzeitvergleich.Hoechstens($"{zeilen} Maße", 4, 40, Einfach, () => e = Rechner.Rechnen(new(teile, new(12_250m, 2080m), 5m, 150m, 500m, new(Schnittstufen: 4))), ausgabe);
        ausgabe.WriteLine($"{e!.Platten} Platten, mindestens {e.Mindestplatten}, {e.Flaechen.Teile / e.Flaechen.Einsatz:P1}, bewiesen {e.JePlatte?.Bewiesen}");

        Assert.Equal(0, e.Fehlmenge);
    }

    /// <summary>Ein Maß, das vollständig durchgerechnet ist, bevor eine Schrittgrenze greift: Maß für das Tempo des Rechners, das von der Grenze nicht abhängt.</summary>
    private static void Einfach() => Rechner.Rechnen(new([new("1", 505m, 305m, 100)], new(6100m, 2080m), 5m, 150m, 500m));

    /// <summary>Lange Ketten aus kleinen Teilen verschachteln die Suche tief; ein Stapelüberlauf risse den ganzen Server mit.</summary>
    [Fact]
    public void Lange_schmale_Platte_mit_kleinen_Teilen()
    {
        var a = new Verschnittauftrag([new("1", 10.1m, 10m, 100_000)], new(20_000m, 40m), 0.1m, 150m, 500m, new(Schnittstufen: 5));
        Verschnittpruefung.Pruefen(Rechner.Rechnen(a).Plaene[0], a);
        var b = new Verschnittauftrag([new("1", 10.1m, 10m, 900), new("2", 11.3m, 10m, 900)], new(20_000m, 40m), 0.1m, 150m, 500m, new(Schnittstufen: 5));
        Verschnittpruefung.Pruefen(Rechner.Rechnen(b).Plaene[0], b);
    }

    [Fact]
    public void Abbruch_beendet_die_Rechnung()
    {
        using var quelle = new CancellationTokenSource();
        quelle.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => Rechner.Rechnen(new([new("1", 60m, 40m, 500), new("2", 90m, 70m, 500)], new(6100m, 2080m), 5m, 150m, 500m), quelle.Token));
    }

    [Fact]
    public void Laufzeit_ueblicher_Aufgaben()
    {
        foreach (var (name, a) in new (string, Verschnittauftrag)[]
        {
            ("505 × 305, 30 Stück, 2050 × 1020", new([new("1", 505m, 305m, 30)], new(2050m, 1020m), 5m, 150m, 500m)),
            ("505 × 305, 100 Stück, 6100 × 2080", new([new("1", 505m, 305m, 100)], new(6100m, 2080m), 5m, 150m, 500m)),
            ("60 × 40, 5000 Stück, 6100 × 2080", new([new("1", 60m, 40m, 5000)], new(6100m, 2080m), 5m, 150m, 500m)),
            ("fünf Maße, 60 Stück, 3050 × 1250", new([new("1", 1000m, 600m, 8), new("2", 400m, 300m, 20), new("3", 750m, 220m, 12), new("4", 180m, 180m, 10), new("5", 1500m, 90m, 10)], new(3050m, 1250m), 5m, 150m, 500m)),
        })
        {
            Verschnittergebnis? e = null;
            Laufzeitvergleich.Hoechstens(name, 4, 100, Einfach, () => e = Rechner.Rechnen(a), ausgabe);
            ausgabe.WriteLine($"{e!.Platten} Platten (mindestens {e.Mindestplatten}), {e.Flaechen.Teile / e.Flaechen.Einsatz:P1}");
        }
    }

    private static string Bild(Verschnittergebnis e) => e.Hindernis is not null
        ? "Hindernis"
        : string.Join('|', e.Plaene.GroupBy(p => string.Join(' ', p.Teile.Select(t => $"{t.X};{t.Y};{t.Laenge};{t.Breite}")) + string.Join(' ', p.Schnitte.Select(s => s with { Nr = 0 })))
            .Select(g => $"{g.Sum(p => p.Anzahl)}×{g.Key}"));
}
