using System.Globalization;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Tests;

/// <summary>Eingefügte Zeilen und Händlertabellen: Spalten erkennen, Zahlen lesen, nie werfen.</summary>
public sealed class TabelleneinlesenTests
{
    private static Einlesetabelle Lesen(string? text, IReadOnlyList<string>? spalten = null, bool? kopf = null) => Tabelleneinlesen.Lesen(text, Klassenkatalog.AbWerk, spalten, kopf);

    [Fact]
    public void Haendlertabelle_mit_Semikolon_und_Kopf()
    {
        var t = Lesen("\uFEFFBezeichnung;Bestell-Nr.;DC [mm];Preis €;VE;Farbe\r\n\"Fräser \"\"lang\"\"; VHM\";A-1;12,0;48,50;10;blau\r\n;;;;;\r\nBohrer;A-2;8,5;1.032,00;1;\r\n");
        Assert.Equal(("Semikolon", true), (t.Trennung, t.MitKopf));
        Assert.Equal(["bezeichnung", "bestellnummer", "m:DC", "preisEuro", "packung", ""], t.Spalten.Select(s => s.Feld));
        Assert.Equal([2, 4], t.Zeilen.Select(z => z.Nummer));
        Assert.Equal(("Fräser \"lang\"; VHM", "12,0"), (t.Zeilen[0].Werte["bezeichnung"], t.Zeilen[0].Werte["m:DC"]));
        Assert.False(t.Zeilen[1].Werte.ContainsKey(""));
    }

    [Fact]
    public void Ohne_Kopf_ist_der_erste_Text_die_Bezeichnung_und_der_Benutzer_ordnet_um()
    {
        var t = Lesen("4711\tSchaftfräser\t5");
        Assert.Equal((false, "Tabulator"), (t.MitKopf, t.Trennung));
        Assert.Equal(["", "bezeichnung", ""], t.Spalten.Select(s => s.Feld));
        t = Lesen("4711\tSchaftfräser\t5", ["bestellnummer", "bezeichnung", "gibtesnicht"]);
        Assert.Equal(["bestellnummer", "bezeichnung", ""], t.Spalten.Select(s => s.Feld));
    }

    [Fact]
    public void Dasselbe_Feld_zweimal_zaehlt_einmal() => Assert.Equal(["bezeichnung", ""], Lesen("Name;Benennung\na;b").Spalten.Select(s => s.Feld));

    [Theory]
    [InlineData("12,5", false, "12.5")]
    [InlineData("12.5 mm", false, "12.5")]
    [InlineData("Ø 12", false, "12")]
    [InlineData("1.234,50 €", false, "1234.50")]
    [InlineData("1,234.50", false, "1234.50")]
    [InlineData("0.125", false, "0.125")]
    [InlineData("1.250", true, "1250")]
    [InlineData("1.250.000", true, "1250000")]
    [InlineData("2,5", true, null)]
    [InlineData("1,2,3", false, null)]
    [InlineData("zwölf", false, null)]
    [InlineData("", false, null)]
    [InlineData("12.05.2026", false, null)]
    [InlineData("1..2", false, null)]
    [InlineData("1.5,3", false, null)]
    [InlineData("1,5.3", false, null)]
    [InlineData("0.500.000", true, null)]
    [InlineData("1.234.567", true, "1234567")]
    [InlineData("1,234.5", false, "1234.5")]
    public void Zahlen(string text, bool ganz, string? erwartet)
    {
        Assert.Equal(erwartet is null ? null : decimal.Parse(erwartet, CultureInfo.InvariantCulture), Tabelleneinlesen.Zahl(text, ganz, out var unklar));
        Assert.False(unklar);
    }

    /// <summary>1.250 mm oder 1,25 mm: raten hieße tausendfach daneben liegen.</summary>
    [Fact]
    public void Punkt_vor_drei_Ziffern_ist_unklar()
    {
        Assert.Null(Tabelleneinlesen.Zahl("1.250", false, out var unklar));
        Assert.True(unklar);
    }

    [Theory]
    [InlineData("Bohrer", "BOHRER")]
    [InlineData("schaftfräser", "SCHAFTFRAESER")]
    [InlineData("Spannzange", "ZWISCHENSTUECK")]
    [InlineData("Wendeplatte", "WENDESCHNEIDPLATTE")]
    [InlineData("Wendeplatten", "WENDESCHNEIDPLATTE")]
    [InlineData("WSP", "WENDESCHNEIDPLATTE")]
    [InlineData("VHM-Bohrer", "BOHRER")]
    [InlineData("Spiralbohrer HSS", "BOHRER")]
    [InlineData("Gewindebohrer", "GEWINDEWERKZEUG")]
    [InlineData("Reibahlen", "REIBAHLE")]
    [InlineData("Schaftfraeser", "SCHAFTFRAESER")]
    [InlineData("Messerkopf", "PLANFRAESER")]
    [InlineData("SPANNFUTTER", "HALTER")]
    [InlineData("Drehmeissel", "DREHHALTER")]
    [InlineData("Kreissägeblatt", "SAEGEBLATT")]
    public void Klasse_eindeutig(string text, string erwartet) => Assert.Equal((erwartet, 0), (Finden(text).Klasse?.Schluessel, Finden(text).Vorschlaege.Count));

    /// <summary>Was mehreres heißen kann oder das Wort nur enthält, entscheidet der Benutzer.</summary>
    [Theory]
    [InlineData("Fräser", "SCHAFTFRAESER PLANFRAESER")]
    [InlineData("Fräser VHM", "SCHAFTFRAESER PLANFRAESER")]
    [InlineData("Wendeplattenbohrer", "BOHRER TRAEGER")]
    [InlineData("Ersatzteil für Bohrer", "BOHRER")]
    [InlineData("Halter für Bohrer", "HALTER BOHRER")]
    [InlineData("Kühlmittel", "")]
    [InlineData("VHM", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Klasse_fraglich(string? text, string vorschlaege)
    {
        var t = Finden(text);
        Assert.Null(t.Klasse);
        Assert.Equal(vorschlaege, string.Join(' ', t.Vorschlaege.Select(k => k.Schluessel)));
    }

    /// <summary>Eigene Klassen gehen vor, gesperrte kommen nicht vor.</summary>
    [Fact]
    public void Klasse_nach_den_Klassen_des_Betriebs()
    {
        Werkzeugklasse Eigene(string schluessel, string name) => Klassenkatalog.AbWerk[0] with { Schluessel = schluessel, Bezeichnung = name };
        Assert.Equal("EIGEN1", Klassenworte.Finden("fräser", [.. Klassenkatalog.AbWerk, Eigene("EIGEN1", "Fräser")]).Klasse?.Schluessel);
        Assert.Equal(["EIGEN1", "EIGEN2"], Klassenworte.Finden("Stempel", [Eigene("EIGEN1", "Stempel, groß"), Eigene("EIGEN2", "Stempel, klein")]).Vorschlaege.Select(k => k.Schluessel));
        Assert.Equal("SCHAFTFRAESER", Klassenworte.Finden("Fräser", [.. Klassenkatalog.AbWerk.Select(k => k with { Gesperrt = k.Schluessel == "PLANFRAESER" })]).Klasse?.Schluessel);
    }

    private static Klassentreffer Finden(string? text) => Klassenworte.Finden(text, Klassenkatalog.AbWerk);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("\"offen;1\nzwei")]
    [InlineData(";;;\n;;;")]
    [InlineData("sep=;\n")]
    public void Jede_Eingabe_ergibt_ein_Ergebnis(string? text) => Assert.NotNull(Lesen(text).Spalten);

    [Fact]
    public void Zu_viel_wird_gekuerzt_und_gesagt()
    {
        var t = Lesen("Bezeichnung;Bestellnummer\n" + string.Concat(Enumerable.Range(1, 501).Select(i => $"T{i};{i}\n")));
        Assert.Equal(500, t.Zeilen.Count);
        Assert.Contains("501 Zeilen", t.Hinweise.Single(), StringComparison.Ordinal);
    }
}
