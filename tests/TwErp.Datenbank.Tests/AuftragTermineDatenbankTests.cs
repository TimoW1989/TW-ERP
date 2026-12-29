using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Persistenz;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Auftrag, Paket 4: Versandtermine und Rückstand (VA06), Aufgaben zu überschrittenen Terminen, Aufträge am Kunden und das Wiederholteil. Die Tage rechnen vom heutigen Datum über den Betriebskalender; so gelten die Tests auch an
/// Wochenenden, Feiertagen und zum Jahreswechsel.
/// </summary>
public sealed partial class AuftragDatenbankTests
{
    private const string VT = "/api/auftrag/termine";
    private const string Liefererinnerung = "auftrag.lieferung.erinnern";
    private const string Terminmeldung = "auftrag.termin.melden";
    private static readonly string[] Restscheine = ["UE-2", "UE-3"];
    private static readonly string[] Preiszahlen = ["€", "75,56", "302"];
    private static readonly string[] Betragsworte = ["wert", "umsatz", "690", "6210", "13.8"];

    private async Task<T> Kalender<T>(Func<IBetriebskalender, Task<T>> frage)
    {
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        return await frage(scope.ServiceProvider.GetRequiredService<IBetriebskalender>());
    }

    /// <summary>
    /// Versandtag, der heute genau so viele Arbeitstage überschritten ist; negativ = so viele Arbeitstage voraus. Rückwärts Tag für Tag gesucht, nicht so gerechnet wie im Programm:
    /// Sonst machte der Test denselben Fehler wie das, was er prüft.
    /// </summary>
    private Task<DateOnly> Versandtag(int verzug) => Kalender(async k => verzug < 0
        ? await k.ArbeitstagAsync(Heute, -verzug)
        : await Zurueck(k, Heute, verzug));

    private static async Task<DateOnly> Zurueck(IBetriebskalender k, DateOnly tag, int arbeitstage)
    {
        for (; ; tag = tag.AddDays(-1))
        {
            if (await k.IstArbeitstagAsync(tag) && arbeitstage-- == 0)
            {
                return tag;
            }
        }
    }

    /// <summary>Neuer Partner, schon Kunde (nicht mehr Interessent): Sonst ließe sich sein Auftrag nicht bestätigen.</summary>
    private async Task<JsonNode> NeuerKunde(HttpClient c, string name)
    {
        var partner = await Post(c, P, new { name = $"{name} {Guid.NewGuid():N} GmbH", strasse = "Weg 3", ort = "00003 Musterdorf", trotzdem = true }, HttpStatusCode.Created);
        await db.AusfuehrenAsync($$"""update "{p}partner".rolle set status = 'Aktiv' where partner_id = '{{T(partner, "id")}}'""");
        return partner;
    }

    /// <summary>Als wäre der Auftrag früher bestätigt worden: Einen Versandtag in der Vergangenheit sagt niemand zu.</summary>
    private Task Verlegen(JsonNode a, DateOnly tag, int einteilung = 1) => db.AusfuehrenAsync(
        $$"""update "{p}auftrag".einteilung set bestaetigter_termin = '{{Tag(tag)}}' where nummer = {{einteilung}} and auftrag_id = (select id from "{p}auftrag".auftrag where nummer = '{{T(a, "nummer")}}')""");

    /// <summary>500 Stück zu 13,80 in zwei Teillieferungen, bestätigt (Handrechnung 11).</summary>
    private async Task<JsonNode> Handrechnung11(HttpClient vertrieb, string kunde)
    {
        var a = await Post(vertrieb, A, new
        {
            partner = kunde,
            bestellnummer = "HR-11",
            positionen = new[] { new { art = "Frei", bezeichnung = "Distanzring", menge = 500, einheit = "STK", vonHand = true, preis = 13.80m, preisgrund = "Telefonisch vereinbart", lieferzeitAt = 10, einteilungen = new[] { new { menge = 200 }, new { menge = 300 } } } },
        }, HttpStatusCode.Created);
        using var av = Av();
        await Post(av, Pfad(a) + "/termine", new { zusagen = Liste(Position(a), "einteilungen").Select(t => new { position = 10, einteilung = I(t, "nummer"), version = I(t, "version"), termin = T(t, "vorschlag") }) });
        a = await Get(vertrieb, Pfad(a));
        if (a["freigabepflichtig"]!.GetValue<bool>())
        {
            using var admin = db.Client();
            a = await Post(admin, Pfad(a) + "/freigeben", new { version = I(a, "version") });
        }
        a = await Bestaetigen(vertrieb, a);
        Assert.Equal("Bestaetigt", T(a, "status"));
        return a;
    }

    /// <summary>Handrechnung 11: 200 pünktlich, von 300 gingen 250 zu spät hinaus: Rückstand 50 Stück, 690,00 €, 4 Arbeitstage, Termintreue 1 von 2. Handrechnung 12: Mit 280 Stück und 10 % Unterlieferung ist nichts mehr offen.</summary>
    [DatenbankFact]
    public async Task Handrechnung_11_steht_so_in_VA06_und_am_Kunden()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var partner = await NeuerKunde(admin, "Muster Rückstand");
        var kunde = T(partner, "nummer")!;
        var a = await Handrechnung11(vertrieb, kunde);
        // Was andere Tests in die Vergangenheit gelegt haben, zählt hier nicht mit.
        await db.AusfuehrenAsync($$"""update "{p}auftrag".einteilung set bestaetigter_termin = current_date + 60 where bestaetigter_termin < current_date + 1""");
        var (frueh, spaet) = (await Versandtag(14), await Versandtag(4));
        await Verlegen(a, frueh);
        await Verlegen(a, spaet, 2);
        a = await Get(av, Pfad(a));
        a = await Post(av, Pfad(a) + "/lieferung", new { datum = Tag(Heute), lieferschein = "HR-1", zeilen = new[] { new { position = 10, einteilung = 1, menge = 200 } } });
        await db.AusfuehrenAsync($$"""update "{p}auftrag".liefermeldung set datum = '{{Tag(frueh.AddDays(-3))}}' where beleg = 'HR-1'""");
        a = await Post(av, Pfad(a) + "/lieferung", new { datum = Tag(Heute), lieferschein = "HR-2", zeilen = new[] { new { position = 10, einteilung = 2, menge = 250 } } });

        var zeile = Assert.Single(Liste(await Get(vertrieb, $"{VT}?zeitraum=Ueberfaellig"), "zeilen"));
        Assert.Equal((T(a, "nummer"), 2, 4, 50m, 690.00m, Tag(spaet)), (T(zeile, "auftrag"), I(zeile, "einteilung"), I(zeile, "verzug"), D(zeile, "offen"), D(zeile, "wert"), T(zeile, "termin")));
        var r = await Get(vertrieb, VT + "/rueckstand");
        Assert.Equal((1, 4, 50, 2), (I(r, "lieferungen"), I(r, "verzug"), I(r, "termintreue"), I(r, "treueAlle")));
        Assert.Equal((kunde, 690.00m), (T(Assert.Single(Liste(r, "kunden")), "partner"), D(Assert.Single(Liste(r, "wert")), "betrag")));

        // Am Kunden dieselbe Zahl, dazu der Umsatz: 450 × 13,80 = 6.210,00 €. Die erste Lieferung kann ins Vorjahr fallen.
        var k = await Get(vertrieb, $"/api/auftrag/kunden/{kunde}");
        Assert.Equal((1, 1, 1, 0), (I(k, "auftraege"), I(k, "offen"), I(k, "ueberfaellig"), I(k, "unbestaetigtGesamt")));
        var umsatz = Assert.Single(Liste(k, "umsatz"));
        Assert.Equal((690.00m, 6210.00m), (D(umsatz, "offen"), D(umsatz, "geliefert") + D(umsatz, "geliefertVorjahr")));

        // Die Arbeitsvorbereitung sieht Mengen und Tage, aber nirgends einen Betrag.
        foreach (var pfad in new[] { $"{VT}?zeitraum=Ueberfaellig", VT + "/rueckstand", $"/api/auftrag/kunden/{kunde}" })
        {
            var text = (await Get(av, pfad)).ToJsonString();
            Assert.All(Betragsworte, wort => Assert.DoesNotContain(wort, text, StringComparison.OrdinalIgnoreCase));
        }

        // Handrechnung 12: 30 weitere, 280 von 300 bei erlaubten 10 % Unterlieferung.
        await Vorgabe(admin, T(partner, "id")!, "Unterlieferung", "10");
        await Post(av, Pfad(a) + "/lieferung", new { datum = Tag(Heute), lieferschein = "HR-3", zeilen = new[] { new { position = 10, einteilung = 2, menge = 30 } } });
        Assert.Empty(Liste(await Get(vertrieb, $"{VT}?zeitraum=Alle&kunde={kunde}"), "zeilen"));
        r = await Get(vertrieb, VT + "/rueckstand");
        Assert.Equal((0, 0, 50, 2), (I(r, "lieferungen"), I(r, "verzug"), I(r, "termintreue"), I(r, "treueAlle")));
    }

    /// <summary>
    /// Stichtag des Rückstands ist der letzte Arbeitstag bis heute. Kalender: Neujahr, Karfreitag 26.03. und Ostermontag 29.03.2027, Betriebsruhe 02. bis 13.08.2027.
    /// An jedem dieser Tage gilt außerdem: Überfällig ist genau, was mindestens einen Arbeitstag Verzug hat.
    /// </summary>
    [DatenbankFact]
    public async Task Stichtag_ist_der_letzte_Arbeitstag_bis_heute()
    {
        await db.MandantAnlegenAsync("962");
        using var admin = db.Client("962");
        foreach (var (von, bis) in new[] { ("2027-01-01", "2027-01-01"), ("2027-03-26", "2027-03-26"), ("2027-03-29", "2027-03-29"), ("2027-08-02", "2027-08-13") })
        {
            await Post(admin, "/api/ressourcen/kalender/zeitraum", new { von, bis, bezeichnung = "frei" });
        }
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "962", "Test");
        var termine = scope.ServiceProvider.GetRequiredService<Termindienst>();
        var falsch = new List<string>();
        foreach (var (heute, erwartet) in new[]
        {
            ("2026-12-30", "2026-12-30"), ("2026-12-31", "2026-12-31"), ("2027-01-01", "2026-12-31"), ("2027-01-02", "2026-12-31"), ("2027-01-03", "2026-12-31"), ("2027-01-04", "2027-01-04"), // Mi bis Mo
            ("2027-01-14", "2027-01-14"), ("2027-01-15", "2027-01-15"), ("2027-01-16", "2027-01-15"), ("2027-01-17", "2027-01-15"), ("2027-01-18", "2027-01-18"), // gewöhnliche Woche, Do bis Mo
            ("2027-03-25", "2027-03-25"), ("2027-03-26", "2027-03-25"), ("2027-03-28", "2027-03-25"), ("2027-03-29", "2027-03-25"), ("2027-03-30", "2027-03-30"), // Ostern
            ("2027-07-30", "2027-07-30"), ("2027-08-02", "2027-07-30"), ("2027-08-13", "2027-07-30"), ("2027-08-15", "2027-07-30"), ("2027-08-16", "2027-08-16"), // Betriebsruhe
        })
        {
            var tag = DateOnly.Parse(heute, System.Globalization.CultureInfo.InvariantCulture);
            var stichtag = await termine.StichtagAsync(tag, default);
            if (Tag(stichtag) != erwartet)
            {
                falsch.Add($"{heute}: {Tag(stichtag)} statt {erwartet}");
            }
            foreach (var (termin, verzug) in await termine.VerzugAsync(Enumerable.Range(0, 25).Select(i => tag.AddDays(-i)), tag, default))
            {
                if (await termine.ArbeitstagAsync(termin, default) && termin < stichtag != verzug > 0)
                {
                    falsch.Add($"{heute}: zugesagt {Tag(termin)}, Verzug {verzug}");
                }
            }
        }
        Assert.Empty(falsch);
    }

    /// <summary>Wie an einem Freitag, an jedem Tag prüfbar, weil morgen frei ist: Zugesagt am letzten Arbeitstag davor und nicht geliefert ist überall ein Arbeitstag Verzug, und zuerst wird die Arbeitsvorbereitung gefragt.</summary>
    [DatenbankFact]
    public async Task Vor_einem_freien_Tag_steht_der_Rueckstand_von_gestern_ueberall()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var kunde = T(await NeuerKunde(admin, "Muster Freitag"), "nummer")!;
        var a = await Handrechnung11(vertrieb, kunde);
        await db.AusfuehrenAsync($$"""update "{p}auftrag".einteilung set bestaetigter_termin = current_date + 60 where bestaetigter_termin < current_date + 1""");
        await Post(admin, "/api/ressourcen/kalender/zeitraum", new { von = Tag(Heute.AddDays(1)), bis = Tag(Heute.AddDays(1)), bezeichnung = "Freitagstest" });
        try
        {
            var tag = await Versandtag(1);
            await Verlegen(a, tag);
            var zeile = Assert.Single(Liste(await Get(vertrieb, $"{VT}?zeitraum=Ueberfaellig"), "zeilen"));
            Assert.Equal((T(a, "nummer"), 1, 1, Tag(tag)), (T(zeile, "auftrag"), I(zeile, "einteilung"), I(zeile, "verzug"), T(zeile, "termin")));
            var r = await Get(vertrieb, VT + "/rueckstand");
            Assert.Equal((1, 1, 0, 1), (I(r, "lieferungen"), I(r, "verzug"), I(r, "termintreue"), I(r, "treueAlle")));
            Assert.Equal(kunde, T(Assert.Single(Liste(r, "kunden")), "partner"));
            Assert.Equal(1, I(await Get(vertrieb, $"/api/auftrag/kunden/{kunde}"), "ueberfaellig"));
            Assert.Equal(($"lieferung:{Tag(tag)}", null), ((await Aufgabe(Liefererinnerung, a))?.Anlass, (await Aufgabe(Terminmeldung, a))?.Anlass));

            // Heute zugesagt ist noch nicht überfällig.
            await Verlegen(a, await Versandtag(0));
            Assert.Empty(Liste(await Get(vertrieb, $"{VT}?zeitraum=Ueberfaellig"), "zeilen"));
            Assert.Equal((null, null), ((await Aufgabe(Liefererinnerung, a))?.Anlass, (await Aufgabe(Terminmeldung, a))?.Anlass));
        }
        finally
        {
            await db.AusfuehrenAsync("""delete from "{p}ressourcen".kalendertag where bezeichnung = 'Freitagstest'""");
        }
    }

    /// <summary>Überfälliges gehört zu jedem Zeitraum; Unbestätigtes nie, denn es ist dem Kunden nicht zugesagt.</summary>
    [DatenbankFact]
    public async Task Zeitraum_Kunde_Suche_und_Reihenfolge()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var kunde = T(await NeuerKunde(admin, "Muster Zeitraum"), "nummer")!;
        var a = await Handrechnung11(vertrieb, kunde);
        await Verlegen(a, await Versandtag(2));
        await Verlegen(a, Heute.AddDays(40), 2);
        await Post(vertrieb, A, new { partner = kunde, bestellnummer = "ZR-2", positionen = new[] { Zuschnitt(4) } }, HttpStatusCode.Created);
        async Task<List<int>> Zeige(string mehr) => [.. Liste(await Get(vertrieb, $"{VT}?kunde={kunde}{mehr}"), "zeilen").Select(z => I(z, "einteilung"))];
        Assert.Equal([1], await Zeige("&zeitraum=Ueberfaellig"));
        Assert.Equal([1], await Zeige("&zeitraum=DieseWoche"));
        Assert.Equal([1], await Zeige(""));
        Assert.Equal([1, 2], await Zeige("&zeitraum=Alle"));
        Assert.Equal([2, 1], await Zeige("&zeitraum=Alle&sortierung=-termin"));
        Assert.Equal([1, 2], await Zeige("&zeitraum=Alle&suche=Distanzring"));
        Assert.Equal([1, 2], await Zeige("&zeitraum=Alle&suche=HR-11"));
        Assert.Empty(await Zeige("&zeitraum=Alle&suche=ZR-2"));
        await Get(vertrieb, $"{VT}?sortierung=wert", HttpStatusCode.BadRequest);
        // Ein anderer Mandant sieht nichts davon.
        await db.MandantAnlegenAsync("961");
        using var fremd = db.Client("961");
        Assert.Equal(0, I(await Get(fremd, $"{VT}?zeitraum=Alle"), "treffer"));
        Assert.Equal((0, 0), (I(await Get(fremd, VT + "/rueckstand"), "lieferungen"), I(await Get(fremd, $"/api/auftrag/kunden/{kunde}"), "auftraege")));
    }

    /// <summary>Erst fragt eine Aufgabe die Arbeitsvorbereitung nach der Meldung, einen Arbeitstag später den Betreuer; nie beide zugleich. Lieferung oder neuer Termin beenden sie.</summary>
    [DatenbankFact]
    public async Task Ueberschrittener_Termin_wandert_und_liegt_nie_an_zwei_Stellen()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4)));
        async Task<(string? Av, string? Vertrieb)> Lage() => ((await Aufgabe(Liefererinnerung, a))?.Anlass, (await Aufgabe(Terminmeldung, a))?.Anlass);

        await Verlegen(a, await Versandtag(0));
        Assert.Equal((null, null), await Lage()); // heute ist noch Zeit
        var tag = await Versandtag(1);
        await Verlegen(a, tag);
        Assert.Equal(($"lieferung:{Tag(tag)}", null), await Lage());
        tag = await Versandtag(2);
        await Verlegen(a, tag);
        Assert.Equal((null, $"ueberschritten:{Tag(tag)}"), await Lage());
        var aufgabe = (await Aufgabe(Terminmeldung, a))!;
        Assert.NotNull(aufgabe.Person);
        Assert.All(Preiszahlen, wort => Assert.DoesNotContain(wort, aufgabe.Text, StringComparison.Ordinal));

        // Teilmenge: Der Rest bleibt überfällig, es ist derselbe Fall.
        a = await Liefern(av, await Get(av, Pfad(a)), "UE-1", 1);
        Assert.Equal((null, $"ueberschritten:{Tag(tag)}"), await Lage());
        // Zwei melden denselben Rest zugleich aus VA06: Er geht nur einmal hinaus.
        var pfad = U(Pfad(a) + "/lieferung");
        var antworten = await Task.WhenAll(Restscheine.Select(schein => av.PostAsJsonAsync(pfad, new { datum = Tag(Heute), lieferschein = schein, zeilen = new[] { new { position = 10, menge = 3 } } })));
        Assert.Single(antworten, x => x.IsSuccessStatusCode);
        Assert.All(antworten, x => Assert.True((int)x.StatusCode < 500));
        Assert.Equal((null, null), await Lage());
    }

    /// <summary>„Droht“ meldet nur, was wirklich im Weg steht: Halt oder eine offene Änderung, und nur kurz vorher.</summary>
    [DatenbankFact]
    public async Task Gefaehrdeter_Termin_wird_nur_mit_Hindernis_gemeldet()
    {
        using var vertrieb = await Vertrieb();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4)));
        var tag = await Versandtag(-3);
        await Verlegen(a, tag);
        Assert.Null(await Aufgabe(Terminmeldung, a));
        a = await Post(vertrieb, Pfad(a) + "/halt", new { version = I(await Get(vertrieb, Pfad(a)), "version"), halt = true, grund = "Zeichnung in Klärung" });
        var aufgabe = await Aufgabe(Terminmeldung, a);
        Assert.Equal(($"droht:{Tag(tag)}", "Termin in Gefahr"), (aufgabe?.Anlass, aufgabe?.Titel));
        await Verlegen(a, await Versandtag(-4));
        Assert.Null(await Aufgabe(Terminmeldung, a));
        // Auf Halt kann nichts hinausgegangen sein: gleich an den Betreuer, nicht an die Arbeitsvorbereitung.
        tag = await Versandtag(1);
        await Verlegen(a, tag);
        Assert.Equal((null, $"ueberschritten:{Tag(tag)}"), ((await Aufgabe(Liefererinnerung, a))?.Anlass, (await Aufgabe(Terminmeldung, a))?.Anlass));
        a = await Post(vertrieb, Pfad(a) + "/halt", new { version = I(await Get(vertrieb, Pfad(a)), "version"), halt = false });
        Assert.NotNull(await Aufgabe(Liefererinnerung, a));

        // Eine Stornierung liegt bei der Arbeitsvorbereitung: Sie hat ihre eigene Aufgabe, eine zweite zum Termin gibt es nicht.
        a = await Beantragen(vertrieb, a, new { id = Id(a), storno = "BedarfEntfallen" });
        Assert.Equal((null, null), ((await Aufgabe(Liefererinnerung, a))?.Anlass, (await Aufgabe(Terminmeldung, a))?.Anlass));
    }

    /// <summary>
    /// Zuschnitt damals von Hand 70,00 €, heute nach Liste 75,56 €: + 7,9 % (75,56 ÷ 70,00 = 1,0794). Der Preis steht nur dort, wo ihn das Recht schützt.
    /// </summary>
    [DatenbankFact]
    public async Task Wiederholteil_kommt_mit_heutigem_Preis_und_sagt_den_Unterschied()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var z = System.Text.Json.JsonSerializer.SerializeToNode(Zuschnitt(4))!;
        (z["vonHand"], z["preis"], z["preisgrund"], z["text"]) = (true, 70.00m, "Messepreis", "Ecken gerundet");
        var alt = await Telefon(vertrieb, HttpStatusCode.Created, z, new { art = "Text", bezeichnung = "Wie besprochen" }, new { art = "Artikel", artikel = "50000002", menge = 5 });
        var v = await Get(vertrieb, Pfad(alt) + "/vorlage");
        var neu = v["neu"]!;
        Assert.Equal("Zuschnitt Text Fertigteil", string.Join(' ', Liste(neu, "positionen").Select(p => T(p, "art"))));
        Assert.Equal((75.56m, 4m, false, "Ecken gerundet"), (D(Position(neu), "preis"), D(Position(neu), "menge"), Position(neu)["vonHand"]!.GetValue<bool>(), T(Position(neu), "text")));
        Assert.Contains(Liste(v, "preishinweise"), h => T(h, "text") == "Preis 75,56 € je Stk statt 70,00 € je Stk (+7,9 %, damals von Hand: Messepreis).");
        Assert.DoesNotContain("70,00", string.Join(' ', Liste(v, "hinweise").Select(h => T(h, "text"))), StringComparison.Ordinal);
        Assert.Equal("Zuschnitt", string.Join(' ', Liste((await Get(vertrieb, $"{Pfad(alt)}/vorlage?position=10"))["neu"]!, "positionen").Select(p => T(p, "art"))));
        await Get(vertrieb, $"{Pfad(alt)}/vorlage?position=999", HttpStatusCode.NotFound);

        // Mit dem Bezug angelegt, steht er im Protokoll; ein erfundener Auftrag nicht.
        var a = await Post(vertrieb, A, new { partner = "100001", bestellart = "Telefonisch", besteller = "Erika Beispiel", vorlage = T(alt, "nummer"), positionen = new[] { Zuschnitt(4) } }, HttpStatusCode.Created);
        Assert.Contains($"Mit Positionen aus Auftrag {T(alt, "nummer")}.", (await Get(vertrieb, Pfad(a) + "/aenderungen")).ToJsonString(), StringComparison.Ordinal);

        // Zuletzt bestellt: jedes Teil einmal, das jüngste zuerst, ohne Preis.
        var teile = (await Get(vertrieb, "/api/auftrag/kunden/100001/zuletzt")).AsArray();
        Assert.InRange(teile.Count, 2, 8);
        Assert.Single(teile, t => T(t!, "masse") == "PE1000 REIN 1000 × 625 × 20 mm");
        Assert.All(Preisworte, wort => Assert.DoesNotContain(wort, teile.ToJsonString(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Der Artikel hat seitdem einen neuen Index und einen anderen Werkstoff: übernommen wird der aktuelle Stand, und beides steht dabei.</summary>
    [DatenbankFact]
    public async Task Wiederholteil_nennt_neuen_Index_Werkstoff_und_Sperre()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var alt = await Bestaetigt("WH-1");
        var artikel = T(Position(alt), "artikel")!;
        var pfad = $"{M}/{T(Liste(await Get(av, $"{M}?nummer={artikel}"), "zeilen").Single(), "id")}";
        async Task<List<string>> Sagt() => [.. Liste(await Get(vertrieb, $"{Pfad(alt)}/vorlage?position=10"), "hinweise").Select(h => T(h, "text")!)];
        Assert.DoesNotContain(await Sagt(), h => h.StartsWith("Index", StringComparison.Ordinal) || h.StartsWith("Werkstoff", StringComparison.Ordinal));

        var e = await Get(av, pfad);
        e = await Post(av, $"{pfad}/indizes", new { version = I(e, "version"), index = "B", aenderungsgrund = "Fase größer" });
        e = await Get(av, pfad);
        await Post(av, $"{pfad}/indizes/{T(Liste(e, "indizes").Single(i => T(i, "index") == "B"), "id")}/freigeben", new { version = I(e, "version") });
        await db.AusfuehrenAsync($$"""update "{p}material".artikel set werkstoff_id = null, werkstoff_text = 'Beispielstahl' where nummer = '{{artikel}}'""");
        var sagt = await Sagt();
        Assert.Contains("Index B statt A.", sagt);
        Assert.Contains(sagt, h => h.StartsWith("Werkstoff ", StringComparison.Ordinal) && h.Contains(" statt ", StringComparison.Ordinal));
        // Die Werkzeugkosten waren einmalig.
        Assert.Contains(Liste(await Get(vertrieb, $"{Pfad(alt)}/vorlage"), "hinweise"), h => T(h, "text")!.Contains("sind einmalige Kosten", StringComparison.Ordinal));
        Assert.Equal("B", T(Position((await Get(vertrieb, $"{Pfad(alt)}/vorlage?position=10"))["neu"]!), "index"));
    }

    /// <summary>Gemessen an angefassten Zeilen, nicht an der Uhr: 100.000 offene Lieferungen, davon wenige bald fällig.</summary>
    [DatenbankFact]
    public async Task Versandtermine_lesen_bei_100000_Lieferungen_nur_wenig()
    {
        using var vertrieb = await Vertrieb();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4)));
        // In Stapeln: Kein einzelner Befehl hängt am Tempo des Rechners.
        const int Stapel = 2_500;
        for (var von = 1; von <= 50_000; von += Stapel)
        {
            await db.AusfuehrenAsync($$"""
                do $$
                declare kopf text; pos text; teil text; quelle uuid;
                begin
                  select id into quelle from "{p}auftrag".auftrag where nummer = '{{T(a, "nummer")}}';
                  select string_agg(quote_ident(column_name), ',') into kopf from information_schema.columns where table_schema = '{p}auftrag' and table_name = 'auftrag' and is_generated = 'NEVER' and column_name not in ('id', 'nummer', 'bestellnummer', 'bestellschluessel', 'partner');
                  select string_agg(quote_ident(column_name), ',') into pos from information_schema.columns where table_schema = '{p}auftrag' and table_name = 'position' and is_generated = 'NEVER' and column_name not in ('id', 'auftrag_id');
                  select string_agg(quote_ident(column_name), ',') into teil from information_schema.columns where table_schema = '{p}auftrag' and table_name = 'einteilung' and is_generated = 'NEVER' and column_name not in ('id', 'auftrag_id', 'position_id', 'bestaetigter_termin');
                  execute 'insert into "{p}auftrag".auftrag (id, nummer, bestellnummer, bestellschluessel, partner, ' || kopf || ') select md5(''tk'' || g)::uuid, (7000000 + g)::text, ''TM-'' || g, ''TM'' || g, (900000 + g % 5000)::text, ' || kopf || ' from "{p}auftrag".auftrag, generate_series({{von}}, {{von + Stapel - 1}}) g where id = $1' using quelle;
                  execute 'insert into "{p}auftrag".position (id, auftrag_id, ' || pos || ') select md5(''tp'' || g)::uuid, md5(''tk'' || g)::uuid, ' || pos || ' from "{p}auftrag".position, generate_series({{von}}, {{von + Stapel - 1}}) g where auftrag_id = $1' using quelle;
                  -- Je Auftrag zwei offene Lieferungen, verteilt über zwei Jahre; einige sind überfällig.
                  execute 'insert into "{p}auftrag".einteilung (id, auftrag_id, position_id, bestaetigter_termin, ' || teil || ') select md5(''te'' || g)::uuid, md5(''tk'' || g)::uuid, md5(''tp'' || g)::uuid, current_date + 20 + g % 700, ' || teil || ' from "{p}auftrag".einteilung, generate_series({{von}}, {{von + Stapel - 1}}) g where auftrag_id = $1' using quelle;
                  execute 'insert into "{p}auftrag".einteilung (id, auftrag_id, position_id, bestaetigter_termin, ' || teil || ') select md5(''tz'' || g)::uuid, md5(''tk'' || g)::uuid, md5(''tp'' || g)::uuid, current_date + 20 + g % 700, ' || regexp_replace(teil, '(^|,)nummer(,|$)', '\1 2 \2') || ' from "{p}auftrag".einteilung, generate_series({{von}}, {{von + Stapel - 1}}) g where auftrag_id = $1' using quelle;
                  update "{p}auftrag".einteilung set bestaetigter_termin = current_date - 20 where id in (select md5('te' || g)::uuid from generate_series({{von}}, {{Math.Min(300, von + Stapel - 1)}}) g);
                end $$;
                """);
        }
        // Ein einzelner uralter Termin, wie ihn andere Tests hinterlassen: Kam er in die Stichprobe von ANALYZE, hielt PostgreSQL ein ganzes Hundertstel der Tabelle für fällig (1.200 statt 300 Zeilen)
        // und las in zwei von drei Läufen alles. Mit diesem Ziel liest ANALYZE die ganze Tabelle; der Plan hängt dann nur noch von Abfrage und Index ab.
        await db.AusfuehrenAsync("""
            update "{p}auftrag".einteilung set bestaetigter_termin = current_date - 300 where id = md5('tz1000')::uuid;
            alter table "{p}auftrag".einteilung alter column bestaetigter_termin set statistics 1000;
            """);
        foreach (var tabelle in new[] { "auftrag", "position", "einteilung" })
        {
            await db.AusfuehrenAsync($$"""vacuum analyze "{p}auftrag".{{tabelle}}""");
        }
        try
        {
            Assert.True(I(await Get(vertrieb, $"{VT}?zeitraum=Alle"), "treffer") >= 100_000);
            // Eine Seite mit Zählung, die Zahlen darüber und das Kundenblatt: nur was fällig ist oder dem Kunden gehört.
            foreach (var (pfad, hoechstens) in new[] { (VT, 6_000), ($"{VT}?zeitraum=Ueberfaellig", 6_000), (VT + "/rueckstand", 6_000), ($"{VT}?zeitraum=Alle&suche=TM-4711", 3_000), ("/api/auftrag/kunden/900011", 3_000), ("/api/auftrag/kunden/900011/zuletzt", 3_000) })
            {
                var aufwand = await Abfragemesser.MessenAsync(db, vertrieb, c => Get(c, pfad));
                Assert.All(aufwand.Plaene, p => Assert.True(p.Angefasst < hoechstens, $"{pfad}: {p.Angefasst} Zeilen angefasst\n{p.Sql}\n{p.Plan}"));
            }
        }
        finally
        {
            for (var bis = 7_002_500; bis <= 7_050_000; bis += 2_500)
            {
                await db.AusfuehrenAsync($$"""delete from "{p}auftrag".auftrag where nummer > '7000000' and nummer <= '{{bis}}' and length(nummer) = 7""");
            }
            await db.AusfuehrenAsync("""alter table "{p}auftrag".einteilung alter column bestaetigter_termin set statistics default;""");
            await db.AusfuehrenAsync("""analyze "{p}auftrag".auftrag; analyze "{p}auftrag".position; analyze "{p}auftrag".einteilung;""");
        }
    }
}
