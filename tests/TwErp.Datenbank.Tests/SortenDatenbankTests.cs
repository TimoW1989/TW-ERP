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

/// <summary>Sortenstamm, Bezeichnungsvorschlag, Dublettenhinweis und Freigabe in einem Schritt (Paket N3) gegen PostgreSQL. Eigene Fixture.</summary>
public sealed class SortenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string A = "/api/material/artikel";
    private const string W = "/api/material/werkstoffe";
    private const string VorSortenstamm = "20261222024223_ArtikelartenVorartikel";

    private static readonly string[] NurIndexrechtFehlt = ["material.artikel.freigeben", "material.artikel.aendern", "material.artikel.sehen", "material.werkstoff.sehen", "material.vorartikel.anlegen"];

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
        return await Json(antwort);
    }

    private static async Task<Dictionary<string, string>> Fehler(Task<HttpResponseMessage> anfrage) =>
        (await Senden(anfrage, HttpStatusCode.BadRequest)).GetProperty("errors").EnumerateObject().ToDictionary(f => f.Name, f => f.Value[0].GetString()!);

    private static async Task<JsonElement> Eines(HttpClient client, string pfad) => (await Senden(client.GetAsync(U(pfad)))).Zeilen().Single();

    private static Dictionary<string, JsonElement> Sorten(JsonElement werkstoff) => werkstoff.GetProperty("sorten").EnumerateArray().ToDictionary(s => T(s, "bezeichnung")!);

    private static JsonObject Platte(string sorte, string farbe, decimal dicke = 25m) => new()
    {
        ["vorlage"] = "pressplatte",
        ["werkstoff"] = "PE1000",
        ["sorte"] = sorte,
        ["farbe"] = farbe,
        ["mass1"] = dicke,
        ["laenge"] = 2000m,
        ["breite"] = 1000m,
        ["basiseinheit"] = "KG",
        ["lagereinheit"] = "STK",
    };

    /// <summary>Mandant 100 ohne Demodaten, Stand vor dem Sortenstamm: Sorten als Freitext in verschiedenen Schreibweisen.</summary>
    private const string Altdaten = """
        insert into "{q}material".werkstoff (id, mandant_nummer, nummer, bezeichnung, kurzname, art, dichte_gcm3, gesperrt, erstellt_am, geaendert_am, version)
        values ('00000000-0000-0000-0000-000000000001', '100', 'PE1000', 'PE-UHMW', 'PE 1000', 'Kunststoff', 0.93, false, now(), now(), 1),
               ('00000000-0000-0000-0000-000000000002', '100', 'C45', 'C45', null, 'Stahl', 7.85, false, now(), now(), 1),
               ('00000000-0000-0000-0000-000000000003', '100', 'PP', 'PP', null, 'Kunststoff', 0.91, false, now(), now(), 1);
        insert into "{q}material".artikel (id, mandant_nummer, nummer, bezeichnung, art, vorlage, status, werkstoff_id, form, mass1, laenge, breite, sorte, farbe, oberflaeche, rezyklat,
            chargenpflichtig, zeichnungsteil, basiseinheit, lagereinheit, gesperrt, erstellt_am, geaendert_am, version)
        select gen_random_uuid(), '100', nummer, 'Alt ' || nummer, 'Eigenhalbzeug', 'pressplatte', 'Freigegeben', ('00000000-0000-0000-0000-00000000000' || w)::uuid, 'Platte', 20, 2000, 1000, sorte, farbe, 'Gehobelt', rezyklat,
            true, false, 'KG', 'KG', false, now(), now(), 3
        from (values ('A1', 1, 'REIN', 'natur', 'Neuware'), ('A2', 1, 'REIN', 'weiß', 'Neuware'), ('A3', 1, 'rein', 'natur', 'Neuware'),
                     ('A4', 1, 'RC Schwarz', 'schwarz', 'Rezyklat'), ('A5', 1, 'Schwarz Neu', 'schwarz', 'Neuware'), ('A6', 1, 'Reinweiß', null, 'Rezyklat'),
                     ('A7', 1, null, 'natur', 'Neuware'), ('A8', 1, '-', null, 'Neuware'), ('A9', 1, 'GRÜN', 'grün', 'Rezyklat'), ('B9', 1, 'grün', 'grün', 'Rezyklat'),
                     ('M1', 2, 'gezogen', null, 'Neuware')) x (nummer, w, sorte, farbe, rezyklat);
        """;

    /// <summary>Ein Kunststoff mit einem Artikel im Mandanten 101 je Fall der Namensregel.</summary>
    private const string Namensfall = """
        with w as (insert into "{q}material".werkstoff (id, mandant_nummer, nummer, bezeichnung, art, dichte_gcm3, gesperrt, erstellt_am, geaendert_am, version)
          values (gen_random_uuid(), '101', '{nr}', '{nr}', 'Kunststoff', 1, false, now(), now(), 1) returning id)
        insert into "{q}material".artikel (id, mandant_nummer, nummer, bezeichnung, art, vorlage, status, werkstoff_id, form, sorte, rezyklat, chargenpflichtig, zeichnungsteil, basiseinheit, lagereinheit,
            gesperrt, erstellt_am, geaendert_am, version)
        select gen_random_uuid(), '101', '{nr}', '{nr}', 'Rohstoff', 'granulat', 'Freigegeben', id, 'Granulat', '{sorte}', 'Neuware', true, false, 'KG', 'KG', false, now(), now(), 1 from w;
        """;

    [DatenbankFact]
    public async Task Leerer_Mandant_REIN_ist_Neuware_bis_der_Stamm_etwas_anderes_sagt()
    {
        await db.MandantAnlegenAsync("953");
        using var client = db.Client("953");
        Assert.Empty((await Senden(client.GetAsync(U(W)))).EnumerateArray());
        static object Kunststoff(string nummer, params object[] sorten) => new { nummer, bezeichnung = nummer, kurzname = nummer, art = "Kunststoff", dichteGcm3 = 0.9m, sorten };
        static JsonObject Granulat(string werkstoff, string sorte) => new() { ["vorlage"] = "granulat", ["werkstoff"] = werkstoff, ["sorte"] = sorte, ["farbe"] = "natur", ["basiseinheit"] = "KG" };

        // Werkstoff ohne Sorten: die allererste Eingabe ist schon richtig eingeordnet.
        var w = await Senden(client.PostAsJsonAsync(U(W), Kunststoff("PP")), HttpStatusCode.Created);
        var vorschau = await Senden(client.PostAsJsonAsync(U($"{A}/vorschau"), Granulat("PP", "REIN")));
        Assert.Equal(("Neuware", false), (T(vorschau, "rezyklat"), vorschau.GetProperty("sorteBekannt").GetBoolean()));
        var rein = await Senden(client.PostAsJsonAsync(U(A), Granulat("PP", "REIN")), HttpStatusCode.Created);
        Assert.Equal(("10000001", "Neuware", "Granulat PP natur REIN"), (T(rein, "nummer"), T(rein, "rezyklat"), T(rein, "bezeichnung")));
        Assert.Equal("Rezyklat", T(await Senden(client.PostAsJsonAsync(U(A), Granulat("PP", "Grün")), HttpStatusCode.Created), "rezyklat"));

        // Sorte nachtragen: ohne Kennzeichen gilt der Name, ein Widerspruch zum Artikel wird abgelehnt.
        var e = JsonNode.Parse(w.GetRawText())!.AsObject();
        e["sorten"] = new JsonArray(new JsonObject { ["bezeichnung"] = "REIN", ["neuware"] = false });
        Assert.Contains("10000001", (await Fehler(client.PutAsJsonAsync(U($"{W}/{T(w, "id")}"), e)))["sorten[0].neuware"], StringComparison.Ordinal);
        e["sorten"] = new JsonArray(new JsonObject { ["bezeichnung"] = "REIN" }, new JsonObject { ["bezeichnung"] = "Grün" });
        var sorten = Sorten(await Senden(client.PutAsJsonAsync(U($"{W}/{T(w, "id")}"), e)));
        Assert.Equal((true, false), (sorten["REIN"].GetProperty("neuware").GetBoolean(), sorten["Grün"].GetProperty("neuware").GetBoolean()));

        // Steht die Sorte im Stamm, gilt deren Kennzeichen, auch gegen den Namen.
        await Senden(client.PostAsJsonAsync(U(W), Kunststoff("PA", new { bezeichnung = "REIN", neuware = false }, new { bezeichnung = "Schwarz", neuware = true })), HttpStatusCode.Created);
        Assert.Equal("Rezyklat", T(await Senden(client.PostAsJsonAsync(U(A), Granulat("PA", "REIN")), HttpStatusCode.Created), "rezyklat"));
        Assert.Equal("Neuware", T(await Senden(client.PostAsJsonAsync(U(A), Granulat("PA", "Schwarz")), HttpStatusCode.Created), "rezyklat"));
    }

    [DatenbankFact]
    public async Task Migration_baut_den_Stamm_aus_Freitext_und_laesst_die_Artikel_unberuehrt()
    {
        var q = db.Praefix + "so_";
        string P(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        const string Pruefsumme = """select coalesce(sum(hashtext(nummer || coalesce(sorte, '~') || coalesce(farbe, '~') || rezyklat || bezeichnung || version::text)::bigint), 0) from "{q}material".artikel where mandant_nummer = '100'""";
        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q }))
        {
            host.CreateClient().Dispose();
            await using var scope = host.Services.CreateAsyncScope();
            var kontext = (DbContext)scope.ServiceProvider.GetRequiredService(typeof(MaterialModule).Assembly.GetType("TwErp.Material.Persistenz.MaterialDbContext")!);
            var wanderer = kontext.GetService<IMigrator>();
            await wanderer.MigrateAsync(VorSortenstamm);
            await db.AusfuehrenAsync(P("""insert into "{q}kern".mandant (nummer, name, ist_demo, gesperrt) values ('100', 'Altbestand (Test)', false, false);"""));
            await db.AusfuehrenAsync(P(Altdaten));
            var faelle = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "sortenfaelle.json"))).RootElement.EnumerateArray().ToList();
            foreach (var (fall, i) in faelle.Select((f, i) => (f, i)))
            {
                await db.AusfuehrenAsync(P(Namensfall).Replace("{nr}", $"N{i}", StringComparison.Ordinal).Replace("{sorte}", T(fall, "sorte"), StringComparison.Ordinal));
            }
            var vorher = await db.ZaehleAsync(P(Pruefsumme));

            // Zweimal hin, einmal zurück: derselbe Stamm, die Artikel bleiben Zeile für Zeile gleich.
            for (var lauf = 1; lauf <= 2; lauf++)
            {
                await wanderer.MigrateAsync();
                await wanderer.MigrateAsync();
                Assert.Equal(vorher, await db.ZaehleAsync(P(Pruefsumme)));
                // Dieselbe Namensregel wie Server und Browser.
                foreach (var (fall, i) in faelle.Select((f, i) => (f, i)))
                {
                    var neuware = await db.ZaehleAsync(P($"""select count(*) from "{q}material".sorte s join "{q}material".werkstoff w on w.id = s.werkstoff_id where w.mandant_nummer = '101' and w.nummer = 'N{i}' and s.neuware"""));
                    Assert.True(fall.GetProperty("neuware").GetBoolean() == (neuware == 1), T(fall, "sorte"));
                }
                Assert.Equal(5, await db.ZaehleAsync(P("""select count(*) from "{q}material".sorte s join "{q}material".werkstoff w on w.id = s.werkstoff_id where w.mandant_nummer = '100'""")));
                if (lauf == 1)
                {
                    await wanderer.MigrateAsync(VorSortenstamm);
                    Assert.Equal(vorher, await db.ZaehleAsync(P(Pruefsumme)));
                }
            }
        }
        // Neustart: Demodaten ergänzen nur den Demomandanten.
        await using var neu = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var client = neu.Als(Systemrollen.Administrator, "100");
        var pe = await Eines(client, $"{W}?nummer=PE1000");
        var sorten = Sorten(pe);
        Assert.Equal(["grün", "rc schwarz", "rein", "reinweiß", "schwarz neu"], sorten.Keys.Select(s => s.ToLowerInvariant()).Order(StringComparer.Ordinal));
        Assert.Equal(["REIN"], sorten.Where(s => s.Value.GetProperty("neuware").GetBoolean()).Select(s => s.Key));
        Assert.Equal((3, "natur|weiß"), (sorten["REIN"].GetProperty("anzahlArtikel").GetInt32(), string.Join('|', sorten["REIN"].GetProperty("farben").EnumerateArray().Select(f => f.GetString()))));
        Assert.Empty(Sorten(await Eines(client, $"{W}?nummer=C45")));
        Assert.Empty(Sorten(await Eines(client, $"{W}?nummer=PP")));

        // Bestand bleibt änderbar, auch „Schwarz Neu“ als Neuware ohne Kennzeichen; ein neuer Artikel derselben Sorte ist Rezyklat.
        foreach (var nummer in new[] { "A3", "A5", "A7", "A8", "M1" })
        {
            var alt = await Eines(client, $"{A}?nummer={nummer}");
            var eingabe = JsonNode.Parse(alt.GetRawText())!.AsObject();
            (eingabe["bezeichnung"], eingabe["einheiten"]) = ("geändert", new JsonArray());
            var danach = await Senden(client.PutAsJsonAsync(U($"{A}/{T(alt, "id")}"), eingabe));
            Assert.Equal((T(alt, "sorte"), T(alt, "rezyklat")), (T(danach, "sorte"), T(danach, "rezyklat")));
            // Auch ohne mitgeschicktes Kennzeichen wird nichts umgedeutet.
            (eingabe["rezyklat"], eingabe["version"]) = (null, danach.GetProperty("version").GetInt32());
            Assert.Equal(T(alt, "rezyklat"), T(await Senden(client.PutAsJsonAsync(U($"{A}/{T(alt, "id")}"), eingabe)), "rezyklat"));
        }
        Assert.Equal("Rezyklat", T(await Senden(client.PostAsJsonAsync(U(A), Platte("Schwarz Neu", "schwarz")), HttpStatusCode.Created), "rezyklat"));
        // Danach widerspricht die Kennzeichnung „Neuware“ dem neuen Artikel.
        var mitKennzeichen = JsonNode.Parse(pe.GetRawText())!.AsObject();
        mitKennzeichen["sorten"]!.AsArray().Single(s => s!["bezeichnung"]!.GetValue<string>() == "Schwarz Neu")!["neuware"] = true;
        Assert.Contains("eine eigene Sorte anlegen", Assert.Single(await Fehler(client.PutAsJsonAsync(U($"{W}/{T(pe, "id")}"), mitKennzeichen))).Value, StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Demo_nur_REIN_ist_Neuware_Pflege_mit_Recht_und_Protokoll()
    {
        using var client = db.Client();
        var pe = await Eines(client, $"{W}?nummer=PE500");
        Assert.Equal(["Confetti-Bunt", "Grün", "Schwarz", "Schwarz-Bunt"], Sorten(pe).Where(s => !s.Value.GetProperty("neuware").GetBoolean()).Select(s => s.Key).Order(StringComparer.Ordinal));
        var e = JsonNode.Parse(pe.GetRawText())!.AsObject();
        e["sorten"]!.AsArray().Add(new JsonObject { ["bezeichnung"] = "Blau", ["neuware"] = true, ["farben"] = new JsonArray("blau", "Blau", "RAL 5015") });

        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        Assert.Equal(HttpStatusCode.Forbidden, (await lesen.PutAsJsonAsync(U($"{W}/{T(pe, "id")}"), e)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await vertrieb.PutAsJsonAsync(U($"{W}/{T(pe, "id")}"), e)).StatusCode);

        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var neu = await Senden(av.PutAsJsonAsync(U($"{W}/{T(pe, "id")}"), e));
        Assert.Equal(["blau", "RAL 5015"], Sorten(neu)["Blau"].GetProperty("farben").EnumerateArray().Select(f => f.GetString()));
        Assert.Contains("Sorte Blau", (await Senden(av.GetAsync(U($"{W}/{T(pe, "id")}/aenderungen")))).GetRawText(), StringComparison.Ordinal);

        // Ohne „sorten“ bleibt der Stamm, verwendete Sorten lassen sich nicht löschen, eine veraltete Version ist ein Konflikt.
        var ohne = JsonNode.Parse(neu.GetRawText())!.AsObject();
        ohne.Remove("sorten");
        neu = await Senden(av.PutAsJsonAsync(U($"{W}/{T(pe, "id")}"), ohne));
        Assert.Equal(6, Sorten(neu).Count);
        Assert.Equal(HttpStatusCode.Conflict, (await av.PutAsJsonAsync(U($"{W}/{T(pe, "id")}"), ohne)).StatusCode);
        var leer = JsonNode.Parse(neu.GetRawText())!.AsObject();
        leer["sorten"] = new JsonArray();
        Assert.Contains("sperren statt löschen", (await Fehler(av.PutAsJsonAsync(U($"{W}/{T(pe, "id")}"), leer)))["sorten"], StringComparison.Ordinal);
        var zurueck = JsonNode.Parse(neu.GetRawText())!.AsObject();
        zurueck["sorten"] = new JsonArray([.. zurueck["sorten"]!.AsArray().Where(s => s!["bezeichnung"]!.GetValue<string>() != "Blau").Select(s => s!.DeepClone())]);
        Assert.Equal(5, Sorten(await Senden(av.PutAsJsonAsync(U($"{W}/{T(pe, "id")}"), zurueck))).Count);
    }

    [DatenbankFact]
    public async Task Einordnung_und_Bezeichnung_entstehen_beim_Anlegen_aus_dem_Stamm()
    {
        using var client = db.Client();
        var vorschau = await Senden(client.PostAsJsonAsync(U($"{A}/vorschau"), Platte("rein", "natur", 27m)));
        Assert.Equal(("Platte PE 1000 natur REIN 27 mm, 2000 × 1000", "Neuware", true, true),
            (T(vorschau, "bezeichnungsvorschlag"), T(vorschau, "rezyklat"), vorschau.GetProperty("sorteBekannt").GetBoolean(), vorschau.GetProperty("chargenpflichtig").GetBoolean()));
        Assert.Empty(vorschau.GetProperty("fehler").EnumerateObject());
        Assert.Empty(vorschau.GetProperty("dubletten").EnumerateArray());

        // Ohne Bezeichnung gilt der Vorschlag, die Schreibweise der Sorte kommt aus dem Stamm.
        var neu = await Senden(client.PostAsJsonAsync(U(A), Platte("rein", "natur", 27m)), HttpStatusCode.Created);
        Assert.Equal(("Platte PE 1000 natur REIN 27 mm, 2000 × 1000", "REIN", "Neuware"), (T(neu, "bezeichnung"), T(neu, "sorte"), T(neu, "rezyklat")));
        var eigene = Platte("Grün", "grün", 27m);
        eigene["bezeichnung"] = "Meine Platte";
        Assert.Equal(("Meine Platte", "Rezyklat"), (await Senden(client.PostAsJsonAsync(U(A), eigene), HttpStatusCode.Created)) is var g ? (T(g, "bezeichnung"), T(g, "rezyklat")) : default);

        // Dasselbe noch einmal: Hinweis mit Nummer, gesichert wird nur mit Grund.
        var dublette = (await Senden(client.PostAsJsonAsync(U($"{A}/vorschau"), Platte("REIN", "Natur", 27m)))).GetProperty("dubletten").EnumerateArray().Single();
        Assert.Equal((T(neu, "nummer"), "gleicher Werkstoff, gleiche Sorte, Farbe, Oberfläche und Maße"), (T(dublette, "nummer"), T(dublette, "grund")));
        Assert.Contains(T(neu, "nummer")!, (await Fehler(client.PostAsJsonAsync(U(A), Platte("REIN", "natur", 27m))))["dublettengrund"], StringComparison.Ordinal);
        var begruendet = Platte("REIN", "natur", 27m);
        begruendet["dublettengrund"] = "Kundeneigentum";
        await Senden(client.PostAsJsonAsync(U(A), begruendet), HttpStatusCode.Created);
        var pressblank = Platte("REIN", "natur", 27m);
        pressblank["oberflaeche"] = "Pressblank";
        Assert.Empty((await Senden(client.PostAsJsonAsync(U($"{A}/vorschau"), pressblank))).GetProperty("dubletten").EnumerateArray());

        // Unbekannte Sorte: Rezyklat, bis sie jemand kennzeichnet; Neuware lässt sich nicht behaupten.
        var unbekannt = Platte("Weiß Spezial", "weiß");
        vorschau = await Senden(client.PostAsJsonAsync(U($"{A}/vorschau"), unbekannt));
        Assert.Equal(("Rezyklat", false), (T(vorschau, "rezyklat"), vorschau.GetProperty("sorteBekannt").GetBoolean()));
        unbekannt["rezyklat"] = "Neuware";
        Assert.Contains("steht nicht im Sortenstamm", (await Fehler(client.PostAsJsonAsync(U(A), unbekannt)))["rezyklat"], StringComparison.Ordinal);
        var mahlgut = new JsonObject { ["vorlage"] = "mahlgut", ["werkstoff"] = "PE1000", ["sorte"] = "REIN", ["farbe"] = "natur", ["basiseinheit"] = "KG" };
        Assert.Contains("nie Neuware", (await Fehler(client.PostAsJsonAsync(U(A), mahlgut)))["sorte"], StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Neue_Felder_nur_wo_das_Konzept_sie_vorsieht_und_Dubletten_ohne_Masse()
    {
        using var client = db.Client();
        var zuschnitt = new JsonObject { ["vorlage"] = "zuschnitt", ["ausgangsartikel"] = "30000003", ["laenge"] = 410m, ["breite"] = 210m, ["dickentoleranzMm"] = 0.3m, ["kantenausfuehrung"] = "Gefast" };
        var z = await Senden(client.PostAsJsonAsync(U(A), zuschnitt), HttpStatusCode.Created);
        Assert.Equal(("Zuschnitt PE 1000 schwarz (Regenerat) 410 × 210 × 20", "Gefast", 0.3m), (T(z, "bezeichnung"), T(z, "kantenausfuehrung"), z.GetProperty("dickentoleranzMm").GetDecimal()));
        zuschnitt["dickentoleranzMm"] = 20m;
        Assert.Contains("dickentoleranzMm", (await Fehler(client.PostAsJsonAsync(U(A), zuschnitt))).Keys);
        var platte = Platte("REIN", "natur", 31m);
        (platte["kantenausfuehrung"], platte["herstellerTeilenummer"]) = ("Gefast", "X");
        Assert.Equal(["herstellerTeilenummer", "kantenausfuehrung"], (await Fehler(client.PostAsJsonAsync(U(A), platte))).Keys.Order(StringComparer.Ordinal));

        var karton = new JsonObject { ["vorlage"] = "verpackung", ["bezeichnung"] = "Faltkarton 600 × 400", ["basiseinheit"] = "STK", ["herstellerTeilenummer"] = "FK-600/4" };
        var k = await Senden(client.PostAsJsonAsync(U(A), karton), HttpStatusCode.Created);
        Assert.Equal(T(k, "nummer"), T((await Senden(client.GetAsync(U($"{A}?suche=FK-600")))).Zeilen().Single(), "nummer"));
        (karton["bezeichnung"], karton["herstellerTeilenummer"]) = ("Karton", "fk-600 / 4");
        Assert.Equal("gleiche Hersteller-Teilenummer", T((await Senden(client.PostAsJsonAsync(U($"{A}/vorschau"), karton))).GetProperty("dubletten").EnumerateArray().Single(), "grund"));
        var teil = new JsonObject { ["vorlage"] = "drehteil", ["werkstoff"] = "C45", ["zeichnungsnummer"] = "z 2041.12", ["kunde"] = "Anderer Kunde", ["basiseinheit"] = "STK" };
        Assert.Equal("50000002", T((await Senden(client.PostAsJsonAsync(U($"{A}/vorschau"), teil))).GetProperty("dubletten").EnumerateArray().Single(), "nummer"));
    }

    [DatenbankFact]
    public async Task Vorartikel_und_Index_in_einem_Schritt_freigeben_nur_mit_beiden_Rechten()
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var neu = await Senden(av.PostAsJsonAsync(U("/api/material/vorartikel"),
            new { kunde = "Demokunde N3", zeichnungsnummer = "N3-1", index = "A", bezeichnung = "Bolzen", vorlage = "drehteil", werkstoff = "C45" }), HttpStatusCode.Created);
        var a = await Eines(av, $"{A}?nummer={T(neu, "artikel")}");
        var pfad = U($"{A}/{T(a, "id")}/freigeben");
        using var ohneIndexrecht = db.Factory.MitBerechtigungen(NurIndexrechtFehlt);
        ohneIndexrecht.DefaultRequestHeaders.Add(TestAnmeldung.MandantKopf, "900");
        Assert.Equal("material.index.freigeben", T(await Senden(ohneIndexrecht.PostAsJsonAsync(pfad, new { version = 1, indexFreigeben = true }), HttpStatusCode.Forbidden), "berechtigung"));

        // Es fehlt noch das Stückgewicht: nichts wird gesichert, auch nicht die Indexfreigabe.
        Assert.Equal(["stueckgewichtKg"], (await Fehler(av.PostAsJsonAsync(pfad, new { version = 1, indexFreigeben = true }))).Keys);
        Assert.Equal("InArbeit", T((await Eines(av, $"{A}?nummer={T(neu, "artikel")}")).GetProperty("indizes")[0], "status"));

        var eingabe = JsonNode.Parse(a.GetRawText())!.AsObject();
        eingabe["stueckgewichtKg"] = 0.4m;
        await Senden(av.PutAsJsonAsync(U($"{A}/{T(a, "id")}"), eingabe));
        Assert.Contains("index", (await Fehler(av.PostAsJsonAsync(pfad, new { version = 2 }))).Keys);
        var frei = await Senden(av.PostAsJsonAsync(pfad, new { version = 2, indexFreigeben = true }));
        Assert.Equal(("Freigegeben", "A", "Freigegeben"), (T(frei, "status"), T(frei, "zeichnungsindex"), T(frei.GetProperty("indizes")[0], "status")));
        Assert.Equal(2, await db.ZaehleAsync($"""select count(*) from "{db.Praefix}material".ausgang where art in ('material.artikelindex.freigegeben', 'material.artikel.freigegeben') and daten::text like '%{T(frei, "nummer")}%'"""));
    }
}
