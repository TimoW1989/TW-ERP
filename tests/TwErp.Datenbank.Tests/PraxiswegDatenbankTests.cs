using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Material;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Paket R2 (Fehler aus dem Praxisweg) gegen PostgreSQL: Abweichungen melden statt verwerfen, Sperrgrund, „Index offen“, Löschschutz,
/// Berichtigen durch den Erfasser, Werkstoff wie auf der Zeichnung, Migration mit Altdaten. Eigene Fixture.
/// </summary>
public sealed class PraxiswegDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string A = "/api/material/artikel";
    private const string V = "/api/material/vorartikel";
    private const string Vorher = "20261222041354_Sortenstamm";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static string? T(JsonElement e, string feld) => e.GetProperty(feld).ValueKind == JsonValueKind.Null ? null : e.GetProperty(feld).ToString();

    private static async Task<JsonElement> Senden(Task<HttpResponseMessage> anfrage, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        using var antwort = await anfrage;
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.StatusCode}: {await antwort.Content.ReadAsStringAsync()}");
        return antwort.StatusCode == HttpStatusCode.NoContent ? default : await Json(antwort);
    }

    private static async Task<Dictionary<string, string>> Fehler(Task<HttpResponseMessage> anfrage) =>
        (await Senden(anfrage, HttpStatusCode.BadRequest)).GetProperty("errors").EnumerateObject().ToDictionary(f => f.Name, f => f.Value[0].GetString()!);

    private static async Task<JsonElement> Artikel(HttpClient client, string nummer) => (await Senden(client.GetAsync(U($"{A}?nummer={nummer}")))).EnumerateArray().Single();

    private static Task<JsonElement> Erfassen(HttpClient client, string zeichnungsnummer, string index = "A", string vorlage = "drehteil", string? werkstoff = null, string? sachnummer = null,
        HttpStatusCode erwartet = HttpStatusCode.Created) =>
        Senden(client.PostAsJsonAsync(U(V), new { kunde = "Praxis GmbH", zeichnungsnummer, index, bezeichnung = "Buchse", vorlage, werkstoff, kundenSachnummer = sachnummer }), erwartet);

    private static Task<HttpResponseMessage> Berichtigen(HttpClient client, JsonElement teil, object felder)
    {
        var e = JsonSerializer.SerializeToNode(felder)!.AsObject();
        e["version"] ??= teil.GetProperty("version").GetInt32();
        return client.PutAsJsonAsync(U($"{V}/{T(teil, "id")}"), e);
    }

    private static JsonObject Eingabe(JsonElement artikel, params (string Feld, JsonNode? Wert)[] werte)
    {
        var e = JsonNode.Parse(artikel.GetRawText())!.AsObject();
        e["einheiten"] = new JsonArray();
        foreach (var (feld, wert) in werte)
        {
            e[feld] = wert;
        }
        return e;
    }

    private static List<(string? Feld, string? Vorhanden, string? Neu, bool Uebernehmbar)> Abweichungen(JsonElement antwort) =>
        [.. antwort.GetProperty("abweichungen").EnumerateArray().Select(x => (T(x, "feld"), T(x, "vorhanden"), T(x, "neu"), x.GetProperty("uebernehmbar").GetBoolean()))];

    private static List<string?> Vorschlaege(JsonElement antwort) => [.. antwort.GetProperty("werkstoffvorschlaege").EnumerateArray().Select(x => T(x, "nummer"))];

    /// <summary>Vorartikel vollständig machen und mit seinem Index freigeben.</summary>
    private static async Task<JsonElement> Freigeben(HttpClient av, string nummer)
    {
        var a = await Artikel(av, nummer);
        a = await Senden(av.PutAsJsonAsync(U($"{A}/{T(a, "id")}"), Eingabe(a, ("werkstoff", T(a, "werkstoff") ?? "C45"), ("stueckgewichtKg", 1m))));
        return await Senden(av.PostAsJsonAsync(U($"{A}/{T(a, "id")}/freigeben"), new { version = a.GetProperty("version").GetInt32(), indexFreigeben = true }));
    }

    [DatenbankFact]
    public async Task Bekannte_Zeichnung_meldet_Abweichungen_und_aendert_nichts_ohne_Zutun()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var neu = await Erfassen(vertrieb, "ABW-1", werkstoff: "C45", sachnummer: "4711");
        Assert.Empty(Abweichungen(neu));
        var nr = T(neu, "artikel")!;
        var vorher = await Artikel(av, nr);

        // Gleiche Angaben in anderer Schreibweise und leere Angaben sind keine Abweichung.
        Assert.Empty(Abweichungen(await Erfassen(vertrieb, "abw 1", werkstoff: "1.0503", sachnummer: "4711", erwartet: HttpStatusCode.OK)));
        Assert.Empty(Abweichungen(await Erfassen(vertrieb, "abw 1", werkstoff: "C45 (1.0503)", erwartet: HttpStatusCode.OK)));
        Assert.Empty(Abweichungen(await Erfassen(vertrieb, "abw 1", erwartet: HttpStatusCode.OK)));

        var anders = await Erfassen(vertrieb, "ABW-1", vorlage: "fraesteil", werkstoff: "42CrMo4+QT", sachnummer: "4712", erwartet: HttpStatusCode.OK);
        Assert.Equal([("werkstoff", "C45 (1.0503)", "42CrMo4+QT", true), ("vorlage", "Drehteil", "Frästeil", true), ("kundenSachnummer", "4711", "4712", true)], Abweichungen(anders));
        Assert.True(anders.GetProperty("berichtigbar").GetBoolean());
        var danach = await Artikel(av, nr);
        Assert.Equal(vorher.GetRawText(), danach.GetRawText());
        // Eine Baugruppe hat einen anderen Nummernkreis: gemeldet, aber nicht übernehmbar.
        Assert.Contains(("vorlage", "Drehteil", "Schweißbaugruppe", false), Abweichungen(await Erfassen(vertrieb, "ABW-1", vorlage: "schweissbaugruppe", erwartet: HttpStatusCode.OK)));

        // Bewusst übernommen: genau das eine Feld, mit Protokoll; der Rest bleibt gemeldet.
        var eins = await Senden(Berichtigen(vertrieb, anders, new { vorlage = "fraesteil" }));
        Assert.Equal(("Berichtigt", 2), (T(eins, "befund"), eins.GetProperty("version").GetInt32()));
        var mitText = await Senden(Berichtigen(vertrieb, eins, new { werkstoff = "42CrMo4+QT" }));
        Assert.Equal(["1.7225"], Vorschlaege(mitText));
        var stand = await Artikel(av, nr);
        Assert.Equal(("fraesteil", null, "42CrMo4+QT", "4711"), (T(stand, "vorlage"), T(stand, "werkstoff"), T(stand, "werkstoffText"), T(stand, "kundenSachnummer")));
        var protokoll = (await Senden(av.GetAsync(U($"{A}/{T(stand, "id")}/aenderungen")))).GetRawText();
        Assert.Contains("\"WerkstoffText\"", protokoll, StringComparison.Ordinal);
        Assert.Contains("\"Vorlage\"", protokoll, StringComparison.Ordinal);

        // Freigegeben: gemeldet, nicht mehr übernehmbar.
        await Freigeben(av, nr);
        var frei = await Erfassen(vertrieb, "ABW-1", werkstoff: "S235JR", erwartet: HttpStatusCode.OK);
        Assert.False(frei.GetProperty("berichtigbar").GetBoolean());
        Assert.Contains(("vorlage", "Frästeil", "Drehteil", false), Abweichungen(frei));
        Assert.Equal(HttpStatusCode.Conflict, (await Berichtigen(vertrieb, frei, new { bezeichnung = "Neu" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Berichtigen(av, frei, new { bezeichnung = "Neu" })).StatusCode);
    }

    [DatenbankFact]
    public async Task Zustand_auf_der_Zeichnung_ist_eine_Abweichung_und_laesst_die_Zuordnung_stehen()
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        await Erfassen(av, "ZUST-1", werkstoff: "42CrMo4");
        var qt = await Erfassen(av, "ZUST-1", werkstoff: "42CrMo4+QT", erwartet: HttpStatusCode.OK);
        Assert.Equal([("werkstoff", "42CrMo4 (1.7225)", "42CrMo4+QT", true)], Abweichungen(qt));
        Assert.Empty(Vorschlaege(await Senden(Berichtigen(av, qt, new { werkstoff = "42CrMo4+QT" }))));
        var a = await Artikel(av, T(qt, "artikel")!);
        Assert.Equal(("1.7225", "42CrMo4+QT"), (T(a, "werkstoff"), T(a, "werkstoffText")));
        Assert.Empty(Abweichungen(await Erfassen(av, "ZUST-1", werkstoff: "42 CrMo 4 QT", erwartet: HttpStatusCode.OK)));
        Assert.Equal([("werkstoff", "42CrMo4 (1.7225), QT", "42CrMo4", true)], Abweichungen(await Erfassen(av, "ZUST-1", werkstoff: "42CrMo4", erwartet: HttpStatusCode.OK)));
    }

    [DatenbankFact]
    public async Task Werkstofftext_blockiert_nie_und_schlaegt_vor()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        (string Text, string? Werkstoff, string[] Vorschlag)[] faelle =
        [
            ("C45 (1.0503)", null, ["1.0503"]), ("42CrMo4+QT", null, ["1.7225"]), ("EN AW-6082 T6", null, ["EN AW-6082"]), ("PE 1000 natur", null, ["PE1000"]),
            ("Hastelloy C-276", null, []), ("C45", "1.0503", []),
        ];
        foreach (var (fall, i) in faelle.Select((f, i) => (f, i)))
        {
            var r = await Erfassen(vertrieb, $"WT-{i}", werkstoff: fall.Text);
            Assert.Equal(fall.Vorschlag, Vorschlaege(r));
            var a = await Artikel(av, T(r, "artikel")!);
            Assert.Equal((fall.Werkstoff, fall.Text), (T(a, "werkstoff"), T(a, "werkstoffText")));
            var fehlend = (await Senden(av.GetAsync(U($"{A}/{T(a, "id")}/freigabe")))).GetProperty("fehlend");
            Assert.Equal(fall.Werkstoff is null, fehlend.TryGetProperty("werkstoff", out var meldung));
            Assert.True(fall.Werkstoff is not null || meldung.GetString()!.Contains($"„{fall.Text}“", StringComparison.Ordinal));
        }
        var liste = await Senden(av.GetAsync(U($"{V}?suche=WT-0")));
        var zeile = liste.GetProperty("zeilen").EnumerateArray().Single();
        Assert.Equal((null, "C45 (1.0503)"), (T(zeile, "werkstoff"), T(zeile, "werkstoffText")));
        Assert.Contains("Werkstoff", zeile.GetProperty("fehlend").EnumerateArray().Select(x => x.GetString()));

        // Vorschlag bestätigt: zugeordnet, der Text der Zeichnung bleibt. Aus dem Stamm gewählt: kein eigener Text.
        await Senden(Berichtigen(vertrieb, zeile, new { werkstoffNummer = "1.0503" }));
        var zugeordnet = await Artikel(av, T(zeile, "nummer")!);
        Assert.Equal(("1.0503", "C45 (1.0503)"), (T(zugeordnet, "werkstoff"), T(zugeordnet, "werkstoffText")));
        Assert.Null(T(await Artikel(av, T(await Erfassen(vertrieb, "WT-N", werkstoff: "1.0503"), "artikel")!), "werkstoffText"));
        Assert.Contains("werkstoff", (await Fehler(vertrieb.PostAsJsonAsync(U(V), new { kunde = "P", zeichnungsnummer = "WT-L", index = "A", bezeichnung = "B", vorlage = "drehteil", werkstoff = new string('x', 101) }))).Keys);

        // Gesperrter Werkstoff: erfasst, nicht zugeordnet, mit Hinweis.
        var w = (await Senden(av.GetAsync(U("/api/material/werkstoffe?nummer=1.4404")))).EnumerateArray().Single();
        var sperre = JsonNode.Parse(w.GetRawText())!.AsObject();
        sperre["gesperrt"] = true;
        await Senden(av.PutAsJsonAsync(U($"/api/material/werkstoffe/{T(w, "id")}"), sperre));
        var gesperrt = await Erfassen(vertrieb, "WT-G", werkstoff: "1.4404");
        Assert.Contains("gesperrt", gesperrt.GetProperty("hinweise")[0].GetString(), StringComparison.Ordinal);
        Assert.Equal((null, "1.4404"), (T(await Artikel(av, T(gesperrt, "artikel")!), "werkstoff"), T(await Artikel(av, T(gesperrt, "artikel")!), "werkstoffText")));
        Assert.Equal(["1.7225"], (await Senden(vertrieb.GetAsync(U("/api/material/werkstoffe/vorschlaege?text=42CrMo4%2BQT")))).EnumerateArray().Select(x => T(x, "nummer")));
    }

    [DatenbankFact]
    public async Task Sperren_verlangt_einen_Grund_und_die_erneute_Anfrage_nennt_ihn()
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        var nr = T(await Erfassen(vertrieb, "SPERR-1"), "artikel")!;
        var a = await Artikel(av, nr);
        var pfad = U($"{A}/{T(a, "id")}");
        Assert.Equal("Der Sperrgrund fehlt.", (await Fehler(av.PutAsJsonAsync(pfad, Eingabe(a, ("gesperrt", true)))))["sperrgrund"]);
        a = await Senden(av.PutAsJsonAsync(pfad, Eingabe(a, ("gesperrt", true), ("sperrgrund", " Zeichnung ist fehlerhaft "))));
        Assert.Equal("Zeichnung ist fehlerhaft", T(a, "sperrgrund"));
        // Ändern ohne den Grund mitzuschicken lässt ihn stehen.
        a = await Senden(av.PutAsJsonAsync(pfad, Eingabe(a, ("bezeichnung", "Buchse 2"), ("sperrgrund", null))));
        Assert.Equal((true, "Zeichnung ist fehlerhaft"), (a.GetProperty("gesperrt").GetBoolean(), T(a, "sperrgrund")));

        var r = await Erfassen(vertrieb, "SPERR-1", erwartet: HttpStatusCode.OK);
        Assert.Equal((true, "Zeichnung ist fehlerhaft", false), (r.GetProperty("gesperrt").GetBoolean(), T(r, "sperrgrund"), r.GetProperty("berichtigbar").GetBoolean()));
        Assert.Contains("Zeichnung ist fehlerhaft", (await Senden(Berichtigen(vertrieb, r, new { bezeichnung = "X" }), HttpStatusCode.Conflict)).GetProperty("detail").GetString(), StringComparison.Ordinal);

        // Archiviert und gesperrt: wieder Vorartikel, die Sperre bleibt und wird genannt.
        await Senden(av.PostAsJsonAsync(U($"{V}/archivieren"), new { artikel = new[] { new { id = T(a, "id"), version = a.GetProperty("version").GetInt32() } } }));
        r = await Erfassen(vertrieb, "SPERR-1", erwartet: HttpStatusCode.OK);
        Assert.Equal(("Reaktiviert", true, "Zeichnung ist fehlerhaft"), (T(r, "befund"), r.GetProperty("gesperrt").GetBoolean(), T(r, "sperrgrund")));

        a = await Senden(av.PutAsJsonAsync(pfad, Eingabe(await Artikel(av, nr), ("gesperrt", false))));
        Assert.Null(T(a, "sperrgrund"));
        var protokoll = await Senden(av.GetAsync(U($"{pfad}/aenderungen")));
        Assert.Equal(2, protokoll.EnumerateArray().Count(p => p.GetProperty("felder").EnumerateArray().Any(f => T(f, "feld") == "Sperrgrund")));
    }

    [DatenbankFact]
    public async Task Neuer_Index_am_freigegebenen_Artikel_steht_unter_Index_offen_bis_er_freigegeben_ist()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        async Task<(int Anzahl, JsonElement? Zeile)> Ansicht(string nummer)
        {
            var l = await Senden(av.GetAsync(U($"{V}?ansicht=IndexOffen")));
            Assert.Equal(l.GetProperty("indexOffen").GetInt32(), l.GetProperty("gesamt").GetInt32());
            var z = l.GetProperty("zeilen").EnumerateArray().Where(x => T(x, "nummer") == nummer).ToList();
            return (l.GetProperty("indexOffen").GetInt32(), z.Count == 0 ? null : z.Single());
        }
        var nr = T(await Erfassen(vertrieb, "IDX-1"), "artikel")!;
        // Am Vorartikel ist der Index Teil seiner Freigabe, keine eigene Aufgabe.
        Assert.Null((await Ansicht(nr)).Zeile);
        await Freigeben(av, nr);
        var vorher = (await Ansicht(nr)).Anzahl;
        Assert.Equal("IndexErgaenzt", T(await Erfassen(vertrieb, "IDX-1", "B", erwartet: HttpStatusCode.OK), "befund"));

        var (anzahl, zeile) = await Ansicht(nr);
        Assert.Equal(vorher + 1, anzahl);
        var z = Assert.NotNull(zeile);
        Assert.Equal(("B", "InArbeit", "A"), (T(z, "index"), T(z, "indexstatus"), T(z, "aktuellerIndex")));
        var pfad = U($"{A}/{T(z, "id")}/indizes/{T(z, "indexId")}/freigeben");
        var aktion = new { version = z.GetProperty("version").GetInt32() };
        Assert.Equal(HttpStatusCode.Forbidden, (await vertrieb.PostAsJsonAsync(pfad, aktion)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kalkulator.PostAsJsonAsync(pfad, aktion)).StatusCode);
        Assert.Equal("B", T(await Senden(av.PostAsJsonAsync(pfad, aktion)), "zeichnungsindex"));
        Assert.Equal(vorher, (await Ansicht(nr)).Anzahl);
        Assert.Null((await Ansicht(nr)).Zeile);
    }

    [DatenbankFact]
    public async Task Loeschen_nur_bei_einem_Irrtum_sonst_Klartext()
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        async Task<string> Loeschen(string nummer) =>
            (await Senden(av.DeleteAsync(U($"{A}/{T(await Artikel(av, nummer), "id")}")), HttpStatusCode.Conflict)).GetProperty("detail").GetString()!;

        var irrtum = T(await Erfassen(vertrieb, "DEL-1"), "artikel")!;
        Assert.Equal(HttpStatusCode.Forbidden, (await vertrieb.DeleteAsync(U($"{A}/{T(await Artikel(av, irrtum), "id")}"))).StatusCode);
        await Senden(av.DeleteAsync(U($"{A}/{T(await Artikel(av, irrtum), "id")}")), HttpStatusCode.NoContent);
        Assert.Equal("Angelegt", T(await Erfassen(vertrieb, "DEL-1"), "befund"));

        var wieder = T(await Erfassen(vertrieb, "DEL-1", erwartet: HttpStatusCode.OK), "artikel")!;
        Assert.Contains("schon wieder angefragt; sperren oder archivieren statt löschen", await Loeschen(wieder), StringComparison.Ordinal);

        var frei = T(await Erfassen(vertrieb, "DEL-2"), "artikel")!;
        await Freigeben(av, frei);
        Assert.Contains("nach einer Freigabe Nachweis", await Loeschen(frei), StringComparison.Ordinal);

        var alt = T(await Erfassen(vertrieb, "DEL-3"), "artikel")!;
        await db.AusfuehrenAsync($"update \"{{p}}material\".artikel set erstellt_am = erstellt_am - interval '25 hours', angefragt_am = angefragt_am - interval '25 hours' where nummer = '{alt}' and mandant_nummer = '900'");
        Assert.Contains("länger als 24 Stunden", await Loeschen(alt), StringComparison.Ordinal);
        Assert.Equal("Vorartikel", T(await Artikel(av, alt), "status"));
    }

    [DatenbankFact]
    public async Task Vertrieb_berichtigt_nur_selbst_erfasste_und_die_Dublettenpruefung_laeuft_erneut()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        var andere = T(await Erfassen(vertrieb, "BER-1"), "artikel")!;
        var teil = await Erfassen(vertrieb, "BER-2", werkstoff: "C45");
        Assert.Equal(HttpStatusCode.Forbidden, (await Berichtigen(lesen, teil, new { bezeichnung = "X" })).StatusCode);

        // Zeichnungsnummer in anderer Schreibweise der vorhandenen: Meldung am Feld mit der Artikelnummer.
        Assert.Contains(andere, (await Fehler(Berichtigen(vertrieb, teil, new { zeichnungsnummer = "ber 1" })))["zeichnungsnummer"], StringComparison.Ordinal);
        var leer = await Fehler(Berichtigen(vertrieb, teil, new { kunde = " ", zeichnungsnummer = "-", bezeichnung = "", vorlage = "schweissbaugruppe" }));
        Assert.Equal(["bezeichnung", "kunde", "vorlage", "zeichnungsnummer"], leer.Keys.Order());

        var r = await Senden(Berichtigen(vertrieb, teil, new { kunde = "Praxis AG", zeichnungsnummer = "BER-3", bezeichnung = "Buchse lang", vorlage = "fraesteil", werkstoff = "", kundenSachnummer = "0815" }));
        var a = await Artikel(av, T(r, "artikel")!);
        Assert.Equal(("Praxis AG", "BER-3", "Buchse lang", "fraesteil", null, "0815"), (T(a, "kunde"), T(a, "zeichnungsnummer"), T(a, "bezeichnung"), T(a, "vorlage"), T(a, "werkstoff"), T(a, "kundenSachnummer")));
        Assert.Equal(HttpStatusCode.Conflict, (await Berichtigen(vertrieb, teil, new { bezeichnung = "Veraltet" })).StatusCode);
        // Die neue Zeichnung ist sofort der Schlüssel, die alte wieder frei.
        Assert.Equal("Angelegt", T(await Erfassen(vertrieb, "BER-2"), "befund"));
        Assert.Contains("Buchse lang", (await Senden(av.GetAsync(U($"{A}/{T(a, "id")}/aenderungen")))).GetRawText(), StringComparison.Ordinal);

        // Von jemand anderem erfasst: der Vertrieb nicht, die Arbeitsvorbereitung schon.
        await db.AusfuehrenAsync($"update \"{{p}}material\".artikel set erfasst_von = gen_random_uuid() where nummer = '{T(r, "artikel")}' and mandant_nummer = '900'");
        var verboten = await Senden(Berichtigen(vertrieb, r, new { bezeichnung = "Fremd" }), HttpStatusCode.Forbidden);
        Assert.Contains("jemand anderes", verboten.GetProperty("detail").GetString(), StringComparison.Ordinal);
        bool Berichtigbar(JsonElement l) => l.GetProperty("zeilen").EnumerateArray().Single(z => T(z, "nummer") == T(r, "artikel")).GetProperty("berichtigbar").GetBoolean();
        Assert.False(Berichtigbar(await Senden(vertrieb.GetAsync(U($"{V}?suche=BER-3")))));
        Assert.True(Berichtigbar(await Senden(av.GetAsync(U($"{V}?suche=BER-3")))));
        await Senden(Berichtigen(av, r, new { bezeichnung = "Buchse kurz" }));
    }

    /// <summary>Mandant 100 (kein Demo) im Stand v2026.12.13: gesperrte Artikel ohne Grund, Vorartikel mit Protokoll.</summary>
    private const string Altdaten = """
        insert into "{q}kern".mandant (nummer, name, ist_demo, gesperrt) values ('100', 'Altbestand (Test)', false, false);
        insert into "{q}material".werkstoff (id, mandant_nummer, nummer, bezeichnung, art, dichte_gcm3, gesperrt, erstellt_am, geaendert_am, version)
        values ('00000000-0000-0000-0000-0000000000a1', '100', '1.0503', 'C45', 'Stahl', 7.85, false, now(), now(), 1);
        insert into "{q}material".artikel (id, mandant_nummer, nummer, bezeichnung, art, vorlage, status, werkstoff_id, form, kunde, kunde_schluessel, zeichnungsnummer, zeichnung_schluessel, rezyklat,
            chargenpflichtig, zeichnungsteil, basiseinheit, lagereinheit, gesperrt, erstellt_am, geaendert_am, version)
        select gen_random_uuid(), '100', nummer, 'Alt ' || nummer, 'Fertigteil', 'drehteil', status, '00000000-0000-0000-0000-0000000000a1', 'Teil', 'Kunde', 'KUNDE', 'Z' || nummer, 'Z' || nummer, 'Neuware',
            false, true, 'STK', 'STK', gesperrt, now() - interval '3 days', now(), 1
        from (values ('50000001', 'Vorartikel', false), ('50000002', 'Vorartikel', true), ('50000003', 'Freigegeben', true), ('50000004', 'Vorartikel', false)) x (nummer, status, gesperrt);
        insert into "{q}material".artikel_index (id, artikel_id, index, status, aenderungsgrund, erstellt_am)
        select gen_random_uuid(), id, 'A', 'InArbeit', 'Anfrage', erstellt_am from "{q}material".artikel where mandant_nummer = '100';
        insert into "{q}material".aenderung (id, zeit, mandant_nummer, benutzer_id, benutzer_name, objektart, objektschluessel, aktion, aenderungen)
        select gen_random_uuid(), now() - tage * interval '1 day', mandant, benutzer::uuid, 'x', 'Artikel', nummer, aktion, '[]'
        from (values ('100', '50000001', '{ich}', 'Angelegt', 3), ('100', '50000001', '{fremd}', 'Geändert', 1), ('900', '50000001', '{fremd}', 'Angelegt', 1),
                     ('100', '50000002', '{ich}', 'Angelegt', 3), ('100', '50000003', '{ich}', 'Angelegt', 3)) y (mandant, nummer, benutzer, aktion, tage);
        """;

    [DatenbankFact]
    public async Task Migration_laesst_alte_Sperren_gueltig_und_kennt_den_Erfasser()
    {
        var q = db.Praefix + "r2_";
        string P(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q }))
        {
            host.CreateClient().Dispose();
            await using var scope = host.Services.CreateAsyncScope();
            var kontext = (DbContext)scope.ServiceProvider.GetRequiredService(typeof(MaterialModule).Assembly.GetType("TwErp.Material.Persistenz.MaterialDbContext")!);
            var wanderer = kontext.GetService<IMigrator>();
            await wanderer.MigrateAsync(Vorher);
            await db.AusfuehrenAsync(P(Altdaten).Replace("{ich}", TestAnmeldung.BenutzerId.ToString(), StringComparison.Ordinal).Replace("{fremd}", Guid.NewGuid().ToString(), StringComparison.Ordinal));
            await wanderer.MigrateAsync();
            await wanderer.MigrateAsync(Vorher);
            await wanderer.MigrateAsync();
            Assert.Equal(4, await db.ZaehleAsync(P("""select count(*) from "{q}material".artikel where mandant_nummer = '100' and version = 1 and werkstoff_id is not null and werkstoff_text is null and sperrgrund is null""")));
            Assert.Equal(2, await db.ZaehleAsync(P("""select count(*) from "{q}material".artikel where mandant_nummer = '100' and erfasst_von is not null""")));
        }
        await using var neu = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var vertrieb = neu.Als(Systemrollen.Vertrieb, "100");
        using var av = neu.Als(Systemrollen.Arbeitsvorbereitung, "100");

        // Eigener Vorartikel aus der Zeit davor: berichtigbar; ohne Protokoll kennt niemand den Erfasser.
        await Senden(Berichtigen(vertrieb, await Artikel(av, "50000001"), new { bezeichnung = "Berichtigt" }));
        Assert.Equal(HttpStatusCode.Forbidden, (await Berichtigen(vertrieb, await Artikel(av, "50000004"), new { bezeichnung = "Berichtigt" })).StatusCode);

        // Alte Sperre ohne Grund: bleibt gesperrt und änderbar; nach dem Entsperren gilt die neue Regel.
        var gesperrt = await Artikel(av, "50000003");
        var pfad = U($"{A}/{T(gesperrt, "id")}");
        gesperrt = await Senden(av.PutAsJsonAsync(pfad, Eingabe(gesperrt, ("bezeichnung", "Neu benannt"))));
        Assert.Equal((true, null), (gesperrt.GetProperty("gesperrt").GetBoolean(), T(gesperrt, "sperrgrund")));
        var r = await Senden(vertrieb.PostAsJsonAsync(U(V), new { kunde = "kunde", zeichnungsnummer = "Z50000002", index = "A", bezeichnung = "Alt 50000002", vorlage = "drehteil" }));
        Assert.Equal((true, null), (r.GetProperty("gesperrt").GetBoolean(), T(r, "sperrgrund")));
        gesperrt = await Senden(av.PutAsJsonAsync(pfad, Eingabe(gesperrt, ("gesperrt", false))));
        Assert.Contains("sperrgrund", (await Fehler(av.PutAsJsonAsync(pfad, Eingabe(gesperrt, ("gesperrt", true))))).Keys);
        // Freigegebene Altartikel mit Index in Arbeit stehen gleich unter „Index offen“.
        var liste = await Senden(av.GetAsync(U($"{V}?ansicht=IndexOffen")));
        Assert.Equal(["50000003"], liste.GetProperty("zeilen").EnumerateArray().Select(z => T(z, "nummer")));
    }
}
