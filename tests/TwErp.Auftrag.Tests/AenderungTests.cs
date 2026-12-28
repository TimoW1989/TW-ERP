using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Auftrag.Domain;

namespace TwErp.Auftrag.Tests;

/// <summary>Änderung, Storno und Teillieferung; Beispiele aus Konzept Auftrag, Abschnitt 14, von Hand gerechnet.</summary>
public sealed class AenderungTests
{
    private static readonly Freigabegrenzen Grenzen = Freigabegrenzen.AbWerk;

    /// <param name="bisher">Zuletzt bestätigter Preis; null = der zuerst vereinbarte.</param>
    private static IReadOnlyList<string> Gruende(decimal preis, decimal wert, decimal? gefunden, decimal? vereinbart, bool ware = false, string waehrung = "EUR", decimal? bisher = null, decimal? vorNachlass = null)
    {
        var fall = new Preisfall(10, preis, 1, wert, gefunden) { Vereinbart = vereinbart, AndereWare = ware || vereinbart is null, WareGeaendert = ware || vereinbart is null, VorNachlass = vorNachlass };
        Freigabefall vorher = new((bisher ?? vereinbart) is { } alt ? [fall with { Preis = alt, Wert = wert * alt / preis, AndereWare = false, WareGeaendert = false }] : []);
        return Freigaberegel.Gruende(new([fall]), Grenzen, waehrung, vorher);
    }

    /// <summary>Staffel 50/200/500 zu 18,32/15,50/13,80. Statt 200 nur noch 50, der Preis soll bleiben: (18,32 − 15,50) ÷ 18,32 = 2,82 ÷ 18,32 = 15,39 %.</summary>
    [Fact]
    public void Kleinere_Menge_zum_alten_Staffelpreis_braucht_eine_zweite_Person()
    {
        Assert.Equal(["Position 10: 15,39\u00a0% unter dem gefundenen Preis"], Gruende(15.50m, 775.00m, 18.32m, 15.50m, ware: true));
        Assert.Empty(Gruende(18.32m, 916.00m, 18.32m, 15.50m, ware: true));
    }

    /// <summary>Mehr Menge, der höhere alte Preis bleibt: Dem Betrieb entgeht nichts.</summary>
    [Fact]
    public void Groessere_Menge_zum_alten_Preis_ist_frei() => Assert.Empty(Gruende(15.50m, 7750.00m, 13.80m, 15.50m, ware: true));

    /// <summary>
    /// Vereinbart 20,00. Erster Schritt 19,20 = 4 % darunter: frei. Zweiter Schritt 18,43 liegt 4,01 % unter 19,20, aber (20,00 − 18,43) ÷ 20,00 = 7,85 % unter dem vereinbarten Preis.
    /// </summary>
    [Fact]
    public void Viele_kleine_Schritte_umgehen_die_Grenze_nicht()
    {
        Assert.Empty(Gruende(19.20m, 960.00m, 20.00m, 20.00m));
        Assert.Equal(["Position 10: 7,85\u00a0% unter dem ursprünglich vereinbarten Preis"], Gruende(18.43m, 921.50m, null, 20.00m, bisher: 19.20m));
        // Auch eine gesenkte Preisliste ändert daran nichts.
        Assert.Single(Gruende(18.43m, 921.50m, 18.43m, 20.00m, bisher: 19.20m));
    }

    /// <summary>Vereinbart waren 15,00 bei gefundenen 15,50 (3,23 % darunter, frei). 14,50 liegt nur 3,33 % unter dem vereinbarten, aber (15,50 − 14,50) ÷ 15,50 = 6,45 % unter dem gefundenen Preis.</summary>
    [Fact]
    public void Auch_der_gefundene_Preis_bleibt_Massstab() =>
        Assert.Equal(["Position 10: 6,45\u00a0% unter dem gefundenen Preis"], Gruende(14.50m, 725.00m, 15.50m, 15.00m));

    [Theory]
    [InlineData(500.00, "EUR", 0)]
    [InlineData(500.01, "EUR", 1)]
    [InlineData(10.00, "CHF", 1)]
    public void Andere_Menge_ohne_Vergleichspreis(decimal wert, string waehrung, int gruende) => Assert.Equal(gruende, Gruende(10m, wert, null, 10m, ware: true, waehrung).Count);

    [Fact]
    public void Hoeherer_Preis_derselben_Ware_und_unveraenderte_Positionen_sind_frei()
    {
        Assert.Empty(Gruende(11.00m, 5500.00m, null, 10.00m, waehrung: "CHF"));
        Assert.Empty(Gruende(1.00m, 5000.00m, 10.00m, 10.00m, bisher: 1.00m));
        // Schon freigegeben zu 8,00; 8,50 gibt nichts weiter nach.
        Assert.Empty(Gruende(8.50m, 850.00m, 10.00m, 10.00m, bisher: 8.00m));
    }

    [Fact]
    public void Neue_Position_misst_sich_wie_vor_der_Bestaetigung()
    {
        Assert.Single(Gruende(9.00m, 90.00m, 10.00m, null));
        Assert.Empty(Gruende(9.50m, 95.00m, 10.00m, null));
    }

    /// <summary>Kalkuliert 35,22, angeboten und vereinbart 33,81. Auf 32,50 sind es (33,81 − 32,50) ÷ 33,81 = 3,87 %, mit dem Nachlass im Angebot aber (35,22 − 32,50) ÷ 35,22 = 7,72 %.</summary>
    [Fact]
    public void Nachlass_im_Angebot_zaehlt_auch_bei_der_Aenderung() =>
        Assert.Equal(["Position 10: mit dem Nachlass im Angebot zusammen 7,72\u00a0% unter dem ursprünglichen Preis"], Gruende(32.50m, 325.00m, 33.81m, 33.81m, vorNachlass: 35.22m));

    /// <summary>Preis gefunden, aber aus einer selbst angelegten Vereinbarung: (6,80 − 5,00) ÷ 6,80 = 26,47 % unter dem Standardpreis, auch wenn die Position erst nachträglich dazukommt.</summary>
    [Fact]
    public void Selbst_angelegte_Vereinbarung_zaehlt_auch_an_einer_neuen_Position() =>
        Assert.Equal(["Position 20: 26,47\u00a0% unter dem Standardpreis (Preisvereinbarung V-1 selbst angelegt)"], Freigaberegel.Gruende(new([new(20, 5.00m, 1, 100.00m, 5.00m) { Menge = 20m, Eigene = new("V-1", 6.80m), AndereWare = true, WareGeaendert = true }]), Grenzen, "EUR", new([])));

    /// <summary>Einmalkosten von 132,00 € nach der Bestätigung gestrichen: ein neuer Nachlass. War es schon vorher so, ist es entschieden; ebenso abweichende Bedingungen.</summary>
    [Fact]
    public void Entschieden_ist_was_schon_bestaetigt_ist()
    {
        Freigabefall ohne = new([]), mit = new([], true, true, [new(20, "Werkzeug", 132.00m)]);
        Assert.Equal(["Einmalkosten „Werkzeug“ aus dem Angebot entfernt (132,00\u00a0€)", "Andere Zahlungsbedingung als vereinbart", "Andere Lieferbedingung als vereinbart"], Freigaberegel.Gruende(mit, Grenzen, "EUR", ohne));
        Assert.Empty(Freigaberegel.Gruende(mit, Grenzen, "EUR", mit));
    }

    private static Preisfall Preis(int position, decimal menge, decimal preis, decimal? gefunden, decimal? vereinbart, bool ware = false) =>
        new(position, preis, 1, menge * preis, gefunden) { Menge = menge, Vereinbart = vereinbart, AndereWare = ware || vereinbart is null, WareGeaendert = ware || vereinbart is null };

    private static string? Summe(Preisfall[] vorher, Preisfall[] nachher, string waehrung = "EUR") => Freigaberegel.Gruende(new(nachher), Grenzen, waehrung, new(vorher)).SingleOrDefault(g => g.StartsWith("Nachl", StringComparison.Ordinal));

    /// <summary>Drei Positionen zu je 200 × 20,00, jede auf 19,00 gesenkt: je 5 % und 200 €. Die ersten zwei ergeben 400 €, die dritte bringt 600 € und damit mehr als 500 €.</summary>
    [Fact]
    public void Kleine_Abweichungen_zaehlen_im_ganzen_Auftrag_zusammen()
    {
        Preisfall Alt(int p) => Preis(p, 200m, 20.00m, 20.00m, 20.00m);
        Preisfall Neu(int p) => Preis(p, 200m, 19.00m, 20.00m, 20.00m);
        Assert.Null(Summe([Alt(10), Alt(20), Alt(30)], [Neu(10), Neu(20), Alt(30)]));
        Assert.Equal("Nachlässe und freie Preise zusammen 600,00\u00a0€, mehr als 500\u00a0€", Summe([Neu(10), Neu(20), Alt(30)], [Neu(10), Neu(20), Neu(30)]));
        // Nichts wird größer: Darüber ist schon entschieden. Ein Aufschlag an anderer Stelle gleicht nichts aus.
        Assert.Null(Summe([Neu(10), Neu(20), Neu(30)], [Neu(10), Neu(20), Neu(30)]));
        Assert.NotNull(Summe([Neu(10), Neu(20), Alt(30)], [Neu(10), Neu(20), Neu(30), Preis(40, 100m, 90.00m, 50.00m, null)]));
        // Umgerechnet wird nicht.
        Assert.NotNull(Summe([Alt(10)], [Neu(10)], "CHF"));
    }

    /// <summary>Eine große freie Position (5.000 €) fällt weg, dafür werden drei andere um je 200 € billiger: Der Wegfall verdeckt die 600 € nicht.</summary>
    [Fact]
    public void Storno_verdeckt_neue_Nachlaesse_nicht()
    {
        Preisfall[] Drei(decimal preis) => [Preis(10, 200m, preis, 20.00m, 20.00m), Preis(20, 200m, preis, 20.00m, 20.00m), Preis(30, 200m, preis, 20.00m, 20.00m)];
        Assert.NotNull(Summe([.. Drei(20.00m), Preis(40, 1m, 5000m, null, 5000m)], Drei(19.00m)));
    }

    /// <summary>Von Hand ohne Vergleich: 300 € + 250 € = 550 €. Ein Aufschlag auf den vereinbarten freien Preis zählt nicht, ein Nachlass kommt dazu. Andere Menge: Es zählt der dafür gefundene Preis.</summary>
    [Fact]
    public void Freie_Preise_zaehlen_ganz_und_Staffelpreise_gar_nicht()
    {
        var (erste, zweite) = (Preis(20, 1m, 300m, null, 300m), Preis(30, 1m, 250m, null, null));
        Assert.NotNull(Summe([erste], [erste, zweite]));
        Assert.Null(Summe([Preis(10, 1m, 490m, null, 490m)], [Preis(10, 1m, 900m, null, 490m)]));
        // 495 vereinbart, jetzt 485: 495 + 10 = 505.
        Assert.NotNull(Summe([Preis(10, 1m, 495m, null, 495m)], [Preis(10, 1m, 485m, null, 495m)]));
        Assert.Null(Summe([Preis(10, 200m, 15.50m, 15.50m, 15.50m)], [Preis(10, 5000m, 13.80m, 13.80m, 15.50m, ware: true)]));
    }

    /// <summary>Beispiel 11: 500 = 200 zum 01.03. + 300 zum 15.03.; geliefert 200 und 250, offen 50.</summary>
    [Fact]
    public void Beispiel_11_Teillieferung()
    {
        Assert.Null(Lieferregel.Einteilungsfehler(500m, [200m, 300m], "STK"));
        Assert.Equal("Die Teillieferungen ergeben 450, bestellt sind 500.", Lieferregel.Einteilungsfehler(500m, [200m, 250m], "STK"));
        Assert.NotNull(Lieferregel.Einteilungsfehler(500m, [500m, 0m], "STK"));
        Assert.True(Lieferregel.Erledigt(200m, 200m, 0m));
        Assert.False(Lieferregel.Erledigt(300m, 250m, 0m));
        Assert.Equal(50m, Lieferregel.Offen(300m, 250m, false));
        Assert.Equal(Positionsstatus.Teilgeliefert, Lieferregel.Position([(200m, true), (250m, false)]));
    }

    /// <summary>Beispiel 12: 300 mit 10 % Unterlieferung sind ab 270 erledigt.</summary>
    [Theory]
    [InlineData(250, false)]
    [InlineData(269, false)]
    [InlineData(270, true)]
    [InlineData(280, true)]
    public void Beispiel_12_Unterlieferung(decimal geliefert, bool erledigt)
    {
        Assert.Equal(erledigt, Lieferregel.Erledigt(300m, geliefert, 10m));
        Assert.Equal(erledigt ? 0m : 300m - geliefert, Lieferregel.Offen(300m, geliefert, erledigt));
    }

    [Fact]
    public void Ohne_Lieferung_ist_nichts_erledigt_auch_nicht_bei_voller_Toleranz()
    {
        Assert.False(Lieferregel.Erledigt(300m, 0m, 100m));
        Assert.Equal(Positionsstatus.Bestaetigt, Lieferregel.Position([(0m, false)]));
        Assert.Equal(Positionsstatus.Bestaetigt, Lieferregel.Position([]));
        Assert.Equal(330m, Lieferregel.Hoechstens(300m, 10m));
        Assert.Equal(300m, Lieferregel.Hoechstens(300m, 0m));
    }

    /// <summary>Was innerhalb der Grenze zum vereinbarten Preis liegt, hat nie mehr als 5 % nachgegeben, gleich in wie vielen Schritten.</summary>
    [Property]
    public Property Ohne_Freigabe_nie_mehr_als_die_Grenze_unter_dem_vereinbarten_Preis(PositiveInt vereinbart, PositiveInt[] schritte) =>
        schritte.Select(s => (decimal)s.Get / 100m).Aggregate(((decimal)vereinbart.Get, true), (stand, preis) =>
            Gruende(preis, preis, null, vereinbart.Get, bisher: stand.Item1).Count > 0 ? stand : (preis, stand.Item2 && preis >= vereinbart.Get * 0.95m)).Item2.ToProperty();

    [Property]
    public Property Offen_und_geliefert_ergeben_nie_weniger_als_die_Menge(PositiveInt menge, NonNegativeInt geliefert, NonNegativeInt toleranz)
    {
        var erledigt = Lieferregel.Erledigt(menge.Get, geliefert.Get, toleranz.Get % 101);
        return (erledigt || Lieferregel.Offen(menge.Get, geliefert.Get, false) + geliefert.Get >= menge.Get).ToProperty();
    }
}
