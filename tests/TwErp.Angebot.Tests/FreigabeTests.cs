using System.Globalization;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Angebot.Domain;

namespace TwErp.Angebot.Tests;

/// <summary>Freigabe durch eine zweite Person: Grenzwerte und was eine Freigabe wieder aufhebt (Konzept Angebot, Abschnitt 6).</summary>
public class FreigabeTests
{
    private static readonly Guid Teil = Guid.CreateVersion7();

    private static decimal Zahl(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);

    private static Freigabezeile Zeile(decimal preis, decimal? ausgang = 100m, decimal? grenze = null, decimal menge = 1, int pe = 1, bool unbekannt = false) =>
        new(Teil, 10, menge, "STK", pe, preis, Preisrechnung.Positionswert(preis, menge, pe), ausgang, grenze, unbekannt);

    private static Freigabefall Fall(params Freigabezeile[] zeilen) => new(zeilen.Sum(z => z.Wert), zeilen.Sum(z => z.Wert), zeilen, 30, "100001", null);

    private static Freigabeart[] Arten(Freigabefall fall) => [.. Freigaberegel.Gruende(fall, Freigabegrenzen.AbWerk).Select(g => g.Art)];

    [Theory]
    [InlineData("9999.99", false)]
    [InlineData("10000.00", false)] // Genau die Grenze ist frei.
    [InlineData("10000.01", true)]
    public void Angebotswert_um_zehntausend_Euro(string wert, bool noetig) =>
        Assert.Equal(noetig, Arten(Fall(Zeile(Zahl(wert), Zahl(wert)))).Contains(Freigabeart.Angebotswert));

    [Theory]
    [InlineData("95.01", false)] // (100 − 95,01) ÷ 100 = 4,99 %
    [InlineData("95.00", false)] // genau 5 %
    [InlineData("94.99", true)] // 5,01 %
    [InlineData("104.00", false)] // Aufschlag
    public void Nachlass_um_fuenf_Prozent(string preis, bool noetig) =>
        Assert.Equal(noetig, Arten(Fall(Zeile(Zahl(preis)))).Contains(Freigabeart.Nachlass));

    [Fact]
    public void Siebzehn_statt_18_32_sind_7_2_Prozent()
    {
        // (18,32 − 17,00) ÷ 18,32 = 1,32 ÷ 18,32 = 7,205 %; Wert 50 × 17 = 850,00.
        var g = Assert.Single(Freigaberegel.Gruende(Fall(Zeile(17.00m, 18.32m, 15m, 50)), Freigabegrenzen.AbWerk));
        Assert.Equal("Nachlass 7,2\u00a0% über 5\u00a0%", g.Text);
    }

    [Theory]
    [InlineData("80.01", false)]
    [InlineData("80.00", false)] // Genau die Preisgrenze deckt die Selbstkosten.
    [InlineData("79.99", true)]
    public void Unter_der_Preisgrenze_immer(string preis, bool noetig)
    {
        // Ausgangspreis gleich dem Preis: kein Nachlass, nur die Preisgrenze entscheidet.
        var gruende = Freigaberegel.Gruende(Fall(Zeile(Zahl(preis), Zahl(preis), 80m)), Freigabegrenzen.AbWerk);
        Assert.Equal(noetig, gruende.Any(g => g.Art == Freigabeart.Preisgrenze));
        Assert.All(gruende, g => Assert.Equal("Preisabweichung", g.Text));
    }

    [Fact]
    public void Ohne_lesbare_Preisgrenze_braucht_jeder_Nachlass_die_Freigabe()
    {
        Assert.Equal([Freigabeart.Preisgrenze], Arten(Fall(Zeile(99.99m, unbekannt: true))));
        Assert.Empty(Arten(Fall(Zeile(100m, unbekannt: true))));
    }

    [Theory]
    [InlineData("500.00", false)]
    [InlineData("500.01", true)]
    public void Freier_Preis_ohne_Vergleich_um_fuenfhundert_Euro(string preis, bool noetig)
    {
        var fall = Fall(Zeile(Zahl(preis), null));
        Assert.Equal(noetig, Arten(fall).Contains(Freigabeart.FreierPreis));
        Assert.Empty(Freigaberegel.Gruende(fall, Freigabegrenzen.AbWerk with { FreierPreisEuro = null }));
    }

    [Fact]
    public void Gueltigkeit_ueber_neunzig_Tage_und_andere_Zahlungsbedingung()
    {
        Assert.Empty(Arten(Fall(Zeile(100m)) with { GueltigkeitTage = 90 }));
        Assert.Equal([Freigabeart.Gueltigkeit, Freigabeart.Zahlungsbedingung], Arten(Fall(Zeile(100m)) with { GueltigkeitTage = 91, Zahlungsbedingung = "90 Tage netto" }));
    }

    [Fact]
    public void Teure_Alternative_zaehlt_fuer_die_Freigabe()
    {
        Guid a = Guid.CreateVersion7(), b = Guid.CreateVersion7(), w = Guid.CreateVersion7(), k = Guid.CreateVersion7();
        // max(4.000, 9.000 + 500 Einmalkosten) + 600 Wunsch + 50 Zuschlag = 10.150; ohne Alternative wären es 4.050.
        Assert.Equal(10_150m, Summenregel.Hoechstwert([new(a, 4000m, Zaehlweise.Normal, false, null), new(b, 9000m, Zaehlweise.Alternative, false, a), new(k, 500m, Zaehlweise.Normal, true, b), new(w, 600m, Zaehlweise.Optional, false, null)], 50m));
    }

    [Fact]
    public void Freigabe_faellt_nur_wenn_etwas_schlechter_wird()
    {
        var frei = Fall(Zeile(90m, 100m, 80m));
        IReadOnlyList<string> Seit(Freigabefall jetzt) => Freigaberegel.Verschlechtert(frei, jetzt, Freigabegrenzen.AbWerk);
        Assert.Empty(Seit(frei));
        Assert.Empty(Seit(Fall(Zeile(92m, 100m, 80m))));
        Assert.Equal(["Position 10: niedrigerer Preis"], Seit(Fall(Zeile(89.99m, 100m, 80m))));
        Assert.Equal(["Position 10: neuer Vergleichspreis"], Seit(Fall(Zeile(90m, 100m, 90.01m))));
        Assert.Equal(["Position 10: neue Menge oder Position mit abweichendem Preis"], Seit(Fall(Zeile(90m, 100m, 80m), Zeile(90m, 100m, 80m, 5))));
        Assert.Equal(["anderer Kunde"], Seit(frei with { Partner = "100002" }));
        Assert.Equal(["länger gültig"], Seit(frei with { GueltigkeitTage = 91 }));
        Assert.Equal(["andere Zahlungsbedingung"], Seit(frei with { Zahlungsbedingung = "90 Tage netto" }));
        Assert.Equal(["höherer Angebotswert"], Seit(frei with { Hoechstwert = 10_000.01m }));
        Assert.Empty(Seit(frei with { Hoechstwert = 10_000m }));
    }

    [Fact]
    public void Andere_Preiseinheit_mit_gleichem_Preis_hebt_nichts_auf()
    {
        // 0,90 € je Stück = 90 € je 100.
        var frei = Fall(Zeile(0.90m, 1.00m, 0.80m, 1000));
        Assert.Empty(Freigaberegel.Verschlechtert(frei, Fall(Zeile(90m, 100m, 80m, 1000, 100)), Freigabegrenzen.AbWerk));
        Assert.Single(Freigaberegel.Verschlechtert(frei, Fall(Zeile(89m, 100m, 80m, 1000, 100)), Freigabegrenzen.AbWerk));
    }

    private static readonly Arbitrary<(int Ausgang, int Preis, int Neu, int Grenze)> Preise = (
        from a in Gen.Choose(1, 2_000_000)
        from p in Gen.Choose(1, 2_000_000)
        from n in Gen.Choose(1, 2_000_000)
        from g in Gen.Choose(1, 2_000_000)
        select (a, p, n, g)).ToArbitrary();

    /// <summary>Kein Grund ohne überschrittene Grenze, und kein Text verrät die Preisgrenze.</summary>
    [Property(MaxTest = 1000)]
    public Property Gruende_genau_dann_wenn_eine_Grenze_ueberschritten_ist() => Prop.ForAll(Preise, x =>
    {
        decimal ausgang = x.Ausgang / 100m, preis = x.Preis / 100m, grenze = x.Grenze / 100m;
        var gruende = Freigaberegel.Gruende(Fall(Zeile(preis, ausgang, grenze)), Freigabegrenzen.AbWerk);
        return gruende.Count > 0 == (preis > 10_000m || preis < ausgang * 0.95m || preis < grenze)
            && gruende.Where(g => g.Art == Freigabeart.Preisgrenze).All(g => g.Text == Freigaberegel.Preisabweichung);
    });

    /// <summary>Jeder niedrigere Preis hebt die Freigabe auf, ein gleicher nie.</summary>
    [Property(MaxTest = 1000)]
    public Property Niedrigerer_Preis_hebt_die_Freigabe_immer_auf() => Prop.ForAll(Preise, x =>
    {
        decimal ausgang = x.Ausgang / 100m, preis = x.Preis / 100m, neu = x.Neu / 100m, grenze = x.Grenze / 100m;
        var frei = Fall(Zeile(preis, ausgang, grenze));
        return Freigaberegel.Verschlechtert(frei, frei, Freigabegrenzen.AbWerk).Count == 0
            && (neu >= preis || Freigaberegel.Verschlechtert(frei, Fall(Zeile(neu, ausgang, grenze)), Freigabegrenzen.AbWerk).Count > 0);
    });
}
