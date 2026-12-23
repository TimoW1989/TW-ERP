using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Baugruppen;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Baugruppen gegen PostgreSQL: Stand der Teile fest, Abweichung nur gemeldet, Freigabe erst mit freigegebenen Teilen, Kreise auch bei gleichzeitigem Sichern,
/// Löschschutz, Feldrechte; dazu Vorlagen der Kostenbausteine.
/// </summary>
public sealed class BaugruppenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string K = "/api/kalkulation";

    private static readonly string[] Kostenfelder = ["teilschema", "herstellkosten", "herstellkostenJeStueck", "materialkosten", "fertigungskosten", "fremdkosten", "maschinensatzEuro", "preisEuro", "saetze"];

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Get(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.GetAsync(U(pfad)), erwartet);

    private static async Task<JsonNode> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PostAsJsonAsync(U(pfad), inhalt), erwartet);

    private static async Task<JsonNode> Put(HttpClient c, JsonNode k, object auftrag, HttpStatusCode erwartet = HttpStatusCode.OK) =>
        await Lies(await c.PutAsJsonAsync(U($"{K}/{k["id"]}"), new { version = Version(k), auftrag }), erwartet);

    private static int Version(JsonNode k) => k["version"]!.GetValue<int>();

    private static int Nummer(JsonNode k) => k["nummer"]!.GetValue<int>();

    private static decimal D(JsonNode n, string feld) => n[feld]!.GetValue<decimal>();

    private static async Task<Teilbezug> Artikel(HttpClient c, string zeichnung) =>
        new((await Post(c, "/api/material/vorartikel", new { kunde = "Demokunde 10009", zeichnungsnummer = zeichnung, index = "A", bezeichnung = "Teil " + zeichnung, vorlage = "fraesteil", werkstoff = "PE1000" }, HttpStatusCode.Created))["artikel"]!.ToString(), "A");

    // 100 €/h; Vorgabesätze 8 % MGK.
    private static Kalkulationsauftrag Rippe(decimal mek = 1.5m, Teilbezug? teil = null) => new("Rippe", 1, mek, null, [new("0010", "Fräsen", 12m, 1.5m, 60m, 40m)], [], [], Teil: teil ?? new(OhneArtikel: true));

    private static Kalkulationsauftrag Baugruppe(string name, IReadOnlyList<Unterteil> teile, Teilbezug? teil = null) =>
        new(name, 10, 0m, null, [new("0010", "Schweißen", 0m, 6m, 30m, 50m)], [], [], Teil: teil ?? new(OhneArtikel: true), Unterteile: teile);

    private static Unterteil V(JsonNode k, int menge = 1, int version = 1) => new(Nummer(k), version, menge);

    private static JsonNode Abgleich(JsonNode k) => k["unterteilabgleich"]![0]!;

    private static string Hinweise(JsonNode k) => string.Join(" ", Abgleich(k)["hinweise"]!.AsArray().Select(h => h!.ToString()));

    [DatenbankFact]
    public async Task Stand_bleibt_fest_bis_zur_Uebernahme_und_Freigabe_braucht_freigegebene_Teile()
    {
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        var rippe = await Post(c, K, Rippe(teil: await Artikel(c, "BG-1")), HttpStatusCode.Created);
        var bg = await Post(c, K, Baugruppe("Halter", [V(rippe, 2)], await Artikel(c, "BG-2")), HttpStatusCode.Created);

        // 20 Rippen: 30 € + 8 % = 32,40; Rüsten 20; Laufen 50 → 102,40. Schweißen 10 × 8 = 80.
        Assert.Equal((102.4m, 182.4m), (D(bg["ergebnis"]!["unterteile"]![0]!, "herstellkosten"), D(bg["ergebnis"]!, "herstellkosten")));
        Assert.Contains("Arbeitsstand", Hinweise(bg), StringComparison.Ordinal);
        Assert.Contains("1 Rippe (in Arbeit)", bg["fassung"]!["freigabehindernisse"]!["unterteile"]!.ToString(), StringComparison.Ordinal);

        // Das Teil ändert sich: Die Baugruppe behält Preis und Kopie, auch nach erneutem Sichern, und meldet es.
        rippe = await Put(c, rippe, Rippe(2m, new(rippe["auftrag"]!["teil"]!["artikel"]!.ToString(), "A")));
        Assert.Equal(Nummer(bg), rippe["verwendetIn"]![0]!["nummer"]!.GetValue<int>());
        bg = await Get(c, $"{K}/{bg["id"]}");
        Assert.True(Abgleich(bg)["geaendert"]!.GetValue<bool>());
        Assert.Equal(182.4m, D(bg["ergebnis"]!, "herstellkosten"));
        bg = await Put(c, bg, bg["auftrag"]!);
        Assert.Equal(182.4m, D(bg["ergebnis"]!, "herstellkosten"));

        // Freigeben geht erst mit freigegebenem Teil und übernommenem Stand.
        rippe = await Post(c, $"{K}/{rippe["id"]}/freigeben", new { version = Version(rippe) });
        Assert.Contains("geändert", (await Post(c, $"{K}/{bg["id"]}/freigeben", new { version = Version(bg) }, HttpStatusCode.BadRequest))["errors"]!["unterteile"]![0]!.ToString(), StringComparison.Ordinal);

        // Auf Knopfdruck: neuer Stand vom Server; 20 × 2 = 40 + 8 % = 43,20 + 70 = 113,20.
        var stand = await Get(c, $"{K}/unterteile/{Nummer(rippe)}/1");
        stand["menge"] = 2;
        var auftrag = bg["auftrag"]!.DeepClone();
        auftrag["unterteile"] = new JsonArray(stand);
        bg = await Put(c, bg, auftrag);
        Assert.Equal(193.2m, D(bg["ergebnis"]!, "herstellkosten"));
        Assert.Equal((false, 0), (Abgleich(bg)["geaendert"]!.GetValue<bool>(), Abgleich(bg)["hinweise"]!.AsArray().Count));
        bg = await Post(c, $"{K}/{bg["id"]}/freigeben", new { version = Version(bg) });
        Assert.Equal("Freigegeben", bg["auftrag"]!["unterteile"]![0]!["status"]!.ToString());

        // Neue Version des Teils: Die freigegebene Baugruppe bleibt, ihre neue Version „mit heutigen Werten“ nimmt den neuen Stand.
        var zwei = await Post(c, $"{K}/{rippe["id"]}/neue-version", new { version = Version(rippe), grund = "teurer" }, HttpStatusCode.Created);
        zwei = await Put(c, zwei, Rippe(3m, new(rippe["auftrag"]!["teil"]!["artikel"]!.ToString(), "A")));
        await Post(c, $"{K}/{zwei["id"]}/freigeben", new { version = Version(zwei) });
        bg = await Get(c, $"{K}/{bg["id"]}");
        Assert.Equal((193.2m, 2), (D(bg["ergebnis"]!, "herstellkosten"), Abgleich(bg)["neueVersion"]!.GetValue<int>()));
        var neu = await Post(c, $"{K}/{bg["id"]}/neue-version", new { version = Version(bg), grund = "neuer Preis", heute = true }, HttpStatusCode.Created);
        // 60 + 8 % = 64,80 + 70 + 80.
        Assert.Equal((214.8m, 2), (D(neu["ergebnis"]!, "herstellkosten"), neu["auftrag"]!["unterteile"]![0]!["versionsnummer"]!.GetValue<int>()));
        // Eine abgelöste Version lässt sich nicht neu einhängen.
        await Get(c, $"{K}/unterteile/{Nummer(rippe)}/1", HttpStatusCode.Conflict);
    }

    [DatenbankFact]
    public async Task Teile_mit_freigeben_gibt_alle_Ebenen_zusammen_frei_oder_nichts()
    {
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        // Gestell → Rahmen → Rippe, und Rippe noch einmal direkt im Gestell; dazu ein Blech ohne Artikel.
        var rippe = await Post(c, K, Rippe(teil: await Artikel(c, "TF-1")), HttpStatusCode.Created);
        var blech = await Post(c, K, Rippe(), HttpStatusCode.Created);
        var rahmen = await Post(c, K, Baugruppe("Rahmen", [V(rippe, 2)], await Artikel(c, "TF-2")), HttpStatusCode.Created);
        var gestellteil = await Artikel(c, "TF-3");
        var gestell = await Post(c, K, Baugruppe("Gestell", [V(rahmen), V(rippe), V(blech)], gestellteil), HttpStatusCode.Created);
        async Task<List<string>> Status(params JsonNode[] alle)
        {
            List<string> s = [];
            foreach (var k in alle)
            {
                s.Add((await Get(c, $"{K}/{k["id"]}"))["fassung"]!["status"]!.ToString());
            }
            return s;
        }
        static object Teile(JsonNode v) => v["teile"]!.AsArray().Select(t => new { nummer = Nummer(t!), versionsnummer = t!["versionsnummer"]!.GetValue<int>(), version = Version(t) }).ToList();

        // Vorschau: Rippe einmal und vor dem Rahmen; am Blech steht, was fehlt. Freigeben ändert dann gar nichts.
        var v = await Get(c, $"{K}/{gestell["id"]}/freigabevorschau");
        Assert.Equal([Nummer(rippe), Nummer(rahmen), Nummer(blech)], v["teile"]!.AsArray().Select(t => Nummer(t!)));
        Assert.Empty(v["hindernisse"]!.AsObject());
        Assert.Equal([0, 0, 1], v["teile"]!.AsArray().Select(t => t!["hindernisse"]!.AsObject().Count));
        var nein = await Post(c, $"{K}/{gestell["id"]}/freigeben", new { version = Version(gestell), teile = Teile(v) }, HttpStatusCode.BadRequest);
        Assert.Contains($"{Nummer(blech)}/1 Rippe: Der Artikel fehlt", nein["errors"]!["unterteile"]![0]!.ToString(), StringComparison.Ordinal);
        Assert.All(await Status(rippe, rahmen, blech, gestell), s => Assert.Equal("InArbeit", s));

        // Ohne das Blech; nach der Vorschau ändert jemand die Rippe: 409, wieder ändert sich nichts.
        gestell = await Put(c, gestell, Baugruppe("Gestell", [V(rahmen), V(rippe)], gestellteil));
        v = await Get(c, $"{K}/{gestell["id"]}/freigabevorschau");
        rippe = await Put(c, rippe, rippe["auftrag"]!);
        await Post(c, $"{K}/{gestell["id"]}/freigeben", new { version = Version(gestell), teile = Teile(v) }, HttpStatusCode.Conflict);
        Assert.All(await Status(rippe, rahmen, gestell), s => Assert.Equal("InArbeit", s));

        // Ohne Liste bleibt es bei der einzelnen Freigabe mit ihrem Hindernis; der Vertrieb darf weder sehen noch freigeben.
        await Post(c, $"{K}/{gestell["id"]}/freigeben", new { version = Version(gestell) }, HttpStatusCode.BadRequest);
        using (var vertrieb = db.Factory.Als(Systemrollen.Vertrieb))
        {
            await Get(vertrieb, $"{K}/{gestell["id"]}/freigabevorschau", HttpStatusCode.Forbidden);
        }

        v = await Get(c, $"{K}/{gestell["id"]}/freigabevorschau");
        gestell = await Post(c, $"{K}/{gestell["id"]}/freigeben", new { version = Version(gestell), teile = Teile(v) });
        Assert.All(await Status(rippe, rahmen, gestell), s => Assert.Equal("Freigegeben", s));
        Assert.All(gestell["auftrag"]!["unterteile"]!.AsArray(), u => Assert.Equal("Freigegeben", u!["status"]!.ToString()));
        Assert.All(gestell["unterteilabgleich"]!.AsArray(), a => Assert.False(a!["geaendert"]!.GetValue<bool>()));
        Assert.Equal(3, await db.ZaehleAsync($"select count(*) from {{p}}kalkulation.ausgang where art = 'kalkulation.kalkulation.freigegeben' and (daten->>'nummer')::int in ({Nummer(rippe)}, {Nummer(rahmen)}, {Nummer(gestell)})"));
    }

    [DatenbankFact]
    public async Task Auswahl_nennt_die_getippte_Nummer_zuerst()
    {
        // Tab übernimmt den ersten Treffer. Neuere Kalkulationen mit derselben Ziffernfolge in der Bezeichnung dürfen ihn nicht verdrängen, auch nicht 60 davon.
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        var gesucht = await Post(c, K, Rippe(), HttpStatusCode.Created);
        var nummer = Nummer(gesucht);
        for (var i = 0; i < 60; i++)
        {
            await Post(c, K, Rippe() with { Bezeichnung = $"Blech {nummer} x {i}" }, HttpStatusCode.Created);
        }
        foreach (var suche in new[] { $"{nummer}", $"{nummer}/1" })
        {
            Assert.Equal(nummer, Nummer((await Get(c, $"{K}/unterteile?suche={Uri.EscapeDataString(suche)}"))[0]!));
        }
    }

    [DatenbankFact]
    public async Task Geaendertes_Teil_verhindert_die_gemeinsame_Freigabe()
    {
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        var teil = await Artikel(c, "TF-4");
        var rippe = await Post(c, K, Rippe(teil: teil), HttpStatusCode.Created);
        var bg = await Post(c, K, Baugruppe("Halter", [V(rippe)], await Artikel(c, "TF-5")), HttpStatusCode.Created);
        rippe = await Put(c, rippe, Rippe(5m, teil));
        var v = await Get(c, $"{K}/{bg["id"]}/freigabevorschau");
        Assert.Contains("geändert", v["hindernisse"]!["unterteile"]!.ToString(), StringComparison.Ordinal);
        await Post(c, $"{K}/{bg["id"]}/freigeben", new { version = Version(bg), teile = new[] { new { nummer = Nummer(rippe), versionsnummer = 1, version = Version(rippe) } } }, HttpStatusCode.BadRequest);
        Assert.Equal("InArbeit", (await Get(c, $"{K}/{rippe["id"]}"))["fassung"]!["status"]!.ToString());
    }

    [DatenbankFact]
    public async Task Eine_veraltete_Kopie_des_Browsers_wird_nicht_gesichert()
    {
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        var rippe = await Post(c, K, Rippe(), HttpStatusCode.Created);
        var stand = await Get(c, $"{K}/unterteile/{Nummer(rippe)}/1");
        await Put(c, rippe, Rippe(9m));
        var auftrag = System.Text.Json.JsonSerializer.SerializeToNode(Baugruppe("Halter", []), System.Text.Json.JsonSerializerOptions.Web)!;
        auftrag["unterteile"] = new JsonArray(stand);
        Assert.Contains("inzwischen geändert", (await Post(c, K, auftrag, HttpStatusCode.Conflict))["detail"]!.ToString(), StringComparison.Ordinal);
        await Post(c, K, Baugruppe("Halter", [new(999_999, 1)]), HttpStatusCode.BadRequest);
    }

    [DatenbankFact]
    public async Task Kreise_und_verbaute_Teile_loeschen_sind_gesperrt()
    {
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        var a = await Post(c, K, Baugruppe("A", []), HttpStatusCode.Created);
        var b = await Post(c, K, Baugruppe("B", []), HttpStatusCode.Created);
        var d = await Post(c, K, Baugruppe("D", []), HttpStatusCode.Created);
        // A enthält B von damals, danach B enthält D: In der Kopie von A steht D nicht, der Kreis D → A → B → D fällt trotzdem auf.
        a = await Put(c, a, Baugruppe("A", [V(b)]));
        b = await Put(c, b, Baugruppe("B", [V(d)]));
        Assert.Contains("Kreis", (await Put(c, d, Baugruppe("D", [V(a)]), HttpStatusCode.BadRequest))["detail"]!.ToString(), StringComparison.Ordinal);
        Assert.Contains("Kreis", (await Put(c, d, Baugruppe("D", [V(d)]), HttpStatusCode.BadRequest))["detail"]!.ToString(), StringComparison.Ordinal);

        // In der Auswahl für D fehlen D und alles darüber.
        var nummern = (await Get(c, $"{K}/unterteile?baugruppe={Nummer(d)}")).AsArray().Select(x => Nummer(x!)).ToHashSet();
        Assert.DoesNotContain(Nummer(a), nummern);
        Assert.DoesNotContain(Nummer(b), nummern);
        Assert.DoesNotContain(Nummer(d), nummern);
        Assert.Contains(Nummer(a), (await Get(c, $"{K}/unterteile?suche=A&baugruppe=999999")).AsArray().Select(x => Nummer(x!)));

        var gesperrt = await Lies(await c.DeleteAsync(U($"{K}/{d["id"]}")), HttpStatusCode.Conflict);
        Assert.Contains($"Baugruppe {Nummer(b)}/1", gesperrt["detail"]!.ToString(), StringComparison.Ordinal);
        await Put(c, b, Baugruppe("B", []));
        (await c.DeleteAsync(U($"{K}/{d["id"]}"))).EnsureSuccessStatusCode();
    }

    [DatenbankFact]
    public async Task Gleichzeitiges_Sichern_schliesst_keinen_Kreis_und_haengt_kein_geloeschtes_Teil_ein()
    {
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        for (var i = 0; i < 5; i++)
        {
            var a = await Post(c, K, Baugruppe("A", []), HttpStatusCode.Created);
            var b = await Post(c, K, Baugruppe("B", []), HttpStatusCode.Created);
            var antworten = await Task.WhenAll(
                c.PutAsJsonAsync(U($"{K}/{a["id"]}"), new { version = 1, auftrag = Baugruppe("A", [V(b)]) }),
                c.PutAsJsonAsync(U($"{K}/{b["id"]}"), new { version = 1, auftrag = Baugruppe("B", [V(a)]) }));
            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.BadRequest], antworten.Select(x => x.StatusCode).Order());

            var teil = await Post(c, K, Rippe(), HttpStatusCode.Created);
            var ziel = await Post(c, K, Baugruppe("Z", []), HttpStatusCode.Created);
            var einhaengen = c.PutAsJsonAsync(U($"{K}/{ziel["id"]}"), new { version = 1, auftrag = Baugruppe("Z", [V(teil)]) });
            var loeschen = c.DeleteAsync(U($"{K}/{teil["id"]}"));
            await Task.WhenAll(einhaengen, loeschen);
            Assert.NotEqual((await einhaengen).IsSuccessStatusCode, (await loeschen).IsSuccessStatusCode);
        }
    }

    [DatenbankFact]
    public async Task Ohne_Kostenrecht_fehlen_die_Kosten_der_Teile_und_Schreiben_ist_zu()
    {
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        var rippe = await Post(c, K, Rippe(), HttpStatusCode.Created);
        var bg = await Post(c, K, Baugruppe("Halter", [V(rippe, 2)]), HttpStatusCode.Created);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        foreach (var pfad in new[] { $"{K}/{bg["id"]}", $"{K}/unterteile", $"{K}/unterteile/{Nummer(rippe)}/1" })
        {
            var text = (await Get(vertrieb, pfad)).ToJsonString();
            Assert.Contains("Rippe", text, StringComparison.Ordinal);
            Assert.All(Kostenfelder, f => Assert.DoesNotContain($"\"{f}\"", text, StringComparison.Ordinal));
        }
        await Put(vertrieb, bg, Baugruppe("Halter", []), HttpStatusCode.Forbidden);
        // Das Protokoll nennt das Unterteil, nicht seinen Inhalt.
        bg = await Put(c, bg, Baugruppe("Halter", [V(rippe, 3)]));
        var protokoll = (await Get(vertrieb, $"{K}/{bg["id"]}/aenderungen")).ToJsonString();
        Assert.Contains("Unterteil", protokoll, StringComparison.Ordinal);
        Assert.DoesNotContain("maschinensatz", protokoll, StringComparison.OrdinalIgnoreCase);
    }

    [DatenbankFact]
    public async Task Kostenbaustein_bleibt_am_Arbeitsgang_und_seine_Vorlagen_stoeren_die_Bibliothek_nicht()
    {
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        var werte = new Dictionary<string, decimal?> { ["oberflaecheM2"] = 0.12m, ["preisEuro"] = 6.5m, ["taktMin"] = 4m };
        var auftrag = Rippe() with { Arbeitsgaenge = [new("0010", "Pulvern", 0m, 4m, 60m, 40m, VerbrauchJeStueckEuro: 0.156m, Baustein: new("pulverbeschichtung", werte))] };
        var k = await Post(c, K, auftrag, HttpStatusCode.Created);
        Assert.Equal(6.5m, D((await Get(c, $"{K}/{k["id"]}"))["auftrag"]!["arbeitsgaenge"]![0]!["baustein"]!["werte"]!, "preisEuro"));
        await Post(c, K, auftrag with { Arbeitsgaenge = [auftrag.Arbeitsgaenge[0] with { Baustein = new("kleben", werte) }] }, HttpStatusCode.BadRequest);

        var vorlage = await Post(c, $"{K}/kostenbausteine/vorlagen", new { name = "RAL 7016 Test", eingabe = new { typ = "pulverbeschichtung", werte } }, HttpStatusCode.Created);
        await Post(c, $"{K}/kostenbausteine/vorlagen", new { name = "RAL 7016 Test", eingabe = new { typ = "pulverbeschichtung", werte } }, HttpStatusCode.BadRequest);
        var gelesen = (await Get(c, $"{K}/kostenbausteine/vorlagen")).AsArray().Single(v => v!["name"]!.ToString() == "RAL 7016 Test")!;
        Assert.Equal(["preisEuro", "taktMin"], gelesen["eingabe"]!["werte"]!.AsObject().Select(w => w.Key).Order());
        Assert.DoesNotContain("RAL 7016 Test", (await Get(c, $"{K}/detail/vorlagen")).ToJsonString(), StringComparison.Ordinal);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        await Post(av, $"{K}/kostenbausteine/vorlagen", new { name = "x", eingabe = new { typ = "pulverbeschichtung", werte } }, HttpStatusCode.Forbidden);
        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        Assert.DoesNotContain("preisEuro", (await Get(lesen, $"{K}/kostenbausteine/vorlagen")).ToJsonString(), StringComparison.Ordinal);
        (await c.DeleteAsync(U($"{K}/detail/vorlagen/{vorlage["id"]}"))).EnsureSuccessStatusCode();
    }

    [DatenbankFact]
    public async Task Die_Demobaugruppe_rechnet_wie_von_Hand()
    {
        using var c = db.Client("900");
        var zeile = (await Get(c, $"{K}?suche=Halter%20geschwei%C3%9Ft")).AsObject()["zeilen"]!.AsArray().Single()!;
        var k = await Get(c, $"{K}/{zeile["id"]}");
        // Grundplatte 20: 112 + 8 % = 120,96; Laser (15 + 24) min × 145 €/h = 94,25; Entgraten (5 + 20) min × 58 €/h = 24,1667.
        // Rippe 40: 34 + 8 % = 36,72; Laser (15 + 18) min = 79,75; Entgraten (5 + 20) min = 24,1667.
        Assert.Equal([239.3767m, 140.6367m], k["ergebnis"]!["unterteile"]!.AsArray().Select(u => Math.Round(D(u!, "herstellkosten"), 4)));
        // Muttern 7,20 + 8 % = 7,776; Schweißen (20 + 120) min × 72 €/h = 168 + 7 Verbrauch; Verzinken 82 kg × 0,95 = 77,90 < 85 → 110 + 10 % = 121.
        Assert.Equal(683.7893m, Math.Round(D(k["ergebnis"]!, "herstellkosten"), 4));
    }
}
