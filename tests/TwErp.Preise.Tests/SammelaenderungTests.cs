using System.Globalization;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Tests;

public class SammelaenderungTests
{
    private static readonly DateOnly Heute = new(2027, 1, 10);

    private static decimal D(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);

    [Theory]
    // 6,80 × 1,04 = 7,072 → 7,07. 6,20 × 1,04 = 6,448 → 6,45. 0,1234 × 1,04 = 0,128336 → vier Stellen wie bisher: 0,1283. 12,50 × 0,97 = 12,125 → 12,13 (kaufmännisch).
    [InlineData("6.80", "4", "7.07")]
    [InlineData("6.20", "4", "6.45")]
    [InlineData("0.1234", "4", "0.1283")]
    [InlineData("12.50", "-3", "12.13")]
    [InlineData("7", "2.5", "7.18")] // 7,175 → 7,18
    [InlineData("0.10", "4", "0.10")] // 0,104 → 0,10: bleibt gleich, die Vorschau nennt es
    public void Prozent_rundet_kaufmaennisch_auf_die_Stellen_des_alten_Preises(string alt, string prozent, string neu) =>
        Assert.Equal(D(neu), Sammelregeln.Neu(D(alt), 1m, new(Aenderungsart.Prozent, D(prozent))));

    [Theory]
    // Je Einheit: 0,20 je kg sind bei einem Preis je 100 kg 20,00.
    [InlineData("6.80", "1", "0.20", "7.00")]
    [InlineData("680", "100", "0.20", "700")]
    [InlineData("6.80", "1", "-0.35", "6.45")]
    [InlineData("6.80", "1", "0.005", "6.805")]
    public void Betrag_gilt_je_Einheit(string alt, string je, string betrag, string neu) => Assert.Equal(D(neu), Sammelregeln.Neu(D(alt), D(je), new(Aenderungsart.Betrag, D(betrag), "KG")));

    [Fact]
    public void Zeilen_mit_anderer_Einheit_und_Mindestpreise_bleiben()
    {
        var zeile = new Blattzeile(1, "A1", null, null, "STK", 1m, [new(0, 5m), new(10, 4m)], 90m);
        Assert.Same(zeile, Sammelregeln.Aendere(zeile, new(Aenderungsart.Betrag, 1m, "KG")).Wert);
        // 5 × 1,1 = 5,50; 4 × 1,1 = 4,40.
        var neu = Sammelregeln.Aendere(zeile, new(Aenderungsart.Prozent, 10m)).Wert;
        Assert.Equal([new(0, 5.5m), new(10, 4.4m)], neu.Staffel);
        Assert.Equal(90m, neu.Mindestpreis);
        // 4 − 4 = 0: kein Preis, sondern ein Fehler.
        Assert.Contains("größer als 0", Sammelregeln.Aendere(zeile, new(Aenderungsart.Betrag, -4m, "STK")).Fehler, StringComparison.Ordinal);
    }

    [Fact]
    public void Nichts_gilt_rueckwirkend()
    {
        var a = new Preisaenderung(Aenderungsart.Prozent, 4m);
        Assert.Empty(Sammelregeln.Pruefe(a, Heute, null, Heute));
        Assert.Equal(["gueltigAb"], Sammelregeln.Pruefe(a, Heute.AddDays(-1), null, Heute).Keys);
        Assert.Equal(["gueltigBis"], Sammelregeln.Pruefe(a, Heute, Heute.AddDays(-1), Heute).Keys);
        Assert.Equal(["wert"], Sammelregeln.Pruefe(a with { Wert = 0 }, Heute, null, Heute).Keys);
        Assert.Equal(["wert"], Sammelregeln.Pruefe(a with { Wert = -100 }, Heute, null, Heute).Keys);
        Assert.Equal(["einheit"], Sammelregeln.Pruefe(new(Aenderungsart.Betrag, 1m), Heute, null, Heute).Keys);
    }

    [Fact]
    public void Hindernisse_je_Liste()
    {
        DateOnly ab = new(2027, 7, 1);
        Assert.Null(Sammelregeln.Hindernis("500000", (1, new(2026, 1, 1), null), null, ab, null));
        Assert.Contains("nicht freigegeben", Sammelregeln.Hindernis("500000", null, 1, ab, null), StringComparison.Ordinal);
        Assert.Contains("500000/2 ist noch ein Entwurf", Sammelregeln.Hindernis("500000", (1, new(2026, 1, 1), null), 2, ab, null), StringComparison.Ordinal);
        // Eine Version, die am selben Tag oder später beginnt, würde überholt, ohne je zu gelten.
        Assert.Contains("beginnt erst am 01.07.2027", Sammelregeln.Hindernis("500000", (2, ab, null), null, ab, null), StringComparison.Ordinal);
        // Endet am 30.06.: Der Vertrag mit dem Kunden wird nicht still verlängert. Am 01.07. enden heißt einen Tag gelten.
        Assert.Contains("„Gültig bis“ angeben", Sammelregeln.Hindernis("500001", (1, new(2027, 1, 1), new(2027, 6, 30)), null, ab, null), StringComparison.Ordinal);
        Assert.Null(Sammelregeln.Hindernis("500001", (1, new(2027, 1, 1), new(2027, 6, 30)), null, ab, new(2027, 12, 31)));
        Assert.Null(Sammelregeln.Hindernis("500001", (1, new(2027, 1, 1), ab), null, ab, null));
    }

    [Property(MaxTest = 500)]
    public Property Neuer_Preis_weicht_hoechstens_um_eine_halbe_Stelle_ab_und_erhaelt_die_Reihenfolge() =>
        Prop.ForAll(Gen.Choose(1, 5_000_000).Two().ToArbitrary(), Gen.Choose(-9_000, 50_000).Where(p => p != 0).ToArbitrary(), Gen.Choose(0, 4).ToArbitrary(), (preise, p, stellen) =>
        {
            var teiler = (decimal)Math.Pow(10, stellen);
            var (a, b) = (Math.Min(preise.Item1, preise.Item2) / teiler, Math.Max(preise.Item1, preise.Item2) / teiler);
            var aenderung = new Preisaenderung(Aenderungsart.Prozent, p / 100m);
            var (na, nb) = (Sammelregeln.Neu(a, 1m, aenderung), Sammelregeln.Neu(b, 1m, aenderung));
            var genau = a + (a * p / 10_000m);
            return Math.Abs(na - genau) <= 0.005m && (a.Scale != b.Scale || na <= nb) && (p > 0 ? na >= a : na <= a);
        });
}
