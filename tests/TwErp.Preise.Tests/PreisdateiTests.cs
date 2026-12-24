using System.Globalization;
using System.Text;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Preise.Domain;
using TwErp.Preise.Domain.Einlesen;

namespace TwErp.Preise.Tests;

/// <summary>Einlesen aus CSV: Zahlen werden nie still umgedeutet, jede Meldung nennt die Zeile der Datei.</summary>
public class PreisdateiTests
{
    private static (IReadOnlyList<Dateipreis> Preise, IReadOnlyList<Dateimeldung> Meldungen) Lies(string text, Punktbedeutung? punkt = null)
    {
        var (zeilen, fehler) = Tabellenleser.Lies(Encoding.UTF8.GetBytes(text));
        Assert.Null(fehler);
        var spalten = Preisdatei.Vorschlag(zeilen[0].Zellen);
        Assert.Null(Preisdatei.Zuordnungsfehler(spalten));
        return Preisdatei.Lies([.. zeilen.Skip(1)], spalten, punkt, "KG");
    }

    // Dieselben Fälle wie in web/src/lib/format.test.ts: eine Regel für Eingabe und Datei.
    [Theory]
    [InlineData("50", "50")]
    [InlineData("6,80", "6.80")]
    [InlineData("1.234,56", "1234.56")]
    [InlineData("1 234,5", "1234.5")]
    [InlineData("1.250.000", "1250000")]
    [InlineData("1.250,00", "1250")]
    [InlineData("-3,5", "-3.5")]
    [InlineData("6,80 €", "6.80")]
    [InlineData("0.016", null)]
    [InlineData("2.5", null)]
    [InlineData("0.125", null)] // führende 0: kein Tausenderpunkt, also auch nicht mehrdeutig, sondern ein Dezimalpunkt
    [InlineData("1,250.00", null)]
    [InlineData("a", null)]
    public void Zahlen_wie_im_Eingabefeld(string text, string? wert)
    {
        var z = Zahlenregel.Lies(text, null);
        Assert.Equal(wert is null ? null : decimal.Parse(wert, CultureInfo.InvariantCulture), z.Wert);
        Assert.Equal((wert is null, false), (z.Fehler is not null, z.Alternativen is not null));
    }

    [Fact]
    public void Punkt_mit_drei_Stellen_bleibt_offen_bis_jemand_entscheidet()
    {
        var offen = Zahlenregel.Lies("1.250", null);
        Assert.Equal((null, (1250m, 1.25m), "„1.250“ ist mehrdeutig: 1.250 oder 1,25."), (offen.Wert, offen.Alternativen!.Value, offen.Fehler));
        Assert.Equal((1250m, 1.25m), (Zahlenregel.Lies("1.250", Punktbedeutung.Tausenderpunkt).Wert, Zahlenregel.Lies("1.250", Punktbedeutung.Dezimalpunkt).Wert));
        Assert.Equal((6.8m, null), (Zahlenregel.Lies("6.80", Punktbedeutung.Dezimalpunkt).Wert, Zahlenregel.Lies("6,80", Punktbedeutung.Dezimalpunkt).Wert));
        Assert.Null(Zahlenregel.Lies("6.80", Punktbedeutung.Tausenderpunkt).Wert);
    }

    [Property(MaxTest = 500)]
    public Property Was_mit_Komma_geschrieben_ist_kommt_genau_zurueck() => Prop.ForAll(Gen.Choose(0, 2_000_000_000).ToArbitrary(), Gen.Choose(1, 4).ToArbitrary(), (n, stellen) =>
    {
        var wert = n / (decimal)Math.Pow(10, stellen);
        var de = CultureInfo.GetCultureInfo("de-DE");
        return Zahlenregel.Lies(wert.ToString($"F{stellen}", de), null).Wert == wert && Zahlenregel.Lies(wert.ToString($"N{stellen}", de), null).Wert == wert;
    });

    [Fact]
    public void Zeilen_mit_ab_Menge_werden_zu_Staffeln()
    {
        var (preise, meldungen) = Lies("Werkstoff;Sorte;Dicke von;Dicke bis;ab Menge;Preis;Einheit\r\nPE1000;REIN;20;30;100;6,20;kg\r\nPE1000;REIN;20;30;0;6,80;kg\r\n\r\nPE500;;10;10;;5;Stk\r\n");
        Assert.Empty(meldungen);
        Assert.Equal([new(0, 6.8m), new(100, 6.2m)], preise[0].Zeile.Staffel);
        Assert.Equal([2, 3], preise[0].Dateizeilen);
        Assert.Equal((new Preisgruppe("PE500", null, "Platte", null, null, 10, 10), "STK", 5), (preise[1].Zeile.Gruppe, preise[1].Zeile.Basis, preise[1].Dateizeilen[0]));
    }

    [Fact]
    public void Jeder_Fehler_nennt_Zeile_und_Spalte()
    {
        var (_, m) = Lies("Artikel;Preis;ab Menge;Einheit\n40000001;1.250;0;kg\n40000002;;0;kg\n;5;0;kg\n40000004;5;0;Liter\n40000005;5;0;kg\n40000005;4;0;kg\n40000005;4;10;Stk\n");
        Assert.Equal([(2, Preisspalte.Preis, true), (3, Preisspalte.Preis, false), (4, Preisspalte.Artikel, false), (5, Preisspalte.Einheit, false), (7, Preisspalte.AbMenge, false), (8, Preisspalte.AbMenge, false)],
            m.Select(x => (x.Zeile, x.Spalte, x.Mehrdeutig)));
        Assert.Equal("Die Zeilen 6 und 7 nennen zu derselben Position je einen Preis ab Menge 0. Nur eine davon behalten.", m[4].Text);
    }

    [Theory]
    [InlineData("1,234.50", "1234.50")]
    [InlineData("1,234,567.5", "1234567.5")]
    [InlineData("1,234,567", "1234567")]
    [InlineData("0.125", "0.125")]
    [InlineData("15.20 EUR", "15.20")]
    [InlineData("1,234", null)] // Tausenderkomma oder stehen gebliebenes Dezimalkomma
    [InlineData("12,34.50", null)]
    [InlineData("0,125", null)]
    [InlineData("1.234,50", null)]
    [InlineData("1,2345.0", null)]
    public void Englische_Zahlen_bei_gewaehltem_Dezimalpunkt(string text, string? wert)
    {
        var z = Zahlenregel.Lies(text, Punktbedeutung.Dezimalpunkt);
        Assert.Equal(wert is null ? null : decimal.Parse(wert, CultureInfo.InvariantCulture), z.Wert);
        Assert.Equal(wert is null, z.Fehler is not null);
        if (text == "1,234")
        {
            Assert.Contains("1.234 oder 1,234", z.Fehler, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Ohne_Wahl_sagt_eine_englische_Zahl_was_zu_waehlen_ist() =>
        Assert.Contains("Punkt ist Dezimaltrennung", Zahlenregel.Lies("1,234.50", null).Fehler, StringComparison.Ordinal);

    [Fact]
    public void Englische_Datei_mit_Ueberschriften_und_Einheiten()
    {
        var (preise, meldungen) = Lies("Article;Unit;Qty from;Price;Min. price;Remark\n1;pcs;0;15.20;45.00;first\n2;pc;0;1,234.50;;\n3;ea;0;1;;\n4;kgs;0;1;;\n5;sqm;0;1;;\n6;metres;0;1;;\n", Punktbedeutung.Dezimalpunkt);
        Assert.Empty(meldungen);
        Assert.Equal(["STK", "STK", "STK", "KG", "M2", "M"], preise.Select(p => p.Zeile.Basis));
        Assert.Equal((15.2m, 45m, "first", 1234.5m), (preise[0].Zeile.Staffel[0].Preis, preise[0].Zeile.Mindestpreis, preise[0].Bemerkung, preise[1].Zeile.Staffel[0].Preis));
        Assert.Equal([Preisspalte.Werkstoff, Preisspalte.DickeVon, Preisspalte.DickeBis, Preisspalte.Preis, Preisspalte.Einheit], Preisdatei.Vorschlag(["Material grade", "Thickness from (mm)", "Thickness to (mm)", "Unit price", "UoM"]));
    }

    [Fact]
    public void Doppelte_Zeilen_ergeben_eine_Meldung_mit_allen_Nummern()
    {
        var (_, m) = Lies("Artikel;Preis\n7;1\n8;1\n7;2\n7;3\n");
        Assert.Equal((5, true, "Die Zeilen 2, 4 und 5 nennen zu derselben Position je einen Preis. Nur eine davon behalten."), (Assert.Single(m).Zeile, m[0].NenntZeilen, m[0].Text));
    }

    [Fact]
    public void Unbekannte_Einheit_bleibt_unbekannt()
    {
        var (p, m) = Lies("Artikel;Preis;Einheit;ab Menge\n7;1;Liter;0\n7;0,9;Stk;10\n");
        Assert.Contains("„Liter“ ist unbekannt", Assert.Single(m).Text, StringComparison.Ordinal);
        Assert.Equal("", p[0].Zeile.Basis);
    }

    /// <summary>Eine offene Zahl gibt genau eine Meldung: keine über doppelte Stufen, abweichende Mengen oder fehlende Preise.</summary>
    [Theory]
    [InlineData("Artikel;ab Menge;Preis\n7;0;5\n7;1.250;4\n")]
    [InlineData("Artikel;Preis je;ab Menge;Preis\n7;1;0;5\n7;1.000;10;4\n")]
    [InlineData("Artikel;Preis je;ab Menge;Preis\n7;1.000;0;5\n7;100;10;4\n")]
    [InlineData("Artikel;Mindestpreis;ab Menge;Preis\n7;1.250;0;5\n7;1250;10;4\n")]
    [InlineData("Artikel;ab Menge;Preis\n7;0;1.250\n7;10;4\n")]
    [InlineData("Werkstoff;Dicke;Preis\nPE1000;1.250;5\nPE1000;;4\n")]
    public void Eine_mehrdeutige_Zahl_zieht_keine_weitere_Meldung_nach_sich(string datei) => Assert.True(Assert.Single(Lies(datei).Meldungen).Mehrdeutig);

    [Fact]
    public void Zuordnung_wird_vorgeschlagen_und_an_den_Ueberschriften_wiedererkannt()
    {
        Assert.Equal([Preisspalte.Artikel, Preisspalte.Ignorieren, Preisspalte.Preis, Preisspalte.Ignorieren], Preisdatei.Vorschlag(["Artikel-Nr.", "Lagerplatz", "Preis (€)", "Preis"]));
        Assert.Equal(Preisdatei.Kennung(["Artikel-Nr.", "Preis"]), Preisdatei.Kennung(["ARTIKELNR", "preis "]));
        Assert.NotEqual(Preisdatei.Kennung(["Artikel", "Preis"]), Preisdatei.Kennung(["Preis", "Artikel"]));
        Assert.Contains("Preis", Preisdatei.Zuordnungsfehler([Preisspalte.Artikel]), StringComparison.Ordinal);
        Assert.Contains("mehreren Spalten", Preisdatei.Zuordnungsfehler([Preisspalte.Artikel, Preisspalte.Preis, Preisspalte.Preis]), StringComparison.Ordinal);
    }

    [Fact]
    public void Dateien_mit_Anfuehrungszeichen_Umlauten_und_Kennung()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var (z, _) = Tabellenleser.Lies(Encoding.GetEncoding(1252).GetBytes("sep=;\r\n\"Stück;zahl\";\"a \"\"b\"\"\"\r\n\"zwei\r\nZeilen\";x\r\nende;y"));
        Assert.Equal(["Stück;zahl", "a \"b\""], z[0].Zellen);
        Assert.Equal([(2, "Stück;zahl"), (3, "zwei Zeilen"), (5, "ende")], z.Select(d => (d.Nummer, d.Zellen[0])));
        Assert.Contains("Arbeitsmappe", Tabellenleser.Lies("PK\u0003\u0004"u8.ToArray()).Fehler, StringComparison.Ordinal);
        Assert.Contains("leer", Tabellenleser.Lies([]).Fehler, StringComparison.Ordinal);
        Assert.Contains("keine Textdatei", Tabellenleser.Lies([0x41, 0, 0, 1]).Fehler, StringComparison.Ordinal);
    }

    [Property(MaxTest = 500)]
    public bool Keine_Datei_wirft(byte[] datei) => Tabellenleser.Lies(datei) is var (zeilen, fehler) && (fehler is null) == (zeilen.Count > 0);
}
