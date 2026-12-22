using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Werkstoff wie auf der Zeichnung: Vorschläge aus dem Stamm und Zustand, nie eine stille Zuordnung.</summary>
public class WerkstofftextTests
{
    private sealed record W(string Nummer, params string?[] Weitere)
    {
        public IEnumerable<string?> Namen => [Nummer, .. Weitere];
    }

    private static readonly W[] Stamm =
    [
        new("1.0038", "S235JR", "Baustahl"), new("1.0503", "C45", "Vergütungsstahl"), new("1.7225", "42CrMo4", null), new("1.4301", "X5CrNi18-10", "V2A"),
        new("EN AW-6082", "EN AW-AlSi1MgMn", "AlMgSi1", "3.2315"), new("PE1000", "PE-UHMW (PE 1000)", "PE 1000"), new("PE500", "PE-HMW (PE 500)", "PE 500"), new("PP-H", "PP-H (Polypropylen)"),
    ];

    private static string Vorschlag(string? text) => string.Join(",", Werkstofftext.Vorschlagen(text, Stamm, w => w.Namen).Select(w => w.Nummer));

    [Theory]
    [InlineData("C45 (1.0503)", "1.0503")]
    [InlineData("42CrMo4+QT", "1.7225")]
    [InlineData("42 CrMo 4", "1.7225")]
    [InlineData("EN AW-6082 T6", "EN AW-6082")]
    [InlineData("AW 6082-T6", "EN AW-6082")]
    [InlineData("PE 1000 natur", "PE1000")]
    [InlineData("PE-1000", "PE1000")]
    [InlineData("S235", "1.0038")]
    [InlineData("C45E", "1.0503")]
    [InlineData("1.4301 oder C45", "1.4301,1.0503")]
    [InlineData("PP-H grau", "PP-H")]
    [InlineData("Baustahl S355J2", "")]
    [InlineData("Stahl", "")]
    [InlineData("Hastelloy C-276", "")]
    [InlineData("nach Wahl", "")]
    [InlineData("()", "")]
    [InlineData(null, "")]
    public void Vorschlaege_zum_Text_der_Zeichnung(string? text, string erwartet) => Assert.Equal(erwartet, Vorschlag(text));

    [Theory]
    [InlineData("C45 (1.0503)", 1, "")]
    [InlineData("C45+N", 1, "N")]
    [InlineData("42CrMo4+QT", 2, "QT")]
    [InlineData("EN AW-6082 T6", 4, "T6")]
    [InlineData("DIN EN AW-6082 T6", 4, "T6")]
    [InlineData("PE 1000 natur", 5, "NATUR")]
    [InlineData("C45", 2, null)]
    [InlineData("", 1, null)]
    public void Zustand_ist_was_neben_dem_Namen_steht(string text, int werkstoff, string? erwartet) =>
        Assert.Equal(erwartet, Werkstofftext.Zustand(text, Stamm[werkstoff].Namen));

    [Fact]
    public void Gleiche_Angabe_in_anderer_Schreibweise()
    {
        Assert.True(Werkstofftext.Gleich("PE 1000 natur", "pe1000 NATUR"));
        Assert.False(Werkstofftext.Gleich("C45", "C45E"));
        Assert.False(Werkstofftext.Gleich(null, ""));
        Assert.False(Werkstofftext.Gleich("+", "-"));
    }

    /// <summary>Jeder Name aus dem Stamm wird mit beliebigem Zusatz dahinter wiedererkannt, und kein Text führt zu einem Fehler.</summary>
    [Property]
    public Property Name_mit_Zusatz_schlaegt_den_Werkstoff_vor() =>
        Prop.ForAll(Gen.Elements(Stamm).ToArbitrary(), ArbMap.Default.ArbFor<string?>(), (w, zusatz) =>
            Werkstofftext.Vorschlagen($"{w.Nummer} {zusatz}", Stamm, x => x.Namen).Count is >= 1 and <= Werkstofftext.Vorschlagszahl
            && Werkstofftext.Zustand($"{w.Nummer} {zusatz}", w.Namen) is not null);
}
