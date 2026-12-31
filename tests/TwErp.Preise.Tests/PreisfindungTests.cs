using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Tests;

/// <summary>
/// Rechenbeispiele aus docs/konzepte/preise.md, Abschnitt 11, von Hand gerechnet. Zuschnitt 1.000 × 500 × 25 mm, Dichte 0,93 g/cm³:
/// 100 cm × 50 cm × 2,5 cm = 12.500 cm³ × 0,93 = 11.625 g = 11,625 kg je Stück.
/// </summary>
public class PreisfindungTests
{
    private const decimal KgJeStueck = 11.625m;
    private static readonly DateOnly Maerz = new(2027, 3, 15);

    private static Preisartikel Zuschnitt(string? index = null, decimal dicke = 25m, string? farbe = "natur", string? oberflaeche = null, string? sorte = "REIN") =>
        new("40000009", index, "PE1000", sorte, "Platte", farbe, oberflaeche, dicke, new("STK", [new("KG", KgJeStueck, 1m)]));

    private static Blattzeile Gruppe(int nr, decimal? von, decimal? bis, params (decimal Ab, decimal Preis)[] staffel) =>
        new(nr, null, null, new("PE1000", "REIN", "Platte", null, null, von, bis), "KG", 1m, [.. staffel.Select(s => new Staffelstufe(s.Ab, s.Preis))]);

    private static Blattzeile Artikel(int nr, decimal preis, string? index = null, string basis = "STK", decimal je = 1m) => new(nr, "40000009", index, null, basis, je, [new(0, preis)]);

    private static Preisblatt Standard(params Blattzeile[] zeilen) => new("500000", 1, null, "EUR", new(2026, 1, 1), null, zeilen);

    private static Preisblatt Kunde(params Blattzeile[] zeilen) => new("500001", 1, "100001", "EUR", new(2027, 1, 1), new(2027, 6, 30), zeilen);

    private static readonly Preisblatt StandardPlatte = Standard(Gruppe(1, 20, 30, (0, 6.80m), (100, 6.20m)));

    private static Preisergebnis Finde(decimal menge, string einheit, DateOnly tag, params Preisblatt[] blaetter) => Preisfindung.Finde(new(tag, new(menge, einheit), Zuschnitt()), blaetter);

    private static Preisangabe Preis(Preisergebnis e)
    {
        Assert.Null(e.KeinPreis);
        return Assert.IsType<Preisangabe>(e.Preis);
    }

    [Fact]
    public void Beispiel_2_vier_Stueck_nach_Kilopreis()
    {
        // 4 × 11,625 = 46,5 kg → Stufe ab 0: 11,625 × 6,80 = 79,05 €; × 4 = 316,20 €.
        var e = Finde(4, "STK", Maerz, StandardPlatte);
        var p = Preis(e);
        Assert.Equal((79.05m, 79.05m, 316.20m, 46.5m), (p.Betrag, p.Ungerundet, p.Positionswert, p.GewichtKg));
        Assert.Equal((Preisquelle.StandardPreisgruppe, "500000", 1, 1, 0m, 6.80m), (p.Herkunft.Quelle, p.Herkunft.Liste, p.Herkunft.Version, p.Herkunft.Zeile, p.Herkunft.AbMenge, p.Herkunft.Listenpreis));
        // Rechenweg: Menge in kg, Listenpreis, Preis je Stück, Positionswert.
        Assert.Equal(["46,5 kg", "6,80 € je kg", "79,05 €", "316,20 €"], e.Rechenweg.Select(s => s.Ergebnis));
    }

    [Fact]
    public void Beispiel_3_zehn_Stueck_in_der_naechsten_Stufe()
    {
        // 116,25 kg → 6,20: 11,625 × 6,20 = 72,075 → 72,08 €; × 10 = 720,80 €.
        var p = Preis(Finde(10, "STK", Maerz, StandardPlatte));
        Assert.Equal((72.075m, 72.08m, 720.80m, 100m), (p.Ungerundet, p.Betrag, p.Positionswert, p.Herkunft.AbMenge));
    }

    [Theory]
    // 1,15 €/kg + 10 % = 1,265 €/kg; ÷ 11 Stk je kg = 0,115 → 0,12 €.
    [InlineData(Zuschlagsbezug.Prozent, "10", 11, 1, "1.15", "0.12")]
    // (1,35 + 0,40) €/kg × 5 kg ÷ 14 Stk = 8,75 ÷ 14 = 0,625 → 0,63 €.
    [InlineData(Zuschlagsbezug.JeKg, "0.40", 14, 5, "1.35", "0.63")]
    public void Teuerung_im_Preis_verliert_keinen_Cent(Zuschlagsbezug bezug, string wert, int stueck, int kg, string preis, string erwartet)
    {
        var teil = Zuschnitt() with { Umrechnung = new("KG", [new("STK", stueck, kg)]) };
        var teuerung = new Zuschlagsregel(Zuschlagsart.Materialteuerung, bezug, Zahl(wert), null, null, new(2026, 1, 1), ImBeleg: false);

        Assert.Equal(Zahl(erwartet), Preis(Preisfindung.Finde(new(Maerz, new(1, "STK"), teil), [Standard(Gruppe(1, 20, 30, (0, Zahl(preis))))], teuerung: teuerung)).Betrag);
    }

    [Theory]
    [InlineData("100", "6.20")]
    [InlineData("99.999", "6.80")]
    public void Beispiel_4_Staffelgrenze_zaehlt_mit(string kg, string erwartet) =>
        Assert.Equal(Zahl(erwartet), Preis(Finde(Zahl(kg), "KG", Maerz, StandardPlatte)).Betrag);

    [Fact]
    public void Beispiel_5_Preissprung_wird_genannt()
    {
        // 99 × 6,80 = 673,20 €; 100 × 6,20 = 620,00 €.
        var e = Finde(99, "KG", Maerz, StandardPlatte);
        Assert.Equal(673.20m, Preis(e).Positionswert);
        Assert.Equal((100m, "KG", 620.00m, 53.20m), Vorteil(e));
        // Nur intern: weder Hinweis noch Rechenweg nennen ihn.
        Assert.Empty(e.Hinweise);
        Assert.DoesNotContain(e.Rechenweg, s => $"{s.Rechnung} {s.Ergebnis}".Contains("620", StringComparison.Ordinal));
    }

    [Fact]
    public void Preissprung_rechnet_mit_ganzen_Stuecken()
    {
        // Jetzt 8 Stk: 93 kg, 8 × 79,05 = 632,40 €. 100 kg ÷ 11,625 = 8,6 → 9 Stk: 9 × 72,08 = 648,72 €, also kein Hinweis.
        Assert.Null(Vorteil(Finde(8, "STK", Maerz, StandardPlatte)));
        // Mit 5,00 ab 100 kg: 11,625 × 5 = 58,125 → 58,13; × 9 = 523,17 €.
        Assert.Equal((9m, "STK", 523.17m, 109.23m), Vorteil(Finde(8, "STK", Maerz, Standard(Gruppe(1, 20, 30, (0, 6.80m), (100, 5m))))));
    }

    private static (decimal, string, decimal, decimal)? Vorteil(Preisergebnis e) => e.Position!.Groessere is [var g, ..] ? (g.Menge, g.Einheit, g.Gesamtpreis, g.Ersparnis) : null;

    /// <summary>400 × 400 × 20 mm = 3.200 cm³ × 0,93 = 2,976 kg je Stück.</summary>
    private static Preisergebnis Klein(decimal stueck, params (decimal Ab, decimal Preis)[] staffel) =>
        Preisfindung.Finde(new(Maerz, new(stueck, "STK"), Zuschnitt() with { Umrechnung = new("STK", [new("KG", 2.976m, 1m)]) }), [Standard(Gruppe(1, 20, 30, staffel))]);

    [Theory]
    // 2,976 × 6,80 = 20,2368 → 20,24 €; × 33 = 667,92 € (98,208 kg). 2,976 × 6,20 = 18,4512 → 18,45 €; × 34 = 627,30 € (101,184 kg).
    [InlineData(33, 667.92, 34.0)]
    [InlineData(31, 627.44, 34.0)] // 14 Cent mehr als 34 Stück
    [InlineData(30, 607.20, null)]
    [InlineData(34, 627.30, null)] // Staffel erreicht, keine höhere
    public void Abnahmebeispiel_33_Stueck_kosten_mehr_als_34(int stueck, double positionswert, double? ab)
    {
        var e = Klein(stueck, (0, 6.80m), (100, 6.20m));
        Assert.Equal((decimal)positionswert, Preis(e).Positionswert);
        Assert.Equal(ab is null ? null : ((decimal)ab, "STK", 627.30m, (decimal)positionswert - 627.30m), Vorteil(e));
    }

    [Fact]
    public void Mehrere_Grenzen_nennen_die_kleinste_guenstigere_Menge()
    {
        // 30 Stk = 607,20 €. 34 Stk zu 6,20 = 627,30 € hilft nicht; 200 kg ÷ 2,976 = 67,2 → 68 Stk zu 2,90: 8,6304 → 8,63 × 68 = 586,84 €.
        Assert.Equal((68m, "STK", 586.84m, 20.36m), Vorteil(Klein(30, (0, 6.80m), (100, 6.20m), (200, 2.90m))));
        // Helfen beide, stehen beide da, die kleinere zuerst.
        Assert.Equal([34m, 68m], Klein(33, (0, 6.80m), (100, 6.20m), (200, 2.90m)).Position!.Groessere.Select(g => g.Menge));
    }

    [Fact]
    public void Genau_auf_der_Grenze_zaehlt_die_Menge_ohne_Aufschlag()
    {
        // 3 kg je Stück, Staffel ab 99 kg: 33 Stk treffen sie genau. 32 × 30,00 = 960 €, 33 × 27,00 = 891 €.
        var artikel = Zuschnitt() with { Umrechnung = new("STK", [new("KG", 3m, 1m)]) };
        var liste = Standard(Gruppe(1, 20, 30, (0, 10m), (99, 9m)));
        Assert.Equal((33m, "STK", 891m, 69m), Vorteil(Preisfindung.Finde(new(Maerz, new(32, "STK"), artikel), [liste])));
        Assert.Null(Vorteil(Preisfindung.Finde(new(Maerz, new(33, "STK"), artikel), [liste])));
        // Derselbe Betrag ist kein Vorteil: 9 × 10 = 10 × 9.
        Assert.Null(Vorteil(Finde(9, "KG", Maerz, Standard(Gruppe(1, 20, 30, (0, 10m), (10, 9m))))));
    }

    [Fact]
    public void Der_Mindestpreis_der_Zeile_kann_den_Vorteil_aufheben()
    {
        var zeile = Gruppe(1, 20, 30, (0, 6.80m), (100, 6.20m));
        Assert.Null(Vorteil(Finde(99, "KG", Maerz, Standard(zeile with { Mindestpreis = 700m }))));
        Assert.Equal((100m, "KG", 650m, 23.20m), Vorteil(Finde(99, "KG", Maerz, Standard(zeile with { Mindestpreis = 650m }))));
    }

    [Fact]
    public void Beispiel_6_Kundenblatt_geht_vor()
    {
        // 11,625 × 6,50 = 75,5625 → 75,56 €; × 4 = 302,24 €.
        var p = Preis(Finde(4, "STK", Maerz, StandardPlatte, Kunde(Gruppe(1, 20, 30, (0, 6.50m)))));
        Assert.Equal((75.5625m, 75.56m, 302.24m, Preisquelle.KundePreisgruppe), (p.Ungerundet, p.Betrag, p.Positionswert, p.Herkunft.Quelle));
        Assert.Equal("Kundenblatt 500001/1, Zeile 1, gültig bis 30.06.2027", p.Herkunft.Text);
    }

    [Fact]
    public void Beispiel_7_abgelaufenes_Kundenblatt_nach_Einstellung()
    {
        Preisblatt[] blaetter = [StandardPlatte, Kunde(Gruppe(1, 20, 30, (0, 6.50m)))];
        var fall = new Preisfall(new(2027, 7, 1), new(4, "STK"), Zuschnitt());

        var standard = Preisfindung.Finde(fall, blaetter);
        Assert.Equal(316.20m, Preis(standard).Positionswert);
        var h = Assert.Single(standard.Hinweise);
        Assert.Equal((true, "Kundenblatt 500001/1 seit 30.06.2027 abgelaufen; es gilt der Standardpreis."), (h.Warnung, h.Text));

        var weiter = Preisfindung.Finde(fall, blaetter, Ablaufverhalten.Weitergelten);
        Assert.Equal(302.24m, Preis(weiter).Positionswert);
        Assert.True(weiter.Hinweise[0].Warnung);

        var keiner = Preisfindung.Finde(fall, blaetter, Ablaufverhalten.KeinPreis);
        Assert.Null(keiner.Preis);
        Assert.Contains("abgelaufen", keiner.KeinPreis, StringComparison.Ordinal);

        // Letzter Tag gehört noch dazu.
        Assert.Equal(302.24m, Preis(Preisfindung.Finde(fall with { Stichtag = new(2027, 6, 30) }, blaetter)).Positionswert);
    }

    [Fact]
    public void Abgelaufenes_Blatt_warnt_nur_wenn_es_getroffen_haette() =>
        Assert.Empty(Finde(4, "STK", new(2027, 7, 1), StandardPlatte, Kunde(Gruppe(1, 40, 50, (0, 6.50m)))).Hinweise);

    [Fact]
    public void Beispiel_9_Rundungsstufe_fuenf_Cent()
    {
        // 75,5625 → 75,55 €; × 4 = 302,20 €.
        var p = Preis(Preisfindung.Finde(new(Maerz, new(4, "STK"), Zuschnitt()), [Kunde(Gruppe(1, 20, 30, (0, 6.50m)))], rundung: Rundungsstufe.FuenfCent));
        Assert.Equal((75.55m, 302.20m), (p.Betrag, p.Positionswert));
    }

    [Fact]
    public void Rangfolge_auch_wenn_der_hoehere_Rang_teurer_ist()
    {
        var kundeGruppe = Gruppe(2, 20, 30, (0, 6.50m)); // 75,56
        var standard = Standard(Gruppe(1, 20, 30, (0, 6.80m)), Artikel(2, 50m));
        Assert.Equal((90m, Preisquelle.KundeArtikel), Kurz(Finde(4, "STK", Maerz, standard, Kunde(Artikel(1, 90m), kundeGruppe))));
        Assert.Equal((75.56m, Preisquelle.KundePreisgruppe), Kurz(Finde(4, "STK", Maerz, standard, Kunde(kundeGruppe))));
        Assert.Equal((50m, Preisquelle.StandardArtikel), Kurz(Finde(4, "STK", Maerz, standard)));
        Assert.Equal((79.05m, Preisquelle.StandardPreisgruppe), Kurz(Finde(4, "STK", Maerz, StandardPlatte)));

        // Kunde 4 × 90 = 360, Standard 4 × 50 = 200.
        var h = Assert.Single(Finde(4, "STK", Maerz, standard, Kunde(Artikel(1, 90m))).Hinweise);
        Assert.Equal("Standardpreis wäre günstiger: 200,00 € statt 360,00 € (Preisliste 500000/1, Zeile 2).", h.Text);
        static (decimal, Preisquelle) Kurz(Preisergebnis e) => (Preis(e).Betrag, Preis(e).Herkunft.Quelle);
    }

    [Fact]
    public void Engster_Dickenbereich_dann_Farbe()
    {
        var weit = Gruppe(1, null, null, (0, 9m));
        var mittel = Gruppe(2, 20, 30, (0, 8m));
        var farbe = mittel with { Nr = 3, Gruppe = mittel.Gruppe! with { Farbe = "Natur" }, Staffel = [new(0, 7m)] };
        var oberflaeche = weit with { Nr = 4, Gruppe = weit.Gruppe! with { Oberflaeche = "Gehobelt" }, Staffel = [new(0, 6m)] };
        var liste = Standard(weit, mittel, farbe, oberflaeche);
        decimal Je(Preisartikel a) => Preis(Preisfindung.Finde(new(Maerz, new(1, "KG"), a), [liste])).Betrag;
        Assert.Equal(7m, Je(Zuschnitt()));
        Assert.Equal(8m, Je(Zuschnitt(farbe: "blau")));
        Assert.Equal(9m, Je(Zuschnitt(dicke: 40m)));
        Assert.Equal(6m, Je(Zuschnitt(oberflaeche: "Gehobelt")));
        // Beide Grenzen zählen mit; eine andere Sorte ist eine andere Preisgruppe.
        Assert.Equal(7m, Je(Zuschnitt(dicke: 20m)));
        Assert.Equal(7m, Je(Zuschnitt(dicke: 30m)));
        Assert.Null(Preisfindung.Finde(new(Maerz, new(1, "KG"), Zuschnitt(sorte: null)), [liste]).Preis);
    }

    [Fact]
    public void Preis_zu_einem_Index_gilt_nur_fuer_ihn()
    {
        var liste = Standard(Artikel(1, 12m, "A"), Artikel(2, 10m));
        decimal? Je(string? index, Preisblatt b) => Preisfindung.Finde(new(Maerz, new(1, "STK"), Zuschnitt(index)), [b]).Preis?.Betrag;
        Assert.Equal(12m, Je("A", liste));
        Assert.Equal(10m, Je("B", liste));
        Assert.Equal(10m, Je(null, liste));
        var nurA = Standard(Artikel(1, 12m, "A"));
        Assert.Null(Je("B", nurA));
        Assert.Contains("Index A", Preisfindung.Finde(new(Maerz, new(1, "STK"), Zuschnitt("B")), [nurA]).KeinPreis, StringComparison.Ordinal);
    }

    [Fact]
    public void Neue_Version_loest_ab_auch_rueckwirkend_nachvollziehbar()
    {
        var alt = StandardPlatte;
        var neu = alt with { Version = 2, GueltigAb = new(2027, 4, 1), Zeilen = [Gruppe(1, 20, 30, (0, 7m))] };
        Assert.Equal(6.80m, Preis(Finde(1, "KG", new(2027, 3, 31), alt, neu)).Betrag);
        Assert.Equal(7m, Preis(Finde(1, "KG", new(2027, 4, 1), neu, alt)).Betrag);
        // Endet die neue, lebt die alte nicht wieder auf.
        Assert.Contains("500000/2 ist seit 30.04.2027 abgelaufen", Finde(1, "KG", new(2027, 5, 1), alt, neu with { GueltigBis = new(2027, 4, 30) }).KeinPreis, StringComparison.Ordinal);
    }

    [Fact]
    public void Zwei_Listen_eines_Kunden_spaetere_gewinnt_andere_fuellt_auf()
    {
        var jahr = Kunde(Gruppe(1, 20, 30, (0, 6.50m)), Gruppe(2, 40, 50, (0, 6m)));
        var sonder = new Preisblatt("500002", 1, "100001", "EUR", new(2027, 3, 1), null, [Gruppe(1, 20, 30, (0, 5m))]);
        Assert.Equal("500002", Preis(Finde(1, "KG", Maerz, jahr, sonder)).Herkunft.Liste);
        Assert.Equal("500001", Preis(Preisfindung.Finde(new(Maerz, new(1, "KG"), Zuschnitt(dicke: 45m)), [jahr, sonder])).Herkunft.Liste);
    }

    [Fact]
    public void Preis_je_hundert_und_Rundung_auf_null()
    {
        // 12,50 je 100 Stk: 250 Stk = 31,25 €; je Stück gefragt 0,125 → 0,13.
        var liste = Standard(Artikel(1, 12.50m, je: 100m));
        var p = Preis(Finde(250, "STK", Maerz, liste));
        Assert.Equal((12.50m, 100m, 31.25m), (p.Betrag, p.Preismenge, p.Positionswert));
        var einzeln = Preisfindung.Finde(new(Maerz, new(250, "STK"), Zuschnitt(), 1m), [liste]);
        Assert.Equal((0.13m, 32.50m), (Preis(einzeln).Betrag, Preis(einzeln).Positionswert));
        Assert.Contains(einzeln.Hinweise, h => h.Art == Preishinweisart.Rundung);

        // 0,20 je 100 = 0,002 je Stück: rundet auf 0, also kein Preis statt 0 €.
        var winzig = Preisfindung.Finde(new(Maerz, new(250, "STK"), Zuschnitt(), 1m), [Standard(Artikel(1, 0.20m, je: 100m))]);
        Assert.Null(winzig.Preis);
        Assert.Contains("rundet auf 0", winzig.KeinPreis, StringComparison.Ordinal);
    }

    [Fact]
    public void Kein_Preis_nennt_den_Grund()
    {
        Assert.Equal("Am 15.03.2027 gilt keine Preisliste.", Finde(1, "KG", Maerz).KeinPreis);
        Assert.Contains("keine Zeile für Artikel 40000009 und keine für PE1000, REIN, Platte, natur, 25 mm", Finde(1, "KG", Maerz, Standard(Gruppe(1, 1, 2, (0, 1m)))).KeinPreis, StringComparison.Ordinal);
        Assert.Contains("größer als 0", Finde(0, "KG", Maerz, StandardPlatte).KeinPreis, StringComparison.Ordinal);
        // Ohne Umrechnung nach m² nennt die Meldung Liste und Zeile.
        Assert.StartsWith("Preisliste 500000/1, Zeile 1:", Finde(1, "M2", Maerz, StandardPlatte).KeinPreis, StringComparison.Ordinal);
    }

    [Fact]
    public void Fremde_Waehrung_wird_gemeldet_nicht_umgerechnet()
    {
        var e = Preisfindung.Finde(new(Maerz, new(1, "KG"), Zuschnitt(), Kundenwaehrung: "CHF"), [StandardPlatte]);
        Assert.Equal((6.80m, "EUR"), (Preis(e).Betrag, Preis(e).Waehrung));
        Assert.Contains(e.Hinweise, h => h is { Art: Preishinweisart.Waehrung, Warnung: true });
    }

    private static decimal Zahl(string text) => decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
