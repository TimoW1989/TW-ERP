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

    /// <summary>Umgerechnet wird nicht. 9.500 CHF können mehr als 10.000 € sein und 100 KWD sind es fast: Ohne Kurs entscheidet immer eine zweite Person, nie die Grenze in Euro.</summary>
    [Fact]
    public void In_fremder_Waehrung_gilt_die_Grenze_in_Euro_nicht()
    {
        string Text(Freigabefall fall) => Assert.Single(Freigaberegel.Gruende(fall, Freigabegrenzen.AbWerk)).Text.Replace('\u00a0', ' ');
        var euro = Fall(Zeile(23_300m, 23_300m));
        Assert.Equal("Angebotswert 23.300,00 € über 10.000,00 €", Text(euro));
        Assert.Equal("Angebotswert 9.500,00 CHF: ohne Umrechnung nicht mit der Grenze in Euro vergleichbar", Text(Fall(Zeile(9_500m, 9_500m)) with { Waehrung = "CHF" }));
        Assert.Equal("Angebotswert 100,00 KWD: ohne Umrechnung nicht mit der Grenze in Euro vergleichbar", Text(Fall(Zeile(100m)) with { Waehrung = "KWD" }));
        // Preis von Hand ohne Vergleich: 100 € sind frei, 100 KWD nicht.
        Assert.Empty(Arten(Fall(Zeile(100m, null))));
        var ohneVergleich = Fall(Zeile(100m, null)) with { Waehrung = "KWD" };
        Assert.Equal([Freigabeart.Angebotswert, Freigabeart.FreierPreis], Arten(ohneVergleich));
        Assert.Equal("Preis von Hand in KWD ohne Vergleichspreis in Position 10", Freigaberegel.Gruende(ohneVergleich, Freigabegrenzen.AbWerk)[1].Text);
        Assert.Equal([Freigabeart.Angebotswert], Freigaberegel.Gruende(ohneVergleich, Freigabegrenzen.AbWerk with { FreierPreisEuro = null }).Select(g => g.Art));
    }

    /// <summary>Freigegeben sind 9.500 CHF. Sie gelten weiter; ein höherer Wert in CHF oder eine andere Währung ist ein neuer Fall. Eine Freigabe von früher kennt keine Währung.</summary>
    [Fact]
    public void Freigabe_in_fremder_Waehrung_gilt_fuer_ihren_Wert()
    {
        var frei = Fall(Zeile(9_500m, 9_500m)) with { Waehrung = "CHF" };
        IReadOnlyList<string> Seit(Freigabefall jetzt) => Freigaberegel.Verschlechtert(frei, jetzt, Freigabegrenzen.AbWerk);
        Assert.Empty(Seit(frei));
        Assert.Equal(["höherer Angebotswert"], Seit(frei with { Hoechstwert = 9_500.01m }));
        Assert.Equal(["andere Währung"], Seit(frei with { Waehrung = "KWD" }));
        Assert.Equal(["andere Währung"], Seit(frei with { Waehrung = null }));
        Assert.Empty(Freigaberegel.Verschlechtert(frei with { Waehrung = null }, frei, Freigabegrenzen.AbWerk));
    }

    [Theory]
    [InlineData("95.01", false)] // (100 − 95,01) ÷ 100 = 4,99 %
    [InlineData("95.00", false)] // genau 5 %
    [InlineData("94.99", true)] // 5,01 %
    [InlineData("104.00", false)] // Aufschlag
    public void Nachlass_um_fuenf_Prozent(string preis, bool noetig) =>
        Assert.Equal(noetig, Arten(Fall(Zeile(Zahl(preis)))).Contains(Freigabeart.Nachlass));

    /// <summary>
    /// Die Grenze ist der Preis, den „5 %“ ergibt, auf Cent: 21,94 × 0,95 = 20,843 → 20,84; 0,10 × 0,95 = 0,095 → 0,10; 0,05 × 0,95 = 0,0475 → 0,05; 1,37 × 0,95 = 1,3015 → 1,30;
    /// 1.234,56 × 0,95 = 1.172,832 → 1.172,83. Ein Cent darunter braucht die Freigabe.
    /// </summary>
    [Theory]
    [InlineData("21.94", "20.84")]
    [InlineData("0.10", "0.10")]
    [InlineData("0.05", "0.05")]
    [InlineData("1.37", "1.30")]
    [InlineData("1234.56", "1172.83")]
    public void Genau_fuenf_Prozent_auf_Cent_gerundet_sind_frei(string ausgang, string frei)
    {
        decimal a = Zahl(ausgang), p = Zahl(frei);
        Assert.Equal(p, Preisrechnung.MitNachlass(a, 5m));
        Assert.Empty(Arten(Fall(Zeile(p, a))));
        Assert.Equal([Freigabeart.Nachlass], Arten(Fall(Zeile(p - 0.01m, a))));
        // Auch nachträglich: Ein neuer Vergleichspreis, zu dem der alte Preis genau 5 % Nachlass ist, stört eine Freigabe nicht.
        Assert.Empty(Freigaberegel.Verschlechtert(Fall(Zeile(p, p)), Fall(Zeile(p, a)), Freigabegrenzen.AbWerk));
        Assert.Single(Freigaberegel.Verschlechtert(Fall(Zeile(p - 0.01m, p - 0.01m)), Fall(Zeile(p - 0.01m, a)), Freigabegrenzen.AbWerk));
    }

    [Fact]
    public void In_der_Staffel_zaehlt_jede_Stufe_fuer_sich()
    {
        // 21,94 → 20,84 frei und 19,99 × 0,95 = 18,9905 → 18,99 frei; 18,98 nicht: (19,99 − 18,98) ÷ 19,99 = 5,05 %, gerundet „5,1 %“.
        Assert.Empty(Arten(Fall(Zeile(20.84m, 21.94m, menge: 1), Zeile(18.99m, 19.99m, menge: 50))));
        var g = Assert.Single(Freigaberegel.Gruende(Fall(Zeile(20.84m, 21.94m, menge: 1), Zeile(18.98m, 19.99m, menge: 50)), Freigabegrenzen.AbWerk));
        Assert.Equal("Nachlass 5,1\u00a0% über 5\u00a0%", g.Text);
    }

    [Fact]
    public void Ohne_Recht_auf_die_Preisgrenze_steht_sie_nur_allein_und_ohne_Einzelheit_da()
    {
        var beide = Freigaberegel.Gruende(Fall(Zeile(79m, 100m, 80m)), Freigabegrenzen.AbWerk);
        Assert.Equal([Freigabeart.Nachlass, Freigabeart.Preisgrenze], beide.Select(g => g.Art));
        // Freigegeben werden muss ohnehin: Dass auch die Preisgrenze unterschritten ist, wäre eine Auskunft über sie.
        Assert.Equal(["Nachlass 21\u00a0% über 5\u00a0%"], Freigaberegel.Neutral(beide));
        Assert.Equal(["Preisabweichung"], Freigaberegel.Neutral(Freigaberegel.Gruende(Fall(Zeile(79m, 79m, 80m)), Freigabegrenzen.AbWerk)));
    }

    /// <summary>Beim Tippen darf der Stand nicht von der Preisgrenze abhängen, sonst findet sie, wer oft genug probiert.</summary>
    [Property(MaxTest = 1000)]
    public Property Ohne_Preisgrenze_geprueft_haengt_nichts_an_ihr() => Prop.ForAll(Preise, x =>
    {
        decimal ausgang = x.Ausgang / 100m, preis = x.Preis / 100m, neu = x.Neu / 100m, grenze = x.Grenze / 100m;
        Freigabefall Mit(decimal p, decimal? g) => Fall(Zeile(p, ausgang, g, unbekannt: g is null)).OhnePreisgrenze();
        return Mit(preis, grenze).Zeilen.SequenceEqual(Mit(preis, null).Zeilen)
            && Freigaberegel.Gruende(Mit(preis, grenze), Freigabegrenzen.AbWerk).All(g => g.Art != Freigabeart.Preisgrenze)
            && Freigaberegel.Verschlechtert(Mit(preis, grenze), Mit(neu, grenze), Freigabegrenzen.AbWerk).SequenceEqual(Freigaberegel.Verschlechtert(Mit(preis, 1m), Mit(neu, 2m), Freigabegrenzen.AbWerk));
    });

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
    public void Offener_Wert_nach_einer_Teilabsage()
    {
        Guid a = Guid.CreateVersion7(), b = Guid.CreateVersion7(), w = Guid.CreateVersion7(), k = Guid.CreateVersion7(), k2 = Guid.CreateVersion7(), c = Guid.CreateVersion7();
        Wertgruppe[] satz = [new(a, 4000m, Zaehlweise.Normal, false, null), new(k, 198m, Zaehlweise.Normal, true, a), new(b, 3000m, Zaehlweise.Alternative, false, a), new(k2, 50m, Zaehlweise.Alternative, true, b), new(w, 600m, Zaehlweise.Optional, false, null), new(c, 718.20m, Zaehlweise.Normal, false, null)];
        decimal Offen(params Guid[] ab) => Summenregel.OffenerWert(satz, ab.ToHashSet());
        // 4.000 + 198 Werkzeug + 718,20 = 4.916,20; die Wunschposition (600) zählt nie mit.
        Assert.Equal(4916.20m, Offen());
        Assert.Equal(4198m, Offen(c));
        // Hauptposition abgesagt: Ihr Werkzeug fällt mit weg, offen ist noch die Alternative mit ihrem: 3.000 + 50 + 718,20 = 3.768,20.
        Assert.Equal(3768.20m, Offen(a));
        Assert.Equal(718.20m, Offen(a, b));
        Assert.Equal(0m, Offen(a, b, c));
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

    /// <summary>Ohne lesbare Grenze braucht jeder Preis unter dem kalkulierten oder ohne ihn die Freigabe. Ist sie erteilt, gilt sie, bis der Preis sinkt.</summary>
    [Fact]
    public void Freigabe_ohne_lesbare_Preisgrenze_gilt()
    {
        foreach (var ausgang in new decimal?[] { null, 100m })
        {
            var frei = Fall(Zeile(97m, ausgang, unbekannt: true));
            Assert.Equal([Freigabeart.Preisgrenze], Arten(frei));
            Assert.Empty(Freigaberegel.Verschlechtert(frei, frei, Freigabegrenzen.AbWerk));
            Assert.Empty(Freigaberegel.Verschlechtert(frei, Fall(Zeile(98m, ausgang, unbekannt: true)), Freigabegrenzen.AbWerk));
            Assert.Single(Freigaberegel.Verschlechtert(frei, Fall(Zeile(96.99m, ausgang, unbekannt: true)), Freigabegrenzen.AbWerk));
        }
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
        return gruende.Count > 0 == (preis > 10_000m || preis < Math.Round(ausgang * 0.95m, 2, MidpointRounding.AwayFromZero) || preis < grenze)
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
