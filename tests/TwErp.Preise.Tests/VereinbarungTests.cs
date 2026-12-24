using System.Globalization;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Tests;

/// <summary>
/// Rang 1 der Preisfindung: Vereinbarung vor Kundenblatt vor Standard. Zuschnitt wie in den Beispielen des Konzepts: 11,625 kg je Stück, Standard 6,80 €/kg, Kundenblatt 6,50 €/kg
/// vom 01.01. bis 30.06.2027. Von Hand: Standard 11,625 × 6,80 = 79,05 €; Kundenblatt 11,625 × 6,50 = 75,5625 → 75,56 €.
/// </summary>
public class VereinbarungTests
{
    private static readonly DateOnly Maerz = new(2027, 3, 15);
    private static readonly Preisgruppe Platte = new("PE1000", "REIN", "Platte", null, null, 20, 30);

    private static Preisartikel Artikel(string? index = null, string nummer = "40000009") => new(nummer, index, "PE1000", "REIN", "Platte", "natur", null, 25m, new("STK", [new("KG", 11.625m, 1m)]));

    private static readonly Preisblatt Standard = new("500000", 1, null, "EUR", new(2026, 1, 1), null, [new(1, null, null, Platte, "KG", 1m, [new(0, 6.80m), new(100, 6.20m)])]);
    private static readonly Preisblatt Kundenblatt = new("500001", 1, "100001", "EUR", new(2027, 1, 1), new(2027, 6, 30), [new(1, null, null, Platte, "KG", 1m, [new(0, 6.50m)])]);

    private static Preisblatt V(string nummer, DateOnly ab, DateOnly? bis, string? index, string basis, decimal je, params (decimal Ab, decimal Preis)[] staffel) =>
        new(nummer, 1, "100001", "EUR", ab, bis, [new(1, "40000009", index, null, basis, je, [.. staffel.Select(s => new Staffelstufe(s.Ab, s.Preis))])]) { AusBeleg = "Angebot 2000001/2" };

    private static Preisblatt V(params (decimal Ab, decimal Preis)[] staffel) => V("V-000001", new(2027, 3, 1), new(2027, 3, 31), null, "STK", 1m, staffel);

    private static Preisergebnis Finde(decimal menge, DateOnly tag, params Preisblatt[] mehr) => Preisfindung.Finde(new(tag, new(menge, "STK"), Artikel()), [Standard, Kundenblatt, .. mehr]);

    [Fact]
    public void Vereinbarung_geht_Kundenblatt_und_Standard_vor()
    {
        // 4 × 72,90 = 291,60 €; das Kundenblatt gäbe 4 × 75,56 = 302,24 €.
        var e = Finde(4, Maerz, V((0, 72.90m)));
        Assert.Equal((72.90m, 291.60m, Preisquelle.Vereinbarung, "V-000001"), (e.Preis!.Betrag, e.Preis.Positionswert, e.Preis.Herkunft.Quelle, e.Preis.Herkunft.Liste));
        Assert.Equal("Vereinbarung V-000001 aus Angebot 2000001/2, gültig bis 31.03.2027", e.Preis.Herkunft.Text);
        Assert.Contains(e.Rechenweg, s => s.Bezeichnung == "Vereinbarter Preis");
        Assert.Empty(e.Hinweise);
    }

    [Fact]
    public void Auch_eine_teurere_Vereinbarung_gilt_und_nennt_den_guenstigsten_anderen_Preis()
    {
        // 10 Stk = 116,25 kg: Kundenblatt 755,60 €, Standard ab 100 kg 72,08 × 10 = 720,80 €, Vereinbarung 80,00 × 10 = 800,00 €.
        var e = Finde(10, Maerz, V((0, 80m)));
        Assert.Equal(800m, e.Preis!.Positionswert);
        Assert.Equal("Standardpreis wäre günstiger: 720,80 € statt 800,00 € (Preisliste 500000/1, Zeile 1).", Assert.Single(e.Hinweise).Text);
        // 4 Stk: Kundenblatt 302,24 € liegt unter Standard 316,20 € und unter 320,00 €.
        Assert.Equal("Preis des Kundenblatts wäre günstiger: 302,24 € statt 320,00 € (Kundenblatt 500001/1, Zeile 1).", Assert.Single(Finde(4, Maerz, V((0, 80m))).Hinweise).Text);
    }

    [Theory]
    [InlineData("2027-02-28", 75.56, Preisquelle.KundePreisgruppe)]
    [InlineData("2027-03-01", 72.90, Preisquelle.Vereinbarung)] // erster Tag zählt mit
    [InlineData("2027-03-31", 72.90, Preisquelle.Vereinbarung)] // letzter Tag zählt mit
    [InlineData("2027-04-01", 75.56, Preisquelle.KundePreisgruppe)]
    [InlineData("2027-06-30", 75.56, Preisquelle.KundePreisgruppe)]
    [InlineData("2027-07-01", 79.05, Preisquelle.StandardPreisgruppe)]
    public void Der_Tag_des_Bestelleingangs_entscheidet_Grenztage_einschliesslich(string tag, double preis, Preisquelle quelle)
    {
        var e = Finde(4, DateOnly.Parse(tag, CultureInfo.InvariantCulture), V((0, 72.90m)));
        Assert.Equal(((decimal)preis, quelle), (e.Preis!.Betrag, e.Preis.Herkunft.Quelle));
    }

    [Fact]
    public void Nach_dem_Ende_steht_ein_Hinweis_da_ein_Jahr_lang()
    {
        Assert.Contains(Finde(4, new(2027, 4, 1), V((0, 72.90m))).Hinweise, h => h is { Art: Preishinweisart.VereinbarungGiltNicht, Warnung: true } && h.Text == "Vereinbarung V-000001 aus Angebot 2000001/2 ist seit 31.03.2027 abgelaufen.");
        Assert.Contains(Finde(4, new(2028, 3, 30), V((0, 72.90m))).Hinweise, h => h.Art == Preishinweisart.VereinbarungGiltNicht);
        Assert.DoesNotContain(Finde(4, new(2028, 3, 31), V((0, 72.90m))).Hinweise, h => h.Art == Preishinweisart.VereinbarungGiltNicht);
    }

    [Fact]
    public void Ueberschneiden_sich_zwei_gewinnt_das_spaetere_Gueltig_ab()
    {
        var (alt, neu) = (V("V-000009", new(2027, 1, 1), null, null, "STK", 1m, (0, 70m)), V("V-000002", new(2027, 3, 15), new(2027, 3, 20), null, "STK", 1m, (0, 71m)));
        Assert.Equal((70m, 71m, 71m, 70m), (Finde(1, new(2027, 3, 14), neu, alt).Preis!.Betrag, Finde(1, new(2027, 3, 15), neu, alt).Preis!.Betrag, Finde(1, new(2027, 3, 20), alt, neu).Preis!.Betrag,
            Finde(1, new(2027, 3, 21), alt, neu).Preis!.Betrag));
        // Gleicher Beginn: die höhere Nummer, also die zuletzt angelegte.
        Assert.Equal(69m, Finde(1, Maerz, alt, alt with { Nummer = "V-000010", Zeilen = [alt.Zeilen[0] with { Staffel = [new(0, 69m)] }] }).Preis!.Betrag);
    }

    [Fact]
    public void Zwischen_zwei_Staffeln_gilt_die_erreichte_und_unter_der_kleinsten_keine()
    {
        var v = V((50, 60m), (100, 55m));
        // 75 Stk erreichen 50, nicht 100: 75 × 60,00 = 4.500,00 €.
        Assert.Equal((60m, 4500m, 50m), (Finde(75, Maerz, v).Preis!.Betrag, Finde(75, Maerz, v).Preis!.Positionswert, Finde(75, Maerz, v).Preis!.Herkunft.AbMenge));
        Assert.Equal((55m, 60m), (Finde(100, Maerz, v).Preis!.Betrag, Finde(99, Maerz, v).Preis!.Betrag));
        // 49 Stk: Kundenblatt 75,56 €, und der Grund steht da.
        var e = Finde(49, Maerz, v);
        Assert.Equal((75.56m, Preisquelle.KundePreisgruppe), (e.Preis!.Betrag, e.Preis.Herkunft.Quelle));
        Assert.Contains(e.Hinweise, h => h.Text == "Vereinbarung V-000001 aus Angebot 2000001/2 gilt erst ab 50 Stk.");
        // Eine ältere Vereinbarung ohne Mindestmenge gilt weiter.
        Assert.Equal(70m, Finde(49, Maerz, v, V("V-000000", new(2027, 1, 1), null, null, "STK", 1m, (0, 70m))).Preis!.Betrag);
    }

    /// <summary>Der Vertrieb muss lesen können, woran es liegt und wer es löst; er selbst darf keinen Index freigeben.</summary>
    [Fact]
    public void Index_in_Arbeit_nennt_wer_ihn_freigibt()
    {
        var v = V("V-000001", new(2027, 3, 1), null, "B", "STK", 1m, (0, 72.90m));
        string Hinweis(Preisartikel a) => Assert.Single(Preisfindung.Finde(new(Maerz, new(4, "STK"), a), [Standard, Kundenblatt, v]).Hinweise, h => h.Art == Preishinweisart.VereinbarungGiltNicht).Text;
        Assert.Equal("Vereinbarung V-000001 aus Angebot 2000001/2 gilt für Index B. Index B ist noch nicht freigegeben. Die Arbeitsvorbereitung muss ihn freigeben, dann gilt der vereinbarte Preis.", Hinweis(Artikel() with { InArbeit = ["B"] }));
        Assert.EndsWith("gilt für Index B, gefragt ist Index A. Index B ist noch nicht freigegeben. Die Arbeitsvorbereitung muss ihn freigeben, dann gilt der vereinbarte Preis.", Hinweis(Artikel("A") with { InArbeit = ["B"] }), StringComparison.Ordinal);
        Assert.EndsWith("gilt für Index B, gefragt ist der Artikel ohne Index.", Hinweis(Artikel() with { InArbeit = ["C"] }), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("B", "B", true)]
    [InlineData("B", "C", false)]
    [InlineData("B", null, false)]
    [InlineData(null, "B", false)]
    [InlineData(null, null, true)]
    public void Der_Index_muss_genau_passen(string? vereinbart, string? gefragt, bool gilt)
    {
        var v = V("V-000001", new(2027, 3, 1), null, vereinbart, "STK", 1m, (0, 72.90m));
        var e = Preisfindung.Finde(new(Maerz, new(4, "STK"), Artikel(gefragt)), [Standard, Kundenblatt, v]);
        Assert.Equal(gilt ? 72.90m : 75.56m, e.Preis!.Betrag);
        Assert.Equal(!gilt, e.Hinweise.Any(h => h.Art == Preishinweisart.VereinbarungGiltNicht));
    }

    [Fact]
    public void Der_vereinbarte_Preis_wird_nicht_noch_einmal_gerundet_oder_erhoeht()
    {
        // Rundungsstufe 0,05 € und 4 % im Preis gelten für Listen: 75,5625 × 1,04 = 78,585 → 78,60 €. Vereinbart sind 72,91 €, und dabei bleibt es.
        var teuerung = new Zuschlagsregel(Zuschlagsart.Materialteuerung, Zuschlagsbezug.Prozent, 4m, null, null, new(2027, 1, 1), null, ImBeleg: false, null);
        decimal Preis(params Preisblatt[] mehr) => Preisfindung.Finde(new(Maerz, new(4, "STK"), Artikel()), [Standard, Kundenblatt, .. mehr], rundung: Rundungsstufe.FuenfCent, teuerung: teuerung).Preis!.Betrag;
        Assert.Equal((78.60m, 72.91m), (Preis(), Preis(V((0, 72.91m)))));
    }

    [Fact]
    public void Preis_je_100_Stueck_und_Preis_je_kg()
    {
        // 250 Stk zu 12,34 € je 100: 30,85 €.
        Assert.Equal((12.34m, 100m, 30.85m), Drei(Finde(250, Maerz, V("V-000001", new(2027, 3, 1), null, null, "STK", 100m, (0, 12.34m)))));
        // 6,00 € je kg, gefragt in Stück: 11,625 × 6 = 69,75 €; × 4 = 279,00 €.
        Assert.Equal((69.75m, 1m, 279m), Drei(Finde(4, Maerz, V("V-000001", new(2027, 3, 1), null, null, "KG", 1m, (0, 6m)))));
        static (decimal, decimal, decimal) Drei(Preisergebnis e) => (e.Preis!.Betrag, e.Preis.Preismenge, e.Preis.Positionswert);
    }

    [Fact]
    public void Ein_anderer_Artikel_und_ein_Zuschnitt_aus_der_Platte_bekommen_den_Preis_nicht()
    {
        var v = V((0, 1m));
        Assert.Equal(75.56m, Preisfindung.Finde(new(Maerz, new(4, "STK"), Artikel(nummer: "40000010")), [Kundenblatt, v]).Preis!.Betrag);
        Assert.Equal(75.56m, Preisfindung.Finde(new(Maerz, new(4, "STK"), Artikel() with { NachMass = true }), [Kundenblatt, v]).Preis!.Betrag);
    }

    /// <summary>
    /// Zufällige Vereinbarungen neben Kundenblatt und Standard. Der Vergleich rechnet unabhängig: unter allen, die am Tag gelten und deren Mindestmenge erreicht ist, die mit dem spätesten Beginn, dann
    /// der höchsten Nummer; deren letzte erreichte Stufe.
    /// </summary>
    [Property(MaxTest = 1000)]
    public Property Rang_Stichtag_und_Stufe_ueber_Zufallsfaelle()
    {
        var eine = from ab in Gen.Choose(-20, 20)
                   from dauer in Gen.Choose(-1, 30)
                   from beginn in Gen.Choose(0, 5)
                   from schritt in Gen.Choose(1, 5)
                   from preise in Gen.Choose(1, 20_000).ArrayOf(3)
                   from stufen in Gen.Choose(1, 3)
                   from index in Gen.Elements<string?>(null, null, "B")
                   select (ab, dauer, index, Staffel: Enumerable.Range(0, stufen).Select(i => (Ab: (decimal)(beginn + (i * schritt)), Preis: preise[i] / 100m)).ToArray());
        return Prop.ForAll((from n in Gen.Choose(0, 5) from alle in eine.ArrayOf(n) from menge in Gen.Choose(1, 15) select (alle, menge)).ToArbitrary(), fall =>
        {
            var liste = fall.alle.Select((v, i) => V($"V-{i + 1:000000}", Maerz.AddDays(v.ab), v.dauer < 0 ? null : Maerz.AddDays(v.ab + v.dauer), v.index, "STK", 1m, v.Staffel)).ToArray();
            var sieger = fall.alle.Select((v, i) => (v, i)).Where(x => x.v.index is null && x.v.ab <= 0 && (x.v.dauer < 0 || x.v.ab + x.v.dauer >= 0) && x.v.Staffel[0].Ab <= fall.menge)
                .OrderBy(x => x.v.ab).ThenBy(x => x.i).Select(x => (decimal?)x.v.Staffel.Last(s => s.Ab <= fall.menge).Preis).LastOrDefault();
            var e = Finde(fall.menge, Maerz, liste);
            var gedreht = Finde(fall.menge, Maerz, [.. liste.Reverse()]);
            return e.Preis!.Betrag == (sieger ?? 75.56m) && (e.Preis.Herkunft.Quelle == Preisquelle.Vereinbarung) == sieger.HasValue && Equals(e.Preis, gedreht.Preis)
                && e.Preis.Positionswert == decimal.Round(e.Preis.Betrag * fall.menge, 2, MidpointRounding.AwayFromZero);
        });
    }

    [Fact]
    public void Pruefung_nennt_jedes_falsche_Feld()
    {
        var gut = new Vereinbarung("100001", "40000009", null, "EUR", "STK", 1m, [new(50, 60m)], new(2027, 3, 1), new(2027, 3, 1), "Angebot", "2000001/2");
        Assert.Empty(Vereinbarungsregeln.Pruefe(gut));
        Assert.Equal(["artikel", "beleg", "einheit", "gueltigBis", "kunde", "preismenge", "stufen"], Vereinbarungsregeln.Pruefe(gut with
        {
            Kunde = null,
            Artikel = null,
            Einheit = "L",
            Preismenge = 0,
            Staffel = [],
            GueltigBis = new(2027, 2, 28),
            Belegnummer = null,
        }).Keys.Order(StringComparer.Ordinal));
        // Drei Nachkommastellen würden beim Runden etwas anderes ergeben als zugesagt.
        Assert.Contains("zwei Nachkommastellen", Vereinbarungsregeln.Pruefe(gut with { Staffel = [new(0, 0.125m)] })["stufen"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2027-01-01", "2027-06-30", "2027-06-30", null, true)] // gemeinsamer Grenztag
    [InlineData("2027-01-01", "2027-06-30", "2027-07-01", null, false)]
    [InlineData("2027-01-01", null, "2030-01-01", "2030-01-02", true)]
    [InlineData("2027-05-01", "2027-05-31", "2027-01-01", "2027-04-30", false)]
    [InlineData("2027-05-01", "2027-05-31", "2027-01-01", "2027-05-01", true)]
    public void Ueberschneidung_zaehlt_die_Grenztage_mit(string ab1, string? bis1, string ab2, string? bis2, bool erwartet)
    {
        static DateOnly Tag(string t) => DateOnly.Parse(t, CultureInfo.InvariantCulture);
        Assert.Equal(erwartet, Vereinbarungsregeln.Ueberschneiden(Tag(ab1), bis1 is null ? null : Tag(bis1), Tag(ab2), bis2 is null ? null : Tag(bis2)));
        Assert.Equal(erwartet, Vereinbarungsregeln.Ueberschneiden(Tag(ab2), bis2 is null ? null : Tag(bis2), Tag(ab1), bis1 is null ? null : Tag(bis1)));
    }

    /// <summary>
    /// Alt je 100 Stück: ab 100 zu 12,00, ab 500 zu 10,00. Neu je 1 Stück: ab 200 zu 0,11. Bei 200 galten 12,00 ÷ 100 = 0,12, bei 500 dagegen 10,00 ÷ 100 = 0,10: dort wird es teurer. Unter 200 bleibt die alte.
    /// </summary>
    [Fact]
    public void Verdraengte_Preise_stehen_je_Menge_daneben()
    {
        var v = Vereinbarungsregeln.Vergleiche([new(100, 12.00m), new(500, 10.00m)], 100, [new(200, 0.11m)], 1);
        Assert.Equal([new(200, 0.12m, 0.11m), new(500, 0.10m, 0.11m)], v);
    }
}
