using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Tests;

/// <summary>Prüfziffern: je Land ein von Hand gerechneter Referenzwert (Leitplanke Q5) mit der Ziffernfolge 1 2 3 …, dazu Eigenschaften.</summary>
public class UstIdNrTests
{
    /// <remarks>
    /// DE, Modulus 11,10 über 1 2 3 4 5 6 7 8, Start P = 10; S = (Ziffer + P) mod 10 (0 → 10), P = 2 · S mod 11:
    /// 1: S 1, P 2 · 2: S 4, P 8 · 3: S 1, P 2 · 4: S 6, P 1 · 5: S 6, P 1 · 6: S 7, P 3 · 7: S 10, P 9 · 8: S 7, P 3 → 11 − 3 = 8.
    /// AT: 1+3+5+7 = 16, verdoppelt 2, 4, 6 → 4 + 8 + (1+2) = 15; 31 + 4 = 35 → 10 − 5 = 5.
    /// BE: 01234567 mod 97 = 1234567 − 12727 · 97 = 48 → 97 − 48 = 49.
    /// DK: 2·1+7·2+6·3+5·4+4·5+3·6+2·7 = 106; 106 + 4 = 110 = 10 · 11.
    /// FI: 7·1+9·2+10·3+5·4+8·5+4·6+2·7 = 153 = 13 · 11 + 10 → 11 − 10 = 1.
    /// LU: 123456 − 1387 · 89 = 13.
    /// PL: 6·1+5·2+7·3+2·4+3·5+4·6+5·7+6·8+7·0 = 167 = 15 · 11 + 2.
    /// IT (Luhn): 1+3+5+7+9 = 25, verdoppelt 2, 4, 6, 8, 0 → 4+8+3+7+0 = 22; 47 + 3 = 50.
    /// </remarks>
    [Theory]
    [InlineData("DE123456788", "DE")]
    [InlineData("ATU12345675", "AT")]
    [InlineData("BE0123456749", "BE")]
    [InlineData("DK12345674", "DK")]
    [InlineData("FI12345671", "FI")]
    [InlineData("LU12345613", "LU")]
    [InlineData("PL1234567802", "PL")]
    [InlineData("IT12345678903", "IT")]
    public void Referenzwert_ist_gueltig_und_jede_andere_Endziffer_falsch(string nummer, string land)
    {
        Assert.Null(UstIdNr.Pruefe(nummer, land));
        foreach (var ziffer in "0123456789".Where(z => z != nummer[^1]))
        {
            Assert.Contains("Prüfziffer", UstIdNr.Pruefe(nummer[..^1] + ziffer, land), StringComparison.Ordinal);
        }
    }

    /// <summary>Rest 10 bei Polen und Finnland: diese Nummern werden nie vergeben, keine Endziffer ist richtig.</summary>
    [Fact]
    public void Nummern_mit_Rest_zehn_gibt_es_nicht()
    {
        // PL 123456789: 6+10+21+8+15+24+35+48+63 = 230 = 20 · 11 + 10
        Assert.All("0123456789", z => Assert.NotNull(UstIdNr.Pruefe($"PL123456789{z}", "PL")));
    }

    [Theory]
    [InlineData("NL123456789B01", "NL")]
    [InlineData("FR12123456789", "FR")]
    [InlineData("EL123456789", "GR")]
    [InlineData("SE123456789001", "SE")]
    [InlineData("DE123456788", "CH")] // Schweizer Firma mit Registrierung in der EU
    public void Ohne_eindeutige_Pruefziffer_zaehlt_nur_der_Aufbau(string nummer, string land) => Assert.Null(UstIdNr.Pruefe(nummer, land));

    [Theory]
    [InlineData("DE12345678", "DE", "9 Ziffern")]
    [InlineData("DE12345678A", "DE", "9 Ziffern")]
    [InlineData("ATU12345675", "DE", "verlangt DE")]
    [InlineData("GR123456789", "GR", "Länderkürzel")]
    [InlineData("123456788", "DE", "Länderkürzel")]
    [InlineData("D", "DE", "Länderkürzel")]
    [InlineData("XX1", "CH", "Länderkürzel")]
    public void Falscher_Aufbau_wird_benannt(string nummer, string land, string teil) => Assert.Contains(teil, UstIdNr.Pruefe(nummer, land), StringComparison.Ordinal);

    [Fact]
    public void Schreibweise_wird_vereinheitlicht()
    {
        Assert.Equal("DE123456788", UstIdNr.Normalisieren(" de 123.456-788 "));
        Assert.Null(UstIdNr.Normalisieren("  "));
        Assert.Null(UstIdNr.Normalisieren(null));
    }

    private static readonly Gen<int[]> AchtZiffern = Gen.Choose(0, 9).ArrayOf(8);

    private static string Deutsche(int[] ziffern) => Enumerable.Range(0, 10).Select(p => $"DE{string.Concat(ziffern)}{p}").Single(n => UstIdNr.Pruefe(n, "DE") is null);

    /// <summary>Zu jeder Ziffernfolge genau eine Prüfziffer, und jeder einzelne Tippfehler fällt auf.</summary>
    [Property]
    public Property Deutsche_Pruefziffer_ist_eindeutig_und_findet_jeden_einzelnen_Tippfehler() =>
        Prop.ForAll(AchtZiffern.ToArbitrary(), Gen.Choose(0, 8).ToArbitrary(), Gen.Choose(1, 9).ToArbitrary(), (ziffern, stelle, um) =>
        {
            var n = Deutsche(ziffern).ToCharArray();
            n[2 + stelle] = (char)('0' + ((n[2 + stelle] - '0' + um) % 10));
            return UstIdNr.Pruefe(new string(n), "DE") is not null;
        });

    [Theory]
    [InlineData("DE", null, "Inland")]
    [InlineData("DE", "DE123456788", "Inland")]
    [InlineData("AT", "ATU12345675", "EuMitUstIdNr")]
    [InlineData("AT", null, null)] // offen, bis die Nummer da ist
    [InlineData("CH", null, "Drittland")]
    [InlineData("US", null, "Drittland")]
    public void Steuerfall_aus_Land_und_Nummer(string land, string? nummer, string? erwartet) => Assert.Equal(erwartet, UstIdNr.Steuerfallvorschlag(land, nummer)?.ToString());

    [Fact]
    public void Laender_sind_eindeutig_und_haben_eine_bekannte_Sprache()
    {
        Assert.Equal(Laender.Alle.Count, Laender.Alle.Select(l => l.Kennung).Distinct().Count());
        Assert.Equal(27, Laender.Alle.Count(l => l.Eu));
        Assert.All(Laender.Alle, l => Assert.Contains(Laender.Sprachen, s => s.Kennung == l.Sprache));
        Assert.Equal("en", Laender.Sprache(null, "DK"));
        Assert.Equal("de", Laender.Sprache("de", "DK"));
    }
}
