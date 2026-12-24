using TwErp.Kernel.Mengen;

namespace TwErp.Kernel.Tests;

/// <summary>Referenzbeispiele und Pflegeprüfung der Mengen (Konzept Kern-Datenmodell 2 und 8, Paket A).</summary>
public class MengenTests
{
    /// <summary>Platte PE 1000, 3 050 × 1 250 × 20, ρ 0,93: 1 Stk = 70,9125 kg, 1 m² = 18,6 kg (Basis kg).</summary>
    private static readonly Artikelumrechnung Platte = new("KG", [new("STK", 1m, 70.9125m), new("M2", 1m, 18.6m)]);

    [Theory]
    [InlineData(1500, "G", "KG", 1.5)]
    [InlineData(2.5, "T", "KG", 2500)]
    [InlineData(1, "M2", "MM2", 1000000)]
    [InlineData(250, "CM", "M", 2.5)]
    [InlineData(90, "MIN", "H", 1.5)]
    [InlineData(2, "M3", "L", 2000)]
    [InlineData(3.5, "KWH", "WH", 3500)]
    public void Feste_Umrechnung_innerhalb_der_Dimension(decimal wert, string von, string nach, decimal erwartet)
    {
        var e = Einheiten.Umrechnen(new Menge(wert, von), nach);

        Assert.True(e.Ok, e.Fehler);
        Assert.Equal(erwartet, e.Wert.Wert);
        Assert.Equal(nach, e.Wert.Einheit);
    }

    [Fact]
    public void Feste_Umrechnung_ueber_Dimensionen_ist_ein_Fehler_mit_Klartext()
    {
        var e = Einheiten.Umrechnen(new Menge(1m, "KG"), "M");

        Assert.False(e.Ok);
        Assert.Contains("Artikelumrechnung", e.Fehler, StringComparison.Ordinal);
        Assert.False(Einheiten.Umrechnen(new Menge(1m, "XY"), "KG").Ok);
        Assert.False(Einheiten.Umrechnen(new Menge(1m, "KG"), "XY").Ok);
        Assert.False(Umrechner.Umrechnen(new Menge(1m, "KG"), "M2").Ok);
    }

    [Fact]
    public void Platte_eine_Platte_ist_3_8125_m2_und_70_9125_kg()
    {
        Assert.Equal(70.9125m, Umrechner.Umrechnen(new Menge(1m, "STK"), "KG", Platte).Wert.Wert);
        Assert.Equal(3.8125m, Umrechner.Umrechnen(new Menge(1m, "STK"), "M2", Platte).Wert.Wert);
        Assert.Equal(18.6m, Umrechner.Umrechnen(new Menge(1m, "M2"), "KG", Platte).Wert.Wert);
        Assert.Equal(141.825m, Umrechner.Umrechnen(new Menge(2m, "STK"), "KG", Platte).Wert.Wert);
        // Über feste Einheiten auf beiden Seiten: 3 812 500 cm² … 70 912,5 g.
        Assert.Equal(70912.5m, Umrechner.Umrechnen(new Menge(38125m, "CM2"), "G", Platte).Wert.Wert);
    }

    [Fact]
    public void Preise_der_Abnahme()
    {
        var kleinteil = new Preis(12.50m, 100m, "STK").Je(new Menge(250m, "STK"));
        var platte = new Preis(3.20m, 1m, "KG").Je(new Menge(2m, "STK"), Platte);
        var platteKg = new Preis(3.20m, 1m, "KG").Je(new Menge(141.825m, "KG"), Platte);

        Assert.Equal(31.25m, kleinteil.Wert);
        Assert.Equal(453.84m, platte.Wert);
        Assert.Equal(platte.Wert, platteKg.Wert);
        Assert.False(new Preis(1m, 0m, "KG").Je(new Menge(1m, "KG")).Ok);
        Assert.False(new Preis(1m, 1m, "M").Je(new Menge(1m, "KG"), Platte).Ok);
    }

    [Fact]
    public void Fehlende_Bruecke_liefert_Klartext_mit_Artikel_nie_null()
    {
        var e = Umrechner.Umrechnen(new Menge(1m, "M"), "KG", Platte, "30000001");

        Assert.False(e.Ok);
        Assert.Equal("Für Artikel 30000001 fehlt die Umrechnung m ↔ kg.", e.Fehler);
        Assert.Equal("Für diesen Artikel fehlt die Umrechnung l ↔ kg.", Umrechner.Umrechnen(new Menge(1m, "KG"), "L", Platte).Fehler);
        Assert.Contains("fehlt die Umrechnung PLATTE ↔ kg", Umrechner.Umrechnen(new Menge(1m, "PLATTE"), "KG", Platte).Fehler, StringComparison.Ordinal);
        Assert.False(Umrechner.Umrechnen(new Menge(1m, "KG"), "M", new Artikelumrechnung("XY", [])).Ok);
        Assert.False(Umrechner.Umrechnen(new Menge(1m, ""), "KG", Platte).Ok);
    }

    [Fact]
    public void Zaehleinheit_ueber_Bruecke_und_Basis_Stk()
    {
        // 1 Karton = 250 Stk, Basis Stk; 1 Stk = 0,004 kg (3 Stk = … über Bruch exakt).
        var u = new Artikelumrechnung("STK", [new("KARTON", 1m, 250m), new("KG", 1m, 250m)]);

        Assert.Equal(1000m, Umrechner.Umrechnen(new Menge(4m, "KARTON"), "STK", u).Wert.Wert);
        Assert.Equal(4m, Umrechner.Umrechnen(new Menge(4m, "KARTON"), "KG", u).Wert.Wert);
        Assert.Equal(1m, Umrechner.Umrechnen(new Menge(3m, "STK"), "KG", new("STK", [new("KG", 1m, 3m)])).Wert.Wert);
    }

    [Fact]
    public void Weg_nennt_die_Stationen_ueber_die_Basis()
    {
        var weg = Umrechner.Weg(new Menge(2m, "STK"), "CM2", Platte);

        Assert.True(weg.Ok, weg.Fehler);
        Assert.Equal(["STK", "KG", "M2", "CM2"], weg.Wert.Select(m => m.Einheit));
        Assert.Equal([2m, 141.825m, 7.625m, 76250m], weg.Wert.Select(m => m.Wert));
        Assert.Equal(["KG", "G"], Umrechner.Weg(new Menge(1m, "KG"), "G").Wert.Select(m => m.Einheit));
        Assert.Single(Umrechner.Weg(new Menge(1m, "KG"), "KG", Platte).Wert);
        Assert.False(Umrechner.Weg(new Menge(1m, "M"), "KG", Platte).Ok);
    }

    [Fact]
    public void Pflege_weist_Fehler_ab()
    {
        static IReadOnlyList<Umrechnungsfehler> P(Artikelumrechnung u) => Umrechner.Pruefe(u, k => k == "PLATTE");

        Assert.Empty(P(new("KG", [new("M", 1m, 9.8646m), new("STK", 1m, 59.188m), new("PLATTE", 1m, 70m)])));
        Assert.Contains(P(new("PLATTE", [])), f => f.Bruecke is null);
        Assert.Contains(P(new("KG", [new("M", 0m, 1m)])), f => f.Bruecke == 0 && f.Meldung.Contains("größer als 0", StringComparison.Ordinal));
        Assert.Contains(P(new("KG", [new("M", 1m, -2m)])), f => f.Bruecke == 0);
        Assert.Contains(P(new("KG", [new("M", 1m, 2m), new("MM", 1m, 0.002m)])), f => f.Bruecke == 1 && f.Meldung.Contains("schon", StringComparison.Ordinal));
        Assert.Contains(P(new("KG", [new("PLATTE", 1m, 2m), new("platte", 1m, 3m)])), f => f.Bruecke == 1);
        Assert.Contains(P(new("KG", [new("KARTON", 1m, 2m)])), f => f.Bruecke == 0 && f.Meldung.Contains("gibt es nicht", StringComparison.Ordinal));
        Assert.Contains(P(new("KG", [new("G", 1m, 2m)])), f => f.Bruecke == 0 && f.Meldung.Contains("dieselbe Dimension", StringComparison.Ordinal));
    }

    [Fact]
    public void Anzeige_rundet_kaufmaennisch_nach_Einheit()
    {
        Assert.Equal(9.865m, Einheiten.Runden(new Menge(9.8645m, "KG")));
        Assert.Equal(3m, Einheiten.Runden(new Menge(2.5m, "STK")));
        Assert.Equal(3.8125m, Einheiten.Runden(new Menge(3.81249m, "M2")));
        Assert.Equal(3m, Einheiten.Runden(new Menge(2.5m, "PLATTE")));
        Assert.Equal("m²", Einheiten.Anzeige("M2"));
        Assert.Equal("PLATTE", Einheiten.Anzeige("PLATTE"));
        Assert.True(Einheiten.IstFest("kg"));
        Assert.Null(Einheiten.Finde(null));
    }

    [Fact]
    public void Ueberlauf_wird_als_Fehler_gemeldet()
    {
        var e = Einheiten.Umrechnen(new Menge(decimal.MaxValue / 10m, "M3"), "MM3");

        Assert.False(e.Ok);
        Assert.Contains("zu groß", e.Fehler, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("STK", "1.25", "Nur ganze Zahlen.")]
    [InlineData("stk", "400", null)]
    [InlineData("PLATTE", "9.99", "Nur ganze Zahlen.")]
    [InlineData("M2", "3.8125", null)]
    [InlineData("M2", "3.81251", "Höchstens 4 Nachkommastellen.")]
    [InlineData("KG", "0.5", null)]
    public void Zaehlbares_gibt_es_nur_ganz(string einheit, string menge, string? erwartet) =>
        Assert.Equal(erwartet, Einheiten.Genauigkeit(new Menge(decimal.Parse(menge, System.Globalization.CultureInfo.InvariantCulture), einheit)));
}
