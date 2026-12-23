using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Persistenz gegen die echte PostgreSQL-Datenbank, über die HTTP-Schnittstelle des Hosts.
/// Alle Tests einer Klasse laufen nacheinander; die Fixture teilt Host und Schemas.
/// </summary>
public sealed class DatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private static readonly string Beispiel = Beispielkalkulation.Konsole().Bezeichnung;

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    /// <summary>Mandant 100 hat keinen Arbeitsplatzstamm: Beispiel ohne Arbeitsplatzbezug.</summary>
    private static Kalkulationsauftrag OhneArbeitsplaetze()
    {
        var konsole = Beispielkalkulation.Konsole();
        return konsole with { Arbeitsgaenge = [.. konsole.Arbeitsgaenge.Select(a => a with { Arbeitsplatz = null })] };
    }

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Anlegen(HttpClient client, Kalkulationsauftrag auftrag)
    {
        using var antwort = await client.PostAsJsonAsync(U("/api/kalkulation"), auftrag);
        Assert.Equal(HttpStatusCode.Created, antwort.StatusCode);
        return await Json(antwort);
    }

    private async Task MandantAnlegen(string nummer, bool demo = false)
    {
        await using var scope = db.Factory.Services.CreateAsyncScope();
        var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
        if (await kern.Mandanten.FindAsync(nummer) is null)
        {
            kern.Mandanten.Add(new MandantEintrag { Nummer = nummer, Name = $"Testmandant {nummer}", IstDemo = demo });
            await kern.SaveChangesAsync();
        }
    }

    [DatenbankFact]
    public async Task Migrationen_sind_in_allen_Schemas_angewendet()
    {
        await using var scope = db.Factory.Services.CreateAsyncScope();
        var datenbanken = scope.ServiceProvider.GetServices<IModulDatenbank>().ToList();

        // Nichts ist hier von Hand gezählt: ein neues Modul oder eine neue Migration ändert diesen Test nicht (Arbeiten in Wellen).
        var schemas = datenbanken.Select(d => d.Schema).ToList();
        var module = scope.ServiceProvider.GetRequiredService<ModuleCatalog>().Modules.Select(m => m.Manifest).ToList();
        Assert.Equal([db.Praefix + "kern", db.Praefix + "benutzer"], schemas.Take(2));
        Assert.Equal(module.Select(m => db.Praefix + m.Id).Order(StringComparer.Ordinal), schemas.Skip(2).Order(StringComparer.Ordinal));
        // Wer ein anderes Modul nutzt, kommt danach (Manifest „DependsOn“ und „Nutzt“).
        Assert.All(module, m => Assert.All(m.DependsOn.Concat(m.Nutzt), n =>
            Assert.True(schemas.IndexOf(db.Praefix + n) < schemas.IndexOf(db.Praefix + m.Id), $"{m.Id} wird vor {n} migriert.")));

        var angewendet = 0L;
        foreach (var datenbank in datenbanken)
        {
            Assert.Empty(await datenbank.AusstehendeMigrationenAsync());
            var anzahl = await db.ZaehleAsync($"select count(*) from \"{datenbank.Schema}\".__ef_migrations_history");
            Assert.True(anzahl > 0, $"{datenbank.Schema} hat keine Migration.");
            angewendet += anzahl;
        }
        var vorhanden = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name is { } n && n.StartsWith("TwErp.", StringComparison.Ordinal) && !n.EndsWith(".Tests", StringComparison.Ordinal))
            .SelectMany(a => a.GetTypes()).Count(t => t.IsDefined(typeof(MigrationAttribute), inherit: false));
        Assert.Equal(vorhanden, angewendet);
        // Änderungsprotokoll in jedem Schema (Konzept Benutzerverwaltung 3.4).
        Assert.Equal(datenbanken.Count, await db.ZaehleAsync("select count(*) from information_schema.tables where table_name = 'aenderung' and table_schema like '{p}%'"));
        // Ausgangs- und Eingangsbuch für Ereignisse in jedem Schema (Zielmodell „Ereignisse“).
        Assert.Equal(2 * datenbanken.Count, await db.ZaehleAsync("select count(*) from information_schema.tables where table_name in ('ausgang', 'eingang') and table_schema like '{p}%'"));
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from information_schema.tables where table_name = 'nummernkreis' and table_schema = '{p}kern'"));
        Assert.Equal(8, await db.ZaehleAsync("select count(*) from information_schema.tables where table_schema = '{p}kalkulation' and table_name in ('kalkulation', 'arbeitsgang', 'einmalkosten', 'schnittwert', 'richtwert', 'bausteinvorlage', 'schema', 'schemazeile')"));
    }

    [DatenbankFact]
    public async Task Seeder_ist_idempotent()
    {
        await db.Factory.Services.BereiteDatenbankVorAsync();
        await db.Factory.Services.BereiteDatenbankVorAsync();

        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}kern\".mandant where nummer = '900' and ist_demo"));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}kalkulation\".kalkulation where mandant_nummer = '900' and bezeichnung = '{Beispiel}'"));
        // Vier eigene Arbeitsgänge und der Fremdarbeitsgang Pulverbeschichten (seit Paket 1 Rechenkern).
        Assert.Equal(5, await db.ZaehleAsync($"select count(*) from \"{{p}}kalkulation\".arbeitsgang a join \"{{p}}kalkulation\".kalkulation k on k.id = a.kalkulation_id where k.mandant_nummer = '900' and k.bezeichnung = '{Beispiel}'"));
    }

    [DatenbankFact]
    public async Task Demo_Kalkulation_ist_sichtbar_und_rechnet_den_Referenzpreis()
    {
        using var client = db.Client();

        using var liste = await client.GetAsync(U("/api/kalkulation"));
        Assert.Equal(HttpStatusCode.OK, liste.StatusCode);
        var demo = (await Json(liste)).Zeilen().Single(k => k.GetProperty("bezeichnung").GetString() == Beispiel);

        using var antwort = await client.GetAsync(U($"/api/kalkulation/{demo.GetProperty("id").GetGuid()}"));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var detail = await Json(antwort);
        Assert.Equal("900", detail.GetProperty("mandant").GetString());
        Assert.Equal(25.03m, detail.GetProperty("ergebnis").GetProperty("preisJePreiseinheit").GetDecimal());
        Assert.Equal(1251.50m, detail.GetProperty("ergebnis").GetProperty("positionswert").GetDecimal());
        Assert.Equal(5, detail.GetProperty("auftrag").GetProperty("arbeitsgaenge").GetArrayLength());
        Assert.Equal("S235JR 3 mm, 0,59 kg inkl. Verschnitt", detail.GetProperty("auftrag").GetProperty("materialHinweis").GetString());
    }

    [DatenbankFact]
    public async Task Anlegen_lesen_aendern_loeschen()
    {
        using var client = db.Client("900");
        var auftrag = Beispielkalkulation.Konsole(100) with { Bezeichnung = "CRUD-Test Konsole" };

        var angelegt = await Anlegen(client, auftrag);
        var id = angelegt.GetProperty("id").GetGuid();
        Assert.Equal(1, angelegt.GetProperty("version").GetInt32());

        using (var gelesen = await client.GetAsync(U($"/api/kalkulation/{id}")))
        {
            var detail = await Json(gelesen);
            Assert.Equal(100, detail.GetProperty("auftrag").GetProperty("losgroesse").GetInt32());
            Assert.Equal(
                ["0010", "0020", "0030", "0040", "0050"],
                detail.GetProperty("auftrag").GetProperty("arbeitsgaenge").EnumerateArray().Select(a => a.GetProperty("nummer").GetString()));
        }

        var geaendert = auftrag with
        {
            Losgroesse = 10,
            Arbeitsgaenge = [auftrag.Arbeitsgaenge[0]],
            Einmalkosten = [],
        };
        using (var antwort = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new { version = 1, auftrag = geaendert }))
        {
            Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
            var detail = await Json(antwort);
            Assert.Equal(2, detail.GetProperty("version").GetInt32());
        }

        using (var gelesen = await client.GetAsync(U($"/api/kalkulation/{id}")))
        {
            var detail = await Json(gelesen);
            Assert.Equal(2, detail.GetProperty("version").GetInt32());
            Assert.Equal(10, detail.GetProperty("auftrag").GetProperty("losgroesse").GetInt32());
            Assert.Equal(1, detail.GetProperty("auftrag").GetProperty("arbeitsgaenge").GetArrayLength());
            Assert.Equal(0, detail.GetProperty("auftrag").GetProperty("einmalkosten").GetArrayLength());
            Assert.Equal(Rechenkern.Berechne(geaendert).PreisJePreiseinheit, detail.GetProperty("ergebnis").GetProperty("preisJePreiseinheit").GetDecimal());
        }

        using (var geloescht = await client.DeleteAsync(U($"/api/kalkulation/{id}")))
        {
            Assert.Equal(HttpStatusCode.NoContent, geloescht.StatusCode);
        }
        using (var weg = await client.GetAsync(U($"/api/kalkulation/{id}")))
        {
            Assert.Equal(HttpStatusCode.NotFound, weg.StatusCode);
        }
        Assert.Equal(0, await db.ZaehleAsync($"select count(*) from \"{{p}}kalkulation\".arbeitsgang where kalkulation_id = '{id}'"));
    }

    [DatenbankFact]
    public async Task Ungueltiger_Auftrag_wird_mit_400_abgelehnt_und_nicht_gespeichert()
    {
        using var client = db.Client();
        var vorher = await db.ZaehleAsync("select count(*) from \"{p}kalkulation\".kalkulation");

        using var antwort = await client.PostAsJsonAsync(U("/api/kalkulation"), Beispielkalkulation.Konsole() with { Losgroesse = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        Assert.Equal("Losgröße muss größer 0 sein.", (await Json(antwort)).GetProperty("detail").GetString());
        Assert.Equal(vorher, await db.ZaehleAsync("select count(*) from \"{p}kalkulation\".kalkulation"));
    }

    [DatenbankFact]
    public async Task Gleichzeitige_Aenderung_liefert_409()
    {
        using var client = db.Client();
        var auftrag = Beispielkalkulation.Konsole() with { Bezeichnung = "Concurrency-Test" };
        var id = (await Anlegen(client, auftrag)).GetProperty("id").GetGuid();

        using var erste = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new { version = 1, auftrag = auftrag with { Losgroesse = 20 } });
        using var zweite = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new { version = 1, auftrag = auftrag with { Losgroesse = 30 } });
        using var loeschenAlt = await client.DeleteAsync(U($"/api/kalkulation/{id}?version=1"));

        Assert.Equal(HttpStatusCode.OK, erste.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, zweite.StatusCode);
        Assert.Contains("Version ist 2", (await Json(zweite)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, loeschenAlt.StatusCode);

        using var gelesen = await client.GetAsync(U($"/api/kalkulation/{id}"));
        Assert.Equal(20, (await Json(gelesen)).GetProperty("auftrag").GetProperty("losgroesse").GetInt32());
    }

    [DatenbankFact]
    public async Task Mandant_100_sieht_keine_Daten_von_900()
    {
        await MandantAnlegen("100");
        using var demo = db.Client("900");
        using var andere = db.Client("100");

        var eigene = await Anlegen(andere, OhneArbeitsplaetze() with { Bezeichnung = "Teil von Mandant 100" });
        Assert.Equal("100", eigene.GetProperty("mandant").GetString());

        using var listeDemo = await demo.GetAsync(U("/api/kalkulation"));
        var demoListe = (await Json(listeDemo)).Zeilen().ToList();
        var demoId = demoListe.First(k => k.GetProperty("bezeichnung").GetString() == Beispiel).GetProperty("id").GetGuid();
        Assert.DoesNotContain(demoListe, k => k.GetProperty("bezeichnung").GetString() == "Teil von Mandant 100");

        using var listeAndere = await andere.GetAsync(U("/api/kalkulation"));
        var andereListe = (await Json(listeAndere)).Zeilen().ToList();
        Assert.Contains(andereListe, k => k.GetProperty("bezeichnung").GetString() == "Teil von Mandant 100");
        Assert.DoesNotContain(andereListe, k => k.GetProperty("id").GetGuid() == demoId);

        using var fremdLesen = await andere.GetAsync(U($"/api/kalkulation/{demoId}"));
        using var fremdAendern = await andere.PutAsJsonAsync(U($"/api/kalkulation/{demoId}"), new { version = 1, auftrag = Beispielkalkulation.Konsole() });
        using var fremdLoeschen = await andere.DeleteAsync(U($"/api/kalkulation/{demoId}"));
        Assert.Equal(HttpStatusCode.NotFound, fremdLesen.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, fremdAendern.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, fremdLoeschen.StatusCode);

        using var demoNoch = await demo.GetAsync(U($"/api/kalkulation/{demoId}"));
        Assert.Equal(HttpStatusCode.OK, demoNoch.StatusCode);
    }

    [DatenbankFact]
    public async Task Unbekannter_oder_ungueltiger_Mandant_wird_abgewiesen()
    {
        using var unbekannt = db.Client("4711");
        using var ungueltig = db.Client("9 0 0;drop");

        using var a = await unbekannt.GetAsync(U("/api/kalkulation"));
        using var b = await ungueltig.GetAsync(U("/api/kalkulation"));

        Assert.Equal(HttpStatusCode.NotFound, a.StatusCode);
        Assert.Equal("Mandant unbekannt", (await Json(a)).GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, b.StatusCode);
    }

    [DatenbankFact]
    public async Task Demo_zuruecksetzen_stellt_den_Auslieferungszustand_her_und_nur_fuer_Demomandanten()
    {
        await MandantAnlegen("100");
        using var demo = db.Client();
        using var andere = db.Client("100");
        await Anlegen(demo, Beispielkalkulation.Konsole() with { Bezeichnung = "Wird beim Zurücksetzen gelöscht" });
        await Anlegen(andere, OhneArbeitsplaetze() with { Bezeichnung = "Bleibt bei Mandant 100" });
        using (var liste = await demo.GetAsync(U("/api/kalkulation")))
        {
            var beispielId = (await Json(liste)).Zeilen().First(k => k.GetProperty("bezeichnung").GetString() == Beispiel).GetProperty("id").GetGuid();
            using var weg = await demo.DeleteAsync(U($"/api/kalkulation/{beispielId}"));
            Assert.Equal(HttpStatusCode.NoContent, weg.StatusCode);
        }

        using var verboten = await andere.PostAsync(U("/api/system/demo/zuruecksetzen"), null);
        using var zurueck = await demo.PostAsync(U("/api/system/demo/zuruecksetzen"), null);

        Assert.Equal(HttpStatusCode.Forbidden, verboten.StatusCode);
        Assert.Equal(HttpStatusCode.OK, zurueck.StatusCode);

        using var danach = await demo.GetAsync(U("/api/kalkulation"));
        var demoListe = (await Json(danach)).Zeilen().ToList();
        Assert.Equal(["Halter geschweißt, verzinkt", "Rippe 6 mm zum Halter", "Grundplatte 10 mm zum Halter", Beispielkalkulation.Distanzbuchse().Bezeichnung, Beispielkalkulation.Welle().Bezeichnung, Beispiel], demoListe.Select(k => k.GetProperty("bezeichnung").GetString()));
        Assert.All(demoListe, k => Assert.Equal(1, k.GetProperty("version").GetInt32()));

        using var andereDanach = await andere.GetAsync(U("/api/kalkulation"));
        Assert.Contains((await Json(andereDanach)).Zeilen(), k => k.GetProperty("bezeichnung").GetString() == "Bleibt bei Mandant 100");
    }

    [DatenbankFact]
    public async Task Gleichzeitige_Demo_Ruecksetzungen_gelingen_alle_und_lassen_den_Auslieferungszustand_zurueck()
    {
        using var demo = db.Client();
        using (var erste = await demo.PostAsync(U("/api/system/demo/zuruecksetzen"), null))
        {
            Assert.Equal(HttpStatusCode.OK, erste.StatusCode);
        }
        var vorher = await Bestand();

        var antworten = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => demo.PostAsync(U("/api/system/demo/zuruecksetzen"), null)));

        Assert.Equal(Enumerable.Repeat(HttpStatusCode.OK, 4), antworten.Select(a => a.StatusCode));
        Assert.Equal(vorher, await Bestand());

        async Task<string> Bestand()
        {
            var zahlen = new List<long>();
            foreach (var tabelle in (string[])["material.artikel", "partner.partner", "preise.preisliste", "kalkulation.kalkulation", "kalkulation.anfrage", "angebot.angebot", "ressourcen.arbeitsplatz"])
            {
                zahlen.Add(await db.ZaehleAsync($"select count(*) from {{p}}{tabelle} where mandant_nummer = '900'"));
            }
            return string.Join(' ', zahlen);
        }
    }

    /// <summary>Hält die Rücksetzung an, bis der Test sie weiterlässt.</summary>
    private sealed class Haltemodul : IDemodaten
    {
        public SemaphoreSlim Begonnen { get; } = new(0);

        public SemaphoreSlim Weiter { get; } = new(0);

        public int Fertig;

        public Task AnlegenAsync(string mandant, CancellationToken ct = default) => Task.CompletedTask;

        public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
        {
            Begonnen.Release();
            await Weiter.WaitAsync(ct);
            Interlocked.Increment(ref Fertig);
        }
    }

    [DatenbankFact]
    public async Task Eine_begonnene_Demo_Ruecksetzung_laeuft_zu_Ende_und_die_naechste_wartet()
    {
        // Ohne Obergrenze hinge der Test, statt rot zu werden.
        var hoechstens = TimeSpan.FromMinutes(1);
        var modul = new Haltemodul();
        async Task<DemoErgebnis> Zuruecksetzen(CancellationToken ct)
        {
            await using var scope = db.Factory.Services.CreateAsyncScope();
            return await ActivatorUtilities.CreateInstance<DemoMandant>(scope.ServiceProvider, (IEnumerable<IDemodaten>)[modul]).ZuruecksetzenAsync("900", ct);
        }
        using var aufgegeben = new CancellationTokenSource();
        using var ungeduldig = new CancellationTokenSource();

        var erste = Zuruecksetzen(aufgegeben.Token);
        Assert.True(await modul.Begonnen.WaitAsync(hoechstens));
        var zweite = Zuruecksetzen(CancellationToken.None);
        var dritte = Zuruecksetzen(ungeduldig.Token);
        // Der erste Aufrufer gibt mittendrin auf, der dritte beim Warten.
        await aufgegeben.CancelAsync();
        await ungeduldig.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dritte.WaitAsync(hoechstens));
        Assert.False(await modul.Begonnen.WaitAsync(200), "Die zweite Rücksetzung hat neben der ersten begonnen.");

        modul.Weiter.Release();
        Assert.Equal(DemoErgebnis.Zurueckgesetzt, await erste.WaitAsync(hoechstens));
        Assert.True(await modul.Begonnen.WaitAsync(hoechstens));
        modul.Weiter.Release();
        Assert.Equal((DemoErgebnis.Zurueckgesetzt, 2), (await zweite.WaitAsync(hoechstens), modul.Fertig));
    }
}
