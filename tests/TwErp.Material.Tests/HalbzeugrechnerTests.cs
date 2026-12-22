using TwErp.Material.Contracts;
using TwErp.Material.Persistenz;

namespace TwErp.Material.Tests;

/// <summary>Vertrag <see cref="IHalbzeugrechner"/>: Zuschnittgewicht aus derselben Geometrie wie am Artikel, Sollwerte von Hand.</summary>
public class HalbzeugrechnerTests
{
    private readonly Halbzeugrechner _rechner = new();

    /// <summary>
    /// Platte 500 × 300 × 25 mm, 0,93 g/cm³: 3 750 cm³ × 0,93 = 3 487,5 g. Rundstange Ø 20, 33 mm, 7,85: π/4 × 4 cm² × 3,3 cm × 7,85 = 81,383 g.
    /// Flach 50 × 10, 100 mm, 7,85: 50 cm³ × 7,85 = 392,5 g. Rohr Ø 60 × 5, 100 mm: π × 55 × 5 = 863,938 mm² × 100 = 86,3938 cm³ × 7,9 = 682,511 g.
    /// </summary>
    [Fact]
    public void Gewicht_je_Form()
    {
        decimal Kg(string form, Artikelmasse m, decimal dichte)
        {
            var g = _rechner.Zuschnitt(form, m, dichte);
            Assert.Empty(g.Fehler);
            Assert.NotEmpty(g.Rechenweg);
            return Math.Round(g.Kg, 6);
        }
        Assert.Equal(3.4875m, Kg("Platte", new(25m, Laenge: 500m, Breite: 300m), 0.93m));
        Assert.Equal(0.081383m, Kg("StangeRund", new(20m, Laenge: 33m), 7.85m));
        Assert.Equal(0.3925m, Kg("Flach", new(50m, 10m, Laenge: 100m), 7.85m));
        Assert.Equal(0.682511m, Kg("Rohr", new(60m, 5m, Laenge: 100m), 7.9m));
    }

    [Fact]
    public void Fehlende_Masse_stehen_am_Feld()
    {
        Assert.Equal(["breite", "laenge"], _rechner.Zuschnitt("Platte", new(25m), 0.93m).Fehler.Keys.Order());
        Assert.Contains("laenge", _rechner.Zuschnitt("StangeRund", new(20m), 7.85m).Fehler.Keys);
        Assert.Contains("dichteGcm3", _rechner.Zuschnitt("StangeRund", new(20m, Laenge: 10m), 0m).Fehler.Keys);
        Assert.Contains("form", _rechner.Zuschnitt("Granulat", new(), 1m).Fehler.Keys);
        Assert.Contains("form", _rechner.Zuschnitt("quatsch", new(), 1m).Fehler.Keys);
    }

    [Fact]
    public void Formen_nennen_alle_Masse_des_Zuschnitts()
    {
        Assert.All(_rechner.Formen, f => Assert.Contains(f.Masse, m => m.Feld == "laenge"));
        Assert.Equal(["mass1", "laenge", "breite"], _rechner.Formen.Single(f => f.Form == "Platte").Masse.Select(m => m.Feld));
        Assert.DoesNotContain(_rechner.Formen, f => f.Form is "Teil" or "Granulat" or "Pulver" or "Profil");
    }
}
