using FsCheck.Xunit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Katalog, Rechnung und Texte der Belegangaben (Konzept Belegangaben, Abschnitte 3 und 5–8).</summary>
public class BelegangabenTests
{
    private const string Kurz = "-ISBP";

    private static readonly bool[] Sprachen = [false, true];

    private static string Stufen(Belegregel r) => string.Concat(r.Stufen.Select(s => Kurz[(int)s]));

    private static Positionsangaben Muster(string vorlage, Belegzweck zweck, bool englisch = false, Func<Positionsanfrage, Positionsanfrage>? position = null, Func<Belegartikel, Belegartikel>? artikel = null)
    {
        var (p, a) = Belegmuster.Fuer(vorlage, zweck, englisch);
        return Belegangaben.Erzeugen(position?.Invoke(p) ?? p, artikel?.Invoke(a) ?? a, Belegkatalog.Vorgabe(vorlage), "1/0");
    }

    /// <summary>
    /// Abschnitt 3 von Hand abgeschrieben. Spalten: Anfrage, Bestellung, Angebot, Auftragsbestätigung, Lieferschein, Rechnung; P Pflicht, B Pflicht mit Bedingung,
    /// S sinnvoll, I intern, - entfällt.
    /// </summary>
    [Theory]
    [InlineData("granulat", "werkstoff:PPPPPP farbe:PPPPPS rezyklat:PPPPPP herstellertyp:SBIIII gebinde:SPSSP-")]
    [InlineData("masterbatch", "werkstoff:PPPPPP farbe:PPPPPS rezyklat:PPPPPP herstellertyp:SBIIII gebinde:SPSSP-")]
    [InlineData("eigenmischung", "werkstoff:PPPPPP farbe:PPPPPS rezyklat:PPPPPP herstellertyp:SBIIII gebinde:SPSSP-")]
    [InlineData("mahlgut", "werkstoff:PPPPPP farbe:PPPPPP rezyklat:PPPPPP gebinde:SPSSP-")]
    [InlineData("pulverlack", "farbton:PPPPPP glanzgrad:PPSSS- gebinde:SP--P- herstellertyp:SBIIII")]
    [InlineData("stange", "werkstoff:PPPPPP zustand:SBSBBS form:PPPPPP ausfuehrung:SBSSS- laenge:SPSPPS gewicht:SSSSPB norm:SS----")]
    [InlineData("rohr", "werkstoff:PPPPPP zustand:SBSBBS form:PPPPPP ausfuehrung:SBSSS- laenge:SPSPPS gewicht:SSSSPB norm:SS----")]
    [InlineData("profil", "werkstoff:PPPPPP zustand:SBSBBS form:PPPPPP ausfuehrung:SBSSS- laenge:SPSPPS gewicht:SSSSPB norm:SS----")]
    [InlineData("blech", "werkstoff:PPPPPP masse:PPPPPP ausfuehrung:PPPPPS gewicht:SSSSPB zustand:SBSBBS norm:SS----")]
    [InlineData("platte-zukauf", "werkstoff:PPPPPP farbe:PPPPPP rezyklat:PPPPPP plattenoberflaeche:PPPPPP masse:PPPPPP dickentoleranz:SSSSS- flaeche:-SSSPB gewicht:-SSSPB ausgangsdicke:IIIIII")]
    [InlineData("pressplatte", "werkstoff:PPPPPP farbe:PPPPPP rezyklat:PPPPPP plattenoberflaeche:PPPPPP masse:PPPPPP dickentoleranz:SSSSS- flaeche:-SSSPB gewicht:-SSSPB ausgangsdicke:IIIIII")]
    [InlineData("extrusionsprofil", "werkstoff:--PPPP farbe:--PPPP rezyklat:--PPPP zeichnung:--BBBB laenge:--PPPS gewicht:--SSPB")]
    [InlineData("zuschnitt", "werkstoff:PPPPPP zustand:SSSSSS farbe:PPPPPP rezyklat:PPPPPP plattenoberflaeche:PPPPPP stueckzahl:PPPPPP masse:PPPPPP dickentoleranz:SSSBB- kanten:PPPPPS flaeche:-SBBSB gewicht:-SSSPB plattennummer:------ ausgangsdicke:IIIIII")]
    [InlineData("drehteil", "zeichnung:PPPPPP werkstoff:PPPPSS zustand:SBSBS- beschichtung:BBBBSS gewicht:SS--S-")]
    [InlineData("fraesteil", "zeichnung:PPPPPP werkstoff:PPPPSS zustand:SBSBS- beschichtung:BBBBSS gewicht:SS--S-")]
    [InlineData("blechteil", "zeichnung:PPPPPP werkstoff:PPPPSS zustand:SBSBS- beschichtung:BBBBSS gewicht:SS--S-")]
    [InlineData("fertigteil-sonstig", "zeichnung:PPPPPP werkstoff:PPPPSS zustand:SBSBS- beschichtung:BBBBSS gewicht:SS--S-")]
    [InlineData("spritzgussteil", "zeichnung:PPPPPP werkstoff:PPPPSS zustand:SBSBS- beschichtung:BBBBSS gewicht:SS--S- farbe:PPPPPS rezyklat:PPPPPS")]
    [InlineData("montagebaugruppe", "zeichnung:PPPPPP werkstoff:SSSSSS beschichtung:BBBBSS gewicht:SS--S-")]
    [InlineData("schweissbaugruppe", "zeichnung:PPPPPP werkstoff:SSSSSS beschichtung:BBBBSS gewicht:SSSSP-")]
    [InlineData("handelsware", "norm:PPPPPP ausfuehrung:SSSSSS werkstoff:SSSSSS herstellertyp:SBSSS- gebinde:SBSSS-")]
    [InlineData("betriebsstoff", "herstellertyp:SB---- gebinde:SP----")]
    [InlineData("verpackung", "")]
    [InlineData("fremdleistung", "bezugsteil:PPBB-B umfang:PPBB-B")]
    [InlineData("nebenleistung", "bezugsteil:--PP-P umfang:--PP-P")]
    public void Matrix_wie_im_Konzept(string vorlage, string eigene)
    {
        const string allgemein = "kundenSachnummer:IISBBB kundenbestellung:---BBB charge:----B- zeugnis:SBSBB- artikelnummer:SPSPPP kunde:IIIIII betriebsintern:IIIIII";
        var erwartet = eigene.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToDictionary(x => x.Split(':')[0], x => x.Split(':')[1]);
        foreach (var x in allgemein.Split(' '))
        {
            erwartet.TryAdd(x.Split(':')[0], x.Split(':')[1]);
        }
        Assert.Equal(erwartet.OrderBy(x => x.Key, StringComparer.Ordinal), Belegkatalog.Vorgabe(vorlage).ToDictionary(r => r.Angabe, Stufen).OrderBy(x => x.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void Jede_Vorlage_hat_Regeln_fuer_jeden_Belegzweck_und_nur_bekannte_Angaben()
    {
        Assert.All(Artikelvorlagen.Alle, v =>
        {
            var regeln = Belegkatalog.Vorgabe(v.Kennung);
            Assert.NotEmpty(regeln);
            Assert.All(Enum.GetValues<Belegzweck>(), z => Assert.All(regeln, r => Assert.True(Enum.IsDefined(r.Stufe(z)))));
            Assert.All(regeln, r => Assert.NotNull(Belegkatalog.Finde(r.Angabe)));
            Assert.All(regeln, r => Assert.Equal(r.Stufe(Belegzweck.Rechnung), r.Stufe(Belegzweck.Gutschrift)));
        });
        Assert.All(Belegkatalog.Angaben, a => Assert.True(a.Kennung.Length <= 30 && a.Beschriftung.Length > 0 && a.BeschriftungEn.Length > 0));
    }

    /// <summary>Vergleichstexte aus Abschnitt 6.</summary>
    [Theory]
    [InlineData("granulat", Belegzweck.Bestellung, "PE 1000 natur · Neuware · Typ G-1000-N", "Gebinde: 40 Sack zu 25 kg · Werkszeugnis 2.2 · Art.-Nr. 10000001")]
    [InlineData("mahlgut", Belegzweck.Lieferschein, "PE 1000 Schwarz-Bunt · Mahlgut, 100 % Regenerat", "Ihre Bestellung 4500012345, Pos. 20", "Gebinde: 2 Big Bag zu 400 kg · Charge 26-000412 · Art.-Nr. 10000003")]
    [InlineData("pulverlack", Belegzweck.Bestellung, "Farbton RAL 7016 · seidenglänzend · Typ PL-7016-SG", "Gebinde: 3 Karton zu 20 kg · Art.-Nr. 10000004")]
    [InlineData("stange", Belegzweck.Bestellung, "C45 (1.0503) +C · EN 10278 · gezogen h9", "Länge 6.000 mm", "9,86 kg/m, gesamt 591,88 kg · Abnahmeprüfzeugnis 3.1 · Art.-Nr. 20000001")]
    [InlineData("blech", Belegzweck.Bestellung, "1.4301 · kaltgewalzt 2B, einseitig foliert", "3000 × 1500 × 3 mm", "106,65 kg/Stk, gesamt 533,25 kg · Art.-Nr. 20000004")]
    [InlineData("pressplatte", Belegzweck.Angebot, "PE 1000 natur · Neuware · beidseitig gehobelt", "2000 × 1000 × 20 mm", "2,00 m²/Stk · 37,20 kg/Stk, gesamt 186,00 kg · Art.-Nr. 30000005")]
    [InlineData("extrusionsprofil", Belegzweck.Auftragsbestaetigung, "PE 1000 natur · Neuware", "Zeichnung P-118, Index C · Länge 3.000 mm · Ihre Bestellung 4500012345, Pos. 20", "0,42 kg/m, gesamt 252,00 kg · Art.-Nr. 30000004")]
    [InlineData("zuschnitt", Belegzweck.Lieferschein, "PE 1000 natur · Neuware · beidseitig gehobelt", "500 × 300 × 23 mm ± 0,3 · Kanten gefast · Ihre Sachnummer 88-1204 · Ihre Bestellung 4500012345, Pos. 20",
        "0,15 m²/Stk, gesamt 6,00 m² · 3,209 kg/Stk, gesamt 128,34 kg · Charge 26-000398 · Art.-Nr. 40000002")]
    [InlineData("drehteil", Belegzweck.Auftragsbestaetigung, "C45 (1.0503) +QT · brüniert", "Zeichnung Z-2041-07, Index C · Ihre Sachnummer 4711-220 · Ihre Bestellung 4500012345, Pos. 20", "Abnahmeprüfzeugnis 3.1 · Art.-Nr. 50000002")]
    [InlineData("blechteil", Belegzweck.Angebot, "S235JR (1.0038) · pulverbeschichtet RAL 7016, seidenglänzend", "Zeichnung B-0772, Index C", "Art.-Nr. 50000006")]
    [InlineData("spritzgussteil", Belegzweck.Angebot, "PE 1000 natur · Neuware", "Zeichnung K-1205, Index C · Ihre Sachnummer 77120-03", "Art.-Nr. 50000003")]
    [InlineData("montagebaugruppe", Belegzweck.Lieferschein, "Zeichnung M-4410, Index C · Ihre Sachnummer 51-0098 · Ihre Bestellung 4500012345, Pos. 20", "3,60 kg/Stk, gesamt 72,00 kg · Art.-Nr. 60000001")]
    [InlineData("schweissbaugruppe", Belegzweck.Angebot, "S235JR (1.0038) · feuerverzinkt nach EN ISO 1461", "Zeichnung S-2290, Index C", "2,40 kg/Stk, gesamt 24,00 kg · Art.-Nr. 60000004")]
    [InlineData("handelsware", Belegzweck.Bestellung, "ISO 4762, 8.8 · verzinkt", "Art.-Nr. 70000001")]
    [InlineData("betriebsstoff", Belegzweck.Bestellung, "Typ KSS-40", "Gebinde: 2 Fass zu 200 l · Art.-Nr. 80000001")]
    [InlineData("fremdleistung", Belegzweck.Bestellung, "Zu Teil 60000004 Konsole geschweißt, Zeichnung S-2290, Index A", "Verfahren nach EN ISO 1461", "Art.-Nr. 90000001")]
    [InlineData("nebenleistung", Belegzweck.Angebot, "Zu Position 20, Schutzkappe Ø 32", "Spritzgießwerkzeug, 2 Kavitäten")]
    public void Zeilen_wie_in_den_Beispielen(string vorlage, Belegzweck zweck, params string[] zeilen) => Assert.Equal(zeilen, Muster(vorlage, zweck).Zeilen);

    [Theory]
    [InlineData("zuschnitt", "PE 1000 natural · virgin grade · planed on both sides", "500 × 300 × 23 mm ± 0.3 · edges chamfered · Your part no. 88-1204", "0.15 m²/pc, total 6.00 m² · 3.209 kg/pc, total 128.34 kg · Art. no. 40000002")]
    [InlineData("drehteil", "C45 (1.0503) +QT · black oxidised", "Drawing Z-2041-07, revision C · Your part no. 4711-220", "Abnahmeprüfzeugnis 3.1 · Art. no. 50000002")]
    [InlineData("blechteil", "S235JR (1.0038) · powder-coated RAL 7016, semi-gloss", "Drawing B-0772, revision C", "Art. no. 50000006")]
    public void Englische_Angebote_nennen_dieselben_Angaben_englisch(string vorlage, params string[] zeilen) => Assert.Equal(zeilen, Muster(vorlage, Belegzweck.Angebot, englisch: true).Zeilen);

    [Fact]
    public void Hoechstens_drei_Zeilen_und_vollstaendige_Muster_fehlt_nichts()
    {
        Assert.All(Artikelvorlagen.Alle, v => Assert.All(Enum.GetValues<Belegzweck>(), z => Assert.All(Sprachen, en =>
        {
            var angaben = Muster(v.Kennung, z, en);
            Assert.True(angaben.Zeilen.Count <= 3, v.Kennung);
            Assert.True(angaben.Fehlend.All(f => v.Kennung == "fremdleistung" || v.Kennung == "nebenleistung" || f.Kennung is "gebinde" or "stueckzahl" or "charge"),
                $"{v.Kennung}/{z}: {string.Join(", ", angaben.Fehlend.Select(f => f.Klartext))}");
            Assert.DoesNotContain(angaben.Angaben, x => x.Stufe is Angabenstufe.Intern or Angabenstufe.Entfaellt || x.Text.Length == 0);
        })));
    }

    /// <summary>Freie Texte, die niemand übersetzt hat, bleiben ganz deutsch und werden gemeldet, nie halb übersetzt.</summary>
    [Fact]
    public void Unbekannte_deutsche_Texte_bleiben_ganz_und_werden_gemeldet()
    {
        var a = Muster("drehteil", Belegzweck.Angebot, englisch: true, position: p => p with { Zeugnis = null }, artikel: x => x with { Beschichtung = "verzinkt, Kappen schwarz" });
        Assert.Contains("verzinkt, Kappen schwarz", a.Zeilen[0], StringComparison.Ordinal);
        Assert.Equal(["verzinkt, Kappen schwarz"], a.Unuebersetzt);
        Assert.Empty(Muster("drehteil", Belegzweck.Angebot).Unuebersetzt);
    }

    /// <summary>Entschieden 23.12.2026: Werkstoff nur als Text genügt im Angebot, ab der Auftragsbestätigung nicht mehr.</summary>
    [Fact]
    public void Werkstoff_als_Text_genuegt_nur_bis_zum_Angebot()
    {
        static Belegartikel NurText(Belegartikel a) => new(a.Nummer, a.Vorlage) { WerkstoffText = "42CrMo4+QT", Zeichnungsnummer = "Z-1" };
        var angebot = Muster("drehteil", Belegzweck.Angebot, artikel: NurText);
        Assert.StartsWith("Werkstoff laut Zeichnung: 42CrMo4+QT", angebot.Zeilen[0], StringComparison.Ordinal);
        Assert.Empty(angebot.Fehlend);
        var fehlt = Assert.Single(Muster("drehteil", Belegzweck.Auftragsbestaetigung, artikel: NurText).Fehlend);
        Assert.Equal(("werkstoff", "#/t/MM02?artikel=50000002&feld=werkstoff"), (fehlt.Kennung, fehlt.Sprungziel));
        Assert.Contains("42CrMo4+QT", fehlt.Klartext, StringComparison.Ordinal);
    }

    /// <summary>Der Zustand der Zeichnung geht nicht verloren, auch wenn das Feld leer ist; „C45E“ ist nicht C45.</summary>
    [Fact]
    public void Zustand_und_Werkstoff_laut_Zeichnung()
    {
        Belegartikel Mit(Belegartikel a, string text) => a with { Zustand = null, WerkstoffText = text };
        Assert.StartsWith("C45 (1.0503) +QT · ", Muster("drehteil", Belegzweck.Angebot, artikel: a => Mit(a, "C45+QT")).Zeilen[0], StringComparison.Ordinal);
        Assert.StartsWith("Werkstoff laut Zeichnung: C45E · ", Muster("drehteil", Belegzweck.Angebot, artikel: a => Mit(a, "C45E")).Zeilen[0], StringComparison.Ordinal);
        Assert.StartsWith("C45 (1.0503) · ", Muster("drehteil", Belegzweck.Auftragsbestaetigung, artikel: a => Mit(a, "C45E")).Zeilen[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("werkstoff", "#/t/MM02?artikel=30000001&feld=werkstoff")]
    [InlineData("plattenoberflaeche", "#/t/MM02?artikel=30000001&feld=oberflaeche")]
    [InlineData("farbe", "#/t/MM02?artikel=30000001&feld=farbe")]
    [InlineData("masse", "#/t/MM02?artikel=40000002&feld=laenge")]
    public void Zuschnitt_ohne_Pflichtangabe_springt_zur_Platte_oder_zum_Zuschnitt(string kennung, string ziel)
    {
        var a = Muster("zuschnitt", Belegzweck.Angebot, artikel: x => (x with { Ausgangsartikel = "30000001" }) switch
        {
            var y when kennung == "werkstoff" => y with { Werkstoffname = null },
            var y when kennung == "plattenoberflaeche" => y with { Oberflaeche = null },
            var y when kennung == "farbe" => y with { Farbe = null, Sorte = "REIN" },
            var y => y with { Masse = new(25m) },
        });
        Assert.Equal(ziel, a.Fehlend.First(f => f.Kennung == kennung).Sprungziel);
    }

    [Fact]
    public void Zuschnitt_aus_Blech_nennt_die_Ausfuehrung_als_Oberflaeche_und_keine_Neuware()
    {
        static Belegartikel Blech(Belegartikel a) => new(a.Nummer, a.Vorlage)
        {
            Werkstoffart = Werkstoffart.Edelstahl,
            Werkstoffname = "1.4301",
            Werkstoffnummer = "1.4301",
            Form = Halbzeugform.Blech,
            DichteGcm3 = 7.9m,
            Ausfuehrung = "kaltgewalzt 2B",
            Ausgangsartikel = "20000004",
        };
        var position = Muster("zuschnitt", Belegzweck.Angebot, position: p => p with { Zuschnitt = new(200m, 100m, 3m), Chargen = [] }, artikel: Blech);
        Assert.Equal(("1.4301 · kaltgewalzt 2B", "200 × 100 × 3 mm · Kanten sägerau"), (position.Zeilen[0], position.Zeilen[1]));
        Assert.Empty(position.Fehlend);
        var ohne = Muster("zuschnitt", Belegzweck.Angebot, position: p => p with { Zuschnitt = new(200m, 100m, 3m), Chargen = [] }, artikel: a => Blech(a) with { Ausfuehrung = null });
        Assert.Equal("#/t/MM02?artikel=20000004&feld=ausfuehrung", Assert.Single(ohne.Fehlend).Sprungziel);
    }

    /// <summary>
    /// Abschnitt 7, Zeilen 1–3: 1,2 × 0,8 = 0,96 m² × 10 = 9,60 m²; 120 × 80 × 2 cm = 19 200 cm³ × 0,93 = 17,856 kg × 10 = 178,56 kg (nicht 10 × 17,86 = 178,60).
    /// </summary>
    [Fact]
    public void Zuschnitt_nach_Mass_rechnet_Flaeche_und_Gewicht_ungerundet()
    {
        var a = Muster("zuschnitt", Belegzweck.Angebot, artikel: x => x with { Nummer = "30000003", Farbe = "schwarz", Sorte = "Schwarz", Rezyklat = Rezyklatart.Rezyklat, KundenSachnummer = null },
            position: p => p with { Menge = 9.6m, Einheit = "M2", Stueckzahl = 10m, Preiseinheit = "M2", Zuschnitt = new(1200m, 800m, 20m, Dickentoleranz: new(0.5m, 0.5m), MasstoleranzMm: 2m) });
        Assert.Equal(["PE 1000 schwarz · Regenerat · beidseitig gehobelt", "1200 × 800 (± 2) × 20 mm ± 0,5 · Kanten gefast",
            "0,96 m²/Stk · 17,856 kg/Stk, gesamt 178,56 kg"], a.Zeilen);
        // Die Nummer unserer Platte steht ab Werk auf keinem Beleg und fehlt dort auch nicht.
        Assert.All(Enum.GetValues<Belegzweck>(), zweck =>
        {
            var b = Muster("zuschnitt", zweck, position: p => p with { Zuschnitt = new(1200m, 800m, 20m) });
            Assert.DoesNotContain(b.Angaben, x => x.Kennung is "artikelnummer" or "plattennummer");
            Assert.DoesNotContain(b.Fehlend, x => x.Kennung is "artikelnummer" or "plattennummer");
        });
        Assert.Equal("10 Stk", a.Angaben.Single(x => x.Kennung == "stueckzahl").Text);
        Assert.Contains(Muster("zuschnitt", Belegzweck.Angebot, position: p => p with { Menge = 9.6m, Einheit = "M2" }).Fehlend, f => f.Kennung == "stueckzahl" && f.Sprungziel is null);
    }

    private static IReadOnlyList<Belegregel> BisStand2(string artikelnummer) =>
        [.. Belegkatalog.Vorgabe("zuschnitt").Where(r => r.Angabe != "plattennummer").Select(r => r.Angabe != "artikelnummer" ? r
            : r with { Stufen = [.. artikelnummer.Select(c => c switch { 'P' => Angabenstufe.Pflicht, 'S' => Angabenstufe.Sinnvoll, _ => Angabenstufe.Entfaellt })] })];

    /// <summary>Gespeicherte Regeln aus der Zeit, als beide Nummern eine Angabe waren: Eigenes gilt für beide weiter, die alte Vorgabe weicht der neuen.</summary>
    [Theory]
    [InlineData("SS-PPP", "SPSPPP", "------")]
    [InlineData("SSSPPP", "SPSPPP", "--S---")]
    [InlineData("SS---P", "SPS--P", "------")]
    [InlineData("PPPSSS", "PPPSSS", "PPPSSS")]
    public void Gespeicherte_Regeln_vor_der_Trennung_gelten_weiter(string alt, string artikelnummer, string plattennummer)
    {
        var wirksam = Belegkatalog.Wirksam("zuschnitt", BisStand2(alt));
        Assert.Equal((artikelnummer, plattennummer), (Stufen(wirksam.Single(r => r.Angabe == "artikelnummer")), Stufen(wirksam.Single(r => r.Angabe == "plattennummer"))));
        // Einmal neu gesichert, ändert die Übernahme nichts mehr.
        Assert.All(wirksam.Zip(Belegkatalog.Wirksam("zuschnitt", wirksam)), x => Assert.True(x.First.Gleich(x.Second)));
        Assert.Equal(Belegkatalog.Vorgabe("zuschnitt").Count, wirksam.Count);
    }

    [Fact]
    public void Im_Angebot_eingeschaltete_Plattennummer_bleibt_gedruckt_und_der_Standardzuschnitt_nennt_seine_eigene()
    {
        var regeln = Belegkatalog.Wirksam("zuschnitt", BisStand2("SSSPPP"));
        var (position, artikel) = Belegmuster.Fuer("zuschnitt", Belegzweck.Angebot);
        Assert.Contains("aus Platte 30000001", Belegangaben.Erzeugen(position with { Zuschnitt = new(1200m, 800m, 20m) }, artikel with { Nummer = "30000001" }, regeln, "").Zeilen[^1], StringComparison.Ordinal);
        var standard = Belegangaben.Erzeugen(position, artikel, regeln, "").Zeilen[^1];
        Assert.Contains("Art.-Nr. 40000002", standard, StringComparison.Ordinal);
        Assert.DoesNotContain("aus Platte", standard, StringComparison.Ordinal);
    }

    /// <summary>Ohne Vereinbarung gelten die Vorgaben, an der Position geht jede anders. Eine ganze Platte wird nicht auf Länge und Breite gesägt.</summary>
    [Fact]
    public void Toleranzen_kommen_aus_der_Vorgabe_und_die_Position_geht_vor()
    {
        static string Mass(string vorlage, Oberflaeche oberflaeche, Positionszuschnitt? z, bool englisch = false, Toleranzvorgaben? vorgaben = null) => Muster(vorlage, Belegzweck.Angebot, englisch,
            p => p with { Zuschnitt = z }, a => a with { DickentoleranzMm = null, Oberflaeche = oberflaeche, Toleranzvorgaben = vorgaben ?? Toleranzvorgaben.Auslieferung }).Angaben.Where(x => x.Kennung is "masse" or "dickentoleranz").Aggregate("", (t, x) => t + " " + x.Text).Trim();
        var z = new Positionszuschnitt(500m, 300m, 25m);
        Assert.Equal("500 × 300 (DIN ISO 2768-m) × 25 mm ± 0,2", Mass("zuschnitt", Oberflaeche.Gehobelt, z));
        Assert.Equal("500 × 300 (DIN ISO 2768-m) × 25 mm −0/+4", Mass("zuschnitt", Oberflaeche.Pressblank, z));
        // Dünner als die Platte heißt gehobelt.
        Assert.EndsWith("× 23 mm ± 0,2", Mass("zuschnitt", Oberflaeche.Pressblank, z with { DickeMm = 23m }), StringComparison.Ordinal);
        Assert.Equal("500 × 300 (± 2) × 25 mm −0/+0,5", Mass("zuschnitt", Oberflaeche.Gehobelt, z with { Dickentoleranz = new(0m, 0.5m), MasstoleranzMm = 2m }));
        Assert.EndsWith("mm −0/+0.5", Mass("zuschnitt", Oberflaeche.Gehobelt, z with { Dickentoleranz = new(0m, 0.5m) }, englisch: true), StringComparison.Ordinal);
        Assert.Equal("500 × 300 (DIN ISO 2768-f) × 25 mm ± 0,1", Mass("zuschnitt", Oberflaeche.Gehobelt, z, vorgaben: new(new(0.1m, 0.1m), new(0m, 4m), "DIN ISO 2768-f")));
        Assert.Equal("2000 × 1000 × 20 mm −0/+4", Mass("pressplatte", Oberflaeche.Pressblank, null));
    }

    /// <summary>Entschieden: bis 30 mm ± 0,2, über 30 bis 120 mm ± 0,3, darüber ± 0,5. Zuschnitte und pressblanke Platten folgen weiter ihrer Oberfläche.</summary>
    [Theory]
    [InlineData(20, "± 0,2")]
    [InlineData(30, "± 0,2")]
    [InlineData(30.1, "± 0,3")]
    [InlineData(120, "± 0,3")]
    [InlineData(120.1, "± 0,5")]
    public void Ganze_gehobelte_Platten_haben_ihre_Toleranz_nach_der_Dicke(double dicke, string erwartet)
    {
        static (string? Text, Dickentoleranz? Vorgabe) Toleranz(decimal mm, Oberflaeche oberflaeche, string vorlage = "pressplatte", Positionszuschnitt? z = null, Dickentoleranz? vereinbart = null, Toleranzvorgaben? vorgaben = null, decimal? endstaerke = null)
        {
            var a = Muster(vorlage, Belegzweck.Angebot, false, p => p with { Zuschnitt = z, Dickentoleranz = vereinbart },
                a => a with { DickentoleranzMm = null, Oberflaeche = oberflaeche, Endstaerke = endstaerke, Masse = a.Masse with { Mass1 = mm }, Toleranzvorgaben = vorgaben ?? Toleranzvorgaben.Auslieferung });
            return (a.Angaben.SingleOrDefault(x => x.Kennung == "dickentoleranz")?.Text, a.Dickenvorgabe);
        }
        var mm = (decimal)dicke;
        Assert.Equal(erwartet, Toleranz(mm, Oberflaeche.Gehobelt).Text);
        Assert.Equal("−0/+4", Toleranz(mm, Oberflaeche.Pressblank).Text);
        Assert.Equal("± 0,2", Toleranz(mm, Oberflaeche.Gehobelt, z: new(500m, 300m, mm)).Text);
        Assert.Equal("± 0,2", Toleranz(mm, Oberflaeche.Gehobelt, "zuschnitt").Text);
        // An der Position vereinbart: Der Beleg nennt sie, die Vorgabe bleibt daneben sichtbar.
        var eigene = Toleranz(mm, Oberflaeche.Gehobelt, vereinbart: new(0m, 1m));
        Assert.Equal(("−0/+1", erwartet), (eigene.Text, Toleranzvorgaben.Text(eigene.Vorgabe!, false)));
        // Eigene Grenzen des Mandanten.
        Assert.Equal("± 0,5", Toleranz(mm, Oberflaeche.Gehobelt, vorgaben: Toleranzvorgaben.Auslieferung with { Platte = Plattentoleranzen.Auslieferung with { DuennBisMm = 5m, MittelBisMm = 10m } }).Text);
    }

    [Fact]
    public void Stufen_der_Plattentoleranz_werden_geprueft()
    {
        var gut = Plattentoleranzen.Auslieferung;
        Assert.Empty(gut.Pruefe());
        Assert.Equal(["mittelBisMm"], (gut with { MittelBisMm = 30m }).Pruefe().Keys);
        Assert.Equal(["duennBisMm"], (gut with { DuennBisMm = 0m }).Pruefe().Keys);
        Assert.Equal(["mittelBisMm"], (gut with { MittelBisMm = 1000.1m }).Pruefe().Keys);
        Assert.Equal(["duenn", "dick"], (gut with { Duenn = new(0m, 0m), Dick = null! }).Pruefe().Keys);
    }

    [Fact]
    public void Dickentoleranz_aus_zwei_Feldern()
    {
        Assert.Null(Dickentoleranz.Aus(null, null));
        Assert.Equal((new(0.3m, 0.3m), new(0m, 0.5m), new(0.4m, 0m)), (Dickentoleranz.Aus(0.3m, null)!, Dickentoleranz.Aus(0.5m, 0m)!, Dickentoleranz.Aus(null, 0.4m)!));
        Assert.All([new(0m, 0m), new(-1m, 1m), new(0.0001m, 1m), new(0m, 101m)], (Dickentoleranz t) => Assert.NotNull(Toleranzvorgaben.Pruefe(t)));
        Assert.Null(Toleranzvorgaben.Pruefe(new(0m, 4m)));
    }

    /// <summary>Zeile 4: 50 × 30 × 2,3 cm = 3 450 cm³ × 0,93 = 3,2085 kg × 40 = 128,34 kg; mit der Ausgangsdicke 25 mm wären es 139,50 kg.</summary>
    [Fact]
    public void Zwischenstaerke_wiegt_mit_der_Endstaerke_und_die_Ausgangsdicke_steht_nirgends()
    {
        var a = Muster("zuschnitt", Belegzweck.Rechnung, position: p => p with { Zuschnitt = new(500m, 300m, 23m) });
        Assert.Contains("3,209 kg/Stk, gesamt 128,34 kg", a.Zeilen[2], StringComparison.Ordinal);
        Assert.DoesNotContain(a.Zeilen, z => z.Contains("25", StringComparison.Ordinal) && !z.Contains("4500012345", StringComparison.Ordinal));
    }

    /// <summary>
    /// 1250 × 500 × 20 mm: 0,625 m² und 12,5 dm³ × 0,93 = 11,625 kg je Stück; × 12 = 139,50 kg. Mit zwei Stellen ergäbe 11,63 × 12 = 139,56 und 0,63 × 12 = 7,56 statt 7,50 m².
    /// Zwei Stellen bleiben, wo sie genügen: 1000 × 1000 mm sind 1,00 m² und 18,60 kg.
    /// </summary>
    [Theory]
    [InlineData(1250, 500, 12, false, "0,625 m²/Stk · 11,625 kg/Stk, gesamt 139,50 kg")]
    [InlineData(1250, 500, 12, true, "0.625 m²/pc · 11.625 kg/pc, total 139.50 kg")]
    [InlineData(1250, 500, 1, false, "0,63 m²/Stk · 11,63 kg/Stk")]
    [InlineData(1000, 1000, 12, false, "1,00 m²/Stk · 18,60 kg/Stk, gesamt 223,20 kg")]
    public void Je_Stueck_mal_Anzahl_ergibt_die_gedruckte_Summe(int laenge, int breite, int anzahl, bool englisch, string zeile)
    {
        var a = Muster("zuschnitt", Belegzweck.Angebot, englisch, position: p => p with { Menge = anzahl, Einheit = "STK", Stueckzahl = anzahl, Preiseinheit = "STK", Zuschnitt = new(laenge, breite, 20m) });
        Assert.Contains(zeile, a.Zeilen);
    }

    /// <summary>Zeile 8: 40 × 25 = 1 000 kg; 1 010 kg sind 40 Sack und 10 kg lose, nie stillschweigend 41 Sack.</summary>
    [Theory]
    [InlineData(1000, "Gebinde: 40 Sack zu 25 kg")]
    [InlineData(1010, "Gebinde: 40 Sack zu 25 kg und 10 kg lose")]
    public void Gebinde_mit_Rest(int menge, string text) =>
        Assert.StartsWith(text + " · ", Muster("granulat", Belegzweck.Bestellung, position: p => p with { Menge = menge }).Zeilen[1], StringComparison.Ordinal);

    /// <summary>Zeile 10: 25 + 15 = 40 Stk; fehlt ein Stück, gibt es keinen endgültigen Lieferschein.</summary>
    [Fact]
    public void Chargen_muessen_die_Menge_ergeben_und_sind_bei_Chargenpflicht_Pflicht()
    {
        Positionsangaben Mit(params Positionscharge[] chargen) => Muster("zuschnitt", Belegzweck.Lieferschein, position: p => p with { Chargen = chargen });
        Assert.Empty(Mit(new("A", 25m), new("B", 15m)).Fehlend);
        Assert.Contains("Chargen A (25 Stk), B (15 Stk)", Mit(new("A", 25m), new("B", 15m)).Zeilen[2], StringComparison.Ordinal);
        Assert.Contains("39 statt 40", Assert.Single(Mit(new("A", 24m), new("B", 15m)).Fehlend).Klartext, StringComparison.Ordinal);
        Assert.Equal("charge", Assert.Single(Mit().Fehlend).Kennung);
        Assert.Contains("Chargen siehe Anlage", Mit([.. Enumerable.Range(1, 5).Select(i => new Positionscharge($"C{i}", 8m))]).Zeilen[2], StringComparison.Ordinal);
        Assert.Empty(Muster("zuschnitt", Belegzweck.Lieferschein, position: p => p with { Chargen = [] }, artikel: a => a with { Chargenpflichtig = false }).Fehlend);
    }

    [Fact]
    public void Kunden_Sachnummer_nur_fuer_den_eigenen_Kunden_und_nie_an_Lieferanten()
    {
        Assert.All(new[] { Belegzweck.Lieferantenanfrage, Belegzweck.Bestellung }, z =>
            Assert.DoesNotContain("4711-220", string.Join(' ', Muster("drehteil", z, position: p => p with { KundenSachnummer = "4711-220" }).Zeilen), StringComparison.Ordinal));
        Assert.DoesNotContain("4711-220", string.Join(' ', Muster("drehteil", Belegzweck.Angebot, position: p => p with { Partner = "100002" }).Zeilen), StringComparison.Ordinal);
        Assert.DoesNotContain("4711-220", string.Join(' ', Muster("drehteil", Belegzweck.Angebot, position: p => p with { Partner = null }, artikel: a => a with { Eigentuemer = null }).Zeilen), StringComparison.Ordinal);
    }

    [Fact]
    public void Zeichnung_ohne_Index_gilt_als_fehlend()
    {
        var a = Muster("drehteil", Belegzweck.Angebot, position: p => p with { Index = null });
        Assert.Equal("Zeichnung mit Index", Assert.Single(a.Fehlend).Klartext);
        // Es fehlt keine Angabe, sondern eine Freigabe: kein Sprung in den Artikelstamm, den der Vertrieb nicht ändern darf.
        var f = Assert.Single(Muster("drehteil", Belegzweck.Angebot, position: p => p with { Index = null }, artikel: x => x with { IndexInArbeit = "B" }).Fehlend);
        Assert.Equal("Zeichnung mit Index (Index B ist in Arbeit, die Arbeitsvorbereitung muss ihn freigeben)", f.Klartext);
        Assert.Null(f.Sprungziel);
    }

    [Fact]
    public void Feste_Grenzen_haelt_der_Katalog_auch_gegen_gespeicherte_Zeilen()
    {
        IReadOnlyList<Belegregel> Mit(string vorlage, string angabe, Angabenstufe stufe) =>
            [.. Belegkatalog.Vorgabe(vorlage).Select(r => r.Angabe == angabe ? r with { Stufen = [.. r.Stufen.Select(_ => stufe)] } : r)];
        Assert.Contains("nur intern", Assert.Single(Belegkatalog.Pruefe("drehteil", Mit("drehteil", "kunde", Angabenstufe.Sinnvoll))).Value, StringComparison.Ordinal);
        Assert.Contains("fest vorgeschrieben", Assert.Single(Belegkatalog.Pruefe("zuschnitt", Mit("zuschnitt", "kanten", Angabenstufe.Sinnvoll))).Value, StringComparison.Ordinal);
        Assert.Empty(Belegkatalog.Pruefe("drehteil", Mit("drehteil", "werkstoff", Angabenstufe.Sinnvoll)));
        Assert.Equal("PPPPPS", Stufen(Belegkatalog.Wirksam("zuschnitt", Mit("zuschnitt", "kanten", Angabenstufe.Entfaellt)).Single(r => r.Angabe == "kanten")).Replace("-", "S", StringComparison.Ordinal));
        Assert.Equal(2, Belegkatalog.Pruefe("drehteil", [new("kosten", []), new("werkstoff", [Angabenstufe.Pflicht])]).Count);
    }

    /// <summary>Reihenfolge des Mandanten zuerst; was er nicht nennt, bleibt mit der Vorgabe erhalten.</summary>
    [Fact]
    public void Eigene_Reihenfolge_ergaenzt_die_Vorgabe()
    {
        var vorgabe = Belegkatalog.Vorgabe("drehteil");
        var wirksam = Belegkatalog.Wirksam("drehteil", [vorgabe.Single(r => r.Angabe == "beschichtung"), vorgabe.Single(r => r.Angabe == "werkstoff")]);
        Assert.Equal(["beschichtung", "werkstoff"], wirksam.Take(2).Select(r => r.Angabe));
        Assert.Equal(vorgabe.Count, wirksam.Count);
    }

    [Property]
    public void Gebinde_mal_Inhalt_plus_Rest_ist_die_Menge(ushort menge, byte inhalt)
    {
        var (anzahl, lose) = Belegangaben.Gebinde(menge, inhalt + 1m);
        Assert.Equal(menge, (anzahl * (inhalt + 1m)) + lose);
        Assert.InRange(lose, 0m, inhalt + 0.999m);
    }

    /// <summary>Gewicht mit der Endstärke liegt nie über dem mit der Ausgangsdicke; gesamt = Stück × ungerundetes Stückgewicht.</summary>
    [Property]
    public void Gesamt_folgt_aus_dem_ungerundeten_Stueckwert(ushort laenge, ushort breite, byte dicke, byte stueck)
    {
        var (l, b, d, n) = (laenge + 100m, breite + 100m, (dicke % 60) + 1m, stueck + 2m);
        var a = Muster("zuschnitt", Belegzweck.Rechnung, position: p => p with { Menge = n, Preiseinheit = "M2", Zuschnitt = new(l, b, d) });
        var kg = l * b * d * 0.93m / 1_000_000m;
        Assert.Contains($"gesamt {Belegworte.Gewicht(n * kg, false)} kg", a.Zeilen[2], StringComparison.Ordinal);
        Assert.Contains($"gesamt {Belegworte.Zahl(n * l * b / 1_000_000m, false, l * b < 100_000m ? "#,##0.0000" : "#,##0.00")} m²", a.Zeilen[2], StringComparison.Ordinal);
        // Mit Stückpreis genügt die Fläche je Stück; zwei Flächen nebeneinander liest der Kunde als Doppelung.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(Muster("zuschnitt", Belegzweck.Angebot, position: p => p with { Menge = n, Preiseinheit = "STK", Zuschnitt = new(l, b, d) }).Zeilen[2], "m²"));
        Assert.True(Halbzeuggeometrie.KgJeStueck(l, b, d, 0.93m) <= Halbzeuggeometrie.KgJeStueck(l, b, d + 2m, 0.93m));
    }

    [Theory]
    [InlineData("pulverbeschichtet RAL 7016, seidenglänzend", "pulverbeschichtet", "RAL 7016", Glanzgrad.Seidenglaenzend)]
    [InlineData("lackiert RAL5010 matt", "lackiert", "RAL 5010", Glanzgrad.Matt)]
    [InlineData("natur, entgratet", "natur, entgratet", null, null)]
    [InlineData("feuerverzinkt nach EN ISO 1461", "feuerverzinkt nach EN ISO 1461", null, null)]
    [InlineData(null, null, null, null)]
    public void Farbton_und_Glanzgrad_aus_der_Zeichnung(string? text, string? beschichtung, string? farbton, Glanzgrad? grad)
    {
        var v = Zeichnungstext.Lesen(null, [], text);
        Assert.Equal((beschichtung, farbton, grad), (v.Beschichtung, v.Farbton, v.Glanzgrad));
    }

    [Theory]
    [InlineData("42CrMo4+QT", "42CrMo4", "+QT")]
    [InlineData("EN AW-6082 T6", "EN AW-6082", "T6")]
    [InlineData("C45", "C45", null)]
    [InlineData("C45E", "C45", null)]
    public void Zustand_aus_dem_Werkstofftext(string text, string name, string? zustand) => Assert.Equal(zustand, Zeichnungstext.Zustand(text, [name]));

    /// <summary>Kosten, Bezugsquellen und fremde Kunden können nicht versehentlich in einen Beleg geraten: Der Vertrag hat keine Felder dafür.</summary>
    [Fact]
    public void Vertrag_ohne_Geld_Kosten_und_Lieferantenfelder()
    {
        string[] verboten = ["preis", "kosten", "nachlass", "lieferant", "zeit", "arbeitsplatz", "lagerplatz", "kunde", "betrag"];
        var felder = new[] { typeof(Positionsangaben), typeof(Artikelangabe), typeof(FehlendePositionsangabe) }.SelectMany(t => t.GetProperties()).ToList();
        Assert.DoesNotContain(felder, f => verboten.Any(v => f.Name.Contains(v, StringComparison.OrdinalIgnoreCase)) || f.PropertyType == typeof(decimal) || f.PropertyType == typeof(decimal?));
    }

    /// <summary>„REIN“ ist ein Kürzel des Hauses; der Kunde liest „Neuware“ in der Zeile darunter.</summary>
    [Fact]
    public void Titel_ohne_das_Kuerzel_des_Hauses()
    {
        Assert.Equal("Platte PE 1000 natur 20 mm", Muster("platte-zukauf", Belegzweck.Angebot, position: p => p with { Bezeichnung = "Platte PE 1000 natur REIN 20 mm" }).Titel);
    }

    [Theory]
    [InlineData(0.1, 0.1, false)]
    [InlineData(0, 3, false)]
    [InlineData(0, 4, true)]
    [InlineData(1, 5, true)]
    public void Pressblank_nur_mit_der_Toleranz_der_Presse(double minus, double plus, bool geht) =>
        Assert.Equal(geht, Toleranzvorgaben.Pressbar(new((decimal)minus, (decimal)plus), Toleranzvorgaben.Auslieferung.Pressblank) is null);
}
