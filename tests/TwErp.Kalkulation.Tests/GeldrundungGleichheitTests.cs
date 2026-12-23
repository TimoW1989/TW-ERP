using FsCheck.Xunit;
using TwErp.Kernel.Mengen;

namespace TwErp.Kalkulation.Tests;

/// <summary>Die gemeinsame Geldrundung rechnet genau wie die Formeln, die bis Welle 7 im Rechenkern standen: Kein gespeicherter Preis verschiebt sich.</summary>
public class GeldrundungGleichheitTests
{
    [Property(MaxTest = 1000)]
    public bool Cent_und_Positionswert_wie_bisher(int zehntausendstel, uint menge, byte einheit)
    {
        var betrag = zehntausendstel / 10_000m;
        var preis = Geldrundung.Cent(betrag);
        decimal m = menge % 1_000_000;
        var je = (new[] { 1m, 10m, 100m, 1000m })[einheit % 4];
        return preis == Math.Round(betrag, 2, MidpointRounding.AwayFromZero) && Geldrundung.Positionswert(preis, m, je) == Math.Round(preis * m / je, 2, MidpointRounding.AwayFromZero);
    }
}
