using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Erweiterungspunkt Detailtechnologie (Paket 5a): Vertrag für jeden Baustein, Kopf ohne Vorbelegung, Technologie ohne Baustein,
/// getrennte Maschinen- und Personenzeit, Richtwerttabellen mit „Stand von damals“. Drehen selbst: DetailkalkulationTests.
/// </summary>
public class DetailtechnologieTests
{
    private static readonly Detailtechnologien MitPresse = new([.. Detailtechnologien.Standard.Alle, new Testpresse()]);

    public static TheoryData<string> Bausteine() => [.. MitPresse.Alle.Select(t => t.Kennung)];

    private static IDetailtechnologie T(string kennung) => MitPresse.Finde(kennung)!;

    // ---- Vertrag je Technologie ----

    [Theory]
    [MemberData(nameof(Bausteine))]
    public void Baustein_hat_Katalogkennung_eindeutige_Felder_und_gekennzeichnete_Richtwerte(string kennung)
    {
        var t = T(kennung);
        Assert.Equal(t.Bezeichnung, Ressourcen.Contracts.Technologie.Finde(t.Kennung)?.Bezeichnung);
        Assert.True(t.Regelwerk >= 1);
        Assert.Equal(t.Kopffelder.Count, t.Kopffelder.Select(k => k.Name).Distinct().Count());
        Assert.DoesNotContain(t.Kopffelder, k => Zeitvorgabefeld.Alle.Any(z => z.Name == k.Name));
        Assert.All(t.Kopffelder, k =>
        {
            Assert.Matches("^[a-z][A-Za-z0-9]*$", k.Name);
            // Nichts vorbelegt: Vorschläge nur mit sichtbarer Herkunft.
            Assert.Null(k.Standard);
            Assert.Equal(k.Typ == Parametertyp.Auswahl, k.Auswahlwerte is { Count: > 0 });
        });
        Assert.All(t.Zeitvorgaben, z => Assert.Contains(z, Zeitvorgabefeld.Alle));
        Assert.Equal(t.Elemente.Typen.Count, t.Elemente.Typen.Select(e => e.Kuerzel).Distinct().Count());
        Assert.All(t.Elemente.Beschreibungen(), e =>
        {
            Assert.InRange(e.Kuerzel.Length, 1, 3);
            Assert.All(e.Parameter.Where(p => p.Typ != Parametertyp.Schalter), p => Assert.True(p.Min is not null && p.Max is not null && p.Min <= p.Max, $"{e.Typ}.{p.Name}: Grenzen"));
        });
        Assert.All(t.Tabellen, tab =>
        {
            Assert.InRange(tab.Schluessel.Count, 1, Richtwerttabelle.MaxSchluessel);
            Assert.All(tab.Richtwerte, r =>
            {
                Assert.Equal(tab.Schluessel.Count, r.Schluessel.Count);
                Assert.Equal(tab.Spalten.Select(s => s.Name), r.Werte.Keys);
                Assert.All(tab.Spalten, s => Assert.InRange(r.Werte[s.Name], s.Min, s.Max));
            });
        });
        Assert.All(Richtwertbestand.Mitgeliefert([t]), z => Assert.Equal((Schnittwerte.HerkunftRichtwert, Schnittwerte.RichtwertHinweis), (z.Herkunft, z.Hinweis)));
    }

    [Theory]
    [MemberData(nameof(Bausteine))]
    public void Leerer_Auftrag_meldet_fehlende_Pflichtfelder_am_Feld_statt_einer_Ausnahme(string kennung)
    {
        var t = T(kennung);
        var alle = t.Elemente.Typen.Select(e => new Elementeingabe(e.Typ, null, null, new Dictionary<string, decimal?>())).ToList();
        var e = Detailrechner.Berechne(new Detailauftrag(Detailkopf.Leer, [new Aufspannung(null, 0m, 0m, alle)], Technologie: kennung, Regelwerk: t.Regelwerk), technologien: MitPresse);

        Assert.False(e.Rechenbar);
        Assert.Equal((kennung, t.Regelwerk), (e.Technologie, e.Regelwerk));
        var pflicht = t.Kopffelder.Where(k => !k.Optional).Select(k => k.Name).Order();
        Assert.Equal(pflicht, e.Meldungen.Where(m => m.Schwere == Schwere.Fehler && m.Position is null && m.Aufspannung is null).Select(m => m.Parameter!).Order());
        Assert.True(e.TeMin >= 0m && e.TrMin >= 0m && e.PersonenzeitMin >= 0m);
    }

    /// <summary>Gespeicherte Details benutzen diese Namen: umbenennen hieße Bestand verlieren.</summary>
    [Fact]
    public void Feldschluessel_des_Drehens_sind_stabil()
    {
        var t = new Drehtechnologie();
        Assert.Equal(["werkstoffgruppe", "schneidstoff", "ausgangsdurchmesserMm", "rohteillaengeMm"], t.Kopffelder.Select(k => k.Name));
        Assert.Equal(["abstechen", "ausdrehen", "bohren", "bohren-zentrisch", "einstich", "fase", "gewindebohren", "gewindedrehen", "gewindeformen", "kegel", "laengsdrehen", "plandrehen", "planzeit", "reiben", "senken"],
            t.Elemente.Typen.Select(e => e.Typ).Order(StringComparer.Ordinal));
    }

    // ---- Nutzerbefund: nichts vorbelegt ----

    [Fact]
    public void Drehen_ohne_Werkstoffgruppe_und_Schneidstoff_verlangt_beide_einmal_im_Kopf()
    {
        var absatz = new Elementeingabe("laengsdrehen", null, null, new Dictionary<string, decimal?> { ["dVon"] = 40m, ["dBis"] = 30m, ["laenge"] = 50m });
        var e = Detailrechner.Berechne(new Detailauftrag(Detailkopf.Leer, [new Aufspannung(null, 20m, 0m, [absatz, absatz])]));

        Assert.Equal(["Werkstoffgruppe fehlt.", "Schneidstoff fehlt."], e.Meldungen.Select(m => m.Text));
        // Am Element steht, worauf es wartet; in der Summe nicht noch einmal je Element.
        Assert.All(e.Elemente, x => Assert.Contains(x.Meldungen, m => m.Text.Contains("im Kopf wählen", StringComparison.Ordinal)));
    }

    [Fact]
    public void Technologie_ohne_Baustein_ist_nicht_rechenbar_mit_Hinweis_auf_Zeiten_von_Hand()
    {
        var auftrag = new Detailauftrag(Detailkopf.Leer, [], Technologie: "lasern", Regelwerk: 1);
        const string text = "Für Lasern gibt es noch keine Detailkalkulation – Zeiten direkt im Arbeitsgang eintragen.";

        var e = Detailrechner.Berechne(auftrag);
        Assert.Equal((false, "lasern", text, "technologie"), (e.Rechenbar, e.Technologie, e.Meldungen.Single().Text, e.Meldungen[0].Parameter));
        Assert.Equal(text, Detailrechner.PruefeFormal(auftrag));
        Assert.Contains("unbekannt", Detailrechner.PruefeFormal(auftrag with { Technologie = "raeumen" }), StringComparison.Ordinal);
        Assert.Contains("fehlt", Detailrechner.PruefeFormal(auftrag with { Technologie = null! }), StringComparison.Ordinal);
    }

    [Fact]
    public void Formale_Pruefung_kennt_Regelwerk_Elemente_der_Technologie_und_Groesse_des_Kopfs()
    {
        var auftrag = Testpresse.Auftrag(25m);
        Assert.Null(Detailrechner.PruefeFormal(auftrag, MitPresse));
        Assert.Equal("Regelwerk 2 gibt es für Plattenpressen nicht (aktuell 1).", Detailrechner.PruefeFormal(auftrag with { Regelwerk = 2 }, MitPresse));
        // Drehelement in der Presse: gibt es dort nicht; in der Bausteinbibliothek (alle Technologien) schon.
        var fremd = new Elementeingabe("laengsdrehen", null, null, new Dictionary<string, decimal?>());
        Assert.Equal("Elementtyp „laengsdrehen“ ist unbekannt.", Detailrechner.PruefeFormal(auftrag with { Aufspannungen = [new Aufspannung(null, 1m, 0m, [fremd])] }, MitPresse));
        Assert.Null(Detailrechner.PruefeElemente([fremd], MitPresse.FindeElement));
        Assert.Null(MitPresse.FindeElement("raeumen"));
        var gross = Enumerable.Range(0, Detailrechner.MaxKopfwerte + 1).ToDictionary(i => $"w{i}", i => (decimal?)i);
        Assert.Contains("höchstens", Detailrechner.PruefeFormal(auftrag with { Kopf = auftrag.Kopf with { Werte = gross } }, MitPresse), StringComparison.Ordinal);
        Assert.Contains("höchstens", Detailrechner.PruefeFormal(auftrag with { Kopf = auftrag.Kopf.MitAuswahl("x", new string('a', 101)) }, MitPresse), StringComparison.Ordinal);
        var zeile = new Richtwertzeile("plattenpressen", "zeiten", ["PE"], new Dictionary<string, decimal> { ["halten"] = 1m });
        Assert.Null(Detailrechner.PruefeFormal(Testpresse.Auftrag(25m, stand: [zeile]), MitPresse));
        Assert.Contains("Richtwertstand", Detailrechner.PruefeFormal(Testpresse.Auftrag(25m, stand: [zeile with { Tabelle = "andere" }]), MitPresse), StringComparison.Ordinal);
        Assert.Contains("Richtwertstand", Detailrechner.PruefeFormal(Testpresse.Auftrag(25m, stand: [zeile with { Technologie = "drehen" }]), MitPresse), StringComparison.Ordinal);
    }

    // ---- Arbeitsplatz und Technologie ----

    [Fact]
    public void Passt_die_Technologie_nicht_zum_Arbeitsplatz_warnt_es_und_rechnet_gleich_weiter()
    {
        var auftrag = Demo.Beispielkalkulation.WelleDetail();
        var maschine = Demo.Beispielkalkulation.DrehenCnc;
        var passend = Detailrechner.Berechne(auftrag, maschine with { Technologien = ["fraesen", "drehen"] });
        var unpassend = Detailrechner.Berechne(auftrag, maschine with { Technologien = ["lasern", "kanten"] });

        Assert.DoesNotContain(passend.Meldungen, m => m.Parameter == "technologie");
        var m = Assert.Single(unpassend.Meldungen, m => m.Parameter == "technologie");
        Assert.Equal((Schwere.Warnung, "Das Detail (Drehen) passt nicht zum Arbeitsplatz 2101 (Lasern, Kanten): Technologie wechseln oder Arbeitsplatz prüfen."), (m.Schwere, m.Text));
        Assert.True(unpassend.Rechenbar);
        Assert.Equal((passend.TeMin, passend.TrMin), (unpassend.TeMin, unpassend.TrMin));
        Assert.DoesNotContain(Detailrechner.Berechne(auftrag, maschine with { Technologien = [] }).Meldungen, x => x.Parameter == "technologie");
    }

    // ---- Maschinen- und Personenzeit ----

    /// <summary>
    /// Von Hand: Dicke 25 mm · 1,5 min/mm = 37,5 min mannlos; Füllen und Entformen 600 s = 10 min mit Person.
    /// Maschine (37,5 + 10) · 1,1 = 52,25 min; Person 10 · 1,1 = 11,00 min; Bedienanteil 10 / 47,5 = 0,2105.
    /// </summary>
    [Fact]
    public void Mannlose_Hauptzeit_zaehlt_fuer_die_Maschine_nicht_fuer_die_Person()
    {
        var e = Detailrechner.Berechne(Testpresse.Auftrag(25m), technologien: MitPresse);

        Assert.True(e.Rechenbar);
        Assert.Equal((52.25m, 52.25m, 11m, 0.2105m), (e.TeMin, e.MaschinenzeitMin, e.PersonenzeitMin, e.Bedienanteil!.Value));
        Assert.Equal("Personenzeit = (th mit Person + tn) · (1 + zv) = (0 + 10) · (1 + 10 %) = 11 min; Bedienanteil = Personenzeit / Maschinenzeit = 0,2105", e.Rechenweg[^1]);
        Assert.Contains("Halten = 1,5 min/mm (Haltezeiten PE, Richtwert)", e.Elemente[0].Rechenweg);
        Assert.Equal("Pressung 1", e.Aufspannungen[0].Bezeichnung);
        // Kalibrierfaktor 2 verlängert nur die mannlose Hauptzeit: (75 + 10) · 1,1 = 93,5; die Person bleibt bei 11.
        var kalibriert = Detailrechner.Berechne(Testpresse.Auftrag(25m), Maschinendaten.Keine with { Vorgaben = new Arbeitsplatzvorgaben(Kalibrierfaktor: 2m) }, technologien: MitPresse);
        Assert.Equal((93.5m, 11m), (kalibriert.MaschinenzeitMin, kalibriert.PersonenzeitMin));
        // Ohne jede Zeit bleibt es bei einer Person (kein Teilen durch 0).
        var ohne = Testpresse.Auftrag(25m, wechselS: 0m);
        Assert.Equal(1m, Detailrechner.Berechne(ohne with { Aufspannungen = [ohne.Aufspannungen[0] with { Elemente = [] }] }, technologien: MitPresse).Bedienanteil);
    }

    [Property(MaxTest = 200)]
    public Property Personenzeit_waechst_nur_mit_der_Arbeit_der_Person_und_liegt_zwischen_0_und_der_Maschinenzeit() =>
        Prop.ForAll(
            (from dicke in Gen.Choose(1, 200) from mehr in Gen.Choose(0, 100) from wechsel in Gen.Choose(0, 3600) select (dicke, mehr, wechsel)).ToArbitrary(),
            x =>
            {
                Detailergebnis R(int dicke, int wechsel) => Detailrechner.Berechne(Testpresse.Auftrag(dicke, wechselS: wechsel), technologien: MitPresse);
                var a = R(x.dicke, x.wechsel);
                var dicker = R(x.dicke + x.mehr, x.wechsel);
                return a.PersonenzeitMin >= 0m && a.PersonenzeitMin <= a.MaschinenzeitMin && a.MaschinenzeitMin == a.TeMin
                    && dicker.PersonenzeitMin == a.PersonenzeitMin && dicker.MaschinenzeitMin >= a.MaschinenzeitMin
                    && Math.Abs((a.Bedienanteil!.Value * a.MaschinenzeitMin) - a.PersonenzeitMin) <= 0.02m + (0.00005m * a.MaschinenzeitMin);
            });

    // ---- Richtwerttabellen ----

    [Fact]
    public void Eigene_Richtwerte_gehen_vor_und_der_Stand_vom_Uebernehmen_geht_vor_beiden()
    {
        Richtwertzeile Zeile(decimal halten) => new("plattenpressen", "zeiten", ["PE"], new Dictionary<string, decimal> { ["halten"] = halten }, Schnittwerte.HerkunftFirma);
        var heute = new Richtwertbestand(Schnittwerte.Richtwertquelle, [Zeile(2m)], MitPresse.Alle);

        // Firma 2,0 statt Richtwert 1,5: th = 25 · 2 = 50; PP hat keine eigene Zeile und nimmt den Richtwert 1,8 → 45.
        var firma = Detailrechner.Berechne(Testpresse.Auftrag(25m), werte: heute, technologien: MitPresse);
        Assert.Equal((50m, 45m), (firma.ThMin, Detailrechner.Berechne(Testpresse.Auftrag(25m, pp: true), werte: heute, technologien: MitPresse).ThMin));
        Assert.Equal(2m, Assert.Single(firma.VerwendeteRichtwerte).Werte["halten"]);
        Assert.Empty(firma.GeaenderteRichtwerte);

        // Stand von damals 1,2 gilt weiter (th = 30); der Unterschied zu heute steht im Klartext da.
        var stand = Detailrechner.Berechne(Testpresse.Auftrag(25m, stand: [Zeile(1.2m)]), werte: heute, technologien: MitPresse);
        Assert.Equal(30m, stand.ThMin);
        Assert.Equal("Haltezeiten PE: Halten 1,2 → 2 min/mm", Assert.Single(stand.GeaenderteRichtwerte));
        Assert.Contains("Firma, Stand vom Übernehmen", stand.Elemente[0].Rechenweg[0], StringComparison.Ordinal);
        Assert.Equal(1.2m, Assert.Single(stand.VerwendeteRichtwerte).Werte["halten"]);
    }

    [Fact]
    public void Fehlende_Richtwertzeile_ist_ein_Fehler_am_Element_mit_dem_Weg_zur_Pflege()
    {
        var e = Detailrechner.Berechne(Testpresse.Auftrag(25m), werte: new Richtwertbestand(Schnittwerte.Richtwertquelle), technologien: MitPresse);

        Assert.False(e.Rechenbar);
        Assert.Equal("Kein Richtwert „Halten“ für PE in „Haltezeiten“: Tabelle pflegen (KA11).", Assert.Single(e.Meldungen, m => m.Position == 1).Text);
    }

    [Fact]
    public void Beschreibungen_folgen_dem_Katalog_und_nennen_Technologien_ohne_Baustein()
    {
        var liste = MitPresse.Beschreibungen();
        Assert.Equal(Ressourcen.Contracts.Technologie.Alle.Select(t => t.Kennung).Where(k => k != "sonstige"), liste.Select(b => b.Kennung));
        Assert.Equal(["drehen", "fraesen", "bohren", "plattenpressen"], liste.Where(b => b.Baustein).Select(b => b.Kennung));
        var lasern = liste.Single(b => b.Kennung == "lasern");
        Assert.Empty(lasern.Kopffelder);
        Assert.Null(lasern.Gliederung);
        Assert.Same(Testpresse.Zeiten, liste.Single(b => b.Kennung == "plattenpressen").Tabellen.Single());
    }
}
