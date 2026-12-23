using TwErp.Angebot.Domain;

namespace TwErp.Angebot.Tests;

/// <summary>Rechenbeispiele aus Abschnitt 11 des Konzepts Angebot, jedes von Hand nachgerechnet (Q5).</summary>
public class PreisrechnungTests
{
    [Fact]
    public void Beispiel_1_Positionswert_aus_dem_gerundeten_Preis()
    {
        // 18,32 × 50 = 916,00
        Assert.Equal(916.00m, Preisrechnung.Positionswert(18.32m, 50, 1));
    }

    [Fact]
    public void Beispiel_2_und_3_Kleinteil_mit_Preiseinheit_1_und_100()
    {
        // 3,1327 → 3,13; × 500 = 1.565,00. Ungerundet 3,1327 × 500 = 1.566,35: Es fehlen 1,35 € = 0,0862 %.
        Assert.Equal(3.13m, Preisrechnung.Ausgang(3.1327m, 1));
        Assert.Equal(1565.00m, Preisrechnung.Positionswert(3.13m, 500, 1));
        Assert.Equal(0.0862m, Math.Round(Preisrechnung.Rundungsanteil(3.1327m, 1) * 100m, 4));
        // 3,1327 × 100 = 313,27; × 500 ÷ 100 = 1.566,35.
        Assert.Equal(313.27m, Preisrechnung.Ausgang(3.1327m, 100));
        Assert.Equal(1566.35m, Preisrechnung.Positionswert(313.27m, 500, 100));
    }

    [Theory]
    // 3,1327: PE 1 0,086 % zu grob; PE 10 = 31,33 statt 31,327: 0,003 ÷ 31,327 = 0,0096 %.
    [InlineData("3.1327", "500", 10)]
    // 18,32 geht ohne Rundung auf.
    [InlineData("18.32", "50", 1)]
    // 0,0123: PE 100 = 1,23 genau.
    [InlineData("0.0123", "1000", 100)]
    // 0,01237: PE 100 = 1,24 statt 1,237 (0,24 %); PE 1000 = 12,37 genau.
    [InlineData("0.01237", "1000", 1000)]
    // Bei 50 Stück bleibt höchstens PE 10, auch wenn sie nicht genügt.
    [InlineData("0.01237", "50", 10)]
    // Preiseinheit 100 bei Menge 1 ist unbrauchbar.
    [InlineData("0.01237", "1", 1)]
    [InlineData("0.01237", "0.5", 1)]
    [InlineData("0", "500", 1)]
    public void Preiseinheit_wird_so_klein_wie_moeglich_vorgeschlagen(string je, string menge, int erwartet) =>
        Assert.Equal(erwartet, Preisrechnung.Preiseinheit([(Zahl(je), Zahl(menge))]));

    [Fact]
    public void Alle_Mengen_einer_Position_bekommen_dieselbe_Preiseinheit()
    {
        // 11,557 je Stück bei 1 Stk: PE 1 = 11,56, Fehler 0,003 ÷ 11,557 = 0,026 %, allein genügte sie. 5,3934 → 5,39: 0,0034 ÷ 5,3934 = 0,063 %, zu grob;
        // PE 10 = 53,93: 0,004 ÷ 53,934 = 0,007 %. 4,2357 → 4,24: 0,10 %; PE 10 = 42,36: 0,003 ÷ 42,357 = 0,007 %. 115,57 je 10 geht genau auf: überall 10.
        Assert.Equal(1, Preisrechnung.Preiseinheit([(11.557m, 1m)]));
        Assert.Equal(10, Preisrechnung.Preiseinheit([(11.557m, 1m), (5.3934m, 10m), (4.2357m, 50m)]));
        // Eine Menge ohne Preis hält die anderen nicht auf und zählt auch nicht als größte.
        Assert.Equal(10, Preisrechnung.Preiseinheit([(0.01237m, 50m), (null, 1000m)]));
        Assert.Equal(1, Preisrechnung.Preiseinheit([(null, 1000m)]));
        Assert.Equal(1, Preisrechnung.Preiseinheit([]));
    }

    [Fact]
    public void Beispiel_4_Nachlass_drei_Prozent()
    {
        // 18,32 × 0,97 = 17,7704 → 17,77; × 50 = 888,50.
        var preis = Preisrechnung.MitNachlass(18.32m, 3m);
        Assert.Equal(17.77m, preis);
        Assert.Equal(888.50m, Preisrechnung.Positionswert(preis, 50, 1));
    }

    [Fact]
    public void Halbe_Cent_gehen_von_der_Null_weg()
    {
        // 0,50 × 0,99 = 0,495 → 0,50; 1,25 × 0,98 = 1,225 → 1,23 (kaufmännisch, nicht zur geraden Ziffer).
        Assert.Equal(0.50m, Preisrechnung.MitNachlass(0.50m, 1m));
        Assert.Equal(1.23m, Preisrechnung.MitNachlass(1.25m, 2m));
    }

    [Fact]
    public void Beispiel_5_Preis_von_Hand_und_die_Grenze_fuenf_Prozent()
    {
        // (18,32 − 17,00) ÷ 18,32 = 1,32 ÷ 18,32 = 7,205 %.
        var abweichung = Preisrechnung.Abweichung(18.32m, 17.00m)!.Value;
        Assert.Equal(7.205m, Math.Round(abweichung, 3));
        Assert.Equal("Nachlass 7,2\u00a0% über 5\u00a0%", Assert.Single(Freigaberegel.Gruende(850m, abweichung, Freigabegrenzen.AbWerk)));
        // Aufschlag: (18,32 − 19,00) ÷ 18,32 = −3,71 %.
        Assert.Equal(-3.71m, Math.Round(Preisrechnung.Abweichung(18.32m, 19.00m)!.Value, 2));
        Assert.Null(Preisrechnung.Abweichung(null, 17m));
        Assert.Null(Preisrechnung.Abweichung(0m, 17m));
    }

    [Fact]
    public void Beispiel_6_und_7_Summe_ohne_Alternativen()
    {
        // 888,50 + 316,20 + 450,00 = 1.654,70; die Alternative zu 925,00 ändert nichts.
        Wertposition[] drei = [new([888.50m]), new([316.20m]), new([450.00m])];
        Assert.Equal(1654.70m, Summenregel.Berechne(drei).Netto);
        var mit = Summenregel.Berechne([.. drei, new([925.00m], Zaehlweise.Alternative), new([80m, 70m], Zaehlweise.Optional), new([])]);
        Assert.Equal(new(1654.70m, false, 1654.70m, null, null), mit);
    }

    [Fact]
    public void Beispiel_8_Staffelangebot_hat_keine_Summe_aber_einen_Angebotswert()
    {
        // 18,32×50 = 916, 15,50×200 = 3.100, 13,80×500 = 6.900: Es zählt die größte.
        var s = Summenregel.Berechne([new([916m, 3100m, 6900m])], 19m);
        Assert.Equal(new(null, true, 6900m, null, null), s);
        Assert.Empty(Freigaberegel.Gruende(s.Angebotswert, null, Freigabegrenzen.AbWerk));
    }

    [Fact]
    public void Steuer_und_Endbetrag_nur_mit_Schalter_und_Summe()
    {
        // 1.654,70 × 19 % = 314,393 → 314,39; Endbetrag 1.969,09.
        Assert.Equal(new(1654.70m, false, 1654.70m, 314.39m, 1969.09m), Summenregel.Berechne([new([1654.70m])], 19m));
        Assert.Null(Summenregel.Berechne([new([1654.70m])]).Endbetrag);
    }

    [Fact]
    public void Fehlt_ein_Preis_gibt_es_keine_zu_kleine_Summe()
    {
        Assert.Equal(new(null, false, 100m, null, null), Summenregel.Berechne([new([100m]), new([null])]));
        Assert.Equal(new(null, false, 0m, null, null), Summenregel.Berechne([new([])]));
    }

    [Theory]
    [InlineData("10000.00", "5", 0)] // Genau die Grenze braucht noch keine zweite Person.
    [InlineData("10000.01", "5", 1)]
    [InlineData("10000.00", "5.01", 1)]
    [InlineData("12000", "-4", 1)]
    [InlineData("12000", "8", 2)]
    public void Erst_ueber_der_Grenze_braucht_es_eine_zweite_Person(string wert, string nachlass, int gruende) =>
        Assert.Equal(gruende, Freigaberegel.Gruende(Zahl(wert), Zahl(nachlass), Freigabegrenzen.AbWerk).Count);

    [Fact]
    public void Beispiel_9_Gueltigkeit_dreissig_Tage()
    {
        // Januar hat 31 Tage: 12.01. + 19 = 31.01., + 11 = 11.02.
        var bis = Angebotsregeln.GueltigBis(new(2027, 1, 12), 30);
        Assert.Equal(new DateOnly(2027, 2, 11), bis);
        Assert.False(Angebotsregeln.Abgelaufen(bis, bis));
        Assert.True(Angebotsregeln.Abgelaufen(bis, bis.AddDays(1)));
    }

    [Fact]
    public void Statusfolge()
    {
        var erlaubt = from von in Enum.GetValues<Angebotsstatus>() from nach in Enum.GetValues<Angebotsstatus>() where Angebotsregeln.DarfWechseln(von, nach) select $"{von}>{nach}";
        Assert.Equal(["Entwurf>Freigegeben", "Entwurf>Verworfen", "Freigegeben>Versendet", "Freigegeben>Abgeloest", "Versendet>Abgeloest"], erlaubt);
        Assert.Equal([Angebotsstatus.Entwurf], Enum.GetValues<Angebotsstatus>().Where(Angebotsregeln.Aenderbar));
    }

    [Theory]
    [InlineData(new int[0], 10)]
    [InlineData(new[] { 10, 20 }, 30)]
    [InlineData(new[] { 10, 25 }, 30)]
    public void Positionsnummern_in_Zehnerschritten(int[] vergeben, int naechste) => Assert.Equal(naechste, Angebotsregeln.NaechsteNummer(vergeben));

    private static decimal Zahl(string s) => decimal.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
}
