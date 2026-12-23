using FsCheck.Xunit;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Dms.Tests;

/// <summary>Schriftfeld finden, Werte zuordnen, Quellen vergleichen, Verlässlichkeit; ohne Leseprozess an gebauten Seiten.</summary>
public class SchriftfeldleserTests
{
    private static Dictionary<Zeichnungsfeld, Feldergebnis> Lesen(Rohdokument d, string name = "scan_0001.pdf", IReadOnlyList<Schriftfeldlage>? vorlagen = null, IReadOnlyList<Nachlesung>? nach = null) =>
        Schriftfeldleser.Auswerten(d, name, vorlagen ?? [], nach ?? []).Felder.ToDictionary(f => f.Feld);

    private static Dictionary<Zeichnungsfeld, Feldergebnis> Lesen(Testblatt blatt, string name = "scan_0001.pdf") => Lesen(blatt.Dokument(), name);

    private static (string?, Verlaesslichkeit?) W(Feldergebnis f) => (f.Vorschlag?.Wert, f.Vorschlag?.Verlaesslichkeit);

    [Fact]
    public void Vollstaendiges_Schriftfeld_ist_sicher_und_das_Gewicht_eine_Zahl()
    {
        var (felder, gewicht, hinweise) = Schriftfeldleser.Auswerten(Testblatt.Zeichnung().Dokument(), "scan.pdf", [], []);

        Assert.All(felder, f => Assert.Equal((Feldstand.Gelesen, Verlaesslichkeit.Sicher), (f.Stand, f.Vorschlag!.Verlaesslichkeit)));
        Assert.Equal(Enum.GetValues<Zeichnungsfeld>(), felder.Select(f => f.Feld));
        Assert.Equal(0.150m, gewicht);
        Assert.Empty(hinweise);
    }

    [Fact]
    public void Leeres_Feld_ist_leer_und_borgt_sich_keinen_Nachbarwert()
    {
        var felder = Lesen(Testblatt.Zeichnung(index: "", oberflaeche: "-", gewicht: ""));

        Assert.All([Zeichnungsfeld.Index, Zeichnungsfeld.Oberflaeche, Zeichnungsfeld.Gewicht], f => Assert.Equal((Feldstand.LeerAufZeichnung, null), (felder[f].Stand, felder[f].Vorschlag)));
        Assert.Equal("MA-4711-01", felder[Zeichnungsfeld.Zeichnungsnummer].Vorschlag!.Wert);
    }

    [Fact]
    public void Leer_heisst_beim_Scan_nur_was_auch_als_Bild_leer_ist()
    {
        var scan = Testblatt.Zeichnung(index: "").Dokument(Textquelle.Texterkennung);
        var stelle = Schriftfeldleser.Nachlesestellen(scan).Single(s => s.Feld == Zeichnungsfeld.Index);

        Assert.Equal(Feldstand.NichtGefunden, Lesen(scan)[Zeichnungsfeld.Index].Stand);
        Assert.Equal(Feldstand.NichtGefunden, Lesen(scan, nach: [new(Zeichnungsfeld.Index, stelle.Bereich, "", 0, Unbedruckt: false)])[Zeichnungsfeld.Index].Stand);
        Assert.Equal(Feldstand.LeerAufZeichnung, Lesen(scan, nach: [new(Zeichnungsfeld.Index, stelle.Bereich, "", 0, Unbedruckt: true)])[Zeichnungsfeld.Index].Stand);
    }

    [Theory]
    [InlineData("MA-4711-01_RevB.pdf", Verlaesslichkeit.Sicher, Verlaesslichkeit.Sicher)]
    [InlineData("ma-4711-01-b.pdf", Verlaesslichkeit.Sicher, Verlaesslichkeit.Sicher)]
    [InlineData("ma_4711_01-b.pdf", Verlaesslichkeit.Unsicher, Verlaesslichkeit.Sicher)]
    [InlineData("MA-4711-01.pdf", Verlaesslichkeit.Sicher, Verlaesslichkeit.Unsicher)]
    [InlineData("scan0001.pdf", Verlaesslichkeit.Unsicher, Verlaesslichkeit.Unsicher)]
    [InlineData("MA-4711-02_RevB.pdf", Verlaesslichkeit.Unsicher, Verlaesslichkeit.Unsicher)]
    [InlineData("MA-4711-01_RevC.pdf", Verlaesslichkeit.Sicher, Verlaesslichkeit.Unsicher)]
    public void Scan_ist_nur_mit_dem_Dateinamen_sicher(string name, Verlaesslichkeit nummer, Verlaesslichkeit index)
    {
        var felder = Lesen(Testblatt.Zeichnung().Dokument(Textquelle.Texterkennung), name);

        Assert.Equal(("MA-4711-01", nummer), W(felder[Zeichnungsfeld.Zeichnungsnummer]));
        Assert.Equal(("B", index), W(felder[Zeichnungsfeld.Index]));
        Assert.Equal(Verlaesslichkeit.Wahrscheinlich, felder[Zeichnungsfeld.Benennung].Vorschlag!.Verlaesslichkeit);
    }

    [Fact]
    public void Zwei_gleiche_Lesungen_machen_wahrscheinlich_zwei_verschiedene_unsicher()
    {
        var scan = Testblatt.Zeichnung().Dokument(Textquelle.Texterkennung, 82);
        var stelle = Schriftfeldleser.Nachlesestellen(scan).Single(s => s.Feld == Zeichnungsfeld.Zeichnungsnummer);
        Feldergebnis Mit(string text, int sicherheit) => Lesen(scan, nach: [new(Zeichnungsfeld.Zeichnungsnummer, stelle.Bereich, text, sicherheit, false)])[Zeichnungsfeld.Zeichnungsnummer];

        Assert.Equal(("MA-4711-01", Verlaesslichkeit.Wahrscheinlich), W(Mit("MA-4711-01", 90)));
        var anders = Mit("MA-4711-07", 90);
        Assert.Equal(("MA-4711-07", Verlaesslichkeit.Unsicher), W(anders));
        Assert.Equal("MA-4711-01", Assert.Single(anders.Weitere).Wert);
    }

    [Fact]
    public void Kleines_l_in_der_Nummer_eines_Scans_ist_unsicher()
    {
        var scan = Testblatt.Zeichnung("K-1719-Al").Dokument(Textquelle.Texterkennung);
        var stelle = Schriftfeldleser.Nachlesestellen(scan).Single(s => s.Feld == Zeichnungsfeld.Zeichnungsnummer);

        Assert.Equal(("K-1719-Al", Verlaesslichkeit.Unsicher), W(Lesen(scan, nach: [new(Zeichnungsfeld.Zeichnungsnummer, stelle.Bereich, "K-1719-Al", 96, false)])[Zeichnungsfeld.Zeichnungsnummer]));
        Assert.Equal(("K-1719-Al", Verlaesslichkeit.Sicher), W(Lesen(Testblatt.Zeichnung("K-1719-Al"))[Zeichnungsfeld.Zeichnungsnummer]));
    }

    [Fact]
    public void Widerspruch_zum_Dateinamen_senkt_auch_echten_Text_und_nennt_beide_Werte()
    {
        var felder = Lesen(Testblatt.Zeichnung(), "MA-4711-02_C.pdf");

        Assert.Equal(("MA-4711-01", Verlaesslichkeit.Unsicher), W(felder[Zeichnungsfeld.Zeichnungsnummer]));
        Assert.Contains(felder[Zeichnungsfeld.Zeichnungsnummer].Weitere, w => w is { Wert: "MA-4711-02", Herkunft: Angabenherkunft.Dateiname });
        Assert.Equal("C", Assert.Single(Lesen(Testblatt.Zeichnung(), "MA-4711-01_C.pdf")[Zeichnungsfeld.Index].Weitere).Wert);
    }

    [Fact]
    public void Zwei_Nummern_auf_dem_Blatt_sind_unsicher_die_Teilenummer_nur_ein_Hinweis()
    {
        var zweimal = Lesen(Testblatt.Zeichnung().Feld(10, 10, 60, "Zeichnungsnummer", "MA-9999-01"));
        Assert.Equal(Verlaesslichkeit.Unsicher, zweimal[Zeichnungsfeld.Zeichnungsnummer].Vorschlag!.Verlaesslichkeit);
        Assert.Single(zweimal[Zeichnungsfeld.Zeichnungsnummer].Weitere);

        var teil = Lesen(Testblatt.Zeichnung().Feld(10, 10, 60, "Teile-Nr.", "10023456"))[Zeichnungsfeld.Zeichnungsnummer];
        Assert.Equal(("MA-4711-01", Verlaesslichkeit.Wahrscheinlich), W(teil));
        Assert.Equal("10023456", Assert.Single(teil.Weitere).Wert);
    }

    [Fact]
    public void Verschiedene_Zeichnungen_in_einer_Datei_sind_nie_sicher()
    {
        var beide = new Rohdokument(Rohbefund.Gelesen, 3, [Testblatt.Zeichnung().Roh(), Testblatt.Zeichnung("MA-4711-02", "A").Roh(nummer: 2)]);
        var (felder, _, hinweise) = Schriftfeldleser.Auswerten(beide, "scan.pdf", [], []);

        Assert.All(felder, f => Assert.NotEqual(Verlaesslichkeit.Sicher, f.Vorschlag!.Verlaesslichkeit));
        Assert.Equal("MA-4711-01", felder[0].Vorschlag!.Wert);
        Assert.Equal(2, hinweise.Count); // mehrere Zeichnungen, dritte Seite nicht gelesen
        // Folgeblatt mit derselben Nummer ist kein Widerspruch.
        var blaetter = Lesen(new Rohdokument(Rohbefund.Gelesen, 2, [Testblatt.Zeichnung().Roh(), Testblatt.Zeichnung().Roh(nummer: 2)]));
        Assert.Equal(Verlaesslichkeit.Sicher, blaetter[Zeichnungsfeld.Zeichnungsnummer].Vorschlag!.Verlaesslichkeit);
    }

    [Fact]
    public void Stueckliste_und_Aenderungstabelle_sind_kein_Schriftfeld()
    {
        var blatt = Testblatt.Zeichnung(index: "C");
        double[] spalten = [107, 122, 142, 220, 287];
        string[][] stueckliste = [["1", "4", "Zylinderschraube", "8.8"], ["Pos.", "Menge", "Benennung", "Werkstoff"]];
        string[][] aenderungen = [["C", "Maß geändert", "12.03.2024", "Mu"], ["Index", "Änderung", "Datum", "Name"]];
        foreach (var (zeilen, oben) in new[] { (stueckliste, 146.0), (aenderungen, 134.0) })
        {
            for (var z = 0; z < 2; z++)
            {
                for (var s = 0; s < 4; s++)
                {
                    blatt.Kasten(spalten[s], oben + (6 * z), spalten[s + 1] - spalten[s], 6).Text(spalten[s] + 1, oben + (6 * z) + 4.2, zeilen[z][s], 2.6);
                }
            }
        }
        var felder = Lesen(blatt);

        Assert.Equal(("Führungsbuchse", Verlaesslichkeit.Sicher), W(felder[Zeichnungsfeld.Benennung]));
        Assert.Equal(("C45 (1.0503)", Verlaesslichkeit.Sicher), W(felder[Zeichnungsfeld.Werkstoff]));
        Assert.Equal(("C", Verlaesslichkeit.Sicher), W(felder[Zeichnungsfeld.Index]));

        // Nennt die Tabelle einen anderen Stand als das Schriftfeld, muss jemand hinsehen.
        var anders = Testblatt.Zeichnung(index: "B");
        for (var s = 0; s < 4; s++)
        {
            anders.Kasten(spalten[s], 140, spalten[s + 1] - spalten[s], 6).Text(spalten[s] + 1, 144.2, aenderungen[1][s], 2.6)
                .Kasten(spalten[s], 134, spalten[s + 1] - spalten[s], 6).Text(spalten[s] + 1, 138.2, aenderungen[0][s], 2.6);
        }
        Assert.Equal(Verlaesslichkeit.Unsicher, Lesen(anders)[Zeichnungsfeld.Index].Vorschlag!.Verlaesslichkeit);
    }

    [Fact]
    public void Aufbauten_Doppelpunkt_Tabelle_und_ohne_Rahmen()
    {
        var doppelpunkt = new Testblatt().Kasten(100, 100, 90, 8).Text(102, 105, "Werkstoff: 1.4301", 3).Kasten(100, 108, 90, 8).Text(102, 113, "Zeichnungs-Nr.: 10023456", 3)
            .Kasten(100, 116, 90, 8).Text(102, 121, "Rev.: 03", 3);
        var d = Lesen(doppelpunkt);
        Assert.Equal(("1.4301", "10023456", "03"), (d[Zeichnungsfeld.Werkstoff].Vorschlag?.Wert, d[Zeichnungsfeld.Zeichnungsnummer].Vorschlag?.Wert, d[Zeichnungsfeld.Index].Vorschlag?.Wert));

        var tabelle = new Testblatt();
        foreach (var (zeile, (name, wert)) in new[] { ("DWG NO.", "SM/88-120"), ("REV", "C"), ("MATERIAL", "S235JR"), ("TITLE", "Cover plate") }.Index())
        {
            var y = 100 + (7 * zeile);
            tabelle.Kasten(100, y, 30, 7).Text(101, y + 4.4, name, 2.6).Kasten(130, y, 70, 7).Text(131, y + 4.6, wert, 3.5);
        }
        var t = Lesen(tabelle);
        Assert.Equal(["SM/88-120", "C", "Cover plate", "S235JR"], t.Values.Take(4).Select(f => f.Vorschlag?.Wert));

        var frei = new Testblatt().Text(100, 100, "Material", 2.5).Text(100, 105, "S355J2+N", 4).Text(150, 100, "Zeichnungsnummer", 2.5).Text(150, 105, "K-2231-A5", 4).Text(200, 100, "Index", 2.5).Text(200, 105, "D", 4);
        var f = Lesen(frei);
        Assert.Equal(("K-2231-A5", Verlaesslichkeit.Wahrscheinlich), W(f[Zeichnungsfeld.Zeichnungsnummer]));
        Assert.Equal(("D", Verlaesslichkeit.Wahrscheinlich), W(f[Zeichnungsfeld.Index]));
    }

    [Fact]
    public void Ohne_Schriftfeld_bleibt_nur_der_Dateiname_und_der_ist_unsicher()
    {
        var leer = new Testblatt().Text(50, 50, "140").Text(60, 80, "Material certificate required").Dokument();

        Assert.True(Schriftfeldleser.OhneSchriftfeld(new Testblatt().Text(50, 50, "140").Dokument()));
        Assert.Equal(("10023456", Verlaesslichkeit.Unsicher), W(Lesen(leer, "10023456_A.pdf")[Zeichnungsfeld.Zeichnungsnummer]));
        Assert.Equal(Feldstand.NichtGefunden, Lesen(leer)[Zeichnungsfeld.Werkstoff].Stand);
        Assert.All(Lesen(leer, "scan_20261223.pdf").Values, f => Assert.Equal(Feldstand.NichtGefunden, f.Stand));
    }

    // --- Vorlagen je Kunde ---

    [Fact]
    public void Bestaetigte_Lage_findet_den_Wert_ohne_Beschriftung_und_auf_anderer_Blattgroesse()
    {
        var werte = new Dictionary<Zeichnungsfeld, string> { [Zeichnungsfeld.Zeichnungsnummer] = "MA-4711-01", [Zeichnungsfeld.Werkstoff] = "gibt es hier nicht" };
        var lage = Assert.Single(Schriftfeldleser.Lagen(Testblatt.Zeichnung().Dokument(), werte));
        Assert.Equal((Zeichnungsfeld.Zeichnungsnummer, Blattecke.UntenRechts, 1), (lage.Feld, lage.Ecke, lage.Bestaetigt));

        // A3 statt A4, dieselbe Stelle von der Ecke aus gemessen, ohne Beschriftung.
        var a3 = new Testblatt(420, 297).Text(420 - 297 + 169, 297 - 210 + 200, "MA-5000-09", 4).Dokument();
        Assert.Null(Lesen(a3)[Zeichnungsfeld.Zeichnungsnummer].Vorschlag);
        Assert.Null(Lesen(a3, vorlagen: [lage])[Zeichnungsfeld.Zeichnungsnummer].Vorschlag); // eine Bestätigung genügt nicht
        Assert.Equal(("MA-5000-09", Verlaesslichkeit.Wahrscheinlich), W(Lesen(a3, vorlagen: [lage with { Bestaetigt = 2 }])[Zeichnungsfeld.Zeichnungsnummer]));
    }

    [Fact]
    public void Gelernte_Lage_entscheidet_zwischen_zwei_Werten_macht_aber_nicht_sicher()
    {
        var blatt = Testblatt.Zeichnung().Feld(10, 10, 60, "Zeichnungsnummer", "MA-9999-01").Dokument();
        var oben = new Schriftfeldlage(Zeichnungsfeld.Zeichnungsnummer, Blattecke.ObenLinks, 23, 19, 3);

        Assert.Equal(("MA-9999-01", Verlaesslichkeit.Wahrscheinlich), W(Lesen(blatt, vorlagen: [oben])[Zeichnungsfeld.Zeichnungsnummer]));
    }

    [Fact]
    public void Lernen_zaehlt_mittelt_und_verdraengt_die_seltenste_Lage()
    {
        var a = new Schriftfeldlage(Zeichnungsfeld.Index, Blattecke.UntenRechts, 10, 10, 1);
        var zweimal = Assert.Single(Vorlagenregeln.Lernen([a], a with { X = 14 }));
        Assert.Equal((12.0, 2), (zweimal.X, zweimal.Bestaetigt));

        IReadOnlyList<Schriftfeldlage> voll = [zweimal, .. Enumerable.Range(2, 3).Select(i => a with { X = 50 * i, Bestaetigt = i })];
        Assert.Equal([100, 150, 200, 10], Vorlagenregeln.Lernen(voll, a with { Y = 90 }).Select(l => l.X));
        // Ein anderes Feld bleibt unberührt.
        Assert.Equal(2, Vorlagenregeln.Lernen([a], a with { Feld = Zeichnungsfeld.Werkstoff }).Count);
    }

    [Theory]
    [InlineData("  Muster   Antriebe ", "MUSTER ANTRIEBE")]
    [InlineData(" ", null)]
    [InlineData(null, null)]
    public void Kundenschluessel(string? kunde, string? erwartet) => Assert.Equal(erwartet, Vorlagenregeln.Kundenschluessel(kunde));

    // --- Eigenschaften ---

    /// <summary>Beliebige Wörter an beliebigen Stellen: kein Absturz, kein Wert außerhalb der Seite, und ein Scan ohne sprechenden Namen ist nie sicher.</summary>
    [Property(MaxTest = 300)]
    public void Beliebige_Seiten(int saat)
    {
        string[] teile = ["Index", "Rev.", "B", "Zeichnungs-Nr.", "4711-01", "Werkstoff", "Material:", "C45", "Pos.", "Menge", "Benennung", "Datum", "Name", "-", "kg", "0,5", "1:2", "\uFFFD", "ISO 2768", "/", ":", "(", "Gewicht (kg)"];
        var z = new Random(saat);
        double R(double bis) => Math.Round(z.NextDouble() * bis, 2);
        var woerter = Enumerable.Range(0, z.Next(60)).Select(_ => new Rohwort(teile[z.Next(teile.Length)], R(290), R(200), 0.5 + R(30), 1 + R(6), z.Next(101))).ToList();
        var linien = Enumerable.Range(0, z.Next(40)).Select(i => i % 2 == 0 ? new Rohlinie(R(150), 5 * i, 150 + R(140), 5 * i) : new Rohlinie(7 * i, R(100), 7 * i, 100 + R(100))).ToList();
        foreach (var quelle in (Textquelle[])[Textquelle.Text, Textquelle.Texterkennung])
        {
            var dokument = new Rohdokument(Rohbefund.Gelesen, 1, [new(1, 297, 210, 90 * z.Next(4), z.Next(-3, 4), quelle, woerter, linien)]);
            var nach = Schriftfeldleser.Nachlesestellen(dokument).Select(s => new Nachlesung(s.Feld, s.Bereich, teile[z.Next(teile.Length)], z.Next(101), z.Next(2) == 0)).ToList();
            foreach (var f in Lesen(dokument, nach: nach).Values)
            {
                Assert.Equal(f.Stand == Feldstand.Gelesen, f.Vorschlag is not null);
                Assert.True(quelle == Textquelle.Text || f.Vorschlag?.Verlaesslichkeit != Verlaesslichkeit.Sicher);
                Assert.All(f.Weitere.Append(f.Vorschlag).OfType<Feldwert>().Select(w => w.Fundstelle).OfType<Fundstelle>(), s =>
                    Assert.True(s.X >= 0 && s.Y >= 0 && s.Breite >= 0 && s.Hoehe >= 0 && s.X + s.Breite <= 1.0001 && s.Y + s.Hoehe <= 1.0001, s.ToString()));
            }
        }
    }
}
