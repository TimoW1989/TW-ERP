using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang;
using TwErp.Werkzeuge.Contracts;
using UglyToad.PdfPig;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Rüsten gegen PostgreSQL: Halter, Magazin, Rüstliste, Rückgabe, Meldung und Rücknahme. Nach jedem Ablauf gilt: Bestand = Summe der Buchungen, je Magazinplatz höchstens ein Halter. Mengen sind von Hand gerechnet.
/// </summary>
public sealed class WerkzeugeRuestenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Api = "/api/werkzeuge";
    private const string K = Api + "/komponenten";
    private const string T = Api + "/komplettwerkzeuge";
    private const string H = Api + "/exemplare";
    private const string R = Api + "/ruestliste";
    private const string M = Api + "/magazine";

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

    private static string? S(JsonNode? n, string feld) => n?[feld]?.ToString();

    private static int I(JsonNode? n, string feld) => n![feld]!.GetValue<int>();

    private static decimal? D(JsonNode? n, string feld) => n![feld]?.GetValue<decimal>();

    private static bool J(JsonNode? n, string feld) => n![feld]!.GetValue<bool>();

    private static List<JsonNode> Liste(JsonNode n, string feld) => [.. n[feld]!.AsArray().Select(x => x!)];

    private static string Fehler(JsonNode n, string feld) => n["errors"]?[feld]?[0]?.ToString() ?? $"kein Fehler an {feld}: {n.ToJsonString()}";

    private static object Bezug(string gang) => new { modul = "fertigung", objektart = "Arbeitsgang", schluessel = gang };

    private HttpClient Verwalter(string? mandant = null) => db.Factory.Als(Systemrollen.Werkzeugverwalter, mandant);

    private HttpClient Werker(string? mandant = null) => db.Factory.Als(Systemrollen.Werker, mandant);

    /// <summary>Eigene Teile, eigener Typ, eigene Plätze und eine eigene Maschine je Test.</summary>
    private sealed record Satz(string Halter, string Schneide, string Typ, Guid Fach, Guid Wagen, string FachPfad, string WagenPfad, string Maschine);

    private static async Task<JsonNode> Teil(HttpClient c, string klasse, string bezeichnung, Guid ort, int bestand, int? nachschliffe = null) => await Post(c, K, new
    {
        version = 0,
        bezeichnung,
        klasse,
        bestellnummer = Guid.NewGuid().ToString("N"),
        packung = 1,
        gesperrt = false,
        hoechsteNachschliffe = nachschliffe,
        lieferant = "Geheimer Händler",
        preisEuro = 77.31m,
        bestand,
        lagerortId = ort,
    }, HttpStatusCode.Created);

    private static async Task<JsonNode> Typ(HttpClient c, string klasse, decimal? laenge, decimal? durchmesser, params (string Teil, int Menge)[] teile) => await Post(c, T, new
    {
        version = 0,
        bezeichnung = "Werkzeug im Test",
        klasse,
        laengeMm = laenge,
        laengeToleranzMm = laenge is null ? (decimal?)null : 0.5m,
        durchmesserMm = durchmesser,
        durchmesserToleranzMm = durchmesser is null ? (decimal?)null : 0.02m,
        gesperrt = false,
        stueckliste = teile.Select(t => new { komponente = t.Teil, menge = t.Menge }),
        maschinen = Array.Empty<string>(),
        schnittwerte = Array.Empty<object>(),
    }, HttpStatusCode.Created);

    private async Task<Satz> Aufbau(HttpClient c, int halter = 3, int schneiden = 5, int plaetze = 4)
    {
        var name = "Rüst " + Guid.NewGuid().ToString("N")[..8];
        var orte = (await Post(c, $"{Api}/lagerorte", new { version = 0, art = "Fach", bezeichnung = name, anzahl = 2 })).AsArray();
        Guid Ort(int i) => Guid.Parse(S(orte.Single(l => S(l, "pfad") == $"{name} {i}"), "id")!);
        var futter = S(await Teil(c, "HALTER", "Futter", Ort(1), halter), "nummer")!;
        var fraeser = S(await Teil(c, "SCHAFTFRAESER", "Fräser", Ort(1), schneiden, 3), "nummer")!;
        var typ = S(await Typ(c, "SCHAFTFRAESER", 125m, 12m, (futter, 1), (fraeser, 1)), "nummer")!;
        var maschine = await MaschineAsync(plaetze);
        return new(futter, fraeser, typ, Ort(1), Ort(2), $"{name} 1", $"{name} 2", maschine);
    }

    private static int _maschine = 7000;

    private async Task<string> MaschineAsync(int plaetze)
    {
        var nummer = Interlocked.Increment(ref _maschine).ToString(System.Globalization.CultureInfo.InvariantCulture);
        using var admin = db.Client();
        await Post(admin, "/api/ressourcen/arbeitsplaetze", new
        {
            nummer,
            bezeichnung = $"Prüfplatz {nummer}",
            gruppeId = S((await Get(admin, "/api/ressourcen/gruppen"))[0], "id"),
            maschinenstundensatzEuro = 50m,
            lohnstundensatzEuro = 30m,
            plaetze = 1,
            nutzungsgradProzent = 80m,
            schichtmodellId = S((await Get(admin, "/api/ressourcen/schichtmodelle"))[0], "id"),
        }, HttpStatusCode.Created);
        await Put(admin, $"{M}/{nummer}", new { version = 0, plaetze });
        return nummer;
    }

    private static JsonObject Montage(Satz s, string? kennzeichen = null, Guid? schluessel = null, decimal? laenge = 125.012m, decimal? radius = 6.003m) => new()
    {
        ["schluessel"] = schluessel ?? Guid.NewGuid(),
        ["kennzeichen"] = kennzeichen,
        ["komplettwerkzeug"] = s.Typ,
        ["teile"] = new JsonArray(new JsonObject { ["komponente"] = s.Halter, ["lagerortId"] = s.Fach, ["zustand"] = "Neu" }, new JsonObject { ["komponente"] = s.Schneide, ["lagerortId"] = s.Fach, ["zustand"] = "Neu" }),
        ["lagerortId"] = s.Wagen,
        ["laengeMm"] = laenge,
        ["radiusMm"] = radius,
        ["messquelle"] = "Voreinstellgeraet",
    };

    private static async Task<JsonNode> Tun(HttpClient c, JsonNode halter, string was, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        var e = System.Text.Json.JsonSerializer.SerializeToNode(inhalt)!.AsObject();
        e["schluessel"] ??= Guid.NewGuid();
        e["version"] ??= I(halter, "version");
        return await Post(c, $"{H}/{S(halter, "kennzeichen")}/{was}", e, erwartet);
    }

    private static async Task<string> BestandAsync(HttpClient c, string komponente) =>
        string.Join(", ", Liste(await Get(c, $"{K}/{komponente}"), "bestand").Select(b => $"{S(b, "zustand")} {S(b, "menge")}"));

    /// <summary>Gilt zu jeder Zeit und für alle Mandanten: Nachgerechnet wird in SQL, nicht mit dem Programm.</summary>
    private async Task StimmigAsync()
    {
        Assert.Equal(0, await db.ZaehleAsync("""
            with b as (select komponente_id, nach_lagerort_id as ort, nach_zustand as zustand, menge from "{p}werkzeuge".buchung where nach_lagerort_id is not null
                       union all select komponente_id, von_lagerort_id, von_zustand, -menge from "{p}werkzeuge".buchung where von_lagerort_id is not null),
                 soll as (select komponente_id, ort, zustand, sum(menge) as menge from b group by 1, 2, 3 having sum(menge) <> 0),
                 ist as (select komponente_id, lagerort_id as ort, zustand, menge from "{p}werkzeuge".bestand)
            select count(*) from soll full join ist using (komponente_id, ort, zustand) where soll.menge is distinct from ist.menge
            """));
        Assert.Equal(0, await db.ZaehleAsync("""
            select count(*) from "{p}werkzeuge".komponente k where k.bestand_neu <> (select coalesce(sum(menge), 0) from "{p}werkzeuge".bestand b where b.komponente_id = k.id and b.zustand = 'Neu')
            """));
        Assert.Equal(0, await db.ZaehleAsync("""select count(*) from (select 1 from "{p}werkzeuge".exemplar where platz is not null group by mandant_nummer, arbeitsplatz, platz having count(*) > 1) x"""));
    }

    // ---- Ein Werkzeug von der Montage bis zum Zerlegen ----

    [DatenbankFact]
    public async Task Ein_Werkzeug_vom_Zusammenbau_ueber_Bruch_bis_zum_leeren_Halter()
    {
        using var c = Verwalter();
        using var werker = Werker();
        var s = await Aufbau(c);

        // Zahlendreher 152 statt 125: erst nachsehen, dann bestätigen. Der Bestand ändert sich dabei nicht.
        var falsch = Montage(s, laenge: 152m);
        var warnung = await Post(werker, H, falsch, HttpStatusCode.BadRequest);
        Assert.Single(Liste(warnung, "warnungen"));
        Assert.Contains("125", Fehler(warnung, "laengeMm"), StringComparison.Ordinal);
        Assert.Equal("Neu 5", await BestandAsync(c, s.Schneide));

        var h = await Post(werker, H, Montage(s));
        Assert.Matches("^H-[0-9]{5}$", S(h, "kennzeichen"));
        Assert.Equal(("Bereit", s.Typ, s.WagenPfad, 125.012m, 6.003m, 60m), (S(h, "zustand"), S(h, "komplettwerkzeug"), S(h, "ort"), D(h, "laengeMm"), D(h, "radiusMm"), D(h, "rest")));
        Assert.Equal(("Neu 4", "Neu 2"), (await BestandAsync(c, s.Schneide), await BestandAsync(c, s.Halter)));

        // Einsetzen für einen Arbeitsgang, Maße in der Steuerung; der Platz ist danach belegt.
        h = await Tun(werker, h, "laden", new { arbeitsplatz = s.Maschine, platz = 3, eingetragen = false, bezug = Bezug("4000003/0010") });
        Assert.Equal(("InMaschine", null, 3, false), (S(h, "zustand"), S(h, "ort"), I(h, "platz"), J(h, "eingetragen")));
        h = await Tun(werker, h, "eingetragen", new { });
        Assert.True(J(h, "eingetragen"));
        // Nachgemessen gilt der alte Eintrag nicht mehr.
        h = await Tun(werker, h, "messen", new { laengeMm = 125.02m, radiusMm = 6.001m, messquelle = "Maschine", rest = 41.5m });
        Assert.Equal((false, 41.5m, "Maschine"), (J(h, "eingetragen"), D(h, "rest"), S(h, "messquelle")));

        var zweites = await Post(werker, H, Montage(s));
        await Tun(werker, zweites, "laden", new { arbeitsplatz = s.Maschine, platz = 3 }, HttpStatusCode.Conflict);
        Assert.Contains("1 bis 4", Fehler(await Tun(werker, zweites, "laden", new { arbeitsplatz = s.Maschine, platz = 5 }, HttpStatusCode.BadRequest), "platz"), StringComparison.Ordinal);

        // Bruch während des Arbeitsgangs: Der Fräser ist weg, das Futter bleibt, das nächste gleiche wird gezeigt.
        h = await Tun(werker, h, "melden", new { grund = "Bruch", bezug = Bezug("4000003/0010") });
        Assert.Equal(("Verschlissen", 0m, S(zweites, "kennzeichen"), "Zerlegen"), (S(h, "zustand"), D(h, "rest"), S(h["naechstes"], "kennzeichen"), S(h, "vorschlag")));
        Assert.Equal([s.Halter], Liste(h, "teile").Select(t => S(t, "komponente")));
        // Fünf neue, zwei montiert: Der Bruch zählt nicht noch einmal als Verbrauch.
        Assert.Equal("Neu 3", await BestandAsync(c, s.Schneide));
        var buchung = Liste(await Get(werker, $"{K}/{s.Schneide}/buchungen"), "zeilen")[0];
        Assert.Equal(("Bruch", 1, false), (S(buchung, "art"), I(buchung, "menge"), J(buchung, "zuruecknehmbar")));
        Assert.StartsWith("4000003, Arbeitsgang 0010", S(buchung["bezug"], "text"), StringComparison.Ordinal);
        Assert.Equal("CO03 4000003", S(buchung["bezug"], "transaktion"));
        // Einsetzen geht so nicht mehr, Zerlegen schon: Das Futter kommt gebraucht zurück.
        await Tun(werker, h, "laden", new { arbeitsplatz = s.Maschine, platz = 1 }, HttpStatusCode.Conflict);
        await Tun(werker, h, "entladen", new { ziel = "Bereit", lagerortId = s.Wagen }, HttpStatusCode.Conflict);
        h = await Tun(werker, h, "entladen", new { ziel = "Zerlegen", lagerortId = s.Fach });
        Assert.Equal(("Zerlegt", null, null), (S(h, "zustand"), S(h, "komplettwerkzeug"), S(h, "arbeitsplatz")));
        Assert.Equal("Neu 1, Gebraucht 1", await BestandAsync(c, s.Halter));
        await StimmigAsync();
    }

    [DatenbankFact]
    public async Task Mehr_Rest_als_neu_erst_nach_Rueckfrage()
    {
        using var c = Verwalter();
        var s = await Aufbau(c);
        // Ein neuer Schaftfräser hat 60 min; „99.999“ hieße für jede Rüstliste „alles da“.
        var e = Montage(s);
        e["rest"] = 99_999m;
        var warnung = await Post(c, H, e, HttpStatusCode.BadRequest);
        Assert.Single(Liste(warnung, "warnungen"));
        Assert.Contains("60 min", Fehler(warnung, "rest"), StringComparison.Ordinal);
        Assert.Equal("Neu 5", await BestandAsync(c, s.Schneide));

        var h = await Post(c, H, Montage(s));
        Assert.Contains("60 min", Fehler(await Tun(c, h, "messen", new { laengeMm = 125m, radiusMm = 6m, messquelle = "Hand", rest = 61m }, HttpStatusCode.BadRequest), "rest"), StringComparison.Ordinal);
        h = await Tun(c, h, "messen", new { laengeMm = 125m, radiusMm = 6m, messquelle = "Hand", rest = 61m, bestaetigt = true });
        Assert.Equal(61m, D(h, "rest"));
        // Einmal bestätigt, fragt ein späteres Nachmessen nicht wieder.
        h = await Tun(c, h, "messen", new { laengeMm = 125.1m, radiusMm = 6m, messquelle = "Hand", rest = 61m });
        Assert.Equal(125.1m, D(h, "laengeMm"));
    }

    [DatenbankFact]
    public async Task Rueckgabe_je_nach_Reststand()
    {
        using var c = Verwalter();
        var s = await Aufbau(c, halter: 4, schneiden: 4);

        // Brauchbar: bleibt montiert und liegt wieder auf dem Wagen, der Bestand ändert sich nicht.
        var h = await Tun(c, await Post(c, H, Montage(s, "SF-" + Guid.NewGuid().ToString("N")[..6])), "laden", new { arbeitsplatz = s.Maschine, platz = 1 });
        Assert.Equal("Bereit", S(h, "vorschlag"));
        h = await Tun(c, h, "entladen", new { ziel = "Bereit", lagerortId = s.Wagen });
        Assert.Equal(("Bereit", s.WagenPfad, "Neu 3"), (S(h, "zustand"), S(h, "ort"), await BestandAsync(c, s.Schneide)));

        // Verschlissen und schleifbar: Die Schneide liegt zum Schleifen, das Futter gebraucht im Fach.
        h = await Tun(c, h, "melden", new { grund = "Verschlissen" });
        Assert.Equal("ZumSchleifen", S(h, "vorschlag"));
        await Tun(c, h, "entladen", new { ziel = "ZumSchleifen", lagerortId = s.Fach });
        Assert.Equal(("Neu 3, ZumSchleifen 1", "Neu 3, Gebraucht 1"), (await BestandAsync(c, s.Schneide), await BestandAsync(c, s.Halter)));

        // Das gebrauchte Futter reicht für das nächste; je Teil lässt sich ein eigener Platz wählen.
        var e = Montage(s);
        e["teile"]![0]!["zustand"] = "Gebraucht";
        h = await Post(c, H, e);
        h = await Tun(c, h, "entladen", new { ziel = "Schrott", lagerortId = s.Fach, teile = new[] { new { komponente = s.Halter, lagerortId = s.Wagen, zustand = "Gebraucht" } } });
        Assert.Equal(("Neu 2, ZumSchleifen 1, Schrott 1", "Neu 3, Gebraucht 1"), (await BestandAsync(c, s.Schneide), await BestandAsync(c, s.Halter)));
        Assert.Equal(s.WagenPfad, S(Liste(await Get(c, $"{K}/{s.Halter}"), "bestand")[1], "lagerort"));
        // Gebrauchtes wird nicht wieder neu, und ein leerer Halter lässt sich nicht einsetzen.
        await Tun(c, h, "laden", new { arbeitsplatz = s.Maschine, platz = 1 }, HttpStatusCode.Conflict);
        await StimmigAsync();
    }

    [DatenbankFact]
    public async Task Platten_drehen_kostet_nichts_wechseln_schon()
    {
        using var c = Verwalter();
        var s = await Aufbau(c);
        var kopf = S(await Teil(c, "HALTER", "Messerkopf", s.Fach, 1), "nummer")!;
        var platte = S(await Teil(c, "WENDESCHNEIDPLATTE", "Platte", s.Fach, 14), "nummer")!;
        // Teilkomponenten: ein Träger, fünf Platten.
        var typ = S(await Typ(c, "WENDESCHNEIDPLATTE", null, null, (kopf, 1), (platte, 5)), "nummer")!;
        var teile = new[] { new { komponente = kopf, lagerortId = s.Fach, zustand = "Neu" }, new { komponente = platte, lagerortId = s.Fach, zustand = "Neu" } };
        var h = await Post(c, H, new { schluessel = Guid.NewGuid(), komplettwerkzeug = typ, teile, lagerortId = s.Wagen });
        Assert.Equal((45m, "Neu 9"), (D(h, "rest"), await BestandAsync(c, platte)));

        h = await Tun(c, h, "messen", new { rest = 2m });
        h = await Tun(c, h, "melden", new { grund = "SchneideGedreht" });
        Assert.Equal((45m, "Neu 9"), (D(h, "rest"), await BestandAsync(c, platte)));
        h = await Tun(c, h, "melden", new { grund = "PlatteGewechselt", teile, bezug = Bezug("4000003/0010") });
        Assert.Equal((45m, "Neu 4"), (D(h, "rest"), await BestandAsync(c, platte)));
        // Schon entnommene Platten: Wie viel die noch schaffen, weiß niemand.
        h = await Tun(c, h, "melden", new { grund = "PlatteGewechselt", teile = new[] { new { komponente = platte } } });
        Assert.Equal((null, "Neu 4"), (D(h, "rest"), await BestandAsync(c, platte)));
        // Vier sind keine fünf.
        Assert.Contains("gebraucht werden 5", (await Tun(c, h, "melden", new { grund = "PlatteGewechselt", teile }, HttpStatusCode.BadRequest)).ToJsonString(), StringComparison.Ordinal);
        h = await Tun(c, h, "melden", new { grund = "Bruch" });
        Assert.Equal([kopf], Liste(h, "teile").Select(t => S(t, "komponente")));
        // Die Platte fehlt jetzt, zum Wechseln steht sie mit ihrem Platz weiter da.
        Assert.Equal((platte, 5, s.FachPfad), (S(Liste(h, "platten")[0], "komponente"), I(Liste(h, "platten")[0], "menge"), S(Liste(h, "platten")[0]["orte"]![0], "lagerort")));
        await Tun(c, h, "melden", new { grund = "SchneideGedreht" }, HttpStatusCode.Conflict);
        // Nach dem Bruch neue Platten, die schon entnommen waren: Das Werkzeug ist wieder vollständig, gebucht wird nichts.
        h = await Tun(c, h, "melden", new { grund = "PlatteGewechselt", teile = new[] { new { komponente = platte } } });
        Assert.Equal(("Bereit", 2, "Neu 4", null), (S(h, "zustand"), Liste(h, "teile").Count, await BestandAsync(c, platte), D(h, "rest")));
        await StimmigAsync();
    }

    [DatenbankFact]
    public async Task Meldung_ohne_Karte_gehoert_zum_laufenden_Arbeitsgang_der_Maschine()
    {
        using var c = Verwalter();
        using var werker = Werker();
        var s = await Aufbau(c);
        async Task<JsonNode> Eingesetzt(int platz) => await Tun(werker, await Post(werker, H, Montage(s)), "laden", new { arbeitsplatz = s.Maschine, platz });
        var (erster, zweiter) = (await Eingesetzt(1), await Eingesetzt(2));
        // Es läuft nichts: Die Meldung gilt, aber für keinen Auftrag.
        var ohne = Liste(await Tun(werker, erster, "melden", new { grund = "Verschlissen" }), "verlauf")[0];
        Assert.Null(ohne["bezug"]);

        // Arbeitsgang 0010 von 4000003 läuft an dieser Maschine.
        await db.AusfuehrenAsync($$"""
            update "{p}fertigung".arbeitsgang g set arbeitsplatz = '{{s.Maschine}}', status = 'Laeuft' from "{p}fertigung".fertigungsauftrag a where a.id = g.fertigungsauftrag_id and a.mandant_nummer = '900' and a.nummer = '4000003' and g.nummer = '0010'
            """);
        try
        {
            var mit = Liste(await Tun(werker, zweiter, "melden", new { grund = "Bruch" }), "verlauf")[0];
            Assert.StartsWith("4000003, Arbeitsgang 0010", S(mit["bezug"], "text"), StringComparison.Ordinal);
        }
        finally
        {
            await db.AusfuehrenAsync($$"""update "{p}fertigung".arbeitsgang set arbeitsplatz = '2101', status = 'Offen' where arbeitsplatz = '{{s.Maschine}}'""");
        }
    }

    [DatenbankFact]
    public async Task Nach_dem_Bruch_macht_eine_neue_Platte_das_Werkzeug_nur_ganz_wenn_nichts_anderes_fehlt()
    {
        using var c = Verwalter();
        var s = await Aufbau(c);
        var platte = S(await Teil(c, "WENDESCHNEIDPLATTE", "Platte", s.Fach, 6), "nummer")!;
        // Plattenbohrer mit Futter, zwei Platten und einem Vorbohrer, der sich nur ausgebaut wechseln lässt.
        var typ = S(await Typ(c, "WENDESCHNEIDPLATTE", null, null, (s.Halter, 1), (platte, 2), (s.Schneide, 1)), "nummer")!;
        object[] Aus(params string[] teile) => [.. teile.Select(t => new { komponente = t, lagerortId = s.Fach, zustand = "Neu" })];
        var h = await Post(c, H, new { schluessel = Guid.NewGuid(), komplettwerkzeug = typ, teile = Aus(s.Halter, platte, s.Schneide), lagerortId = s.Wagen });
        // Nur gewechselt: Der Vorbohrer steckt noch, 6 − 2 − 2 = 2 Platten.
        h = await Tun(c, h, "melden", new { grund = "PlatteGewechselt", teile = Aus(platte) });
        Assert.Equal(("Bereit", 3, "Neu 2"), (S(h, "zustand"), Liste(h, "teile").Count, await BestandAsync(c, platte)));
        h = await Tun(c, h, "melden", new { grund = "Bruch" });
        Assert.Equal([s.Halter], Liste(h, "teile").Select(t => S(t, "komponente")));
        var nein = await Tun(c, h, "melden", new { grund = "PlatteGewechselt", teile = Aus(platte) }, HttpStatusCode.Conflict);
        Assert.Contains(s.Schneide, S(nein, "detail"), StringComparison.Ordinal);
        Assert.Equal(("Verschlissen", "Neu 2"), (S(await Get(c, $"{H}/{S(h, "kennzeichen")}"), "zustand"), await BestandAsync(c, platte)));
        await StimmigAsync();
    }

    /// <summary>Drei Aufträge an 2101: 4000001 ist zuerst fällig, 4000003 danach, 4000002 zuletzt.</summary>
    [DatenbankFact]
    public async Task Ohne_Karte_zaehlen_nur_laufende_Arbeitsgaenge_auch_neben_unterbrochenen()
    {
        await db.MandantAnlegenAsync("156", demo: true);
        using var c = db.Client("156");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        using var werker = Werker("156");
        async Task<string?> Bezogen(string status1, string status2, string status3)
        {
            foreach (var (auftrag, status) in new[] { ("4000001", status1), ("4000002", status2), ("4000003", status3) })
            {
                await db.AusfuehrenAsync($$"""
                    update "{p}fertigung".fertigungsauftrag set status = 'InArbeit' where mandant_nummer = '156' and nummer = '{{auftrag}}';
                    update "{p}fertigung".arbeitsgang g set status = '{{status}}' from "{p}fertigung".fertigungsauftrag a where a.id = g.fertigungsauftrag_id and a.mandant_nummer = '156' and a.nummer = '{{auftrag}}' and g.nummer = '0010'
                    """);
            }
            return S(Liste(await Tun(werker, await Get(werker, $"{H}/H-00003"), "melden", new { grund = "SchneideGedreht" }), "verlauf")[0]["bezug"], "text");
        }

        // Zwei laufen: Wofür, weiß niemand. Der unterbrochene davor darf den zweiten nicht verdecken.
        Assert.Null(await Bezogen("Unterbrochen", "Laeuft", "Laeuft"));
        // Zwei früher fällige sind unterbrochen: Der eine laufende trägt den Verbrauch.
        Assert.StartsWith("4000002, Arbeitsgang 0010", await Bezogen("Unterbrochen", "Laeuft", "Unterbrochen"), StringComparison.Ordinal);
        // Der Arbeitsgang ist zwischendurch fertig gemeldet: Dann gilt die Meldung für keinen Auftrag.
        Assert.Null(await Bezogen("Unterbrochen", "Fertig", "Unterbrochen"));
    }

    // ---- Gleichzeitig, doppelt, zurück ----

    [DatenbankFact]
    public async Task Doppelt_gesendet_wird_einmal_gebucht()
    {
        using var c = Verwalter();
        var s = await Aufbau(c);
        var e = Montage(s, schluessel: Guid.NewGuid());
        var antworten = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ => await Post(c, H, e)));
        var h = antworten[0];
        Assert.Single(antworten.Select(a => S(a, "kennzeichen")).Distinct());
        Assert.Equal(("Neu 4", "Neu 2"), (await BestandAsync(c, s.Schneide), await BestandAsync(c, s.Halter)));

        // Dieselbe Meldung viermal zugleich, mit derselben gesehenen Version: einmal gebucht, viermal bestätigt.
        var bruch = new { schluessel = Guid.NewGuid(), version = I(h, "version"), grund = "Bruch" };
        await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ => await Post(c, $"{H}/{S(h, "kennzeichen")}/melden", bruch)));
        Assert.Equal(1, Liste(await Get(c, $"{K}/{s.Schneide}/buchungen"), "zeilen").Count(b => S(b, "art") == "Bruch"));
        // Derselbe Schlüssel für etwas anderes ist ein Irrtum.
        await Post(c, $"{H}/{S(h, "kennzeichen")}/entladen", new { bruch.schluessel, ziel = "Zerlegen", lagerortId = s.Fach }, HttpStatusCode.Conflict);
        await StimmigAsync();
    }

    [DatenbankFact]
    public async Task Gleichzeitig_reicht_der_Schrank_nur_fuer_so_viele_wie_da_sind()
    {
        using var c = Verwalter();
        var s = await Aufbau(c, halter: 3, schneiden: 5);
        var antworten = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => c.PostAsJsonAsync(U(H), Montage(s))));
        Assert.Equal((3, 5), (antworten.Count(a => a.StatusCode == HttpStatusCode.OK), antworten.Count(a => a.StatusCode == HttpStatusCode.BadRequest)));
        Assert.Equal(("Neu 2", ""), (await BestandAsync(c, s.Schneide), await BestandAsync(c, s.Halter)));
        await StimmigAsync();
    }

    [DatenbankFact]
    public async Task Zwei_wollen_denselben_Platz_oder_denselben_Halter()
    {
        using var c = Verwalter();
        var s = await Aufbau(c, halter: 6, schneiden: 6, plaetze: 6);
        var halter = new List<JsonNode>();
        for (var i = 0; i < 6; i++)
        {
            halter.Add(await Post(c, H, Montage(s)));
        }
        Task<HttpResponseMessage> Laden(JsonNode h, int platz) => c.PostAsJsonAsync(U($"{H}/{S(h, "kennzeichen")}/laden"), new { schluessel = Guid.NewGuid(), version = I(h, "version"), arbeitsplatz = s.Maschine, platz });

        // Fünf Halter, ein Platz.
        var platz = await Task.WhenAll(halter.Take(5).Select(h => Laden(h, 1)));
        Assert.Equal((1, 4), (platz.Count(a => a.IsSuccessStatusCode), platz.Count(a => a.StatusCode == HttpStatusCode.Conflict)));
        // Ein Halter, vier Plätze: Er steckt danach an genau einem.
        var einer = await Task.WhenAll(Enumerable.Range(2, 4).Select(p => Laden(halter[5], p)));
        Assert.Equal((1, 3), (einer.Count(a => a.IsSuccessStatusCode), einer.Count(a => a.StatusCode == HttpStatusCode.Conflict)));
        Assert.Equal(2, Liste(await Get(c, $"{M}/{s.Maschine}"), "belegt").Count(h => S(h, "komplettwerkzeug") == s.Typ));

        // Alles durcheinander auf zwei Maschinen: Nichts bleibt hängen, nichts steckt doppelt.
        var zweite = await MaschineAsync(6);
        var wild = await Task.WhenAll(Enumerable.Range(0, 48).Select(i => c.PostAsJsonAsync(U($"{H}/{S(halter[i % 6], "kennzeichen")}/{(i % 4 == 3 ? "entladen" : "laden")}"),
            i % 4 == 3 ? (object)new { schluessel = Guid.NewGuid(), ziel = "Bereit", lagerortId = s.Wagen } : new { schluessel = Guid.NewGuid(), arbeitsplatz = i % 2 == 0 ? s.Maschine : zweite, platz = 1 + (i % 5) })));
        Assert.All(wild, a => Assert.True((int)a.StatusCode is 200 or 400 or 409, $"{a.StatusCode}"));
        await StimmigAsync();
    }

    /// <summary>Kein Teil entsteht oder verschwindet: Was angeschafft wurde, liegt im Schrank, steckt in einem Halter oder ist gebrochen. Die Folge ist mit festem Startwert gewürfelt.</summary>
    [DatenbankFact]
    public async Task Viele_buchen_zugleich_und_jedes_Teil_ist_genau_einmal_da()
    {
        using var c = Verwalter();
        var s = await Aufbau(c, halter: 4, schneiden: 12, plaetze: 3);
        var halter = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            halter.Add(S(await Post(c, H, Montage(s)), "kennzeichen")!);
        }
        string[] wuerfe = ["laden", "laden", "entladen", "zerlegen", "melden", "zurueck", "zurueck"], ziele = ["Zerlegen", "ZumSchleifen", "Schrott"];
        var gelungen = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
        await Task.WhenAll(Enumerable.Range(0, 5).Select(async wer =>
        {
            var wuerfel = new Random(4711 + wer);
            for (var i = 0; i < 40; i++)
            {
                var kennzeichen = halter[wuerfel.Next(halter.Count)];
                var h = await Get(c, $"{H}/{kennzeichen}");
                // Leere Halter werden wieder zusammengebaut, sonst fände die Hälfte der Würfe nichts zu tun.
                var was = S(h, "zustand") == "Zerlegt" && wuerfel.Next(4) > 0 ? "montieren" : wuerfe[wuerfel.Next(wuerfe.Length)];
                var futter = S(h, "zustand") == "Zerlegt" && await BestandAsync(c, s.Halter) is var lage && lage.Contains("Gebraucht", StringComparison.Ordinal) ? "Gebraucht" : "Neu";
                var montage = Montage(s, kennzeichen);
                montage["teile"]![0]!["zustand"] = futter;
                var schluessel = Guid.NewGuid();
                var version = I(h, "version");
                using var a = was switch
                {
                    "montieren" => await c.PostAsJsonAsync(U(H), montage),
                    "laden" => await c.PostAsJsonAsync(U($"{H}/{kennzeichen}/laden"), new { schluessel, version, arbeitsplatz = s.Maschine, platz = wuerfel.Next(1, 4) }),
                    "entladen" => await c.PostAsJsonAsync(U($"{H}/{kennzeichen}/entladen"), new { schluessel, version, ziel = "Bereit", lagerortId = wuerfel.Next(2) == 0 ? s.Wagen : s.Fach }),
                    "zerlegen" => await c.PostAsJsonAsync(U($"{H}/{kennzeichen}/entladen"), new { schluessel, version, ziel = ziele[wuerfel.Next(ziele.Length)], lagerortId = s.Fach }),
                    "melden" => await c.PostAsJsonAsync(U($"{H}/{kennzeichen}/melden"), new { schluessel, version, grund = wuerfel.Next(2) == 0 ? "Bruch" : "Verschlissen" }),
                    _ => await c.PostAsJsonAsync(U($"{H}/{kennzeichen}/zuruecknehmen"), new { schluessel, bewegung = S(Liste(h, "verlauf").FirstOrDefault(b => J(b, "zuruecknehmbar")), "id") ?? Guid.NewGuid().ToString() }),
                };
                Assert.True((int)a.StatusCode is 200 or 400 or 409, $"{was}: {a.StatusCode} {await a.Content.ReadAsStringAsync()}");
                if (a.IsSuccessStatusCode)
                {
                    gelungen.AddOrUpdate(was, 1, (_, n) => n + 1);
                }
            }
        }));
        Assert.All(wuerfe.Append("montieren").Distinct(), was => Assert.True(gelungen.GetValueOrDefault(was) > 0, $"{was} ist nie gelungen: {string.Join(", ", gelungen)}"));
        Task<long> Vorhanden(string komponente) => db.ZaehleAsync($$"""
            select ((select coalesce(sum(b.menge), 0) from "{p}werkzeuge".bestand b where b.komponente_id = k.id) + (select coalesce(sum(t.menge), 0) from "{p}werkzeuge".exemplarteil t where t.komponente_id = k.id)
                    + (select coalesce(sum(case when x.storno_zu_id is null then x.menge else -x.menge end), 0) from "{p}werkzeuge".buchung x where x.komponente_id = k.id and x.art = 'Bruch'))::bigint
            from "{p}werkzeuge".komponente k where k.mandant_nummer = '900' and k.nummer = '{{komponente}}'
            """);
        Assert.Equal((4, 12), (await Vorhanden(s.Halter), await Vorhanden(s.Schneide)));
        await StimmigAsync();
    }

    [DatenbankFact]
    public async Task Zuruecknehmen_stellt_Halter_und_Bestand_wieder_her()
    {
        using var c = Verwalter();
        using var werker = Werker();
        using var anderer = Werker();
        anderer.DefaultRequestHeaders.Add(TestAnmeldung.NameKopf, "zweite.person");
        var s = await Aufbau(c);
        static string Letzte(JsonNode h) => S(Liste(h, "verlauf").First(b => S(b, "art") != "Zurueckgenommen" && !J(b, "zurueckgenommen")), "id")!;
        async Task<JsonNode> Zurueck(HttpClient x, JsonNode h, HttpStatusCode erwartet = HttpStatusCode.OK, string? bewegung = null, Guid? schluessel = null) =>
            await Post(x, $"{H}/{S(h, "kennzeichen")}/zuruecknehmen", new { schluessel = schluessel ?? Guid.NewGuid(), bewegung = bewegung ?? Letzte(h) }, erwartet);

        var h = await Tun(werker, await Post(werker, H, Montage(s)), "laden", new { arbeitsplatz = s.Maschine, platz = 2, eingetragen = true });
        var gebrochen = await Tun(werker, h, "melden", new { grund = "Bruch" });
        // Wer es nicht war, sieht keinen Namen und nimmt nichts zurück.
        var fremd = await Get(anderer, $"{H}/{S(h, "kennzeichen")}");
        Assert.All(Liste(fremd, "verlauf"), b => Assert.Equal((null, false), (S(b, "person"), J(b, "zuruecknehmbar"))));
        await Zurueck(anderer, gebrochen, HttpStatusCode.Forbidden);
        // Nur die letzte: Die Montage liegt weiter zurück.
        await Zurueck(werker, gebrochen, HttpStatusCode.Conflict, S(Liste(gebrochen, "verlauf")[^1], "id"));

        // Zweimal zugleich zurückgenommen gilt einmal.
        var schluessel = Guid.NewGuid();
        var bruch = Letzte(gebrochen);
        var beide = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ => await Zurueck(werker, gebrochen, bewegung: bruch, schluessel: schluessel)));
        h = beide[0];
        Assert.Equal(("InMaschine", 2, true, 60m, 2), (S(h, "zustand"), I(h, "platz"), J(h, "eingetragen"), D(h, "rest"), Liste(h, "teile").Count));
        await Zurueck(werker, gebrochen, HttpStatusCode.Conflict, bruch);

        // Weiter zurück bis zum leeren Halter; das zerlegte Werkzeug entsteht dabei wieder.
        h = await Tun(werker, h, "entladen", new { ziel = "Schrott", lagerortId = s.Fach });
        Assert.Equal("Neu 4, Schrott 1", await BestandAsync(c, s.Schneide));
        h = await Zurueck(werker, h);
        Assert.Equal(("InMaschine", 2, "Neu 4"), (S(h, "zustand"), I(h, "platz"), await BestandAsync(c, s.Schneide)));
        h = await Zurueck(werker, h);
        Assert.Equal(("Bereit", s.WagenPfad), (S(h, "zustand"), S(h, "ort")));
        h = await Zurueck(werker, h);
        Assert.Equal(("Zerlegt", "Neu 5", "Neu 3"), (S(h, "zustand"), await BestandAsync(c, s.Schneide), await BestandAsync(c, s.Halter)));
        Assert.DoesNotContain(Liste(h, "verlauf"), b => J(b, "zuruecknehmbar"));
        await StimmigAsync();
    }

    [DatenbankFact]
    public async Task Zuruecknehmen_geht_nicht_wenn_Platz_oder_Schrank_sich_geaendert_haben()
    {
        using var c = Verwalter();
        var s = await Aufbau(c);
        async Task<JsonNode> Zurueck(JsonNode h, HttpStatusCode erwartet) => await Post(c, $"{H}/{S(h, "kennzeichen")}/zuruecknehmen", new { schluessel = Guid.NewGuid(), bewegung = S(Liste(h, "verlauf")[0], "id") }, erwartet);

        // Der alte Magazinplatz ist inzwischen neu belegt.
        var erster = await Tun(c, await Post(c, H, Montage(s)), "laden", new { arbeitsplatz = s.Maschine, platz = 1 });
        erster = await Tun(c, erster, "entladen", new { ziel = "Bereit", lagerortId = s.Wagen });
        await Tun(c, await Post(c, H, Montage(s)), "laden", new { arbeitsplatz = s.Maschine, platz = 1 });
        Assert.Contains("Platz 1", S(await Zurueck(erster, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        // Nach dem Zählen gilt der gezählte Bestand.
        erster = await Tun(c, erster, "entladen", new { ziel = "Zerlegen", lagerortId = s.Fach });
        await Post(c, $"{K}/{s.Schneide}/buchungen", new { schluessel = Guid.NewGuid(), art = "Korrektur", menge = 0, nachLagerortId = s.Fach, nachZustand = "Gebraucht" });
        Assert.Contains("gezählt", S(await Zurueck(erster, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        // Das Futter aus dem zerlegten Werkzeug steckt inzwischen in einem anderen.
        var zweiter = await Tun(c, await Post(c, H, Montage(s)), "entladen", new { ziel = "Schrott", lagerortId = s.Wagen });
        var wieder = Montage(s);
        (wieder["teile"]![0]!["zustand"], wieder["teile"]![0]!["lagerortId"]) = ("Gebraucht", s.Wagen);
        await Post(c, H, wieder);
        Assert.Contains($"{s.Halter} liegt nicht mehr dort", S(await Zurueck(zweiter, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        // Eine Buchung am Halter lässt sich nicht einzeln an der Komponente zurücknehmen.
        var einzeln = Liste(await Get(c, $"{K}/{s.Halter}/buchungen"), "zeilen")[0];
        await Post(c, $"{K}/{s.Halter}/buchungen/{S(einzeln, "id")}/zuruecknehmen", new { schluessel = Guid.NewGuid() }, HttpStatusCode.Conflict);
        await StimmigAsync();
    }

    // ---- Rüstliste ----

    /// <summary>
    /// Demoauftrag 4000003: 102 Stück an 2101, Werkzeugliste nach Maschine und Programm. T-30001: 102 × 1,2 = 122,4 min, Rest 20 → 102,4 offen, je Schneide 45 min → 2,28 → 3 fehlen. T-30002: 102 × 0,3 = 30,6 min, steckt nicht → 1 fehlt.
    /// Magazin 12 Plätze, einer belegt → 11 frei, nichts zu entladen.
    /// </summary>
    [DatenbankFact]
    public async Task Ruestliste_zeigt_was_fehlt_und_nimmt_Abweichungen_auf()
    {
        await db.MandantAnlegenAsync("151", demo: true);
        using var c = db.Client("151");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        using var werker = Werker("151");

        var l = await Get(werker, $"{R}?code=FA4000003-01&arbeitsplatz=2101");
        Assert.Equal(("WL-00003", 102, 12, 11, 4, 0), (S(l, "liste"), I(l, "stueck"), I(l, "plaetze"), I(l, "frei"), I(l, "fehlen"), I(l, "entladen")));
        Assert.Equal("O2041", S(l, "programm"));
        var (schruppen, schlichten) = (Liste(l, "zeilen")[0], Liste(l, "zeilen")[1]);
        Assert.Equal(("T-30001", "ReichtNicht", 3, 122.4m, 20m, 102.4m), (S(schruppen, "komplettwerkzeug"), S(schruppen, "lage"), I(schruppen, "fehlen"), D(schruppen, "bedarf"), D(schruppen, "rest"), D(schruppen, "offen")));
        Assert.Equal(["H-00003"], Liste(schruppen, "steckt").Select(h => S(h, "kennzeichen")));
        // An 2101 läuft sonst nichts: kein Hinweis auf einen anderen Auftrag.
        Assert.DoesNotContain("läuft noch", l["hinweise"]!.ToString(), StringComparison.Ordinal);
        // Zwei Drehhalter im Schrank, 42 Platten: Der Halter entscheidet.
        Assert.Equal(2, I(schruppen, "montierbar"));
        Assert.Equal(("T-30002", "Fehlt", 1, 2), (S(schlichten, "komplettwerkzeug"), S(schlichten, "lage"), I(schlichten, "fehlen"), I(schlichten, "platzVorschlag")));
        Assert.Equal(("H-00004", "Werkzeugwagen 1"), (S(Liste(schlichten, "bereit")[0], "kennzeichen"), S(Liste(schlichten, "bereit")[0], "ort")));
        var schluessel = S(l, "schluessel")!;
        Assert.StartsWith("4000003/", schluessel, StringComparison.Ordinal);
        Assert.Contains(schluessel, (await Get(werker, $"{R}/vorrat?arbeitsplatz=2101")).AsArray().Select(v => S(v, "code")));

        // Eingesetzt: Das zum Schlichten steckt, für das Schruppen kommt ein anderes.
        var h4 = await Get(werker, $"{H}/H-00004");
        await Tun(werker, h4, "laden", new { arbeitsplatz = "2101", platz = 4, eingetragen = true, statt = "T-30001", stattFuer = schluessel, bezug = l["auftrag"]!["bezug"] });
        l = await Get(werker, $"{R}?code=4000003&arbeitsplatz=2101");
        // Rest 20 + 45 = 65 → 57,4 offen → 2; Schlichten fehlt weiter.
        Assert.Equal((2, 57.4m, "Fehlt"), (I(Liste(l, "zeilen")[0], "fehlen"), D(Liste(l, "zeilen")[0], "offen"), S(Liste(l, "zeilen")[1], "lage")));
        var abweichung = Assert.Single(Liste(l, "abweichungen"));
        Assert.Equal(("H-00004", "T-30001", "T-30002"), (S(abweichung, "kennzeichen"), S(abweichung, "statt"), S(abweichung, "genommen")));

        // Zweimal „Vorschlag an die AV“: eine Aufgabe, danach fragt niemand mehr.
        for (var i = 0; i < 2; i++)
        {
            await Post(werker, $"{R}/fertig", new { schluessel, arbeitsplatz = "2101", liste = "WL-00003", vorschlagen = true }, HttpStatusCode.NoContent);
        }
        Assert.Empty(Liste(await Get(werker, $"{R}?code=4000003&arbeitsplatz=2101"), "abweichungen"));
        Assert.Equal(1, await db.ZaehleAsync("""select count(*) from "{p}vorgang".aufgabe where mandant_nummer = '151' and typ = 'werkzeuge.liste.vorschlag' and objektschluessel = 'WL-00003' and text like '%4000003%T-30002 statt T-30001%'"""));

        // Ohne Karte: Liste und Stückzahl. 25 × 1,2 = 30 min.
        var hand = await Get(werker, $"{R}?liste=WL-00003&stueck=25");
        Assert.Equal((30m, "2101", 25), (D(Liste(hand, "zeilen")[0], "bedarf"), S(hand, "arbeitsplatz"), I(hand, "stueck")));
        await Get(werker, $"{R}?liste=WL-00002", HttpStatusCode.NotFound);
        await Get(werker, $"{R}?code=4999999", HttpStatusCode.NotFound);
        await Get(werker, R, HttpStatusCode.BadRequest);
        await Get(werker, $"{R}?liste=WL-00003&stueck=0", HttpStatusCode.BadRequest);

        // Dieselbe Rechnung über den Vertrag.
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "151", "Test");
        var netto = await scope.ServiceProvider.GetRequiredService<IWerkzeugAuskunft>().NettobedarfAsync("2101", "WL-00003", 1, 102);
        Assert.Equal((3, 12, 10, 0), (netto!.Fehlen, netto.Plaetze, netto.Frei, netto.Entladen));
        await StimmigAsync();
    }

    /// <summary>Setzt Auftrag und Arbeitsgang 0010 im Demomandanten auf einen Stand.</summary>
    private Task GangAsync(string mandant, string auftrag, string gang, string status = "InArbeit") => db.AusfuehrenAsync($$"""
        update "{p}fertigung".fertigungsauftrag set status = '{{status}}' where mandant_nummer = '{{mandant}}' and nummer = '{{auftrag}}';
        update "{p}fertigung".arbeitsgang g set status = '{{gang}}' from "{p}fertigung".fertigungsauftrag a where a.id = g.fertigungsauftrag_id and a.mandant_nummer = '{{mandant}}' and a.nummer = '{{auftrag}}' and g.nummer = '0010'
        """);

    [DatenbankFact]
    public async Task Ruestliste_nennt_was_an_der_Maschine_noch_laeuft()
    {
        await db.MandantAnlegenAsync("157", demo: true);
        using var c = db.Client("157");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        using var werker = Werker("157");
        async Task<List<string>> Laufend(string frage) => [.. (await Get(werker, $"{R}?{frage}"))["hinweise"]!.AsArray().Select(h => h!.ToString()).Where(h => h.Contains("vom Rest nicht abgezogen", StringComparison.Ordinal))];

        await GangAsync("157", "4000001", "Laeuft");
        Assert.Equal(["An 2101 läuft noch 4000001/0010. Was dieser Auftrag bis zum Ende verbraucht, ist vom Rest nicht abgezogen."], await Laufend("code=4000003/0010"));
        // Auch ohne Karte, nur nach Liste.
        Assert.Single(await Laufend("liste=WL-00003&stueck=5"));
        await GangAsync("157", "4000002", "Laeuft");
        Assert.Contains("An 2101 laufen noch 4000001/0010, 4000002/0010.", Assert.Single(await Laufend("code=4000003/0010")), StringComparison.Ordinal);

        // Er selbst läuft: Dafür wird ja gerüstet. Unterbrochenes verbraucht gerade nichts.
        await GangAsync("157", "4000001", "Unterbrochen");
        await GangAsync("157", "4000002", "Offen");
        await GangAsync("157", "4000003", "Laeuft");
        Assert.Empty(await Laufend("code=4000003/0010"));
    }

    [DatenbankFact]
    public async Task Haltegrund_steht_nur_fuer_den_der_den_Auftrag_sehen_darf()
    {
        await db.MandantAnlegenAsync("158", demo: true);
        using var c = db.Client("158");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        var auftrag = await Get(c, "/api/fertigung/auftraege/4000003");
        await Post(c, "/api/fertigung/auftraege/4000003/halt", new { version = I(auftrag, "version"), grund = "Reklamation Beispielkunde" });
        using var werker = Werker("158");
        using var verwalter = Verwalter("158");

        var liste = await Get(werker, $"{R}?code=4000003/0010");
        Assert.Contains("Reklamation Beispielkunde", S(liste["auftrag"], "halt"), StringComparison.Ordinal);
        // Der Grund steht einmal da, nicht noch einmal unter den Hinweisen.
        Assert.DoesNotContain("Reklamation", string.Join(' ', liste["hinweise"]!.AsArray()), StringComparison.Ordinal);

        liste = await Get(verwalter, $"{R}?code=4000003/0010");
        Assert.Equal("Der Auftrag ist auf Halt.", S(liste["auftrag"], "halt"));
        Assert.DoesNotContain("Reklamation", liste.ToJsonString(), StringComparison.Ordinal);
        var vorrat = await Get(verwalter, $"{R}/vorrat?arbeitsplatz=2101");
        Assert.True(J(vorrat.AsArray().Single(v => S(v, "auftrag") == "4000003"), "halt"));
        Assert.DoesNotContain("Reklamation", vorrat.ToJsonString(), StringComparison.Ordinal);
    }

    /// <summary>Die Karte steht in WZ31 noch da, der Arbeitsgang ist längst fertig: Keine Buchung geht ungefragt auf ihn.</summary>
    [DatenbankFact]
    public async Task Auf_einen_beendeten_Arbeitsgang_wird_erst_nach_Rueckfrage_gebucht()
    {
        await db.MandantAnlegenAsync("159", demo: true);
        using var c = db.Client("159");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        using var werker = Werker("159");
        object Auf(bool? trotzEnde = null) => trotzEnde is null ? Bezug("4000003/0010") : new { modul = "fertigung", objektart = "Arbeitsgang", schluessel = "4000003/0010", trotzEnde };
        var fach = Liste(await Get(werker, $"{K}/WK-000005"), "bestand")[0];
        object Bruch(Guid schluessel, object bezug) => new { schluessel, art = "Bruch", menge = 1, vonLagerortId = S(fach, "lagerortId"), vonZustand = S(fach, "zustand"), bezug };
        static void Gefragt(JsonNode n)
        {
            Assert.Equal(("beendet", "Fertigungsauftrag 4000003, Arbeitsgang 0010 Drehen"), (S(n["warnungen"]![0], "art"), S(n["warnungen"]![0], "beleg")));
        }

        // Solange er offen ist, fragt niemand.
        var schluessel = Guid.NewGuid();
        await Post(werker, $"{K}/WK-000005/buchungen", Bruch(schluessel, Auf()));
        var bestand = await BestandAsync(c, "WK-000005");
        var h3 = await Get(werker, $"{H}/H-00003");

        await GangAsync("159", "4000003", "Fertig");
        // Dieselbe Buchung noch einmal, weil die Antwort ausblieb: Sie ist schon da.
        await Post(werker, $"{K}/WK-000005/buchungen", Bruch(schluessel, Auf()));
        Gefragt(await Post(werker, $"{K}/WK-000005/buchungen", Bruch(Guid.NewGuid(), Auf()), HttpStatusCode.BadRequest));
        Gefragt(await Tun(werker, h3, "melden", new { grund = "SchneideGedreht", bezug = Auf() }, HttpStatusCode.BadRequest));
        Assert.Equal((bestand, I(h3, "version")), (await BestandAsync(c, "WK-000005"), I(await Get(werker, $"{H}/H-00003"), "version")));

        // Bestätigt gilt sie, und sie steht am Auftrag. Zurücknehmen fragt nicht noch einmal.
        await Post(werker, $"{K}/WK-000005/buchungen", Bruch(Guid.NewGuid(), Auf(true)));
        Assert.NotEqual(bestand, await BestandAsync(c, "WK-000005"));
        var gedreht = Liste(await Tun(werker, h3, "melden", new { grund = "SchneideGedreht", bezug = Auf(true) }), "verlauf")[0];
        Assert.StartsWith("4000003, Arbeitsgang 0010", S(gedreht["bezug"], "text"), StringComparison.Ordinal);
        await Post(werker, $"{H}/H-00003/zuruecknehmen", new { schluessel = Guid.NewGuid(), bewegung = S(gedreht, "id") });

        // Abgebrochen zählt der ganze Auftrag, auch wenn der Arbeitsgang noch offen war.
        await GangAsync("159", "4000003", "Offen", "Abgebrochen");
        Gefragt(await Tun(werker, await Get(werker, $"{H}/H-00003"), "melden", new { grund = "SchneideGedreht", bezug = Auf() }, HttpStatusCode.BadRequest));

        // Entladen und Zerlegen verbrauchen nichts und gehören ans Ende eines Auftrags: ohne Rückfrage.
        var draussen = await Tun(werker, await Get(werker, $"{H}/H-00003"), "entladen", new { ziel = "Bereit", lagerortId = S(fach, "lagerortId"), bezug = Auf() });
        await Tun(werker, draussen, "entladen", new { ziel = "Zerlegen", lagerortId = S(fach, "lagerortId"), bezug = Auf() });
    }

    [DatenbankFact]
    public async Task Ruestliste_sagt_nicht_dass_es_reicht_wenn_das_niemand_weiss()
    {
        using var c = Verwalter();
        var s = await Aufbau(c);
        // Zwei Plätze für dasselbe Werkzeug; nur eine Zeile nennt den Eingriff. 10 × 2,4 = 24 min, eine Schneide hält 60.
        object Zeile(string platz, decimal? eingriff) => new { platz, komplettwerkzeug = s.Typ, eingriffJeTeil = eingriff };
        var liste = await Post(c, $"{Api}/listen", new { version = 0, arbeitsplatz = s.Maschine, programm = "R" + s.Maschine, zeilen = new[] { Zeile("1", 2.4m), Zeile("2", null) } }, HttpStatusCode.Created);
        await Post(c, $"{Api}/listen/{S(liste, "nummer")}/1/freigeben", new { version = I(liste, "version") });
        List<JsonNode> halter = [];
        foreach (var platz in new[] { 1, 2 })
        {
            halter.Add(await Tun(c, await Post(c, H, Montage(s)), "laden", new { arbeitsplatz = s.Maschine, platz }));
        }
        async Task<(string? Lage, int Fehlen, decimal? Uebrig, string Hinweise)> Stand()
        {
            var l = await Get(c, $"{R}?liste={S(liste, "nummer")}&stueck=10");
            var z = Assert.Single(Liste(l, "zeilen"));
            return (S(z, "lage"), I(z, "fehlen"), D(z, "rest"), string.Join(' ', l["hinweise"]!.AsArray().Select(x => x!.ToString())));
        }
        async Task Rest(decimal? rest) => halter[1] = await Tun(c, halter[1], "messen", new { laengeMm = 125.012m, radiusMm = 6.003m, rest });

        var stand = await Stand();
        Assert.Equal(("Steckt", 0, 120m), (stand.Lage, stand.Fehlen, stand.Uebrig));
        Assert.Contains($"{s.Typ}: Nicht jede Zeile", stand.Hinweise, StringComparison.Ordinal);
        await Rest(null);
        stand = await Stand();
        Assert.Equal(("RestUnbekannt", 0, null), (stand.Lage, stand.Fehlen, stand.Uebrig));
        // Statt des zweiten steckt ein Bohrer mit 20 m Rest: Meter sagen nichts über Minuten.
        var bohrer = S(await Teil(c, "BOHRER", "Bohrer", s.Fach, 1), "nummer")!;
        var bohrtyp = S(await Typ(c, "BOHRER", null, null, (bohrer, 1)), "nummer")!;
        var ersatz = await Post(c, H, new { schluessel = Guid.NewGuid(), komplettwerkzeug = bohrtyp, teile = new[] { new { komponente = bohrer, lagerortId = s.Fach, zustand = "Neu" } }, lagerortId = s.Wagen, rest = 20m });
        await Tun(c, halter[1], "entladen", new { ziel = "Bereit", lagerortId = s.Wagen });
        ersatz = await Tun(c, ersatz, "laden", new { arbeitsplatz = s.Maschine, platz = 2, statt = s.Typ, stattFuer = S(liste, "nummer") });
        stand = await Stand();
        Assert.Equal(("RestUnbekannt", 0, null), (stand.Lage, stand.Fehlen, stand.Uebrig));
        await Tun(c, ersatz, "entladen", new { ziel = "Bereit", lagerortId = s.Wagen });
        halter[1] = await Tun(c, await Get(c, $"{H}/{S(halter[1], "kennzeichen")}"), "laden", new { arbeitsplatz = s.Maschine, platz = 2 });
        // Leer gefahren: 60 reichen zwar für 24, aber auf dem zweiten Platz steckt nichts Brauchbares.
        await Rest(0m);
        stand = await Stand();
        Assert.Equal(("ReichtNicht", 1, 60m), (stand.Lage, stand.Fehlen, stand.Uebrig));
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        var netto = await scope.ServiceProvider.GetRequiredService<IWerkzeugAuskunft>().NettobedarfAsync(s.Maschine, S(liste, "nummer")!, 1, 10);
        Assert.Equal((1, 1), (netto!.Zeilen[0].Fehlen, netto.Zeilen[0].Steckt));
    }

    [DatenbankFact]
    public async Task Ruestliste_baut_aus_neuen_Schneiden_nicht_aus_gebrauchten()
    {
        using var c = Verwalter();
        var s = await Aufbau(c, halter: 3, schneiden: 1);
        var liste = await Post(c, $"{Api}/listen", new { version = 0, arbeitsplatz = s.Maschine, programm = "R" + s.Maschine, zeilen = new[] { new { platz = "1", komplettwerkzeug = s.Typ, eingriffJeTeil = 2.4m } } }, HttpStatusCode.Created);
        await Post(c, $"{Api}/listen/{S(liste, "nummer")}/1/freigeben", new { version = I(liste, "version") });
        async Task<int> Montierbar() => I(Assert.Single(Liste(await Get(c, $"{R}?liste={S(liste, "nummer")}&stueck=10"), "zeilen")), "montierbar");
        Assert.Equal(1, await Montierbar());
        // Der einzige Fräser kommt gebraucht zurück: Drei Futter helfen dann nichts.
        await Tun(c, await Post(c, H, Montage(s)), "entladen", new { ziel = "Zerlegen", lagerortId = s.Fach });
        Assert.Equal(("Gebraucht 1", "Gebraucht 1, Neu 2"), (await BestandAsync(c, s.Schneide), string.Join(", ", (await BestandAsync(c, s.Halter)).Split(", ").Order(StringComparer.Ordinal))));
        Assert.Equal(0, await Montierbar());
    }

    [DatenbankFact]
    public async Task Ruestliste_mit_gesperrtem_Werkzeug_vollem_Magazin_und_leerem_Magazin()
    {
        await db.MandantAnlegenAsync("152", demo: true);
        using var c = db.Client("152");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        // 2201: Platz 3 T-20002, wie weit der Gewindebohrer noch reicht, weiß niemand.
        var unklar = Liste(await Get(c, $"{R}?liste=WL-00001&stueck=5"), "zeilen")[2];
        Assert.Equal(("T-20002", "RestUnbekannt", 0), (S(unklar, "komplettwerkzeug"), S(unklar, "lage"), I(unklar, "fehlen")));
        await Tun(c, await Get(c, $"{H}/H-00006"), "entladen", new { ziel = "Zerlegen", lagerortId = S((await Get(c, $"{Api}/lagerorte")).AsArray().Single(o => S(o, "pfad") == "Werkzeugwagen 1"), "id") });
        // Platz 1 T-10001 mit 35 min, Platz 2 T-20001 verschlissen. 80 Stück: 192 min → 157 offen → 3; Bohrer 7,04 m → verschlissen zählt nicht → 1; Gewindebohrer → 1.
        await Put(c, $"{M}/2201", new { version = 1, plaetze = 3 });
        var l = await Get(c, $"{R}?liste=WL-00001&stueck=80");
        Assert.Equal((5, 1, 4), (I(l, "fehlen"), I(l, "frei"), I(l, "entladen")));
        Assert.Equal([3, 1, 1], Liste(l, "zeilen").Select(z => I(z, "fehlen")));
        // Hergeben lässt sich nur das verschlissene; T-10001 braucht der Auftrag selbst.
        Assert.Equal(["H-00005"], Liste(l, "vorschlag").Select(h => S(h, "kennzeichen")));

        // Gesperrt zählt nicht als vorhanden und lässt sich nicht bauen: 192 / 60 = 3,2 → 4.
        var typ = await Get(c, $"{T}/T-10001");
        typ["gesperrt"] = true;
        typ["maschinen"] = new JsonArray("2201");
        await Put(c, $"{T}/T-10001", typ);
        var z = Liste(await Get(c, $"{R}?liste=WL-00001&stueck=80"), "zeilen")[0];
        Assert.Equal((true, "Fehlt", 4, 0), (J(z, "gesperrt"), S(z, "lage"), I(z, "fehlen"), I(z, "montierbar")));
        await Tun(c, await Get(c, $"{H}/H-00002"), "laden", new { arbeitsplatz = "2201", platz = 3 }, HttpStatusCode.Conflict);

        // Leeres Magazin, und ohne Magazin steht dabei, was fehlt.
        foreach (var kennzeichen in new[] { "H-00001", "H-00005" })
        {
            var ort = S((await Get(c, $"{Api}/lagerorte")).AsArray().Single(o => S(o, "pfad") == "Werkzeugwagen 1"), "id");
            await Tun(c, await Get(c, $"{H}/{kennzeichen}"), "entladen", new { ziel = "Zerlegen", lagerortId = ort });
        }
        l = await Get(c, $"{R}?liste=WL-00001&stueck=80");
        Assert.Equal((6, 3, 3), (I(l, "fehlen"), I(l, "frei"), I(l, "entladen")));
        Assert.Empty(Liste(l, "vorschlag"));
        await Put(c, $"{M}/2201", new { version = 2, plaetze = 0 });
        l = await Get(c, $"{R}?liste=WL-00001&stueck=80");
        Assert.Contains("WZ27", l["hinweise"]!.ToJsonString(), StringComparison.Ordinal);
        await StimmigAsync();

        // Danach lässt sich der Demomandant wieder zurücksetzen, auch mit Verlauf und Rücknahmen.
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        Assert.Equal(6, I(await Get(c, H), "treffer"));
    }

    // ---- Schutz, Rechte, Mandant ----

    [DatenbankFact]
    public async Task Was_montiert_ist_laesst_sich_nicht_loeschen_sperren_oder_wegkuerzen()
    {
        using var c = Verwalter();
        var s = await Aufbau(c);
        // Alles schon entnommen: Nur der Halter hält die Teile, es gibt keine Buchung.
        var kopf = S(await Teil(c, "HALTER", "Futter ohne Buchung", s.Fach, 0), "nummer")!;
        var typ = S(await Typ(c, "SCHAFTFRAESER", null, null, (kopf, 1)), "nummer")!;
        var h = await Post(c, H, new { schluessel = Guid.NewGuid(), komplettwerkzeug = typ, teile = new[] { new { komponente = kopf } }, lagerortId = s.Wagen });
        var t = await Get(c, $"{T}/{typ}");
        await Lies(await c.DeleteAsync(U($"{T}/{typ}?version={I(t, "version")}")), HttpStatusCode.Conflict);
        var ort = (await Get(c, $"{Api}/lagerorte")).AsArray().Single(o => S(o, "id") == s.Wagen.ToString())!;
        Assert.Contains(S(h, "kennzeichen")!, S(await Put(c, $"{Api}/lagerorte/{s.Wagen}", new { version = I(ort, "version"), art = "Fach", bezeichnung = S(ort, "bezeichnung"), gesperrt = true }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Lies(await c.DeleteAsync(U($"{Api}/lagerorte/{s.Wagen}?version={I(ort, "version")}")), HttpStatusCode.Conflict);
        await Tun(c, h, "laden", new { arbeitsplatz = s.Maschine, platz = 4 });
        var m = await Get(c, $"{M}/{s.Maschine}");
        Assert.Contains("Platz 4", S(await Put(c, $"{M}/{s.Maschine}", new { version = I(m, "version"), plaetze = 3 }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Put(c, $"{M}/{s.Maschine}", new { version = I(m, "version") + 7, plaetze = 9 }, HttpStatusCode.Conflict);
        await Put(c, $"{M}/9999", new { version = 0, plaetze = 9 }, HttpStatusCode.NotFound);
    }

    [DatenbankFact]
    public async Task Rechte_Preise_und_Mandanten()
    {
        using var c = Verwalter();
        using var werker = Werker();
        using var leser = db.Factory.Als(Systemrollen.NurLesen);
        var s = await Aufbau(c);
        var h = await Post(werker, H, Montage(s));
        var url = $"{H}/{S(h, "kennzeichen")}";

        // Preis und Lieferant stehen an den Teilen, aber in keiner Antwort rund ums Rüsten – auch nicht für den, der sie sonst sieht.
        foreach (var x in new[] { werker, c })
        {
            foreach (var pfad in new[] { url, H, M, $"{M}/{s.Maschine}", $"{R}?liste=WL-00001&stueck=5", $"{R}/vorrat?arbeitsplatz=2101" })
            {
                var text = (await Get(x, pfad)).ToJsonString();
                Assert.False(text.Contains("Euro", StringComparison.OrdinalIgnoreCase) || text.Contains("lieferant", StringComparison.OrdinalIgnoreCase) || text.Contains("Geheimer", StringComparison.Ordinal) || text.Contains("77.31", StringComparison.Ordinal), $"{pfad}: {text}");
            }
        }
        // Der Rüstvorrat nennt weder Kunde noch Vorgabezeit.
        Assert.DoesNotContain("kunde", (await Get(werker, $"{R}/vorrat?arbeitsplatz=2101")).ToJsonString(), StringComparison.OrdinalIgnoreCase);

        await Get(leser, url);
        await Get(leser, $"{R}?liste=WL-00001&stueck=5", HttpStatusCode.Forbidden);
        await Post(leser, H, Montage(s), HttpStatusCode.Forbidden);
        await Tun(leser, h, "melden", new { grund = "Bruch" }, HttpStatusCode.Forbidden);
        var m = await Get(werker, $"{M}/{s.Maschine}");
        await Put(werker, $"{M}/{s.Maschine}", new { version = I(m, "version"), plaetze = 9 }, HttpStatusCode.Forbidden);

        await db.MandantAnlegenAsync("153");
        using var fremd = db.Client("153");
        Assert.Empty(Liste(await Get(fremd, H), "zeilen"));
        Assert.Empty((await Get(fremd, M)).AsArray());
        await Get(fremd, url, HttpStatusCode.NotFound);
        await Tun(fremd, h, "melden", new { grund = "Bruch" }, HttpStatusCode.NotFound);
        await Post(fremd, H, Montage(s, S(h, "kennzeichen")), HttpStatusCode.BadRequest);
        await Get(fremd, $"{R}?liste=WL-00001&stueck=5", HttpStatusCode.NotFound);
        Assert.Equal("Bereit", S(await Get(c, url), "zustand"));

        // Scan im Befehlsfeld und Etikett.
        Assert.Contains($"WZ31 {S(h, "kennzeichen")}", (await Get(werker, $"/api/system/nummern?nummer=wh{S(h, "kennzeichen")}")).ToJsonString(), StringComparison.Ordinal);
        using var pdf = PdfDocument.Open(await werker.GetByteArrayAsync(U($"{H}/etiketten.pdf?nummern={S(h, "kennzeichen")}")));
        var etikett = string.Join(' ', pdf.GetPage(1).GetWords().Select(w => w.Text));
        Assert.Contains(S(h, "kennzeichen")!, etikett, StringComparison.Ordinal);
        // Morgen steckt ein anderes Werkzeug mit anderen Maßen im Halter: Ein alter Wert vom Etikett käme sonst in die Steuerung.
        Assert.DoesNotContain(s.Typ, etikett, StringComparison.Ordinal);
        Assert.DoesNotContain("125,012", etikett, StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Nach_einem_Bruch_prueft_die_Arbeitsvorbereitung_bis_zur_Ruecknahme()
    {
        await db.MandantAnlegenAsync("154", demo: true);
        using var c = db.Client("154");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        async Task<long> Offen()
        {
            await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);
            return await db.ZaehleAsync("""select count(*) from "{p}vorgang".aufgabe where mandant_nummer = '154' and typ = 'werkzeuge.bruch.pruefen' and objektschluessel = 'H-00001' and status in ('Offen', 'InArbeit') and text like 'T-10001 ist am%2201, Platz 1%'""");
        }
        Assert.Equal(0, await Offen());
        var h = await Tun(c, await Get(c, $"{H}/H-00001"), "melden", new { grund = "Bruch" });
        Assert.Equal(1, await Offen());
        Assert.Equal(1, await Offen());
        await Post(c, $"{H}/H-00001/zuruecknehmen", new { schluessel = Guid.NewGuid(), bewegung = S(Liste(h, "verlauf")[0], "id") });
        Assert.Equal(0, await Offen());
    }

    // ---- Migration ----

    [DatenbankFact]
    public async Task Migration_behaelt_Bestand_Buchungen_und_Listen_der_ersten_Stufe()
    {
        var q = db.Praefix + "w1_";
        string Q(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Werkzeugverwalter);
        var typ = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == "TwErp.Werkzeuge").GetType("TwErp.Werkzeuge.Persistenz.WerkzeugeDbContext", throwOnError: true)!;
        // Alles aus den Tabellen der ersten Stufe, als ein Prüfwert.
        string Abbild(string tabelle) => Q($"select hashtext(coalesce(string_agg(x::text, '|' order by x.id), '')) + count(*) from (select {(tabelle == "buchung" ? "id, komponente_id, schluessel, art, menge, von_lagerort_id, nach_lagerort_id, verbrauch, zeit" : "*")} from \"{{q}}werkzeuge\".{tabelle}) x");
        string[] tabellen = ["komponente", "bestand", "buchung", "lagerort", "werkzeugliste", "werkzeuglistenversion", "komplettwerkzeug"];
        var vorher = new List<long>();
        await using (var scope = Systemkontext.Beginnen(host.Services, "900", "Test"))
        {
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261229111043_Initial");
            foreach (var t in tabellen)
            {
                vorher.Add(await db.ZaehleAsync(Abbild(t)));
            }
            await wanderer.MigrateAsync();
        }
        for (var i = 0; i < tabellen.Length; i++)
        {
            Assert.Equal((tabellen[i], vorher[i]), (tabellen[i], await db.ZaehleAsync(Abbild(tabellen[i]))));
        }
        Assert.Equal(11, I(await Get(c, $"{K}/WK-000001"), "bestandNeu"));
        Assert.Equal(0, I(await Get(c, H), "treffer"));
        // Der erste Halter auf dem alten Bestand.
        var orte = (await Get(c, $"{Api}/lagerorte")).AsArray();
        string Ort(string pfad) => S(orte.Single(o => S(o, "pfad") == pfad), "id")!;
        await Post(c, H, new { schluessel = Guid.NewGuid(), komplettwerkzeug = "T-10001", lagerortId = Ort("Werkzeugwagen 1"), teile = new[] { new { komponente = "WK-000007", lagerortId = Ort("Schrank 2 / Schublade 1") }, new { komponente = "WK-000001", lagerortId = Ort("Schrank 1 / Schublade 1 / Fach 1") } } });
        Assert.Equal(10, I(await Get(c, $"{K}/WK-000001"), "bestandNeu"));
    }
}
