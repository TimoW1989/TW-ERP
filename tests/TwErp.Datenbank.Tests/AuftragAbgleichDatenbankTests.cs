using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang.Contracts;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Auftrag (Paket 2) gegen PostgreSQL: Abgleich der Bestellung, Entscheidungen, Freigabe mit Rückgabe, Klärung je Position, Aufgaben und Übergabe an die Artikelfreigabe.
/// Beträge von Hand mit dem Angebot aus <see cref="Angenommen"/>: 35,22 € je 10 ab 50 Stück.
/// </summary>
public sealed partial class AuftragDatenbankTests
{
    /// <summary>Auftrag über 100 Stück zu 35,22 je 10 (352,20 €) mit freigegebenem Artikel und zugesagtem Termin, dazu Werkzeug 132,00 €: Es fehlt nur noch der Abgleich.</summary>
    private async Task<JsonNode> Bestaetigbar(string zeichnung, string bestellnummer)
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var angebot = await Angenommen(zeichnung, 100, bestellnummer, lieferzeit: 10);
        var a = await Post(vertrieb, A, new { angebot }, HttpStatusCode.Created);
        await ArtikelFreigeben(T(Position(a), "artikel")!);
        await Zusagen(av, await Get(av, Pfad(a)));
        a = await Get(vertrieb, Pfad(a));
        Assert.Empty(Offen(a));
        return a;
    }

    private static Task<JsonNode> Abweichung(HttpClient c, JsonNode a, string merkmal, string entscheidung, int? position = 10, object? zahl = null, int? je = null, string? laut = null, string? grund = null, HttpStatusCode erwartet = HttpStatusCode.OK) =>
        Post(c, Pfad(a) + "/abweichungen", new { version = I(a, "version"), position, merkmal, laut, zahl, je, entscheidung, grund }, erwartet);

    private static JsonNode Zeile(JsonNode a, string merkmal) => Liste(a, "abweichungen").Single(x => T(x, "merkmal") == merkmal);

    private async Task<List<(string Schluessel, string Text, Guid? Person)>> Soll(string automatik, params string[] schluessel)
    {
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        return [.. (await scope.ServiceProvider.GetServices<IAufgabenquelle>().Single(q => q.Automatik == automatik).SollAsync(schluessel)).Select(s => (s.Schluessel, s.Text, s.Person))];
    }

    // ---- Abgleich ----

    /// <summary>
    /// Bestellt zu 34,00 je 10: (35,22 − 34,00) ÷ 35,22 = 3,46 %, 340,00 − 352,20 = −12,20 €, frei. 33,00: 2,22 ÷ 35,22 = 6,30 %, 330,00 − 352,20 = −22,20 €, zweite Person.
    /// </summary>
    [DatenbankFact]
    public async Task Preis_laut_Bestellung_wird_entschieden_und_ueber_der_Grenze_von_einer_zweiten_Person_freigegeben()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var a = await Bestaetigbar("AB-1", "4500-AB1");

        // Ohne den Vergleich geht eine schriftliche Bestellung nicht hinaus.
        Assert.Contains("vergleichen", T(await Post(vertrieb, Pfad(a) + "/bestaetigen", new { version = I(a, "version") }, HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);

        a = await Abweichung(vertrieb, a, "Preis", "Offen", zahl: 34.00m);
        var z = Zeile(a, "Preis");
        Assert.Equal((34.00m, 35.22m, -12.20m, 3.46m), (D(z, "lautZahl"), D(z, "unserZahl"), D(z, "betragsdifferenz"), Math.Round(Math.Abs(D(z, "prozentDifferenz")), 2)));
        Assert.Equal((35.22m, "Vertrieb"), (D(Position(a), "preis"), T(a, "wartetAuf")));
        await Bestaetigen(vertrieb, a, HttpStatusCode.BadRequest);

        a = await Abweichung(vertrieb, a, "Preis", "Uebernommen");
        Assert.Equal((34.00m, 340.00m, "Hand", "Laut Bestellung", false), (D(Position(a), "preis"), D(Position(a), "wert"), T(Position(a), "preisquelle"), T(Position(a), "preisgrund"), a["freigabepflichtig"]!.GetValue<bool>()));

        a = await Abweichung(vertrieb, a, "Preis", "Uebernommen", zahl: 33.00m);
        z = Zeile(a, "Preis");
        Assert.Equal((330.00m, 35.22m, -22.20m, 6.30m), (D(Position(a), "wert"), D(z, "unserZahl"), D(z, "betragsdifferenz"), Math.Round(Math.Abs(D(z, "prozentDifferenz")), 2)));
        Assert.Equal((true, "Freigabe", false), (a["freigabepflichtig"]!.GetValue<bool>(), T(a, "wartetAuf"), a["darfFreigeben"]!.GetValue<bool>()));
        await Post(vertrieb, Pfad(a) + "/freigeben", new { version = I(a, "version") }, HttpStatusCode.Forbidden);

        // Die Arbeitsvorbereitung erfährt weder den Preis noch, dass über ihn gestritten wird.
        foreach (var pfad in new[] { Pfad(a), Pfad(a) + "/aenderungen", $"{A}?suche={T(a, "nummer")}" })
        {
            var text = (await Get(av, pfad)).ToJsonString();
            Assert.All(["\"Preis\"", "/Preis", "33.00", "33,00", "35.22", "35,22", "22.2", "22,2", "Laut Bestellung", "%"], x => Assert.DoesNotContain(x, text, StringComparison.Ordinal));
        }
        Assert.All((await Soll("auftrag.freigabe.melden", T(a, "nummer")!)).Concat(await Soll("auftrag.bestaetigung.erinnern", T(a, "nummer")!)), s => Assert.DoesNotMatch("[0-9]+,[0-9]{2}|%", s.Text));

        // Zurückgeben mit Grund, unverändert erneut vorlegen, dann freigeben.
        await Post(admin, Pfad(a) + "/freigabe/zurueck", new { version = I(a, "version") }, HttpStatusCode.BadRequest);
        await Post(vertrieb, Pfad(a) + "/freigabe/zurueck", new { version = I(a, "version"), grund = "x" }, HttpStatusCode.Forbidden);
        Assert.NotEmpty(await Soll("auftrag.freigabe.melden", T(a, "nummer")!));
        a = await Post(admin, Pfad(a) + "/freigabe/zurueck", new { version = I(a, "version"), grund = "Unter 34,00 nur mit Rahmen" });
        Assert.Equal(("Vertrieb", "Unter 34,00 nur mit Rahmen", "test"), (T(a, "wartetAuf"), T(a, "rueckgabegrund"), T(a, "rueckgabeVon")));
        Assert.Empty(await Soll("auftrag.freigabe.melden", T(a, "nummer")!));
        Assert.Contains("zurückgegeben", Assert.Single(await Soll("auftrag.bestaetigung.erinnern", T(a, "nummer")!)).Text, StringComparison.Ordinal);
        Assert.DoesNotContain("34,00", (await Get(av, Pfad(a))).ToJsonString() + (await Get(av, Pfad(a) + "/aenderungen")).ToJsonString(), StringComparison.Ordinal);
        await Post(admin, Pfad(a) + "/freigeben", new { version = I(a, "version") }, HttpStatusCode.Conflict);
        a = await Post(vertrieb, Pfad(a) + "/freigabe/vorlegen", new { version = I(a, "version") });
        Assert.Equal("Freigabe", T(a, "wartetAuf"));
        a = await Post(admin, Pfad(a) + "/freigeben", new { version = I(a, "version") });
        Assert.Equal(("test", "Vertrieb"), (T(a, "freigabeVon"), T(a, "wartetAuf")));

        // Übernommenes ist keine Abweichung im Beleg: Dort steht schlicht der neue Preis.
        a = await Bestaetigen(vertrieb, a);
        var beleg = await Pdftext(vertrieb, $"/api/dms/dokumente/{T(Liste(a, "bestaetigungen").Single()["beleg"], "dokument")}/versionen/1/inhalt");
        Assert.Contains("330,00", beleg, StringComparison.Ordinal);
        Assert.All(["35,22", "Abweichung", "Rahmen"], x => Assert.DoesNotContain(x, beleg, StringComparison.Ordinal));
    }

    /// <summary>Unser Preis bleibt: Der Auftrag ändert sich nicht, die Auftragsbestätigung nennt beide Werte, und der interne Grund steht nirgends im Beleg.</summary>
    [DatenbankFact]
    public async Task Unser_Wert_bleibt_und_steht_als_Abweichung_in_der_Auftragsbestaetigung()
    {
        using var vertrieb = await Vertrieb();
        var a = await Bestaetigbar("AB-2", "4500-AB2");
        a = await Abweichung(vertrieb, a, "Preis", "UnserWertBleibt", zahl: 34.00m, grund: "Materialaufschlag nicht verhandelbar");
        a = await Abweichung(vertrieb, a, "Werkstoff", "UnserWertBleibt", laut: "S235");
        await Abweichung(vertrieb, a, "Werkstoff", "Uebernommen", laut: "S235", erwartet: HttpStatusCode.BadRequest);
        await Abweichung(vertrieb, a, "Werkstoff", "Offen", laut: "C45", position: 99, erwartet: HttpStatusCode.BadRequest);
        a = await Abweichung(vertrieb, a, "Zahlungsbedingung", "UnserWertBleibt", position: null, laut: "60 Tage netto");
        Assert.Equal((352.20m, false, "Vertrieb"), (D(Position(a), "wert"), a["freigabepflichtig"]!.GetValue<bool>(), T(a, "wartetAuf")));
        a = await Bestaetigen(vertrieb, a);
        var text = await Pdftext(vertrieb, $"/api/dms/dokumente/{T(Liste(a, "bestaetigungen").Single()["beleg"], "dokument")}/versionen/1/inhalt");
        Assert.All(["Abweichung", "34,00", "35,22", "S235", "60 Tage netto", "352,20"], x => Assert.Contains(x, text, StringComparison.Ordinal));
        Assert.DoesNotContain("Materialaufschlag", text, StringComparison.Ordinal);
        await Abweichung(vertrieb, a, "Preis", "Offen", zahl: 30m, erwartet: HttpStatusCode.Conflict);
    }

    /// <summary>
    /// Bestellt sind 60 statt 100 Stück: Der angenommene Preis gilt für 100, das Angebot nennt für 60 die Stufe 50 (35,22 je 10): 60 × 3,522 = 211,32. Bei 9 Stück nennt es nichts, und der alte Preis bleibt nicht still stehen.
    /// Zurückgenommen gelten wieder 100 Stück zu 352,20.
    /// </summary>
    [DatenbankFact]
    public async Task Uebernommene_Menge_wird_neu_bewertet_und_laesst_sich_zuruecknehmen()
    {
        using var vertrieb = await Vertrieb();
        var a = await Bestaetigbar("AB-3", "4500-AB3");
        a = await Abweichung(vertrieb, a, "Menge", "Uebernommen", zahl: 60);
        Assert.Equal((60m, 35.22m, 211.32m), (D(Position(a), "menge"), D(Position(a), "preis"), D(Position(a), "wert")));
        a = await Abweichung(vertrieb, a, "Menge", "Uebernommen", zahl: 9);
        Assert.Null(Position(a)["preis"]);
        Assert.Contains("Position 10: Der Preis fehlt.", Offen(a));
        a = await Lies(await vertrieb.DeleteAsync(U($"{Pfad(a)}/abweichungen/{T(Zeile(a, "Menge"), "id")}?version={I(a, "version")}")), HttpStatusCode.OK);
        Assert.Equal((100m, 35.22m, 352.20m, 0), (D(Position(a), "menge"), D(Position(a), "preis"), D(Position(a), "wert"), Liste(a, "abweichungen").Count));

        // Ein bestellter neuer Index: am Artikel in Arbeit angelegt, dort wartet die Freigabe; die Arbeitsvorbereitung hat dafür eine Aufgabe, nicht zwei.
        a = await Abweichung(vertrieb, a, "Index", "Uebernommen", laut: "B");
        var artikel = T(Position(a), "artikel")!;
        Assert.Equal("B", T(Position(a), "index"));
        Assert.Contains("Position 10: Index B ist noch nicht freigegeben.", Offen(a));
        Assert.Contains("Index B", Assert.Single(await Soll("auftrag.klaerung.melden", T(a, "nummer")!)).Text, StringComparison.Ordinal);
        Assert.Empty(await Soll("material.freigabe.melden", artikel));
        a = await Post(vertrieb, Pfad(a) + "/abgleich", new { version = I(a, "version") });
        Assert.Equal("demo.vertrieb", T(a, "abgleichVon"));
    }

    /// <summary>Wunsch heute, zugesagt später: Die Abweichung steht vor dem Bestätigen da, ohne dass sie jemand eintippt, und in der Auftragsbestätigung. Ohne Wunsch gibt es keine Zeile.</summary>
    [DatenbankFact]
    public async Task Verfehlter_Wunschtermin_ist_eine_Abweichung()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var e = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(Zuschnitt(4)))!;
        e["wunschtermin"] = Tag(Heute);
        var a = await Telefon(vertrieb, HttpStatusCode.Created, e, Zuschnitt(4, 500));
        var z = Assert.Single(Liste(a, "abweichungen"));
        Assert.Equal(("Termin", 10, Tag(Heute), T(Position(a)["einteilung"], "vorschlag"), "UnserWertBleibt"), (T(z, "merkmal"), I(z, "position"), T(z, "lautTag"), T(z, "unserTag"), T(z, "entscheidung")));

        // Die Arbeitsvorbereitung sagt noch später zu und schreibt dem Vertrieb, warum.
        var spaeter = Tag(Enumerable.Range(20, 7).Select(Heute.AddDays).First(t => t.DayOfWeek == DayOfWeek.Wednesday));
        var version = I(Position(a)["einteilung"]!, "version");
        a = await Post(av, Pfad(a) + "/termine", new { zusagen = new[] { new { position = 10, version, termin = spaeter, grund = "Säge bis dahin belegt" } } }, HttpStatusCode.OK);
        Assert.Equal((spaeter, "Säge bis dahin belegt"), (T(Zeile(a, "Termin"), "unserTag"), T(Position(a)["einteilung"], "vermerk")));
        a = await Get(vertrieb, Pfad(a));
        a = await Bestaetigen(vertrieb, a);
        var text = await Pdftext(vertrieb, $"/api/dms/dokumente/{T(Liste(a, "bestaetigungen").Single()["beleg"], "dokument")}/versionen/1/inhalt");
        Assert.All(["Abweichung", Heute.ToString("dd.MM.yyyy", null), DateOnly.Parse(spaeter, null).ToString("dd.MM.yyyy", null)], x => Assert.Contains(x, text, StringComparison.Ordinal));
        Assert.DoesNotContain("Säge", text, StringComparison.Ordinal);
    }

    // ---- Klärung und Aufgaben ----

    /// <summary>Rückfrage der Arbeitsvorbereitung: Der Auftrag liegt beim Vertrieb, mit der Antwort wieder bei ihr. Drei Tage Fremdleistung verschieben den frühesten Termin.</summary>
    [DatenbankFact]
    public async Task Rueckfrage_und_Fremdleistung_je_Position()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        var a = await OhneArtikel(vertrieb, "KL-1", "KL-1");
        var nummer = T(a, "nummer")!;
        Task<JsonNode> Klaeren(HttpClient c, object e, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(c, Pfad(a) + "/klaerung", e, erwartet);
        Assert.Contains("keinen Artikel", Assert.Single(await Soll("auftrag.klaerung.melden", nummer)).Text, StringComparison.Ordinal);
        await Klaeren(lesen, new { position = 10, art = "Rueckfrage", vermerk = "?" }, HttpStatusCode.Forbidden);
        await Klaeren(vertrieb, new { position = 10, art = "Rueckfrage", vermerk = "?" }, HttpStatusCode.Forbidden);
        await Klaeren(av, new { position = 10, art = "Rueckfrage" }, HttpStatusCode.BadRequest);
        a = await Klaeren(av, new { position = 10, art = "Rueckfrage", vermerk = "Gilt die Zeichnung vom Mai?" });
        Assert.Equal("Vertrieb", T(a, "wartetAuf"));
        Assert.Equal(1, I(await Get(vertrieb, $"{A}?wartetAuf=Vertrieb&suche={nummer}"), "treffer"));
        Assert.Empty(await Soll("auftrag.klaerung.melden", nummer));
        Assert.Contains("Rückfrage zu Position 10", Assert.Single(await Soll("auftrag.bestaetigung.erinnern", nummer)).Text, StringComparison.Ordinal);
        await Klaeren(av, new { position = 10, art = "Rueckfrage", vermerk = "noch einmal" }, HttpStatusCode.Conflict);
        await Klaeren(av, new { position = 10, version = 1, art = "Rueckfrage", antwort = "ja" }, HttpStatusCode.Forbidden);
        a = await Klaeren(vertrieb, new { position = 10, version = 1, art = "Rueckfrage", antwort = "Ja, Stand Mai." });
        var k = Assert.Single(Liste(Position(a), "klaerung"));
        Assert.Equal(("Ja, Stand Mai.", "demo.vertrieb", true, "Arbeitsvorbereitung"), (T(k, "antwort"), T(k, "antwortVon"), k["erledigt"]!.GetValue<bool>(), T(a, "wartetAuf")));

        var vorher = DateOnly.Parse(T(Position(a)["einteilung"], "fruehester")!, null);
        a = await Klaeren(av, new { position = 10, art = "Fremdleistung", tage = 3, vermerk = "Härten" });
        Assert.InRange(DateOnly.Parse(T(Position(a)["einteilung"], "fruehester")!, null).DayNumber - vorher.DayNumber, 3, 14);
        await Klaeren(av, new { position = 10, art = "Beistellung", vermerk = "x" }, HttpStatusCode.Forbidden);
    }

    /// <summary>
    /// Der Kunde verlangt Erstmuster und schließt Regenerat aus. Erstmuster klärt die Arbeitsvorbereitung, aber nur beim ersten Auftrag; Regenerat im Artikel geht nur mit Grund hinaus.
    /// </summary>
    [DatenbankFact]
    public async Task Erstmuster_und_ausgeschlossenes_Regenerat_halten_an_bis_jemand_sie_klaert()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var kunde = await Post(admin, P, new { name = "Muster Vorgaben GmbH", strasse = "Weg 2", ort = "00002 Musterdorf" }, HttpStatusCode.Created);
        var (nummer, id) = (T(kunde, "nummer"), T(kunde, "id"));
        await Post(vertrieb, $"{P}/{id}/vorgaben", new { art = "Erstmuster", wert = "Verlangt" });
        await Post(vertrieb, $"{P}/{id}/vorgaben", new { art = "Rezyklat", wert = "Gesperrt" });
        await db.AusfuehrenAsync("update \"{p}material\".artikel set rezyklat = 'Rezyklat' where nummer = '50000003'");
        try
        {
            var a = await Post(vertrieb, A, new { partner = nummer, bestellnummer = "EM-1", positionen = new object[] { new { art = "Artikel", artikel = "50000003", menge = 100, einheit = "STK", vonHand = true, preis = 1.00m, preisgrund = "Vereinbart", lieferzeitAt = 10 } } }, HttpStatusCode.Created);
            Assert.Contains(Offen(a), x => x.Contains("Erstmuster", StringComparison.Ordinal));
            Assert.Contains(Offen(a), x => x.Contains("schließt Regenerat aus", StringComparison.Ordinal));
            await Post(av, Pfad(a) + "/klaerung", new { position = 10, art = "Erstmuster", erledigt = true }, HttpStatusCode.BadRequest);
            await Post(av, Pfad(a) + "/klaerung", new { position = 10, art = "Erstmuster", erledigt = true, vermerk = "5 Muster vorab" });
            await Post(vertrieb, Pfad(a) + "/klaerung", new { position = 10, art = "Regenerat", erledigt = true }, HttpStatusCode.BadRequest);
            a = await Post(vertrieb, Pfad(a) + "/klaerung", new { position = 10, art = "Regenerat", erledigt = true, vermerk = "Einkauf hat zugestimmt" });
            Assert.DoesNotContain(Offen(a), x => x.Contains("Erstmuster", StringComparison.Ordinal) || x.Contains("Regenerat", StringComparison.Ordinal));
            Assert.Contains(Liste(a, "hinweise"), x => x.ToString().Contains("Einkauf hat zugestimmt", StringComparison.Ordinal));
        }
        finally
        {
            await db.AusfuehrenAsync("update \"{p}material\".artikel set rezyklat = 'Neuware' where nummer = '50000003'");
        }
    }

    /// <summary>Ein Vorartikel, auf den ein Auftrag wartet, steht in einer Aufgabe, nicht in zweien. Mit der Freigabe ist die Position frei, auch wenn das Ereignis zweimal kommt.</summary>
    [DatenbankFact]
    public async Task Freigabe_des_Artikels_ist_eine_Aufgabe_und_macht_die_Position_frei()
    {
        using var vertrieb = await Vertrieb();
        var a = await Post(vertrieb, A, new { angebot = await Angenommen("AB-5", 100, "4500-AB5", lieferzeit: 10) }, HttpStatusCode.Created);
        var (nummer, artikel) = (T(a, "nummer")!, T(Position(a), "artikel")!);
        Assert.Contains("noch Vorartikel", Assert.Single(await Soll("auftrag.klaerung.melden", nummer)).Text, StringComparison.Ordinal);
        Assert.Empty(await Soll("material.freigabe.melden", artikel));
        await ArtikelFreigeben(artikel);
        await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
        await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
        Assert.Equal(["Position 10: Termin zusagen."], Offen(await Get(vertrieb, Pfad(a))));
        Assert.DoesNotContain("Vorartikel", Assert.Single(await Soll("auftrag.klaerung.melden", nummer)).Text, StringComparison.Ordinal);
    }

    /// <summary>Die Arbeitsvorbereitung ordnet selbst zu; Vorschläge nennen zuerst den Artikel mit derselben Zeichnung. Der falsche Artikel braucht einen Grund, steht als Abweichung im Beleg, und sein Preis gilt nicht als letzter Preis des Artikels.</summary>
    [DatenbankFact]
    public async Task Artikel_vorschlagen_und_zuordnen()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await OhneArtikel(vertrieb, "Z-2041-12", "ZU-4");
        var vorschlaege = (JsonArray)await Get(av, $"{Pfad(a)}/artikelvorschlaege?position=10");
        Assert.Equal(("50000002", 0), (T(vorschlaege[0], "nummer"), vorschlaege[0]!["unterschiede"]!.AsArray().Count));
        object Setze(JsonNode x, string artikel, string? grund = null) => new { version = I(x, "version"), position = 10, artikel, grund };
        Assert.Contains("Z-2041-12", T(await Post(av, Pfad(a) + "/artikel", Setze(a, "50000001"), HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
        var richtig = await Post(av, Pfad(a) + "/artikel", Setze(a, "50000002"));
        Assert.Equal(("50000002", 0), (T(Position(richtig), "artikel"), Liste(richtig, "abweichungen").Count));

        var b = await OhneArtikel(vertrieb, "HP-77", "ZU-5");
        b = await Post(av, Pfad(b) + "/artikel", Setze(b, "50000001", "Kunde bestätigt gleiches Teil"));
        Assert.Equal(("HP-77", "Z-2041-07"), (T(Zeile(b, "Zeichnung"), "lautBestellung"), T(Zeile(b, "Zeichnung"), "unserWert")));
        Assert.Equal("HP-77", T(Position(b), "zeichnungsnummer"));
        var neu = await Post(vertrieb, A + "/rechnen", new { partner = "100001", bestellart = "Telefonisch", besteller = "x", positionen = new object[] { new { art = "Artikel", artikel = "50000001", menge = 10, einheit = "STK" } } });
        Assert.DoesNotContain(T(b, "nummer")!, Position(neu).ToJsonString(), StringComparison.Ordinal);
    }

    // ---- Grenzen ----

    /// <summary>4,99 % sind bei 5 % frei; mit 3 % in OVA1 braucht derselbe, schon erfasste Auftrag eine zweite Person. Wer keine Preise sieht, sieht auch die Grenzen nicht.</summary>
    [DatenbankFact]
    public async Task Freigabegrenzen_stehen_in_der_Einstellung()
    {
        const string E = "/api/auftrag/einstellung";
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var a = await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4));
        var e = a.DeepClone();
        (Position(e)["vonHand"], Position(e)["preis"], Position(e)["preisgrund"]) = (true, 71.79m, "Vereinbart");
        a = await Put(vertrieb, Pfad(a), e);
        Assert.False(a["freigabepflichtig"]!.GetValue<bool>());
        var stand = await Get(admin, E);
        Assert.Equal((5m, 500m), (D(stand, "freigabeProzent"), D(stand, "freigabeFreiEuro")));
        Assert.DoesNotContain("freigabe", (await Get(av, E)).ToJsonString(), StringComparison.Ordinal);
        try
        {
            stand["freigabeProzent"] = 101;
            await Put(admin, E, stand, HttpStatusCode.BadRequest);
            stand["freigabeProzent"] = 3;
            stand = await Put(admin, E, stand);
            a = await Get(vertrieb, Pfad(a));
            Assert.Equal((true, "Freigabe"), (a["freigabepflichtig"]!.GetValue<bool>(), T(a, "wartetAuf")));
            await Bestaetigen(vertrieb, a, HttpStatusCode.BadRequest);
        }
        finally
        {
            stand = await Get(admin, E);
            stand["freigabeProzent"] = 5;
            await Put(admin, E, stand);
        }
    }
}
