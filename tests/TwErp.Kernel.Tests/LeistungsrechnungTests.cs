using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;

namespace TwErp.Kernel.Tests;

/// <summary>Energie = Leistung × Zeit (Kern-Datenmodell Paket B2): Referenzwerte von Hand, Eigenschaften, Klartextfehler.</summary>
public class LeistungsrechnungTests
{
    [Theory]
    // 40 kW × 1 h = 40 000 W × 3 600 s ÷ 3 600 = 40 000 Wh
    [InlineData(40, "KW", 1, "H", 40000)]
    // 2 500 W × 90 min = 2 500 × 5 400 s ÷ 3 600 = 3 750 Wh
    [InlineData(2500, "W", 90, "MIN", 3750)]
    // 0 kW × 8 h = 0 Wh
    [InlineData(0, "KW", 8, "H", 0)]
    // 7,5 kW × 30 s = 7 500 × 30 ÷ 3 600 = 62,5 Wh
    [InlineData(7.5, "KW", 30, "S", 62.5)]
    public void Energie_aus_Leistung_und_Dauer_in_Wh(decimal leistung, string pEinheit, decimal dauer, string tEinheit, decimal erwartetWh)
    {
        var e = Leistungsrechnung.Energie(new Menge(leistung, pEinheit), new Menge(dauer, tEinheit));

        Assert.True(e.Ok, e.Fehler);
        Assert.Equal(new Menge(erwartetWh, "WH"), e.Wert);
    }

    [Fact]
    public void Ein_Watt_eine_Sekunde_ist_ein_3600stel_Wh()
    {
        var e = Leistungsrechnung.Energie(new Menge(1m, "W"), new Menge(1m, "S"));

        Assert.Equal(1m / 3600m, e.Wert.Wert);
    }

    [Fact]
    public void Kosten_ueber_Preis_je_kWh_mit_Einheiten()
    {
        // 40 kW × 1 h = 40 kWh; 0,28 € je 1 kWh ⇒ 11,20 €; dieselbe Energie in Wh gibt denselben Betrag.
        var e = Leistungsrechnung.Energie(new Menge(40m, "KW"), new Menge(60m, "MIN"));
        var preis = new Preis(0.28m, 1m, "KWH");

        Assert.Equal(11.2m, preis.Je(e.Wert).Wert);
        Assert.Equal(11.2m, new Preis(280m, 1000m, "KWH").Je(e.Wert).Wert);
    }

    [Fact]
    public void Falsche_Dimension_ist_ein_Klartextfehler()
    {
        var p = Leistungsrechnung.Energie(new Menge(1m, "KWH"), new Menge(1m, "H"));
        var t = Leistungsrechnung.Energie(new Menge(1m, "KW"), new Menge(1m, "M"));
        var unbekannt = Leistungsrechnung.Energie(new Menge(1m, "PS"), new Menge(1m, "H"));

        Assert.Contains("keine Einheit der Leistung", p.Fehler, StringComparison.Ordinal);
        Assert.Contains("keine Einheit der Zeit", t.Fehler, StringComparison.Ordinal);
        Assert.False(unbekannt.Ok);
        Assert.Equal("kW", Einheiten.Anzeige("KW"));
        Assert.Equal(Dimension.Leistung, Einheiten.Finde("w")!.Dimension);
    }

    [Fact]
    public void Zu_grosse_Werte_melden_sich_statt_zu_werfen()
    {
        var e = Leistungsrechnung.Energie(new Menge(decimal.MaxValue, "KW"), new Menge(decimal.MaxValue, "H"));

        Assert.False(e.Ok);
        Assert.Contains("zu groß", e.Fehler, StringComparison.Ordinal);
    }

    private static readonly Gen<decimal> Wert =
        from a in Gen.Choose(0, 1_000_000)
        from s in Gen.Choose(0, 3)
        select a / (s == 0 ? 1m : s == 1 ? 10m : s == 2 ? 100m : 1000m);

    private static readonly Gen<(string P, string T)> Einheitenpaar =
        from p in Gen.Elements("W", "KW")
        from t in Gen.Elements("S", "MIN", "H")
        select (p, t);

    private static decimal E(decimal p, string pe, decimal t, string te) =>
        Leistungsrechnung.Energie(new Menge(p, pe), new Menge(t, te)) is { Ok: true } e ? e.Wert.Wert : throw new InvalidOperationException();

    private static readonly Gen<(decimal P, decimal Q, decimal T)> Drei =
        from p in Wert
        from q in Wert
        from t in Wert
        select (p, q, t);

    [Property]
    public Property Linear_in_Leistung_und_Dauer() =>
        // Bis 10⁻¹⁵ relativ: nur die Division durch 3 600 rundet in der letzten der 28 Stellen.
        Prop.ForAll(Drei.ToArbitrary(), Einheitenpaar.ToArbitrary(), (w, u) =>
            Nah(E(w.P + w.Q, u.P, w.T, u.T), E(w.P, u.P, w.T, u.T) + E(w.Q, u.P, w.T, u.T))
            && Nah(E(w.P, u.P, w.T + w.Q, u.T), E(w.P, u.P, w.T, u.T) + E(w.P, u.P, w.Q, u.T)));

    private static bool Nah(decimal a, decimal b) => Math.Abs(a - b) <= 1e-15m * Math.Max(1m, Math.Max(Math.Abs(a), Math.Abs(b)));

    [Property]
    public Property Unabhaengig_von_den_Einheiten() =>
        // P kW × t h = (1 000 · P) W × (60 · t) min = P × t × 1 000 Wh, exakt.
        Prop.ForAll(Wert.ToArbitrary(), Wert.ToArbitrary(), (p, t) =>
            E(p, "KW", t, "H") == p * t * 1000m
            && E(p * 1000m, "W", t * 60m, "MIN") == p * t * 1000m
            && E(p, "KW", t * 3600m, "S") == p * t * 1000m);

    [Property]
    public Property Monoton_und_nie_negativ() =>
        Prop.ForAll(Wert.ToArbitrary(), Wert.ToArbitrary(), Einheitenpaar.ToArbitrary(), (p, t, u) =>
            E(p, u.P, t, u.T) >= 0m && E(p + 1m, u.P, t, u.T) >= E(p, u.P, t, u.T));
}
