using System.Text;
using FsCheck.Xunit;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain.Auslesen;
using TwErp.Kalkulation.Domain.Anfragen;

namespace TwErp.Dms.Tests;

/// <summary>Brief oder Zeichnung, und aus der Lage der Wörter wieder Tabellen. Ganze PDF durch den Leseprozess stehen in <c>Anfragen/t*.pdf</c>.</summary>
public class TabellenleserTests
{
    private static readonly double[] Spalten = [15, 30, 70, 85, 145, 175];

    private static Testblatt Brief(string text = "Guten Tag, bitte bieten Sie an (Anfrage-Nr. AF-1):") => new Testblatt(210, 297).Text(15, 40, text);

    private static Testblatt Reihe(Testblatt b, double y, params string[] zellen)
    {
        for (var i = 0; i < zellen.Length; i++)
        {
            if (zellen[i].Length > 0)
            {
                b.Text(Spalten[i], y, zellen[i]);
            }
        }
        return b;
    }

    private static Testblatt Kopf(Testblatt b, double y = 60) => Reihe(b, y, "Pos", "Zeichnung", "Index", "Benennung", "Werkstoff", "Menge");

    private static Rohdokument Dokument(params Testblatt[] seiten) => new(Rohbefund.Gelesen, seiten.Length, [.. seiten.Select((s, i) => s.Roh(nummer: i + 1))]);

    private static List<IReadOnlyList<string>> Zellen(Rohdokument d) => [.. Tabellenleser.Lesen(d).Zeilen.Where(z => z.Zellen is not null).Select(z => z.Zellen!)];

    [Fact]
    public void Eine_Zeichnung_ist_kein_Brief()
    {
        Assert.False(Tabellenleser.IstAnschreiben(Testblatt.Zeichnung().Dokument()));
        // Hinweise auf der Zeichnung machen sie nicht zum Brief, auch nicht mit Stückliste.
        var mitListe = Testblatt.Zeichnung(auf: Reihe(new Testblatt(), 20, "Pos", "Zeichnung", "", "Benennung", "Werkstoff", "Menge").Text(20, 120, "Anfrage-Nr. 4711, Lieferung mit Zeugnis, Telefon 000"));
        Assert.False(Tabellenleser.IstAnschreiben(mitListe.Dokument()));
        Assert.False(Tabellenleser.IstAnschreiben(new(Rohbefund.Gelesen, 1, [])));
        Assert.False(Tabellenleser.IstAnschreiben(new Testblatt().Dokument()));
        Assert.True(Tabellenleser.IstAnschreiben(Brief().Dokument()));
        Assert.True(Tabellenleser.IstAnschreiben(Brief("Guten Tag, bitte bieten Sie an, Allgemeintoleranzen ISO 2768-mK, Liefertermin KW 9:").Dokument()));
    }

    [Fact]
    public void Umbrueche_gehoeren_zur_Zeile_und_Zwischenueberschriften_nicht()
    {
        var b = Kopf(Brief());
        b.Text(15, 67, "Drehteile aus dem Vollen");
        Reihe(b, 74, "1", "ZB-100-", "A", "Führungs-", "C45", "10");
        Reihe(b, 79, "", "01", "", "buchse mit Bund", "", "50");
        Reihe(b, 87, "2", "ZB-200", "B", "Welle", "42CrMo4", "5");
        var z = Zellen(b.Dokument());
        Assert.Equal(["1", "ZB-100-01", "A", "Führungsbuchse mit Bund", "C45", "10 / 50"], z[1]);
        Assert.Equal(["2", "ZB-200", "B", "Welle", "42CrMo4", "5"], z[2]);
        Assert.Equal(3, z.Count);
        Assert.Contains(Tabellenleser.Lesen(b.Dokument()).Zeilen, x => x.Zellen is null && x.Text == "Drehteile aus dem Vollen");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tabelle_laeuft_ueber_die_Seite_mit_und_ohne_wiederholten_Kopf(bool wiederholt)
    {
        var eins = Reihe(Reihe(Kopf(Brief()), 270, "1", "ZB-100", "A", "Buchse", "C45", "10"), 277, "", "", "", "Übertrag", "", "10");
        // Der große Abstand auf Seite 1 gehört nicht zur Prüfung.
        eins = Reihe(Reihe(Kopf(Brief(), 260), 267, "1", "ZB-100", "A", "Buchse", "C45", "10"), 274, "", "", "", "Übertrag", "", "10");
        var zwei = new Testblatt(210, 297).Text(15, 15, "Muster GmbH, Anfrage AF-1, Blatt zwei");
        if (wiederholt)
        {
            Kopf(zwei, 30);
        }
        Reihe(Reihe(zwei, 37, "2", "ZB-200", "B", "Welle", "S235JR", "20"), 44, "3", "ZB-300", "", "Deckel", "1.4301", "30");
        var schrift = Tabellenleser.Lesen(Dokument(eins, zwei));
        var teile = Anfragetext.Lesen(schrift.Zeilen, null, new(2027, 1, 12), "brief.pdf").Positionen;
        Assert.Equal(["ZB-100", "ZB-200", "ZB-300"], teile.Select(p => p.Felder["zeichnungsnummer"][0].Wert));
        Assert.Equal(["10", "20", "30"], teile.Select(p => p.Felder["menge"][0].Wert));
        Assert.StartsWith("brief.pdf, Seite 2, Zeile ", teile[2].Felder["menge"][0].Quelle, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Summe")]
    [InlineData("Gesamt")]
    [InlineData("Total")]
    [InlineData("Übertrag")]
    [InlineData("Gesamtmenge")]
    public void Summenzeile_wird_weder_Teil_noch_Teil_eines_Teils(string wort)
    {
        for (var spalte = 0; spalte < 5; spalte++)
        {
            var zellen = Enumerable.Repeat("", 5).Append("10").ToArray();
            zellen[spalte] = wort;
            var b = Reihe(Reihe(Kopf(Brief()), 67, "1", "ZB-100", "A", "Buchse", "C45", "10"), 74, zellen);
            var teil = Assert.Single(Anfragetext.Lesen(Tabellenleser.Lesen(b.Dokument()).Zeilen, null, new(2027, 1, 12)).Positionen);
            Assert.Equal(("Buchse", "10"), (teil.Felder["bezeichnung"][0].Wert, teil.Felder["menge"][0].Wert));
        }
    }

    [Fact]
    public void Ungelesene_Seiten_und_beigelegte_Zeichnungen_werden_genannt()
    {
        var d = new Rohdokument(Rohbefund.Gelesen, 8, [Reihe(Kopf(Brief()), 67, "1", "ZB-100", "A", "Buchse", "C45", "10").Roh(), Testblatt.Zeichnung().Roh(nummer: 2)]);
        var s = Tabellenleser.Lesen(d);
        Assert.Contains(s.Hinweise, h => h.Contains("ersten 2 von 8 Seiten", StringComparison.Ordinal));
        Assert.Contains(s.Hinweise, h => h.Contains("Seite 2 sieht wie eine Zeichnung aus", StringComparison.Ordinal));
        Assert.DoesNotContain(s.Zeilen, z => z.Seite == 2);
    }

    [Fact]
    public void Texterkennung_traegt_die_Sicherheit_bis_an_den_Wert()
    {
        var b = Reihe(Kopf(Brief()), 67, "1", "ZB-100", "A", "Buchse", "C45", "10");
        Verlaesslichkeit Stufe(int sicherheit)
        {
            var s = Tabellenleser.Lesen(b.Dokument(Textquelle.Texterkennung, sicherheit));
            Assert.True(s.Texterkennung);
            return Anfragetext.Lesen(s.Zeilen, null, new(2027, 1, 12), "scan.pdf", texterkennung: s.Texterkennung).Positionen[0].Felder["menge"][0].Stufe;
        }
        Assert.Equal((Verlaesslichkeit.Wahrscheinlich, Verlaesslichkeit.Unsicher), (Stufe(95), Stufe(50)));
    }

    /// <summary>Die Wörter kommen aus einer fremden Datei: Keine Lage und kein Inhalt darf die Auswertung im Host zum Absturz bringen.</summary>
    [Property(MaxTest = 200)]
    public void Beliebige_Lagen_werfen_nicht(int[] zahlen)
    {
        ArgumentNullException.ThrowIfNull(zahlen);
        string[] worte = ["Pos", "Zeichnung", "Index", "Menge", "Benennung", "10", "ZB-1", "Summe", "-", "/", ":", "Guten", "Tag", "bitte", "bieten", "Sie", "Datum:", "(Stk)", "Führungs-", "buchse", "1"];
        var zufall = new Random(zahlen.Aggregate(17, (a, b) => unchecked((a * 31) + b)));
        Rohseite Seite(int nummer) => new(nummer, 210, 297, 0, 0, zufall.Next(2) == 0 ? Textquelle.Text : Textquelle.Texterkennung,
            [.. Enumerable.Range(0, zufall.Next(120)).Select(_ => new Rohwort(worte[zufall.Next(worte.Length)], zufall.Next(8) * 25, zufall.Next(12) * 5, zufall.Next(30), zufall.Next(5), zufall.Next(101)))],
            [.. Enumerable.Range(0, zufall.Next(20)).Select(_ => zufall.Next(2) == 0 ? new Rohlinie(zufall.Next(8) * 25, 0, zufall.Next(8) * 25, 0) : new Rohlinie(20, zufall.Next(60), 20, zufall.Next(297)))]);
        var d = new Rohdokument(Rohbefund.Gelesen, 3, [Seite(1), Seite(2), Seite(3)]);
        Tabellenleser.IstAnschreiben(d);
        var s = Tabellenleser.Lesen(d);
        Anfragetext.Lesen(s.Zeilen, null, new(2027, 1, 12), "x.pdf", texterkennung: s.Texterkennung);
        Assert.All(s.Zeilen.Where(z => z.Zellen is not null).GroupBy(z => z.Tabelle), g => Assert.Single(g.Select(z => z.Zellen!.Count).Distinct()));
    }

    /// <summary>So viele Wörter und Linien, wie die Grenzen zulassen: Vierfache Menge darf nicht ein Vielfaches davon kosten.</summary>
    [Theory]
    [InlineData("eine Zeile")]
    [InlineData("Köpfe")]
    [InlineData("Gitter")]
    public void Volle_Seite_bleibt_bezahlbar(string art)
    {
        string[] titel = ["Pos", "Zeichnung", "Index", "Benennung", "Werkstoff", "Menge"];
        Rohdokument Voll(int woerter) => new(Rohbefund.Gelesen, 1,
            [new(1, 1000, 1000, 0, 0, Textquelle.Text,
                [.. Enumerable.Range(0, woerter).Select(i => art switch
                {
                    "eine Zeile" => new Rohwort("x1", i * 0.05, 100, 0.04, 3),
                    "Köpfe" => new Rohwort(titel[i % 6], i % 6 * 100, i / 6 * 0.3, 20, 0.2),
                    _ => new Rohwort(i < 6 ? titel[i] : "A-" + i, i % 6 * 100, 10 + (i / 6 * 0.3), 20, 0.2),
                })],
                [.. Enumerable.Range(0, woerter * 3 / 10).Select(i => new Rohlinie(i * 0.15, 0, i * 0.15, 1000))])]);
        double Dauer(Rohdokument d) => Enumerable.Range(0, 2).Min(_ =>
        {
            var ab = System.Diagnostics.Stopwatch.GetTimestamp();
            Tabellenleser.IstAnschreiben(d);
            Tabellenleser.Lesen(d);
            return System.Diagnostics.Stopwatch.GetElapsedTime(ab).TotalMilliseconds;
        });
        Dauer(Voll(500));
        var (viertel, ganz) = (Dauer(Voll(Rohgrenzen.MaxWoerter / 4)), Dauer(Voll(Rohgrenzen.MaxWoerter)));
        // Wörter mal Linien ist erlaubt (Sechzehnfaches), mehr nicht; der Sockel fängt das Messrauschen.
        Assert.True(ganz <= (24 * viertel) + 1000, $"{art}: {viertel:F0} ms, vierfach {ganz:F0} ms");
    }
}
