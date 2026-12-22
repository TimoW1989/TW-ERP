using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Nummernkreise mit Bereich (Paket N1): atomar unter Last, nie außerhalb des Bereichs, Pflege in SNRO mit Rechten und Protokoll.</summary>
public sealed class NummernkreisbereichDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string N = "/api/system/nummernkreise";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private async Task<T> ImMandantAsync<T>(string mandant, Func<INummernkreise, Task<T>> arbeit)
    {
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, mandant, "Test");
        return await arbeit(scope.ServiceProvider.GetRequiredService<INummernkreise>());
    }

    private static async Task<JsonElement> Kreis(HttpClient client, string kreis) =>
        (await Json(await client.GetAsync(U(N)))).EnumerateArray().Single(k => k.GetProperty("kreis").GetString() == kreis);

    private static Task<HttpResponseMessage> Pflegen(HttpClient client, string kreis, long? von, long? bis, int version, int warnschwelleProzent = 90) =>
        client.PutAsJsonAsync(U($"{N}/{kreis}"), new { von, bis, warnschwelleProzent, version });

    private static async Task<string> Feld(HttpResponseMessage antwort, string feld)
    {
        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        return (await Json(antwort)).GetProperty("errors").GetProperty(feld)[0].GetString()!;
    }

    [DatenbankFact]
    public async Task Hundert_gleichzeitige_Zuege_an_der_Grenze_keine_Doppel_keine_fremde_Nummer()
    {
        const string Handel = "material.artikel.handelsware";
        await db.MandantAnlegenAsync("941");
        using var admin = db.Client("941");
        using var bereich = await Pflegen(admin, Handel, 70_000_001, 70_000_060, 0);
        Assert.Equal(HttpStatusCode.OK, bereich.StatusCode);

        var ergebnisse = await Task.WhenAll(Enumerable.Range(0, 100).Select(async _ =>
        {
            try
            {
                return (await ImMandantAsync("941", n => n.NaechsteAsync(Handel))).Laufnummer;
            }
            catch (NummernkreisErschoepftException)
            {
                return 0L;
            }
        }));

        Assert.Equal(Enumerable.Range(70_000_001, 60).Select(x => (long)x), ergebnisse.Where(x => x > 0).Order());
        Assert.Equal(40, ergebnisse.Count(x => x == 0));
        var voll = await ImMandantAsync("941", n => n.StandAsync(Handel));
        Assert.Equal((0L, 100m, true, true), (voll.Frei, voll.FuellgradProzent, voll.Warnung, voll.Erschoepft));
        // Der Nachbarkreis und andere Mandanten sind unberührt.
        Assert.Equal(80_000_001, (await ImMandantAsync("941", n => n.NaechsteAsync("material.artikel.hilfsstoff"))).Laufnummer);
        Assert.False((await ImMandantAsync("900", n => n.StandAsync(Handel))).Warnung);
    }

    [DatenbankFact]
    public async Task Voller_Kreis_meldet_409_mit_Klartext_und_legt_nichts_an()
    {
        const string Leistung = "material.artikel.dienstleistung";
        await db.MandantAnlegenAsync("942");
        using var client = db.Client("942");
        static object Neu(int i) => new { bezeichnung = $"Fracht {i}", vorlage = "nebenleistung", basiseinheit = "STK" };
        using var eng = await Pflegen(client, Leistung, 90_000_001, 90_000_001, 0);
        Assert.Equal(HttpStatusCode.OK, eng.StatusCode);
        using var erster = await client.PostAsJsonAsync(U("/api/material/artikel"), Neu(1));
        Assert.Equal("90000001", (await Json(erster)).GetProperty("nummer").GetString());

        using var zweiter = await client.PostAsJsonAsync(U("/api/material/artikel"), Neu(2));
        Assert.Equal(HttpStatusCode.Conflict, zweiter.StatusCode);
        Assert.Equal("Nummernkreis Artikel Dienstleistung ist voll (90000001). Den Bereich in SNRO erweitern (Administrator).", (await Json(zweiter)).GetProperty("detail").GetString());
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}material\".artikel where mandant_nummer = '942'"));
        var vorschau = await Json(await client.GetAsync(U("/api/material/artikel/naechste-nummer?art=Dienstleistung")));
        Assert.Equal((JsonValueKind.Null, 0L, true), (vorschau.GetProperty("nummer").ValueKind, vorschau.GetProperty("frei").GetInt64(), vorschau.GetProperty("warnung").GetBoolean()));

        var kreis = await Kreis(client, Leistung);
        using var weiter = await Pflegen(client, Leistung, 90_000_001, 99_999_999, kreis.GetProperty("version").GetInt32());
        Assert.False((await Json(weiter)).GetProperty("uebersteuert").GetBoolean());
        using var dritter = await client.PostAsJsonAsync(U("/api/material/artikel"), Neu(3));
        Assert.Equal("90000002", (await Json(dritter)).GetProperty("nummer").GetString());
    }

    [DatenbankFact]
    public async Task SNRO_zeigt_alle_Kreise_prueft_Bereiche_und_protokolliert()
    {
        const string Rohstoff = "material.artikel.rohstoff";
        await db.MandantAnlegenAsync("943");
        using var client = db.Client("943");
        var alle = (await Json(await client.GetAsync(U(N)))).EnumerateArray().ToList();
        // Genau die Kreise der Manifeste; die Zahl wächst mit jedem Modul.
        var angemeldet = db.Factory.Services.GetRequiredService<ModuleCatalog>().Modules.SelectMany(m => m.Manifest.Nummernkreise).Select(k => k.Kennung);
        Assert.Equal(angemeldet.Order(StringComparer.Ordinal), alle.Select(k => k.GetProperty("kreis").GetString()!).Order(StringComparer.Ordinal));
        var roh = await Kreis(client, Rohstoff);
        Assert.Equal((10_000_001L, 19_999_999L, "10000001", false, false), (roh.GetProperty("von").GetInt64(), roh.GetProperty("bis").GetInt64(), roh.GetProperty("naechsteNummer").GetString(),
            roh.GetProperty("benutzt").GetBoolean(), roh.GetProperty("uebersteuert").GetBoolean()));
        // Kreise ohne Bereich laufen unverändert: kein Füllgrad, keine Warnung.
        Assert.Equal(JsonValueKind.Null, (await Kreis(client, "material.charge")).GetProperty("bis").ValueKind);

        await ImMandantAsync("943", n => n.NaechsteAsync(Rohstoff));
        await ImMandantAsync("943", n => n.NaechsteAsync(Rohstoff));
        Assert.Contains("10000002", await Feld(await Pflegen(client, Rohstoff, 10_000_001, 10_000_001, 0), "bis"), StringComparison.Ordinal);
        Assert.Contains("in Benutzung", await Feld(await Pflegen(client, Rohstoff, 10_000_005, 19_999_999, 0), "von"), StringComparison.Ordinal);
        Assert.Contains("Artikel Halbzeug", await Feld(await Pflegen(client, Rohstoff, 10_000_001, 20_000_001, 0), "bis"), StringComparison.Ordinal);
        using var gut = await Pflegen(client, Rohstoff, 10_000_001, 10_000_004, 0, 50);
        var neu = await Json(gut);
        Assert.Equal((HttpStatusCode.OK, 2L, true, true, 1), (gut.StatusCode, neu.GetProperty("frei").GetInt64(), neu.GetProperty("warnung").GetBoolean(),
            neu.GetProperty("uebersteuert").GetBoolean(), neu.GetProperty("version").GetInt32()));
        Assert.Equal(Rohstoff, (await Json(await client.GetAsync(U(N))))[0].GetProperty("kreis").GetString()); // Warnung steht oben
        using var veraltet = await Pflegen(client, Rohstoff, 10_000_001, 19_999_999, 0);
        Assert.Equal((HttpStatusCode.Conflict, 1), (veraltet.StatusCode, (await Json(veraltet)).GetProperty("aktuelleVersion").GetInt32()));
        Assert.Equal(HttpStatusCode.NotFound, (await Pflegen(client, "material.unbekannt", 1, 2, 0)).StatusCode);

        var protokoll = (await Json(await client.GetAsync(U($"{N}/{Rohstoff}/aenderungen")))).EnumerateArray().Single();
        Assert.Equal(["Bis", "WarnschwelleProzent"], protokoll.GetProperty("felder").EnumerateArray().Select(f => f.GetProperty("feld").GetString()).Order());
        // Anderer Mandant: eigener Bereich, eigenes Protokoll.
        using var demo = db.Client();
        Assert.Equal(19_999_999L, (await Kreis(demo, Rohstoff)).GetProperty("bis").GetInt64());
        Assert.Empty((await Json(await demo.GetAsync(U($"{N}/{Rohstoff}/aenderungen")))).EnumerateArray());
    }

    [DatenbankFact]
    public async Task Nur_der_Administrator_sieht_und_pflegt_Nummernkreise()
    {
        foreach (var rolle in Systemrollen.Alle.Where(r => r != Systemrollen.Administrator))
        {
            using var client = db.Factory.Als(rolle);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(U(N))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Pflegen(client, "material.artikel.rohstoff", 1, 2, 0)).StatusCode);
        }
    }

    [DatenbankFact]
    public async Task Unbenutzter_Kreis_beginnt_beim_neuen_Von_und_neues_Jahr_uebernimmt_den_Bereich()
    {
        await db.MandantAnlegenAsync("944");
        using var client = db.Client("944");
        using var spaeter = await Pflegen(client, "material.artikel.baugruppe", 65_000_000, 69_999_999, 0);
        Assert.Equal(HttpStatusCode.OK, spaeter.StatusCode);
        using var zurueck = await Pflegen(client, "material.artikel.baugruppe", 61_000_000, 69_999_999, 1);
        Assert.Equal(HttpStatusCode.OK, zurueck.StatusCode);
        Assert.Equal(61_000_000, (await ImMandantAsync("944", n => n.NaechsteAsync("material.artikel.baugruppe"))).Laufnummer);

        await db.AusfuehrenAsync("insert into \"{p}kern\".nummernkreis (mandant_nummer, kreis, jahr, letzter_wert, bis, warnschwelle_prozent, version, geaendert_am) "
            + $"values ('944', 'material.charge', {DateTime.Now.Year - 1}, 800, 900, 75, 3, now())");
        Assert.Equal(1, (await ImMandantAsync("944", n => n.NaechsteAsync("material.charge"))).Laufnummer);
        var stand = await ImMandantAsync("944", n => n.StandAsync("material.charge"));
        Assert.Equal((900L, 75, 899L), (stand.Bis, stand.WarnschwelleProzent, stand.Frei));
    }

    [DatenbankFact]
    public async Task Bereich_aendern_waehrend_gezogen_wird_unterschreitet_nie_den_Stand()
    {
        const string Teil = "material.artikel.fertigteil";
        await db.MandantAnlegenAsync("945");
        using var client = db.Client("945");
        var ziehen = Task.WhenAll(Enumerable.Range(0, 60).Select(_ => ImMandantAsync("945", n => n.NaechsteAsync(Teil))));
        for (var i = 0; i < 10; i++)
        {
            var version = (await Kreis(client, Teil)).GetProperty("version").GetInt32();
            using var antwort = await Pflegen(client, Teil, 50_000_001, 50_000_060 + i, version);
            Assert.True(antwort.StatusCode == HttpStatusCode.OK, await antwort.Content.ReadAsStringAsync());
        }
        Assert.Equal(60, (await ziehen).Select(n => n.Laufnummer).Distinct().Count());
        var letzte = (await Kreis(client, Teil)).GetProperty("version").GetInt32();
        Assert.Contains("50000060", await Feld(await Pflegen(client, Teil, 50_000_001, 50_000_059, letzte), "bis"), StringComparison.Ordinal);
    }
}
