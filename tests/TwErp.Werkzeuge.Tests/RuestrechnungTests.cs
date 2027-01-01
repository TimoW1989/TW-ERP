using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Tests;

/// <summary>Netto-Rüstliste und Halterregeln. Alle Erwartungen sind von Hand gerechnet; die Rechnung steht jeweils daneben.</summary>
public sealed class RuestrechnungTests
{
    private static Magazinwerkzeug Steckt(int platz, string werkzeug, decimal? rest = null, bool verbraucht = false, bool fest = false) => new(platz, werkzeug, rest, verbraucht, fest);

    [Fact]
    public void Handrechnung_aus_dem_Konzept()
    {
        // Los 80, 14 Werkzeuge in der Liste, 9 davon stecken, Magazin 30 Plätze mit 24 belegt.
        // T-107: 80 × 2,4 min = 192 min, Rest 35 min → 157 min offen, je Schneide 60 min → 2,62 → 3 fehlen.
        // T-212: 80 × 4 Löcher × 22 mm = 7,04 m, Rest 5,00 m → 2,04 m offen, je Bohrer 20 m → 1 fehlt.
        // Die übrigen 7 reichen. Fehlen: 5 + 3 + 1 = 9; frei 30 − 24 = 6 → 3 entladen.
        List<Listenbedarf> liste = [new("T-107", 192m, 60m), new("T-212", 7.04m, 20m), .. Enumerable.Range(1, 7).Select(i => new Listenbedarf($"R{i}", 40m, 60m)), .. Enumerable.Range(1, 5).Select(i => new Listenbedarf($"F{i}", 40m, 60m))];
        List<Magazinwerkzeug> magazin = [Steckt(1, "T-107", 35m), Steckt(2, "T-212", 5m), .. Enumerable.Range(1, 7).Select(i => Steckt(2 + i, $"R{i}", 50m)), .. Enumerable.Range(10, 15).Select(p => Steckt(p, $"X{p}", 10m))];

        var r = Ruestrechnung.Rechnen(liste, magazin, 30, ["X10", "X11"]);

        Assert.Equal(9, r.Fehlen);
        Assert.Equal(6, r.Frei);
        Assert.Equal(3, r.Entladen);
        // X10 und X11 braucht der nächste Auftrag: Zuerst gehen die danach.
        Assert.Equal([12, 13, 14], r.Vorschlag);
        Assert.Equal(new Nettobedarf("T-107", Ruestlage.ReichtNicht, 3, 192m, 35m, 157m), r.Zeilen[0]);
        Assert.Equal(new Nettobedarf("T-212", Ruestlage.ReichtNicht, 1, 7.04m, 5m, 2.04m), r.Zeilen[1]);
        Assert.All(r.Zeilen.Skip(2).Take(7), z => Assert.Equal((Ruestlage.Steckt, 0), (z.Lage, z.Fehlen)));
        Assert.All(r.Zeilen.Skip(9), z => Assert.Equal((Ruestlage.Fehlt, 1), (z.Lage, z.Fehlen)));
    }

    [Fact]
    public void Leeres_Magazin_braucht_alles_neu()
    {
        // 192 / 60 = 3,2 → 4; ohne Eingriff eines.
        var r = Ruestrechnung.Rechnen([new("A", 192m, 60m), new("B", null, null)], [], 24, []);

        Assert.Equal([4, 1], r.Zeilen.Select(z => z.Fehlen));
        Assert.All(r.Zeilen, z => Assert.Equal(Ruestlage.Fehlt, z.Lage));
        Assert.Equal((5, 24, 0), (r.Fehlen, r.Frei, r.Entladen));
        Assert.Empty(r.Vorschlag);
    }

    [Theory]
    [InlineData(100, 60, 40, true, 0)] // Zusammen 100: reicht genau.
    [InlineData(101, 60, 40, false, 1)] // Eine Minute zu wenig heißt noch ein Werkzeug.
    [InlineData(221, 60, 40, false, 3)] // 121 offen, 121 / 60 = 2,02 → 3.
    public void Schwesterwerkzeuge_im_Magazin_zaehlen_zusammen(int bedarf, int restA, int restB, bool reicht, int fehlen)
    {
        var z = Assert.Single(Ruestrechnung.Rechnen([new("A", bedarf, 60m)], [Steckt(1, "A", restA), Steckt(9, "A", restB)], 24, []).Zeilen);

        Assert.Equal((reicht ? Ruestlage.Steckt : Ruestlage.ReichtNicht, fehlen, (decimal?)100m), (z.Lage, z.Fehlen, z.Rest));
    }

    [Fact]
    public void Mehrfachbedarf_auf_zwei_Plaetzen_braucht_zwei_auch_wenn_der_Reststand_reicht()
    {
        // 30 min Bedarf, eines mit 50 min steckt, die Liste nennt zwei Plätze: Es fehlt das zweite.
        var z = Assert.Single(Ruestrechnung.Rechnen([new("A", 30m, 60m, 2)], [Steckt(1, "A", 50m)], 24, []).Zeilen);

        Assert.Equal((Ruestlage.ReichtNicht, 1), (z.Lage, z.Fehlen));
    }

    [Fact]
    public void Gesperrtes_und_verschlissenes_zaehlt_nicht_und_geht_zuerst_hinaus()
    {
        // Platz 3 ist verbraucht, das Magazin mit drei Plätzen voll: A fehlt einmal, ein Platz muss frei werden.
        var r = Ruestrechnung.Rechnen([new("A", 30m, 60m), new("B", 10m, 60m)], [Steckt(1, "B", 60m), Steckt(2, "C", 60m), Steckt(3, "A", 60m, verbraucht: true)], 3, []);

        Assert.Equal((Ruestlage.Fehlt, 1), (r.Zeilen[0].Lage, r.Zeilen[0].Fehlen));
        Assert.Equal((0, 1), (r.Frei, r.Entladen));
        Assert.Equal([3], r.Vorschlag);
    }

    [Fact]
    public void Feste_Werkzeuge_und_die_der_Liste_bleiben_stecken()
    {
        var r = Ruestrechnung.Rechnen([new("A", null, null), new("B", null, null), new("C", null, null)], [Steckt(1, "A"), Steckt(2, "TASTER", fest: true), Steckt(3, "X")], 3, []);

        // B und C fehlen, frei ist keiner; hergeben lässt sich nur X.
        Assert.Equal((2, 0, 2), (r.Fehlen, r.Frei, r.Entladen));
        Assert.Equal([3], r.Vorschlag);
    }

    [Fact]
    public void Was_erst_spaeter_dran_ist_geht_vor_dem_Naechsten_hinaus()
    {
        var r = Ruestrechnung.Rechnen([new("A", null, null, 2)], [Steckt(1, "NAECHSTES"), Steckt(2, "SPAETER")], 2, ["NAECHSTES", "SPAETER"]);

        Assert.Equal([2, 1], r.Vorschlag);
    }

    [Fact]
    public void Unbekannter_Reststand_wird_nicht_geraten()
    {
        var z = Assert.Single(Ruestrechnung.Rechnen([new("A", 500m, 60m)], [Steckt(1, "A")], 24, []).Zeilen);

        Assert.Equal(new Nettobedarf("A", Ruestlage.RestUnbekannt, 0, 500m, null, null), z);
        // Eines mit 60, eines unbekannt: Auch die Summe kennt niemand. Nennt die Liste zwei Plätze, fehlt bei einem das zweite.
        Assert.Equal(Ruestlage.RestUnbekannt, Ruestrechnung.Rechnen([new("A", 50m, 60m)], [Steckt(1, "A", 60m), Steckt(2, "A")], 24, []).Zeilen[0].Lage);
        Assert.Equal(new Nettobedarf("A", Ruestlage.ReichtNicht, 1, 50m, null, null), Ruestrechnung.Rechnen([new("A", 50m, 60m, 2)], [Steckt(1, "A")], 24, []).Zeilen[0]);
        // Ohne Eingriff gibt es nichts zu vergleichen: Es steckt.
        Assert.Equal(Ruestlage.Steckt, Ruestrechnung.Rechnen([new("A", null, 60m)], [Steckt(1, "A")], 24, []).Zeilen[0].Lage);
    }

    [Fact]
    public void Reststand_null_zaehlt_wie_verbraucht()
    {
        // Ohne Eingriff: Platz 1 ist leer gefahren, also fehlt eines, und Platz 1 geht zuerst hinaus.
        var r = Ruestrechnung.Rechnen([new("A", null, 60m)], [Steckt(1, "A", 0m), Steckt(2, "X", 60m)], 2, []);
        Assert.Equal((Ruestlage.Fehlt, 1, 1), (r.Zeilen[0].Lage, r.Zeilen[0].Fehlen, r.Entladen));
        Assert.Equal([1], r.Vorschlag);
        // Zwei Plätze, eines leer: 60 reichen für 50, aber das zweite fehlt.
        Assert.Equal((Ruestlage.ReichtNicht, 1), Ruestrechnung.Rechnen([new("A", 50m, 60m, 2)], [Steckt(1, "A", 0m), Steckt(2, "A", 60m)], 24, []).Zeilen.Select(z => (z.Lage, z.Fehlen)).Single());
        // Leer und unbekannt nebeneinander: Das leere zählt nicht, vom anderen weiß niemand, wie lange es hält.
        Assert.Equal((Ruestlage.RestUnbekannt, 0), Ruestrechnung.Rechnen([new("A", 50m, 60m)], [Steckt(1, "A", 0m), Steckt(2, "A")], 24, []).Zeilen.Select(z => (z.Lage, z.Fehlen)).Single());
    }

    [Fact]
    public void Ohne_Standgroesse_fehlt_hoechstens_eines_mehr()
    {
        // 12 Gewinde, Rest 5: 7 offen. Wie viele ein neuer Bohrer schafft, weiß niemand – mindestens einer muss her.
        var z = Assert.Single(Ruestrechnung.Rechnen([new("A", 12m, null)], [Steckt(1, "A", 5m)], 24, []).Zeilen);

        Assert.Equal((Ruestlage.ReichtNicht, 1, (decimal?)7m), (z.Lage, z.Fehlen, z.Offen));
    }

    [Fact]
    public void Ohne_eingerichtetes_Magazin_gibt_es_keinen_Entladevorschlag()
    {
        var r = Ruestrechnung.Rechnen([new("A", null, null)], [], null, []);

        Assert.Equal((1, null, 0), (r.Fehlen, r.Frei, r.Entladen));
    }

    [Fact]
    public void Das_knappste_Teil_bestimmt_wie_viele_sich_bauen_lassen()
    {
        // Messerkopf: 1 Träger von 2, 5 Platten je Werkzeug von 13 → min(2, 2) = 2; mit 9 Platten nur 1; ohne Träger keiner.
        Assert.Equal(2, Ruestrechnung.Montierbar([(1, 2), (5, 13)]));
        Assert.Equal(1, Ruestrechnung.Montierbar([(1, 2), (5, 9)]));
        Assert.Equal(0, Ruestrechnung.Montierbar([(1, 0), (5, 9)]));
        Assert.Equal(0, Ruestrechnung.Montierbar([]));
    }

    [Theory]
    [InlineData("5", 5)]
    [InlineData("T05", 5)]
    [InlineData(" t 12 ", 12)]
    [InlineData("P7", 7)]
    [InlineData("0", null)]
    [InlineData("oben", null)]
    [InlineData("1000", null)]
    [InlineData(null, null)]
    public void Platz_aus_der_Werkzeugliste(string? text, int? platz) => Assert.Equal(platz, Halterregeln.Platz(text));

    [Theory]
    [InlineData("h-00001", "H-00001")]
    [InlineData(" hß00012 ", "H-00012")]
    [InlineData("SF12", "SF12")]
    [InlineData("HALTER", null)]
    [InlineData("H 1", null)]
    [InlineData("-1", null)]
    [InlineData("123456789012345678901", null)]
    [InlineData("", null)]
    public void Kennzeichen_wie_der_Scanner_sie_liefert(string text, string? kennzeichen) => Assert.Equal(kennzeichen, Halterregeln.Kennzeichen(text));

    [Fact]
    public void Zahlendreher_faellt_auf()
    {
        // Soll 125 ± 0,5 und Ø 12 ± 0,02, also Radius 6 ± 0,01.
        Assert.Empty(Halterregeln.Messabweichung(125.5m, 5.99m, 125m, 0.5m, 12m, 0.02m));
        Assert.Equal(["laengeMm"], Halterregeln.Messabweichung(152m, 6m, 125m, 0.5m, 12m, 0.02m).Keys);
        Assert.Equal(["radiusMm"], Halterregeln.Messabweichung(125m, 6.011m, 125m, 0.5m, 12m, 0.02m).Keys);
        // Ohne Toleranz nur Grobes: mehr als 5 mm in der Länge, Durchmesser statt Radius.
        Assert.Empty(Halterregeln.Messabweichung(130m, 6.5m, 125m, null, 12m, null));
        Assert.Equal(["laengeMm", "radiusMm"], Halterregeln.Messabweichung(130.001m, 12m, 125m, null, 12m, null).Keys);
        Assert.Empty(Halterregeln.Messabweichung(999m, 99m, null, null, null, null));
    }

    [Fact]
    public void Mehr_Rest_als_eine_neue_Schneide_hat_faellt_auf()
    {
        Assert.Null(Halterregeln.Restabweichung(45m, 45m, Standgroessenart.Zeit));
        Assert.Equal("Eine neue Schneide hat 45 min. Bitte den Rest nachsehen.", Halterregeln.Restabweichung(45.1m, 45m, Standgroessenart.Zeit));
        // Ohne Standgröße gibt es nichts zu vergleichen.
        Assert.Null(Halterregeln.Restabweichung(99_999m, null, Standgroessenart.Zeit));
        Assert.Null(Halterregeln.Restabweichung(null, 45m, Standgroessenart.Weg));
    }

    [Theory]
    [InlineData(false, false, 20, 3, Entladeziel.Bereit)]
    [InlineData(false, false, null, 3, Entladeziel.Bereit)]
    [InlineData(false, false, 0, 3, Entladeziel.ZumSchleifen)]
    [InlineData(true, false, 0, 3, Entladeziel.ZumSchleifen)]
    [InlineData(true, false, 0, null, Entladeziel.Schrott)]
    [InlineData(true, true, 0, 3, Entladeziel.Zerlegen)]
    public void Vorschlag_fuer_die_Rueckgabe(bool verschlissen, bool schneideFehlt, int? rest, int? nachschliffe, Entladeziel ziel) => Assert.Equal(ziel, Halterregeln.Vorschlag(verschlissen, schneideFehlt, rest, nachschliffe));

    [Fact]
    public void Nur_schneidende_Teile_werden_verbraucht()
    {
        Assert.Equal([Werkzeugart.Halter, Werkzeugart.Drehhalter, Werkzeugart.Traeger, Werkzeugart.Zwischenstueck], Enum.GetValues<Werkzeugart>().Where(a => !Halterregeln.Schneidet(a)).OrderBy(a => a switch { Werkzeugart.Halter => 0, Werkzeugart.Drehhalter => 1, Werkzeugart.Traeger => 2, _ => 3 }));
        Assert.All(Enum.GetValues<Werkzeugart>().Where(Halterregeln.Wechselbar), a => Assert.True(Halterregeln.Schneidet(a)));
    }
}
