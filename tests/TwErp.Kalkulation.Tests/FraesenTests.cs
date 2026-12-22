using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Referenzfälle Fräsen und Bohren, unabhängig von Hand gerechnet (Taschenrechner, π = 3,14159…). Richtwerte Hartmetall:
/// P2 (C45): Plan vc 220 fz 0,15 z 5 ap 2 ae 75 %; Umfang 160/0,06/4/8/30 %; Nut 140/0,04/3/4; Schlichten 180/0,05/4.
/// N1 (Alu): Plan 660/0,225/5/3; Umfang 480/0,09/3/12; Nut 420/0,06/3/6; Schlichten 540/0,075/3. KW (PE): Plan 550/0,375/5/3; Nut 350/0,1/2/6.
/// Schaftfräser: fz und ap gelten für Ø 12, sonst mal Faktor der Fräserklasse. n = vc · 1000 / (π · D), vf = fz · z · n.
/// Rampe beim Eintauchen: ap / tan 3° = 19,081 · ap mit halbem vf. Element-th ist auf 0,0001 min gerundet.
/// </summary>
public class FraesenTests
{
    private static Elementeingabe E(string typ, params (string Name, decimal Wert)[] werte) =>
        new(typ, null, null, werte.ToDictionary(w => w.Name, w => (decimal?)w.Wert));

    private static Detailkopf Kopf(string gruppe, decimal? l = null, decimal? b = null, decimal? h = null, int? teile = null, int? zuschnitte = null, string? spannmittel = null) =>
        Zerspanungskopf.Neu(gruppe, "HM") with
        {
            Werte = new Dictionary<string, decimal?> { ["rohteilLMm"] = l, ["rohteilBMm"] = b, ["rohteilHMm"] = h, ["teileJeZuschnitt"] = teile, ["zuschnitteJeAufspannung"] = zuschnitte },
            Auswahl = new Dictionary<string, string?> { ["werkstoffgruppe"] = gruppe, ["schneidstoff"] = "HM", ["spannmittel"] = spannmittel },
        };

    private static Detailergebnis Alles(Detailkopf kopf, IReadOnlyList<Elementeingabe> elemente, Maschinendaten? m = null, decimal? wechselS = 20m, string technologie = "fraesen") =>
        Detailrechner.Berechne(new Detailauftrag(kopf, [new Aufspannung(null, wechselS, 0m, elemente)], Technologie: technologie, Regelwerk: 1), m);

    private static Elementergebnis Rechne(Detailkopf kopf, Elementeingabe e, Maschinendaten? m = null)
    {
        var r = Alles(kopf, [e], m).Elemente.Single();
        Assert.True(r.Rechenbar, string.Join(" ", r.Meldungen.Select(x => x.Text)));
        return r;
    }

    private static Maschinendaten Maschine(int? n = null, decimal? kw = null, int? vf = null, Arbeitsraum? raum = null) => new(n, kw, null, "Arbeitsplatz F", VorschubMaxMmMin: vf, Arbeitsraum: raum);

    // ---- Planfräsen ----

    [Fact]
    public void Planfraesen_Rohteil_200_x_80_zwei_Bahnen()
    {
        // D 63: n = 220 000 / (π · 63) = 1.111,56; vf = 0,15 · 5 · 1.111,56 = 833,67; ae = 0,75 · 63 = 47,25 → ⌈80 / 47,25⌉ = 2 Bahnen
        // Weg = 2 · (200 + 63 + 5) + 1 · 47,25 = 583,25; Abtrag 1 / ap 2 → 1 Zustellung; th = 583,25 / 833,67 = 0,6996
        var r = Rechne(Kopf("P2", 200m, 80m), E("planfraesen"));

        Assert.Equal((0.6996m, 1, "Planfräser Ø63"), (r.ThMin, r.Schnitte, r.Werkzeug));
        Assert.Contains("Weg je Zustellung = Bahnen · (Länge + Ø + lz) + (Bahnen − 1) · ae = 2 · (200 + 63 + 5) + 1 · 47,25 = 583,25 mm", r.Rechenweg);
        // Laufrichtung folgt der langen Seite, egal wie das Rohteil eingetragen ist.
        Assert.Equal(0.6996m, Rechne(Kopf("P2", 80m, 200m), E("planfraesen")).ThMin);
    }

    [Fact]
    public void Planfraesen_mit_Schlichten_ist_eine_Zustellung_mehr()
    {
        // N1, D 50: n = 660 000 / (π · 50) = 4.201,69; vf = 0,225 · 5 · n = 4.726,90; ae 37,5 → ⌈40 / 37,5⌉ = 2 Bahnen
        // Weg = 2 · (300 + 50 + 5) + 37,5 = 747,5; Schruppen 4,5 / ap 3 → 2, Schlichten 1 → 3; th = 747,5 · 3 / 4.726,90 = 0,4744
        var r = Rechne(Kopf("N1"), E("planfraesen", ("laenge", 300m), ("breite", 40m), ("aufmass", 5m), ("aufmassSchlichten", 0.5m), ("dFraeser", 50m)));

        Assert.Equal((0.4744m, 3, 0.1m), (r.ThMin, r.Schnitte, r.TnMin));
    }

    [Fact]
    public void Planfraesen_des_Zuschnitts_verteilt_sich_auf_die_Teile_daraus()
    {
        // KW, D 63: n = 550 000 / (π · 63) = 2.778,90; vf = 0,375 · 5 · n = 5.210,43; ⌈200 / 47,25⌉ = 5 Bahnen
        // Weg = 5 · (520 + 63 + 5) + 4 · 47,25 = 3.129; th = 3.129 / 5.210,43 = 0,60053 je Zuschnitt, / 4 Teile = 0,1501; tn = 2 s / 4 = 0,0083
        var kopf = Kopf("KW", 520m, 200m, 22m, teile: 4);
        var r = Rechne(kopf, E("planfraesen"));
        Assert.Equal((0.1501m, 0.0083m), (r.ThMin, r.TnMin));
        Assert.Contains("einmal für 4 Teile je Zuschnitt: th je Teil = 0,6005 / 4 = 0,1501 min", r.Rechenweg);

        // Maße des Teils: je Teil gerechnet; ausdrücklich für den Zuschnitt: geteilt.
        var jeTeil = Rechne(kopf, E("planfraesen", ("laenge", 500m), ("breite", 40m)));
        var geteilt = Rechne(kopf, E("planfraesen", ("laenge", 500m), ("breite", 40m), ("jeZuschnitt", 1m)));
        Assert.Equal(Math.Round(jeTeil.ThMin / 4m, 3), Math.Round(geteilt.ThMin, 3));
        // Nur ein Maß von Hand ist mehrdeutig: je Teil (sichere Seite) mit Hinweis.
        Assert.Contains(Rechne(kopf, E("planfraesen", ("breite", 40m))).Meldungen, m => m.Parameter == "breite" && m.Schwere == Schwere.Warnung);
    }

    // ---- Schulter und Kontur ----

    [Fact]
    public void Schulter_5_breit_10_tief_mit_geschlichteter_Wand()
    {
        // P2, D 12: ae = 3,6 → ⌈4,8 / 3,6⌉ = 2 seitlich; ⌈10 / 8⌉ = 2 tief → 4 Schnitte; Weg = 100 + 12 + 5 = 117
        // n = 160 000 / (π · 12) = 4.244,13; vf = 0,06 · 4 · n = 1.018,59; th = 117 · 4 / 1.018,59 = 0,45946
        // Wand: n = 4.774,65; vf = 0,05 · 4 · n = 954,93; ⌈10 / 18⌉ = 1 Umlauf; 117 / 954,93 = 0,12252 → 0,5820 min, 5 Schnitte
        var r = Rechne(Kopf("P2"), E("schulterfraesen", ("laenge", 100m), ("breite", 5m), ("tiefe", 10m)));

        Assert.Equal((0.5820m, 5, "Schaftfräser Ø12"), (r.ThMin, r.Schnitte, r.Werkzeug));
        Assert.Empty(r.Meldungen);
    }

    [Fact]
    public void Schulter_mit_Fraeser_20_nutzt_die_Fraeserklasse()
    {
        // N1, D 20: Faktor 1,6 → fz 0,144, ap 19,2; ae = 6 → ⌈12 / 6⌉ = 2; ⌈30 / 19,2⌉ = 2 → 4 Schnitte; Weg = 250 + 20 + 5 = 275
        // n = 480 000 / (π · 20) = 7.639,44; vf = 0,144 · 3 · n = 3.300,24; th = 275 · 4 / 3.300,24 = 0,3333
        var r = Rechne(Kopf("N1", 250m), E("schulterfraesen", ("breite", 12m), ("tiefe", 30m), ("dFraeser", 20m), ("aufmassSchlichten", 0m)));

        Assert.Equal((0.3333m, 4), (r.ThMin, r.Schnitte));
        Assert.Contains("Faktor fz = 1,6 (Fräserklassen bis 20 mm, Richtwert)", r.Rechenweg);
    }

    [Fact]
    public void Kontur_um_das_Rohteil_laeuft_auf_der_Mittelpunktbahn()
    {
        // N1, D 12: Umfang 2 · (200 + 80) = 560; Weg = 560 + π · 12 + 10 = 607,70; seitlich ⌈1,8 / 3,6⌉ = 1; Tiefe ⌈15 / 12⌉ = 2
        // n = 12.732,40; vf = 0,09 · 3 · n = 3.437,75; 607,70 · 2 / 3.437,75 = 0,35355
        // Wand: n = 14.323,94; vf = 0,075 · 3 · n = 3.222,89; ⌈15 / 18⌉ = 1; 607,70 / 3.222,89 = 0,18856 → 0,5421 min
        var r = Rechne(Kopf("N1", 200m, 80m, 15m), E("konturfraesen"));

        Assert.Equal((0.5421m, 3), (r.ThMin, r.Schnitte));
    }

    [Fact]
    public void Trennschnitt_aus_dem_Vollen_mit_Eintauchen()
    {
        // KW, D 12, Nutwerte: ap 6 → ⌈20 / 6⌉ = 4 Umläufe; Weg = 1.080 + π · 12 + 10 = 1.127,70; n = 9.284,04; vf = 0,1 · 2 · n = 1.856,81
        // 1.127,70 · 4 / 1.856,81 = 2,42933; Rampe 5 · 19,081 = 95,405; 95,405 · 4 / 928,40 = 0,41105 → 2,8404 min
        var r = Rechne(Kopf("KW", 520m, 200m, 20m, teile: 4), E("konturfraesen", ("laenge", 1080m), ("trennschnitt", 1m), ("aufmassSchlichten", 0m)));

        Assert.Equal((2.8404m, 4), (r.ThMin, r.Schnitte));
    }

    [Fact]
    public void Innenkontur_ohne_Schlichten_und_fehlende_Laenge_bei_mehreren_Teilen()
    {
        // P2, D 12: Weg = 200 + 10 = 210; ⌈2 / 3,6⌉ = 1, ⌈8 / 8⌉ = 1; 210 / 1.018,59 = 0,2062
        Assert.Equal(0.2062m, Rechne(Kopf("P2"), E("konturfraesen", ("laenge", 200m), ("tiefe", 8m), ("innen", 1m), ("aufmassSchlichten", 0m))).ThMin);

        // Der Umfang des Zuschnitts ist nicht der Umfang eines Teils: nicht raten, sondern nachfragen.
        var e = Alles(Kopf("KW", 520m, 200m, 20m, teile: 4), [E("konturfraesen"), E("kantenfase")]);
        Assert.False(e.Rechenbar);
        Assert.All(e.Elemente, x => Assert.Contains(x.Meldungen, m => m.Parameter == "laenge" && m.Text.Contains("für ein Teil", StringComparison.Ordinal)));
    }

    // ---- Tasche ----

    [Fact]
    public void Tasche_60_x_40_x_10_ueber_das_Zeitspanvolumen()
    {
        // N1: Fräser ≤ 0,6 · 40 = 24 → Ø 20 (Faktor 1,6): n = 7.639,44; vf = 3.300,24; ae = 6; ap = 9,8 (⌈9,8 / 19,2⌉ = 1)
        // V = 59,6 · 39,6 · 9,8 / 1000 = 23,1296 cm³; Q = 6 · 9,8 · 3,30024 = 194,054 cm³/min; V / Q = 0,11919; Rampe 186,99 / 1.650,12 = 0,11332
        // Schlichten: n = 8.594,37; vf = 0,075 · 1,6 · 3 · n = 3.093,97; Wand 200 / vf = 0,06464; Boden 2.400 / (12 · vf) = 0,06464
        // Summe 0,3618 min; 1 Zustellung + 1 Umlauf + Boden = 3 Schnitte
        var r = Rechne(Kopf("N1"), E("tasche", ("laenge", 60m), ("breite", 40m), ("tiefe", 10m)));

        Assert.Equal((0.3618m, 3, "Schaftfräser Ø20"), (r.ThMin, r.Schnitte, r.Werkzeug));
        Assert.Contains(r.Rechenweg, z => z.StartsWith("V = 59,6 · 39,6 · 9,8 / 1000 = 23,13 cm³", StringComparison.Ordinal));
    }

    [Fact]
    public void Tasche_geschruppt_mit_zwei_Zustellungen()
    {
        // P2, D 12: vf 1.018,59; ⌈12 / 8⌉ = 2 → ap 6; V = 50 · 30 · 12 / 1000 = 18; Q = 3,6 · 6 · 1,01859 = 22,0016; V / Q = 0,81812
        // Rampe 6 · 19,081 = 114,486; · 2 / 509,30 = 0,44959 → 1,2677 min
        var r = Rechne(Kopf("P2"), E("tasche", ("laenge", 50m), ("breite", 30m), ("tiefe", 12m), ("aufmassSchlichten", 0m), ("dFraeser", 12m)));

        Assert.Equal((1.2677m, 2), (r.ThMin, r.Schnitte));
    }

    [Fact]
    public void Kreistasche_30_und_20()
    {
        // N1, Ø 30 × 8: Fräser ≤ 18 → Ø 16 (1,3): n = 9.549,30; vf = 0,117 · 3 · n = 3.351,80; V = π / 4 · 900 · 8 / 1000 = 5,65487; Q = 4,8 · 8 · 3,3518 = 128,709
        // 0,04394 + Rampe 152,648 / 1.675,90 = 0,09108 → 0,1350
        Assert.Equal(0.1350m, Rechne(Kopf("N1"), E("kreistasche", ("d", 30m), ("tiefe", 8m), ("aufmassSchlichten", 0m))).ThMin);

        // P2, Ø 20 × 5, Fräser 10 (0,85): n = 5.092,96; vf = 0,051 · 4 · n = 1.038,96; V = π / 4 · 19,6² · 4,8 / 1000 = 1,44825; Q = 3 · 4,8 · vf = 14,961 → 0,09680
        // Rampe 91,589 / 519,48 = 0,17631; Schlichten vf = 0,0425 · 4 · 5.729,58 = 974,03: Wand 62,832 / vf = 0,06451, Boden 314,159 / (6 · vf) = 0,05376 → 0,3914
        Assert.Equal(0.3914m, Rechne(Kopf("P2"), E("kreistasche", ("d", 20m), ("tiefe", 5m), ("dFraeser", 10m))).ThMin);
    }

    [Fact]
    public void Fraeser_muss_in_Tasche_und_Nut_passen()
    {
        static Meldung Fehler(Elementeingabe e) => Alles(Kopf("P2"), [e]).Elemente.Single().Meldungen.Single(m => m.Schwere == Schwere.Fehler);
        Assert.Contains("passt nicht in die Tasche", Fehler(E("tasche", ("laenge", 50m), ("breite", 12m), ("tiefe", 5m), ("dFraeser", 12m))).Text, StringComparison.Ordinal);
        Assert.Contains("Kein üblicher Fräser", Fehler(E("kreistasche", ("d", 4m), ("tiefe", 5m))).Text, StringComparison.Ordinal);
        Assert.Contains("breiter als die Nut", Fehler(E("nutfraesen", ("laenge", 50m), ("breite", 8m), ("tiefe", 5m), ("dFraeser", 10m))).Text, StringComparison.Ordinal);
        Assert.Contains("mindestens so lang", Fehler(E("nutfraesen", ("laenge", 5m), ("breite", 8m), ("tiefe", 5m), ("geschlossen", 1m))).Text, StringComparison.Ordinal);
        Assert.Equal("ae 20 mm ist größer als der Fräser-Ø 12 mm.", Fehler(E("schulterfraesen", ("laenge", 50m), ("breite", 8m), ("tiefe", 5m), ("ae", 20m))).Text);
    }

    // ---- Nut ----

    [Fact]
    public void Nut_offen_10_breit()
    {
        // P2, D 10 (0,85): n = 140 000 / (π · 10) = 4.456,34; vf = 0,034 · 3 · n = 454,55; ap 3,4 → ⌈6 / 3,4⌉ = 2; Weg = 100 + 10 + 5 = 115
        // th = 115 · 2 / 454,55 = 0,5060
        var r = Rechne(Kopf("P2", 100m), E("nutfraesen", ("breite", 10m), ("tiefe", 6m)));

        Assert.Equal((0.5060m, 2, "Schaftfräser Ø10"), (r.ThMin, r.Schnitte, r.Werkzeug));
    }

    [Fact]
    public void Passfedernut_geschlossen_mit_Rampe_und_breite_Nut_mit_Flanken()
    {
        // N1, 40 × 8 × 4, D 8 (0,65): n = 16.711,27; vf = 0,039 · 3 · n = 1.955,22; ap 3,9 → 2 Zustellungen à 2; Weg = 40 − 8 = 32
        // 64 / 1.955,22 = 0,03273; Rampe 38,162 · 2 / 977,61 = 0,07807 → 0,1108
        Assert.Equal(0.1108m, Rechne(Kopf("N1"), E("nutfraesen", ("laenge", 40m), ("breite", 8m), ("tiefe", 4m), ("geschlossen", 1m))).ThMin);

        // P2, 100 × 25 × 5, D 16 (1,3), Flanken 0,5: ⌈24 / 16⌉ = 2 Bahnen; Weg 121; vf = 0,052 · 3 · 2.785,21 = 434,49; 242 / 434,49 = 0,55697
        // Flanken 2 · 121 mit vf = 0,065 · 4 · 3.580,99 = 931,06: 0,25992 → 0,8169
        var breit = Rechne(Kopf("P2"), E("nutfraesen", ("laenge", 100m), ("breite", 25m), ("tiefe", 5m), ("dFraeser", 16m), ("aufmassSchlichten", 0.5m)));
        Assert.Equal((0.8169m, 3), (breit.ThMin, breit.Schnitte));
    }

    // ---- Kanten, Schwenken ----

    [Fact]
    public void Kanten_fasen_mit_Schlichtwerten()
    {
        // N1, D 10 (0,85): n = 17.188,73; vf = 0,06375 · 3 · n = 3.287,35; Umfang 560 + 5 = 565 → 0,1719
        Assert.Equal(0.1719m, Rechne(Kopf("N1", 200m, 80m), E("kantenfase")).ThMin);
        // P2, D 6 (0,5): n = 9.549,30; vf = 0,025 · 4 · n = 954,93; 305 / vf = 0,3194; Anzahl 2 → 0,6388 (ungerundet 0,63879)
        Assert.Equal(0.6388m, Rechne(Kopf("P2"), E("kantenfase", ("laenge", 300m), ("dFraeser", 6m), ("breite", 1m), ("anzahl", 2m))).ThMin);
    }

    [Fact]
    public void Anstellen_ist_Nebenzeit_je_Aufspannung()
    {
        var kopf = Kopf("N1", teile: 2, zuschnitte: 2).MitAuswahl("achsen", "3+2");
        // 3 Schwenkungen · 4 s (Richtwert) = 12 s = 0,2 min, auf 4 Teile je Aufspannung = 0,05 min
        var r = Rechne(kopf, E("anstellen", ("anzahl", 3m)));
        Assert.Equal((0m, 0.05m, 0), (r.ThMin, r.TnMin, r.Schnitte));
        Assert.Empty(r.Meldungen);
        // 2 · 6 s Eingabe, ein Teil: 0,2 min; ohne „3+2“ im Kopf ein Hinweis
        var drei = Rechne(Kopf("N1"), E("anstellen", ("anzahl", 2m), ("zeit", 6m)));
        Assert.Equal(0.2m, drei.TnMin);
        Assert.Contains(drei.Meldungen, m => m.Text.Contains("3+2", StringComparison.Ordinal));
        // Umgekehrt: angestellt gewählt, aber nirgends geschwenkt.
        Assert.Contains(Alles(kopf, [E("planzeit", ("zeitJeStueck", 1m))]).Meldungen, m => m.Parameter == "achsen");
    }

    // ---- Bohren, Senken, Reiben, Gewinde: dieselben Elemente wie beim Drehen ----

    [Theory]
    // N1: vc 240, f = 0,24 · √0,9 = 0,228; n = 8.488,26; Weg 15 + 2,7 + 2 = 19,7; · 4 / (n · f) = 0,0407
    [InlineData("N1", "bohren", 9, 15, 4, true, 0.0407)]
    // KW: vc 120, f = 0,16 · √0,66 = 0,130; n = 5.787,45; Weg 20 + 1,98 + 2 = 23,98; · 6 / (n · f) = 0,1912
    [InlineData("KW", "bohren", 6.6, 20, 6, true, 0.1912)]
    // N1: vc 180, f = 0,12 · √1,2 = 0,131; n = 4.774,65; (1,5 + 1) · 4 / (n · f) = 0,0160
    [InlineData("N1", "senken", 12, 1.5, 4, false, 0.0160)]
    // P2: vc 60, f = 0,1 · √0,9 = 0,095; n = 2.122,07; (1 + 1) · 2 / (n · f) = 0,0198
    [InlineData("P2", "senken", 9, 1, 2, false, 0.0198)]
    // N1: vc 45, f 0,24; n = 1.432,39; (15 + 2) / (n · f) = 0,0495 (0,04945)
    [InlineData("N1", "reiben", 10, 15, 1, false, 0.0495)]
    // P2: vc 15, f = 0,2 · √0,8 = 0,179; n = 596,83; (20 + 2) · 2 / (n · f) = 0,4119
    [InlineData("P2", "reiben", 8, 20, 2, false, 0.4119)]
    // N1 M6: vc 75; n = 3.978,87; 2 · (12 + 2) · 4 / (n · 1) = 0,0281 (0,02815)
    [InlineData("N1", "gewindebohren", 6, 12, 4, false, 0.0281)]
    // P2 M8: vc 25; n = 994,72; 2 · (15 + 2) / (n · 1,25) = 0,0273
    [InlineData("P2", "gewindebohren", 8, 15, 1, false, 0.0273)]
    // N1 M6 geformt: vc 120; n = 6.366,20; 112 / n = 0,0176
    [InlineData("N1", "gewindeformen", 6, 12, 4, false, 0.0176)]
    // P2 M8 geformt: vc 40; n = 1.591,55; 34 / (n · 1,25) = 0,0171
    [InlineData("P2", "gewindeformen", 8, 15, 1, false, 0.0171)]
    public void Bohrelemente_rechnen_beim_Fraesen_und_Bohren_gleich(string gruppe, string typ, double d, double tiefe, int anzahl, bool durchgang, double th)
    {
        List<(string, decimal)> werte = [("d", (decimal)d), ("tiefe", (decimal)tiefe), ("anzahl", anzahl)];
        if (durchgang)
        {
            werte.Add(("durchgang", 1m));
        }
        var e = E(typ, [.. werte]);
        var fraesen = Rechne(Kopf(gruppe), e);
        var bohren = Alles(Kopf(gruppe), [e], technologie: "bohren").Elemente.Single();

        Assert.Equal(((decimal)th, anzahl), (fraesen.ThMin, fraesen.Schnitte));
        Assert.Equal((fraesen.ThMin, fraesen.TnMin, fraesen.Werkzeug), (bohren.ThMin, bohren.TnMin, bohren.Werkzeug));
        Assert.Equal(fraesen.Rechenweg, bohren.Rechenweg);
    }

    [Fact]
    public void Planzeit_gilt_je_Teil_auch_bei_mehreren_Teilen_je_Aufspannung()
    {
        // Entgraten 0,25 min je Teil; Messen 0,5 min · 2 Merkmale / jedes 5. Teil = 0,2 min; Erstteil 10 min je Los
        var kopf = Kopf("KW", teile: 4);
        Assert.Equal(0.25m, Rechne(kopf, E("planzeit", ("zeitJeStueck", 0.25m))).TnMin);
        var messen = Rechne(kopf, E("planzeit", ("zeitJeStueck", 0.5m), ("anzahl", 2m), ("haeufigkeit", 5m), ("zeitJeLos", 10m)));
        Assert.Equal((0.2m, 10m), (messen.TnMin, messen.TrAnteilMin));
    }

    // ---- Grenzen der Maschine ----

    [Fact]
    public void Drehzahl_Vorschub_und_Leistung_begrenzen_mit_Hinweis()
    {
        // Passfedernut wie oben, n max 10.000 statt 16.711: vf = 0,039 · 3 · 10.000 = 1.170; 64 / 1.170 + 76,324 / 585 = 0,1852
        var nut = E("nutfraesen", ("laenge", 40m), ("breite", 8m), ("tiefe", 4m), ("geschlossen", 1m));
        var n = Rechne(Kopf("N1"), nut, Maschine(n: 10_000));
        Assert.Equal(0.1852m, n.ThMin);
        Assert.Contains(n.Meldungen, m => m.Parameter == Elementrechnung.NMax);

        // Planfräsen Zuschnitt wie oben: vf 5.210 begrenzt auf 4.000: 3.129 / 4.000 / 4 = 0,1956
        var plan = Rechne(Kopf("KW", 520m, 200m, 22m, teile: 4), E("planfraesen"), Maschine(vf: 4_000));
        Assert.Equal(0.1956m, plan.ThMin);
        Assert.Equal("Vorschub 5.210 mm/min über dem größten Vorschub 4.000 mm/min: gerechnet mit 4.000 mm/min.", Assert.Single(plan.Meldungen).Text);

        // Schulter P2, D 20, 6 × 12,8: vf = 0,096 · 4 · 2.546,48 = 977,85; Q = 6 · 12,8 · vf / 1000 = 75,10; P = 75,10 · 2.100 / (60.000 · 0,8) = 3,286 kW
        // Antrieb 2 kW: vf = 977,85 · 2 / 3,286 = 595,24; th = (200 + 20 + 5) / 595,24 = 0,3780 (ohne Grenze 0,2301)
        var schulter = E("schulterfraesen", ("laenge", 200m), ("breite", 6m), ("tiefe", 12.8m), ("dFraeser", 20m), ("aufmassSchlichten", 0m));
        Assert.Equal(0.2301m, Rechne(Kopf("P2"), schulter).ThMin);
        var p = Rechne(Kopf("P2"), schulter, Maschine(kw: 2m));
        Assert.Equal(0.3780m, p.ThMin);
        Assert.Contains("kleineres ap wählen (etwa 7,8 mm)", Assert.Single(p.Meldungen).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Bohrvorschub_wird_ebenfalls_begrenzt()
    {
        // N1 Ø 9: n · f = 8.488,26 · 0,228 = 1.935,3 mm/min, begrenzt auf 1.000: 19,7 · 4 / 1.000 = 0,0788
        var r = Rechne(Kopf("N1"), E("bohren", ("d", 9m), ("tiefe", 15m), ("durchgang", 1m), ("anzahl", 4m)), Maschine(vf: 1_000));
        Assert.Equal(0.0788m, r.ThMin);
        Assert.Contains(r.Meldungen, m => m.Text.Contains("1.935 mm/min", StringComparison.Ordinal));
    }

    [Fact]
    public void Arbeitsraum_und_Vakuumplatte_geben_Hinweise_und_sperren_nicht()
    {
        var m = Maschine(raum: new Arbeitsraum(800, 600, 500, 600, 400));
        IReadOnlyList<string> Hinweise(Detailkopf k)
        {
            var e = Alles(k, [E("planzeit", ("zeitJeStueck", 1m))], m);
            Assert.True(e.Rechenbar);
            Assert.All(e.Meldungen, x => Assert.Equal(Schwere.Warnung, x.Schwere));
            return [.. e.Meldungen.Select(x => x.Parameter!)];
        }
        // Gedreht (Y lang) passt es auch; zwei Zuschnitte 520 × 200 = 208.000 mm² ≤ 240.000, drei = 312.000 nicht mehr auf die Platte
        Assert.Empty(Hinweise(Kopf("KW", 200m, 520m, 20m, zuschnitte: 2, spannmittel: "VP")));
        Assert.Equal(["zuschnitteJeAufspannung"], Hinweise(Kopf("KW", 520m, 200m, 20m, zuschnitte: 3, spannmittel: "VP")));
        // Ohne Vakuumplatte zählt nur der Arbeitsraum (480.000 mm²).
        Assert.Empty(Hinweise(Kopf("KW", 520m, 200m, 20m, zuschnitte: 3, spannmittel: "SB")));
        Assert.Equal(["rohteilLMm", "rohteilHMm"], Hinweise(Kopf("KW", 900m, 200m, 510m, spannmittel: "SB")));
        Assert.Equal(["rohteilLMm"], Hinweise(Kopf("KW", 500m, 450m, 20m, spannmittel: "VP")));
    }

    // ---- Aufspannung: Werkstück- und Werkzeugwechsel verteilt ----

    [Fact]
    public void Vier_Teile_je_Zuschnitt_teilen_sich_Werkstueck_und_Werkzeugwechsel()
    {
        // Trennschnitt 2,8404 (4 Schnitte) und 6 Bohrungen 0,1912: th 3,0316; tn 10 · 2 s = 0,3333
        // Vakuumplatte 25 s / 60 / 4 = 0,1042; 2 Werkzeugwechsel · 5 s / 60 / 4 = 0,0417 → te = 3,5108 · 1,1 = 3,86; tr = 30 + 2 · 5 = 40
        var e = Alles(Kopf("KW", 520m, 200m, 20m, teile: 4, spannmittel: "VP"),
            [E("konturfraesen", ("laenge", 1080m), ("trennschnitt", 1m), ("aufmassSchlichten", 0m)), E("bohren", ("d", 6.6m), ("tiefe", 20m), ("durchgang", 1m), ("anzahl", 6m))], wechselS: null);

        Assert.True(e.Rechenbar);
        Assert.Equal((3.0316m, 0.1042m, 0.0417m, 3.86m, 40m), (e.ThMin, e.WerkstueckwechselMin, e.WerkzeugwechselMin, e.TeMin, e.TrMin));
        Assert.Equal("Teile je Aufspannung = Zuschnitte je Aufspannung · Teile je Zuschnitt = 1 · 4 = 4; Werkstück- und Werkzeugwechsel verteilen sich darauf", e.Rechenweg[0]);
        Assert.Contains("Aufspannung 1: Werkstückwechsel (Spannen und Entnehmen) = 25 s (Vorgabe Richtwert Vakuumplatte) / 4 Teile = 0,104 min", e.Rechenweg);
        Assert.Contains(e.VerwendeteRichtwerte, z => z.Tabelle == "nebenzeiten" && z.Schluessel[0] == "Vakuumplatte");
        Assert.Null(e.Bedienanteil);
    }

    [Fact]
    public void Werkstueckwechsel_Eingabe_vor_Arbeitsplatz_vor_Spannmittel()
    {
        var kopf = Kopf("N1", zuschnitte: 3, spannmittel: "SB");
        IReadOnlyList<Elementeingabe> nichts = [E("planzeit", ("zeitJeStueck", 1m))];
        var platz = Maschinendaten.Keine with { Herkunft = "Arbeitsplatz F", Vorgaben = new Arbeitsplatzvorgaben(WerkstueckwechselS: 40m) };
        // Vorgaben gelten je Zuschnitt: 3 · 30 s auf 3 Teile = 0,5 min; Arbeitsplatz 3 · 40 s / 3 = 0,6667; Eingabe 60 s für alle / 3 = 0,3333
        Assert.Equal(0.5m, Alles(kopf, nichts, wechselS: null).WerkstueckwechselMin);
        var amPlatz = Alles(kopf, nichts, platz, wechselS: null);
        Assert.Equal(0.6667m, amPlatz.WerkstueckwechselMin);
        Assert.Equal((120m, "Arbeitsplatz F, 40 s · 3 Zuschnitte"), amPlatz.Vorgaben.Where(v => v.Feld == "werkstueckwechselS").Select(v => (v.Wert!.Value, v.Herkunft)).Single());
        Assert.Equal(0.3333m, Alles(kopf, nichts, platz, wechselS: 60m).WerkstueckwechselMin);
        // Ohne jede Quelle bleibt es ein Pflichtfeld.
        var ohne = Alles(Kopf("N1"), nichts, wechselS: null);
        Assert.StartsWith("Aufspannung 1: Werkstückwechsel je Aufspannung fehlt", ohne.Meldungen.Single(m => m.Schwere == Schwere.Fehler).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Bohren_nach_Anriss_hat_Positionierzeit_und_Handwechsel_als_Richtwert()
    {
        // KW Ø 6,6 × 20, 6 Bohrungen th 0,1912; dazu Senken Ø 12 × 1 (vc 90, f 0,088, n 2.387,32): 2 · 6 / (n · f) = 0,0571
        // Anriss 15 s · 12 = 3 min; 2 Werkzeugwechsel · 15 s = 0,5 min; Schraubstock 0,5 min → te = (0,2483 + 4,0) · 1,1 = 4,67
        var kopf = Kopf("KW", spannmittel: "SB").MitAuswahl("positionierart", "AR");
        IReadOnlyList<Elementeingabe> elemente = [E("bohren", ("d", 6.6m), ("tiefe", 20m), ("durchgang", 1m), ("anzahl", 6m)), E("senken", ("d", 12m), ("tiefe", 1m), ("anzahl", 6m))];
        var e = Alles(kopf, elemente, wechselS: null, technologie: "bohren");

        Assert.Equal((0.2483m, 4m, 0.5m, 4.67m), (e.ThMin, e.TnMin, e.WerkzeugwechselMin, e.TeMin));
        Assert.Equal("Richtwert Positionieren nach Anriss", e.Vorgaben.Single(v => v.Feld == "nebenzeitJeSchnittS").Herkunft);
        // CNC: 2 s je Bohrung, Wechselzeit vom Arbeitsplatz bzw. Standard 5 s
        var cnc = Alles(kopf.MitAuswahl("positionierart", "KT"), elemente, wechselS: null, technologie: "bohren");
        Assert.Equal((0.1667m, 1.0667m), (cnc.WerkzeugwechselMin, cnc.TnMin));
        // Übersteuert: Der Vorschlag bleibt sichtbar.
        var eigen = Alles(kopf with { NebenzeitJeSchnittS = 8m }, elemente, wechselS: null, technologie: "bohren").Vorgaben.Single(v => v.Feld == "nebenzeitJeSchnittS");
        Assert.Equal((8m, "Eingabe", 15m, "Richtwert Positionieren nach Anriss"), (eigen.Wert, eigen.Herkunft, eigen.VorgabeWert, eigen.VorgabeHerkunft));
    }

    // ---- Praxisteile ----

    /// <summary>
    /// Halteplatte EN AW-6082, 200 × 80 × 15 aus Sägezuschnitt 205 × 85 × 18, 4 Bohrungen Ø 9, zwei Aufspannungen im Schraubstock, Maschine 12.000 1/min, 4 s.
    /// Von Hand: Planen 593,25 / 3.751,51 = 0,1581 (zweimal); Kontur 607,70 · 2 / 3.240 + 607,70 / 2.700 = 0,6002; Bohren 21,2 · 4 / 1.935,3 = 0,0438;
    /// Fasen 565 / 2.295 = 0,2462 (zweimal) → th 1,4526; tn 11 Schnitte · 2 s = 0,3667 (je Element gerundet 0,3665), 6 Werkzeugwechsel · 4 s = 0,4, Spannen 2 · 30 s = 1,0
    /// → te = 3,2191 · 1,1 = 3,54; tr = 30 + 4 · 5 = 50. Plausibel: unter 1,5 min Schnitt, Spannen und Wechsel bestimmen das Teil (Praxis etwa 3–6 min).
    /// </summary>
    [Fact]
    public void Praxisteil_Halteplatte_Aluminium()
    {
        var m = Maschinendaten.Keine with { DrehzahlMax = 12_000, LeistungKw = 22m, WerkzeugwechselS = 4m, Herkunft = "Arbeitsplatz F" };
        var plan = E("planfraesen", ("aufmass", 1.5m));
        var fase = E("kantenfase", ("laenge", 560m));
        var auftrag = new Detailauftrag(Kopf("N1", 205m, 85m, 18m, spannmittel: "SB"),
        [
            new Aufspannung(null, null, 0m, [plan, E("konturfraesen", ("laenge", 560m), ("tiefe", 16m), ("aufmass", 2.5m)), E("bohren", ("d", 9m), ("tiefe", 16.5m), ("durchgang", 1m), ("anzahl", 4m)), fase]),
            new Aufspannung(null, null, 0m, [plan, fase]),
        ], Technologie: "fraesen", Regelwerk: 1);
        var e = Detailrechner.Berechne(auftrag, m);

        Assert.True(e.Rechenbar);
        Assert.Equal([0.1581m, 0.6002m, 0.0438m, 0.2462m, 0.1581m, 0.2462m], e.Elemente.Select(x => x.ThMin));
        Assert.Equal((1.4526m, 6, 0.4m, 1m, 4), (e.ThMin, e.Werkzeugwechsel, e.WerkzeugwechselMin, e.WerkstueckwechselMin, e.Werkzeuge));
        Assert.Equal((3.54m, 50m), (e.TeMin, e.TrMin));
    }

    /// <summary>
    /// Gleitleiste PE 1000, 500 × 40 × 20, vier aus dem Zuschnitt 520 × 200 × 22 auf der Vakuumplatte, je 6 Bohrungen Ø 6,6.
    /// Von Hand: Planen 0,1501 je Teil; Trennen 1.127,70 · 4 / 1.856,81 + 95,405 · 4 / 928,40 + Wand 1.127,70 · 2 / 2.984,16 = 3,5962; Bohren 0,1912;
    /// Entgraten 1.085 / 2.550 = 0,4255 → th 4,3630; tn 0,0083 + 0,2 + 0,2 + 0,0333 = 0,4416; Wechsel 4 · 4 s / 4 = 0,0667; Vakuum 25 s / 4 = 0,1042 → te 5,47.
    /// Plausibel: rund 1,1 m Trennschnitt in vier Zustellungen und zwei Schlichtumläufen, das sind etwa 6,8 m Bahn mit 1,9–3 m/min.
    /// </summary>
    [Fact]
    public void Praxisteil_Gleitleiste_PE_1000_vier_je_Zuschnitt()
    {
        var m = Maschinendaten.Keine with { DrehzahlMax = 12_000, LeistungKw = 22m, WerkzeugwechselS = 4m, Herkunft = "Arbeitsplatz F" };
        var e = Alles(Kopf("KW", 520m, 200m, 22m, teile: 4, spannmittel: "VP"),
        [
            E("planfraesen", ("aufmass", 2m)),
            E("konturfraesen", ("laenge", 1080m), ("tiefe", 20m), ("trennschnitt", 1m)),
            E("bohren", ("d", 6.6m), ("tiefe", 20m), ("durchgang", 1m), ("anzahl", 6m)),
            E("kantenfase", ("laenge", 1080m)),
        ], m, wechselS: null);

        Assert.True(e.Rechenbar);
        Assert.Equal([0.1501m, 3.5962m, 0.1912m, 0.4255m], e.Elemente.Select(x => x.ThMin));
        Assert.Equal((5.47m, 50m), (e.TeMin, e.TrMin));
    }

    [Fact]
    public void Fertigteil_im_Kopf_spart_Umfang_Tiefe_Aufmass_und_Bohrtiefe()
    {
        static Detailkopf Teil(Detailkopf k, decimal l, decimal b, decimal h) => k.MitWert("teilLMm", l).MitWert("teilBMm", b).MitWert("teilHMm", h);
        // Halteplatte: Umfang 2 · (200 + 80) = 560, Aufmaß (205 − 200) / 2 = 2,5, Tiefe 15 → ⌈15 / 12⌉ = 2 wie bei 16 mm: 0,5421 (ohne n max)
        var platte = Teil(Kopf("N1", 205m, 85m, 18m), 200m, 80m, 15m);
        var kontur = Rechne(platte, E("konturfraesen"));
        Assert.Equal(Rechne(Kopf("N1"), E("konturfraesen", ("laenge", 560m), ("aufmass", 2.5m), ("tiefe", 15m))).ThMin, kontur.ThMin);
        Assert.Equal(0.5421m, kontur.ThMin);
        Assert.Contains("Aufmaß seitlich = größter halber Unterschied Rohteil − Fertigteil = 2,5 mm", kontur.Rechenweg);
        Assert.Contains("Konturlänge = Umfang Fertigteil = 2 · (200 + 80) = 560 mm", kontur.Rechenweg);
        // Bohrung ohne Tiefe geht durch das Fertigteil: 15 + 2,7 + 2 = 19,7 → 0,0407 wie mit Eingabe
        Assert.Equal(0.0407m, Rechne(platte, E("bohren", ("d", 9m), ("anzahl", 4m))).ThMin);
        Assert.Contains(Alles(Kopf("N1"), [E("bohren", ("d", 9m))]).Meldungen, m => m.Text == "Bohrtiefe (zylindrisch) fehlt (oder Fertigteil im Kopf eintragen).");

        // Vier Teile je Zuschnitt: Umfang des Teils ist bekannt, das Aufmaß aus dem Zuschnitt sagt nichts → 2 mm
        var leiste = Teil(Kopf("KW", 520m, 200m, 22m, teile: 4), 500m, 40m, 20m);
        Assert.Equal(2.8404m, Rechne(leiste, E("konturfraesen", ("trennschnitt", 1m), ("aufmassSchlichten", 0m))).ThMin);
        Assert.Contains("Aufmaß seitlich = 2 mm (Standard)", Rechne(leiste, E("konturfraesen")).Rechenweg);
        // Nut und Schulter laufen über das Teil, Planfräsen über den Zuschnitt.
        Assert.Contains("Länge = 500 mm (Fertigteil)", Rechne(leiste, E("nutfraesen", ("breite", 10m), ("tiefe", 5m))).Rechenweg);
        Assert.Contains("Länge = 520 mm (Rohteil)", Rechne(leiste, E("planfraesen")).Rechenweg);
    }

    [Fact]
    public void Fertigteil_groesser_als_das_Rohteil_ist_ein_Hinweis()
    {
        IReadOnlyList<string> Hinweise(decimal l, decimal b, decimal h, int teile)
        {
            var e = Alles(Kopf("KW", 520m, 200m, 22m, teile: teile).MitWert("teilLMm", l).MitWert("teilBMm", b).MitWert("teilHMm", h), [E("planzeit", ("zeitJeStueck", 1m))]);
            Assert.True(e.Rechenbar);
            return [.. e.Meldungen.Select(m => m.Parameter!)];
        }
        Assert.Empty(Hinweise(500m, 40m, 20m, 4));
        // 6 · 500 · 40 = 120.000 mm² > 520 · 200 = 104.000 mm²
        Assert.Equal(["teilLMm"], Hinweise(500m, 40m, 20m, 6));
        Assert.Equal(["teilHMm", "teilLMm"], Hinweise(530m, 40m, 25m, 1));
    }

    // ---- Kopf, Richtwerte ----

    [Fact]
    public void Kopf_prueft_Grenzen_ganze_Zahlen_und_Auswahl_am_Feld()
    {
        var kopf = Kopf("N1", l: -1m, spannmittel: "XX").MitWert("teileJeZuschnitt", 1.5m).MitWert("zuschnitteJeAufspannung", 0m);
        var e = Alles(kopf, [E("planzeit", ("zeitJeStueck", 1m))]);

        Assert.False(e.Rechenbar);
        Assert.Equal(["rohteilLMm", "spannmittel", "teileJeZuschnitt", "zuschnitteJeAufspannung"], e.Meldungen.Where(m => m.Schwere == Schwere.Fehler).Select(m => m.Parameter!).Order(StringComparer.Ordinal));
        Assert.Contains("Teile je Zuschnitt muss eine ganze Zahl sein.", e.Meldungen.Select(m => m.Text));
    }

    [Fact]
    public void Eingaben_am_Element_ersetzen_Tabelle_und_Fraeserklasse()
    {
        // vc 100, fz 0,1, z 2, ap 5, ae 5, D 10: n = 3.183,10; vf = 0,1 · 2 · n = 636,62; ⌈10 / 5⌉ · ⌈10 / 5⌉ = 4 Schnitte; Weg 100 + 10 + 5 = 115; th = 460 / 636,62 = 0,7226
        var r = Rechne(Kopf("P2"), E("schulterfraesen", ("laenge", 100m), ("breite", 10m), ("tiefe", 10m), ("dFraeser", 10m), ("aufmassSchlichten", 0m),
            ("vc", 100m), ("fz", 0.1m), ("z", 2m), ("ap", 5m), ("ae", 5m)));
        Assert.Equal(0.7226m, r.ThMin);
        Assert.Contains(r.Rechenweg, z => z.EndsWith("(Eingabe: vc, fz, z, ap, ae)", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Rechenweg, z => z.Contains("Fräserklassen", StringComparison.Ordinal));
    }

    [Fact]
    public void Eigene_Werte_gehen_vor_und_luecken_in_der_Tabelle_sind_ein_Fehler_statt_einer_Division_durch_0()
    {
        var basis = Schnittwerte.Richtwertquelle.Finde("P2", "planfraesen", "HM")!;
        Detailergebnis Mit(Schnittwert zeile) => Detailrechner.Berechne(
            new Detailauftrag(Kopf("P2", 200m, 80m), [new Aufspannung(null, 20m, 0m, [E("planfraesen")])], Technologie: "fraesen", Regelwerk: 1),
            werte: new Schnittwerttabelle([zeile], Schnittwerte.Richtwertquelle));

        // fz 0,3 statt 0,15 halbiert die Zeit: 583,25 / 1.667,34 = 0,3498
        var firma = Mit(basis with { FzMm = 0.3m, Herkunft = Schnittwerte.HerkunftFirma }).Elemente.Single();
        Assert.Equal(0.3498m, firma.ThMin);
        Assert.Contains(firma.Rechenweg, z => z.Contains("(Tabelle P2/HM, Firma)", StringComparison.Ordinal));
        Assert.Equal("ae", Mit(basis with { AeProzent = null }).Elemente.Single().Meldungen.Single().Parameter);
        Assert.Contains("Tabelle pflegen", Mit(basis with { Zaehne = null }).Elemente.Single().Meldungen.Single().Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Richtwerte_Kunststoff_und_Aluminium_haben_grosse_Zahnvorschuebe_und_wenige_Zaehne()
    {
        static Schnittwert W(string g, string b, string s = "HM") => Schnittwerte.Richtwertquelle.Finde(g, b, s)!;
        // PE: vc 160 · 2,5 = 400, fz 0,06 · 2,5 = 0,15, ap 8 · 1,5 = 12, zwei Zähne; POM/PA: vc 320, fz 0,12
        Assert.Equal((400m, 0.15m, 12m, 2), (W("KW", "umfangsfraesen").VcMMin, W("KW", "umfangsfraesen").FzMm!.Value, W("KW", "umfangsfraesen").ApMm!.Value, W("KW", "umfangsfraesen").Zaehne!.Value));
        Assert.Equal((320m, 0.12m, 2), (W("KT", "umfangsfraesen").VcMMin, W("KT", "umfangsfraesen").FzMm!.Value, W("KT", "umfangsfraesen").Zaehne!.Value));
        Assert.Equal((480m, 0.09m, 3), (W("N1", "umfangsfraesen").VcMMin, W("N1", "umfangsfraesen").FzMm!.Value, W("N1", "umfangsfraesen").Zaehne!.Value));
        Assert.Equal(5, W("KW", "planfraesen").Zaehne);
        // Bohren und Drehen bleiben, wie sie waren.
        Assert.Equal((120m, 0.16m), (W("KW", "bohren").VcMMin, W("KW", "bohren").FMmU!.Value));
        Assert.All(Schnittwerte.Richtwerte.Where(s => Schnittwerte.FindeBearbeitung(s.Bearbeitung)!.Technologie == "Fräsen"), s =>
        {
            Assert.Equal((Schnittwerte.HerkunftRichtwert, Schnittwerte.RichtwertHinweis), (s.Herkunft, s.Hinweis));
            Assert.InRange(s.FzMm!.Value, 0.005m, 0.5m);
            Assert.InRange(s.Zaehne!.Value, 1, 10);
        });
    }

    [Theory]
    [InlineData(3, "bis 3 mm")]
    [InlineData(3.1, "bis 4 mm")]
    [InlineData(6, "bis 6 mm")]
    [InlineData(8, "bis 8 mm")]
    [InlineData(10, "bis 10 mm")]
    [InlineData(12, "bis 12 mm")]
    [InlineData(16, "bis 16 mm")]
    [InlineData(20, "bis 20 mm")]
    [InlineData(20.1, "über 20 mm")]
    public void Fraeserklasse_zum_Durchmesser(double d, string klasse)
    {
        Assert.Equal(klasse, Elementrechnung.Fraeserklasse((decimal)d));
        Assert.Contains(new Fraestechnologie().Tabellen.Single(t => t.Kennung == "fraeserklassen").Richtwerte, r => r.Schluessel[0] == klasse);
    }

    /// <summary>Gespeicherte Details benutzen diese Namen: umbenennen hieße Bestand verlieren.</summary>
    [Fact]
    public void Feldschluessel_sind_stabil()
    {
        string[] spannen = ["rohteilLMm", "rohteilBMm", "rohteilHMm", "teilLMm", "teilBMm", "teilHMm", "spannmittel", "zuschnitteJeAufspannung", "teileJeZuschnitt"];
        Assert.Equal(["werkstoffgruppe", "schneidstoff", .. spannen, "achsen"], new Fraestechnologie().Kopffelder.Select(k => k.Name));
        Assert.Equal(["werkstoffgruppe", "schneidstoff", "positionierart", .. spannen], new Bohrtechnologie().Kopffelder.Select(k => k.Name));
        Assert.Equal(["anstellen", "bohren", "gewindebohren", "gewindeformen", "kantenfase", "konturfraesen", "kreistasche", "nutfraesen", "planfraesen", "planzeit", "reiben", "schulterfraesen", "senken", "tasche"],
            new Fraestechnologie().Elemente.Typen.Select(e => e.Typ).Order(StringComparer.Ordinal));
        Assert.Equal(["bohren", "gewindebohren", "gewindeformen", "planzeit", "reiben", "senken"], new Bohrtechnologie().Elemente.Typen.Select(e => e.Typ).Order(StringComparer.Ordinal));
        Assert.Equal((1, 1), (new Fraestechnologie().Regelwerk, new Bohrtechnologie().Regelwerk));
    }
}
