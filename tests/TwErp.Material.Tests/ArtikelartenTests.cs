using TwErp.Kernel.Mengen;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Neun Artikelarten, Vorlagen und die Feldtabelle 3.2 des Konzepts Artikelanlage.</summary>
public class ArtikelartenTests
{
    [Fact]
    public void Neun_Arten_mit_Ziffer_1_bis_9_und_acht_stelligem_Bereich()
    {
        Assert.Equal(Enumerable.Range(1, 9), Artikelarten.Alle.Select(a => a.Ziffer));
        Assert.Equal(Enum.GetValues<Artikelart>().Order(), Artikelarten.Alle.Select(a => a.Art).Order());
        Assert.All(Artikelarten.Alle, a => Assert.Equal((a.Ziffer * 10_000_000L + 1, a.Ziffer * 10_000_000L + 9_999_999, 9_999_999L), (a.Von, a.Bis, a.Bis - a.Von + 1)));
        Assert.Equal(("material.artikel.eigenhalbzeug", 30_000_001L, 39_999_999L),
            (Artikelarten.Kreis(Artikelart.Eigenhalbzeug), Artikelarten.Info(Artikelart.Eigenhalbzeug).Von, Artikelarten.Info(Artikelart.Eigenhalbzeug).Bis));
        Assert.Equal([Artikelart.Dienstleistung], Enum.GetValues<Artikelart>().Where(a => !Artikelarten.Lagergefuehrt(a)));
    }

    [Fact]
    public void Jede_Art_hat_Vorlagen_jede_Vorlage_alle_Feldregeln_und_passende_Einheiten()
    {
        Assert.All(Enum.GetValues<Artikelart>(), a => Assert.NotEmpty(Artikelvorlagen.FuerArt(a)));
        Assert.Equal(Artikelvorlagen.Alle.Count, Artikelvorlagen.Alle.Select(v => v.Kennung).Distinct().Count());
        Assert.All(Artikelvorlagen.Alle, v =>
        {
            Assert.Equal(Artikelvorlagen.Feldnamen.Order(StringComparer.Ordinal), v.Felder.Keys.Order(StringComparer.Ordinal));
            Assert.NotEmpty(v.Formen);
            Assert.True(Einheiten.IstFest(v.Basiseinheit) && Einheiten.IstFest(v.Lagereinheit) && v.Kennung.Length <= 20, v.Kennung);
        });
    }

    /// <summary>Tabelle 3.2 von Hand abgeschrieben: P Pflicht, K Kann, V vorbelegt, F fest, – entfällt.</summary>
    [Theory]
    [InlineData("granulat", "werkstoff:P sorte:P rezyklat:V form:V laenge:– dichteGcm3:K ausgangsartikel:– zeichnungsnummer:– kundenSachnummer:– stueckgewichtKg:– chargenpflichtig:V")]
    [InlineData("pulverlack", "werkstoff:K form:V zeichnungsnummer:– einkaufseinheit:K")]
    [InlineData("stange", "werkstoff:P sorte:K form:P laenge:K breite:– oberflaeche:– zeichnungsnummer:– stueckgewichtKg:–")]
    [InlineData("blech", "werkstoff:P form:P laenge:P breite:P oberflaeche:–")]
    [InlineData("platte-zukauf", "werkstoff:P laenge:P breite:P oberflaeche:V")]
    [InlineData("pressplatte", "werkstoff:P sorte:P farbe:P form:V laenge:P breite:P oberflaeche:V zeichnungsnummer:– kundenSachnummer:–")]
    [InlineData("extrusionsprofil", "werkstoff:P laenge:P breite:– oberflaeche:– zeichnungsnummer:K")]
    [InlineData("zuschnitt", "werkstoff:F sorte:F farbe:F rezyklat:F form:F laenge:P breite:P dichteGcm3:F ausgangsartikel:P endstaerke:K oberflaeche:F zeichnungsnummer:– kundenSachnummer:K chargenpflichtig:V")]
    [InlineData("drehteil", "werkstoff:P sorte:K form:– dichteGcm3:– zeichnungsnummer:P kunde:K kundenSachnummer:K stueckgewichtKg:K")]
    [InlineData("fertigteil-sonstig", "werkstoff:P zeichnungsnummer:K")]
    [InlineData("montagebaugruppe", "werkstoff:K sorte:– rezyklat:– zeichnungsnummer:P stueckgewichtKg:K")]
    [InlineData("handelsware", "werkstoff:K sorte:K rezyklat:– zeichnungsnummer:– kundenSachnummer:– stueckgewichtKg:K")]
    [InlineData("betriebsstoff", "werkstoff:K sorte:– farbe:– form:– stueckgewichtKg:– chargenpflichtig:K")]
    [InlineData("fremdleistung", "werkstoff:– sorte:– rezyklat:– form:– stueckgewichtKg:– einkaufseinheit:– chargenpflichtig:–")]
    public void Feldregeln_wie_im_Konzept(string kennung, string regeln)
    {
        var vorlage = Artikelvorlagen.Finde(kennung)!;
        foreach (var teil in regeln.Split(' '))
        {
            var (feld, kuerzel) = (teil.Split(':')[0], teil.Split(':')[1]);
            var erwartet = kuerzel switch { "P" => Feldregel.Pflicht, "K" => Feldregel.Kann, "V" => Feldregel.Vorbelegt, "F" => Feldregel.Fest, _ => Feldregel.Entfaellt };
            Assert.True(vorlage.Regel(feld) == erwartet, $"{kennung}.{feld}: {vorlage.Regel(feld)} statt {erwartet}");
        }
    }

    private static Vorlagenwerte Leer(Halbzeugform? form = null) =>
        new(form, new Masse(), false, false, null, null, false, null, null, null, null, null, null, null, null, null, false, null);

    private static Vorlagenwerte Voll() => new(null, new Masse(1m, 1m, 1m, 1m, 1m), true, false, "S", "F", true, "30000001", 1m, Oberflaeche.Gehobelt, "Z", "K", "S", 1m, Rezyklatart.Rezyklat, true, true, "KG");

    /// <summary>Jede Zelle der Tabelle: Pflicht meldet das leere Feld, Entfällt das gefüllte, alle übrigen melden nichts.</summary>
    [Fact]
    public void Pruefung_folgt_jeder_Zelle_der_Tabelle()
    {
        // Felder, die Artikelregeln oder der Aufrufer prüfen (Form über die Maße, Sorte und Farbe nur bei Kunststoff).
        string[] eigene = ["form", "sorte", "farbe"];
        foreach (var v in Artikelvorlagen.Alle)
        {
            var leer = Artikelvorlagen.Pruefe(v, Leer());
            var voll = Artikelvorlagen.Pruefe(v, Voll());
            foreach (var (feld, regel) in v.Felder.Where(f => !eigene.Contains(f.Key)))
            {
                Assert.True(leer.ContainsKey(feld) == (regel == Feldregel.Pflicht), $"{v.Kennung}.{feld} leer: {regel}");
                Assert.True(voll.ContainsKey(feld) == (regel == Feldregel.Entfaellt) || (v.Kennung == "mahlgut" && feld == "rezyklat"), $"{v.Kennung}.{feld} gefüllt: {regel}");
            }
        }
    }

    [Fact]
    public void Kunststoff_braucht_Sorte_und_Farbe_nur_bei_Rohstoff_und_Eigenhalbzeug()
    {
        var kunststoff = Leer(Halbzeugform.Platte) with { HatWerkstoff = true, Kunststoff = true, Masse = new(20m, null, null, 2000m, 1000m) };
        Assert.Equal(["farbe", "sorte"], Artikelvorlagen.Pruefe(Artikelvorlagen.Finde("pressplatte")!, kunststoff).Keys.Order());
        Assert.Empty(Artikelvorlagen.Pruefe(Artikelvorlagen.Finde("platte-zukauf")!, kunststoff));
        Assert.Contains("Form", Artikelvorlagen.Pruefe(Artikelvorlagen.Finde("stange")!, kunststoff)["form"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("pressplatte", true, "REIN", Rezyklatart.Neuware)]
    [InlineData("pressplatte", true, "Schwarz", Rezyklatart.Rezyklat)]
    [InlineData("pressplatte", true, "Confetti-Bunt", Rezyklatart.Rezyklat)]
    [InlineData("pressplatte", true, null, Rezyklatart.Neuware)]
    [InlineData("stange", false, "gezogen", Rezyklatart.Neuware)]
    [InlineData("mahlgut", true, "REIN", Rezyklatart.Mahlgut)]
    public void Rezyklat_folgt_aus_Vorlage_und_Sorte(string vorlage, bool kunststoff, string? sorte, Rezyklatart erwartet) =>
        Assert.Equal(erwartet, Artikelvorlagen.Rezyklatvorschlag(Artikelvorlagen.Finde(vorlage), kunststoff, sorte));

    private static Artikelwerte Werte(Halbzeugform form, Masse masse, string basis, decimal? dichte = null, decimal? endstaerke = null, decimal? gewicht = null, IReadOnlyList<Bruecke>? manuell = null) =>
        new(null, "Test", Artikelart.Fertigteil, form, masse, null, dichte, basis, basis, null, null, manuell ?? [], Endstaerke: endstaerke, StueckgewichtKg: gewicht);

    [Fact]
    public void Endstaerke_bestimmt_das_Gewicht_und_liegt_nie_ueber_der_Plattendicke()
    {
        // Aus der 25-mm-Platte auf 23 mm gehobelt: 500 × 300 × 23 × 0,93 ÷ 10⁶ = 3,2085 kg (nicht 3,4875 kg).
        var (fehler, e) = Artikelregeln.Pruefe(Werte(Halbzeugform.Platte, new(25m, null, null, 500m, 300m), "STK", 0.93m, endstaerke: 23m), _ => false);
        Assert.Empty(fehler);
        Assert.Equal(3.2085m, Umrechner.Umrechnen(new Menge(1m, "STK"), "KG", e!.Umrechnung).Wert.Wert);
        var (gleich, ohne) = Artikelregeln.Pruefe(Werte(Halbzeugform.Platte, new(25m, null, null, 500m, 300m), "STK", 0.93m, endstaerke: 25m), _ => false);
        Assert.Empty(gleich);
        Assert.Equal(3.4875m, Umrechner.Umrechnen(new Menge(1m, "STK"), "KG", ohne!.Umrechnung).Wert.Wert);
        Assert.True(Artikelregeln.Pruefe(Werte(Halbzeugform.Platte, new(25m), "KG", 0.93m, endstaerke: 26m), _ => false).Fehler.ContainsKey("endstaerke"));
        Assert.True(Artikelregeln.Pruefe(Werte(Halbzeugform.Platte, new(25m), "KG", 0.93m, endstaerke: 0m), _ => false).Fehler.ContainsKey("endstaerke"));
    }

    [Fact]
    public void Stueckgewicht_ergibt_die_Bruecke_und_steht_nicht_doppelt()
    {
        var (fehler, e) = Artikelregeln.Pruefe(Werte(Halbzeugform.Teil, new(), "STK", gewicht: 1.05m), _ => false);
        Assert.Empty(fehler);
        Assert.Equal(10.5m, Umrechner.Umrechnen(new Menge(10m, "STK"), "KG", e!.Umrechnung).Wert.Wert);
        Assert.Equal(20m, Umrechner.Umrechnen(new Menge(21m, "KG"), "STK", Artikelregeln.Pruefe(Werte(Halbzeugform.Teil, new(), "KG", gewicht: 1.05m), _ => false).Ergebnis!.Umrechnung).Wert.Wert);
        Assert.Contains("nur eines", Artikelregeln.Pruefe(Werte(Halbzeugform.Teil, new(), "STK", gewicht: 1m, manuell: [new("KG", 2m, 1m)]), _ => false).Fehler["stueckgewichtKg"], StringComparison.Ordinal);
        Assert.True(Artikelregeln.Pruefe(Werte(Halbzeugform.Teil, new(), "M", gewicht: 1m), _ => false).Fehler.ContainsKey("stueckgewichtKg"));
        Assert.True(Artikelregeln.Pruefe(Werte(Halbzeugform.Teil, new(), "STK", gewicht: 0m), _ => false).Fehler.ContainsKey("stueckgewichtKg"));
    }

    [Theory]
    [InlineData(Halbzeugform.Platte, false, Chargenstufe.Zuschnitt, true, null, null, null, "laengeMm")]
    [InlineData(Halbzeugform.Platte, false, Chargenstufe.Reststueck, true, 500, null, null, "breiteMm")]
    [InlineData(Halbzeugform.Platte, false, Chargenstufe.Zuschnitt, true, 500, 300, 18, null)]
    [InlineData(Halbzeugform.Platte, false, Chargenstufe.Zuschnitt, true, 500, 300, 21, "dickeMm")]
    [InlineData(Halbzeugform.Platte, false, Chargenstufe.Pressung, true, 500, 300, 23, null)]
    [InlineData(Halbzeugform.Platte, false, Chargenstufe.Platte, true, null, null, null, null)]
    [InlineData(Halbzeugform.Platte, false, Chargenstufe.Zuschnitt, false, null, null, null, null)]
    [InlineData(Halbzeugform.Platte, true, Chargenstufe.Zuschnitt, true, null, null, null, null)]
    [InlineData(Halbzeugform.StangeRund, false, Chargenstufe.Reststueck, true, 800, null, null, null)]
    [InlineData(Halbzeugform.StangeRund, false, Chargenstufe.Reststueck, true, 800, 40, null, "breiteMm")]
    public void Chargenmasse_nur_wo_sie_hingehoeren(Halbzeugform form, bool standardzuschnitt, Chargenstufe stufe, bool stueck, int? l, int? b, int? d, string? feld) =>
        Assert.Equal(feld is null ? [] : [feld], Chargenregeln.Masspruefung(form, standardzuschnitt, stufe, stueck, l, b, d, 20m).Keys);
}
