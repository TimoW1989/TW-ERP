using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Plattform-Nachträge (Backlog 2c) gegen PostgreSQL: Nummernkreise (nebenläufig, Startwert aus dem Bestand),
/// Ausgangsbuch mit Zusteller (Systemkontext, Idempotenz, Wiederholung, Totliste, Hintergrunddienst),
/// Betriebskalender und Erweiterungspunkt „Arbeitsplatz in Verwendung“. Eigene Fixture.
/// </summary>
public sealed class PlattformDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Kalkulationskreis = "kalkulation.kalkulation";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static async Task<T> ImMandantAsync<T>(IServiceProvider dienste, string mandant, Func<IServiceProvider, Task<T>> arbeit)
    {
        await using var scope = Systemkontext.Beginnen(dienste, mandant, "Test");
        return await arbeit(scope.ServiceProvider);
    }

    [DatenbankFact]
    public async Task Nummernkreis_vergibt_nebenlaeufig_eindeutig_und_lueckenlos()
    {
        var dienste = db.Factory.Services;
        var nummern = await Task.WhenAll(Enumerable.Range(0, 24).Select(_ =>
            ImMandantAsync(dienste, "900", sp => sp.GetRequiredService<INummernkreise>().NaechsteAsync(Kalkulationskreis))));

        var lauf = nummern.Select(n => n.Laufnummer).Order().ToList();
        Assert.Equal(24, lauf.Distinct().Count());
        Assert.Equal(lauf[0] + 23, lauf[^1]);
        Assert.All(nummern, n => Assert.Equal(n.Laufnummer.ToString(CultureInfo.InvariantCulture), n.Text));
    }

    [DatenbankFact]
    public async Task Nummernkreis_beginnt_beim_Bestand_und_ist_je_Mandant_getrennt()
    {
        await db.MandantAnlegenAsync("931");
        await db.AusfuehrenAsync("delete from \"{p}kern\".nummernkreis where kreis = 'kalkulation.kalkulation'");
        var hoechste = await db.ZaehleAsync("select coalesce(max(nummer), 0) from \"{p}kalkulation\".kalkulation where mandant_nummer = '900'");
        Assert.True(hoechste > 0, "Demodaten mit Kalkulationen im Mandanten 900 erwartet.");

        var dienste = db.Factory.Services;
        var vorschau = await ImMandantAsync(dienste, "900", sp => sp.GetRequiredService<INummernkreise>().VorschauAsync(Kalkulationskreis));
        var erste = await ImMandantAsync(dienste, "900", sp => sp.GetRequiredService<INummernkreise>().NaechsteAsync(Kalkulationskreis));
        var fremd = await ImMandantAsync(dienste, "931", sp => sp.GetRequiredService<INummernkreise>().NaechsteAsync(Kalkulationskreis));

        Assert.Equal((hoechste + 1).ToString(CultureInfo.InvariantCulture), vorschau);
        Assert.Equal(hoechste + 1, erste.Laufnummer);
        Assert.Equal(1, fremd.Laufnummer);
        Assert.Equal(2, await db.ZaehleAsync("select count(*) from \"{p}kern\".nummernkreis where kreis = 'kalkulation.kalkulation'"));
    }

    [DatenbankFact]
    public async Task Zurueckgesetzter_Kreis_wird_beim_Anlegen_nachgezogen()
    {
        using var client = db.Client();
        await db.AusfuehrenAsync("update \"{p}kern\".nummernkreis set letzter_wert = 0 where kreis = 'kalkulation.kalkulation'");
        await ImMandantAsync(db.Factory.Services, "900", async sp => (await sp.GetRequiredService<INummernkreise>().NaechsteAsync(Kalkulationskreis)).Laufnummer);
        await db.AusfuehrenAsync("update \"{p}kern\".nummernkreis set letzter_wert = 0 where kreis = 'kalkulation.kalkulation'");
        var hoechste = await db.ZaehleAsync("select coalesce(max(nummer), 0) from \"{p}kalkulation\".kalkulation where mandant_nummer = '900'");

        using var antwort = await client.PostAsJsonAsync(U("/api/kalkulation"), Auftrag(null));

        Assert.Equal(HttpStatusCode.Created, antwort.StatusCode);
        Assert.Equal(hoechste + 1, (await Json(antwort)).GetProperty("nummer").GetInt32());
    }

    [DatenbankFact]
    public async Task Unbekannter_Kreis_und_leerer_Mandant_werden_abgewiesen()
    {
        var dienste = db.Factory.Services;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ImMandantAsync(dienste, "900", sp => sp.GetRequiredService<INummernkreise>().NaechsteAsync("kalkulation.unbekannt")));
        Assert.Throws<ArgumentException>(() => Systemkontext.Beginnen(dienste, "", "Test"));

        // Strenger Mandantenfilter: eine Abfrage ohne Mandant bricht ab statt leer zu antworten.
        await using var scope = dienste.CreateAsyncScope();
        var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => kern.Nummernkreise.CountAsync());
    }

    [DatenbankFact]
    public async Task Chargen_ohne_Nummer_kommen_aus_dem_Kreis_manuelle_ziehen_ihn_nach()
    {
        using var client = db.Client();
        var jj = (DateTime.Now.Year % 100).ToString("00", CultureInfo.InvariantCulture);
        var manuell = $"{jj}-700000";

        static JsonObject Neu(string nummer) => new() { ["nummer"] = nummer, ["artikel"] = "10000001", ["stufe"] = "Zukauf", ["menge"] = 1m, ["einheit"] = "KG", ["eltern"] = new JsonArray() };

        using var mit = await client.PostAsJsonAsync(U("/api/material/chargen"), Neu(manuell));
        Assert.Equal(HttpStatusCode.Created, mit.StatusCode);
        var vorschlag = (await Json(await client.GetAsync(U("/api/material/chargen/vorschlag")))).GetProperty("nummer").GetString();
        using var ohne = await client.PostAsJsonAsync(U("/api/material/chargen"), Neu(""));

        Assert.Equal($"{jj}-700001", vorschlag);
        Assert.Equal(HttpStatusCode.Created, ohne.StatusCode);
        Assert.Equal($"{jj}-700001", (await Json(ohne)).GetProperty("nummer").GetString());
        Assert.Equal(Chargenregeln.Nummernformat, db.Factory.Services.GetRequiredService<Kernel.Modules.ModuleCatalog>().Nummernkreise[Chargenregeln.Nummernkreis].Format);
    }

    // ---- Ereignisse ----

    /// <summary>Testbehandler (nur in Tests): merkt sich Mandant, Benutzer und Ereignis; wirft, solange <see cref="Fehler"/> &gt; 0.</summary>
    internal sealed class Testbehandler(KernDbContext kern, IAktuellerBenutzer benutzer, IMandantKontext mandant, Protokoll protokoll)
        : Ereignisbehandler<ArtikelindexFreigegeben, KernDbContext>(kern)
    {
        protected override Task VerarbeitenAsync(ArtikelindexFreigegeben ereignis, Ereigniskontext kontext, CancellationToken ct)
        {
            if (Interlocked.Decrement(ref protokoll.Fehler) >= 0)
            {
                throw new InvalidOperationException("Testfehler");
            }
            protokoll.Eintraege.Add((ereignis, kontext, mandant.Nummer, benutzer.Name));
            return Task.CompletedTask;
        }
    }

    internal sealed class Protokoll
    {
        public int Fehler;

        public System.Collections.Concurrent.ConcurrentBag<(ArtikelindexFreigegeben Ereignis, Ereigniskontext Kontext, string Mandant, string Benutzer)> Eintraege { get; } = [];
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> MitBehandler(Protokoll protokoll, Dictionary<string, string?>? zusatz = null) =>
        db.NeuerHost(zusatz).WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.AddSingleton(protokoll);
            s.AddScoped<IEreignisbehandler<ArtikelindexFreigegeben>, Testbehandler>();
        }));

    private static async Task<Guid> FreigabeAsync(HttpClient client, string artikelnummer, string index)
    {
        var artikel = (await Json(await client.GetAsync(U($"/api/material/artikel?nummer={artikelnummer}")))).Zeilen().Single();
        var id = artikel.GetProperty("id").GetGuid();
        using var neu = await client.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes"),
            new { index, aenderungsgrund = "Test", version = artikel.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, neu.StatusCode);
        var a = await Json(neu);
        var indexId = a.GetProperty("indizes").EnumerateArray().Single(i => i.GetProperty("index").GetString() == index).GetProperty("id").GetGuid();
        using var frei = await client.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes/{indexId}/freigeben"), new { version = a.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, frei.StatusCode);
        return indexId;
    }

    [DatenbankFact]
    public async Task Freigabe_schreibt_ins_Ausgangsbuch_und_wird_im_Systemkontext_genau_einmal_zugestellt()
    {
        var protokoll = new Protokoll();
        await using var host = MitBehandler(protokoll);
        using var client = host.Als(Systemrollen.Administrator);
        var artikelnummer = await ErstesZeichnungsteilAsync();

        await FreigabeAsync(client, artikelnummer, "Z1");
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}material\".ausgang where art = 'material.artikelindex.freigegeben' and zugestellt_am is null"));

        var zusteller = host.Services.GetRequiredService<Ereigniszusteller>();
        var (gut, schlecht) = await zusteller.ZustellenAsync();
        var nochmal = await zusteller.ZustellenAsync();

        Assert.Equal((1, 0), (gut, schlecht));
        Assert.Equal((0, 0), nochmal);
        var e = Assert.Single(protokoll.Eintraege);
        Assert.Equal((artikelnummer, "Z1"), (e.Ereignis.Artikel, e.Ereignis.Index));
        Assert.Equal("900", e.Mandant);
        Assert.Equal("900", e.Kontext.Mandant);
        Assert.Equal("system (Ereignis material.artikelindex.freigegeben)", e.Benutzer);
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}kern\".eingang where ereignis_id = '{e.Kontext.Id}'"));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}material\".ausgang where zugestellt_am is null"));

        // Idempotent: dieselbe Zeile erneut offen (z. B. Absturz vor dem Quittieren) → Behandler überspringt per Eingangsbuch.
        await db.AusfuehrenAsync($"update \"{{p}}material\".ausgang set zugestellt_am = null where id = '{e.Kontext.Id}'");
        Assert.Equal((1, 0), await zusteller.ZustellenAsync());
        Assert.Single(protokoll.Eintraege);
    }

    [DatenbankFact]
    public async Task Fehler_werden_wiederholt_und_landen_nach_MaxVersuchen_in_der_Totliste()
    {
        var protokoll = new Protokoll { Fehler = 1 };
        await using var host = MitBehandler(protokoll, new() { ["Ereignisse:MaxVersuche"] = "2" });
        using var client = host.Als(Systemrollen.Administrator);
        var artikelnummer = await ErstesZeichnungsteilAsync();
        await FreigabeAsync(client, artikelnummer, "W1");
        var zusteller = host.Services.GetRequiredService<Ereigniszusteller>();

        Assert.Equal((0, 1), await zusteller.ZustellenAsync());
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}material\".ausgang where versuche = 1 and fehler like 'InvalidOperationException: Testfehler%' and naechster_versuch > zeit"));
        // Der erste Abstand beträgt nur 2 s; unter Last wäre er hier schon um. Noch nicht fällig heißt: nicht zugestellt.
        await db.AusfuehrenAsync("update \"{p}material\".ausgang set naechster_versuch = now() + interval '1 hour' where zugestellt_am is null");
        Assert.Equal((0, 0), await zusteller.ZustellenAsync());
        await db.AusfuehrenAsync("update \"{p}material\".ausgang set naechster_versuch = now() where zugestellt_am is null");
        Assert.Equal((1, 0), await zusteller.ZustellenAsync());
        Assert.Single(protokoll.Eintraege);
        Assert.Equal(2, Assert.Single(protokoll.Eintraege).Kontext.Versuch);

        // Totliste: immer fehlschlagend, nach zwei Versuchen nicht mehr zugestellt.
        protokoll.Fehler = 100;
        await FreigabeAsync(client, artikelnummer, "W2");
        Assert.Equal((0, 1), await zusteller.ZustellenAsync());
        await db.AusfuehrenAsync("update \"{p}material\".ausgang set naechster_versuch = now() where zugestellt_am is null");
        Assert.Equal((0, 1), await zusteller.ZustellenAsync());
        await db.AusfuehrenAsync("update \"{p}material\".ausgang set naechster_versuch = now() where zugestellt_am is null");
        Assert.Equal((0, 0), await zusteller.ZustellenAsync());
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}material\".ausgang where tot and versuche = 2"));
    }

    [DatenbankFact]
    public async Task Hintergrunddienst_stellt_ohne_Anstoss_zu()
    {
        var protokoll = new Protokoll();
        await using var host = MitBehandler(protokoll, new() { ["Ereignisse:Zusteller"] = "true", ["Ereignisse:IntervallMillisekunden"] = "100" });
        using var client = host.Als(Systemrollen.Administrator);
        await FreigabeAsync(client, await ErstesZeichnungsteilAsync(), "H1");

        for (var i = 0; i < 100 && !protokoll.Eintraege.Any(e => e.Ereignis.Index == "H1"); i++)
        {
            await Task.Delay(100);
        }
        Assert.Contains(protokoll.Eintraege, e => e.Ereignis.Index == "H1");
    }

    [DatenbankFact]
    public async Task Fremdes_Ereignis_veroeffentlichen_ist_unzulaessig()
    {
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
        Assert.Throws<InvalidOperationException>(() => kern.Veroeffentlichen(new ArtikelindexFreigegeben("1", "A", null, true)));
    }

    private async Task<string> ErstesZeichnungsteilAsync()
    {
        using var client = db.Client();
        var liste = (await Json(await client.GetAsync(U("/api/material/artikel")))).Zeilen();
        return liste.First(a => a.GetProperty("zeichnungsteil").GetBoolean() && a.TryGetProperty("zeichnungsnummer", out var z) && z.ValueKind == JsonValueKind.String)
            .GetProperty("nummer").GetString()!;
    }

    // ---- Betriebskalender und Erweiterungspunkt ----

    [DatenbankFact]
    public async Task Betriebskalender_zaehlt_Werktage_ohne_Kalendertage()
    {
        var dienste = db.Factory.Services;
        // Demokalender: Feiertage im Dezember 2026 (25./26.12.) liegen im Mandanten 900.
        var tage = await ImMandantAsync(dienste, "900", async sp =>
        {
            var k = sp.GetRequiredService<IBetriebskalender>();
            return (
                Weihnachten: await k.IstArbeitstagAsync(new DateOnly(2026, 12, 25)),
                Montag: await k.IstArbeitstagAsync(new DateOnly(2026, 12, 21)),
                Naechster: await k.ArbeitstagAsync(new DateOnly(2026, 12, 24), 1),
                Anzahl: await k.ArbeitstageAsync(new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 27)));
        });
        var feiertage = await db.ZaehleAsync("select count(*) from \"{p}ressourcen\".kalendertag where mandant_nummer = '900' and datum between '2026-12-21' and '2026-12-27' and extract(isodow from datum) < 6");

        Assert.Equal(feiertage == 0, tage.Weihnachten);
        Assert.True(tage.Montag);
        Assert.Equal(5 - feiertage, tage.Anzahl);
        Assert.True(tage.Naechster > new DateOnly(2026, 12, 24));
    }

    [DatenbankFact]
    public async Task Arbeitsplatz_in_Kalkulation_verwendet_ist_nicht_loeschbar()
    {
        using var client = db.Client();
        var gruppe = (await Json(await client.GetAsync(U("/api/ressourcen/gruppen")))).EnumerateArray().First().GetProperty("id").GetGuid();
        var modell = (await Json(await client.GetAsync(U("/api/ressourcen/schichtmodelle")))).EnumerateArray().First().GetProperty("id").GetGuid();
        using var angelegt = await client.PostAsJsonAsync(U("/api/ressourcen/arbeitsplaetze"), new
        {
            nummer = "9871",
            bezeichnung = "Prüfplatz 9871",
            gruppeId = gruppe,
            maschinenstundensatzEuro = 50m,
            lohnstundensatzEuro = 30m,
            plaetze = 1,
            nutzungsgradProzent = 80m,
            schichtmodellId = modell,
        });
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        var platz = await Json(angelegt);
        var id = platz.GetProperty("id").GetGuid();
        using var kalk = await client.PostAsJsonAsync(U("/api/kalkulation"), Auftrag("9871"));
        Assert.Equal(HttpStatusCode.Created, kalk.StatusCode);
        var nummer = (await Json(kalk)).GetProperty("nummer").GetInt32();

        using var loeschen = await client.DeleteAsync(U($"/api/ressourcen/arbeitsplaetze/{id}?version={platz.GetProperty("version").GetInt32()}"));

        Assert.Equal(HttpStatusCode.Conflict, loeschen.StatusCode);
        Assert.Contains($"Kalkulation {nummer}", (await Json(loeschen)).GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    private static Kalkulationsauftrag Auftrag(string? arbeitsplatz) =>
        Beispielkalkulation.Konsole() with { Bezeichnung = "Plattformtest", Arbeitsgaenge = [new Arbeitsgang("0010", "Prüfen", 0m, 1m, 50m, Arbeitsplatz: arbeitsplatz)] };

    // ---- Feldrechte modulübergreifend ----

    [DatenbankFact]
    public async Task Feldrecht_des_liefernden_Moduls_gilt_auch_unter_fremder_Route()
    {
        // Leck vor 2c: /api/kalkulation/arbeitsplaetze liefert ArbeitsplatzInfo des Moduls Ressourcen; der Feldfilter
        // kannte nur die Felder der Kalkulation, der Stundensatz kam ohne ressourcen.saetze.sehen mit.
        using var ohne = db.Factory.MitBerechtigungen(KalkulationBerechtigungenFuerTest.Sehen, KalkulationBerechtigungenFuerTest.Details);
        using var mit = db.Factory.MitBerechtigungen(KalkulationBerechtigungenFuerTest.Sehen, KalkulationBerechtigungenFuerTest.Details, "ressourcen.saetze.sehen");

        var verborgen = (await Json(await ohne.GetAsync(U("/api/kalkulation/arbeitsplaetze")))).EnumerateArray().ToList();
        var sichtbar = (await Json(await mit.GetAsync(U("/api/kalkulation/arbeitsplaetze")))).EnumerateArray().ToList();

        Assert.NotEmpty(verborgen);
        Assert.All(verborgen, p => Assert.False(p.TryGetProperty("stundensatzEuro", out _)));
        Assert.All(verborgen, p => Assert.False(p.TryGetProperty("maschinenstundensatzEuro", out _) || p.TryGetProperty("lohnstundensatzEuro", out _)));
        Assert.All(verborgen, p => Assert.True(p.TryGetProperty("bezeichnung", out _)));
        Assert.All(sichtbar, p => Assert.True(p.TryGetProperty("stundensatzEuro", out _) && p.TryGetProperty("lohnstundensatzEuro", out _)));

        // Auch im Abgleich der Kalkulation (Stammsatz aus dem Modul Ressourcen).
        var demo = (await Json(await mit.GetAsync(U("/api/kalkulation")))).Zeilen()
            .First(k => k.GetProperty("bezeichnung").GetString() == Beispielkalkulation.Konsole().Bezeichnung).GetProperty("id").GetGuid();
        var abgleichOhne = (await Json(await ohne.GetAsync(U($"/api/kalkulation/{demo}")))).GetProperty("abgleich").EnumerateArray().ToList();
        var abgleichMit = (await Json(await mit.GetAsync(U($"/api/kalkulation/{demo}")))).GetProperty("abgleich").EnumerateArray().ToList();
        Assert.NotEmpty(abgleichOhne);
        Assert.All(abgleichOhne, a => Assert.False(a.TryGetProperty("stammsatzEuro", out _)));
        Assert.Contains(abgleichMit, a => a.TryGetProperty("stammsatzEuro", out var w) && w.ValueKind == JsonValueKind.Number);
    }

    private static class KalkulationBerechtigungenFuerTest
    {
        public const string Sehen = "kalkulation.kalkulation.sehen";
        public const string Details = "kalkulation.details.sehen";
    }
}
