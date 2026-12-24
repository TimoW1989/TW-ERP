using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain.Verschnitt;

namespace TwErp.Material.Tests;

/// <summary>Grundregel: Kein Schnitt des fertigen Plans ist länger als die Säge kann, und jeder hält das Klemmmaß ein, ob Teilen, Besäumen oder Zuschnitt.</summary>
public class SaegbarkeitTests
{
    private static readonly Verschnittrechner Rechner = new();

    /// <summary>Wie die beiden Beispielsägen 6101 und 6102.</summary>
    private static readonly Verschnittgrenzen Klein = new(3200m, 3100m, 30m, 3, 120m);
    private static readonly Verschnittgrenzen Gross = new(4300m, 4300m, 30m, 3, 150m);

    private static Verschnittauftrag Pressplatte(decimal laenge, Verschnittgrenzen saege, params Verschnittteil[] teile) => new(teile, new(laenge, 2080m, 15m), 5m, 150m, 500m, saege);

    private static readonly Verschnittteil[] Lager = [new("L1", 2050m, 1020m, 100_000), new("L2", 3050m, 1250m, 100_000)];

    private static Verschnittergebnis Pruefen(Verschnittauftrag a)
    {
        var e = Rechner.Rechnen(a);
        Assert.Null(e.Hindernis);
        Assert.All(e.Plaene, p => Einhalten(p, a));
        return e;
    }

    private static void Einhalten(Plattenplan p, Verschnittauftrag a)
    {
        var g = a.Grenzen!;
        Assert.All(p.Schnitte, s =>
        {
            Assert.True(s.LaengeMm <= (g.SchnittlaengeMm ?? decimal.MaxValue), $"Schnitt {s.Nr} ({s.Stueck}, {s.Art}): {s.LaengeMm} mm lang, die Säge kann {g.SchnittlaengeMm}.");
            Assert.True(s.AnschlagMm <= (g.AnschlagMm ?? decimal.MaxValue), $"Schnitt {s.Nr}: Anschlag {s.AnschlagMm}.");
            Assert.True(s.HaltMm >= (g.KlemmrandMm ?? 0m), $"Schnitt {s.Nr}: nur {s.HaltMm} mm im Spanner.");
            Assert.True(s.Stufe <= (g.Schnittstufen ?? 3), $"Schnitt {s.Nr}: Stufe {s.Stufe}.");
        });
        Verschnittpruefung.Pruefen(p, a);
    }

    [Fact]
    public void Aufgefuellte_12_m_Pressplatte_wird_erst_auf_saegbare_Laengen_geteilt()
    {
        var e = Pruefen(Pressplatte(12250m, Gross, new Verschnittteil("1", 1000m, 500m, 3)) with { Lagerplatten = Lager });
        Assert.Equal((1, 3), (e.Platten, e.Plaene[0].Teile.Count(t => !t.Lager)));
    }

    /// <summary>
    /// Stückzahl je Pressplatte 2080 breit, 15 mm Rand, 5 mm Fuge, auf beiden Sägen gleich: Teilen vor dem Besäumen kostet nichts. Aufgefüllt neben 3 × 1000 × 500 gehen Platten
    /// 2050 × 1020 dazu.
    /// </summary>
    [Theory]
    [InlineData(12250, 11, 4, 10)]
    [InlineData(6140, 5, 2, 4)]
    [InlineData(4140, 4, 1, 3)]
    public void Stueckzahlen_bleiben_auf_beiden_Saegen(int laenge, int klein, int gross, int dazu)
    {
        foreach (var saege in new[] { Klein, Gross })
        {
            Assert.Equal(klein, Pruefen(Pressplatte(laenge, saege, new Verschnittteil("1", 2050m, 1020m, 100))).JePlatte!.Hoechstens);
            Assert.Equal(gross, Pruefen(Pressplatte(laenge, saege, new Verschnittteil("1", 3050m, 1250m, 100))).JePlatte!.Hoechstens);
            var e = Pruefen(Pressplatte(laenge, saege, new Verschnittteil("1", 1000m, 500m, 3)) with { Lagerplatten = Lager });
            Assert.Equal((1, dazu), (e.Platten, e.Plaene[0].Teile.Count(t => t is { Lager: true, Kennung: "L1" })));
        }
    }

    /// <summary>4140 × 2080 mit 15 mm Rand und 5 mm Fuge: Eingestellt werden 10 mm, mit der Fuge fallen 15 weg; 2080 − 15 = 2065, nach dem Wenden 2065 − 15 = 2050 bleiben stehen.</summary>
    [Fact]
    public void Beim_Besaeumen_misst_der_Anschlag_wie_sonst_das_Stueck_das_abfaellt()
    {
        var schnitte = Pruefen(Pressplatte(4140m, Gross, new Verschnittteil("1", 2050m, 1020m, 4))).Plaene[0].Schnitte.Take(3).ToList();

        Assert.Equal([(10m, 2065m), (10m, 2050m), (10m, 4125m)], schnitte.Select(s => (s.AnschlagMm, s.HaltMm)));
        Assert.Equal([(4140m, 2080m), (4140m, 2065m), (4140m, 2050m)], schnitte.Select(s => (s.StueckLaengeMm, s.StueckBreiteMm)));
        Assert.Equal([null, Klemmseite.Unten, Klemmseite.Oben], schnitte.Select(s => s.Lage));
    }

    /// <summary>Der Rest der langen Pressplatte fällt vor dem Besäumen ab: Er liegt 2080 breit im Lager, nutzbar sind 2050.</summary>
    [Fact]
    public void Nicht_besaeumter_Rest_nennt_sein_echtes_Mass()
    {
        var rest = Assert.Single(Pruefen(Pressplatte(12250m, Gross, new Verschnittteil("1", 4000m, 2050m, 1))).Plaene[0].Reste, r => r.RohBreite != r.Breite);

        Assert.Equal((2080m, 2050m, true), (rest.RohBreite, rest.Breite, rest.Verwertbar));
    }

    /// <summary>Die Probe liest die fertige Schnittfolge: Dieselbe Folge fällt durch, sobald die Säge weniger kann oder eine Zeile nicht stimmt.</summary>
    [Fact]
    public void Probe_findet_jeden_Verstoss_in_der_fertigen_Schnittfolge()
    {
        var plan = Pruefen(Pressplatte(12250m, Gross, new Verschnittteil("1", 1000m, 500m, 3)) with { Lagerplatten = Lager }).Plaene[0];
        var roh = new Rohplatte(122500, 20800, 150, 43000);
        string? Probe(Plattenplan p, int schnitt = 43000, int anschlag = 43000, int stufen = 3, int klemm = 1500) =>
            Saegeprobe.Verstoss(p, new Suchrahmen(122200, 20500, 50, 1500, 5000, schnitt, anschlag, stufen, klemm), roh);

        Assert.Null(Probe(plan));
        Assert.Contains("die Säge schneidet höchstens", Probe(plan, schnitt: 20000), StringComparison.Ordinal);
        Assert.Contains("am Anschlag", Probe(plan, anschlag: 5000), StringComparison.Ordinal);
        Assert.Contains("im Spanner", Probe(plan, klemm: 15000), StringComparison.Ordinal);
        Assert.Contains("Schnittstufen", Probe(plan, stufen: 1), StringComparison.Ordinal);
        Assert.NotNull(Probe(plan with { Schnitte = [.. plan.Schnitte.Skip(1)] }));
        Assert.Contains("nicht alle Teile", Probe(plan with { Schnitte = [.. plan.Schnitte.SkipLast(1)] }), StringComparison.Ordinal);
    }

    private static readonly Gen<Verschnittauftrag> Auftrag =
        from n in Gen.Choose(1, 4)
        from teile in (from l in Gen.Choose(300, 42_000) from b in Gen.Choose(300, 20_500) from m in Gen.Choose(1, 25) from d in Gen.Elements(true, true, false) select new Verschnittteil("", l / 10m, b / 10m, m, d)).ArrayOf(n)
        from klein in Gen.Elements(true, false)
        from laenge in Gen.Elements(12250m, 6140m, 4140m, 3050m, 2050m)
        from breite in Gen.Elements(2080m, 1250m, 1020m, 2600m)
        from rand in Gen.Elements(0m, 3m, 5m, 15m, 15m, 17.5m, 40m)
        from fuge in Gen.Elements(3.2m, 5m, 7m)
        from schnitt in Gen.Elements<decimal?>(null, 2700m, 3200m, 3200m, 4300m, 4300m, 6110m)
        from anschlag in Gen.Elements<decimal?>(null, 1300m, 2000m, 3100m, 4300m)
        from stufen in Gen.Choose(1, 5)
        from klemm in Gen.Elements<decimal?>(null, 120m, 150m, 400m)
        from fuellen in Gen.Elements(true, true, false)
        from anzahl in Gen.Elements<int?>(null, null, 1, 2)
        select new Verschnittauftrag([.. teile.Select((t, i) => t with { Kennung = $"{i + 1}", LaengeMm = klein ? Math.Max(30m, decimal.Round(t.LaengeMm / 8m, 1)) : t.LaengeMm, BreiteMm = klein ? Math.Max(30m, decimal.Round(t.BreiteMm / 6m, 1)) : t.BreiteMm })],
            new(laenge, breite, rand, anzahl), fuge, 150m, 500m, new(schnitt, anschlag, 30m, stufen, klemm), fuellen ? Lager : null);

    [Property(MaxTest = 400)]
    public Property Kein_Schnitt_verletzt_eine_Grenze_der_Saege() => Prop.ForAll(Auftrag.ToArbitrary(), a =>
    {
        var e = Rechner.Rechnen(a);
        Assert.Equal(e.Hindernis is null, e.Plaene.Count > 0);
        Assert.DoesNotContain(Verschnittrechner.NichtSaegbar, e.Hindernis ?? "", StringComparison.Ordinal);
        Assert.All(e.Plaene, p => Einhalten(p, a));
    });
}
