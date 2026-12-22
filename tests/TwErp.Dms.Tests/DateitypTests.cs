using System.Text;
using FsCheck.Xunit;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain;

namespace TwErp.Dms.Tests;

/// <summary>Typ am Inhalt, Erlaubnisliste, gesäuberte Namen, Vorschlag der Dokumentart.</summary>
public class DateitypTests
{
    private static byte[] B(string text) => Encoding.Latin1.GetBytes(text);

    public static TheoryData<string, byte[], string> Erlaubt => new()
    {
        { "a.pdf", B("%PDF-1.7\n%âãÏÓ"), "application/pdf" },
        { "a.PDF", B("\n\n%PDF-1.4"), "application/pdf" },
        { "a.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0], "image/png" },
        { "a.jpeg", [0xFF, 0xD8, 0xFF, 0xE0], "image/jpeg" },
        { "a.tif", [0x49, 0x49, 0x2A, 0x00], "image/tiff" },
        { "a.stp", B("ISO-10303-21;\nHEADER;"), "model/step" },
        { "a.step", B("/* Kommentar */\r\nISO-10303-21;"), "model/step" },
        { "a.dxf", B("  0\r\nSECTION\r\n"), "image/vnd.dxf" },
        { "a.dwg", B("AC1032\0\0"), "image/vnd.dwg" },
        { "a.eml", B("Received: from x\r\nSubject: Anfrage"), "message/rfc822" },
        { "a.msg", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1], "application/vnd.ms-outlook" },
        { "a.xlsx", B("PK\u0003\u0004"), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" },
        { "a.csv", B("Teil;Menge\n"), "text/csv" },
    };

    [Theory]
    [MemberData(nameof(Erlaubt))]
    public void Erlaubte_Dateien_bekommen_den_festen_Inhaltstyp(string name, byte[] anfang, string typ)
    {
        Assert.Equal(typ, Dateitypen.Erkennen(name, anfang)?.Inhaltstyp);
        Assert.Equal(typ is "application/pdf" or "image/png" or "image/jpeg", Dateitypen.HatAnsicht(typ));
    }

    [Theory]
    [InlineData("a.pdf", "<html><script>alert(1)</script></html>")]
    [InlineData("a.png", "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"/>")]
    [InlineData("a.pdf", "MZ\u0090\0")]
    [InlineData("a.step", "%PDF-1.7")]
    [InlineData("a.eml", "<html><body>")]
    [InlineData("a.txt", "MZ\u0090\0")]
    [InlineData("a.docx", "%PDF-1.7")]
    public void Inhalt_der_nicht_zur_Endung_passt_wird_abgelehnt(string name, string inhalt) => Assert.Null(Dateitypen.Erkennen(name, B(inhalt)));

    [Theory]
    [InlineData("a.html")]
    [InlineData("a.svg")]
    [InlineData("a.exe")]
    [InlineData("a.js")]
    [InlineData("a.pdf.exe")]
    [InlineData("a.xlsm")]
    [InlineData("a.zip")]
    [InlineData("pdf")]
    public void Nicht_auf_der_Erlaubnisliste(string name)
    {
        Assert.False(Dateitypen.IstErlaubt(name));
        Assert.Null(Dateitypen.Erkennen(name, B("%PDF-1.7")));
    }

    [Theory]
    [InlineData("zeichnung.pdf", "zeichnung.pdf")]
    [InlineData(@"C:\Users\x\..\zeichnung.pdf", "zeichnung.pdf")]
    [InlineData("../../../etc/passwd.txt", "passwd.txt")]
    [InlineData("a\r\nSet-Cookie: x.pdf", "aSet-Cookie_ x.pdf")]
    [InlineData("harmlos\u202Efdp.exe", "harmlosfdp.exe")]
    [InlineData("  Halter \u00A0links .pdf", "Halter  links.pdf")]
    [InlineData("a.pdf. .", "a.pdf")]
    [InlineData("CON.pdf", "_CON.pdf")]
    [InlineData("com1.backup.pdf", "_com1.backup.pdf")]
    [InlineData("a:b|c?.pdf", "a_b_c_.pdf")]
    [InlineData("U\u0308bersicht.pdf", "Übersicht.pdf")]
    public void Dateinamen_werden_gesaeubert(string eingabe, string erwartet) => Assert.Equal(erwartet, Dateiname.Saeubern(eingabe));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(".pdf")]
    [InlineData("ohneendung")]
    [InlineData("ordner/")]
    [InlineData("\u200B.pdf")]
    public void Ohne_Name_oder_Endung_nichts(string? eingabe) => Assert.Null(Dateiname.Saeubern(eingabe));

    [Fact]
    public void Lange_Namen_behalten_die_Endung()
    {
        var name = Dateiname.Saeubern(new string('x', 400) + ".step")!;
        Assert.Equal(Dateiname.MaxLaenge, name.Length);
        Assert.EndsWith(".step", name, StringComparison.Ordinal);
    }

    /// <summary>Halbe Ersatzzeichen verderben sonst das Vereinheitlichen des Namens (xunit verändert sie in InlineData).</summary>
    [Fact]
    public void Halbe_Ersatzzeichen_fallen_weg() => Assert.Equal("a.pdf", Dateiname.Saeubern("a\uD800.pdf"));

    [Property]
    public bool Gesaeuberte_Namen_sind_stabil_und_ohne_gefaehrliche_Zeichen(string? eingabe) =>
        Dateiname.Saeubern(eingabe + ".pdf") is not { } name
        || (name.Length <= Dateiname.MaxLaenge && name.IndexOfAny(['/', '\\', ':', '"', '<', '>', '|', '?', '*']) < 0 && !name.Any(char.IsControl) && Dateiname.Saeubern(name) == name);

    [Theory]
    [InlineData("50021-B.pdf", Dokumentart.Zeichnung)]
    [InlineData("halter.STEP", Dokumentart.Step)]
    [InlineData("Werkszeugnis Charge 7.pdf", Dokumentart.Zeugnis)]
    [InlineData("Anfrage Muster GmbH.pdf", Dokumentart.Sonstiges)]
    [InlineData("AW Preis.msg", Dokumentart.EMail)]
    [InlineData("Foto.jpg", Dokumentart.Sonstiges)]
    [InlineData("Stueckliste.xlsx", Dokumentart.Sonstiges)]
    [InlineData("Platte.dxf", Dokumentart.Zeichnung)]
    public void Dokumentart_wird_vorgeschlagen(string name, Dokumentart erwartet) => Assert.Equal(erwartet, Dateiname.Artvorschlag(name));
}
