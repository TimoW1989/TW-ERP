using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kalkulation.Domain.Kostenbausteine;

namespace TwErp.Kalkulation.Tests;

/// <summary>Kostenbaustein Pulverbeschichtung (Konzept Kalkulation-Ausbau 3.8).</summary>
public class KostenbausteinTests
{
    private static Bausteineingabe E(params (string Name, decimal? Wert)[] werte) => new(Pulverbeschichtung.Schluessel, werte.ToDictionary(w => w.Name, w => w.Wert));

    [Fact]
    public void Beispiel_aus_dem_Konzept()
    {
        // 0,12 × 80 × 1,5 / 1000 / 0,60 = 0,024 kg × 6,50 = 0,156 €; 4 min Takt / 6 Teile = 0,6667 min; 20 min Farbwechsel.
        var e = Kostenbausteine.Berechne(E(("oberflaecheM2", 0.12m), ("preisEuro", 6.5m), ("taktMin", 4m), ("teileJeGehaenge", 6m), ("farbwechselMin", 20m)));
        Assert.Equal((true, 20m, 0.6667m, 0.156m), (e.Rechenbar, e.TrMin, e.TeMin, e.VerbrauchJeStueckEuro));
        Assert.Equal("Pulver je Teil = 0,12 m² × 80 µm × 1,5 g/cm³ / 1.000 / 0,6 = 0,024 kg", e.Kostenweg[0]);
        Assert.Empty(e.Meldungen);
        Assert.Equal(0m, Kostenbausteine.Berechne(E(("oberflaecheM2", 0.12m), ("preisEuro", 6.5m), ("taktMin", 4m), ("farbwechselMin", 20m), ("farbeLaeuftDurch", 1m))).TrMin);
    }

    [Fact]
    public void Fehlende_und_falsche_Werte_stehen_am_Feld()
    {
        var leer = Kostenbausteine.Berechne(E());
        Assert.False(leer.Rechenbar);
        Assert.Equal(["oberflaecheM2", "preisEuro", "taktMin"], leer.Meldungen.Where(m => m.Schwere == Schwere.Fehler).Select(m => m.Parameter));
        // Unvollständig darf gespeichert werden, falsch nicht.
        Assert.Null(Kostenbausteine.PruefeFormal(E()));
        Assert.Null(Kostenbausteine.PruefeFormal(null));
        Assert.Contains("ganze Zahlen", Kostenbausteine.PruefeFormal(E(("teileJeGehaenge", 1.5m)))!, StringComparison.Ordinal);
        Assert.Contains("1 bis 100 %", Kostenbausteine.PruefeFormal(E(("wirkungsgradProzent", 0m)))!, StringComparison.Ordinal);
        Assert.Contains("gibt es nicht", Kostenbausteine.PruefeFormal(E(("x", 1m)))!, StringComparison.Ordinal);
        Assert.Contains("gibt es nicht", Kostenbausteine.PruefeFormal(new("kleben", new Dictionary<string, decimal?>()))!, StringComparison.Ordinal);
    }

    [Property]
    public Property Pulvermenge_ist_linear_in_Flaeche_und_Schichtdicke_und_umgekehrt_proportional_zum_Wirkungsgrad() =>
        Prop.ForAll(Gen.Choose(1, 10_000).ToArbitrary(), Gen.Choose(1, 500).ToArbitrary(), Gen.Choose(1, 50).ToArbitrary(), (f, d, w) =>
        {
            decimal Kg(decimal flaeche, decimal dicke, decimal wirkung) => Pulverbeschichtung.PulverKg(flaeche, dicke, 1.5m, wirkung);
            var kg = Kg(f / 100m, d, w);
            return Math.Abs(Kg(f / 50m, d, w) - (2m * kg)) < 1e-15m && Math.Abs(Kg(f / 100m, 2 * d, w) - (2m * kg)) < 1e-15m && Math.Abs(Kg(f / 100m, d, 2 * w) - (kg / 2m)) < 1e-15m;
        });
}
