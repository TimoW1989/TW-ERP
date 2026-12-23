using FsCheck.Xunit;
using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Persistenz;
using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Tenancy;

namespace TwErp.Druck.Tests;

/// <summary>Rechtsform → Pflichtangaben, Regeln der Pflege, Auswahl der Bank, Seitenfuß und Kennzeichen „Demobeleg“.</summary>
public sealed class FirmendatenTests
{
    private static readonly Beleg Angebot = Belege.Viele(1);

    /// <summary>Vollständige Angaben je Rechtsform, alles erfunden.</summary>
    internal static Firmendaten Vollstaendig(Rechtsform form)
    {
        var regel = Rechtsformregel.Zu(form);
        var mitKompl = regel.MitKomplementaerin;
        return new()
        {
            Firma = $"Beispielwerk {regel.Beispiel ?? "eG"}",
            Rechtsform = form,
            Strasse = "Beispielstraße 1",
            Plz = "12345",
            Ort = "Musterstadt",
            Telefon = "000 000000",
            EMail = "info@beispielwerk.example",
            Internet = "www.beispielwerk.example",
            Sitz = regel.Register is null ? null : "Musterstadt",
            Registergericht = regel.Register is null ? null : "Amtsgericht Musterstadt",
            Registernummer = regel.Register is null ? null : $"{regel.Register} 0000",
            Aufsichtsrat = regel.AufsichtsratPflicht ? "Toni Vorlage" : null,
            Vertretung = regel.VertretungPflicht || mitKompl ? [new("Alex", "Beispiel", regel.Funktionen[^1], mitKompl), new("Kim", "Muster", regel.Funktionen[0], mitKompl)] : [],
            Komplementaerin = mitKompl ? new("Beispielwerk Verwaltungs-GmbH", "Musterstadt", "Amtsgericht Musterstadt", "HRB 0001") : new(),
            UstIdNr = "DE000000003",
            Agb = "Es gelten unsere AGB (Beispiel): www.beispielwerk.example/agb",
        };
    }

    private static IReadOnlyList<string?> Felder(Firmendaten f, Belegart art = Belegart.Angebot, bool nurPflicht = true) =>
        [.. Pruefliste.Offen(art, new(f, true, Angebot with { Art = art })).Where(p => p.Feld is not null && (!nurPflicht || p.Stufe == Pruefstufe.Pflicht)).Select(p => p.Feld).Distinct()];

    [Theory]
    [InlineData("GmbH", "firma,strasse,plz,ort,sitz,registergericht,registernummer,vertretung")]
    [InlineData("UG", "firma,strasse,plz,ort,sitz,registergericht,registernummer,vertretung")]
    [InlineData("AG", "firma,strasse,plz,ort,sitz,registergericht,registernummer,vertretung,aufsichtsrat")]
    [InlineData("EK", "firma,strasse,plz,ort,sitz,registergericht,registernummer")]
    [InlineData("OHG", "firma,strasse,plz,ort,sitz,registergericht,registernummer")]
    [InlineData("KG", "firma,strasse,plz,ort,sitz,registergericht,registernummer")]
    [InlineData("GmbHCoKG", "firma,strasse,plz,ort,sitz,registergericht,registernummer,komplFirma,komplSitz,komplRegistergericht,komplRegisternummer,komplVertretung")]
    [InlineData("Sonstige", "firma,strasse,plz,ort")]
    public void Rechtsform_bestimmt_die_Pflichtfelder(string form, string felder)
    {
        var f = Enum.Parse<Rechtsform>(form);
        Assert.Equal(felder.Split(','), Felder(Firmendaten.Leer with { Rechtsform = f }));
        Assert.Empty(Felder(Vollstaendig(f)));
        Assert.Empty(Firmenregeln.Pruefe(Vollstaendig(f)));
        Assert.Equal(Vollstaendig(f) with { Vertretung = [] }, Firmenregeln.Bereinigen(Vollstaendig(f)) with { Vertretung = [] });
        // Die Rechnung verlangt zusätzlich eine Steuernummer.
        Assert.Equal(["ustIdNr"], Felder(Vollstaendig(f) with { UstIdNr = null }, Belegart.Rechnung));
        Assert.Empty(Felder(Vollstaendig(f) with { UstIdNr = null, Steuernummer = "000/000/00000" }, Belegart.Rechnung));
    }

    /// <summary>Zu jeder Rechtsform und jeder Auswahl gepflegter Felder: Gemeldet wird genau, was leer und Pflicht ist.</summary>
    [Property(MaxTest = 500)]
    public void Gemeldet_wird_genau_was_fehlt(byte welche, ushort leer)
    {
        var form = (Rechtsform)(welche % 8);
        var voll = Vollstaendig(form);
        bool Weg(int i) => (leer >> i & 1) == 1;
        var f = voll with
        {
            Firma = Weg(0) ? null : voll.Firma,
            Strasse = Weg(1) ? null : voll.Strasse,
            Plz = Weg(2) ? null : voll.Plz,
            Ort = Weg(3) ? null : voll.Ort,
            Sitz = Weg(4) ? null : voll.Sitz,
            Registergericht = Weg(5) ? null : voll.Registergericht,
            Registernummer = Weg(6) ? null : voll.Registernummer,
            Vertretung = Weg(7) ? [] : voll.Vertretung,
            Aufsichtsrat = Weg(8) ? null : voll.Aufsichtsrat,
            Komplementaerin = new(Weg(9) ? null : voll.Komplementaerin.Firma, Weg(10) ? null : voll.Komplementaerin.Sitz, Weg(11) ? null : voll.Komplementaerin.Registergericht, Weg(12) ? null : voll.Komplementaerin.Registernummer),
        };
        string[] namen = ["firma", "strasse", "plz", "ort", "sitz", "registergericht", "registernummer", "vertretung", "aufsichtsrat", "komplFirma", "komplSitz", "komplRegistergericht", "komplRegisternummer"];
        var pflicht = Felder(Firmendaten.Leer with { Rechtsform = form });
        var erwartet = namen.Where((_, i) => Weg(i)).Select(n => n == "vertretung" && form == Rechtsform.GmbHCoKG ? "komplVertretung" : n).Where(pflicht.Contains).ToHashSet();
        Assert.Equal(erwartet, Felder(f).ToHashSet()!);

        var e = Belegdruck.Erzeugen(Angebot, new(f, [], new(), null), Belege.OhneEinheiten, false);
        Assert.Equal(erwartet.Count == 0, e.Pdf is not null);
        Assert.All(e.Fehlend, x => Assert.StartsWith("#/t/OX02?feld=", x.Sprungziel, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("GmbH", "Muster gGmbH", true)]
    [InlineData("GmbH", "Muster Gesellschaft mit beschränkter Haftung", true)]
    [InlineData("GmbH", "Muster", false)]
    [InlineData("UG", "Muster UG", false)]
    [InlineData("UG", "Muster UG (haftungsbeschränkt)", true)]
    [InlineData("EK", "Alex Muster e.K.", true)]
    [InlineData("EK", "Kim Muster e. Kfr.", true)]
    [InlineData("AG", "Tagwerk", false)]
    [InlineData("KG", "Muster KG", true)]
    [InlineData("GmbHCoKG", "Muster KG", false)]
    [InlineData("GmbHCoKG", "Muster GmbH & Co. KG", true)]
    [InlineData("GmbHCoKG", "Muster UG (haftungsbeschränkt) & Co. KG", true)]
    [InlineData("Sonstige", "Muster", true)]
    public void Rechtsform_steht_im_Namen(string form, string firma, bool gueltig) =>
        Assert.Equal(gueltig, Rechtsformregel.Zu(Enum.Parse<Rechtsform>(form)).Benannt(firma));

    [Fact]
    public void Pflege_nimmt_Unvollstaendiges_aber_nichts_Falsches()
    {
        Assert.Empty(Firmenregeln.Pruefe(Firmendaten.Leer));
        var falsch = Vollstaendig(Rechtsform.GmbH) with
        {
            Plz = "1234",
            EMail = "keine",
            Registernummer = "HRA 5",
            UstIdNr = "DE000000004",
            Aufsichtsrat = "Vorlage",
            Vertretung = [new("A.", "Beispiel", Funktion.Geschaeftsfuehrung), new("Kim", "", Funktion.Vorstand), new("Hans-J.", "Muster", Funktion.Geschaeftsfuehrung)],
        };
        Assert.Equal(["aufsichtsrat", "eMail", "plz", "registernummer", "ustIdNr", "vertretung1Vorname", "vertretung2Funktion", "vertretung2Nachname"], Firmenregeln.Pruefe(falsch).Keys.Order(StringComparer.Ordinal));
        Assert.Contains("vertretung", Firmenregeln.Pruefe(Vollstaendig(Rechtsform.GmbH) with { Vertretung = [.. Enumerable.Repeat(new Vertreter("Alex", "Beispiel", Funktion.Geschaeftsfuehrung), 21)] }).Keys);
    }

    [Fact]
    public void Wechsel_der_Rechtsform_nimmt_nicht_mehr_passende_Angaben_mit()
    {
        var f = Firmenregeln.Bereinigen(Vollstaendig(Rechtsform.GmbHCoKG) with { Rechtsform = Rechtsform.KG });
        Assert.Empty(f.Vertretung);
        Assert.Equal(new(), f.Komplementaerin);
    }

    // ---- Prüfliste ----

    [Fact]
    public void Was_der_Beleg_schuldet_steht_je_Belegart_in_der_Liste()
    {
        var firma = Vollstaendig(Rechtsform.GmbH);
        Druckergebnis Erzeugen(Beleg b) => Belegdruck.Erzeugen(b, new(firma, [], new(), null), Belege.OhneEinheiten, false);
        var ohne = Erzeugen(Angebot with { Art = Belegart.Rechnung });
        Assert.Null(ohne.Pdf);
        Assert.Equal(["Zeitpunkt der Lieferung oder Leistung", "Entgelt, Steuersatz und Steuerbetrag oder Grund der Befreiung"], ohne.Fehlend.Select(f => f.Bezeichnung));
        Assert.All(ohne.Fehlend, f => Assert.Null(f.Sprungziel));
        var mit = Erzeugen(Belege.Rechnung(Angebot));
        Assert.NotNull(mit.Pdf);
        Assert.Contains("Bankverbindung", Assert.Single(mit.Hinweise), StringComparison.Ordinal);
        var texte = Belege.Texte(Belege.Anordnen(Belege.Rechnung(Angebot)).Seiten[0]);
        Assert.Contains("03.03.2026", texte);
        Assert.Contains("Entgelt 100,00 €, 19 % USt 19,00 €", texte.Select(t => t.Replace('\u00A0', ' ')));

        foreach (var art in Enum.GetValues<Belegart>())
        {
            Assert.Contains(Pruefliste.Punkte, p => p.Belegarten is null || p.Belegarten.Contains(art));
            var muster = Musterbeleg.Erzeugen(Musterumfang.Kurz, Belegsprache.De, null, null, art) with { Zustand = Belegzustand.Endgueltig };
            Assert.True(Erzeugen(muster).Pdf is not null, $"{art}: {string.Join(' ', Erzeugen(muster).Fehler)}");
            Assert.NotEqual(Belegaufbau.Art(art, Belegsprache.De), Belegaufbau.Art(art, Belegsprache.En));
        }
    }

    [Fact]
    public void Leere_Pflichtangabe_zaehlt_nicht_und_doppelte_wird_abgelehnt()
    {
        var b = Belege.Rechnung(Angebot);
        Assert.False(Pruefliste.Punkte.Single(p => p.Bezeichnung.StartsWith("Zeitpunkt", StringComparison.Ordinal)).Erfuellt(new(Firmendaten.Leer, true, b with { Pflichtangaben = [new(Belegpflicht.Leistungszeitpunkt, " ")] })));
        Assert.Contains("doppelt", Assert.Single(Belegpruefung.Pruefe(b with { Pflichtangaben = [.. b.Pflichtangaben, .. b.Pflichtangaben] })), StringComparison.Ordinal);
    }

    [Fact]
    public void Zuschnitt_nennt_Material_Masse_Oberflaeche_Kanten_und_Stueckzahl()
    {
        foreach (var (sprache, erwartet) in new (Belegsprache, string[])[]
        {
            (Belegsprache.De, ["Material: PE 1000 schwarz (Rezyklat)", "Maße: 1200 × 800 × 20 mm, Dicke ± 0,2 mm", "Oberfläche: beidseitig gehobelt", "Kanten: sägerau", "Je Stück: 0,96 m², 17,856 kg", "9,6 m²", "10 Stk × 0,96 m²", "Oberfläche: pressblank"]),
            (Belegsprache.En, ["Size: 1200 × 800 × 20 mm, thickness ± 0.2 mm", "Surface: planed on both sides", "Edges: as sawn", "Per piece: 0.96 m², 17.856 kg", "10 pcs × 0.96 m²", "Surface: as pressed, not planed"]),
        })
        {
            var text = string.Join(' ', Belege.Texte(Belege.Anordnen(Musterbeleg.Erzeugen(Musterumfang.Kurz, sprache, null, null)).Seiten[0])).Replace('\u00A0', ' ');
            Assert.All(erwartet, e => Assert.Contains(e, text, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Zuschnitt_ohne_Material_Oberflaeche_oder_Stueckzahl_gibt_keinen_endgueltigen_Beleg()
    {
        static Druckergebnis Erzeugen(Beleg b) => Belegdruck.Erzeugen(b, Belege.Absender, Belege.OhneEinheiten, false);
        Beleg Mit(Zuschnitt z, decimal? stueck = 10) => Belege.Angebot([Belege.Position(20, "Zuschnitt", Belege.Zeile(9.6m, 84.5m, 1, "M2") with { Stueck = stueck }) with { Zuschnitt = z }]);
        var voll = new Zuschnitt(1200, 800, 20) { Material = "PE 1000 natur REIN", Oberflaeche = "pressblank", Kanten = "sägerau", FlaecheM2 = 0.96m };
        Assert.Empty(Erzeugen(Mit(voll)).Fehler);

        var ohne = Erzeugen(Mit(voll with { Material = " ", Oberflaeche = null }, null));
        Assert.Null(ohne.Pdf);
        Assert.Equal(["Material des Zuschnitts in Position 20", "Oberfläche des Zuschnitts in Position 20", "Stückzahl des Zuschnitts in Position 20"], ohne.Fehlend.Select(f => f.Bezeichnung));
        Assert.NotNull(Erzeugen(Mit(voll with { Material = null }) with { Zustand = Belegzustand.Entwurf }).Pdf);

        var ohneKanten = Erzeugen(Mit(voll with { Kanten = null }));
        Assert.NotNull(ohneKanten.Pdf);
        Assert.Contains(ohneKanten.Hinweise, h => h.Contains("Kanten", StringComparison.Ordinal));
        Assert.Contains("Stückzahl mal Fläche", Assert.Single(Erzeugen(Mit(voll, 9)).Fehler), StringComparison.Ordinal);
        Assert.Contains("Länge", Assert.Single(Erzeugen(Mit(voll with { DickeMm = 0 })).Fehler), StringComparison.Ordinal);
        // In Stück verkauft steht die Stückzahl schon in der Menge.
        Assert.Empty(Erzeugen(Belege.Angebot([Belege.Position(20, "Zuschnitt", Belege.Zeile(10, 81.12m)) with { Zuschnitt = voll }])).Fehler);
    }

    // ---- Bankverbindungen ----

    private static Bank Bank(int nummer, string waehrung = "EUR", bool standard = false, bool nennen = false, DateOnly? ab = null, DateOnly? bis = null, params Belegart[] arten) =>
        new($"DE{nummer:D20}", null, $"Bank {nummer}", null, waehrung, standard, nennen, ab, bis, arten);

    [Fact]
    public void Bank_nach_Datum_Waehrung_Belegart_und_Standard()
    {
        var wechsel = new DateOnly(2026, 4, 1);
        Bank[] banken =
        [
            Bank(1, standard: true, bis: wechsel.AddDays(-1)), Bank(2, ab: wechsel), Bank(3, "USD"), Bank(4, arten: Belegart.Mahnung), Bank(5, nennen: true),
        ];
        string Namen(Beleg b) => string.Join(',', Belegfuss.Banken(banken, b).Select(x => x.Name[5..]));
        var beleg = Angebot with { Datum = wechsel.AddDays(-1) };
        Assert.Equal("1,5", Namen(beleg));
        Assert.Equal("2,5", Namen(beleg with { Datum = wechsel }));
        Assert.Equal("3,5", Namen(beleg with { Waehrung = "USD" }));
        Assert.Equal("4,5", Namen(beleg with { Art = Belegart.Mahnung }));
        Assert.Equal("", string.Join(',', Belegfuss.Banken([Bank(1, standard: true, ab: wechsel)], beleg)));
    }

    [Fact]
    public void Vorbelegung_und_Iban_sind_im_selben_Zeitraum_eindeutig()
    {
        var iban = DruckDemodaten.Demobank.Iban;
        var b = DruckDemodaten.Demobank with { Belegarten = [Belegart.Rechnung], GueltigAb = new(2026, 1, 1) };
        Assert.Empty(Bankregeln.Pruefe(b, []));
        Assert.Contains("iban", Bankregeln.Pruefe(b, [Bank(1) with { Iban = iban }]).Keys);
        Assert.Empty(Bankregeln.Pruefe(b, [Bank(1, "USD") with { Iban = iban }]));
        Assert.Contains("Rechnung", Bankregeln.Pruefe(b, [Bank(1, arten: Belegart.Rechnung)])["belegarten"], StringComparison.Ordinal);
        Assert.Empty(Bankregeln.Pruefe(b, [Bank(1, bis: new(2025, 12, 31), arten: Belegart.Rechnung)]));
        Assert.Contains("gueltigBis", Bankregeln.Pruefe(b with { GueltigBis = new(2025, 1, 1) }, []).Keys);
        Assert.Equal(["iban", "bank"], Bankregeln.Pruefe(b with { Iban = "", Name = "" }, []).Keys);
    }

    // ---- Seitenfuß ----

    [Theory]
    [InlineData("GmbH")]
    [InlineData("UG")]
    [InlineData("AG")]
    [InlineData("EK")]
    [InlineData("OHG")]
    [InlineData("KG")]
    [InlineData("GmbHCoKG")]
    [InlineData("Sonstige")]
    public void Fuss_nennt_alles_was_gepflegt_ist(string form)
    {
        var f = Vollstaendig(Enum.Parse<Rechtsform>(form));
        foreach (var sprache in Enum.GetValues<Belegsprache>())
        {
            var beleg = Musterbeleg.Erzeugen(Musterumfang.Kurz, sprache, null, null) with { Zustand = Belegzustand.Endgueltig, Nummer = "A-1001" };
            var absender = new Absender(f, [DruckDemodaten.Demobank], new(Zusatz: "Freier Zusatz"), DruckDemodaten.Demologo());
            var kopf = Belegfuss.Briefkopf(f, absender.Banken, absender.Vorlage, null, beleg);
            var fuss = string.Join('\n', kopf.Fuss.Concat(kopf.Fusszeilen));
            string?[] erwartet = [f.Firma, f.Strasse, f.Ort, f.Telefon, f.EMail, f.Internet, f.Sitz, f.Registergericht, f.Registernummer, f.Aufsichtsrat, .. f.Vertretung.Select(v => v.Name),
                f.Komplementaerin.Firma, f.Komplementaerin.Registernummer, f.UstIdNr, f.Agb, "Freier Zusatz", Kennnummern.IbanLesbar(DruckDemodaten.Demobank.Iban)];
            Assert.All(erwartet.OfType<string>(), t => Assert.Contains(t, fuss, StringComparison.Ordinal));
            var e = Belegdruck.Erzeugen(beleg, absender, Belege.OhneEinheiten, false);
            Assert.True(e.Pdf is not null, string.Join(' ', e.Fehler));
            Assert.Equal(1, e.Seiten);
            Belege.Ansehen($"rechtsform-{form}-{sprache}", e.Pdf);
        }
    }

    [Fact]
    public void Umfangreiche_Angaben_passen_und_die_Iban_bricht_nicht_um()
    {
        var kompl = Vollstaendig(Rechtsform.GmbHCoKG);
        var f = kompl with
        {
            Firma = "Beispielwerk Präzisionsteile und Baugruppenfertigung Verwaltungs- und Beteiligungs-GmbH & Co. KG",
            Vertretung = [.. Enumerable.Range(1, 6).Select(i => new Vertreter("Maximiliane-Alexandra", $"Beispiel-Musterhausen{i}", Funktion.Geschaeftsfuehrung, true))],
            Komplementaerin = kompl.Komplementaerin with { Aufsichtsrat = "Toni Vorlage" },
            WirtschaftsIdNr = "DE000000003-00001",
        };
        Bank[] banken = [.. Enumerable.Range(1, 3).Select(i => Bank(i, nennen: true, standard: i == 1) with { Name = "Beispielbank Musterstadt-Umland eG", Bic = "BEISDE00XXX", Inhaber = "Beispielwerk Verwaltungs-GmbH" })];
        var beleg = Musterbeleg.Erzeugen(Musterumfang.Lang, Belegsprache.De, null, null) with { Zustand = Belegzustand.Endgueltig, Nummer = "A-1002" };
        var absender = new Absender(f, banken, new(Zusatz: string.Join('\n', Enumerable.Repeat("Zusatz " + new string('x', 200), 6))), DruckDemodaten.Demologo());
        var kopf = Belegfuss.Briefkopf(f, banken, absender.Vorlage, null, beleg);
        var (seiten, _, _) = Belege.Anordnen(beleg, kopf);
        Assert.All(seiten, s =>
        {
            Assert.All(banken, b => Assert.Contains(Belege.Texte(s), t => t.Contains(Kennnummern.IbanLesbar(b.Iban), StringComparison.Ordinal)));
            Assert.All(s.OfType<Textelement>().Where(t => t.Groesse == 7), t => Assert.True(t.X + Schrift.Normal.Breite(t.Text.TrimEnd(), 7) <= 539 && t.Y < 830, $"{t}"));
        });
        var e = Belegdruck.Erzeugen(beleg, absender, Belege.OhneEinheiten, true);
        Assert.NotNull(e.Pdf);
        Belege.Ansehen("fuss-umfangreich", e.Pdf);

        var viele = Vollstaendig(Rechtsform.GmbH) with { Vertretung = [.. Enumerable.Range(1, 8).Select(i => new Vertreter("Maximiliane-Alexandra", $"Beispiel{i}", Funktion.Geschaeftsfuehrung))], Aufsichtsrat = "Toni Vorlage" };
        var kurz = Belegdruck.Erzeugen(Musterbeleg.Erzeugen(Musterumfang.Kurz, Belegsprache.De, null, null) with { Zustand = Belegzustand.Endgueltig, Nummer = "A-1003" }, new(viele, [.. banken.Take(2)], new(), DruckDemodaten.Demologo()), Belege.OhneEinheiten, false);
        Assert.NotNull(kurz.Pdf);
        Belege.Ansehen("fuss-zwei-banken-acht-personen", kurz.Pdf);
    }

    // ---- Demobeleg ----

    [Theory]
    [InlineData("prod", false, false)]
    [InlineData("prod", true, true)]
    [InlineData("prod", null, true)]
    [InlineData("dev", false, true)]
    [InlineData("dev", true, true)]
    [InlineData(null, false, true)]
    [InlineData("PROD ", false, true)]
    public void Echt_ist_nur_der_bekannte_Mandant_einer_Prod_Installation(string? kennung, bool? demomandant, bool erwartet) =>
        Assert.Equal(erwartet, Demobeleg.Gilt(new(kennung, null), demomandant is { } d ? new Mandant("100", "Firma", d) : null));
}
