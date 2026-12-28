using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Tests;

/// <summary>Wann ein vereinbarter Preis eine zweite Person braucht (Konzept Preise, 12a). Alle Werte von Hand gerechnet.</summary>
public class PreisfreigabeTests
{
    private static readonly DateOnly Heute = new(2027, 3, 15);
    private static readonly Preisgruppe Platte = new("PE1000", "REIN", "Platte", null, null, 20, 30);

    private static Preisartikel Artikel(string nummer = "40000009", string werkstoff = "PE1000", decimal dicke = 25m) =>
        new(nummer, null, werkstoff, "REIN", "Platte", "natur", null, dicke, new("STK", [new("KG", 11.625m, 1m)]));

    private static Preisblatt Liste(string nummer, int version, string? kunde, DateOnly ab, params Blattzeile[] zeilen) => new(nummer, version, kunde, "EUR", ab, null, zeilen);

    private static Blattzeile Gruppe(params (decimal Ab, decimal Preis)[] staffel) => new(1, null, null, Platte, "KG", 1m, [.. staffel.Select(s => new Staffelstufe(s.Ab, s.Preis))]);

    private static readonly Preisblatt Standard = Liste("500000", 1, null, new(2026, 1, 1), Gruppe((0, 6.80m), (100, 6.20m)));

    private static Preisvergleich Stufe(decimal ab, decimal preis, string einheit = "KG", decimal je = 1m, string waehrung = "EUR", decimal prozent = 5m, Zuschlagsregel? teuerung = null, params Preisblatt[] blaetter) =>
        Preisfreigabe.Vergleiche(new(ab, preis), waehrung, [(Heute, Preisfindung.Standard(Artikel(), Heute, new(ab, einheit), je, blaetter.Length > 0 ? blaetter : [Standard], Rundungsstufe.Cent, teuerung))], prozent);

    [Theory]
    [InlineData(6.80, 6.46, false)] // 6,80 × 0,95 = 6,46: genau 5 % ist frei
    [InlineData(6.80, 6.45, true)]
    [InlineData(6.80, 7.50, false)]
    [InlineData(10.00, 9.50, false)]
    [InlineData(10.00, 9.4999, true)]
    [InlineData(0.03, 0.0285, false)]
    public void Genau_an_der_Grenze_ist_frei(decimal standard, decimal preis, bool drueber) => Assert.Equal(drueber, Preisfreigabe.UeberGrenze(standard, preis, 5m));

    [Fact]
    public void Hundert_Prozent_schaltet_ab_und_null_erlaubt_nichts()
    {
        Assert.False(Preisfreigabe.UeberGrenze(6.80m, 0.01m, 100m));
        Assert.True(Preisfreigabe.UeberGrenze(6.80m, 6.79m, 0m));
        Assert.False(Preisfreigabe.UeberGrenze(6.80m, 6.80m, 0m));
    }

    [Fact]
    public void Jede_Stufe_misst_sich_am_Standardpreis_ihrer_eigenen_Menge()
    {
        // Ab 0 kg 6,80 → 6,46 frei; ab 100 kg 6,20 × 0,95 = 5,89 frei, 5,88 nicht; ab 50 kg gilt noch 6,80.
        Assert.Equal((6.80m, 5m, false), (Stufe(0, 6.46m).Standard, Stufe(0, 6.46m).AbweichungProzent, Stufe(0, 6.46m).UeberGrenze));
        Assert.False(Stufe(100, 5.89m).UeberGrenze);
        Assert.True(Stufe(100, 5.88m).UeberGrenze);
        Assert.True(Stufe(50, 5.89m).UeberGrenze);
        // Eine Stufe reicht, damit die Vereinbarung wartet.
        Assert.Equal(Vereinbarungsfreigabe.Wartet, Preisfreigabe.Stand([Stufe(0, 6.46m), Stufe(100, 5.88m)]));
        Assert.Equal(Vereinbarungsfreigabe.Frei, Preisfreigabe.Stand([Stufe(0, 6.46m), Stufe(100, 5.89m)]));
    }

    [Fact]
    public void Preis_je_hundert_Stueck_wird_umgerechnet_und_wie_in_der_Auskunft_gerundet()
    {
        // 11,625 kg × 6,80 = 79,05 € je Stück, je 100 Stück 7.905,00 €; × 0,95 = 7.509,75 €.
        Assert.Equal((7905m, false), (Stufe(1, 7509.75m, "STK", 100m).Standard, Stufe(1, 7509.75m, "STK", 100m).UeberGrenze));
        Assert.True(Stufe(1, 7509.74m, "STK", 100m).UeberGrenze);
        // 10 Stück sind 116,25 kg, also die Stufe ab 100 kg: 11,625 × 6,20 = 72,075 → 72,08 €; × 0,95 = 68,476 €.
        Assert.Equal((72.08m, false), (Stufe(10, 68.48m, "STK").Standard, Stufe(10, 68.48m, "STK").UeberGrenze));
        Assert.True(Stufe(10, 68.47m, "STK").UeberGrenze);
    }

    [Fact]
    public void Der_Zuschlag_im_Preis_zaehlt_mit()
    {
        // 6,80 + 0,20 = 7,00 €/kg; × 0,95 = 6,65 €.
        var teuerung = new Zuschlagsregel(Zuschlagsart.Materialteuerung, Zuschlagsbezug.JeKg, 0.20m, null, null, new(2026, 1, 1)) { ImBeleg = false };
        Assert.Equal((7m, false), (Stufe(0, 6.65m, teuerung: teuerung).Standard, Stufe(0, 6.65m, teuerung: teuerung).UeberGrenze));
        Assert.True(Stufe(0, 6.64m, teuerung: teuerung).UeberGrenze);
    }

    [Fact]
    public void Fremde_Waehrung_oder_Einheit_braucht_im_Zweifel_eine_zweite_Person()
    {
        var franken = Stufe(0, 99m, waehrung: "CHF");
        Assert.Equal((null, true, true), (franken.Standard, franken.BrauchtFreigabe, franken.Unklar!.Contains("ohne Kurs", StringComparison.OrdinalIgnoreCase)));
        var meter = Stufe(0, 99m, "M");
        Assert.True(meter.BrauchtFreigabe);
        Assert.Equal(Vereinbarungsfreigabe.Wartet, Preisfreigabe.Stand([meter]));
        Assert.Contains("zweite Person", Preisfreigabe.Hinweis([franken], "CHF", "KG"), StringComparison.Ordinal);
    }

    [Fact]
    public void Ohne_Standardpreis_gibt_es_nur_einen_Hinweis()
    {
        var kundenblatt = Liste("500001", 1, "100001", new(2026, 1, 1), Gruppe((0, 6.50m)));
        var v = Stufe(0, 1m, blaetter: kundenblatt);
        Assert.Equal((null, null, false), (v.Standard, v.Unklar, v.BrauchtFreigabe));
        Assert.Equal(Vereinbarungsfreigabe.OhneStandardpreis, Preisfreigabe.Stand([v]));
        Assert.Contains("keinen Standardpreis", Preisfreigabe.Hinweis([v], "EUR", "KG"), StringComparison.Ordinal);
        Assert.Null(Preisfreigabe.Hinweis([Stufe(0, 6.46m)], "EUR", "KG"));
    }

    [Fact]
    public void Der_Hinweis_nennt_die_schlimmste_Stufe_und_rundet_nie_auf_die_Grenze()
    {
        // (6,80 − 6,45) / 6,80 = 5,147 % → 5,2 %; (6,20 − 5,00) / 6,20 = 19,35 % → 19,4 %.
        Assert.Equal("5,2\u00a0%", Preisfreigabe.Prozent(Stufe(0, 6.45m).AbweichungProzent!.Value));
        Assert.StartsWith("Der Preis ab 100 kg liegt 19,4\u00a0% unter dem Standardpreis (5,00 € statt 6,20 €).", Preisfreigabe.Hinweis([Stufe(0, 6.45m), Stufe(100, 5m)], "EUR", "KG"), StringComparison.Ordinal);
    }

    [Fact]
    public void Beginnt_der_Preis_frueher_zaehlt_auch_der_Standardpreis_von_heute()
    {
        Assert.Equal([new(2027, 4, 1)], Preisfreigabe.Vergleichstage(new(2027, 4, 1), Heute));
        Assert.Equal([new(2025, 12, 1), Heute], Preisfreigabe.Vergleichstage(new(2025, 12, 1), Heute));
        // Am 01.12.2025 gab es noch keinen Standard; der von heute zählt.
        var v = Preisfreigabe.Vergleiche(new(0, 6.45m), "EUR", Preisfreigabe.Vergleichstage(new(2025, 12, 1), Heute).Select(t => (t, Preisfindung.Standard(Artikel(), t, new(0, "KG"), 1m, [Standard], Rundungsstufe.Cent, null))), 5m);
        Assert.Equal((6.80m, Heute, true), (v.Standard, v.StandardAm, v.UeberGrenze));
    }

    [Theory]
    [InlineData(6.46, 5.89, null)]
    [InlineData(6.45, 5.89, "Zeile 1 liegt 5,2")]
    [InlineData(6.46, 5.80, "Zeile 1 liegt 6,5")] // (6,20 − 5,80) / 6,20 = 6,45 %
    public void Kundenblatt_misst_sich_je_Stufe_am_Standard(decimal klein, decimal gross, string? grund)
    {
        var blatt = Liste("500001", 1, "100001", Heute, Gruppe((0, klein), (100, gross)));
        Pruefe(grund, Preisfreigabe.Unterschreitung(blatt, [Standard], Leer, 5m, Heute));
    }

    private static Blattzeile Z(int nr, decimal von, decimal bis, decimal preis) => new(nr, null, null, Platte with { DickeVon = von, DickeBis = bis }, "KG", 1m, [new(0, preis)]);

    /// <summary>Zeile 1: (6,80 − 6,40) ÷ 6,80 = 5,88 %; Zeile 2: (6,80 − 5,00) ÷ 6,80 = 26,47 %. Genannt wird die größte Abweichung.</summary>
    [Fact]
    public void Grund_nennt_die_groesste_Abweichung_und_wie_viele_Zeilen_es_sind()
    {
        var blatt = Liste("500001", 1, "100001", Heute, Z(1, 20, 22, 6.40m), Z(2, 23, 25, 5m), Z(3, 26, 30, 6.80m));
        Pruefe("Zeile 2 liegt 26,5\u00a0% unter dem Standardpreis (und eine weitere Zeile); ohne", Preisfreigabe.Unterschreitung(blatt, [Standard with { Zeilen = [Gruppe((0, 6.80m))] }], Leer, 5m, Heute));
    }

    [Fact]
    public void Mehrere_kleine_Senkungen_der_Standardliste_zaehlen_zusammen()
    {
        // 6,80 → 6,50 (4,4 %) ging allein, 6,50 → 6,20 (4,6 %) nicht mehr: gegen 6,80 sind es 8,8 %.
        var zweite = Standard with { Version = 2, GueltigAb = new(2027, 2, 1), Zeilen = [Gruppe((0, 6.50m))] };
        var dritte = Standard with { Version = 3, GueltigAb = Heute, Zeilen = [Gruppe((0, 6.20m))] };
        Assert.Null(Preisfreigabe.Unterschreitung(zweite, [Standard with { Zeilen = [Gruppe((0, 6.80m))] }], Leer, 5m, Heute));
        Pruefe("Zeile 1 liegt 8,9", Preisfreigabe.Unterschreitung(dritte, [Standard with { Zeilen = [Gruppe((0, 6.80m))] }, zweite], Leer, 5m, Heute));
        // Liegt der hohe Preis über ein Jahr zurück, zählt er nicht mehr.
        var spaeter = dritte with { GueltigAb = new(2028, 2, 2) };
        Assert.Null(Preisfreigabe.Unterschreitung(spaeter, [Standard with { Zeilen = [Gruppe((0, 6.80m))] }, zweite], Leer, 5m, new(2028, 2, 2)));
    }

    [Fact]
    public void Preisgruppe_wird_an_jeder_Dickengrenze_verglichen()
    {
        // Der Standard steigt ab 25,1 mm auf 9,00 €; eine Zeile 20 bis 30 mm zu 6,60 € liegt nur dort zu tief.
        var standard = Liste("500000", 1, null, new(2026, 1, 1), Z(1, 20, 25, 6.80m), Z(2, 25.1m, 30, 9m));
        Pruefe("Zeile 1 liegt 26,7", Preisfreigabe.Unterschreitung(Liste("500001", 1, "100001", Heute, Z(1, 20, 30, 6.60m)), [standard], Leer, 5m, Heute));
        Assert.Null(Preisfreigabe.Unterschreitung(Liste("500001", 1, "100001", Heute, Z(1, 20, 25, 6.60m)), [standard], Leer, 5m, Heute));
    }

    [Fact]
    public void Artikelzeile_misst_sich_auch_an_der_Preisgruppe()
    {
        // 11,625 × 6,80 = 79,05 € je Stück; × 0,95 = 75,0975 €.
        Preisblatt Blatt(decimal preis) => Liste("500001", 1, "100001", Heute, new Blattzeile(1, "40000009", null, null, "STK", 1m, [new(0, preis)]));
        var artikel = new Dictionary<string, Preisartikel> { ["40000009"] = Artikel() };
        Assert.Null(Preisfreigabe.Unterschreitung(Blatt(75.10m), [Standard], artikel, 5m, Heute));
        Pruefe("Zeile 1 liegt", Preisfreigabe.Unterschreitung(Blatt(75.09m), [Standard], artikel, 5m, Heute));
        Assert.Null(Preisfreigabe.Unterschreitung(Blatt(1m), [], artikel, 5m, Heute));
    }

    [Fact]
    public void Wartende_Vereinbarung_gilt_nicht_und_wird_genannt()
    {
        var v = new Preisblatt("V-000001", 1, "100001", "EUR", Heute, null, [new(1, "40000009", null, null, "STK", 1m, [new(0, 60m)])]) { AusBeleg = "Bestellung 1" };
        Assert.Equal(60m, Preisfindung.Finde(new(Heute, new(4, "STK"), Artikel()), [Standard, v]).Preis!.Betrag);
        var e = Preisfindung.Finde(new(Heute, new(4, "STK"), Artikel()), [Standard, v with { Wartet = true }]);
        Assert.Equal((79.05m, Preisquelle.StandardPreisgruppe), (e.Preis!.Betrag, e.Preis.Herkunft.Quelle));
        Assert.Contains(e.Hinweise, h => h is { Art: Preishinweisart.VereinbarungGiltNicht, Warnung: true } && h.Text.Contains("wartet auf die Freigabe", StringComparison.Ordinal));
    }

    private static readonly Dictionary<string, Preisartikel> Leer = [];

    private static void Pruefe(string? anfang, string? text)
    {
        if (anfang is null)
        {
            Assert.Null(text);
            return;
        }
        Assert.StartsWith(anfang, text, StringComparison.Ordinal);
    }
}
