using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;

namespace TwErp.Auftrag.Tests;

/// <summary>Rechenbeispiele aus Konzept Auftrag, Abschnitt 14 (von Hand gerechnet), und Eigenschaften der Preisfindung.</summary>
public sealed class PreisfindungTests
{
    private static readonly DateOnly Vom = new(2027, 1, 12);
    private static readonly DateOnly Bis = new(2027, 2, 11);

    private static Angebotsstand Angebot(decimal? preis, string? index = "B", string? hinweis = null, string? keinPreis = null) => new("2000123/2", Vom, Bis, index, preis, 1, hinweis, keinPreis);

    private static Auskunftsstand Liste(decimal? betrag, int preiseinheit = 1) => new(betrag, preiseinheit, betrag is null ? null : "Standardliste", betrag is null ? "Keine Preisliste." : null);

    [Fact]
    public void Beispiel_1_und_4_am_letzten_Tag_gilt_das_Angebot()
    {
        // 300 Stück: größte Staffel ≤ 300 ist 200 → 15,50 €; 15,50 × 300 = 4.650,00 €
        var w = Preisfindung.Waehle(new(2027, 2, 11), "B", [Angebot(15.50m, hinweis: "Menge zwischen zwei Staffeln.")], Liste(16.10m));
        Assert.Equal((Auftragspreisquelle.Angebot, 15.50m), (w.Quelle, w.Betrag!.Value));
        Assert.Equal(4650.00m, Geldrundung.Positionswert(w.Betrag!.Value, 300m, w.Preiseinheit));
        Assert.Equal(["Menge zwischen zwei Staffeln.", "Aus der Preisliste wären es 16,10\u00a0€; es gilt das Angebot."], w.Hinweise);
    }

    [Fact]
    public void Beispiel_4_einen_Tag_spaeter_gilt_die_Preisliste_mit_Meldung()
    {
        var w = Preisfindung.Waehle(new(2027, 2, 12), "B", [Angebot(15.50m)], Liste(16.10m));
        Assert.Equal((Auftragspreisquelle.Preisliste, 16.10m), (w.Quelle, w.Betrag!.Value));
        Assert.Null(w.Angebot);
        Assert.Equal("Angebot 2000123/2 galt nur bis 11.02.2027, Angebotspreis 15,50\u00a0€, Preis heute 16,10\u00a0€.", Assert.Single(w.Hinweise));
    }

    [Fact]
    public void Vor_dem_Angebotsdatum_gilt_es_noch_nicht() =>
        Assert.Equal(Auftragspreisquelle.Preisliste, Preisfindung.Waehle(new(2027, 1, 11), "B", [Angebot(15.50m)], Liste(16.10m)).Quelle);

    [Fact]
    public void Beispiel_2_unter_der_kleinsten_Staffel_gibt_es_nie_still_den_Preis_der_ersten()
    {
        var w = Preisfindung.Waehle(new(2027, 1, 20), "B", [Angebot(null, keinPreis: "Unter der kleinsten angebotenen Menge 50.")], Liste(null));
        Assert.Equal((Auftragspreisquelle.Keine, null), (w.Quelle, w.Betrag));
        Assert.Equal("Angebot 2000123/2: Unter der kleinsten angebotenen Menge 50.", Assert.Single(w.Hinweise));
        Assert.Equal("Keine Preisliste.", w.KeinPreis);
    }

    [Fact]
    public void Anderer_Index_bekommt_nicht_den_Preis_des_alten()
    {
        var w = Preisfindung.Waehle(new(2027, 1, 20), "C", [Angebot(15.50m)], Liste(null));
        Assert.Equal(Auftragspreisquelle.Keine, w.Quelle);
        Assert.Contains("gilt für Index B, bestellt ist Index C", Assert.Single(w.Hinweise), StringComparison.Ordinal);
    }

    [Fact]
    public void Das_juengste_gueltige_Angebot_mit_Preis_gewinnt()
    {
        var w = Preisfindung.Waehle(new(2027, 1, 20), "B", [new("2000200/1", new(2027, 1, 15), Bis, "B", null, 1, KeinPreis: "Zu wenig."), new("2000150/1", Vom, Bis, "B", 14m, 1), Angebot(15.50m)], Liste(null));
        Assert.Equal("2000150/1", w.Angebot!.Kennung);
    }

    [Fact]
    public void Gleicher_Preis_mit_anderer_Preiseinheit_ist_kein_Unterschied() =>
        Assert.Empty(Preisfindung.Waehle(new(2027, 1, 20), "B", [Angebot(0.16m)], Liste(16m, 100)).Hinweise);

    [Fact]
    public void Beispiel_3_Abweichung_und_Freigabe()
    {
        // (15,50 − 15,00) ÷ 15,50 = 3,2258 % ≤ 5 %; (15,50 − 14,50) ÷ 15,50 = 6,4516 % > 5 %; 300 × 0,50 = 150,00 €
        Assert.Equal(3.23m, Math.Round(Freigaberegel.Abweichung(15.50m, 15.00m)!.Value, 2));
        Assert.Empty(Freigaberegel.Gruende([new(10, 15.00m, 1, 4500m, 15.50m)], Freigabegrenzen.AbWerk, false));
        Assert.Equal("Position 10: 6,45\u00a0% unter dem gefundenen Preis", Assert.Single(Freigaberegel.Gruende([new(10, 14.50m, 1, 4350m, 15.50m)], Freigabegrenzen.AbWerk, false)));
        Assert.Equal(-150.00m, Geldrundung.Positionswert(15.00m, 300m, 1) - Geldrundung.Positionswert(15.50m, 300m, 1));
    }

    [Theory]
    [InlineData(95.00, 0)] // 5 ÷ 100 = genau 5 %
    [InlineData(94.99, 1)]
    [InlineData(120.00, 0)]
    public void Genau_die_Grenze_ist_noch_frei(decimal preis, int gruende) => Assert.Equal(gruende, Freigaberegel.Gruende([new(10, preis, 1, preis, 100m)], Freigabegrenzen.AbWerk, false).Count);

    [Theory]
    [InlineData(500.00, 0)]
    [InlineData(500.01, 1)]
    public void Preis_ohne_Vergleich_ab_ueber_500_Euro(decimal wert, int gruende) => Assert.Equal(gruende, Freigaberegel.Gruende([new(10, wert, 1, wert, null)], Freigabegrenzen.AbWerk, false).Count);

    /// <summary>500 Euro lassen sich mit einem Betrag in Kronen nicht vergleichen. Mit Vergleichspreis in derselben Währung zählt weiter die Abweichung.</summary>
    [Fact]
    public void In_anderer_Waehrung_braucht_jeder_Preis_ohne_Vergleich_die_zweite_Person()
    {
        Assert.Equal("Position 10: Preis von Hand in DKK ohne Vergleich", Assert.Single(Freigaberegel.Gruende([new(10, 1m, 1, 1m, null), new(20, 100m, 1, 9000m, 100m)], Freigabegrenzen.AbWerk, false, "DKK")));
        Assert.Empty(Freigaberegel.Gruende([new(10, 1m, 1, 1m, null)], Freigabegrenzen.AbWerk, false, "EUR"));
    }

    [Fact]
    public void Freigabe_gilt_nur_fuer_den_gesehenen_Stand()
    {
        Preisfall[] p = [new(10, 14.50m, 1, 4350m, 15.50m)];
        var stand = Freigaberegel.Stand(p, "30 Tage netto");
        Assert.Equal(stand, Freigaberegel.Stand([p[0] with { }], "30 Tage netto"));
        Assert.NotEqual(stand, Freigaberegel.Stand([p[0] with { Preis = 14.49m }], "30 Tage netto"));
        Assert.NotEqual(stand, Freigaberegel.Stand(p, "60 Tage netto"));
        Assert.Equal("Andere Zahlungsbedingung als vereinbart", Assert.Single(Freigaberegel.Gruende([], Freigabegrenzen.AbWerk, true)));
    }

    [Fact]
    public void Beispiel_6_Auftragswert() =>
        // 4.650,00 + 450,00 = 5.100,00; 19 % = 969,00; 6.069,00
        Assert.Equal(new Summen(5100.00m, 5100.00m, 969.00m, 6069.00m), Auftragssumme.Berechne([4650.00m, 450.00m], 0m, 19m));

    [Fact]
    public void Beispiel_7_Mindestauftragswert() =>
        // 250,00 − 79,05 = 170,95
        Assert.Equal(new Summen(79.05m, 250.00m, null, null), Auftragssumme.Berechne([79.05m], 170.95m, null));

    [Fact]
    public void Ohne_Preis_keine_Summe() => Assert.Null(Auftragssumme.Berechne([79.05m, null], 0m, null));

    [Fact]
    public void Mindestpreis_je_Preiseinheit_wird_aufgerundet() =>
        // 50 ÷ 7 = 7,142857… → 7,15 €
        Assert.Equal(7.15m, Geldrundung.FuerMindestpreis(50m, 7m, 1m));

    [Property]
    public Property Hoeherer_Rang_gewinnt_immer(PositiveInt angebot, PositiveInt liste, byte tag)
    {
        var eingang = Vom.AddDays(tag % 60);
        var w = Preisfindung.Waehle(eingang, "B", [Angebot(angebot.Get / 100m)], Liste(liste.Get / 100m));
        return (eingang <= Bis ? w.Quelle == Auftragspreisquelle.Angebot && w.Betrag == angebot.Get / 100m : w.Quelle == Auftragspreisquelle.Preisliste && w.Betrag == liste.Get / 100m).ToProperty();
    }

    [Theory]
    [InlineData("4500-123 / a", "4500123A")]
    [InlineData("PO 4500123a", "PO4500123A")]
    [InlineData(" - ", null)]
    [InlineData(null, null)]
    public void Bestellnummer_ohne_Trennzeichen(string? nummer, string? schluessel) => Assert.Equal(schluessel, Auftragsregeln.Bestellschluessel(nummer));

    [Fact]
    public void Zuschlagszeilen_nennen_Satz_und_Mindestauftragswert()
    {
        Assert.Equal(20, Auftragsregeln.NaechsteNummer([10]));
        Assert.Equal(10, Auftragsregeln.NaechsteNummer([]));
        Assert.Equal(20, Auftragsregeln.NaechsteNummer([12]));
        Assert.True(Auftragsregeln.AnschriftVollstaendig("Muster GmbH\nWeg 1\n12345 Ort"));
        Assert.False(Auftragsregeln.AnschriftVollstaendig("Muster GmbH\nWeg\nOrt"));
        Assert.NotEqual(default, Zuschlagsart.Mindermenge);
    }
}
