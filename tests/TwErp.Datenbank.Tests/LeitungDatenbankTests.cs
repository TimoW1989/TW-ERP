using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Tenancy;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;
using TwErp.Vorgang.Contracts;

namespace TwErp.Datenbank.Tests;

/// <summary>Leitungsübersicht und Nummernsuche gegen PostgreSQL: Rechte, Tages- und Wochengrenzen in Berlin, jede Zahl führt zu genau ihren Zeilen.</summary>
public sealed class LeitungDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string L = "/api/vorgang/leitung";
    private const string A = "/api/vorgang/aufgaben";
    private const string N = "/api/kalkulation/anfragen";

    private sealed class Uhr(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Jetzt { get; set; } = start;

        public override DateTimeOffset GetUtcNow() => Jetzt;
    }

    private static DateTimeOffset Utc(string text) => DateTimeOffset.ParseExact(text, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Get(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.GetAsync(new Uri(pfad, UriKind.Relative)), erwartet);

    /// <summary>„Bei: überfällig/heute/Woche“ je Zuständigem, sortiert.</summary>
    private static string Zahlen(JsonNode stand, string bezeichnung) => string.Join("; ", stand["zeilen"]!.AsArray().Single(z => z!["bezeichnung"]!.ToString() == bezeichnung)!["bei"]!.AsArray()
        .Select(b => $"{b!["bei"]?.ToString() ?? "-"}: {b["ueberfaellig"]}/{b["heute"]}/{b["woche"]}").Order(StringComparer.Ordinal));

    /// <summary>Jede Zahl der Übersicht gegen die Trefferzahl der Liste mit denselben Filtern.</summary>
    private static async Task ZahlenFuehrenZuIhrenZeilen(HttpClient c, JsonNode stand, string bezeichnung, string liste)
    {
        foreach (var b in stand["zeilen"]!.AsArray().Single(z => z!["bezeichnung"]!.ToString() == bezeichnung)!["bei"]!.AsArray())
        {
            foreach (var feld in new[] { "ueberfaellig", "heute", "woche" })
            {
                var bei = Uri.EscapeDataString(b!["bei"]?.ToString() ?? "-");
                Assert.Equal((bezeichnung, bei, feld, b[feld]!.GetValue<int>()), (bezeichnung, bei, feld, (await Get(c, $"{liste}&faellig={char.ToUpperInvariant(feld[0])}{feld[1..]}&bei={bei}"))["treffer"]!.GetValue<int>()));
            }
        }
    }

    [DatenbankFact]
    public async Task Aufgaben_zaehlen_nach_Tag_und_Woche_in_Berlin()
    {
        await db.MandantAnlegenAsync("951");
        // Mittwoch, 23.12.2026, 23:30 Uhr in Berlin.
        var uhr = new Uhr(Utc("2026-12-23 22:30"));
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(uhr)));
        string[] fristen = ["2026-12-23 22:29", "2026-12-23 22:59", "2026-12-23 23:00", "2026-12-27 22:59", "2026-12-27 23:00"];
        await using (var scope = Systemkontext.Beginnen(host.Services, "951", "Test"))
        {
            var aufgaben = scope.ServiceProvider.GetRequiredService<IAufgaben>();
            for (var i = 0; i < fristen.Length; i++)
            {
                await aufgaben.AnlegenAsync(new("material.freigabe.offen", $"L{i}", "test", "Grenze") { FristStunden = 2 });
                await db.AusfuehrenAsync($"update {{p}}vorgang.aufgabe set frist = '{fristen[i]}+00' where mandant_nummer = '951' and objektschluessel = 'L{i}'");
            }
        }
        using var admin = host.Als(Systemrollen.Administrator, "951");
        var stand = await Get(admin, L);
        Assert.Equal(("2026-12-23", "2026-12-27"), (stand["heute"]!.ToString(), stand["wochenende"]!.ToString()));
        Assert.Equal($"{Systemrollen.Arbeitsvorbereitung}: 1/1/3", Zahlen(stand, "Aufgaben"));
        await ZahlenFuehrenZuIhrenZeilen(admin, stand, "Aufgaben", $"{A}?sicht=Alle");

        // Eine halbe Stunde später ist Donnerstag: Was bis Mitternacht fällig war, ist überfällig.
        uhr.Jetzt = Utc("2026-12-23 23:00");
        Assert.Equal($"{Systemrollen.Arbeitsvorbereitung}: 2/1/2", Zahlen(await Get(admin, L), "Aufgaben"));
        // Sonntag kurz vor Mitternacht zählt der Montag noch nicht zur Woche, um 0 Uhr schon.
        uhr.Jetzt = Utc("2026-12-27 22:58");
        Assert.Equal($"{Systemrollen.Arbeitsvorbereitung}: 3/1/1", Zahlen(await Get(admin, L), "Aufgaben"));
        uhr.Jetzt = Utc("2026-12-27 23:00");
        Assert.Equal($"{Systemrollen.Arbeitsvorbereitung}: 4/1/1", Zahlen(await Get(admin, L), "Aufgaben"));

        // Wer angenommen hat, bei dem liegt die Aufgabe.
        await db.AusfuehrenAsync("update {p}vorgang.aufgabe set zustaendig = 'Kim Muster' where mandant_nummer = '951' and objektschluessel = 'L0'");
        stand = await Get(admin, L);
        Assert.Equal($"{Systemrollen.Arbeitsvorbereitung}: 3/1/1; Kim Muster: 1/0/0", Zahlen(stand, "Aufgaben"));
        await ZahlenFuehrenZuIhrenZeilen(admin, stand, "Aufgaben", $"{A}?sicht=Alle");
    }

    [DatenbankFact]
    public async Task Anfragen_zaehlen_offene_Fristen_bei_dem_der_am_Zug_ist()
    {
        await db.MandantAnlegenAsync("952");
        // Montag, 28.12.2026, 0:30 Uhr in Berlin, in UTC noch Sonntag.
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(new Uhr(Utc("2026-12-27 23:30")))));
        using var admin = host.Als(Systemrollen.Administrator, "952");
        async Task<int> Neu(string frist, string? kalkulator, string status = "Offen")
        {
            var antwort = await admin.PostAsJsonAsync(new Uri(N, UriKind.Relative), new { kopf = new { kunde = "Leitung GmbH", eingang = "2026-12-01", angebotsfrist = "2027-06-30" }, zeilen = new[] { new { zeichnungsnummer = "LT-1", index = "A", bezeichnung = "Buchse", werkstoff = "C45" } } });
            var nummer = (await Lies(antwort, HttpStatusCode.Created))["anfrage"]!["nummer"]!.GetValue<int>();
            var bei = kalkulator is null ? "null" : $"'{kalkulator}'";
            await db.AusfuehrenAsync($"update {{p}}kalkulation.anfrage set angebotsfrist = '{frist}', kalkulator = {bei}, vertrieb = 'Vera Vertrieb', status = '{status}' where mandant_nummer = '952' and nummer = {nummer}");
            return nummer;
        }
        await Neu("2026-12-27", "Karl Kalkulator");
        await Neu("2026-12-28", "Karl Kalkulator");
        await Neu("2027-01-03", "Karl Kalkulator");
        await Neu("2027-01-04", "Karl Kalkulator");
        await Neu("2026-12-01", "Karl Kalkulator", "Erledigt");
        await Neu("2026-12-20", null);
        var fertig = await Neu("2026-12-31", "Karl Kalkulator");
        await db.AusfuehrenAsync($"update {{p}}kalkulation.anfrageposition p set stand = 'Freigegeben' from {{p}}kalkulation.anfrage a where a.id = p.anfrage_id and a.mandant_nummer = '952' and a.nummer = {fertig}");

        var stand = await Get(admin, L);
        Assert.Equal("-: 1/0/0; Karl Kalkulator: 1/1/2; Vera Vertrieb: 0/0/1", Zahlen(stand, "Anfragen"));
        await ZahlenFuehrenZuIhrenZeilen(admin, stand, "Anfragen", $"{N}?status=Offen");
        // Nur Zahlen und Zuständige: weder Kosten noch Preise noch Kunden.
        Assert.Equal(["bei", "bezeichnung", "heute", "transaktion", "ueberfaellig", "woche", "wochenende", "zeilen"], Feldnamen(stand).Distinct().Order(StringComparer.Ordinal));
    }

    private static IEnumerable<string> Feldnamen(JsonNode? n) => n switch
    {
        JsonObject o => o.SelectMany(f => Feldnamen(f.Value).Prepend(f.Key)),
        JsonArray a => a.SelectMany(Feldnamen),
        _ => [],
    };

    [DatenbankFact]
    public async Task Uebersicht_braucht_ihr_Recht_und_zeigt_nur_lesbare_Bereiche()
    {
        foreach (var rolle in new[] { Systemrollen.Vertrieb, Systemrollen.Kalkulator, Systemrollen.Arbeitsvorbereitung, Systemrollen.Werker, Systemrollen.NurLesen })
        {
            using var c = db.Factory.Als(rolle);
            Assert.Equal("vorgang.leitung.sehen", (await Get(c, L, HttpStatusCode.Forbidden))["berechtigung"]!.ToString());
        }
        using var anonym = db.Anonym();
        await Get(anonym, L, HttpStatusCode.Unauthorized);

        async Task<string> Zeilen(params string[] rechte)
        {
            using var c = db.Factory.MitBerechtigungen(rechte);
            return string.Join(",", (await Get(c, L))["zeilen"]!.AsArray().Select(z => z!["bezeichnung"]!.ToString()));
        }
        Assert.Equal("", await Zeilen("vorgang.leitung.sehen"));
        Assert.Equal("Aufgaben", await Zeilen("vorgang.leitung.sehen", "vorgang.aufgabe.sehen", "vorgang.alle.sehen"));
        Assert.Equal("Anfragen", await Zeilen("vorgang.leitung.sehen", "kalkulation.anfrage.sehen"));
    }

    // ---------- Nummernsuche ----------

    private static async Task<string> Treffer(HttpClient c, string nummer) =>
        string.Join("; ", (await Get(c, $"/api/system/nummern?nummer={Uri.EscapeDataString(nummer)}")).AsArray().Select(t => $"{t!["art"]} → {t["transaktion"]}"));

    [DatenbankFact]
    public async Task Nummer_findet_Belege_aller_Arten_nur_mit_Leserecht()
    {
        using var admin = db.Client();
        Assert.Equal("Artikel → MM02 50000005", await Treffer(admin, " 50000005 "));
        var partner = (await Get(admin, "/api/partner?groesse=1"))["zeilen"]![0]!["nummer"]!.ToString();
        Assert.Contains($"Partner → BP02 {partner}", await Treffer(admin, partner), StringComparison.Ordinal);
        var angebot = (await Get(admin, "/api/angebot/angebote?groesse=1"))["zeilen"]![0]!["nummer"]!.ToString();
        Assert.Contains($"Angebot → VA22 {angebot}", await Treffer(admin, angebot), StringComparison.Ordinal);
        Assert.Contains($"Angebot → VA22 {angebot}/1", await Treffer(admin, $"{angebot}/1"), StringComparison.Ordinal);
        Assert.Equal("", await Treffer(admin, $"{angebot}/999"));
        var neu = await admin.PostAsJsonAsync(new Uri(N, UriKind.Relative), new { kopf = new { kunde = "Nummern GmbH" }, zeilen = new[] { new { zeichnungsnummer = "NU-1", index = "A", bezeichnung = "Buchse", werkstoff = "C45" } } });
        var anfrage = (await Lies(neu, HttpStatusCode.Created))["anfrage"]!["nummer"]!.ToString();
        Assert.Contains($"Anfrage → KA22 {anfrage}", await Treffer(admin, anfrage), StringComparison.Ordinal);
        var kalkulation = (await Get(admin, "/api/kalkulation?groesse=1"))["zeilen"]![0]!["nummer"]!.ToString();
        Assert.Contains($"Kalkulation → KA02 {kalkulation}", await Treffer(admin, kalkulation), StringComparison.Ordinal);
        Assert.Contains($"Kalkulation → KA02 {kalkulation}/1", await Treffer(admin, $"{kalkulation}/1"), StringComparison.Ordinal);

        // Leeres, Platzhalter und Überlanges finden nichts, statt alles zu durchsuchen.
        foreach (var nichts in new[] { "", "%", "'", new string('9', 500) })
        {
            Assert.Equal("", await Treffer(admin, nichts));
        }

        // Ohne Recht dieselbe leere Antwort wie bei einer unbekannten Nummer; nur lesen öffnet die Anzeige.
        using var lesen = db.Factory.MitBerechtigungen("material.artikel.sehen", "kalkulation.anfrage.sehen", "partner.stamm.sehen", "angebot.angebot.sehen");
        Assert.Equal("Artikel → MM03 50000005", await Treffer(lesen, "50000005"));
        // Ein Teil einer Nummer öffnet keinen Artikel; er findet nur Belege, in denen er vorkommt, und auch die nur mit Leserecht.
        Assert.DoesNotContain("Artikel", await Treffer(admin, "5000000"), StringComparison.Ordinal);
        Assert.Equal("", await Treffer(lesen, "5000000"));
        Assert.Contains($"Partner → BP03 {partner}", await Treffer(lesen, partner), StringComparison.Ordinal);
        Assert.Contains($"Angebot → VA23 {angebot}", await Treffer(lesen, angebot), StringComparison.Ordinal);
        Assert.Contains($"Anfrage → KA23 {anfrage}", await Treffer(lesen, anfrage), StringComparison.Ordinal);
        Assert.DoesNotContain("Kalkulation", await Treffer(lesen, kalkulation), StringComparison.Ordinal);
        using var ohne = db.Factory.MitBerechtigungen("vorgang.aufgabe.sehen");
        foreach (var nummer in new[] { "50000005", partner, angebot, anfrage, kalkulation })
        {
            Assert.Equal("", await Treffer(ohne, nummer));
        }
    }

    [DatenbankFact]
    public async Task Nummer_findet_Arbeitsplatz_und_Betriebsmittel_nur_mit_Leserecht()
    {
        using var admin = db.Client();
        var form = (await Get(admin, "/api/ressourcen/betriebsmittel")).AsArray()[0]!["nummer"]!.ToString();
        Assert.Equal("Arbeitsplatz → CR02 2101", await Treffer(admin, "2101"));
        Assert.Equal($"Betriebsmittel → CF02 {form}", await Treffer(admin, form.ToLowerInvariant()));
        Assert.Equal("", await Treffer(admin, form[..^1]));

        using var lesen = db.Factory.MitBerechtigungen("ressourcen.betriebsmittel.sehen");
        Assert.Equal($"Betriebsmittel → CF03 {form}", await Treffer(lesen, form));
        Assert.Equal("", await Treffer(lesen, "2101"));
    }

    [DatenbankFact]
    public async Task Gleiche_Nummer_in_zwei_Bereichen_liefert_beide_und_bleibt_im_Mandanten()
    {
        await db.MandantAnlegenAsync("953");
        using var admin = db.Client();
        using var fremd = db.Factory.Als(Systemrollen.Administrator, "953");
        Assert.Equal("", await Treffer(fremd, "50000005"));
        var kalkulation = (await Get(admin, "/api/kalkulation?groesse=1"))["zeilen"]![0]!["nummer"]!.ToString();
        var artikel = (await Get(admin, "/api/material/artikel?nummern=50000006"))["zeilen"]![0]!["nummer"]!.ToString();
        await db.AusfuehrenAsync($"update {{p}}material.artikel set nummer = '{kalkulation}' where mandant_nummer = '900' and nummer = '{artikel}'");
        Assert.Equal(["Artikel", "Kalkulation"], (await Treffer(admin, kalkulation)).Split("; ").Select(t => t.Split(' ')[0]).Order(StringComparer.Ordinal));
        await db.AusfuehrenAsync($"update {{p}}material.artikel set nummer = '{artikel}' where mandant_nummer = '900' and nummer = '{kalkulation}'");
    }
}
