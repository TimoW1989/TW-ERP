using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Tests;

/// <summary>Vergleichsform der Namen: Schreibweisen derselben Firma fallen zusammen, verschiedene Firmen bleiben verschieden.</summary>
public class NamensformTests
{
    [Theory]
    [InlineData("Müller & Söhne GmbH & Co. KG", "muellerundsoehne")]
    [InlineData("MUELLER UND SOEHNE", "muellerundsoehne")]
    [InlineData("Fa. Müller+Söhne G.m.b.H.", "muellerundsoehne")]
    [InlineData("Firma Müller-Söhne", "muellersoehne")]
    [InlineData("Beispiel Fördertechnik e. K.", "beispielfoerdertechnik")]
    [InlineData("Beispiel Fördertechnik e.K.", "beispielfoerdertechnik")]
    [InlineData("Muster UG (haftungsbeschränkt)", "muster")]
    [InlineData("Demo Maskinfabrik ApS", "demomaskinfabrik")]
    [InlineData("Café René S.A.R.L.", "caferene")]
    [InlineData("Beispiel & Co", "beispielundco")]
    [InlineData("Demokunde 10001 GmbH", "demokunde10001")]
    [InlineData("AG", "ag")]
    [InlineData("Firma", "firma")]
    [InlineData("  ", "")]
    [InlineData("&.", "und")]
    [InlineData("Muster 🙂 GmbH", "muster")]
    [InlineData("Muster\uD83D", "muster")]
    public void Schluessel_ohne_Rechtsform_Umlaute_und_Satzzeichen(string name, string erwartet) => Assert.Equal(erwartet, Namensform.Schluessel(name));

    [Theory]
    [InlineData("Demokunde 10001 GmbH", "Demokunde 10002 GmbH")]
    [InlineData("Muster Nord GmbH", "Muster Süd GmbH")]
    public void Verschiedene_Firmen_bleiben_verschieden(string a, string b) => Assert.NotEqual(Namensform.Schluessel(a), Namensform.Schluessel(b));

    [Theory]
    [InlineData("gmbh", true)]
    [InlineData("KG", true)]
    [InlineData("g.m.b.h.", true)]
    [InlineData("müller", false)]
    [InlineData("", false)]
    public void Nur_eine_Rechtsform_grenzt_die_Suche_nicht_ein(string wort, bool erwartet) => Assert.Equal(erwartet, Namensform.NurRechtsform(wort));

    [Property(MaxTest = 500)]
    public void Schluessel_und_Falten_sind_idempotent(string? text)
    {
        var s = Namensform.Schluessel(text);
        Assert.Equal(s, Namensform.Schluessel(s));
        Assert.Equal(Namensform.Falten(text), Namensform.Falten(Namensform.Falten(text)));
    }

    private static readonly Gen<string> Name = Gen.Elements("Müller", "Beispiel", "Söhne", "Nord", "Straßen", "Apparatebau", "Muster", "10001").NonEmptyListOf().Select(w => string.Join(' ', w));

    [Property]
    public Property Schreibweise_und_Rechtsform_aendern_den_Schluessel_nicht() =>
        Prop.ForAll(Name.ToArbitrary(), Gen.Elements("", " GmbH", " GmbH & Co. KG", " AG", ", e. K.", " OHG").ToArbitrary(), Gen.Choose(0, 2).ToArbitrary(), (name, form, art) =>
        {
            var geschrieben = art switch { 0 => name.ToUpperInvariant(), 1 => name.Replace(' ', '-'), _ => name.Replace("ü", "ue", StringComparison.Ordinal).Replace("ö", "oe", StringComparison.Ordinal) };
            return Namensform.Schluessel(geschrieben + form) == Namensform.Schluessel(name);
        });
}

public class KontaktformTests
{
    [Theory]
    [InlineData("+49 (0)30 1234-5", "493012345")]
    [InlineData("0049 30 12345", "493012345")]
    [InlineData("030/12345", "493012345")]
    [InlineData("12345", "12345")]
    [InlineData("0800 abc", null)]
    [InlineData("--", null)]
    [InlineData(null, null)]
    public void Telefon_in_jeder_Schreibweise_gleich(string? text, string? erwartet) => Assert.Equal(erwartet, Kontaktform.Telefonschluessel(text, "DE"));

    [Fact]
    public void Vorwahl_folgt_dem_Land()
    {
        Assert.Equal("431234", Kontaktform.Telefonschluessel("01234", "AT"));
        Assert.Equal("01234", Kontaktform.Telefonschluessel("01234", ""));
    }

    [Theory]
    [InlineData("einkauf@Kunde1.Example.com", "kunde1.example.com")]
    [InlineData("wer@gmx.de", null)] // Privatpostfach sagt nichts über die Firma
    [InlineData("ohne-at.example.com", null)]
    [InlineData("a b@example.com", null)]
    [InlineData("a@example", null)]
    public void Firmendomaene_der_EMail(string text, string? erwartet) => Assert.Equal(erwartet, Kontaktform.Domaene(text));
}
