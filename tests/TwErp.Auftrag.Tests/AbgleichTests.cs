using FsCheck.Xunit;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Mengen;

namespace TwErp.Auftrag.Tests;

/// <summary>Abgleich, Artikelvergleich und Klärung ohne Datenbank; Beispiele 1 bis 3 aus Abschnitt 14 des Konzepts von Hand.</summary>
public sealed class AbgleichTests
{
    private static readonly Teilangaben Halteplatte = new("DEMO-1002", "A", "EN AW-6082 T6", "100001");

    /// <summary>300 × 15,50 = 4.650,00 €; die Bestellung nennt 15,00: 300 × 15,00 = 4.500,00, also −150,00 € und (15,00 − 15,50) ÷ 15,50 = −3,2258 %. Bei 14,50 sind es −300,00 € und −6,4516 %.</summary>
    [Theory]
    [InlineData(15.00, -150.00, -3.23)]
    [InlineData(14.50, -300.00, -6.45)]
    [InlineData(16.00, 150.00, 3.23)]
    public void Differenz_zum_Angebotspreis(decimal laut, decimal betrag, decimal prozent)
    {
        Assert.Equal(4650.00m, Geldrundung.Positionswert(15.50m, 300m, 1));
        Assert.Equal((betrag, prozent), (Abgleichregel.Differenz(laut, 1, 15.50m, 1, 300m), Abgleichregel.Prozent(laut, 1, 15.50m, 1)));
    }

    /// <summary>1.500,00 je 100 sind 15,00 je Stück.</summary>
    [Fact]
    public void Verschiedene_Preiseinheiten_werden_umgerechnet() =>
        Assert.Equal((-150.00m, -3.23m), (Abgleichregel.Differenz(1500m, 100, 15.50m, 1, 300m), Abgleichregel.Prozent(1500m, 100, 15.50m, 1)));

    [Property]
    public bool Gleicher_Preis_hat_keine_Differenz(FsCheck.PositiveInt cent, FsCheck.PositiveInt menge) =>
        Abgleichregel.Differenz(cent.Get / 100m, 10, cent.Get / 100m, 10, menge.Get) == 0m && Abgleichregel.Prozent(cent.Get / 100m, 10, cent.Get / 100m, 10) == 0m;

    [Theory]
    [InlineData(Abweichungsmerkmal.Werkstoff)]
    [InlineData(Abweichungsmerkmal.Oberflaeche)]
    [InlineData(Abweichungsmerkmal.Zeichnung)]
    public void Ein_anderes_Teil_laesst_sich_nicht_uebernehmen(Abweichungsmerkmal merkmal)
    {
        Assert.False(Abgleichregel.Erlaubt(merkmal, Abweichungsentscheidung.Uebernommen));
        Assert.True(Abgleichregel.Erlaubt(merkmal, Abweichungsentscheidung.UnserWertBleibt));
    }

    [Fact]
    public void Einstellbare_Grenzen_gelten_und_in_fremder_Waehrung_zaehlt_kein_Eurobetrag()
    {
        Preisfall[] p = [new(10, 15.00m, 1, 4500m, 15.50m)];
        Assert.Empty(Freigaberegel.Gruende(p, Freigabegrenzen.AbWerk, false));
        Assert.Single(Freigaberegel.Gruende(p, new(3m, 500m), false));
        Preisfall[] ohne = [new(10, 900m, 1, 900m, null)];
        Assert.Empty(Freigaberegel.Gruende(ohne, new(5m, 1000m), false));
        Assert.Single(Freigaberegel.Gruende(ohne, new(5m, 1000m), false, "DKK"));
    }

    // ---- Artikel ----

    /// <summary>Der Fund der Testrunde: Halteplatte aus Aluminium, zugeordnet eine Achse aus C45.</summary>
    [Fact]
    public void Achse_ist_keine_Halteplatte()
    {
        var u = Artikelvergleich.Unterschiede(Halteplatte, new("Z-2041-12", ["A"], ["1.0503", "C45"], "100001"));
        Assert.Equal([(Abweichungsmerkmal.Zeichnung, "DEMO-1002", "Z-2041-12"), (Abweichungsmerkmal.Werkstoff, "EN AW-6082 T6", "1.0503")], u.Select(x => (x.Merkmal, x.Bestellt, x.Artikel)));
    }

    [Theory]
    [InlineData("demo 1002", "en aw 6082-T6", 0)] // andere Schreibweise
    [InlineData("DEMO-1002", "EN AW-6082", 1)] // Zustand T6 steht nirgends am Artikel
    [InlineData("DEMO-1002", "S235JR", 1)]
    [InlineData(null, "EN AW-6082 T6", 1)] // Artikel ohne Zeichnung
    [InlineData("DEMO-1002", null, 0)] // Artikel nennt keinen Werkstoff
    public void Verglichen_wird_ohne_Schreibweise(string? zeichnung, string? werkstoff, int unterschiede) =>
        Assert.Equal(unterschiede, Artikelvergleich.Unterschiede(Halteplatte, new(zeichnung, [], werkstoff is null ? [] : [werkstoff], null)).Count);

    /// <summary>Kurze Bezeichnungen stecken in längeren: PA6 in PA66, PE1000 in PE1000R. Im Zweifel ist es ein anderer Werkstoff.</summary>
    [Theory]
    [InlineData("PA6", "PA 6 (Polyamid 6)", true)]
    [InlineData("Polyamid 6", "PA 6 (Polyamid 6)", true)]
    [InlineData("PA66", "PA 6 (Polyamid 6)", false)]
    [InlineData("PA6", "PA66", false)]
    [InlineData("PA6 GF30", "PA6", false)]
    [InlineData("PE1000R", "PE-UHMW (PE 1000)", false)]
    [InlineData("PE 1000 Regenerat", "PE-UHMW (PE 1000)", false)]
    [InlineData("PE 1000 Neuware", "PE-UHMW (PE 1000)", true)]
    [InlineData("PE500", "PE 1000", false)]
    [InlineData("1.0503 C45", "C45 (1.0503)", true)]
    [InlineData("C45E", "C45 (1.0503)", false)]
    [InlineData("1.4301", "1.4301", true)]
    [InlineData("1.430", "1.4301", false)]
    public void Werkstoff_wird_genau_verglichen(string bestellt, string artikel, bool gleich) =>
        Assert.Equal(gleich, Artikelvergleich.GleicherWerkstoff(bestellt, new(null, [], [artikel], null)));

    [Fact]
    public void Regenerat_ist_nicht_Neuware_und_der_Zustand_muss_irgendwo_stehen()
    {
        Artikelangaben regenerat = new(null, [], ["PE 1000"], null) { Regenerat = true, Zusaetze = ["SCHWARZ"] }, alu = new(null, [], ["EN AW-6082"], null);
        Assert.False(Artikelvergleich.GleicherWerkstoff("PE1000", regenerat));
        Assert.True(Artikelvergleich.GleicherWerkstoff("PE1000 schwarz (Regenerat)", regenerat));
        Assert.Equal("PE 1000, Regenerat", Assert.Single(Artikelvergleich.Unterschiede(new(null, null, "PE1000", "1"), regenerat)).Artikel);
        Assert.False(Artikelvergleich.GleicherWerkstoff("EN AW-6082 T6", alu));
        Assert.True(Artikelvergleich.GleicherWerkstoff("EN AW-6082 T6", alu with { LautZeichnung = "EN AW-6082 T6" }));
        Assert.True(Artikelvergleich.GleicherWerkstoff("EN AW-6082 T6", alu with { Zustand = "T6" }));
        Assert.False(Artikelvergleich.GleicherWerkstoff("EN AW-6082 T6", alu with { Zustand = "T4", LautZeichnung = "EN AW-6082 T6" }));
        Assert.True(Artikelvergleich.GleicherWerkstoff("PE 1000 Regenerat", new(null, [], [], null) { LautZeichnung = "PE1000 Regenerat" }));
    }

    [Property]
    public bool Jeder_Zusatz_macht_einen_anderen_Werkstoff(FsCheck.PositiveInt zahl) =>
        !Artikelvergleich.GleicherWerkstoff($"PA6{zahl.Get}", new(null, [], ["PA6"], null)) && !Artikelvergleich.GleicherWerkstoff("PA6", new(null, [], [$"PA6{zahl.Get}"], null));

    [Fact]
    public void Ohne_Angabe_am_Teil_gibt_es_nichts_zu_vergleichen() => Assert.Empty(Artikelvergleich.Unterschiede(new(null, null, null, "100001"), new("Z-1", ["A"], ["C45"], null)));

    [Fact]
    public void Zeichnung_zaehlt_vor_Index_Werkstoff_und_Kunde()
    {
        Artikelangaben nurZeichnung = new("DEMO-1002", ["B"], ["C45"], "100002"), ohneZeichnung = new("X", ["A"], ["EN AW-6082"], "100001"), alles = new("DEMO-1002", ["a"], ["EN AW-6082"], "100001");
        Assert.True(Artikelvergleich.Rang(Halteplatte, alles) > Artikelvergleich.Rang(Halteplatte, nurZeichnung));
        Assert.True(Artikelvergleich.Rang(Halteplatte, nurZeichnung) > Artikelvergleich.Rang(Halteplatte, ohneZeichnung));
    }

    // ---- Klärung ----

    [Theory]
    [InlineData(true, true, true, Wartestelle.Arbeitsvorbereitung)]
    [InlineData(false, true, true, Wartestelle.Vertrieb)]
    [InlineData(false, false, true, Wartestelle.Freigabe)]
    [InlineData(false, false, false, Wartestelle.Vertrieb)]
    public void Wo_der_Auftrag_liegt(bool av, bool frage, bool freigabe, Wartestelle erwartet) => Assert.Equal(erwartet, Klaerungsregel.Wartet(av, frage, freigabe));
}
