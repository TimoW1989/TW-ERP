using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Nacharbeit Detailkalkulation Drehen: feinere Werkstoffgruppen, Ausdrehen, Anzahl an jedem Typ, Vorgaben und
/// Kalibrierfaktor des Arbeitsplatzes, Schnittwertstand vom Übernehmen. Referenzwerte von Hand nachgerechnet.
/// </summary>
public class DetailkalkulationNacharbeitTests
{
    private static readonly Detailkopf Kopf = Zerspanungskopf.Neu("P2", "HM", 40m);

    private static Elementeingabe E(string typ, params (string Name, decimal Wert)[] werte) =>
        new(typ, null, null, werte.ToDictionary(w => w.Name, w => (decimal?)w.Wert));

    private static Detailauftrag Auftrag(IReadOnlyList<Elementeingabe> elemente, Detailkopf? kopf = null, decimal? wechselS = 20m, IReadOnlyList<Schnittwert>? stand = null) =>
        new(kopf ?? Kopf, [new Aufspannung(null, wechselS, 0m, elemente)], stand);

    private static readonly Elementeingabe Absatz = E("laengsdrehen", ("dBis", 30m), ("laenge", 50m));

    private static Maschinendaten Platz(Arbeitsplatzvorgaben v) => new(null, null, null, "Arbeitsplatz 2101", v);

    // ---------- Werkstoffgruppen ----------

    [Fact]
    public void P2_entspricht_dem_bisherigen_P_und_P3_ist_vorsichtiger()
    {
        var p2 = Schnittwerte.Richtwertquelle.Finde("P2", "schruppen", "HM")!;
        var p3 = Schnittwerte.Richtwertquelle.Finde("P3", "schruppen", "HM")!;
        var n3 = Schnittwerte.Richtwertquelle.Finde("N3", "schruppen", "HM")!;

        Assert.Equal((200m, 0.30m, 2.5m), (p2.VcMMin, p2.FMmU!.Value, p2.ApMm!.Value));
        // 42CrMo4 vergütet: vc 200 · 0,75 = 150, f 0,3 · 0,9 = 0,27, ap 2,5 · 0,8 = 2
        Assert.Equal((150m, 0.27m, 2m), (p3.VcMMin, p3.FMmU!.Value, p3.ApMm!.Value));
        Assert.Equal((300m, 0.30m, 3m), (n3.VcMMin, n3.FMmU!.Value, n3.ApMm!.Value));
        Assert.Equal(Schnittwerte.RichtwertHinweis, p3.Hinweis);
        Assert.Equal("P3", Schnittwerte.Gruppe("p3")!.Kennung);
        Assert.Contains("42CrMo4", Schnittwerte.Gruppe("P3")!.Beispiele, StringComparison.Ordinal);
        Assert.Null(Schnittwerte.Gruppe("P"));
    }

    [Theory]
    [InlineData("P", "P2")]
    [InlineData("n", "N1")]
    public void Alte_Hauptgruppe_meldet_die_Aufteilung(string alt, string nachfolger)
    {
        var e = Detailrechner.Berechne(Auftrag([Absatz], Kopf.MitAuswahl(Zerspanungskopf.Werkstoffgruppe, alt)));

        Assert.False(e.Rechenbar);
        var m = Assert.Single(e.Meldungen, x => x.Parameter == "werkstoffgruppe");
        Assert.Contains("ist aufgeteilt", m.Text, StringComparison.Ordinal);
        Assert.Contains($"der Gruppe {nachfolger}", m.Text, StringComparison.Ordinal);
    }

    // ---------- Ausdrehen ----------

    [Fact]
    public void Ausdrehen_20_auf_30_L30_zwei_Schruppschnitte_und_Schlichten()
    {
        // Aufmaß radial 5, Schlichten 0,2 → Schruppen 4,8 / ap 2,5 → i = 2; dm = (20 + 30 − 0,4) / 2 = 24,8
        // n = 200 000 / (π · 24,8) = 2.567,0; th1 = 32 · 2 / (2.567,0 · 0,3) = 0,08311
        // Schlichten n = 260 000 / (π · 30) = 2.758,7; th2 = 32 / (2.758,7 · 0,12) = 0,09666 → 0,1798 min, 3 Schnitte
        var r = Detailrechner.Berechne(Auftrag([E("ausdrehen", ("dVon", 20m), ("dBis", 30m), ("laenge", 30m))])).Elemente.Single();

        Assert.True(r.Rechenbar);
        Assert.Equal(0.1798m, r.ThMin);
        Assert.Equal(3, r.Schnitte);
        Assert.Equal("Bohrstange", r.Werkzeug);
        Assert.Equal("AD", r.Kuerzel);
        Assert.Empty(r.Meldungen);
    }

    [Fact]
    public void Ausdrehen_prueft_Durchmesser_und_warnt_bei_langer_Auskragung()
    {
        var kleiner = Detailrechner.Berechne(Auftrag([E("ausdrehen", ("dVon", 30m), ("dBis", 20m), ("laenge", 30m))])).Elemente.Single();
        var zuGross = Detailrechner.Berechne(Auftrag([E("ausdrehen", ("dVon", 20m), ("dBis", 40m), ("laenge", 30m))])).Elemente.Single();
        var lang = Detailrechner.Berechne(Auftrag([E("ausdrehen", ("dVon", 10m), ("dBis", 12m), ("laenge", 50m))])).Elemente.Single();

        Assert.False(kleiner.Rechenbar);
        Assert.Contains(kleiner.Meldungen, m => m.Parameter == "dBis");
        Assert.False(zuGross.Rechenbar);
        Assert.Contains(zuGross.Meldungen, m => m.Text.Contains("Ausgangs-Ø", StringComparison.Ordinal));
        Assert.True(lang.Rechenbar);
        Assert.Contains(lang.Meldungen, m => m.Schwere == Schwere.Warnung && m.Text.Contains("L/D = 5", StringComparison.Ordinal));
    }

    // ---------- Anzahl ----------

    [Fact]
    public void Anzahl_an_jedem_Typ_multipliziert_th_und_Schnitte_aber_nicht_das_Ruesten()
    {
        var einzeln = Detailrechner.Berechne(Auftrag([E("einstich", ("tiefe", 2m), ("breite", 3m))]));
        var doppelt = Detailrechner.Berechne(Auftrag([E("einstich", ("tiefe", 2m), ("breite", 3m), ("anzahl", 2m))]));

        var a = einzeln.Elemente.Single();
        var b = doppelt.Elemente.Single();
        Assert.Equal(Math.Round(a.ThMin * 2m, 4), b.ThMin);
        Assert.Equal(a.Schnitte * 2, b.Schnitte);
        Assert.Equal(Math.Round(b.Schnitte * 2m / 60m, 4, MidpointRounding.AwayFromZero), b.TnMin);
        Assert.Equal(einzeln.TrMin, doppelt.TrMin);
        Assert.Contains(b.Rechenweg, z => z.StartsWith("× Anzahl 2:", StringComparison.Ordinal));
    }

    [Fact]
    public void Katalog_hat_Anzahl_an_jedem_Typ_genau_einmal()
    {
        var typen = new Drehtechnologie().Elemente.Beschreibungen();

        Assert.All(typen, t => Assert.Single(t.Parameter, p => p.Name == Elementkatalog.Anzahl));
        var laengs = typen.Single(t => t.Typ == "laengsdrehen").Parameter;
        // Anzahl steht am Ende der Geometrie, vor den Schnittwerten
        Assert.Equal("anzahl", laengs[laengs.ToList().FindIndex(p => p.Gruppe == "Schnittwerte") - 1].Name);
        var fehler = Detailrechner.Berechne(Auftrag([E("einstich", ("tiefe", 2m), ("breite", 3m), ("anzahl", 1.5m))])).Elemente.Single();
        Assert.Contains(fehler.Meldungen, m => m.Parameter == "anzahl" && m.Schwere == Schwere.Fehler);
    }

    // ---------- Vorgaben und Kalibrierfaktor ----------

    [Fact]
    public void Vorgaben_des_Arbeitsplatzes_gelten_wenn_der_Kopf_leer_ist()
    {
        // th 0,3488 · 1,1 = 0,3837; tn = 3 · 1,5 s + 25 s Werkstückwechsel = 0,075 + 0,4167 = 0,4917
        // te = (0,3837 + 0,4917) · 1,12 = 0,98; tr = 40 + 1 · 6 = 46
        var platz = Platz(new Arbeitsplatzvorgaben(12m, 40m, 6m, 25m, 1.5m, 1.1m));

        var e = Detailrechner.Berechne(Auftrag([Absatz], wechselS: null), platz);

        Assert.True(e.Rechenbar);
        Assert.Equal(0.3837m, e.ThMin);
        Assert.Equal(0.4917m, e.TnMin);
        Assert.Equal((0.98m, 46m), (e.TeMin, e.TrMin));
        Assert.All(e.Vorgaben, v => Assert.Equal("Arbeitsplatz 2101", v.Herkunft));
        Assert.Equal(1.1m, e.Vorgaben.Single(v => v.Feld == "kalibrierfaktor").Wert);
        Assert.Contains(e.Rechenweg, z => z.StartsWith("th = Σ th der Elemente · Kalibrierfaktor = 0,349 · 1,1 (Arbeitsplatz 2101)", StringComparison.Ordinal));
        Assert.Contains(e.Rechenweg, z => z.Contains("25 s (Vorgabe Arbeitsplatz 2101)", StringComparison.Ordinal));
    }

    [Fact]
    public void Eingabe_im_Kopf_uebersteuert_die_Vorgabe_und_ohne_Arbeitsplatz_gilt_der_Standard()
    {
        var platz = Platz(new Arbeitsplatzvorgaben(12m, 40m, 6m, 25m, 1.5m, 1.1m));

        var eingabe = Detailrechner.Berechne(Auftrag([Absatz], Kopf with { VerteilzeitProzent = 10m }, wechselS: null), platz);
        var standard = Detailrechner.Berechne(Auftrag([Absatz]));

        Assert.Equal(0.96m, eingabe.TeMin);
        Assert.Equal("Eingabe", eingabe.Vorgaben.Single(v => v.Feld == "verteilzeitProzent").Herkunft);
        Assert.Equal("Arbeitsplatz 2101", eingabe.Vorgaben.Single(v => v.Feld == "grundruestzeitMin").Herkunft);
        // Standard wie bisher: zv 10 %, 30 min, 5 min je Werkzeug, 2 s je Schnitt, Faktor 1
        Assert.Equal((0.86m, 35m), (standard.TeMin, standard.TrMin));
        Assert.Equal([10m, 30m, 5m, 2m, 1m], standard.Vorgaben.Where(v => v.Feld != "werkstueckwechselS").Select(v => v.Wert!.Value));
        Assert.All(standard.Vorgaben.Where(v => v.Feld != "werkstueckwechselS"), v => Assert.Equal("Standard", v.Herkunft));
        Assert.Equal("fehlt", standard.Vorgaben.Single(v => v.Feld == "werkstueckwechselS").Herkunft);
        Assert.False(Detailrechner.Berechne(Auftrag([Absatz], wechselS: null)).Rechenbar);
    }

    // ---------- Schnittwertstand ----------

    [Fact]
    public void Verwendete_Schnittwerte_werden_gemeldet_und_der_Stand_geht_vor_der_Tabelle()
    {
        var ohneStand = Detailrechner.Berechne(Auftrag([Absatz]));
        Assert.Equal(["schruppen", "schlichten"], ohneStand.VerwendeteSchnittwerte.Select(s => s.Bearbeitung));
        Assert.Empty(ohneStand.GeaenderteSchnittwerte);

        // Stand von damals: Schruppen mit vc 250 (heute 200 in der Tabelle)
        var alt = Schnittwerte.Richtwertquelle.Finde("P2", "schruppen", "HM")! with { VcMMin = 250m, Herkunft = Schnittwerte.HerkunftFirma };
        var mitStand = Detailrechner.Berechne(Auftrag([Absatz], stand: [alt]));

        Assert.True(mitStand.ThMin < ohneStand.ThMin);
        Assert.Equal(250m, mitStand.VerwendeteSchnittwerte.Single(s => s.Bearbeitung == "schruppen").VcMMin);
        var aenderung = Assert.Single(mitStand.GeaenderteSchnittwerte);
        Assert.Equal("P2/HM Drehen Schruppen: vc 250 → 200 m/min", aenderung.Text);
        Assert.Contains(mitStand.Elemente.Single().Rechenweg, z => z.Contains("Stand vom Übernehmen", StringComparison.Ordinal));
    }

    [Fact]
    public void Neu_rechnen_ohne_Stand_nimmt_die_aktuelle_Tabelle_und_ungenutzter_Stand_meldet_nichts()
    {
        var alt = Schnittwerte.Richtwertquelle.Finde("P2", "schruppen", "HM")! with { VcMMin = 250m };
        var aktuell = Detailrechner.Berechne(Auftrag([Absatz]));
        var andereGruppe = Detailrechner.Berechne(Auftrag([Absatz], Kopf.MitAuswahl(Zerspanungskopf.Werkstoffgruppe, "P3"), stand: [alt]));

        Assert.Equal(aktuell.TeMin, Detailrechner.Berechne(Auftrag([Absatz], stand: [])).TeMin);
        Assert.Empty(andereGruppe.GeaenderteSchnittwerte);
        Assert.All(andereGruppe.VerwendeteSchnittwerte, s => Assert.Equal("P3", s.Werkstoffgruppe));
    }

    [Fact]
    public void Ungueltiger_Schnittwertstand_wird_beim_Speichern_abgelehnt()
    {
        var zeile = Schnittwerte.Richtwertquelle.Finde("P2", "schruppen", "HM")!;

        Assert.Null(Detailrechner.PruefeFormal(Auftrag([Absatz], stand: [zeile])));
        Assert.Contains("doppelt", Detailrechner.PruefeFormal(Auftrag([Absatz], stand: [zeile, zeile])), StringComparison.Ordinal);
        Assert.NotNull(Detailrechner.PruefeFormal(Auftrag([Absatz], stand: [zeile with { Werkstoffgruppe = "P" }])));
        Assert.NotNull(Detailrechner.PruefeFormal(Auftrag([Absatz], stand: [zeile with { VcMMin = 0m }])));
    }
}
