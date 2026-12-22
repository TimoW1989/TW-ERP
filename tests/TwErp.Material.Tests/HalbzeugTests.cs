using TwErp.Kernel.Mengen;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Referenzbeispiele der Abnahme Paket A und Regeln von Werkstoff und Artikel, von Hand nachgerechnet.</summary>
public class HalbzeugTests
{
    private static decimal Um(Artikelumrechnung u, decimal wert, string von, string nach) => Umrechner.Umrechnen(new Menge(wert, von), nach, u).Wert.Wert;

    private static Artikelumrechnung Umrechnung(Halbzeugform form, Masse m, decimal dichte, string basis = "KG") =>
        new(basis, Halbzeuggeometrie.Bruecken(form, m, dichte, basis).Wert);

    [Fact]
    public void Platte_PE1000_3050x1250x20_eine_Platte_3_8125_m2_70_9125_kg_ein_m2_18_6_kg()
    {
        // kg/m² = 20 · 0,93 = 18,6; kg/Stk = 3050 · 1250 · 20 · 0,93 ÷ 10⁶ = 70,9125; m²/Stk = 70,9125 ÷ 18,6 = 3,8125.
        var u = Umrechnung(Halbzeugform.Platte, new(20m, Laenge: 3050m, Breite: 1250m), 0.93m);

        Assert.Equal(70.9125m, Um(u, 1m, "STK", "KG"));
        Assert.Equal(3.8125m, Um(u, 1m, "STK", "M2"));
        Assert.Equal(18.6m, Um(u, 1m, "M2", "KG"));
    }

    [Fact]
    public void Platte_mit_Basis_Stk_rechnet_gleich()
    {
        var u = Umrechnung(Halbzeugform.Platte, new(20m, Laenge: 3050m, Breite: 1250m), 0.93m, "STK");

        Assert.Equal(70.9125m, Um(u, 1m, "STK", "KG"));
        Assert.Equal(3.8125m, Um(u, 1m, "STK", "M2"));
        Assert.Equal(18.6m, Um(u, 1m, "M2", "KG"));
        Assert.False(Halbzeuggeometrie.Bruecken(Halbzeugform.Platte, new(20m), 0.93m, "STK").Ok);
    }

    [Fact]
    public void Rundstahl_40_C45_9_8646_kg_je_m_und_6_m_Stange_59_188_kg()
    {
        // A = π/4 · 40² = 1 256,637 mm²; kg/m = 1 256,637 · 7,85 ÷ 1 000 = 9,86460…; 6 m → 59,18760… kg.
        var u = Umrechnung(Halbzeugform.StangeRund, new(40m, Laenge: 6000m), 7.85m);

        Assert.Equal(9.8646m, Math.Round(Um(u, 1m, "M", "KG"), 4));
        Assert.Equal(59.188m, Math.Round(Um(u, 6m, "M", "KG"), 3));
        Assert.Equal(59.188m, Math.Round(Um(u, 1m, "STK", "KG"), 3));
        Assert.Equal(6m, Math.Round(Um(u, 1m, "STK", "M"), 9));
    }

    [Fact]
    public void Preis_3_20_je_kg_fuer_2_Platten_453_84()
    {
        var u = Umrechnung(Halbzeugform.Platte, new(20m, Laenge: 3050m, Breite: 1250m), 0.93m);

        Assert.Equal(453.84m, new Preis(3.20m, 1m, "KG").Je(new Menge(2m, "STK"), u).Wert);
        Assert.Equal(453.84m, new Preis(3.20m, 1m, "KG").Je(new Menge(141.825m, "KG"), u).Wert);
    }

    [Fact]
    public void Querschnitte_der_Formen()
    {
        Assert.Equal(1000m, Halbzeuggeometrie.Querschnitt(Halbzeugform.StangeSechskant, new(10m))!.Value / Halbzeuggeometrie.HalbeWurzelDrei * 10m);
        Assert.Equal(400m, Halbzeuggeometrie.Querschnitt(Halbzeugform.StangeVierkant, new(20m)));
        Assert.Equal(200m, Halbzeuggeometrie.Querschnitt(Halbzeugform.StangeVierkant, new(20m, 10m)));
        Assert.Equal(500m, Halbzeuggeometrie.Querschnitt(Halbzeugform.Flach, new(50m, 10m)));
        Assert.Equal(Halbzeuggeometrie.Pi * 55m * 5m, Halbzeuggeometrie.Querschnitt(Halbzeugform.Rohr, new(60m, 5m)));
        // Rechteckrohr 40 × 20 × 2: 2 · 2 · (40 + 20 − 4) = 224 mm².
        Assert.Equal(224m, Halbzeuggeometrie.Querschnitt(Halbzeugform.RohrRechteck, new(40m, 20m, 2m)));
        Assert.Null(Halbzeuggeometrie.Querschnitt(Halbzeugform.Platte, new(20m)));
        Assert.Null(Halbzeuggeometrie.Querschnitt(Halbzeugform.Flach, new(20m)));
    }

    [Fact]
    public void Blech_3mm_Tafel_3000x1500_S235_105_975_kg()
    {
        // kg/m² = 3 · 7,85 = 23,55; Tafel 4,5 m² · 23,55 = 105,975 kg.
        var u = Umrechnung(Halbzeugform.Blech, new(3m, Laenge: 3000m, Breite: 1500m), 7.85m);

        Assert.Equal(23.55m, Um(u, 1m, "M2", "KG"));
        Assert.Equal(105.975m, Um(u, 1m, "STK", "KG"));
        Assert.Equal(4.5m, Um(u, 1m, "STK", "M2"));
    }

    [Fact]
    public void Formen_ohne_Geometrie_liefern_keine_Bruecken()
    {
        Assert.Empty(Halbzeuggeometrie.Bruecken(Halbzeugform.Teil, new(), 7.85m, "STK").Wert);
        Assert.Empty(Halbzeuggeometrie.Bruecken(Halbzeugform.Granulat, new(), 0.93m, "KG").Wert);
        Assert.Empty(Halbzeuggeometrie.Bruecken(Halbzeugform.StangeRund, new(40m), 0m, "KG").Wert);
        Assert.False(Halbzeuggeometrie.Bruecken(Halbzeugform.StangeRund, new(40m), 7.85m, "XY").Ok);
    }

    [Fact]
    public void Masspruefung_mit_deutschen_Meldungen()
    {
        Assert.Equal("Durchmesser Ø fehlt (mm).", Halbzeuggeometrie.Pruefe(Halbzeugform.StangeRund, new())["mass1"]);
        Assert.Contains("größer als 0", Halbzeuggeometrie.Pruefe(Halbzeugform.Flach, new(50m, -1m))["mass2"], StringComparison.Ordinal);
        Assert.Contains("halben Außendurchmesser", Halbzeuggeometrie.Pruefe(Halbzeugform.Rohr, new(40m, 21m))["mass2"], StringComparison.Ordinal);
        Assert.Empty(Halbzeuggeometrie.Pruefe(Halbzeugform.Rohr, new(40m, 20m)));
        Assert.Contains("Wanddicke", Halbzeuggeometrie.Pruefe(Halbzeugform.RohrRechteck, new(40m, 20m, 11m))["mass3"], StringComparison.Ordinal);
        Assert.Contains("Länge und Breite", Halbzeuggeometrie.Pruefe(Halbzeugform.Platte, new(20m, Laenge: 1000m))["breite"], StringComparison.Ordinal);
        Assert.Contains("Länge und Breite", Halbzeuggeometrie.Pruefe(Halbzeugform.Blech, new(2m, Breite: 1000m))["laenge"], StringComparison.Ordinal);
        Assert.Equal(new Masse(20m, Laenge: 1000m, Breite: 500m), Halbzeuggeometrie.Normieren(Halbzeugform.Platte, new(20m, 5m, 6m, 1000m, 500m)));
    }

    [Fact]
    public void Rechenweg_ist_nachvollziehbar()
    {
        var bezug = Halbzeuggeometrie.Bezugsmassen(Halbzeugform.StangeRund, new(40m, Laenge: 6000m), 7.85m);

        Assert.Equal("A = π/4 · 40² = 1.256,637 mm²; kg/m = 1.256,637 · 7,85 ÷ 1 000 = 9,8646 kg/m", bezug.Single(b => b.Einheit == "M").Rechenweg);
        Assert.Equal("Stange 6.000 mm: 9,8646 kg/m · 6 m = 59,188 kg/Stk", bezug.Single(b => b.Einheit == "STK").Rechenweg);
        var platte = Halbzeuggeometrie.Bezugsmassen(Halbzeugform.Platte, new(20m, Laenge: 3050m, Breite: 1250m), 0.93m);
        Assert.Equal("kg/m² = 20 mm · 0,93 = 18,6 kg/m²", platte.Single(b => b.Einheit == "M2").Rechenweg);
        Assert.Equal("Platte 3.050 × 1.250 mm = 3,8125 m²; kg/Stk = 3.050 · 1.250 · 20 · 0,93 ÷ 10⁶ = 70,9125 kg", platte.Single(b => b.Einheit == "STK").Rechenweg);
    }

    private static Artikelwerte Werte(Halbzeugform form, Masse m, decimal? werkstoffDichte, string basis = "KG", string lager = "M", IReadOnlyList<Bruecke>? manuell = null, decimal? dichte = null) =>
        new("4711", "Testartikel", Artikelart.Halbzeug, form, m, dichte, werkstoffDichte, basis, lager, null, null, manuell ?? []);

    [Fact]
    public void Artikel_braucht_Dichte_fuer_Geometrie_und_erreichbare_Vorschlagseinheiten()
    {
        var (fehler, _) = Artikelregeln.Pruefe(Werte(Halbzeugform.StangeRund, new(40m), null), _ => false);
        Assert.Contains("Dichte fehlt", fehler["dichteGcm3"], StringComparison.Ordinal);

        var (ok, ergebnis) = Artikelregeln.Pruefe(Werte(Halbzeugform.StangeRund, new(40m), 7.85m), _ => false);
        Assert.Empty(ok);
        Assert.Equal(7.85m, ergebnis!.DichteGcm3);

        var (m2, _) = Artikelregeln.Pruefe(Werte(Halbzeugform.StangeRund, new(40m), 7.85m, lager: "M2"), _ => false);
        Assert.Contains("nicht erreichbar", m2["lagereinheit"], StringComparison.Ordinal);

        var (unbekannt, _) = Artikelregeln.Pruefe(Werte(Halbzeugform.StangeRund, new(40m), 7.85m, lager: "PLATTE"), _ => false);
        Assert.Contains("gibt es nicht", unbekannt["lagereinheit"], StringComparison.Ordinal);

        var (basis, _) = Artikelregeln.Pruefe(Werte(Halbzeugform.Teil, new(), null, basis: "PLATTE"), _ => true);
        Assert.Contains("feste Einheit", basis["basiseinheit"], StringComparison.Ordinal);

        var (leer, _) = Artikelregeln.Pruefe(new Artikelwerte(null, " ", null, null, new(), null, null, null, null, null, null, []), _ => false);
        Assert.Equal(["art", "bezeichnung", "form"], leer.Keys.Order()); // die Nummer vergibt das System
    }

    [Fact]
    public void Eigene_Dichte_uebersteuert_den_Werkstoff_und_manuelle_Bruecke_die_berechnete()
    {
        var (_, eigene) = Artikelregeln.Pruefe(Werte(Halbzeugform.Platte, new(10m), 0.95m, lager: "M2", dichte: 1.0m), _ => false);
        Assert.Equal(10m, Um(eigene!.Umrechnung, 1m, "M2", "KG"));

        var (fehler, ergebnis) = Artikelregeln.Pruefe(Werte(Halbzeugform.Platte, new(10m), 0.95m, lager: "M2", manuell: [new("m2", 1m, 12m)]), _ => false);
        Assert.Empty(fehler);
        Assert.Empty(ergebnis!.Berechnet);
        Assert.Equal(12m, Um(ergebnis.Umrechnung, 1m, "M2", "KG"));

        var (doppelt, _) = Artikelregeln.Pruefe(Werte(Halbzeugform.Teil, new(), null, basis: "STK", lager: "STK", manuell: [new("KG", 1m, 2m), new("G", 1m, 2m)]), _ => false);
        Assert.Contains("schon eine Umrechnung", doppelt["einheiten[1]"], StringComparison.Ordinal);
    }

    [Fact]
    public void Chargenpflicht_Vorschlag_Rohstoff_Eigenhalbzeug_Kunststoff_ja_Metall_nein()
    {
        Assert.True(Artikelregeln.ChargenpflichtStandard(Artikelart.Halbzeug, Werkstoffart.Kunststoff));
        Assert.True(Artikelregeln.ChargenpflichtStandard(Artikelart.Rohstoff, null));
        Assert.True(Artikelregeln.ChargenpflichtStandard(Artikelart.Eigenhalbzeug, null));
        Assert.False(Artikelregeln.ChargenpflichtStandard(Artikelart.Hilfsstoff, Werkstoffart.Kunststoff));
        Assert.False(Artikelregeln.ChargenpflichtStandard(Artikelart.Dienstleistung, null));
        Assert.False(Artikelregeln.ChargenpflichtStandard(Artikelart.Halbzeug, Werkstoffart.Stahl));
        Assert.False(Artikelregeln.ChargenpflichtStandard(Artikelart.Fertigteil, null));
    }

    [Fact]
    public void Werkstoffregeln_pruefen_Pflicht_Dichte_und_Gruppe()
    {
        var ok = Werkstoffregeln.Pruefe(new Werkstoffwerte("1.0038", "S235JR", null, Werkstoffart.Stahl, 7.85m, "P1", null, null));
        var fehler = Werkstoffregeln.Pruefe(new Werkstoffwerte("", null, new string('x', 41), null, 0m, "P9", null, null));

        Assert.Empty(ok);
        Assert.Equal(["art", "bezeichnung", "dichteGcm3", "kurzname", "nummer", "zerspanungsgruppe"], fehler.Keys.Order());
        Assert.Contains("P9", fehler["zerspanungsgruppe"], StringComparison.Ordinal);
        Assert.Contains("fehlt", Werkstoffregeln.Pruefe(new Werkstoffwerte("x", "y", null, Werkstoffart.Guss, null, null, null, null))["dichteGcm3"], StringComparison.Ordinal);
    }
}
