using System.Numerics;
using FsCheck.Xunit;
using TwErp.Druck.Domain;

namespace TwErp.Druck.Tests;

/// <summary>Aufbau und Prüfziffern der eigenen Kennnummern. Beispiele sind die veröffentlichten Muster-IBANs oder Nummern aus Nullen.</summary>
public sealed class KennnummernTests
{
    private static string Iban(string land, string konto)
    {
        var ziffern = string.Concat((konto + land + "00").Select(z => char.IsAsciiDigit(z) ? $"{z}" : $"{z - 'A' + 10}"));
        return $"{land}{98 - (int)(BigInteger.Parse(ziffern, System.Globalization.CultureInfo.InvariantCulture) % 97):00}{konto}";
    }

    private static string Deutsche(ulong saat) => Iban("DE", $"{saat % 1_000_000_000_000_000_000:D18}");

    [Theory]
    [InlineData("DE89 3704 0044 0532 0130 00", true)]
    [InlineData("AT61 1904 3002 3457 3201", true)]
    [InlineData("GB29 NWBK 6016 1331 9268 19", true)]
    [InlineData("nl91 abna 0417 1643 00", true)]
    [InlineData("DE88 3704 0044 0532 0130 00", false)]
    [InlineData("DE89 3704 0044 0532 0130 0", false)]
    [InlineData("DE89 3704 0044 0532 0130 0O", false)]
    [InlineData("DE89-3704-0044-0532-0130-00", false)]
    [InlineData("3704 0044 0532 0130 00", false)]
    [InlineData("AT61 1904 3002 3457 32011", false)]
    [InlineData("", false)]
    public void Iban_Beispiele(string iban, bool gueltig) => Assert.Equal(gueltig, Kennnummern.PruefeIban(Kennnummern.Kompakt(iban) ?? "") is null);

    /// <summary>Gegen eine zweite Rechnung mit großen Zahlen.</summary>
    [Property(MaxTest = 300)]
    public void Errechnete_Iban_gilt_auch_in_Vierergruppen(ulong saat)
    {
        var iban = Deutsche(saat);
        Assert.Null(Kennnummern.PruefeIban(iban));
        Assert.Equal(iban, Kennnummern.Kompakt(Kennnummern.IbanLesbar(iban)));
        Assert.DoesNotContain(' ', Kennnummern.IbanLesbar(iban));
    }

    /// <summary>Jede einzelne falsche Ziffer und jeder Dreher benachbarter Ziffern fällt auf.</summary>
    [Property(MaxTest = 300)]
    public void Tippfehler_und_Zahlendreher_fallen_auf(ulong saat, byte stelle, byte plus)
    {
        var iban = Deutsche(saat).ToCharArray();
        var i = 2 + (stelle % 20);
        var falsch = (char[])iban.Clone();
        falsch[i] = (char)('0' + ((falsch[i] - '0' + 1 + (plus % 9)) % 10));
        Assert.NotNull(Kennnummern.PruefeIban(new(falsch)));

        var j = 4 + (stelle % 17);
        var dreher = (char[])iban.Clone();
        (dreher[j], dreher[j + 1]) = (dreher[j + 1], dreher[j]);
        Assert.Equal(dreher[j] == dreher[j + 1], Kennnummern.PruefeIban(new(dreher)) is null);
    }

    [Theory]
    [InlineData("COBADEFFXXX", true)]
    [InlineData("COBADEFF", true)]
    [InlineData("COBADEFFX", false)]
    [InlineData("C0BADEFF", false)]
    public void Bic(string bic, bool gueltig) => Assert.Equal(gueltig, Kennnummern.PruefeBic(bic) is null);

    [Property(MaxTest = 200)]
    public void UstIdNr_hat_genau_eine_passende_Pruefziffer(uint saat)
    {
        var stamm = $"DE{saat % 100_000_000:D8}";
        Assert.Single(Enumerable.Range(0, 10), z => Kennnummern.PruefeUstIdNr($"{stamm}{z}") is null);
    }

    [Theory]
    [InlineData("DE000000003", true)]
    [InlineData("DE000000004", false)]
    [InlineData("DE00000003", false)]
    [InlineData("ATU00000000", false)]
    public void UstIdNr(string nummer, bool gueltig) => Assert.Equal(gueltig, Kennnummern.PruefeUstIdNr(nummer) is null);

    [Fact]
    public void Weitere_Nummern()
    {
        Assert.Null(Kennnummern.PruefeWirtschaftsIdNr("DE000000003-00001"));
        Assert.NotNull(Kennnummern.PruefeWirtschaftsIdNr("DE000000003"));
        Assert.Null(Kennnummern.PruefeSteuernummer("000/000/00000"));
        Assert.NotNull(Kennnummern.PruefeSteuernummer("12345"));
        Assert.Equal("HRB 12345 B", Kennnummern.Registernummer("hrb12345 b"));
        Assert.Null(Kennnummern.PruefeRegisternummer("HRB 12345 B", "HRB"));
        Assert.NotNull(Kennnummern.PruefeRegisternummer("HRA 12345", "HRB"));
        Assert.NotNull(Kennnummern.PruefeRegisternummer("12345", "HRA"));
        Assert.Null(Kennnummern.PruefeRegisternummer("GnR 7", null));
    }
}
