using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Rest zurück: von Hand gerechnete Gewichte und die Grenzen der Charge.</summary>
public sealed class ReststueckeTests
{
    /// <summary>Platte PE 1000, 3050 × 1250 × 20 mm: 3050 · 1250 · 20 · 0,93 ÷ 10⁶ = 70,9125 kg.</summary>
    private static readonly Restquelle Platte = new(Halbzeugform.Platte, new(20m, null, null, 3050m, 1250m), 0.93m, new("KG", []), new(1m, "STK"), 70.9125m, null, null, null);

    /// <summary>Rundstahl Ø 40, 36 m.</summary>
    private static readonly Restquelle Stange = new(Halbzeugform.StangeRund, new(40m, null, null, 6000m, null), 7.85m, new("KG", []), new(36m, "M"), 355.13m, null, null, null);

    private static readonly Restquelle Granulat = new(Halbzeugform.Granulat, new(null, null, null, null, null), 0m, new("KG", []), new(500m, "KG"), 500m, null, null, null);

    [Fact]
    public void Platte_rechnet_mit_der_tatsaechlichen_Dicke()
    {
        // 1200 · 800 · 19,6 · 0,93 ÷ 10⁶ = 17,49888 kg.
        var r = Reststuecke.Pruefe(Platte, null, 1200m, 800m, 19.6m);
        Assert.Empty(r.Fehler);
        Assert.Equal((1m, "STK", 17.49888m, "1200 × 800 × 19,6 mm"), (r.Menge, r.Einheit, r.MasseKg, r.Text));
    }

    [Theory]
    [InlineData(1250, 3050, 20, null)]
    [InlineData(1251, 3050, 20, "laenge")]
    [InlineData(3051, 100, 20, "laenge")]
    [InlineData(100, 100, 20.1, "dicke")]
    public void Platte_nie_groesser_oder_dicker_als_die_Charge_aber_drehbar(double l, double b, double d, string? feld)
    {
        var r = Reststuecke.Pruefe(Platte, null, (decimal)l, (decimal)b, (decimal)d);
        Assert.Equal(feld, r.Fehler.Keys.SingleOrDefault());
    }

    [Fact]
    public void Eigene_Masse_der_Charge_gehen_vor_die_des_Artikels()
    {
        var zuschnitt = Platte with { LaengeMm = 500m, BreiteMm = 300m, DickeMm = 18m, MasseKg = 2.511m };
        Assert.Contains("500 × 300", Reststuecke.Pruefe(zuschnitt, null, 501m, 100m, 18m).Fehler["laenge"], StringComparison.Ordinal);
        Assert.Contains("18 mm", Reststuecke.Pruefe(zuschnitt, null, 100m, 100m, 18.5m).Fehler["dicke"], StringComparison.Ordinal);
    }

    [Fact]
    public void Stange_braucht_nur_die_Laenge()
    {
        // π ÷ 4 · 40² = 1256,637 mm²; · 7,85 ÷ 1000 = 9,8646 kg/m; · 1,2 m = 11,8375 kg.
        var r = Reststuecke.Pruefe(Stange, null, 1200m, null, null);
        Assert.Equal((1m, "STK", 11.8375m), (r.Menge, r.Einheit, Math.Round(r.MasseKg, 4)));
        Assert.Equal("Die Länge fehlt.", Reststuecke.Pruefe(Stange, 3m, null, null, null).Fehler["laenge"]);
        Assert.Contains("6000 mm", Reststuecke.Pruefe(Stange, null, 6001m, null, null).Fehler["laenge"], StringComparison.Ordinal);
    }

    [Fact]
    public void Meter_statt_Millimeter_faellt_auf()
    {
        // 0,4 m sind 400 mm; 10 mm ist das kleinste Maß.
        Assert.Equal("Bitte in Millimeter: 0,4 m sind 400 mm. Das kleinste Maß ist 10 mm.", Reststuecke.Pruefe(Stange, null, 0.4m, null, null).Fehler["laenge"]);
        Assert.Equal("Bitte in Millimeter: 1,2 m sind 1200 mm. Das kleinste Maß ist 10 mm.", Reststuecke.Pruefe(Platte, null, 1.2m, 800m, 20m).Fehler["laenge"]);
        Assert.Equal(["breite"], Reststuecke.Pruefe(Platte, null, 1200m, 0.8m, 20m).Fehler.Keys);
        Assert.Empty(Reststuecke.Pruefe(Stange, null, 10m, null, null).Fehler);
        // Die Dicke darf dünner sein.
        Assert.Empty(Reststuecke.Pruefe(Platte, null, 1200m, 800m, 5m).Fehler);
        // Ein Leistenzuschnitt, der selbst nur 8 mm breit ist, behält seine Breite.
        Assert.Empty(Reststuecke.Pruefe(Platte with { LaengeMm = 500m, BreiteMm = 8m, MasseKg = 0.0744m }, null, 200m, 8m, 20m).Fehler);
        Assert.Empty(Reststuecke.Pruefe(Platte with { LaengeMm = 500m, BreiteMm = 8m, MasseKg = 0.0744m }, null, 8m, 200m, 20m).Fehler);
    }

    [Fact]
    public void Schuettgut_braucht_eine_Menge_bis_zur_Menge_der_Charge()
    {
        Assert.Equal((37.5m, "KG", 37.5m), Reststuecke.Pruefe(Granulat, 37.5m, null, null, null) is var r ? (r.Menge, r.Einheit, r.MasseKg) : default);
        Assert.Contains("500 kg", Reststuecke.Pruefe(Granulat, 500.1m, null, null, null).Fehler["menge"], StringComparison.Ordinal);
        Assert.Equal("Die Menge muss größer als 0 sein.", Reststuecke.Pruefe(Granulat, 0m, null, null, null).Fehler["menge"]);
    }

    /// <summary>Jede Form kennt eine Art von Rest, auch wenn eine neue hinzukommt.</summary>
    [Fact]
    public void Jede_Halbzeugform_hat_ihre_Restmasse()
    {
        var arten = Enum.GetNames<Halbzeugform>().ToDictionary(f => f, Chargenlage.Restart);
        Assert.Equal(["Blech", "Platte"], arten.Where(a => a.Value == Restmass.Platte).Select(a => a.Key).Order());
        Assert.Equal(["Granulat", "Pulver", "Teil"], arten.Where(a => a.Value == Restmass.Menge).Select(a => a.Key).Order());
    }
}
