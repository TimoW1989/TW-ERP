using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using TwErp.Kalkulation;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Data.Betrieb;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Material;
using TwErp.Ressourcen;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Backlog 3, Migration M1–M4: Kalkulationen aus v2026.12.5 (ein Gesamtsatz, Fremdleistungen je Stück, Sondereinzelkosten
/// je Los) ziehen in den Rechenkern um und behalten ihren Preis als Schnappschuss „Regelwerk 1“, bis sie neu gesichert werden.
/// Der alte Stand entsteht aus dem heutigen über die Down-Migration (prüft sie zugleich).
/// </summary>
public sealed class KalkulationAltbestandDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string VorRechenkern = "20261221155105_Ereignisbuch";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private (ServiceProvider Dienste, Type Kontext) Dienste(string praefix)
    {
        var konfiguration = db.Konfiguration();
        konfiguration["Datenbank:SchemaPraefix"] = praefix;
        var k = new ConfigurationBuilder().AddInMemoryCollection(konfiguration).Build();
        var dienste = new ServiceCollection();
        dienste.AddSingleton<IConfiguration>(k);
        dienste.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = Environments.Development });
        dienste.AddLogging();
        var katalog = new ModuleCatalog([new MaterialModule(), new KalkulationModule(), new RessourcenModule()]);
        dienste.AddSingleton(katalog);
        dienste.AddKernDatenbank();
        dienste.AddBenutzerverwaltung();
        foreach (var modul in katalog.Modules)
        {
            modul.RegisterServices(dienste, k);
        }
        // Der Kontext des Moduls ist intern: über die Registrierung finden.
        var kontext = dienste.First(d => d.ServiceType.IsSubclassOf(typeof(ModulDbContext)) && d.ServiceType.Name == "KalkulationDbContext").ServiceType;
        return (dienste.BuildServiceProvider(), kontext);
    }

    private Task<long> Zaehle(string q, string sql) => db.ZaehleAsync(sql.Replace("{q}", q, StringComparison.Ordinal));

    private Task Ausfuehren(string q, string sql) => db.AusfuehrenAsync(sql.Replace("{q}", q, StringComparison.Ordinal));

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    /// <summary>Paket R1: der Freitext zum Material zählt zu den Kosten, auch in schon geschriebenen Protokollzeilen.</summary>
    [DatenbankFact]
    public async Task Alte_Protokollzeilen_zum_Materialhinweis_bekommen_das_Feldrecht()
    {
        var q = db.Praefix + "mh_";
        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q }))
        {
            host.CreateClient().Dispose();
        }
        const string Alt = """[{"feld":"Losgroesse","alt":"1","neu":"2","berechtigung":null},{"feld":"Material.Hinweis","alt":null,"neu":"2 kg x 1,20 EUR/kg","berechtigung":null}]""";
        var (dienste, kontext) = Dienste(q);
        await using (dienste)
        {
            await using (var scope = dienste.CreateAsyncScope())
            {
                await ((DbContext)scope.ServiceProvider.GetRequiredService(kontext)).GetService<IMigrator>().MigrateAsync("20261221214253_Kalkulationsschema");
            }
            await Ausfuehren(q, $"""insert into "{q}kalkulation".aenderung (id, zeit, mandant_nummer, benutzer_name, objektart, objektschluessel, aktion, aenderungen) values (gen_random_uuid(), now(), '900', 'alt', 'Kalkulation', '1', 'Geändert', '{Alt}')""");
            Assert.True((await dienste.MigrierenAsync(markeSetzen: false)).Angewendet >= 1);
        }

        await using var neustart = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        async Task<JsonElement> Zeile(string rolle)
        {
            using var client = neustart.Als(rolle, "900");
            var id = (await Json(await client.GetAsync(U("/api/kalkulation?nummer=1")))).Zeilen().Single().GetProperty("id").GetGuid();
            return (await Json(await client.GetAsync(U($"/api/kalkulation/{id}/aenderungen")))).EnumerateArray().Single(z => z.GetProperty("benutzer").GetString() == "alt");
        }
        var vertrieb = await Zeile(Systemrollen.Vertrieb);
        Assert.Equal(["Losgroesse"], vertrieb.GetProperty("felder").EnumerateArray().Select(f => f.GetProperty("feld").GetString()));
        Assert.Equal(1, vertrieb.GetProperty("verborgen").GetInt32());
        Assert.Equal(["Losgroesse", "Material.Hinweis"], (await Zeile(Systemrollen.Arbeitsvorbereitung)).GetProperty("felder").EnumerateArray().Select(f => f.GetProperty("feld").GetString()));
    }

    [DatenbankFact]
    public async Task Altbestand_behaelt_den_Preis_als_Schnappschuss_Regelwerk_1_bis_zum_neuen_Sichern()
    {
        var q = db.Praefix + "rw1_";
        var konsole = Beispielkalkulation.Konsole().Bezeichnung;

        // 1. Heutiger Stand mit Demodaten, dann die Kalkulation zurück auf v2026.12.5 (Down-Migration).
        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q, ["Kalkulation:AltbestandBeimStart"] = "false" }))
        {
            host.CreateClient().Dispose();
        }
        var (dienste, kontext) = Dienste(q);
        await using (dienste)
        {
            await using (var scope = dienste.CreateAsyncScope())
            {
                var ctx = (DbContext)scope.ServiceProvider.GetRequiredService(kontext);
                await ctx.GetService<IMigrator>().MigrateAsync(VorRechenkern);
            }
            Assert.Equal(1, await Zaehle(q, $"""select count(*) from "{q}kalkulation".fremdleistung f join "{q}kalkulation".kalkulation k on k.id = f.kalkulation_id where k.bezeichnung = '{konsole}' and f.preis_je_stueck = 3.99"""));
            Assert.Equal(1, await Zaehle(q, $"""select count(*) from "{q}kalkulation".kalkulation where bezeichnung = '{konsole}' and sondereinzelkosten_fertigung_je_los = 45"""));
            Assert.Equal(4, await Zaehle(q, $"""select count(*) from "{q}kalkulation".arbeitsgang a join "{q}kalkulation".kalkulation k on k.id = a.kalkulation_id where k.bezeichnung = '{konsole}' and a.stundensatz_euro in (145, 58, 95, 72)"""));

            // Altbestand mit Losgröße 1: bisher 202,36 € (Regelwerk 1), neu 202,35 €.
            await Ausfuehren(q, $"""update "{q}kalkulation".kalkulation set losgroesse = 1 where bezeichnung = '{konsole}'""");

            // 2. Migrieren wie twerp-betrieb.
            Assert.True((await dienste.MigrierenAsync(markeSetzen: false)).Angewendet >= 1);
        }

        var anzahl = await Zaehle(q, """select count(*) from "{q}kalkulation".kalkulation""");
        Assert.True(anzahl >= 3);
        Assert.Equal(anzahl, await Zaehle(q, """select count(*) from "{q}kalkulation".kalkulation where regelwerk = 1 and schnappschuss is null and preiseinheit = 1"""));
        Assert.Equal(0, await Zaehle(q, "select count(*) from information_schema.tables where table_schema = '{q}kalkulation' and table_name = 'fremdleistung'"));
        Assert.Equal(1, await Zaehle(q, $"""select count(*) from "{q}kalkulation".einmalkosten e join "{q}kalkulation".kalkulation k on k.id = e.kalkulation_id where k.bezeichnung = '{konsole}' and e.betrag_euro = 45 and e.je_los and e.verrechnung = 'Umlegen'"""));
        Assert.Equal(1, await Zaehle(q, $"""select count(*) from "{q}kalkulation".arbeitsgang a join "{q}kalkulation".kalkulation k on k.id = a.kalkulation_id where k.bezeichnung = '{konsole}' and a.fremd_basis = 'JeStueck' and a.fremd_preis_euro = 3.99 and a.nummer = '0050' and a.position = 5"""));
        Assert.Equal(0, await Zaehle(q, """select count(*) from "{q}kalkulation".arbeitsgang where fremd_basis is null and not satz_ungeteilt"""));

        // 3. Start: Schnappschüsse Regelwerk 1 werden geschrieben (ohne Protokoll, Version bleibt).
        var versionen = await Zaehle(q, """select sum(version) from "{q}kalkulation".kalkulation""");
        await using var neustart = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var admin = neustart.Als(Systemrollen.Administrator, "900");
        var liste = (await Json(await admin.GetAsync(U("/api/kalkulation")))).Zeilen().ToList();
        Assert.Equal(anzahl, await Zaehle(q, """select count(*) from "{q}kalkulation".kalkulation where schnappschuss is not null"""));
        Assert.Equal(versionen, await Zaehle(q, """select sum(version) from "{q}kalkulation".kalkulation"""));

        var alt = liste.Single(k => k.GetProperty("bezeichnung").GetString() == konsole);
        Assert.Equal((1, 202.36m), (alt.GetProperty("regelwerk").GetInt32(), alt.GetProperty("preisJePreiseinheit").GetDecimal()));

        // KA02: Schnappschuss „Stand von damals“ und die Neuberechnung nebeneinander; Abgleich meldet die ungeteilten Sätze.
        var id = alt.GetProperty("id").GetGuid();
        var detail = await Json(await admin.GetAsync(U($"/api/kalkulation/{id}")));
        Assert.Equal(202.36m, detail.GetProperty("schnappschuss").GetProperty("verkaufspreisJeStueck").GetDecimal());
        Assert.Equal(202.35m, detail.GetProperty("ergebnis").GetProperty("preisJePreiseinheit").GetDecimal());
        Assert.All(detail.GetProperty("abgleich").EnumerateArray(), a => Assert.True(a.GetProperty("ungeteilt").GetBoolean() && a.GetProperty("abweichung").GetBoolean()));

        // Vertrieb sieht den Belegwert des Schnappschusses, nicht dessen Schema und Herstellkosten.
        using var vertrieb = neustart.Als(Systemrollen.Vertrieb, "900");
        var gefiltert = (await Json(await vertrieb.GetAsync(U($"/api/kalkulation/{id}")))).GetProperty("schnappschuss");
        Assert.False(gefiltert.TryGetProperty("schema", out _) || gefiltert.TryGetProperty("herstellkostenJeStueck", out _) || gefiltert.TryGetProperty("verkaufspreisJeStueck", out _));
        Assert.Equal(202.36m, gefiltert.GetProperty("preisJePreiseinheit").GetDecimal());

        // Migration M5: alle Kalkulationen auf STANDARD 1, Mandanten mit Standardschema, Zuschläge = Vorgaben → keine Übersteuerung.
        Assert.Equal(anzahl, await Zaehle(q, """select count(*) from "{q}kalkulation".kalkulation where schema_kennung = 'STANDARD' and schema_version = 1 and saetze = '[]'::jsonb"""));
        Assert.True(await Zaehle(q, """select count(*) from "{q}kalkulation".schema where kennung = 'STANDARD' and schema_version = 1 and status = 'Aktiv' and vorgabe""") >= 1);
        Assert.Equal(0, await Zaehle(q, "select count(*) from information_schema.columns where table_schema = '{q}kalkulation' and table_name = 'kalkulation' and column_name = 'zuschlaege'"));

        // 4. Neu sichern: Regelwerk 2 mit Schnappschuss (Schema STANDARD 1 und Ergebnis eingefroren), neuer Preis.
        var auftrag = detail.GetProperty("auftrag").Deserialize<Kalkulationsauftrag>(JsonSerializerOptions.Web)!;
        var version = detail.GetProperty("version").GetInt32();
        var gesichert = await Json(await admin.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new { version, auftrag }));
        Assert.Equal(Rechenkern.Regelwerk, gesichert.GetProperty("regelwerk").GetInt32());
        var stand = gesichert.GetProperty("schnappschuss");
        Assert.Equal(Rechenkern.Regelwerk, stand.GetProperty("regelwerk").GetInt32());
        Assert.Equal("STANDARD", stand.GetProperty("schemaBezug").GetProperty("kennung").GetString());
        Assert.Equal(202.35m, stand.GetProperty("preisJePreiseinheit").GetDecimal());
        Assert.Equal(202.35m, stand.GetProperty("ergebnis").GetProperty("preisJePreiseinheit").GetDecimal());
        var nachher = (await Json(await admin.GetAsync(U($"/api/kalkulation?nummer={alt.GetProperty("nummer").GetInt32()}")))).Zeilen().Single();
        Assert.Equal((2, 202.35m), (nachher.GetProperty("regelwerk").GetInt32(), nachher.GetProperty("preisJePreiseinheit").GetDecimal()));
    }

    private const string VorVersionen = "20261222201647_Fraesrichtwerte";

    /// <summary>
    /// Migration M6 mit dem Stand v2026.12.17: jede Kalkulation wird unverändert Version 1 in Arbeit, Preis und Schnappschuss bleiben bis
    /// aufs Zeichen gleich, danach lässt sie sich öffnen, sichern und als neue Version führen. Zweimal migrieren ändert nichts mehr;
    /// zurück und wieder vor behält je Nummer die neueste Version.
    /// </summary>
    [DatenbankFact]
    public async Task Altbestand_wird_Version_1_mit_demselben_Preis_und_Schnappschuss()
    {
        var q = db.Praefix + "m6_";
        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q }))
        {
            host.CreateClient().Dispose();
        }
        const string Fingerabdruck = """select coalesce(sum(('x' || substr(md5(id::text || version::text || coalesce(schnappschuss::text, '') || material::text || losgroesse::text || positionswert::text || geaendert_am::text), 1, 8))::bit(32)::bigint), 0) from "{q}kalkulation".kalkulation""";
        var (dienste, kontext) = Dienste(q);
        await using (dienste)
        {
            async Task Bis(string migration)
            {
                await using var scope = dienste.CreateAsyncScope();
                await ((DbContext)scope.ServiceProvider.GetRequiredService(kontext)).GetService<IMigrator>().MigrateAsync(migration);
            }
            // Baugruppen gab es damals nicht; zurück migriert verlöre die Demobaugruppe ihre Teile.
            await Ausfuehren(q, """delete from "{q}kalkulation".kalkulation k where exists (select 1 from "{q}kalkulation".unterteil u where u.kalkulation_id = k.id)""");
            await Bis(VorVersionen);
            // Stand v2026.12.17: Schnappschuss ohne Staffel und ohne Material.
            await Ausfuehren(q, """update "{q}kalkulation".kalkulation set schnappschuss = (schnappschuss - 'staffel') #- '{ergebnis,material}'""");
            var anzahl = await Zaehle(q, """select count(*) from "{q}kalkulation".kalkulation""");
            var vorher = await Zaehle(q, Fingerabdruck);

            Assert.True((await dienste.MigrierenAsync(markeSetzen: false)).Angewendet >= 1);
            Assert.Equal(vorher, await Zaehle(q, Fingerabdruck));
            Assert.Equal(anzahl, await Zaehle(q, $"""select count(*) from "{q}kalkulation".kalkulation where versionsnummer = 1 and status = 'InArbeit' and ohne_artikel and artikel is null and aenderungsgrund = '{Versionsregeln.GrundAltbestand}'"""));
            Assert.Equal(0, await Zaehle(q, """select count(*) from "{q}kalkulation".arbeitsgang where zeitbezug <> 'JeTeil'"""));
            Assert.Equal(0, (await dienste.MigrierenAsync(markeSetzen: false)).Angewendet);

            await Bis(VorVersionen);
            Assert.Equal(vorher, await Zaehle(q, Fingerabdruck));
            Assert.True((await dienste.MigrierenAsync(markeSetzen: false)).Angewendet >= 1);
            Assert.Equal(vorher, await Zaehle(q, Fingerabdruck));
            // Die Suche läuft über die neu berechnete Spalte samt Index.
            Assert.Equal(1, await Zaehle(q, "select count(*) from pg_indexes where schemaname = '{q}kalkulation' and indexname = 'ix_kalkulation_suche'"));
        }

        await using var neustart = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var kalkulator = neustart.Als(Systemrollen.Kalkulator, "900");
        // Der Neustart legt die fehlende Demobaugruppe neu an; sie ist kein Altbestand.
        foreach (var zeile in (await Json(await kalkulator.GetAsync(U("/api/kalkulation")))).Zeilen().Where(z => z.GetProperty("bezeichnung").GetString() != "Halter geschweißt, verzinkt").ToList())
        {
            var id = zeile.GetProperty("id").GetGuid();
            var k = await Json(await kalkulator.GetAsync(U($"/api/kalkulation/{id}")));
            Assert.Equal(1, k.GetProperty("fassung").GetProperty("versionsnummer").GetInt32());
            Assert.Equal(["artikel", "ergebnis"], k.GetProperty("fassung").GetProperty("freigabehindernisse").EnumerateObject().Select(h => h.Name).Order());
            // Unverändert neu gesichert: derselbe Preis, jetzt mit Staffel.
            using var put = await kalkulator.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new { version = k.GetProperty("version").GetInt32(), auftrag = k.GetProperty("auftrag") });
            var danach = await Json(put);
            Assert.Equal(zeile.GetProperty("preisJePreiseinheit").GetDecimal(), danach.GetProperty("ergebnis").GetProperty("preisJePreiseinheit").GetDecimal());
            Assert.True(danach.GetProperty("schnappschuss").GetProperty("staffel").GetArrayLength() >= 1);
        }

        // Down mit mehreren Versionen: die neueste bleibt.
        var (dienste2, kontext2) = Dienste(q);
        await using (dienste2)
        {
            await Ausfuehren(q, """
                insert into "{q}kalkulation".kalkulation (id, mandant_nummer, nummer, versionsnummer, status, bezeichnung, losgroesse, preiseinheit, einstellteile, ausschuss_prozent, regelwerk, material, erstellt_am, geaendert_am, version)
                select gen_random_uuid(), mandant_nummer, nummer, 2, 'Verworfen', 'Fassung 2', losgroesse, preiseinheit, 0, 0, regelwerk, material, now(), now(), 1 from "{q}kalkulation".kalkulation where nummer = 1
                """);
            await using var scope = dienste2.CreateAsyncScope();
            await ((DbContext)scope.ServiceProvider.GetRequiredService(kontext2)).GetService<IMigrator>().MigrateAsync(VorVersionen);
            Assert.Equal(1, await Zaehle(q, """select count(*) from "{q}kalkulation".kalkulation where nummer = 1 and bezeichnung = 'Fassung 2'"""));
            Assert.Equal(0, await Zaehle(q, """select count(*) from (select 1 from "{q}kalkulation".kalkulation group by mandant_nummer, nummer having count(*) > 1) x"""));
        }
    }
}
