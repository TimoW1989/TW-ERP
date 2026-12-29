using TwErp.Kernel.Objekte;

namespace TwErp.Fertigung.Tests;

/// <summary>Ein Format für alle Etiketten (Konzept Werkzeuge 6.3).</summary>
public sealed class ScancodeTests
{
    [Theory]
    [InlineData("FA4000123-02", "FA", "4000123", 2)]
    [InlineData(" fa4000123ß02\r", "FA", "4000123", 2)]
    [InlineData("FA 4000123", "FA", "4000123", null)]
    [InlineData("CH26-000417", "CH", "26-000417", null)]
    [InlineData("WH0042", "WH", "0042", null)]
    [InlineData("LFA-03-2", "LF", "A-03-2", null)]
    public void Liest_was_der_Scanner_tippt(string eingabe, string art, string schluessel, int? karte) => Assert.Equal(new Scancode(art, schluessel, karte), Scancode.Lies(eingabe));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("4000123")]
    [InlineData("Fahrwerk")]
    [InlineData("Charge")]
    [InlineData("FA4000123-02-1")]
    [InlineData("XX4000123")]
    public void Anderes_ist_kein_Code(string? eingabe) => Assert.Null(Scancode.Lies(eingabe));

    [Fact]
    public void Text_und_Lesen_passen_zusammen()
    {
        Assert.Equal("FA4000123-02", new Scancode(Scancode.Fertigungsauftrag, "4000123", 2).Text);
        Assert.All(Scancode.Arten.Keys, art => Assert.Equal(new Scancode(art, "4000123"), Scancode.Lies(new Scancode(art, "4000123").Text)));
    }
}
