using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Tests;

/// <summary>Betriebsmittel (Kern-Datenmodell Paket B2): Frist mit Vorlauf, Einsetzbarkeit, formale Regeln und Nummernbestand.</summary>
public class BetriebsmittelregelnTests
{
    private static readonly DateOnly Heute = new(2026, 12, 21);

    [Theory]
    [InlineData(null, Fristzustand.Keine)]
    [InlineData(-1, Fristzustand.Ueberfaellig)]
    [InlineData(0, Fristzustand.BaldFaellig)]
    [InlineData(30, Fristzustand.BaldFaellig)]
    [InlineData(31, Fristzustand.InOrdnung)]
    public void Frist_mit_30_Tagen_Vorlauf(int? tage, Fristzustand erwartet) =>
        Assert.Equal(erwartet, Betriebsmittelregeln.Frist(tage is { } t ? Heute.AddDays(t) : null, Heute));

    [Theory]
    [InlineData(Betriebsmittelart.Pruefmittel, Betriebsmittelstatus.Verfuegbar, Fristzustand.Ueberfaellig, false)]
    [InlineData(Betriebsmittelart.Pruefmittel, Betriebsmittelstatus.Verfuegbar, Fristzustand.BaldFaellig, true)]
    [InlineData(Betriebsmittelart.Werkzeug, Betriebsmittelstatus.Verfuegbar, Fristzustand.Ueberfaellig, true)]
    [InlineData(Betriebsmittelart.Form, Betriebsmittelstatus.Wartung, Fristzustand.InOrdnung, false)]
    [InlineData(Betriebsmittelart.Vorrichtung, Betriebsmittelstatus.Gesperrt, Fristzustand.Keine, false)]
    [InlineData(Betriebsmittelart.Sonstiges, Betriebsmittelstatus.Ausgemustert, Fristzustand.Keine, false)]
    public void Einsetzbar_nur_verfuegbar_und_Pruefmittel_nicht_ueberfaellig(Betriebsmittelart art, Betriebsmittelstatus status, Fristzustand frist, bool erwartet) =>
        Assert.Equal(erwartet, Betriebsmittelregeln.Einsetzbar(art, status, frist));

    private static Betriebsmittelwerte Gut() =>
        new(null, "Matrize V12", "Werkzeug", "Verfuegbar", "Eigen", null, null, null, null, null, null, null, null);

    [Fact]
    public void Gueltige_Werte_ohne_Nummer_ziehen_aus_dem_Kreis()
    {
        Assert.Empty(Betriebsmittelregeln.Pruefe(Gut()));
        Assert.Empty(Betriebsmittelregeln.Pruefe(Gut() with { Eigentum = "Kunde", Kunde = "Demokunde 10001", StandmengeWert = 250_000m, StandmengeEinheit = "STK" }));
    }

    [Fact]
    public void Fehler_je_Feld()
    {
        var f = Betriebsmittelregeln.Pruefe(Gut() with
        {
            Nummer = new string('X', 21),
            Bezeichnung = " ",
            Art = "Hammer",
            Status = "Kaputt",
            Eigentum = "Kunde",
            StandmengeWert = 5m,
            StandmengeEinheit = "KG",
            AnschaffungswertEuro = -1m,
        });

        Assert.Equal(["anschaffungswertEuro", "art", "bezeichnung", "kunde", "nummer", "standmengeEinheit", "status"], f.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("Kundeneigentum", f["kunde"], StringComparison.Ordinal);
    }

    [Fact]
    public void Pressform_braucht_ihr_Format_andere_Arten_nicht()
    {
        var form = Gut() with { Art = "Pressform" };
        Assert.Equal(["formatBreiteMm", "formatLaengeMm"], Betriebsmittelregeln.Pruefe(form).Keys.Order(StringComparer.Ordinal));
        Assert.Empty(Betriebsmittelregeln.Pruefe(form with { FormatLaengeMm = 12_250, FormatBreiteMm = 2_080 }));
        Assert.Equal(["formatBreiteMm", "formatLaengeMm"], Betriebsmittelregeln.Pruefe(form with { FormatLaengeMm = 50_001, FormatBreiteMm = 99 }).Keys.Order(StringComparer.Ordinal));
        Assert.Empty(Betriebsmittelregeln.Pruefe(Gut() with { Art = "Form" }));
        // Besäumrand: leer = Vorgabe, 0 = nicht besäumen; es muss etwas übrig bleiben.
        var gross = form with { FormatLaengeMm = 6_140, FormatBreiteMm = 900 };
        Assert.All(new decimal?[] { null, 0m, 17.5m }, r => Assert.Empty(Betriebsmittelregeln.Pruefe(gross with { BesaeumrandMm = r })));
        Assert.All(new decimal?[] { -1m, 15.25m, 450m, 501m }, r => Assert.Equal(["besaeumrandMm"], Betriebsmittelregeln.Pruefe(gross with { BesaeumrandMm = r }).Keys));
    }

    [Fact]
    public void Standmenge_braucht_eine_Einheit_und_einen_positiven_Wert()
    {
        Assert.Contains("standmengeEinheit", Betriebsmittelregeln.Pruefe(Gut() with { StandmengeWert = 10m }).Keys);
        Assert.Contains("standmengeWert", Betriebsmittelregeln.Pruefe(Gut() with { StandmengeWert = 0m, StandmengeEinheit = "H" }).Keys);
        Assert.Empty(Betriebsmittelregeln.Pruefe(Gut() with { StandmengeWert = 120m, StandmengeEinheit = "H" }));
    }

    [Fact]
    public void Hoechste_Laufnummer_zaehlt_nur_das_Kreisformat()
    {
        Assert.Equal(0, Betriebsmittelregeln.HoechsteLaufnummer([]));
        Assert.Equal(12, Betriebsmittelregeln.HoechsteLaufnummer(["BM-00003", "BM-00012", "BM-ABC", "WZ-4711", "BM-0012A"]));
    }

    [Fact]
    public void Texte_fuer_die_Oberflaeche()
    {
        Assert.Equal("Prüfmittel", Betriebsmittelregeln.Text(Betriebsmittelart.Pruefmittel));
        Assert.Equal("Verfügbar", Betriebsmittelregeln.Text(Betriebsmittelstatus.Verfuegbar));
        Assert.Equal("Kundeneigentum", Betriebsmittelregeln.Text(Eigentum.Kunde));
    }
}
