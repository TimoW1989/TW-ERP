using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Auftrag (Paket 1) gegen PostgreSQL: die drei Wege zum Auftrag, Preis zum Bestelleingang, Termine, Freigabe, Auftragsbestätigung mit abgelegtem PDF, Rechte, Sperren und Löschschutz.
/// Beträge von Hand mit den Demopreisen: PE 1000 REIN 20 mm 6,80 €/kg, Kunde 100001 6,50; dessen Mindestauftragswert 250,00 €.
/// </summary>
public sealed partial class AuftragDatenbankTests(DatenbankFixture db, ITestOutputHelper ausgabe) : IClassFixture<DatenbankFixture>
{
    private const string A = "/api/auftrag/auftraege";
    private const string K = "/api/kalkulation";
    private const string V = "/api/angebot/angebote";
    private const string P = "/api/partner";
    private const string M = "/api/material/artikel";
    private static readonly int[] Staffel = [10, 50, 200];

    /// <summary>Für die Suche nach Preisen, die fehlen müssen: „35.22“ steht sonst irgendwann als Sekunde in einem Zeitstempel (09:04:35.228).</summary>
    private static string OhneZeiten(JsonNode antwort) => Zeitstempel().Replace(antwort.ToJsonString(), "ZEIT");

    [System.Text.RegularExpressions.GeneratedRegex(@"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(\.\d+)?")]
    private static partial System.Text.RegularExpressions.Regex Zeitstempel();

    [Fact]
    public void Preissuche_uebergeht_nur_Zeitstempel()
    {
        var text = OhneZeiten(new JsonObject { ["am"] = "2027-01-02T09:04:35.228673+00:00", ["preis"] = 35.22m, ["text"] = "bisher 35.22 am 02.01.2027" });
        Assert.DoesNotContain("35.228", text, StringComparison.Ordinal);
        Assert.Contains("\"preis\":35.22", text, StringComparison.Ordinal);
        Assert.Contains("bisher 35.22 am", text, StringComparison.Ordinal);
    }

    private static readonly string[] Preisworte = ["preis", "wert", "netto", "35,22", "35.22", "zahlungsbedingung", "zuschlaege\"", "vonHand"];


    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Get(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.GetAsync(U(pfad)), erwartet);

    private static async Task<JsonNode> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PostAsJsonAsync(U(pfad), inhalt), erwartet);

    private static async Task<JsonNode> Put(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PutAsJsonAsync(U(pfad), inhalt), erwartet);

    private static string? T(JsonNode? n, string feld) => n?[feld]?.ToString().Replace('\u00a0', ' ');

    private static int I(JsonNode n, string feld) => n[feld]!.GetValue<int>();

    private static decimal D(JsonNode n, string feld) => n[feld]!.GetValue<decimal>();

    private static List<JsonNode> Liste(JsonNode n, string feld) => [.. n[feld]!.AsArray().Select(x => x!)];

    private static List<string> Offen(JsonNode a, string feld = "offen") => [.. Liste(a, feld).Select(o => T(o, "text")!)];

    private static JsonNode Position(JsonNode a, int nummer = 10) => Liste(a, "positionen").Single(p => I(p, "nummer") == nummer);

    private static string Pfad(JsonNode a) => $"{A}/{T(a, "nummer")}";

    private static DateOnly Heute => DateOnly.FromDateTime(DateTime.Now);

    private static string Tag(DateOnly tag) => tag.ToString("yyyy-MM-dd", null);

    private async Task<HttpClient> Angemeldet(string name, string passwort)
    {
        var client = db.Anonym();
        using var antwort = await client.PostAsJsonAsync(U("/api/system/anmeldung"), new { anmeldename = name, passwort });
        Assert.True(antwort.IsSuccessStatusCode, $"{name}: {antwort.StatusCode}");
        return client;
    }

    private Task<HttpClient> Vertrieb() => Angemeldet("demo.vertrieb", "Demo-Vertrieb-900!");

    private HttpClient Av() => db.Factory.Als(Systemrollen.Arbeitsvorbereitung);

    // ---- Aufbau ----

    /// <summary>
    /// Angebot über ein kalkuliertes Teil, beim Kunden und angenommen. Rechnung wie in <see cref="AngebotDatenbankTests"/>: je 10 Stück 66,77 / 35,22 / 29,31 € bei 10 / 50 / 200; Werkzeug 132,00 €.
    /// </summary>
    private async Task<string> Angenommen(string zeichnung, decimal menge, string bestellnummer, bool annehmen = true, int? lieferzeit = null, decimal? nachlass = null)
    {
        using var c = await Vertrieb();
        using var kalkulator = await Angemeldet("demo.kalkulator", "Demo-Kalkulator-900!");
        var mappe = (await Post(c, $"{K}/anfragen", new
        {
            kopf = new { kunde = "x", partner = "100001", kundenreferenz = $"AN-{zeichnung}", staffelmengen = Staffel, hauptmenge = 50 },
            zeilen = new[] { new { zeichnungsnummer = zeichnung, index = "A", bezeichnung = "Distanzbuchse", werkstoff = "C45", oberflaeche = "brüniert", gewicht = "0,150 kg" } },
        }, HttpStatusCode.Created))["anfrage"]!;
        var p = Liste(await Get(c, $"{K}/anfragen/{I(mappe, "nummer")}"), "positionen").Single();
        var k = await Post(kalkulator, $"{K}?anfrageposition={T(p, "id")}", new
        {
            bezeichnung = "Distanzbuchse",
            losgroesse = 50,
            materialeinzelkostenJeStueck = 1m,
            arbeitsgaenge = new[] { new { nummer = "0010", bezeichnung = "Drehen", ruestzeitMin = 30m, stueckzeitMin = 1m, maschinensatzEuro = 30m, lohnsatzEuro = 30m } },
            einmalkosten = new[] { new { art = "Werkzeug", bezeichnung = "Formdrehmeißel", betragEuro = 120m, verrechnung = "Separat" } },
            saetze = Array.Empty<object>(),
            preiseinheit = 1,
            teil = new { artikel = T(p, "artikel"), index = "A", kunde = T(mappe, "kunde") },
            staffelmengen = Staffel,
        }, HttpStatusCode.Created);
        await Post(kalkulator, $"{K}/{T(k, "id")}/freigeben", new { version = I(k, "version") });
        var a = await Post(c, V, new { anfrage = I(mappe, "nummer") }, HttpStatusCode.Created);
        var pfad = $"{V}/{T(a, "id")}";
        if (lieferzeit is not null)
        {
            Position(a)["lieferzeitAt"] = lieferzeit;
            a = await Put(c, pfad, a);
        }
        if (nachlass is not null)
        {
            foreach (var z in Liste(Position(a), "mengen"))
            {
                (z["preis"], z["nachlass"]) = (null, I(z, "menge") == 50 ? nachlass : null);
            }
            a = await Put(c, pfad, a);
        }
        a = await Post(c, pfad + "/ausgeben", new { version = I(a, "version") });
        a = await Post(c, pfad + "/versendet", new { version = I(a, "version"), weg = "EMail" });
        if (annehmen)
        {
            await Post(c, pfad + "/annahme", new { version = I(a, "version"), bestellnummer, bestelldatum = Tag(Heute), positionen = new[] { new { position = 10, menge } } });
        }
        return T(a, "nummer")!;
    }

    /// <summary>Werkstoff zuordnen, Index und Vorartikel freigeben: die Arbeit der Arbeitsvorbereitung am Artikel.</summary>
    private async Task ArtikelFreigeben(string nummer)
    {
        using var av = Av();
        var pfad = $"{M}/{T(Liste(await Get(av, $"{M}?nummer={nummer}"), "zeilen").Single(), "id")}";
        var e = await Get(av, pfad);
        (e["vorlage"], e["werkstoff"], e["stueckgewichtKg"], e["einheiten"]) = ("drehteil", "C45", 0.15m, new JsonArray());
        e = await Put(av, pfad, e);
        await Post(av, $"{pfad}/indizes/{T(Liste(e, "indizes")[0], "id")}/freigeben", new { version = I(e, "version") });
        await Post(av, $"{pfad}/freigeben", new { version = I(e, "version") + 1, index = "A" });
    }

    private static object Zuschnitt(decimal menge, int laenge = 1000, int breite = 625, string? bestellposition = null) => new
    {
        art = "Zuschnitt",
        werkstoff = "PE1000",
        sorte = "REIN",
        oberflaeche = "Gehobelt",
        rezyklat = "Neuware",
        laengeMm = laenge,
        breiteMm = breite,
        staerkeMm = 20,
        kante = "Saegerau",
        menge,
        einheit = "STK",
        bestellposition,
    };

    private static Task<JsonNode> Telefon(HttpClient c, HttpStatusCode erwartet, params object[] positionen) =>
        Post(c, A, new { partner = "100001", bestellart = "Telefonisch", besteller = "Erika Beispiel", positionen }, erwartet);

    private static async Task<JsonNode> Zusagen(HttpClient c, JsonNode a, string? grund = null, HttpStatusCode erwartet = HttpStatusCode.OK, Func<JsonNode, string?>? termin = null) =>
        await Post(c, Pfad(a) + "/termine", new
        {
            zusagen = Liste(a, "positionen").Where(p => p["einteilung"] is { } t && t["bestaetigterTermin"] is null).Select(p => new
            {
                position = I(p, "nummer"),
                version = I(p["einteilung"]!, "version"),
                termin = termin is null ? T(p["einteilung"], "vorschlag") : termin(p),
                grund,
            }),
        }, erwartet);

    private static Task<JsonNode> Bestaetigen(HttpClient c, JsonNode a, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(c, Pfad(a) + "/bestaetigen", new { version = I(a, "version"), entspricht = true }, erwartet);

    private static async Task<string> Pdftext(HttpClient c, string pfad)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(U(pfad)));
        return string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text)).Replace('\u00a0', ' ');
    }

    // ---- Weg A ----

    /// <summary>
    /// 100 Stück liegen zwischen 50 und 200: 35,22 je 10, 100 × 35,22 ÷ 10 = 352,20; Werkzeug 132,00: 484,20 €. Die Ware liegt über dem Mindestauftragswert von 250,00.
    /// </summary>
    [DatenbankFact]
    public async Task Auftrag_aus_dem_Angebot_mit_einem_Klick_bis_zur_Auftragsbestaetigung()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var angebot = await Angenommen("AU-1", 100, "4500-0815");
        Assert.Contains(((JsonArray)await Get(vertrieb, "/api/auftrag/angebote")), x => T(x, "nummer") == angebot);

        // Zwei Klicks gleichzeitig: ein Auftrag, der zweite erfährt die Nummer.
        var klicks = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => vertrieb.PostAsJsonAsync(U(A), new { angebot })));
        var a = await Lies(Assert.Single(klicks, r => r.StatusCode == HttpStatusCode.Created), HttpStatusCode.Created);
        foreach (var zweiter in klicks.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            Assert.Equal(T(a, "nummer"), T(await Lies(zweiter, HttpStatusCode.Conflict), "auftrag"));
        }
        Assert.Equal(T(a, "nummer"), T(await Get(vertrieb, $"/api/auftrag/angebote/{angebot}"), "auftrag"));
        Assert.DoesNotContain(((JsonArray)await Get(vertrieb, "/api/auftrag/angebote")), x => T(x, "nummer") == angebot);

        Assert.Matches("^3[0-9]{6}$", T(a, "nummer"));
        Assert.Equal(("Erfasst", "100001", "4500-0815", Tag(Heute), "Arbeitsvorbereitung"), (T(a, "status"), T(a, "partner"), T(a, "bestellnummer"), T(a, "bestelldatum"), T(a, "wartetAuf")));
        var teil = Position(a);
        Assert.Equal(("Fertigteil", 100m, 35.22m, 10, 352.20m, "Angebot"), (T(teil, "art"), D(teil, "menge"), D(teil, "preis"), I(teil, "preiseinheit"), D(teil, "wert"), T(teil, "preisquelle")));
        Assert.Equal(("Einmalkosten", 132.00m, 10), (T(Position(a, 20), "art"), D(Position(a, 20), "wert"), I(Position(a, 20), "zuPosition")));
        Assert.Equal((484.20m, 0, false), (D(a, "netto"), Liste(a, "zuschlaege").Count, a["freigabepflichtig"]!.GetValue<bool>()));

        // Solange es den Auftrag gibt, bleibt das Angebot angenommen.
        var q = await Get(vertrieb, $"{V}/nummer/{angebot}");
        Assert.Contains($"Auftrag {T(a, "nummer")}", T(await Post(vertrieb, $"{V}/{T(q, "id")}/oeffnen", new { version = I(q, "version"), grund = "Test" }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        // Vorartikel, Lieferzeit und Termin fehlen; Bestätigen nennt alles auf einmal.
        var haelt = await Bestaetigen(vertrieb, a, HttpStatusCode.BadRequest);
        Assert.Contains(Offen(haelt, "fehlend"), x => x.Contains("noch Vorartikel", StringComparison.Ordinal));
        Assert.Contains("Position 10: Termin zusagen.", Offen(haelt, "fehlend"));
        await ArtikelFreigeben(T(teil, "artikel")!);

        // Ohne Lieferzeit kein Vorschlag; mit 15 Arbeitstagen rechnet der Server ihn aus.
        Assert.Null(teil["einteilung"]!["vorschlag"]);
        var e = a.DeepClone();
        Position(e)["lieferzeitAt"] = 15;
        Position(e)["bestellposition"] = "00010";
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal(["Position 10: Termin zusagen."], Offen(a));

        // Die Arbeitsvorbereitung sieht den Auftrag ohne Preise und sagt den Vorschlag zu.
        var ohne = await Get(av, Pfad(a));
        Assert.All(Preisworte, w => Assert.DoesNotContain($"\"{w}", ohne.ToJsonString(), StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("35.22", OhneZeiten(ohne), StringComparison.Ordinal);
        var zugesagt = await Zusagen(av, ohne);
        var termin = DateOnly.Parse(T(Position(zugesagt)["einteilung"], "bestaetigterTermin")!, null);
        Assert.True(termin >= Heute.AddDays(21), "15 Arbeitstage sind mindestens drei Wochen");
        Assert.Equal("Vertrieb", T(zugesagt, "wartetAuf"));
        await Post(av, Pfad(a) + "/bestaetigen", new { version = I(a, "version") }, HttpStatusCode.Forbidden);

        // Die Zusage ändert den Stand des Auftrags nicht: Der Vertrieb bestätigt mit dem, den er gelesen hat.
        a = await Bestaetigen(vertrieb, a);
        Assert.Equal(("Bestaetigt", "Vertrieb"), (T(a, "status"), T(a, "wartetAuf")));
        var ab = Liste(a, "bestaetigungen").Single();
        Assert.True(ab["beleg"]!["demobeleg"]!.GetValue<bool>());
        var pdf = $"/api/dms/dokumente/{T(ab["beleg"], "dokument")}/versionen/1/inhalt";
        var text = await Pdftext(vertrieb, pdf);
        Assert.All([T(a, "nummer")!, "Auftragsbestätigung", "4500-0815", angebot, "Ihre Bestellposition 00010", "Distanzbuchse", "AU-1", "35,22", "352,20", "132,00", "484,20", termin.ToString("dd.MM.yyyy", null), "Versand am"],
            x => Assert.Contains(x, text, StringComparison.Ordinal));
        Assert.All(["Kalkulation", "Gemeinkosten", "zwischen zwei"], x => Assert.DoesNotContain(x, text, StringComparison.OrdinalIgnoreCase));
        using (var geheim = await av.GetAsync(U(pdf)))
        {
            Assert.Equal(HttpStatusCode.NotFound, geheim.StatusCode);
        }

        // Bestätigt heißt unveränderlich, auch für den Administrator.
        using var admin = db.Client();
        await Put(admin, Pfad(a), a, HttpStatusCode.Conflict);
        await Bestaetigen(admin, a, HttpStatusCode.Conflict);
        await Post(admin, Pfad(a) + "/termine", new { zusagen = new[] { new { position = 10, version = 1, termin = Tag(termin) } } }, HttpStatusCode.Conflict);
        await Lies(await admin.DeleteAsync(U($"{Pfad(a)}?version={I(a, "version")}")), HttpStatusCode.Conflict);
        await db.AusfuehrenAsync($"update \"{{p}}material\".artikel set beschichtung = 'vernickelt' where nummer = '{T(teil, "artikel")}'");
        Assert.Equal(Position(a)["angaben"]!.ToJsonString(), Position(await Get(vertrieb, Pfad(a)))["angaben"]!.ToJsonString());

        await Post(vertrieb, Pfad(a) + "/versendet", new { version = I(a, "version") }, HttpStatusCode.BadRequest);
        a = await Post(vertrieb, Pfad(a) + "/versendet", new { version = I(a, "version"), weg = "EMail", empfaenger = "einkauf@kunde1.example.com" });
        Assert.Null(a["wartetAuf"]);
        await Post(vertrieb, Pfad(a) + "/versendet", new { version = I(a, "version"), weg = "Post" }, HttpStatusCode.Conflict);

        // Beide Ereignisse stehen im Ausgangsbuch, ohne Preis; das Protokoll verrät der Arbeitsvorbereitung keinen.
        Assert.Equal(2, await db.ZaehleAsync($"select count(*) from \"{{p}}auftrag\".ausgang where daten::text like '%{T(a, "nummer")}%' and daten::text not ilike '%preis%' and daten::text not like '%35.22%'"));
        var protokoll = (await Get(av, Pfad(a) + "/aenderungen")).ToJsonString();
        Assert.DoesNotContain("35,22", protokoll, StringComparison.Ordinal);
        Assert.DoesNotContain("484,2", protokoll, StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Offenes_Angebot_wird_zuerst_angenommen()
    {
        using var vertrieb = await Vertrieb();
        var angebot = await Angenommen("AU-2", 10, "", annehmen: false);
        var zuerst = await Post(vertrieb, A, new { angebot }, HttpStatusCode.Conflict);
        Assert.Equal((angebot, null), (T(zuerst, "angebot"), T(zuerst, "auftrag")));
        Assert.False((await Get(vertrieb, $"/api/auftrag/angebote/{angebot}"))["angenommen"]!.GetValue<bool>());
        await Post(vertrieb, A, new { angebot = "2999999" }, HttpStatusCode.BadRequest);
    }

    // ---- Weg B ----

    /// <summary>
    /// Rang 1 ist das gültige Angebot: 60 Stück erreichen die 50er-Stufe, 35,22 je 10, 60 × 3,522 = 211,32. Dem Kunden fehlen 38,68 am Mindestauftragswert von 250,00.
    /// 9 Stück liegen unter der kleinsten angebotenen Menge: kein Preis. Ist das Angebot am Bestelleingang abgelaufen, gilt es nicht mehr.
    /// </summary>
    [DatenbankFact]
    public async Task Wiederholteil_nimmt_den_Preis_des_Angebots_zum_Bestelleingang()
    {
        using var vertrieb = await Vertrieb();
        var angebot = await Angenommen("AU-3", 50, "4500-1");
        var erster = await Post(vertrieb, A, new { angebot }, HttpStatusCode.Created);
        var artikel = T(Position(erster), "artikel")!;
        await ArtikelFreigeben(artikel);
        object Neu(decimal menge, string? grund = null, string nummer = "4500 - 2") => new { partner = "100001", bestellnummer = nummer, doppelgrund = grund, positionen = new[] { new { art = "Artikel", artikel, menge, einheit = "STK", wunschtermin = Tag(Heute.AddDays(60)) } } };

        var a = await Post(vertrieb, A + "/rechnen", Neu(60));
        var p = Position(a);
        Assert.Equal(("", "Fertigteil", "A", 35.22m, 10, 211.32m, "Angebot"), (T(a, "nummer"), T(p, "art"), T(p, "index"), D(p, "preis"), I(p, "preiseinheit"), D(p, "wert"), T(p, "preisquelle")));
        Assert.Equal((211.32m, 250.00m, 38.68m), (D(a, "warenwert"), D(a, "netto"), D(Liste(a, "zuschlaege").Single(), "betrag")));
        Assert.Contains(Liste(p, "preishinweise"), h => h.ToString().Contains($"Auftrag {T(erster, "nummer")}", StringComparison.Ordinal));

        // Die Nummer kommt erst mit dem Anlegen; ihr Fehlen ist beim Rechnen keine offene Angabe.
        Assert.DoesNotContain(Offen(a), x => x.Contains("Belegnummer", StringComparison.Ordinal));

        // Beim Rechnen darf die Bestellnummer noch fehlen, beim Anlegen nicht.
        Assert.Equal("Demokunde 10001", T(await Post(vertrieb, A + "/rechnen", new { partner = "100001" }), "kunde"));
        await Post(vertrieb, A, new { partner = "100001", positionen = new object[] { Zuschnitt(1) } }, HttpStatusCode.BadRequest);
        var klein = await Post(vertrieb, A + "/rechnen", Neu(9));
        Assert.Null(Position(klein)["preis"]);
        Assert.Contains("Position 10: Der Preis fehlt.", Offen(klein));

        await db.AusfuehrenAsync($"update \"{{p}}angebot\".angebot set gueltig_bis = '{Tag(Heute.AddDays(-1))}' where nummer = '{angebot}'");
        var spaet = await Post(vertrieb, A + "/rechnen", Neu(60));
        Assert.Null(Position(spaet)["preis"]);
        Assert.Contains("galt nur bis", Position(spaet).ToJsonString(), StringComparison.Ordinal);
        await db.AusfuehrenAsync($"update \"{{p}}angebot\".angebot set gueltig_bis = '{Tag(Heute)}' where nummer = '{angebot}'");
        Assert.Equal(35.22m, D(Position(await Post(vertrieb, A + "/rechnen", Neu(60))), "preis"));

        // Dieselbe Bestellnummer, nur anders geschrieben: nur mit Grund, und der steht im Protokoll.
        a = await Post(vertrieb, A, Neu(60), HttpStatusCode.Created);
        Assert.Equal(T(a, "nummer"), T(((JsonArray)await Get(vertrieb, "/api/auftrag/bestellnummer?partner=100001&nummer=4500-2")).Single(), "auftrag"));
        Assert.Contains(T(a, "nummer")!, T(await Post(vertrieb, A, Neu(60, nummer: "45002"), HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
        var zweiter = await Post(vertrieb, A, Neu(60, "Nachbestellung", "45002"), HttpStatusCode.Created);
        Assert.Contains("Nachbestellung", (await Get(vertrieb, Pfad(zweiter) + "/aenderungen")).ToJsonString(), StringComparison.Ordinal);

        // Löschschutz und Index am Artikel.
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        var index = await Task.WhenAll(scope.ServiceProvider.GetServices<TwErp.Material.Contracts.IIndexverwendung>().Select(x => x.OffeneAsync(artikel)));
        Assert.Contains(index.SelectMany(x => x), x => x.Beleg == $"Auftrag {T(a, "nummer")}, Position 10" && x.Index == "A" && x.Transaktion == $"VA03 {T(a, "nummer")}");
        var kunde = await Task.WhenAll(scope.ServiceProvider.GetServices<TwErp.Kernel.Objekte.IPartnerbezug>().Where(x => x.Modul == "auftrag").Select(x => x.VerwendungAsync(["100001"])));
        Assert.EndsWith(" Aufträge", kunde.Single()["100001"].Single(), StringComparison.Ordinal);

        // Ein neuer, nie bestätigter Auftrag ohne Dokumente lässt sich löschen; danach ist die Bestellnummer wieder frei.
        await Lies(await vertrieb.DeleteAsync(U($"{Pfad(zweiter)}?version=99")), HttpStatusCode.Conflict);
        await Lies(await vertrieb.DeleteAsync(U($"{Pfad(zweiter)}?version={I(zweiter, "version")}")), HttpStatusCode.NoContent);
        await Get(vertrieb, Pfad(zweiter), HttpStatusCode.NotFound);
    }

    // ---- Weg C ----

    /// <summary>
    /// 1000 × 625 × 20 mm PE 1000 sind 11,625 kg zu 6,50 €/kg: 75,5625 → 75,56 €, 2 Stück 151,12. 500 × 625: 5,8125 kg, 37,78125 → 37,78 €, 1 Stück. Zusammen 188,90; bis 250,00 fehlen 61,10.
    /// Der Vertrieb sagt 5 Arbeitstage ab Werk selbst zu.
    /// </summary>
    [DatenbankFact]
    public async Task Zuschnitte_am_Telefon_bestaetigt_der_Vertrieb_allein()
    {
        using var vertrieb = await Vertrieb();
        await Post(vertrieb, A, new { partner = "100001", bestellart = "Telefonisch", positionen = new[] { Zuschnitt(2) } }, HttpStatusCode.BadRequest);
        await Post(vertrieb, A, new { partner = "100001", positionen = new[] { Zuschnitt(2) } }, HttpStatusCode.BadRequest);
        var a = await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(2), Zuschnitt(1, 500));
        Assert.Equal([(75.56m, 151.12m), (37.78m, 37.78m)], Liste(a, "positionen").Select(p => (D(p, "preis"), D(p, "wert"))));
        Assert.Equal((188.90m, 61.10m, 250.00m), (D(a, "warenwert"), D(Liste(a, "zuschlaege").Single(), "betrag"), D(a, "netto")));
        Assert.Empty(Offen(a));
        Assert.Equal("Vertrieb", T(a, "wartetAuf"));
        var t = Position(a)["einteilung"]!;
        Assert.True(t["selbst"]!.GetValue<bool>());
        Assert.Equal(T(t, "fruehester"), T(t, "vorschlag"));

        // Ein späterer Wunsch gilt, ein früherer nicht. Ein Samstag wird der letzte Arbeitstag davor.
        var wunsch = Heute.AddDays(40);
        var e = a.DeepClone();
        Position(e)["wunschtermin"] = Tag(wunsch);
        Position(e, 20)["wunschtermin"] = Tag(Heute);
        a = await Put(vertrieb, Pfad(a), e);
        var (spaet, frueh) = (DateOnly.Parse(T(Position(a)["einteilung"], "vorschlag")!, null), Position(a, 20)["einteilung"]!);
        Assert.InRange(wunsch.DayNumber - spaet.DayNumber, 0, 14);
        Assert.Equal(T(frueh, "fruehester"), T(frueh, "vorschlag"));
        Assert.Contains("früher als möglich", T(frueh, "hinweis"), StringComparison.Ordinal);

        a = await Bestaetigen(vertrieb, a);
        Assert.Equal((Tag(spaet), "demo.vertrieb"), (T(Position(a)["einteilung"], "bestaetigterTermin"), T(Position(a)["einteilung"], "zugesagtVon")));
        var text = await Pdftext(vertrieb, $"/api/dms/dokumente/{T(Liste(a, "bestaetigungen").Single()["beleg"], "dokument")}/versionen/1/inhalt");
        Assert.All(["telefonisch vom", "Erika Beispiel", "1000 × 625", "500 × 625", "gehobelt", "Neuware", "Kanten sägerau", "DIN ISO 2768-m", "20 mm ± 0,2", "151,12", "37,78", "61,10", "250,00", spaet.ToString("dd.MM.yyyy", null)],
            x => Assert.Contains(x, text, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("aus Platte 3", text, StringComparison.Ordinal);

        var last = (JsonArray)await Get(vertrieb, "/api/auftrag/terminlast");
        Assert.Equal(12, last.Count);
        Assert.True(last.Sum(w => I(w!, "termine")) >= 2);
    }

    /// <summary>Kunde 100007 bekommt englische Belege: Festtexte, Maße und Datum in seiner Sprache, kein deutsches Wort aus den Festtexten. 11,625 kg × 6,80 = 79,05; × 5 = 395,25 €.</summary>
    [DatenbankFact]
    public async Task Auftragsbestaetigung_auf_Englisch()
    {
        using var vertrieb = await Vertrieb();
        var a = await Post(vertrieb, A, new { partner = "100007", bestellnummer = "PO 7788", positionen = new[] { Zuschnitt(5) } }, HttpStatusCode.Created);
        Assert.Equal("en", T(a, "sprache"));
        Assert.Contains(Offen(a), x => x.Contains("noch Interessent", StringComparison.Ordinal));
        var text = await Pdftext(vertrieb, Pfad(a) + "/vorschau");
        Assert.All(["Order confirmation", T(a, "nummer")!, "PO 7788", "1000 × 625", "virgin grade", "planed on both sides", "20 mm ± 0.2", "Dispatch date", "395.25", Heute.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture)], x => Assert.Contains(x, text, StringComparison.OrdinalIgnoreCase));
        Assert.All(["Auftragsbestätigung", "Versandtermin", "Zahlbar", "gehobelt", "Bestellung"], x => Assert.DoesNotContain(x, text, StringComparison.OrdinalIgnoreCase));

        // Auch im Block der Abweichungen: bestellt „pressblank“, bestätigt „Gehobelt“.
        a = await Abweichung(vertrieb, a, "Oberflaeche", "UnserWertBleibt", laut: "pressblank");
        text = await Pdftext(vertrieb, Pfad(a) + "/vorschau");
        Assert.Contains("as pressed", text, StringComparison.OrdinalIgnoreCase);
        Assert.All(["pressblank", "gehobelt"], x => Assert.DoesNotContain(x, text, StringComparison.OrdinalIgnoreCase));
    }

    // ---- Preis von Hand ----

    /// <summary>
    /// Fundpreis 75,56 €. 71,79 liegt 3,77 darunter: 4,99 %, frei. 71,78 sind 3,78 ÷ 75,56 = 5,003 %: Freigabe durch eine zweite Person.
    /// </summary>
    [DatenbankFact]
    public async Task Preis_von_Hand_ueber_fuenf_Prozent_braucht_eine_zweite_Person()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var a = await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4));
        async Task<JsonNode> Preis(HttpClient c, decimal preis, string? grund, HttpStatusCode erwartet = HttpStatusCode.OK)
        {
            var e = (await Get(c, Pfad(a))).DeepClone();
            (Position(e)["vonHand"], Position(e)["preis"], Position(e)["preisgrund"]) = (true, preis, grund);
            return await Put(c, Pfad(a), e, erwartet);
        }
        await Preis(vertrieb, 71.79m, null, HttpStatusCode.BadRequest);
        // Beim Verhandeln zeigt die Rechnung die Wirkung sofort; der Grund fehlt erst beim Sichern.
        var probe = (await Get(vertrieb, Pfad(a))).DeepClone();
        (Position(probe)["vonHand"], Position(probe)["preis"]) = (true, 71.78m);
        probe = await Post(vertrieb, Pfad(a) + "/rechnen", probe);
        Assert.Equal((287.12m, true), (D(Position(probe), "wert"), probe["freigabepflichtig"]!.GetValue<bool>()));
        a = await Preis(vertrieb, 71.79m, "Laut Bestellung");
        Assert.Equal((false, "Hand", 75.56m), (a["freigabepflichtig"]!.GetValue<bool>(), T(Position(a), "preisquelle"), D(Position(a), "fundpreis")));
        a = await Preis(vertrieb, 71.78m, "Laut Bestellung");
        Assert.Equal((true, "Freigabe", false), (a["freigabepflichtig"]!.GetValue<bool>(), T(a, "wartetAuf"), a["darfFreigeben"]!.GetValue<bool>()));
        await Bestaetigen(vertrieb, a, HttpStatusCode.BadRequest);
        await Post(vertrieb, Pfad(a) + "/freigeben", new { version = I(a, "version") }, HttpStatusCode.Forbidden);

        // Wer selbst am Preis war, gibt nicht frei, auch kein Administrator.
        var fremd = a;
        a = await Post(admin, Pfad(a) + "/freigeben", new { version = I(a, "version") });
        Assert.Equal(("test", "Vertrieb"), (T(a, "freigabeVon"), T(a, "wartetAuf")));
        await Post(vertrieb, Pfad(a) + "/bestaetigen", new { version = I(fremd, "version") }, HttpStatusCode.Conflict);
        a = await Preis(admin, 70.00m, "Laut Bestellung");
        Assert.Null(a["freigabeVon"]);
        await Post(admin, Pfad(a) + "/freigeben", new { version = I(a, "version") }, HttpStatusCode.Forbidden);

        using var ohne = db.Factory.MitBerechtigungen("auftrag.auftrag.sehen", "auftrag.preis.sehen", "auftrag.auftrag.anlegen", "auftrag.auftrag.aendern", "preise.liste.sehen");
        await Preis(ohne, 75.00m, "x", HttpStatusCode.Forbidden);
    }

    /// <summary>Derselbe Betrag je 10 statt je 100 ist der zehnfache Preis: Wer das ändert, hat am Preis gearbeitet und braucht das Recht dazu.</summary>
    [DatenbankFact]
    public async Task Eine_andere_Preiseinheit_ist_ein_anderer_Preis()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var a = await Telefon(vertrieb, HttpStatusCode.Created, new { art = "Frei", bezeichnung = "Montage", menge = 100, einheit = "STK", vonHand = true, preis = 900.00m, preiseinheit = 100 });
        Assert.Equal((900.00m, true), (D(a, "netto"), a["freigabepflichtig"]!.GetValue<bool>()));
        var e = (await Get(admin, Pfad(a))).DeepClone();
        Position(e)["preiseinheit"] = 10;
        using var ohne = db.Factory.MitBerechtigungen("auftrag.auftrag.sehen", "auftrag.preis.sehen", "auftrag.auftrag.anlegen", "auftrag.auftrag.aendern");
        await Put(ohne, Pfad(a), e, HttpStatusCode.Forbidden);
        a = await Put(admin, Pfad(a), e);
        Assert.Equal((9000.00m, false), (D(a, "netto"), a["darfFreigeben"]!.GetValue<bool>()));
        await Post(admin, Pfad(a) + "/freigeben", new { version = I(a, "version") }, HttpStatusCode.Forbidden);
    }

    /// <summary>Wechselt der Kunde die Währung, gilt der Betrag seines alten Angebots nicht als Betrag in der neuen. Der Artikel ist noch nicht freigegeben: Sein einziger Index gilt als der bestellte.</summary>
    [DatenbankFact]
    public async Task Angebot_in_anderer_Waehrung_nennt_keinen_Preis()
    {
        var angebot = await Angenommen("AU-WG", 100, "BW-1", annehmen: false);
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var artikel = T(Position(await Get(admin, $"{V}/nummer/{angebot}")), "artikel");
        object bestellung = new { partner = "100001", bestellart = "Telefonisch", besteller = "Erika Beispiel", positionen = new[] { new { art = "Artikel", artikel, menge = 100, einheit = "STK" } } };
        Assert.Equal(35.22m, D(Position(await Post(vertrieb, A + "/rechnen", bestellung)), "preis"));
        async Task Waehrung(string waehrung)
        {
            var pfad = $"{P}/{T(Liste(await Get(admin, $"{P}?suche=100001"), "zeilen").Single(z => T(z, "nummer") == "100001"), "id")}";
            var p = await Get(admin, pfad);
            p["waehrung"] = waehrung;
            await Put(admin, pfad, p);
        }
        await Waehrung("DKK");
        try
        {
            var a = await Post(vertrieb, A + "/rechnen", bestellung);
            Assert.Equal(("DKK", null, null), (T(a, "waehrung"), T(Position(a), "preis"), T(Position(a), "fundpreis")));
            Assert.Contains($"Angebot {angebot}/1: Der Preis steht in EUR, der Auftrag in DKK; umgerechnet wird nicht.", Position(a)["preishinweise"]!.AsArray().Select(x => x!.ToString()));
        }
        finally
        {
            await Waehrung("EUR");
        }
    }

    /// <summary>Am Telefon gibt es keine Bestellnummer, an der die doppelte auffiele: Dieselben Positionen vom selben Tag sind ein Hinweis, auch in anderer Reihenfolge und schon vor dem Anlegen.</summary>
    [DatenbankFact]
    public async Task Gleiche_Telefonbestellung_am_selben_Tag_ist_ein_Hinweis()
    {
        using var vertrieb = await Vertrieb();
        static bool Doppelt(JsonNode x, string nummer) => x["hinweise"]!.AsArray().Any(h => h!.ToString().StartsWith($"Auftrag {nummer} vom selben Tag hat dieselben Positionen", StringComparison.Ordinal));
        object Bestellung(DateOnly tag, params object[] positionen) => new { partner = "100001", bestellart = "Telefonisch", besteller = "Erika Beispiel", bestelldatum = Tag(tag), positionen };
        var erster = await Post(vertrieb, A, Bestellung(Heute, Zuschnitt(7, 321), Zuschnitt(3, 123)), HttpStatusCode.Created);
        var nummer = T(erster, "nummer")!;
        Assert.False(Doppelt(erster, nummer));
        Assert.True(Doppelt(await Post(vertrieb, A + "/rechnen", Bestellung(Heute, Zuschnitt(3, 123), Zuschnitt(7, 321))), nummer));
        Assert.False(Doppelt(await Post(vertrieb, A + "/rechnen", Bestellung(Heute, Zuschnitt(3, 123), Zuschnitt(8, 321))), nummer));
        Assert.False(Doppelt(await Post(vertrieb, A + "/rechnen", Bestellung(Heute.AddDays(-1), Zuschnitt(3, 123), Zuschnitt(7, 321))), nummer));
        Assert.True(Doppelt(await Post(vertrieb, A, Bestellung(Heute, Zuschnitt(7, 321), Zuschnitt(3, 123)), HttpStatusCode.Created), nummer));
    }

    /// <summary>Beim Zuschnitt fehlt nur die Oberfläche: Dann steht nicht auch noch „Farbe“ und „Neuware“ da, die mit der Platte kommen.</summary>
    [DatenbankFact]
    public async Task Fehlende_Oberflaeche_ist_ein_Punkt_und_nicht_drei()
    {
        using var vertrieb = await Vertrieb();
        object Stueck(string? oberflaeche) => new { art = "Zuschnitt", werkstoff = "PE1000", sorte = "REIN", oberflaeche, laengeMm = 1000, breiteMm = 625, staerkeMm = 20, menge = 3, einheit = "STK" };
        var a = await Telefon(vertrieb, HttpStatusCode.Created, Stueck(null));
        Assert.Equal(["Position 10: Der Preis fehlt.", "Position 10: Oberfläche fehlt."], Offen(a));
        Assert.Empty(Offen(await Telefon(vertrieb, HttpStatusCode.Created, Stueck("Gehobelt"))));
    }

    // ---- Vertrieb und Arbeitsvorbereitung zugleich, Beistellung ----

    /// <summary>Der Wunsch fällt auf einen Samstag: Der Vorschlag ist der letzte Arbeitstag davor und lässt sich so zusagen. Die Lieferzeit des Angebots geht der des letzten Auftrags vor.</summary>
    [DatenbankFact]
    public async Task Vorschlag_ist_ein_Arbeitstag_und_nimmt_die_Lieferzeit_des_Angebots()
    {
        var angebot = await Angenommen("AU-LZ", 100, "BL-1", annehmen: false, lieferzeit: 12);
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var artikel = T(Position(await Get(vertrieb, $"{V}/nummer/{angebot}")), "artikel")!;
        await ArtikelFreigeben(artikel);
        var samstag = Enumerable.Range(60, 7).Select(Heute.AddDays).Single(t => t.DayOfWeek == DayOfWeek.Saturday);
        object Teil(int? lieferzeitAt, DateOnly? wunsch = null) => new { art = "Artikel", artikel, menge = 100, einheit = "STK", lieferzeitAt, wunschtermin = wunsch is { } w ? Tag(w) : null };
        await Telefon(vertrieb, HttpStatusCode.Created, Teil(30));
        var a = await Telefon(vertrieb, HttpStatusCode.Created, Teil(null, samstag));
        Assert.Equal(12, I(Position(a), "lieferzeitAt"));
        var t = Position(a)["einteilung"]!;
        var vorschlag = DateOnly.Parse(T(t, "vorschlag")!, null);
        Assert.True(vorschlag < samstag && vorschlag >= DateOnly.Parse(T(t, "fruehester")!, null), T(t, "vorschlag"));
        Assert.Equal($"Wunsch {samstag:dd.MM.yyyy} ist kein Arbeitstag. Vorgeschlagen ist der letzte davor: {vorschlag:dd.MM.yyyy}.", T(t, "hinweis"));
        a = await Zusagen(av, a);
        Assert.Equal(T(t, "vorschlag"), T(Position(a)["einteilung"], "bestaetigterTermin"));
    }

    /// <summary>Zwei Fenster, ein Auftrag: Genau eine Bestätigung zählt, die anderen hören, dass sich etwas geändert hat. Ein Termin, den der Vertrieb noch nicht gesehen hat, geht nicht hinaus.</summary>
    [DatenbankFact]
    public async Task Bestaetigen_zugleich_und_mit_ueberholtem_Termin()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4));
        object Stand(JsonNode x) => new { version = I(x, "version"), termine = new[] { new { position = 10, version = I(Position(x)["einteilung"]!, "version") } } };
        var gesehen = Stand(a);
        a = await Post(av, Pfad(a) + "/termine", new { zusagen = new[] { new { position = 10, version = 1, termin = T(Position(a)["einteilung"], "vorschlag") } } });
        await Post(vertrieb, Pfad(a) + "/bestaetigen", gesehen, HttpStatusCode.Conflict);
        var antworten = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => vertrieb.PostAsJsonAsync(U(Pfad(a) + "/bestaetigen"), Stand(a))));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.Conflict], antworten.Select(x => x.StatusCode).Order());
        Assert.Single(Liste(await Get(vertrieb, Pfad(a)), "bestaetigungen"));
    }

    [DatenbankFact]
    public async Task Zusage_und_Aenderung_zugleich_stoeren_sich_nicht()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Post(vertrieb, A, new
        {
            partner = "100001",
            bestellnummer = "BS-1",
            positionen = new object[]
            {
                new { art = "Artikel", artikel = "50000002", menge = 100, einheit = "STK", vonHand = true, preis = 2.50m, preisgrund = "Vereinbart", lieferzeitAt = 15, beistellung = true },
                new { art = "Artikel", artikel = "50000001", menge = 100, einheit = "STK", vonHand = true, preis = 2.00m, preisgrund = "Vereinbart", lieferzeitAt = 10 },
            },
        }, HttpStatusCode.Created);

        // Beigestelltes Material fehlt: Es gibt nur Arbeitstage, keinen Termin; das hält die Bestätigung nicht auf.
        Assert.Equal(["Position 20: Termin zusagen."], Offen(a));
        Assert.Null(Position(a)["einteilung"]!["vorschlag"]);
        var gelesen = await Get(av, Pfad(a));
        await Zusagen(av, gelesen, termin: p => I(p, "nummer") == 10 ? null : Tag(Heute.AddDays(1)), erwartet: HttpStatusCode.BadRequest);
        object Zusage(JsonNode x, int position, object? termin, string? grund = null, string? eingang = null) =>
            new { zusagen = new[] { new { position, version = I(Position(x, position)["einteilung"]!, "version"), termin, grund, materialeingang = eingang } } };
        await Post(av, Pfad(a) + "/termine", Zusage(gelesen, 20, T(Position(gelesen, 20)["einteilung"], "fruehester"), eingang: Tag(Heute)), HttpStatusCode.BadRequest);
        var zugesagt = await Post(av, Pfad(a) + "/termine", Zusage(gelesen, 20, T(Position(gelesen, 20)["einteilung"], "fruehester")));
        await Post(av, Pfad(a) + "/termine", Zusage(gelesen, 20, T(Position(gelesen, 20)["einteilung"], "fruehester")), HttpStatusCode.Conflict);

        // Der Vertrieb ändert währenddessen einen Text: Die Zusage bleibt. Mehr Menge macht sie hinfällig.
        var e = a.DeepClone();
        Position(e, 20)["text"] = "Einzeln verpackt";
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal(T(Position(zugesagt, 20)["einteilung"], "bestaetigterTermin"), T(Position(a, 20)["einteilung"], "bestaetigterTermin"));
        await Put(vertrieb, Pfad(a), e, HttpStatusCode.Conflict);
        Assert.Equal(1, I(await Get(vertrieb, $"{A}?wartetAuf=Vertrieb&suche={T(a, "nummer")}"), "treffer"));
        e = a.DeepClone();
        Position(e, 20)["menge"] = 200;
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Null(Position(a, 20)["einteilung"]!["bestaetigterTermin"]);
        var liste = await Get(av, $"{A}?wartetAuf=Arbeitsvorbereitung&suche={T(a, "nummer")}");
        Assert.Equal("Arbeitsvorbereitung", T(Liste(liste, "zeilen").Single(), "wartetAuf"));
        Assert.DoesNotContain("netto", liste.ToJsonString(), StringComparison.Ordinal);

        // Material ist da: Jetzt gibt es einen Vorschlag ab diesem Tag.
        var da = await Post(av, Pfad(a) + "/termine", Zusage(await Get(av, Pfad(a)), 10, null, eingang: Tag(Heute)));
        Assert.NotNull(Position(da)["einteilung"]!["vorschlag"]);
        Assert.Contains("Position 10: Termin zusagen.", Offen(da));
    }

    // ---- Kunde ----

    /// <summary>Sperrmatrix: Auftrags- und Stammsatzsperre halten Anlegen und Bestätigen an, die Liefersperre warnt, ein Interessent wird vor dem Bestätigen Kunde.</summary>
    [DatenbankFact]
    public async Task Sperren_des_Kunden_wirken_beim_Anlegen_und_beim_Bestaetigen()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        async Task<(string Nummer, string Id)> Kunde(string name)
        {
            var k = await Post(admin, P, new { name, strasse = "Weg 2", ort = "00002 Musterdorf" }, HttpStatusCode.Created);
            return (T(k, "nummer")!, T(k, "id")!);
        }
        Task<JsonNode> Neu(string partner, HttpStatusCode erwartet = HttpStatusCode.Created) => Post(vertrieb, A, new { partner, bestellnummer = "S-1", positionen = new[] { Zuschnitt(20) } }, erwartet);
        Task Sperre(string id, string art) => Post(admin, $"{P}/{id}/sperren", new { art, sperrgrund = "Sonstiges", sperrtext = "vertraulicher Grund" });

        await Neu("100002", HttpStatusCode.Conflict);
        await Neu("199999", HttpStatusCode.BadRequest);
        foreach (var (art, haelt) in new[] { ("Auftragssperre", true), ("Stammsatzsperre", true), ("Liefersperre", false) })
        {
            var (nummer, id) = await Kunde($"Muster {art} GmbH");
            var a = await Neu(nummer);
            Assert.Contains(Offen(a), x => x.Contains("noch Interessent", StringComparison.Ordinal));
            await Sperre(id, art);
            await Neu(nummer, haelt ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest);
            a = await Get(vertrieb, Pfad(a));
            Assert.Equal(!haelt, Liste(a, "hinweise").Any(h => h.ToString().Contains("Liefersperre", StringComparison.Ordinal)));
            Assert.DoesNotContain("vertraulicher Grund", a.ToJsonString(), StringComparison.Ordinal);
            await Bestaetigen(vertrieb, a, haelt ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest);
        }
    }

    [DatenbankFact]
    public async Task Andere_Mandanten_sehen_nichts_und_Nur_Lesen_keine_Preise()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4));
        await db.MandantAnlegenAsync("712");
        using var fremd = db.Client("712");
        await Get(fremd, Pfad(a), HttpStatusCode.NotFound);
        Assert.Equal(0, I(await Get(fremd, A), "treffer"));
        var stand = new { version = I(a, "version") };
        await Get(fremd, Pfad(a) + "/aenderungen", HttpStatusCode.NotFound);
        await Get(fremd, Pfad(a) + "/vorschau", HttpStatusCode.NotFound);
        await Put(fremd, Pfad(a), a, HttpStatusCode.NotFound);
        await Post(fremd, Pfad(a) + "/rechnen", a, HttpStatusCode.NotFound);
        await Post(fremd, Pfad(a) + "/freigeben", stand, HttpStatusCode.NotFound);
        await Post(fremd, Pfad(a) + "/bestaetigen", stand, HttpStatusCode.NotFound);
        await Post(fremd, Pfad(a) + "/abgleich", stand, HttpStatusCode.NotFound);
        await Post(fremd, Pfad(a) + "/abweichungen", new { version = I(a, "version"), position = 10, merkmal = "Menge", zahl = 5, entscheidung = "Offen" }, HttpStatusCode.NotFound);
        await Post(fremd, Pfad(a) + "/klaerung", new { position = 10, art = "Rueckfrage", vermerk = "?" }, HttpStatusCode.NotFound);
        await Get(fremd, Pfad(a) + "/artikelvorschlaege?position=10", HttpStatusCode.NotFound);
        await Post(fremd, Pfad(a) + "/artikel", new { version = I(a, "version"), position = 10, artikel = "50000001" }, HttpStatusCode.NotFound);
        await Post(fremd, Pfad(a) + "/freigabe/zurueck", new { version = I(a, "version"), grund = "x" }, HttpStatusCode.NotFound);
        await Post(fremd, Pfad(a) + "/freigabe/vorlegen", stand, HttpStatusCode.NotFound);
        await Post(fremd, Pfad(a) + "/termine", new { zusagen = new[] { new { position = 10, version = 1, termin = Tag(Heute.AddDays(30)) } } }, HttpStatusCode.NotFound);
        using (var weg = await fremd.DeleteAsync(new Uri($"{Pfad(a)}?version={I(a, "version")}", UriKind.Relative)))
        {
            Assert.Equal(HttpStatusCode.NotFound, weg.StatusCode);
        }

        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        var ohne = OhneZeiten(await Get(lesen, Pfad(a)));
        Assert.All(["\"preis\"", "\"netto\"", "\"zahlungsbedingung\"", "\"ansprechpartner\"", "\"besteller\"", "75.56"], x => Assert.DoesNotContain(x, ohne, StringComparison.Ordinal));
        await Get(lesen, Pfad(a) + "/vorschau", HttpStatusCode.Forbidden);
        using var werker = db.Factory.Als(Systemrollen.Werker);
        await Get(werker, A, HttpStatusCode.Forbidden);

        // Die Vorschau trägt „Entwurf“ und ändert nichts.
        Assert.Contains("ENTWURF", await Pdftext(vertrieb, Pfad(a) + "/vorschau"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal((I(a, "version"), "Erfasst"), (I(await Get(vertrieb, Pfad(a)), "version"), T(await Get(vertrieb, Pfad(a)), "status")));
    }

    [DatenbankFact]
    public async Task Einstellung_gibt_Lieferzeit_und_Endbetrag_vor()
    {
        const string E = "/api/auftrag/einstellung";
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var stand = await Get(admin, E);
        Assert.Equal((5, 5, null, true, 0), (I(stand, "lieferzeitZuschnitt"), I(stand, "lieferzeitArtikel"), T(stand, "lieferzeitFertigteil"), stand["selbstZuschnitt"]!.GetValue<bool>(), I(stand, "version")));
        await Put(vertrieb, E, stand, HttpStatusCode.Forbidden);
        var a = await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4));
        try
        {
            (stand["selbstZuschnitt"], stand["endbetragAusweisen"], stand["lieferzeitZuschnitt"]) = (false, true, 4000);
            await Put(admin, E, stand, HttpStatusCode.BadRequest);
            stand["lieferzeitZuschnitt"] = 7;
            stand = await Put(admin, E, stand);
            await Put(admin, E, new JsonObject { ["version"] = 0 }, HttpStatusCode.Conflict);
            // Jetzt sagt die Arbeitsvorbereitung zu. 4 × 75,56 = 302,24; 19 % sind 57,4256 → 57,43; 359,67 €.
            a = await Put(vertrieb, Pfad(a), a);
            Assert.Equal(("Arbeitsvorbereitung", 302.24m, 57.43m, 359.67m), (T(a, "wartetAuf"), D(a, "netto"), D(a, "steuer"), D(a, "endbetrag")));
        }
        finally
        {
            stand = await Get(admin, E);
            (stand["selbstZuschnitt"], stand["endbetragAusweisen"], stand["lieferzeitZuschnitt"]) = (true, false, 5);
            await Put(admin, E, stand);
        }
    }

    /// <summary>Ein frei erfasstes Teil mit Zeichnung braucht vor der Bestätigung einen Artikel; er wird an der Position zugeordnet, Preis und Menge bleiben.</summary>
    [DatenbankFact]
    public async Task Freies_Teil_mit_Zeichnung_bekommt_seinen_Artikel_an_der_Position()
    {
        using var vertrieb = await Vertrieb();
        var a = await Post(vertrieb, A, new
        {
            partner = "100001",
            bestellnummer = "FT-1",
            positionen = new object[]
            {
                new { art = "Frei", bezeichnung = "Achse", zeichnungsnummer = "Z-2041-12", index = "A", menge = 10, einheit = "STK", vonHand = true, preis = 25m, preisgrund = "Telefonisch vereinbart", lieferzeitAt = 10 },
                new { art = "Frei", bezeichnung = "Prüfprotokoll", menge = 1, einheit = "STK", vonHand = true, preis = 40m, preisgrund = "Aufwand", lieferzeitAt = 10 },
            },
        }, HttpStatusCode.Created);
        Assert.True(Position(a)["ohneArtikel"]!.GetValue<bool>());
        var offen = Assert.Single(Offen(a), x => x.StartsWith("Position 10", StringComparison.Ordinal) && !x.Contains("Termin", StringComparison.Ordinal));
        Assert.Contains("noch keinen Artikel. Bitte anlegen lassen und hier zuordnen.", offen, StringComparison.Ordinal);
        // Die Arbeitsvorbereitung legt an und ordnet selbst zu.
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var beiAv = Assert.Single(Liste(await Get(av, Pfad(a)), "offen"), x => T(x, "text")!.Contains("noch keinen Artikel", StringComparison.Ordinal));
        Assert.EndsWith("Bitte anlegen und hier zuordnen.", T(beiAv, "text"), StringComparison.Ordinal);
        Assert.Equal("artikel", T(beiAv, "feld"));
        var e = a.DeepClone();
        Position(e)["artikel"] = "70000001";
        await Put(vertrieb, Pfad(a), e, HttpStatusCode.BadRequest);
        Position(e)["artikel"] = "50000002";
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal(("Fertigteil", "50000002", "A", 10m, 25m, 250m), (T(Position(a), "art"), T(Position(a), "artikel"), T(Position(a), "index"), D(Position(a), "menge"), D(Position(a), "preis"), D(Position(a), "wert")));
        Assert.DoesNotContain(Offen(a), x => x.Contains("keinen Artikel", StringComparison.Ordinal));
        a = await Bestaetigen(vertrieb, a, HttpStatusCode.BadRequest);
        Assert.All(Offen(a, "fehlend"), x => Assert.Contains("Termin zusagen", x, StringComparison.Ordinal));
    }

    // ---- Demodaten ----

    /// <summary>Von Hand: 20 × 24,80 = 496,00 und 100 × 313,27 je 100 = 313,27, zusammen 809,27; 4 × 45,50 + 2 × 88,00 = 358,00, über dem Mindestauftragswert 250; 50 × 9,40 = 470,00.</summary>
    [DatenbankFact]
    public async Task Demoauftraege_zeigen_je_eine_Stelle_und_der_vom_Telefon_laesst_sich_sofort_bestaetigen()
    {
        await using var host = db.NeuerHost();
        using var c = host.Als(Systemrollen.Vertrieb);
        var eins = await Get(c, A + "/3000001");
        Assert.Equal((809.27m, "Arbeitsvorbereitung", 2), (D(eins, "netto"), T(eins, "wartetAuf"), Liste(eins, "offen").Count(o => T(o, "feld") == "termin")));
        var zwei = await Get(c, A + "/3000002");
        Assert.Equal((358.00m, "Telefonisch", 0, false), (D(zwei, "netto"), T(zwei, "bestellart"), Liste(zwei, "offen").Count, zwei["freigabepflichtig"]!.GetValue<bool>()));
        Assert.Contains("1000 × 625", string.Join('|', Liste(zwei, "positionen").Last()["angaben"]!.AsArray().Select(x => x!.GetValue<string>())), StringComparison.Ordinal);
        var drei = await Get(c, A + "/3000003");
        Assert.Equal((470.00m, "Bestaetigt"), (D(drei, "netto"), T(drei, "status")));
    }

    // ---- Ohne Nachbarmodule ----

    /// <summary>Ohne Angebote, Preise und Belegdruck bleibt der Auftrag benutzbar: Preis von Hand, Auftragsbestätigung ohne PDF.</summary>
    [DatenbankFact]
    public async Task Ohne_Nachbarmodule_geht_der_Preis_von_Hand_und_die_Bestaetigung_ohne_PDF()
    {
        await using var basis = db.NeuerHost();
        // Der Vertrag bleibt angemeldet, damit die Endpunkte der Nachbarn starten; wer ihn auflöst, bekommt keinen.
        await using var host = basis.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.Replace(ServiceDescriptor.Scoped<TwErp.Angebot.Contracts.IAngebotAuskunft>(_ => null!));
            s.Replace(ServiceDescriptor.Scoped<TwErp.Preise.Contracts.IPreisAuskunft>(_ => null!));
            s.Replace(ServiceDescriptor.Scoped<TwErp.Druck.Contracts.IBelegdruck>(_ => null!));
            s.Replace(ServiceDescriptor.Scoped<TwErp.Druck.Contracts.IBelegtexte>(_ => null!));
            s.Replace(ServiceDescriptor.Scoped<TwErp.Kernel.Kalender.IBetriebskalender>(_ => null!));
        }));
        using var c = host.Als(Systemrollen.Administrator);
        Assert.Empty((JsonArray)await Get(c, "/api/auftrag/angebote"));
        await Post(c, A, new { angebot = "2000001" }, HttpStatusCode.BadRequest);
        var a = await Post(c, A, new { partner = "100001", bestellnummer = "ON-1", positionen = new object[] { Zuschnitt(1) } }, HttpStatusCode.Created);
        Assert.Contains("Preise ist nicht installiert", T(Position(a), "keinPreis"), StringComparison.Ordinal);
        (Position(a)["vonHand"], Position(a)["preis"], Position(a)["preisgrund"], Position(a)["farbe"]) = (true, 80m, "Telefonisch vereinbart", "natur");
        a = await Put(c, Pfad(a), a);
        Assert.Equal((80m, 80m, false), (D(Position(a), "wert"), D(a, "netto"), a["belegfaehig"]!.GetValue<bool>()));
        a = await Bestaetigen(c, a);
        Assert.Equal(("Bestaetigt", null), (T(a, "status"), T(Liste(a, "bestaetigungen").Single(), "beleg")));
        Assert.InRange(DateOnly.Parse(T(Position(a)["einteilung"], "bestaetigterTermin")!, null).DayNumber - Heute.DayNumber, 5, 7);
    }

    // ---- Migration ----

    /// <summary>Dokumente kennen zwei neue Arten; was schon abgelegt ist, bleibt, wie es war.</summary>
    [DatenbankFact]
    public async Task Migration_der_Belegarten_laesst_abgelegte_Dokumente_unveraendert()
    {
        var q = db.Praefix + "m1_";
        string S(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Administrator);
        var a = await Post(c, V, new { partner = "100001", positionen = new[] { new { art = "Zuschnitt", werkstoff = "PE1000", sorte = "REIN", oberflaeche = "Gehobelt", rezyklat = "Neuware", laengeMm = 1000, breiteMm = 625, staerkeMm = 20, mengen = new[] { new { menge = 4 } } } } }, HttpStatusCode.Created);
        a = await Post(c, $"{V}/{T(a, "id")}/ausgeben", new { version = I(a, "version") });
        var pfad = $"/api/dms/dokumente/{T(a["beleg"], "dokument")}/versionen/1/inhalt";
        var vorher = await c.GetByteArrayAsync(U(pfad));
        var typ = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == "TwErp.Dms").GetTypes().Single(t => t.Name == "DmsDbContext");
        await using (var scope = Systemkontext.Beginnen(host.Services, "900", "Test"))
        {
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261223005934_Auslesen");
            await wanderer.MigrateAsync();
        }
        Assert.Equal(vorher, await c.GetByteArrayAsync(U(pfad)));
        Assert.Equal(1, await db.ZaehleAsync(S("select count(*) from \"{q}dms\".dokument where art = 'Angebot'")));
    }
}
