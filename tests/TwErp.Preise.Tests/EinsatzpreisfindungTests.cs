using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Tests;

/// <summary>Materialpreise (VK16): Rangfolge, Stichtag, Einheiten und Nachkommastellen, von Hand gerechnet und über Zufallsfälle.</summary>
public class EinsatzpreisfindungTests
{
    private static readonly DateOnly Maerz = new(2027, 3, 1);
    private static readonly DateOnly Januar = new(2027, 1, 1);

    /// <summary>Zuschnitt 520 × 180 × 20 mm aus PE 1000: 0,0936 m² und 1,74096 kg je Stück.</summary>
    private static readonly Artikelumrechnung Gleitleiste = new("STK", [new("KG", 1.74096m, 1m), new("M", 0.52m, 1m), new("M2", 0.0936m, 1m)]);

    private static readonly Einsatzanfrage Platte = new("30000001", "PE1000", "REIN", "Platte", 20m, "KG", Gleitleiste, Zuschnitt: true);

    private static Einsatzpreiszeile Stoff(decimal preis, string einheit = "KG", string? sorte = null, string? form = null, decimal? von = null, decimal? bis = null, DateOnly? ab = null, DateOnly? ende = null, decimal je = 1m) =>
        new(null, new("PE1000", sorte, form, von, bis), einheit, je, preis, ab ?? Januar, ende);

    private static Einsatzpreiszeile Artikel(decimal preis, string einheit = "KG", DateOnly? ab = null, DateOnly? ende = null, decimal je = 1m) => new("30000001", null, einheit, je, preis, ab ?? Januar, ende);

    private static Einsatzauskunft Finde(Einsatzanfrage a, params Einsatzpreiszeile[] zeilen) => Einsatzpreisfindung.Finde(a, Maerz, zeilen);

    private static decimal Betrag(Einsatzauskunft e) => e.Preis?.Betrag ?? throw new InvalidOperationException(e.KeinPreis);

    [Theory]
    // Gleiche Einheit: unverändert.
    [InlineData("5.00", "KG", 1, "KG", "5")]
    [InlineData("1.234567", "KG", 1, "KG", "1.234567")]
    // 186,00 €/m² × 0,0936 m² = 17,4096 € je Zuschnitt ÷ 1,74096 kg = 10,00 €/kg.
    [InlineData("186.00", "M2", 1, "KG", "10")]
    [InlineData("186.00", "M2", 1, "STK", "17.4096")]
    // 5,00 €/kg × 1,74096 kg = 8,7048 € je Zuschnitt.
    [InlineData("5.00", "KG", 1, "STK", "8.7048")]
    // 1,00 € je 3 kg = 0,333333… und 2,00 € je 3 kg = 0,666666… €/kg, sechs Stellen, kaufmännisch.
    [InlineData("1.00", "KG", 3, "KG", "0.333333")]
    [InlineData("2.00", "KG", 3, "KG", "0.666667")]
    // 420,00 € je 100 kg = 4,20 €/kg.
    [InlineData("420.00", "KG", 100, "KG", "4.2")]
    // 5,00 €/kg × 1,74096 ÷ 0,0936 m² = 93,00 €/m² (20 mm × 0,93 kg/dm³ = 18,6 kg/m²).
    [InlineData("5.00", "KG", 1, "M2", "93")]
    public void Einheiten_von_Hand_gerechnet(string preis, string einheit, int je, string gefragt, string erwartet)
    {
        var k = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal(decimal.Parse(erwartet, k), Betrag(Finde(Platte with { Einheit = gefragt }, Stoff(decimal.Parse(preis, k), einheit, je: je))));
    }

    [Fact]
    public void Stange_je_Meter_und_Schraube_je_hundert_Stueck()
    {
        // 850,00 € je 100 m = 8,50 €/m; Abschnitt 140 mm = 1,19 € je Stück.
        var stange = new Einsatzanfrage("30000001", "1.0503", null, "StangeRund", null, "STK", new("STK", [new("M", 0.14m, 1m)]), Zuschnitt: true);
        Assert.Equal(1.19m, Betrag(Finde(stange, Artikel(850m, "M", je: 100m))));
        // 12,50 € je 100 Stk = 0,125 €/Stk; ohne gefragte Einheit in der gepflegten.
        var e = Finde(new("30000001", null), Artikel(12.50m, "STK", je: 100m));
        Assert.Equal((0.125m, "STK"), (e.Preis!.Betrag, e.Preis.Einheit));
    }

    [Fact]
    public void Preis_der_ganzen_Platte_gilt_nicht_fuer_einen_Zuschnitt()
    {
        var e = Finde(Platte, Artikel(900m, "STK"));
        Assert.Null(e.Preis);
        Assert.Contains("gilt je Stk", e.KeinPreis, StringComparison.Ordinal);
        Assert.Null(Finde(Platte with { Einheit = "M" }, Artikel(50m, "M")).Preis);
        // Der allgemeinere Preis je kg gilt, aber nicht stillschweigend.
        var mit = Finde(Platte, Artikel(900m, "STK"), Stoff(5m));
        Assert.Equal(5m, Betrag(mit));
        Assert.Contains("allgemeinere Preis PE1000", mit.Preis!.Hinweis, StringComparison.Ordinal);
    }

    [Fact]
    public void Preis_der_ganzen_Platte_gilt_ueber_die_Einheiten_des_Artikels_auch_fuer_den_Zuschnitt()
    {
        // Platte 2050 × 1020 × 20 mm: 41,82 dm³ × 0,93 = 38,8926 kg und 2,091 m². 217,80 € ÷ 38,8926 kg = 5,6000370… €/kg.
        var platte = Platte with { Artikeleinheiten = new("KG", [new("STK", 1m, 38.8926m), new("M2", 2.091m, 38.8926m)]) };
        var e = Finde(platte, Artikel(217.80m, "STK"), Stoff(5m));
        Assert.Equal((5.600037m, "KG", null), (Betrag(e), e.Preis!.Einheit, e.Preis.Hinweis));
        Assert.Contains("Artikel 30000001", e.Preis.Herkunft, StringComparison.Ordinal);
        Assert.Contains("umgerechnet aus dem Preis je Stk", e.Preis.Herkunft, StringComparison.Ordinal);
        // Je Zuschnitt 1,74096 kg × 5,600037… = 9,749440 €, je m² 217,80 ÷ 2,091 = 104,160689 €. 2.178,00 € je 10 Stk ist derselbe Preis.
        Assert.Equal(9.74944m, Betrag(Finde(platte with { Einheit = "STK" }, Artikel(217.80m, "STK"))));
        Assert.Equal(104.160689m, Betrag(Finde(platte with { Einheit = "M2" }, Artikel(217.80m, "STK"))));
        Assert.Equal(5.600037m, Betrag(Finde(platte, Artikel(2178m, "STK", je: 10m))));
        // Ohne gefragte Einheit nicht „je Stk“: Das hieße in der Kalkulation je Zuschnitt.
        Assert.Equal((5.600037m, "KG"), Finde(platte with { Einheit = null }, Artikel(217.80m, "STK")).Preis is { } p ? (p.Betrag, p.Einheit) : default);
        // Der Artikel kennt nur seine Fläche: 217,80 ÷ 2,091 m² × 0,0936 m² ÷ 1,74096 kg = 5,600037 €/kg.
        Assert.Equal(5.600037m, Betrag(Finde(platte with { Artikeleinheiten = new("STK", [new("M2", 2.091m, 1m)]) }, Artikel(217.80m, "STK"))));
        // Weder kg noch m²: Der allgemeinere Preis gilt, mit Hinweis.
        Assert.Contains("allgemeinere Preis PE1000", Finde(platte with { Artikeleinheiten = new("STK", []) }, Artikel(217.80m, "STK"), Stoff(5m)).Preis!.Hinweis, StringComparison.Ordinal);
    }

    [Fact]
    public void Rangfolge_Artikel_vor_Sorte_vor_Form_vor_engerer_Dicke_vor_Werkstoff()
    {
        Einsatzpreiszeile[] rang =
        [
            Artikel(1m), Stoff(2m, sorte: "rein", form: "Platte"), Stoff(3m, sorte: "REIN"), Stoff(4m, form: "Platte", von: 20, bis: 20), Stoff(5m, form: "Platte", von: 10, bis: 30),
            Stoff(6m, form: "Platte", von: 5), Stoff(7m, form: "Platte"), Stoff(8m),
        ];
        for (var i = 0; i < rang.Length; i++)
        {
            Assert.Equal(i + 1m, Betrag(Finde(Platte, [.. rang[i..].Reverse()])));
        }
        // Was nicht passt, zählt nicht: andere Sorte, Form, Dicke, anderer Werkstoff oder Artikel.
        Assert.Null(Finde(Platte, Stoff(1m, sorte: "REG"), Stoff(1m, form: "StangeRund"), Stoff(1m, form: "Platte", von: 20.001m), Stoff(1m, form: "Platte", bis: 19.999m)).Preis);
        Assert.Null(Finde(Platte with { Werkstoff = "PE500", Artikel = "3" }, Artikel(1m), Stoff(1m)).Preis);
        // Ohne bekannte Sorte oder Dicke gilt keine Zeile, die sie verlangt.
        Assert.Null(Finde(new(null, "PE1000", Form: "Platte"), Stoff(1m, sorte: "REIN"), Stoff(1m, form: "Platte", von: 1)).Preis);
    }

    [Fact]
    public void Stichtag_beide_Grenzen_zaehlen_mit_und_Altes_lebt_nicht_auf()
    {
        var alt = Stoff(4m);
        var neu = Stoff(5m, ab: Maerz, ende: Maerz.AddDays(30));
        decimal? Am(int tage) => Einsatzpreisfindung.Finde(Platte, Maerz.AddDays(tage), [alt, neu]).Preis?.Betrag;
        Assert.Equal([4m, 5m, 5m, null], new[] { Am(-1), Am(0), Am(30), Am(31) });
        var danach = Einsatzpreisfindung.Finde(Platte, Maerz.AddDays(31), [alt, neu]);
        Assert.True(danach.Abgelaufen);
        Assert.Contains("am 31.03.2027 abgelaufen", danach.KeinPreis, StringComparison.Ordinal);
        var davor = Einsatzpreisfindung.Finde(Platte, Januar.AddDays(-1), [alt, neu]);
        Assert.Equal((false, true), (davor.Abgelaufen, davor.KeinPreis!.Contains("erst ab 01.01.2027", StringComparison.Ordinal)));
        Assert.Contains("keinen Materialpreis", Finde(Platte).KeinPreis, StringComparison.Ordinal);
        Assert.NotNull(Finde(new(" ", null), alt).KeinPreis);
    }

    [Fact]
    public void Abgelaufener_genauer_Preis_weicht_dem_allgemeinen_nur_mit_Hinweis()
    {
        var e = Finde(Platte, Artikel(9m, ende: Januar.AddDays(3)), Stoff(5m));
        Assert.Equal(5m, Betrag(e));
        Assert.Contains("Artikel 30000001 ist am 04.01.2027 abgelaufen", e.Preis!.Hinweis, StringComparison.Ordinal);
        Assert.Null(Finde(Platte, Artikel(9m), Stoff(5m)).Preis!.Hinweis);
    }

    [Fact]
    public void Texte_nennen_nie_einen_Betrag()
    {
        var e = Finde(Platte, Artikel(77.77m, "STK"), Stoff(77.77m, "M2", ende: Maerz));
        Assert.Equal("Materialpreis PE1000 ab 01.01.2027, gültig bis 01.03.2027, umgerechnet aus dem Preis je m²", e.Preis!.Herkunft);
        Assert.DoesNotContain("77", $"{e.Preis.Herkunft}{e.Preis.Hinweis}{Finde(Platte, Artikel(77.77m, "STK")).KeinPreis}", StringComparison.Ordinal);
    }

    [Fact]
    public void Pflege_prueft_Angaben_und_ueberschneidende_Dicken()
    {
        Dictionary<string, string> P(Einsatzpreiszeile z, params Einsatzpreiszeile[] andere) => Einsatzregeln.Pruefe(z, null, andere);
        Assert.Empty(P(Stoff(5m)));
        Assert.Empty(P(Artikel(900m, "STK")));
        Assert.Contains("preis", P(Stoff(0m)).Keys);
        Assert.Contains("preis", P(Stoff(0.0000001m)).Keys);
        Assert.Contains("einheit", P(Stoff(5m, "L")).Keys);
        Assert.Contains("einheit", P(Stoff(5m, "STK")).Keys);
        Assert.Contains("preismenge", P(Stoff(5m, je: 0m)).Keys);
        Assert.Contains("gueltigBis", P(Stoff(5m, ende: Januar.AddDays(-1))).Keys);
        Assert.Contains("dickeVon", P(Stoff(5m, form: "StangeRund", von: 3)).Keys);
        Assert.Contains("dickeBis", P(Stoff(5m, form: "Platte", von: 30, bis: 20)).Keys);
        Assert.Contains("werkstoff", P(new(null, null, "KG", 1m, 5m, Januar)).Keys);
        Assert.Contains("dickeVon", P(Stoff(5m, form: "Platte", von: 10, bis: 30), Stoff(5m, form: "Platte", von: 30, bis: 50)).Keys);
        Assert.Empty(P(Stoff(5m, form: "Platte", von: 10, bis: 30), Stoff(5m, form: "Platte", von: 15, bis: 20), Stoff(5m, form: "Platte", von: 31), Stoff(5m, sorte: "REIN", form: "Platte", von: 20, bis: 40)));
        // Schreibweisen desselben Werkstoffs sind ein Material.
        Assert.Equal(Einsatzregeln.Schluessel(new(null, new("PE 1000"), "KG", 1m, 1m, Januar)), Einsatzregeln.Schluessel(Stoff(2m, "M2", ab: Maerz)));
    }

    // ---- Zufallsfälle ----

    private static readonly Gen<Einsatzpreiszeile> Zeile =
        from art in Gen.Choose(0, 6)
        from cent in Gen.Choose(1, 5_000_000)
        from einheit in Gen.Elements("KG", "M2")
        from je in Gen.Elements(1m, 100m, 3m)
        from ab in Gen.Choose(-60, 60)
        from dauer in Gen.Choose(-40, 90)
        from von in Gen.Choose(1, 30)
        from breite in Gen.Choose(0, 30)
        let beginn = Maerz.AddDays(ab)
        let ende = dauer < 0 ? (DateOnly?)null : beginn.AddDays(dauer)
        let preis = cent / 10_000m
        select art switch
        {
            0 => Artikel(preis, einheit, beginn, ende, je),
            1 => Stoff(preis, einheit, "REIN", null, null, null, beginn, ende, je),
            2 => Stoff(preis, einheit, null, "Platte", null, null, beginn, ende, je),
            3 or 4 => Stoff(preis, einheit, null, "Platte", von, von + breite, beginn, ende, je),
            5 => Stoff(preis, einheit, "REG", null, null, null, beginn, ende, je),
            _ => Stoff(preis, einheit, null, null, null, null, beginn, ende, je),
        };

    private static readonly Arbitrary<Einsatzpreiszeile[]> Bestand = (from n in Gen.Choose(0, 12) from z in Zeile.ArrayOf(n) select z.DistinctBy(x => (Einsatzregeln.Schluessel(x), x.GueltigAb)).ToArray()).ToArbitrary();

    [Property(MaxTest = 500)]
    public Property Reihenfolge_egal_Preis_positiv_und_am_Stichtag_gueltig() => Prop.ForAll(Bestand, zeilen =>
    {
        var e = Finde(Platte, zeilen);
        var umgekehrt = Finde(Platte, [.. zeilen.Reverse()]);
        return e == umgekehrt && (e.Preis is null) == (e.KeinPreis is not null)
            && (e.Preis is null || (e.Preis.Betrag > 0m && e.Preis.GueltigAb <= Maerz && !(e.Preis.GueltigBis < Maerz)));
    });

    /// <summary>Gegenrechnung mit einer zweiten, einfachen Umsetzung der Regeln: gleiche Zeile, gleicher Betrag.</summary>
    [Property(MaxTest = 500)]
    public Property Stimmt_mit_der_einfachen_Nachrechnung_ueberein() => Prop.ForAll(Bestand, zeilen =>
    {
        var kandidaten = zeilen.Where(z => z.GueltigAb <= Maerz && z.Gruppe?.Sorte != "REG" && !(z.Gruppe?.DickeVon > 20m) && !(z.Gruppe?.DickeBis < 20m))
            .GroupBy(Einsatzregeln.Schluessel).Select(g => g.OrderByDescending(z => z.GueltigAb).First()).Where(z => !(z.GueltigBis < Maerz))
            .OrderByDescending(z => z.Artikel is not null).ThenByDescending(z => z.Gruppe?.Sorte is not null).ThenByDescending(z => z.Gruppe?.Form is not null)
            .ThenBy(z => z.Gruppe?.DickeVon is null ? decimal.MaxValue : z.Gruppe.DickeBis - z.Gruppe.DickeVon).ThenByDescending(z => z.GueltigAb).ThenBy(Einsatzregeln.Schluessel, StringComparer.Ordinal).ToList();
        var erwartet = kandidaten.Count == 0 ? (decimal?)null
            : Math.Round(kandidaten[0].Einheit == "KG" ? kandidaten[0].Preis / kandidaten[0].Preismenge : kandidaten[0].Preis * 0.0936m / (1.74096m * kandidaten[0].Preismenge), 6, MidpointRounding.AwayFromZero);
        return (Finde(Platte, zeilen).Preis?.Betrag == erwartet).Label($"{Finde(Platte, zeilen)} statt {erwartet}");
    });

    [Property(MaxTest = 300)]
    public Property Umrechnen_aendert_den_Wert_des_Zuschnitts_nicht_um_einen_Cent() => Prop.ForAll(Gen.Choose(1, 5_000_000).ToArbitrary(), zehntausendstel =>
    {
        var zeile = Stoff(zehntausendstel / 10_000m, "M2");
        var jeKg = Betrag(Finde(Platte, zeile)) * 1.74096m;
        var jeStueck = Betrag(Finde(Platte with { Einheit = "STK" }, zeile));
        return Math.Abs(jeKg - jeStueck) < 0.00001m;
    });
}
