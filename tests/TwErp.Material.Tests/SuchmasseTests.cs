using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Maße in der Artikelsuche: welche Zahl eine Dicke ist, welche zum Namen des Werkstoffs gehört.</summary>
public sealed class SuchmasseTests
{
    private static readonly string[] Werkstoffe = ["PE1000", "PE 1000", "PA6", "Polyethylen (PE-UHMW)", "1.4301"];

    [Theory]
    [InlineData("PE 1000 schwarz 20", "20")]
    [InlineData("PE 1000 schwarz 20 mm", "20")]
    [InlineData("20mm", "20")]
    [InlineData("20,5 mm", "20.5")]
    [InlineData("PE1000 1000", "1000")]
    [InlineData("PA 6 6", "6")]
    [InlineData("20 PE 1000 30", "20|30")]
    [InlineData("1.4301", "")]
    [InlineData("schwarz", "")]
    [InlineData("M20", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("99999999999999999999999999999999999999", "")]
    public void Dicke(string? eingabe, string erwartet)
    {
        var masse = Suchmasse.Lies(eingabe, Werkstoffe);
        Assert.Equal(erwartet, string.Join('|', masse.Dicken.Select(d => d.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        Assert.Empty(masse.Formate);
        Assert.Equal(erwartet.Length == 0, masse.Leer);
    }

    [Theory]
    [InlineData("2050x1020")]
    [InlineData("2050X1020")]
    [InlineData("2050×1020 mm")]
    public void Format(string eingabe)
    {
        var masse = Suchmasse.Lies(eingabe, Werkstoffe);
        Assert.Equal([(2050m, 1020m)], masse.Formate);
        Assert.Empty(masse.Dicken);
    }
}
