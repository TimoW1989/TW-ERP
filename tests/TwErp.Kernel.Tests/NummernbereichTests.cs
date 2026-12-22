using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Nummern;

namespace TwErp.Kernel.Tests;

/// <summary>Bereiche der Nummernkreise: Grenzen, Füllgrad, Warnung, Pflege (SNRO).</summary>
public class NummernbereichTests
{
    private static readonly NummernkreisDefinition Platten = new("material.artikel.eigenhalbzeug", "Artikel Eigenhalbzeug", "{N}", 30_000_001, 39_999_999);

    private static Nummernkreisstand Stand(long letzter, long? von = null, long? bis = null, int schwelle = 90) => Nummernbereiche.Stand(Platten, null, von, bis, letzter, schwelle, 0);

    [Fact]
    public void Erste_Nummer_ist_Von_letzte_ist_Bis_danach_keine()
    {
        Assert.Equal(30_000_001, Nummernbereiche.Naechste(0, 30_000_001, 39_999_999));
        Assert.Equal(39_999_999, Nummernbereiche.Naechste(39_999_998, 30_000_001, 39_999_999));
        Assert.Null(Nummernbereiche.Naechste(39_999_999, 30_000_001, 39_999_999));
        // Ohne Bereich wie bisher ab 1 und ohne Ende.
        Assert.Equal(1, Nummernbereiche.Naechste(0, null, null));
        Assert.Equal(1_000_000_000_000, Nummernbereiche.Naechste(999_999_999_999, null, null));
    }

    [Fact]
    public void Stand_nennt_freie_Nummern_Fuellgrad_und_warnt_ab_der_Schwelle()
    {
        var unbenutzt = Stand(30_000_000);
        Assert.Equal((null, 9_999_999L, 0m, false, false), (unbenutzt.LetzterWert, unbenutzt.Frei, unbenutzt.FuellgradProzent, unbenutzt.Warnung, unbenutzt.Uebersteuert));

        // Bereich 1–10: nach 8 Nummern 80 %, nach 9 Warnung (90 %), nach 10 voll.
        Assert.Equal((2L, 80m, false), (Stand(8, 1, 10).Frei, Stand(8, 1, 10).FuellgradProzent, Stand(8, 1, 10).Warnung));
        Assert.Equal((1L, true, false), (Stand(9, 1, 10).Frei, Stand(9, 1, 10).Warnung, Stand(9, 1, 10).Erschoepft));
        Assert.Equal((0L, 100m, true, true), (Stand(10, 1, 10).Frei, Stand(10, 1, 10).FuellgradProzent, Stand(10, 1, 10).Warnung, Stand(10, 1, 10).Erschoepft));

        var ohne = Nummernbereiche.Stand(new("kalkulation.kalkulation", "Kalkulationen"), null, null, null, 12, 90, 0);
        Assert.Equal((null, null, false, 12L), (ohne.Frei, ohne.FuellgradProzent, ohne.Warnung, ohne.LetzterWert));
    }

    [Fact]
    public void Pflege_Bis_nicht_unter_den_Stand_Von_nur_unbenutzt_keine_Ueberschneidung()
    {
        var halbzeug = Nummernbereiche.Stand(new("material.artikel.halbzeug", "Artikel Halbzeug", "{N}", 20_000_001, 29_999_999), null, null, null, 20_000_004, 90, 0);
        Dictionary<string, string> P(Nummernkreisstand s, long? von, long? bis, int schwelle = 90) => Nummernbereiche.Pruefe(s, new(von, bis, schwelle), [halbzeug]);
        var benutzt = Stand(30_000_005);

        Assert.Empty(P(benutzt, 30_000_001, 30_000_005));
        Assert.Contains("30000005", P(benutzt, 30_000_001, 30_000_004)["bis"], StringComparison.Ordinal);
        Assert.Contains("in Benutzung", P(benutzt, 30_000_002, 39_999_999)["von"], StringComparison.Ordinal);
        Assert.Empty(P(Stand(30_000_000), 31_000_000, 39_999_999));
        Assert.Contains("Artikel Halbzeug", P(Stand(30_000_000), 29_999_999, 39_999_999)["von"], StringComparison.Ordinal);
        // Auf 9 Stellen erweitern ist erlaubt.
        Assert.Empty(P(benutzt, 30_000_001, 399_999_999));
        Assert.True(P(benutzt, 30_000_001, null).ContainsKey("bis"));
        Assert.True(P(Stand(30_000_000), 5, 4).ContainsKey("bis"));
        Assert.True(P(benutzt, 30_000_001, 39_999_999, 49).ContainsKey("warnschwelleProzent"));
        Assert.True(P(benutzt, 30_000_001, 39_999_999, 100).ContainsKey("warnschwelleProzent"));
        Assert.True(P(benutzt, 30_000_001, Nummernbereiche.GroessteNummer + 1).ContainsKey("bis"));
    }

    private static readonly Gen<(long Von, long Bis)> Bereich =
        from von in Gen.Choose(1, 1_000_000)
        from breite in Gen.Choose(0, 60)
        select ((long)von, (long)von + breite);

    /// <summary>Für beliebige Bereiche und beliebigen Startwert davor: alle Nummern im Bereich, streng steigend, genau so viele wie frei.</summary>
    [Property]
    public Property Jede_vergebene_Nummer_liegt_im_Bereich_und_steigt() =>
        Prop.ForAll(Bereich.ToArbitrary(), Gen.Choose(0, 70).ToArbitrary(), (b, versatz) =>
        {
            var letzter = Math.Max(0, b.Von - 10 + versatz);
            var frei = Nummernbereiche.Stand(new("a.b", "x"), null, b.Von, b.Bis, letzter, 90, 0).Frei;
            var vergeben = new List<long>();
            while (Nummernbereiche.Naechste(letzter, b.Von, b.Bis) is { } n)
            {
                vergeben.Add(n);
                letzter = n;
            }
            return vergeben.Count == frei && vergeben.All(n => n >= b.Von && n <= b.Bis) && vergeben.Zip(vergeben.Skip(1)).All(p => p.Second == p.First + 1);
        });

    [Property]
    public Property Ueberschneidung_ist_symmetrisch_und_heisst_gemeinsame_Nummer() =>
        Prop.ForAll(Bereich.ToArbitrary(), Bereich.ToArbitrary(), (a, b) =>
            Nummernbereiche.Ueberschneiden(a.Von, a.Bis, b.Von, b.Bis) == (Math.Max(a.Von, b.Von) <= Math.Min(a.Bis, b.Bis))
            && Nummernbereiche.Ueberschneiden(a.Von, a.Bis, b.Von, b.Bis) == Nummernbereiche.Ueberschneiden(b.Von, b.Bis, a.Von, a.Bis));

    [Property]
    public Property Fuellgrad_waechst_mit_dem_Stand() =>
        Prop.ForAll(Bereich.ToArbitrary(), Gen.Choose(0, 60).ToArbitrary(), (b, x) =>
        {
            decimal F(long letzter) => Nummernbereiche.Stand(new("a.b", "x"), null, b.Von, b.Bis, letzter, 90, 0).FuellgradProzent!.Value;
            return F(b.Von - 1 + x) <= F(b.Von + x) && F(b.Von - 1 + x) is >= 0m and <= 100m;
        });
}
