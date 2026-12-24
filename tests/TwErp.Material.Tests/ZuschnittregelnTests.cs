using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Zuschnittvorgaben (OMB2): Werte der Auslieferung laut Entscheidung vom 24.12.2026 und Grenzen der Felder.</summary>
public sealed class ZuschnittregelnTests
{
    [Fact]
    public void Auslieferung_wie_entschieden_und_gueltig()
    {
        var v = Zuschnittregeln.Auslieferung;

        Assert.Equal((5m, 100m, 7m, null, 150m, 500m, 2m), (v.FugeMm, v.FugeGrenzdickeMm, v.FugeDickMm, v.FesteFugeMm, v.RestKurzMm, v.RestLangMm, v.HobelzugabeMm));
        Assert.Empty(Zuschnittregeln.Pruefe(v));
    }

    [Fact]
    public void Jede_Grenze_meldet_ihr_Feld()
    {
        var v = Zuschnittregeln.Auslieferung;

        Assert.Equal(["fugeMm"], Zuschnittregeln.Pruefe(v with { FugeMm = 0m }).Keys);
        Assert.Equal(["fugeDickMm"], Zuschnittregeln.Pruefe(v with { FugeDickMm = 7.05m }).Keys);
        Assert.Equal(["festeFugeMm"], Zuschnittregeln.Pruefe(v with { FesteFugeMm = 21m }).Keys);
        Assert.Equal(["fugeGrenzdickeMm"], Zuschnittregeln.Pruefe(v with { FugeGrenzdickeMm = 0m }).Keys);
        Assert.Equal(["restLangMm"], Zuschnittregeln.Pruefe(v with { RestLangMm = 149m }).Keys);
        Assert.Equal(["besaeumrandMm"], Zuschnittregeln.Pruefe(v with { BesaeumrandMm = -1m }).Keys);
        Assert.Equal((15m, 150m), (v.PressrandMm, v.KlemmrandMm));
        Assert.Equal(["pressrandMm"], Zuschnittregeln.Pruefe(v with { PressrandMm = 501m }).Keys);
        Assert.Equal(["klemmrandMm"], Zuschnittregeln.Pruefe(v with { KlemmrandMm = 0m }).Keys);
        Assert.Equal(["hobelzugabeMm"], Zuschnittregeln.Pruefe(v with { HobelzugabeMm = 101m }).Keys);
        Assert.Equal(["aufmassMm", "teileabstandMm"], Zuschnittregeln.Pruefe(v with { AufmassMm = -1m, TeileabstandMm = 201m }).Keys.Order());
    }
}
