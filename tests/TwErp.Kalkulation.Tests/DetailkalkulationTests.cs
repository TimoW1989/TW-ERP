using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Referenzfälle der Detailkalkulation, von Hand nachgerechnet (Taschenrechner, π = 3,14159…).
/// Schnittwerte: Richtwerte P2 (C45) / HM; Kopf: zv 10 %, Grundrüsten 30 min, 5 min je Werkzeug, 2 s je Schnitt.
/// Element-th ist auf 0,0001 min gerundet. n = vc · 1000 / (π · d), th = Weg · i / (n · f).
/// Eine Aufspannung mit 20 s Werkstückwechsel, wenn nicht anders angegeben.
/// </summary>
public class DetailkalkulationTests
{
    private static readonly Detailkopf Kopf = Zerspanungskopf.Neu("P2", "HM", 40m);

    private static Elementeingabe E(string typ, params (string Name, decimal Wert)[] werte) =>
        new(typ, null, null, werte.ToDictionary(w => w.Name, w => (decimal?)w.Wert));

    private static Detailauftrag Auftrag(IReadOnlyList<Elementeingabe> elemente, Detailkopf? kopf = null, decimal? wechselS = 20m) =>
        new(kopf ?? Kopf, [new Aufspannung(null, wechselS, 0m, elemente)]);

    private static Elementergebnis Rechne(Elementeingabe e, Maschinendaten? m = null, Detailkopf? kopf = null) =>
        Detailrechner.Berechne(Auftrag([e], kopf), m).Elemente.Single();

    [Fact]
    public void Laengsdrehen_40_auf_30_L50_zwei_Schruppschnitte_und_Schlichten()
    {
        // Aufmaß radial 5, Schlichten 0,2 → Schruppen 4,8 / ap 2,5 → i = 2; dm = (40 + 30,4) / 2 = 35,2
        // n = 200 000 / (π · 35,2) = 1.808,6; th1 = 52 · 2 / (1.808,6 · 0,3) = 0,19168
        // Schlichten n = 260 000 / (π · 30) = 2.758,7; th2 = 52 / (2.758,7 · 0,12) = 0,15708 → 0,3488 min, 3 Schnitte
        var r = Rechne(E("laengsdrehen", ("dBis", 30m), ("laenge", 50m)));

        Assert.True(r.Rechenbar);
        Assert.Equal(0.3488m, r.ThMin);
        Assert.Equal(3, r.Schnitte);
        Assert.Equal(0.1m, r.TnMin);
        Assert.Equal("Außendrehmeißel", r.Werkzeug);
        Assert.Contains(r.Rechenweg, z => z.Contains("i (Schruppen) = ⌈4,8 / 2,5⌉ = 2", StringComparison.Ordinal));
        Assert.Contains(r.Rechenweg, z => z.Contains("Ø von = Ausgangs-Ø 40 mm", StringComparison.Ordinal));
    }

    [Fact]
    public void Plandrehen_Stirnseite_40_ein_Schrupp_und_ein_Schlichtschnitt()
    {
        // Konstantes vc: Planweg 20 bei dm 20 exakt, Anlauf 2 am Ø 40. Schruppen 0,8 → i = 1:
        // 20 / (3.183,1 · 0,3) + 2 / (1.591,5 · 0,3) = 0,02094 + 0,00419 = 0,02513
        // Schlichten: 20 / (4.138,0 · 0,12) + 2 / (2.069,0 · 0,12) = 0,04028 + 0,00806 = 0,04834 → 0,0735 min
        var r = Rechne(E("plandrehen"));

        Assert.Equal(0.0735m, r.ThMin);
        Assert.Equal(2, r.Schnitte);
        Assert.Empty(r.Meldungen);
    }

    [Fact]
    public void Plandrehen_mit_n_max_3000_rechnet_abschnittsweise_und_warnt()
    {
        // Schruppen vc 200: dg = 200 000 / (π · 3.000) = 21,22; außen 40 → 21,22 bei dm 30,61 (n 2.079,7):
        // 9,39 / (2.079,7 · 0,3) = 0,01505; innen 10,61 / (3.000 · 0,3) = 0,01179; Anlauf 2 / (1.591,5 · 0,3) = 0,00419 → 0,03103
        // Schlichten vc 260: dg 27,59; 6,21 / (2.592,1 · 0,12) = 0,01996; 13,79 / (3.000 · 0,12) = 0,03832; 2 / (2.069 · 0,12) = 0,00806
        // → 0,06634; Summe 0,0985 min (mit mittlerem Ø und n max wären es nur 0,0856)
        var r = Rechne(E("plandrehen"), new Maschinendaten(3000, null, null, "Arbeitsplatz T"));

        Assert.Equal(0.0985m, r.ThMin);
        Assert.Equal(2, r.Meldungen.Count(m => m.Schwere == Schwere.Warnung && m.Text.StartsWith("Ab Ø", StringComparison.Ordinal)));
        Assert.Contains(r.Rechenweg, z => z.StartsWith("Grenz-Ø dg = vc · 1000 / (π · n max) = 200 · 1000 / (π · 3.000) = 21,22 mm", StringComparison.Ordinal));
        Assert.True(r.Rechenbar);
    }

    [Fact]
    public void Plandrehen_Ø30_bis_Mitte_mit_n_max_4000_nicht_zu_kurz()
    {
        // Befund Gutachten: vc 200, f 0,3, n max 4.000, ohne Anlauf. Mittlerer Ø 15 ergäbe n 4.244 → n max: 15 / (4.000 · 0,3) = 0,0125 (−17 %).
        // Richtig: dg = 15,92; außen 30 → 15,92 bei dm 22,96 (n 2.773,0): 7,04 / (2.773,0 · 0,3) = 0,00847; innen 7,96 / 1.200 = 0,00663 → 0,0151 min
        var werte = new[] { ("dAussen", 30m), ("aufmass", 2.5m), ("aufmassSchlichten", 0m), ("lz", 0m), ("vc", 200m), ("f", 0.3m) };
        var mit = Rechne(E("plandrehen", werte), new Maschinendaten(4000, null, null, "Arbeitsplatz T"));
        var ohne = Rechne(E("plandrehen", werte));

        Assert.Equal((0.0151m, 1), (mit.ThMin, mit.Schnitte));
        // Ohne Begrenzung ist der mittlere Ø exakt: 15 / (4.244,1 · 0,3) = 0,0118
        Assert.Equal(0.0118m, ohne.ThMin);
    }

    [Fact]
    public void Kegel_40_auf_30_L20_vereinfacht_mit_halber_Laenge()
    {
        // i = ⌈4,8 / 2,5⌉ = 2, dm 35: (20/2 + 2) · 2 / (1.818,9 · 0,3) = 0,04398
        // Mantel √(20² + 5²) = 20,616; (20,616 + 2) / (2.364,6 · 0,12) = 0,07970 → 0,1237 min
        var r = Rechne(E("kegel", ("dKlein", 30m), ("laenge", 20m)));

        Assert.Equal(0.1237m, r.ThMin);
        Assert.Equal(3, r.Schnitte);
    }

    [Fact]
    public void Einstich_Ø30_tief_2_breit_3_ein_Stich()
    {
        // k = ⌈3 / 3⌉ = 1, dm = 28: n = 120 000 / (π · 28) = 1.364,2; th = (2 + 0,5) / (1.364,2 · 0,08) = 0,0229 min
        var r = Rechne(E("einstich", ("d", 30m), ("tiefe", 2m), ("breite", 3m)));

        Assert.Equal(0.0229m, r.ThMin);
        Assert.Equal(1, r.Schnitte);
        Assert.Equal("Stechmeißel 3 mm", r.Werkzeug);
    }

    [Fact]
    public void Einstich_breiter_als_Werkzeug_braucht_mehrere_Stiche_schmaler_warnt()
    {
        Assert.Equal(2, Rechne(E("einstich", ("d", 24m), ("tiefe", 1m), ("breite", 4m))).Schnitte);
        Assert.Contains(Rechne(E("einstich", ("d", 24m), ("tiefe", 1m), ("breite", 2m))).Meldungen, m => m.Parameter == "stechbreite");
    }

    [Fact]
    public void Fase_1x45_an_Ø30()
    {
        // Weg = 1 · 1,4142 + 1 = 2,4142; n = 2.758,7; th = 2,4142 / (2.758,7 · 0,12) = 0,0073 min
        Assert.Equal(0.0073m, Rechne(E("fase", ("d", 30m))).ThMin);
    }

    [Fact]
    public void Gewindedrehen_M24x1_5_L20_neun_Gaenge()
    {
        // h = 0,6134 · 1,5 = 0,920; i = ⌈0,920 / 0,12⌉ + 1 = 9; Anlauf 3 · P = 4,5
        // n = 120 000 / (π · 24) = 1.591,5; th = 9 · 24,5 / (1.591,5 · 1,5) = 0,0924 min
        var r = Rechne(E("gewindedrehen", ("d", 24m), ("steigung", 1.5m), ("laenge", 20m)));

        Assert.Equal(0.0924m, r.ThMin);
        Assert.Equal(9, r.Schnitte);
        Assert.Equal("Gewindemeißel außen", r.Werkzeug);
    }

    [Fact]
    public void Gewinde_ohne_Steigung_nimmt_Regelgewinde_sonst_Fehler()
    {
        // M20 Regelgewinde P 2,5: h = 1,534, i = ⌈1,534 / 0,12⌉ + 1 = 14
        Assert.Equal(14, Rechne(E("gewindedrehen", ("d", 20m), ("laenge", 20m))).Schnitte);
        var ohne = Rechne(E("gewindedrehen", ("d", 21m), ("laenge", 20m)));
        Assert.False(ohne.Rechenbar);
        Assert.Contains(ohne.Meldungen, m => m.Parameter == "steigung");
    }

    [Fact]
    public void Bohren_zentrisch_Ø10_30_tief_Sackloch()
    {
        // Weg = 30 + 0,3 · 10 + 2 / 2 = 34; f = 0,2 · √1 = 0,2; n = 80 000 / (π · 10) = 2.546,5; th = 34 / (2.546,5 · 0,2) = 0,0668 min
        Assert.Equal(0.0668m, Rechne(E("bohren-zentrisch", ("d", 10m), ("tiefe", 30m))).ThMin);
    }

    [Fact]
    public void Abstechen_Ø40_voll()
    {
        // Stechweg 20 bei dm 20: n = 110 000 / (π · 20) = 1.750,7 → 20 / (1.750,7 · 0,06) = 0,19040
        // Anlauf 1 am Ø 40: 1 / (875,4 · 0,06) = 0,01904 → 0,2094 min
        var r = Rechne(E("abstechen"));
        Assert.Equal(0.2094m, r.ThMin);
        Assert.Equal("Abstechmeißel 3 mm", r.Werkzeug);
    }

    [Fact]
    public void Bohren_zwei_Kernloecher_Ø6_8_18_tief()
    {
        // f = 0,2 · √0,68 = 0,165; Weg = 18 + 2,04 + 1 = 21,04; n = 80 000 / (π · 6,8) = 3.744,8
        // th = 21,04 · 2 / (3.744,8 · 0,165) = 0,0681 min
        var r = Rechne(E("bohren", ("d", 6.8m), ("tiefe", 18m), ("anzahl", 2m)));
        Assert.Equal(0.0681m, r.ThMin);
        Assert.Equal(2, r.Schnitte);
        Assert.Equal("Bohrer Ø6,8", r.Werkzeug);
    }

    [Fact]
    public void Bohren_tiefer_als_5xd_warnt()
    {
        Assert.Contains(Rechne(E("bohren", ("d", 5m), ("tiefe", 30m))).Meldungen, m => m.Parameter == "tiefe" && m.Schwere == Schwere.Warnung);
    }

    [Fact]
    public void Senken_zwei_Senkungen_Ø9()
    {
        // f = 0,1 · √0,9 = 0,095; n = 60 000 / (π · 9) = 2.122,1; th = (1 + 1) · 2 / (2.122,1 · 0,095) = 0,0198 min
        Assert.Equal(0.0198m, Rechne(E("senken", ("d", 9m), ("anzahl", 2m))).ThMin);
    }

    [Fact]
    public void Reiben_Ø10_20_tief()
    {
        // f = 0,2; n = 15 000 / (π · 10) = 477,5; th = (20 + 2) / (477,5 · 0,2) = 0,2304 min
        Assert.Equal(0.2304m, Rechne(E("reiben", ("d", 10m), ("tiefe", 20m))).ThMin);
    }

    [Fact]
    public void Gewindebohren_M8_15_tief_Hin_und_Ruecklauf()
    {
        // P 1,25 (Regel); n = 25 000 / (π · 8) = 994,7; th = 2 · (15 + 2) / (994,7 · 1,25) = 0,0273 min
        var r = Rechne(E("gewindebohren", ("d", 8m), ("tiefe", 15m)));
        Assert.Equal(0.0273m, r.ThMin);
        Assert.Equal("Gewindebohrer M8", r.Werkzeug);
    }

    [Fact]
    public void Gewindeformen_M8_15_tief_schneller_als_bohren()
    {
        // n = 40 000 / (π · 8) = 1.591,5; th = 34 / (1.591,5 · 1,25) = 0,0171 min
        var r = Rechne(E("gewindeformen", ("d", 8m), ("tiefe", 15m)));
        Assert.Equal(0.0171m, r.ThMin);
        Assert.Equal("Gewindeformer M8", r.Werkzeug);
    }

    [Fact]
    public void Planzeitbaustein_Messen_3_Merkmale_jedes_5_Teil_und_Erstteil()
    {
        // tn = 0,2 · 3 / 5 = 0,12 min; Rüstanteil 10 min; ohne Werkzeug und ohne Schnitte
        var r = Rechne(E("planzeit", ("zeitJeStueck", 0.2m), ("anzahl", 3m), ("haeufigkeit", 5m), ("zeitJeLos", 10m)));
        Assert.Equal((0m, 0.12m, 10m, 0), (r.ThMin, r.TnMin, r.TrAnteilMin, r.Schnitte));
        Assert.Null(r.Werkzeug);
    }

    [Fact]
    public void Summen_te_und_tr_aus_Elementen_Werkzeug_und_Werkstueckwechsel_und_Ruestbausteinen()
    {
        // th = 0,3488 + 0,0273 = 0,3761; tn = 0,1 + 0,0333 + 0,12 + 2 Werkzeugwechsel · 5 s (0,1667) + Werkstückwechsel 30 s (0,5) = 0,92
        // te = (0,3761 + 0,92) · 1,1 = 1,4257 → 1,43; tr = 30 + 2 Werkzeuge · 5 + Baustein 10 + Aufspannung 5 = 55
        var ergebnis = Detailrechner.Berechne(new Detailauftrag(Kopf,
        [
            new Aufspannung("Futter", 30m, 5m,
            [
                E("laengsdrehen", ("dBis", 30m), ("laenge", 50m)),
                E("gewindebohren", ("d", 8m), ("tiefe", 15m)),
                E("planzeit", ("zeitJeStueck", 0.2m), ("anzahl", 3m), ("haeufigkeit", 5m), ("zeitJeLos", 10m)),
            ]),
        ]));

        Assert.True(ergebnis.Rechenbar);
        Assert.Equal(0.3761m, ergebnis.ThMin);
        Assert.Equal(0.92m, ergebnis.TnMin);
        Assert.Equal(0.5m, ergebnis.WerkstueckwechselMin);
        Assert.Equal((2, 2), (ergebnis.Werkzeuge, ergebnis.Werkzeugwechsel));
        Assert.Equal(1.43m, ergebnis.TeMin);
        Assert.Equal(55m, ergebnis.TrMin);
        Assert.Contains(ergebnis.Rechenweg, z => z.StartsWith("te = (th + tn) · (1 + zv) = (0,376 + 0,92) · (1 + 10 % (Standard)) = 1,43 min", StringComparison.Ordinal));
        Assert.Contains(ergebnis.Rechenweg, z => z == "Futter: Werkstückwechsel (Spannen und Entnehmen) = 30 s = 0,5 min");
    }

    [Fact]
    public void Zweite_Aufspannung_bringt_Umspannen_und_eigenen_Ruestanteil()
    {
        // Wechsel 25 s + Umspannen 15 s = 40 s = 0,6667 min; tr = 30 + 1 Werkzeug · 5 + 10 (Spannmittel 2. Seite) = 45
        var ergebnis = Detailrechner.Berechne(new Detailauftrag(Kopf,
        [
            new Aufspannung("1. Seite", 25m, 0m, [E("laengsdrehen", ("dBis", 30m), ("laenge", 50m))]),
            new Aufspannung("2. Seite weiche Backen", 15m, 10m, [E("plandrehen")]),
        ]));

        Assert.Equal(0.6667m, ergebnis.WerkstueckwechselMin);
        Assert.Equal(45m, ergebnis.TrMin);
        Assert.Equal([(1, 1), (2, 2)], ergebnis.Elemente.Select(e => (e.Position, e.Aufspannung)));
        Assert.Equal(["1. Seite", "2. Seite weiche Backen"], ergebnis.Aufspannungen.Select(a => a.Bezeichnung));
        // 2. Seite: th 0,0735 + 2 Schnitte · 2 s (0,0667) + Umspannen 15 s (0,25) = 0,3902
        Assert.Equal(0.3902m, ergebnis.Aufspannungen[1].TnMin + ergebnis.Aufspannungen[1].ThMin);
        Assert.Contains(ergebnis.Rechenweg, z => z.StartsWith("2. Seite weiche Backen: Werkstückwechsel (Umspannen) = 15 s", StringComparison.Ordinal));
    }

    [Fact]
    public void Werkstueckwechsel_ist_Pflicht_0_s_warnt_ohne_Aufspannung_Fehler()
    {
        var fehlt = Detailrechner.Berechne(Auftrag([E("plandrehen")], wechselS: null));
        Assert.False(fehlt.Rechenbar);
        Assert.Contains(fehlt.Meldungen, m => m is { Schwere: Schwere.Fehler, Parameter: "werkstueckwechselS", Aufspannung: 1 });

        var null_s = Detailrechner.Berechne(Auftrag([E("plandrehen")], wechselS: 0m));
        Assert.True(null_s.Rechenbar);
        Assert.Contains(null_s.Meldungen, m => m is { Schwere: Schwere.Warnung, Parameter: "werkstueckwechselS" });

        var keine = Detailrechner.Berechne(new Detailauftrag(Kopf, []));
        Assert.False(keine.Rechenbar);
        Assert.Contains(keine.Meldungen, m => m.Text.StartsWith("Keine Aufspannung", StringComparison.Ordinal));
    }

    [Fact]
    public void Gleiches_Werkzeug_ruestet_einmal_und_wechselt_nicht()
    {
        var ergebnis = Detailrechner.Berechne(Auftrag([E("plandrehen"), E("laengsdrehen", ("dBis", 30m), ("laenge", 50m)), E("fase", ("d", 30m))]));

        Assert.Equal((1, 0, 0m), (ergebnis.Werkzeuge, ergebnis.Werkzeugwechsel, ergebnis.WerkzeugwechselMin));
        Assert.Equal(35m, ergebnis.TrMin);
    }

    [Fact]
    public void Demo_Welle_Ø40x120_auf_2101_wie_Handrechnung()
    {
        // Elemente (th, Schnitte): Plan 0,0876 (2, innen ab Ø 20,7 an n max 4.000), Absatz Ø35 0,3959 (2),
        // Zapfen Ø24 0,1912 (4), Freistich 0,0226 (2), M24×1,5 0,0924 (9), Fase 0,0058 (1), Abstechen 0,2186 (1, innen an n max)
        // th = 1,0141; tn = 21 Schnitte · 2 s = 0,70 + 5 Wechsel · 3 s = 0,25 + Werkstückwechsel 20 s = 0,3333 → 1,2833
        // te = 2,2974 · 1,1 = 2,53; tr = 30 + 4 · 5 = 50
        var ergebnis = Detailrechner.Berechne(Beispielkalkulation.WelleDetail(), Beispielkalkulation.DrehenCnc);

        Assert.True(ergebnis.Rechenbar);
        Assert.Equal([0.0876m, 0.3959m, 0.1912m, 0.0226m, 0.0924m, 0.0058m, 0.2186m], ergebnis.Elemente.Select(e => e.ThMin));
        Assert.Equal(1.0141m, ergebnis.ThMin);
        Assert.Equal(1.2833m, ergebnis.TnMin);
        Assert.Equal(5, ergebnis.Werkzeugwechsel);
        Assert.Equal(2.53m, ergebnis.TeMin);
        // Drehzahlgrenze greift bei Plandrehen und Abstechen: eine zusammengefasste Meldung in der Summe
        var nMax = Assert.Single(ergebnis.Meldungen);
        Assert.Equal("n max 4.000 1/min (Arbeitsplatz 2101) begrenzt die Drehzahl bei Element 1, 7; gerechnet mit n max (Rechenweg am Element).", nMax.Text);
        Assert.Equal(50m, ergebnis.TrMin);
        var ag = Assert.Single(Beispielkalkulation.Welle().Arbeitsgaenge);
        Assert.Equal((50m, 2.53m, "2101"), (ag.RuestzeitMin, ag.StueckzeitMin, ag.Arbeitsplatz));
    }

    [Fact]
    public void Schnittleistung_ueber_Antriebsleistung_warnt_mit_Vorschlag_fuer_ap()
    {
        // Pc = 200 · 0,3 · 2,4 · 2.100 / 60 000 = 5,04 kW > 4 kW → ap etwa 2,4 · 4 / 5,04 = 1,9 mm
        var r = Rechne(E("laengsdrehen", ("dBis", 30m), ("laenge", 50m)), new Maschinendaten(null, 4m, null, "Arbeitsplatz K"));

        Assert.Contains(r.Rechenweg, z => z.Contains("= 5 kW", StringComparison.Ordinal) || z.Contains("= 5,0 kW", StringComparison.Ordinal));
        var w = Assert.Single(r.Meldungen, m => m.Parameter == "ap");
        Assert.Contains("etwa 1,9 mm", w.Text, StringComparison.Ordinal);
        Assert.True(r.Rechenbar);
    }

    [Fact]
    public void Schnittleistung_beim_Bohren_raet_zu_weniger_Vorschub_und_nicht_zu_ap()
    {
        var m = new Maschinendaten(null, 0.5m, null, "Arbeitsplatz K");
        foreach (var (element, rat) in new[] { (E("bohren-zentrisch", ("d", 30m), ("tiefe", 20m), ("vc", 80m), ("f", 0.3m)), "vorbohren"), (E("einstich", ("tiefe", 3m), ("breite", 4m), ("vc", 120m), ("f", 0.2m)), "schmaler stechen") })
        {
            var r = Rechne(element, m);
            var w = Assert.Single(r.Meldungen, x => x.Text.Contains("Antriebsleistung", StringComparison.Ordinal));
            Assert.Equal("f", w.Parameter);
            Assert.Contains("kleineren Vorschub f wählen (etwa 0,", w.Text, StringComparison.Ordinal);
            Assert.EndsWith($"vc senken oder {rat}.", w.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("ap ", w.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Eingabe_von_vc_f_ap_ueberschreibt_die_Tabelle_mit_Herkunft()
    {
        // vc 100, f 0,2, ap 5: i = ⌈4,8 / 5⌉ = 1; n = 100 000 / (π · 35,2) = 904,3; th1 = 52 / (904,3 · 0,2) = 0,28751; Schlichten 0,15708
        var r = Rechne(E("laengsdrehen", ("dBis", 30m), ("laenge", 50m), ("vc", 100m), ("f", 0.2m), ("ap", 5m)));

        Assert.Equal(0.4446m, r.ThMin);
        Assert.Contains(r.Rechenweg, z => z.Contains("Eingabe: vc, f, ap", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("dBis", 45, "Ø bis muss kleiner als Ø von sein.")]
    [InlineData("laenge", -1, "Länge muss zwischen 0,01 und 5.000 mm liegen.")]
    public void Ungueltige_Eingaben_machen_das_Element_nicht_rechenbar(string feld, int wert, string meldung)
    {
        var werte = new Dictionary<string, decimal?> { ["dBis"] = 30m, ["laenge"] = 50m, [feld] = wert };
        var ergebnis = Detailrechner.Berechne(Auftrag([new Elementeingabe("laengsdrehen", "Absatz", null, werte)]));

        Assert.False(ergebnis.Rechenbar);
        Assert.Contains(ergebnis.Meldungen, m => m.Schwere == Schwere.Fehler && m.Text == meldung && m.Position == 1);
        Assert.Equal(0m, ergebnis.ThMin);
    }

    [Fact]
    public void Pflichtfeld_fehlt_und_ohne_Ausgangs_Ø_meldet_Fehler()
    {
        var ergebnis = Detailrechner.Berechne(Auftrag([E("laengsdrehen", ("dBis", 30m))], Zerspanungskopf.Neu("P2", "HM")));

        Assert.Contains(ergebnis.Meldungen, m => m.Text.StartsWith("Ø von fehlt", StringComparison.Ordinal));
        Assert.Contains(ergebnis.Meldungen, m => m.Text == "Länge fehlt.");
    }

    [Fact]
    public void Unbekannter_Typ_und_Kopf_werden_gemeldet()
    {
        var ergebnis = Detailrechner.Berechne(Auftrag([E("raeumen")], Zerspanungskopf.Neu("X", "PKD", null, 150m)));

        Assert.False(ergebnis.Rechenbar);
        Assert.Equal(4, ergebnis.Meldungen.Count(m => m.Schwere == Schwere.Fehler));
        Assert.Equal("Elementtyp „raeumen“ ist unbekannt.", Detailrechner.PruefeFormal(Auftrag([E("raeumen")])));
        Assert.Null(Detailrechner.PruefeFormal(Beispielkalkulation.WelleDetail()));
    }

    [Fact]
    public void Leere_Aufspannung_rechnet_Werkstueckwechsel_und_Grundruesten_und_warnt()
    {
        // te = 20 s = 0,3333 · 1,1 = 0,37
        var ergebnis = Detailrechner.Berechne(Auftrag([]));

        Assert.True(ergebnis.Rechenbar);
        Assert.Equal((0.37m, 30m), (ergebnis.TeMin, ergebnis.TrMin));
        Assert.Single(ergebnis.Meldungen, m => m.Schwere == Schwere.Warnung);
    }

    [Fact]
    public void Richtwerte_decken_alle_Gruppen_Bearbeitungen_und_Schneidstoffe_ab()
    {
        Assert.Equal(13 * 14 * 2, Schnittwerte.Richtwerte.Count);
        var p = Schnittwerte.Richtwertquelle.Finde("p2", "SCHRUPPEN", "hm")!;
        Assert.Equal((200m, 0.30m, 2.5m), (p.VcMMin, p.FMmU!.Value, p.ApMm!.Value));
        Assert.Equal(Schnittwerte.RichtwertHinweis, p.Hinweis);
        var alu = Schnittwerte.Richtwertquelle.Finde("N1", "schruppen", "HM")!;
        Assert.Equal((600m, 0.36m, 3.75m), (alu.VcMMin, alu.FMmU!.Value, alu.ApMm!.Value));
        var fraesen = Schnittwerte.Richtwertquelle.Finde("P2", "planfraesen", "HM")!;
        Assert.Equal((220m, 0.15m, 5, 75m), (fraesen.VcMMin, fraesen.FzMm!.Value, fraesen.Zaehne!.Value, fraesen.AeProzent!.Value));
        Assert.Null(fraesen.FMmU);
        // PE (KW) Schruppen HM: vc 200 · 1,5 = 300, f 0,3 · 0,8 = 0,24, ap 2,5 · 1,2 = 3
        var pe = Schnittwerte.Richtwertquelle.Finde("KW", "schruppen", "HM")!;
        Assert.Equal((300m, 0.24m, 3m, Schnittwerte.HerkunftRichtwert), (pe.VcMMin, pe.FMmU!.Value, pe.ApMm!.Value, pe.Herkunft));
        Assert.All(Schnittwerte.Richtwerte, s => Assert.True(s.VcMMin >= 1m));
    }

    [Fact]
    public void Eigene_Zeile_ueberdeckt_den_Richtwert()
    {
        var tabelle = new Schnittwerttabelle([new Schnittwert("P2", "schruppen", "HM", 250m, 0.35m, 3m, Herkunft: Schnittwerte.HerkunftFirma)], Schnittwerte.Richtwertquelle);

        Assert.Equal(250m, tabelle.Finde("P2", "schruppen", "HM")!.VcMMin);
        Assert.Equal(260m, tabelle.Finde("P2", "schlichten", "HM")!.VcMMin);
        Assert.Null(new Schnittwerttabelle([]).Finde("P2", "schruppen", "HM"));
        var ohne = Detailrechner.Berechne(Auftrag([E("laengsdrehen", ("dBis", 30m), ("laenge", 50m))]), null, new Schnittwerttabelle([]));
        Assert.Contains(ohne.Meldungen, m => m.Text.StartsWith("Keine Schnittwerte für P2/HM", StringComparison.Ordinal));
    }

    [Fact]
    public void Katalog_beschreibt_alle_Typen_mit_eindeutigem_Kuerzel()
    {
        var typen = new Drehtechnologie().Elemente.Beschreibungen();

        Assert.Equal(15, typen.Count);
        Assert.Equal(typen.Count, typen.Select(t => t.Kuerzel).Distinct().Count());
        Assert.Equal(["Bohren/Gewinde", "Drehen", "Planzeit"], typen.Select(t => t.Gruppe).Distinct().Order());
        Assert.All(typen, t => Assert.All(t.Parameter, p => Assert.False(string.IsNullOrWhiteSpace(p.Bezeichnung))));
    }
}
