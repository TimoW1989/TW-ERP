using System.Text;
using FsCheck.Xunit;
using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Persistenz;
using UglyToad.PdfPig;

namespace TwErp.Druck.Tests;

/// <summary>Was der Empfänger zum Bestellen braucht: Konditionen, Lieferzeit, Alternative, Staffel, einmalige Kosten, Zuschnitt, Sprache und Verweise.</summary>
public sealed class KonditionenTests
{
    private static Vorgabetext De(Textplatz platz, string text, string? partner = null) => new(platz, Belegsprache.De, partner, text);

    private static Dictionary<string, string> Zeilen(Beleg b, params Vorgabetext[] vorgaben) => Konditionenregel.Erzeugen(b, vorgaben).Zusatz.Zeilen.ToDictionary(z => z.Bezeichnung, z => z.Wert);

    private static List<string> Fehlend(Beleg b, params Vorgabetext[] vorgaben) => [.. Konditionenregel.Erzeugen(b, vorgaben).Fehlend.Select(f => f.Bezeichnung)];

    private static Druckergebnis Erzeugen(Beleg b, params Vorgabetext[] vorgaben) => Belegdruck.Erzeugen(b, Belege.Absender with { Saetze = vorgaben }, Belege.OhneEinheiten, false);

    [Theory]
    [InlineData(Belegart.Angebot, "Zahlungsbedingung,Lieferbedingung,Angabe zur Verpackung, in der Lieferbedingung oder als Textbaustein")]
    [InlineData(Belegart.Auftragsbestaetigung, "Zahlungsbedingung,Lieferbedingung,Angabe zur Verpackung, in der Lieferbedingung oder als Textbaustein")]
    [InlineData(Belegart.Bestellung, "Zahlungsbedingung,Lieferbedingung,Angabe zur Verpackung, in der Lieferbedingung oder als Textbaustein")]
    [InlineData(Belegart.Rechnung, "Zahlungsbedingung")]
    [InlineData(Belegart.Lieferschein, "")]
    [InlineData(Belegart.Lieferantenanfrage, "")]
    [InlineData(Belegart.Gutschrift, "")]
    [InlineData(Belegart.Mahnung, "")]
    public void Fehlende_Konditionen_halten_nur_den_endgueltigen_Beleg_auf(Belegart art, string fehlt)
    {
        var b = Belege.Rechnung(Belege.Viele(1)) with { Art = art, Konditionen = new() };
        Assert.Equal(fehlt, string.Join(',', Fehlend(b)));
        if (fehlt.Length > 0)
        {
            Assert.Null(Erzeugen(b).Pdf);
            Assert.NotNull(Erzeugen(b with { Zustand = Belegzustand.Entwurf }).Pdf);
        }
    }

    [Fact]
    public void Bezug_und_Angaben_des_Zuschnitts_brechen_nicht_um()
    {
        var b = Musterbeleg.Erzeugen(Musterumfang.Kurz, Belegsprache.De, null, null) with { Bezug = [new("Ihre Anfrage", "ANF-2027-00123 vom 12.01.2027")] };
        var text = string.Join('\n', PdfTests.Seiten(Erzeugen(b).Pdf!));
        Assert.All(["ANF-2027-00123 vom 12.01.2027", "Zeichnung Z-1001, Index B · Ihre Sachnummer 88-1001", "0,96 m²/Stk · 17,856 kg/Stk, gesamt 178,56 kg", "Lieferzeit"], t => Assert.Contains(t, text, StringComparison.Ordinal));
    }

    [Fact]
    public void Werkzeug_einer_Alternative_optionale_Position_und_Zuschlaege_als_Text()
    {
        var b = Musterbeleg.Erzeugen(Musterumfang.Kurz, Belegsprache.De, null, null);
        b = b with
        {
            Positionen = [.. b.Positionen, b.Positionen[3] with { Nummer = "50", Art = Positionsart.Optional, Einmalig = new("30") }, b.Positionen[0] with { Nummer = "60", Art = Positionsart.Optional, AlternativeZu = "10" }],
            Konditionen = b.Konditionen with { Zuschlaege = ["Energiezuschlag: 2,5 % auf den Warenwert.", "Mindestauftragswert 250,00 € netto."] },
        };
        var ergebnis = Erzeugen(b);
        Assert.Empty(ergebnis.Fehler);
        var text = string.Join('\n', PdfTests.Seiten(ergebnis.Pdf!));
        Assert.All(["Nur mit Pos. 30", "Auf Wunsch, zu Pos. 10", "Zuschläge", "Energiezuschlag: 2,5 % auf den Warenwert.", "Mindestauftragswert 250,00 € netto."], t => Assert.Contains(t, text, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("14 Tage 2 % Skonto, 30 Tage netto", "14 Tage 2 % Skonto, 30 Tage netto. Fristen laufen ab Rechnungsdatum.")]
    [InlineData("Zahlbar innerhalb von 30 Tagen.", "Zahlbar innerhalb von 30 Tagen. Fristen laufen ab Rechnungsdatum.")]
    [InlineData("30 Tage ab Rechnungsdatum netto", "30 Tage ab Rechnungsdatum netto")]
    [InlineData("Vorkasse", "Vorkasse")]
    public void Skonto_und_Zahlungsfrist_nennen_ihren_Beginn(string text, string gedruckt) =>
        Assert.Equal(gedruckt, Zeilen(Belege.Viele(1) with { Konditionen = new() { Zahlung = text } })["Zahlung"]);

    [Fact]
    public void Verpackung_aus_der_Lieferbedingung_oder_dem_Baustein_des_Partners()
    {
        var b = Belege.Viele(1) with { Partner = "100001", Konditionen = new() { Zahlung = "Vorkasse", Lieferung = "Ab Werk" } };
        Vorgabetext[] texte = [De(Textplatz.Verpackung, "Verpackung zum Selbstkostenpreis."), De(Textplatz.Verpackung, "Mehrwegbehälter.", "100001"), De(Textplatz.Verpackung, "Fremd.", "100002")];
        Assert.Equal("Mehrwegbehälter.", Zeilen(b, texte)["Verpackung"]);
        Assert.Equal("Verpackung zum Selbstkostenpreis.", Zeilen(b with { Partner = null }, texte)["Verpackung"]);
        Assert.False(Zeilen(b with { Konditionen = new() { Lieferung = "Frei Haus einschließlich Verpackung" } }, texte).ContainsKey("Verpackung"));
        Assert.Equal(["Angabe zur Verpackung, in der Lieferbedingung oder als Textbaustein"], Fehlend(b));
    }

    [Fact]
    public void Nettohinweis_nur_wo_keine_Steuer_ausgewiesen_ist()
    {
        Assert.Contains("Nettopreise", Zeilen(Belege.Viele(1))["Preise"], StringComparison.Ordinal);
        Assert.False(Zeilen(Belege.Viele(1) with { Konditionen = new() { Nettopreise = false } }).ContainsKey("Preise"));
        Assert.False(Zeilen(Belege.Rechnung(Belege.Viele(1))).ContainsKey("Preise"));
    }

    [Fact]
    public void Gleiche_Lieferzeit_steht_einmal_verschiedene_je_Position()
    {
        var (a, b) = (Belege.Position(10, "A", Belege.Zeile(1, 1)) with { Lieferzeit = new(15) }, Belege.Position(20, "B", Belege.Zeile(1, 1)) with { Lieferzeit = new(15) });
        var vorrichtung = Belege.Position(30, "V", Belege.Zeile(1, 1)) with { Einmalig = new("10") };
        Assert.Equal("15 Arbeitstage ab Auftragsbestätigung", Zeilen(Belege.Angebot([a, b, vorrichtung]))["Lieferzeit"]);

        var verschieden = Belege.Angebot([a, b with { Lieferzeit = new(1, Lieferbeginn.Materialeingang) }, Belege.Position(40, "C", Belege.Zeile(1, 1)) with { Lieferzeit = new(0) }, Belege.Position(50, "D", Belege.Zeile(1, 1))]);
        var (zusatz, _, hinweise) = Konditionenregel.Erzeugen(verschieden, []);
        // Position 50 nennt keine: „siehe Positionen“ schickte den Kunden dorthin, wo nichts steht.
        Assert.False(Zeilen(verschieden).ContainsKey("Lieferzeit"));
        Assert.Equal("siehe Positionen", Zeilen(verschieden with { Positionen = [.. verschieden.Positionen.SkipLast(1)] })["Lieferzeit"]);
        Assert.Equal(["15 Arbeitstage ab Auftragsbestätigung", "1 Arbeitstag ab Eingang des beigestellten Materials", "ab Lager"], zusatz.Lieferzeiten.Values);
        Assert.Contains("Nicht angegeben: Lieferzeit in Position 50.", hinweise);
        // Ein Hinweis, kein Halt: Der Vertrieb darf bewusst ohne Lieferzeit anbieten.
        Assert.NotNull(Erzeugen(verschieden).Pdf);
    }

    [Fact]
    public void Englischer_Beleg_mit_deutschem_Text_geht_nicht_hinaus()
    {
        var b = Belege.Viele(1) with { Sprache = Belegsprache.En };
        Assert.Empty(Fehlend(b));
        Assert.Contains("net", Zeilen(b)["Prices"], StringComparison.Ordinal);
        // Eigener deutscher Satz ohne englischen: Der Satz ab Werk könnte ihm widersprechen.
        Assert.Equal(["englischer Text „Hinweis auf Nettopreise“"], Fehlend(b, De(Textplatz.Nettohinweis, "Preise netto.")));
        Assert.Empty(Fehlend(b, De(Textplatz.Nettohinweis, "Preise netto."), new(Textplatz.Nettohinweis, Belegsprache.En, null, "Net prices.")));
        Assert.Equal(["englischer Text „Einleitung“", "englischer Text „Schluss“"], Fehlend(b, De(Textplatz.Kopf, "Danke."), De(Textplatz.Fuss, "Gruß")));
        Assert.Empty(Fehlend(b with { Kopftext = "Thank you.", Fusstext = "Regards" }, De(Textplatz.Kopf, "Danke."), De(Textplatz.Fuss, "Gruß")));

        var ohneAgb = Belege.Absender with { Firma = Belege.Absender.Firma with { AgbEn = null }, Vorlage = new(Zusatz: "Zusatz") };
        var e = Belegdruck.Erzeugen(b, ohneAgb, Belege.OhneEinheiten, false);
        Assert.Null(e.Pdf);
        Assert.Equal(["#/t/OX02?feld=agbEn", "#/t/OVT1?feld=zusatzEn"], e.Fehlend.Select(f => f.Sprungziel));
        Assert.Contains("Pflege unter OVT1", e.Fehler[1], StringComparison.Ordinal);
        Assert.NotNull(Belegdruck.Erzeugen(b with { Zustand = Belegzustand.Entwurf }, ohneAgb, Belege.OhneEinheiten, false).Pdf);
        Assert.NotNull(Belegdruck.Erzeugen(b with { Sprache = Belegsprache.De }, ohneAgb, Belege.OhneEinheiten, false).Pdf);
    }

    [Fact]
    public void Fehlende_Angabe_einer_Position_haelt_den_endgueltigen_Beleg_auf()
    {
        var b = Belege.Angebot([Belege.Position(10, "A", Belege.Zeile(1, 1)) with { Fehlend = [new("Werkstoff in Position 10", "Belegangaben", "#/t/MM02?artikel=1&feld=werkstoff")] }]);
        var e = Erzeugen(b);
        Assert.Null(e.Pdf);
        Assert.Equal("Es fehlt: Werkstoff in Position 10 (Belegangaben), Pflege unter MM02.", Assert.Single(e.Fehler));
        Assert.NotNull(Erzeugen(b with { Zustand = Belegzustand.Entwurf }).Pdf);
    }

    [Fact]
    public void Verweis_auf_eine_Position_die_es_nicht_gibt_wird_abgelehnt()
    {
        var p = Belege.Position(20, "B", Belege.Zeile(1, 1));
        Assert.All(new[] { p with { Art = Positionsart.Alternative, AlternativeZu = "10" }, p with { Einmalig = new("20") } },
            x => Assert.Contains("gibt es nicht", Assert.Single(Belegpruefung.Pruefe(Belege.Angebot([x]))), StringComparison.Ordinal));
    }

    /// <summary>10 Stk × 0,96 m² = 9,6 m²; × 84,50 €/m² = 811,20 €; ÷ 10 = 81,12 €/Stk. 3 Stk aus 1 m² zu 100 €: 33,33 € je Stück ist gerundet.</summary>
    [Fact]
    public void Zuschnitt_zeigt_Stueck_und_Stueckpreis_vor_der_Flaeche()
    {
        var platte = Belege.Position(10, "Zuschnitt", Belege.Zeile(9.6m, 84.5m, 1, "M2") with { Stueck = 10, JeStueck = 0.96m });
        var texte = Belege.Anordnen(Belege.Angebot([platte])).Seiten[0].OfType<Textelement>().ToList();
        Textelement Finde(string text) => texte.First(t => t.Text.Replace('\u00A0', ' ') == text);
        Assert.Equal(Finde("10 Stk").Y, Finde("81,12 € je Stk").Y);
        Assert.Equal(Finde("10 Stk").Y, Finde("811,20 €").Y);
        Assert.True(Finde("9,6 m²").Y > Finde("10 Stk").Y && Finde("9,6 m²").Groesse < Finde("10 Stk").Groesse);
        Assert.Equal(Finde("9,6 m²").Y, Finde("84,50 € je m²").Y);

        var krumm = Belege.Texte(Belege.Anordnen(Belege.Angebot([Belege.Position(10, "Z", Belege.Zeile(1, 100, 1, "M2") with { Stueck = 3 })])).Seiten[0]);
        Assert.Contains("rund 33,33\u00A0€ je Stk", krumm);
        Assert.Contains("Stückzahl mal Menge je Stück", Assert.Single(Belegpruefung.Pruefe(Belege.Angebot([platte with { Mengen = [platte.Mengen[0] with { Stueck = 9 }] }]))), StringComparison.Ordinal);
    }

    [Fact]
    public void Einmalige_Kosten_sehen_nicht_wie_ein_Lieferteil_aus()
    {
        var b = Belege.Angebot([Belege.Position(10, "Teil", Belege.Zeile(50, 2)), Belege.Position(20, "Vorrichtung", Belege.Zeile(1, 450)) with { Einmalig = new("10", Eigentum.Kunde) }]);
        var texte = Belege.Texte(Belege.Anordnen(b).Seiten[0]);
        Assert.Contains("einmalig, zu Pos. 10", texte);
        Assert.Contains("einmalig", texte);
        Assert.DoesNotContain("1\u00A0Stk", texte);
        Assert.Contains(texte, t => t.StartsWith("Geht nach vollständiger Bezahlung", StringComparison.Ordinal));
        Assert.DoesNotContain(Belege.Texte(Belege.Anordnen(b with { Positionen = [b.Positionen[0], b.Positionen[1] with { Einmalig = new("10") }] }).Seiten[0]), t => t.Contains("Eigentum", StringComparison.Ordinal));
    }

    private static int Seite(IReadOnlyList<IReadOnlyList<Element>> seiten, string text) => seiten.ToList().FindIndex(s => Belege.Texte(s).Contains(text));

    /// <summary>Gleich wie viele Positionen davor stehen: Alternative und Hauptposition landen auf einer Seite, Summe, Konditionen und Schluss auch.</summary>
    [Property(MaxTest = 60)]
    public void Alternative_und_Schluss_werden_nicht_getrennt(byte davor, byte danach, byte zeilen)
    {
        Belegposition P(int nr, string name) => Belege.Position(nr, name, Belege.Zeile(1, 1)) with { Unterzeilen = [.. Enumerable.Range(0, zeilen % 5).Select(i => $"Zeile {i}")] };
        var b = Belege.Angebot([
            .. Enumerable.Range(1, davor % 60).Select(i => P(i, "Teil")), P(100, "Haupt"),
            P(101, "Alternativ1") with { Art = Positionsart.Alternative, AlternativeZu = "100" }, P(102, "Alternativ2") with { Art = Positionsart.Alternative, AlternativeZu = "100" },
            .. Enumerable.Range(103, danach % 40).Select(i => P(i, "Teil"))]) with
        { Fusstext = "Mit freundlichen Grüßen" };
        var (seiten, _, _) = Belege.Anordnen(b);
        Assert.Equal(Seite(seiten, "Haupt"), Seite(seiten, "Alternativ1"));
        Assert.Equal(Seite(seiten, "Haupt"), Seite(seiten, "Alternativ2"));
        Assert.Equal(seiten.Count - 1, Seite(seiten, "Nettosumme"));
        Assert.Equal(seiten.Count - 1, Seite(seiten, "Zahlung"));
        Assert.Equal(seiten.Count - 1, Seite(seiten, "Mit freundlichen Grüßen"));
        // Auf der letzten Seite steht nie nur der Schluss: Mindestens eine Position kommt mit.
        Assert.True(seiten.Count == 1 || seiten[^1].OfType<Textelement>().Any(t => t.Fett && t.Text is "Teil" or "Haupt" or "Alternativ1" or "Alternativ2"));
    }

    [Theory]
    [InlineData("Alle Preise netto.", true)]
    [InlineData("Zwei\nZeilen", false)]
    [InlineData("Gültig bis {GueltigBis}", false)]
    public void Fester_Satz_ist_eine_Zeile_ohne_Platzhalter(string text, bool gut)
    {
        Assert.Equal(gut, !Textregeln.Pruefe("K", "B", text, Textplatz.Nettohinweis, true).ContainsKey("text"));
        Assert.Empty(Textregeln.Pruefe("K", "B", text, Textplatz.Fuss, true));
    }

    [Theory]
    [InlineData("a.b@firma.example", "mailto:a.b@firma.example")]
    [InlineData("www.firma.example/agb", "https://www.firma.example/agb")]
    [InlineData("https://firma.example", "https://firma.example")]
    [InlineData("http://firma.example", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("a@b.example?cc=x@y.example", null)]
    [InlineData("Weg 1", null)]
    public void Nur_eindeutige_Adressen_sind_anklickbar(string text, string? ziel) => Assert.Equal(ziel, Verweise.Ziel(text));

    [Fact]
    public void Pdf_hat_Sprache_Lesereihenfolge_und_anklickbaren_Ansprechpartner()
    {
        var b = Belege.Viele(3) with { Kontakt = new("Robin Kontakt", "+49 (0) 30 123-45", "alex@firma.example"), Kopftext = "Einleitung", Fusstext = "Schluss" };
        var absender = Belege.Absender with { Firma = Belege.Absender.Firma with { EMail = "info@firma.example", Internet = "www.firma.example" } };
        foreach (var (sprache, kennung) in new[] { (Belegsprache.De, "de-DE"), (Belegsprache.En, "en-GB") })
        {
            var pdf = Belege.Pdf(b with { Sprache = sprache }, absender);
            Assert.Contains($"/Lang ({kennung})", Encoding.Latin1.GetString(pdf).Replace("/Lang(", "/Lang (", StringComparison.Ordinal), StringComparison.Ordinal);
            using var d = PdfDocument.Open(pdf);
            var ziele = d.GetPage(1).GetHyperlinks().Select(h => h.Uri).ToList();
            Assert.Equal(["tel:+493012345", "mailto:alex@firma.example", "mailto:info@firma.example", "https://www.firma.example"], ziele);
        }
        // Reihenfolge der Zeichen in der Datei: So liest ein Vorleseprogramm ohne Strukturmarken.
        using var de = PdfDocument.Open(Belege.Pdf(b, absender));
        var text = string.Concat(de.GetPage(1).Letters.Select(l => l.Value)).Replace('\u00A0', ' ');
        string[] folge = ["Kunde GmbH", "Robin Kontakt", "Angebot A-1001", "Einleitung", "Teil 1", "Teil 2", "Nettosumme", "Zahlung", "Schluss", "Seite 1 von 1"];
        var stellen = folge.Select(f => text.LastIndexOf(f, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, stellen);
        Assert.Equal(stellen.Order(), stellen);
    }
}
