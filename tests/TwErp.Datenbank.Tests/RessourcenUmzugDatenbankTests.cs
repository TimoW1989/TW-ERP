using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using TwErp.Kalkulation;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Data.Betrieb;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material;
using TwErp.Ressourcen;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Backlog 2d: Das Modul <c>fertigungsplanung</c> heißt <c>ressourcen</c>. Installationen im Stand v2026.12.1 (Schema
/// <c>fertigungsplanung</c>, Rechte <c>fertigungsplanung.*</c>, noch ohne Ereignisbuch) ziehen beim Migrieren um:
/// Schema samt Daten, Migrationshistorie und Änderungsprotokoll, Rechte in eigenen und mitgelieferten Rollen.
/// Der alte Stand entsteht aus dem heutigen: gleiche Migrationen, nur das Schema hieß anders.
/// </summary>
public sealed class RessourcenUmzugDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private static readonly Guid EigeneRolle = Guid.Parse("0f0e0d0c-0b0a-4908-8706-050403020100");

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    /// <summary>Dienste wie <c>TwErp.Host migrieren</c> (ohne Webhost), Entwicklung ohne Umgebungsmarke.</summary>
    private ServiceProvider Dienste(string praefix)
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
        return dienste.BuildServiceProvider();
    }

    private Task<long> Zaehle(string praefix, string sql) => db.ZaehleAsync(sql.Replace("{q}", praefix, StringComparison.Ordinal));

    private Task Ausfuehren(string praefix, string sql) => db.AusfuehrenAsync(sql.Replace("{q}", praefix, StringComparison.Ordinal));

    /// <summary>Stand v2026.12.1 herstellen: heutiges Schema zurückbenennen, Ereignisbuch und Umbenennung zurücknehmen, alte Schlüssel.</summary>
    private Task AltenStandHerstellen(string q) => Ausfuehren(q, """
        alter schema "{q}ressourcen" rename to "{q}fertigungsplanung";
        drop table "{q}fertigungsplanung".ausgang;
        drop table "{q}fertigungsplanung".eingang;
        drop table "{q}fertigungsplanung".betriebsmittel;
        drop table "{q}fertigungsplanung".energiepreis;
        drop table "{q}fertigungsplanung".presszeit;
        alter table "{q}fertigungsplanung".arbeitsplatz drop column energiebedarf;
        alter table "{q}fertigungsplanung".arbeitsplatz drop column energie_getrennt;
        alter table "{q}fertigungsplanung".arbeitsplatz drop column technologien;
        alter table "{q}fertigungsplanung".arbeitsplatz drop column vorschub_max_mm_min, drop column verfahrweg_x_mm, drop column verfahrweg_y_mm, drop column verfahrweg_z_mm, drop column vakuum_laenge_mm, drop column vakuum_breite_mm;
        alter table "{q}fertigungsplanung".arbeitsplatz drop column saege_schnittlaenge_mm, drop column saege_schnitthoehe_mm, drop column saege_anschlag_mm, drop column saege_teil_min_mm, drop column saege_schnittstufen, drop column saege_plattenmasse_kg, drop column hobel_span_mm;
        alter table "{q}fertigungsplanung".arbeitsplatz drop column saege_klemmrand_mm, drop column press_etagen, drop column press_dicke_von_mm, drop column press_dicke_bis_mm;
        alter table "{q}fertigungsplanung".arbeitsplatzgruppe drop column technologie;
        delete from "{q}fertigungsplanung".__ef_migrations_history where "MigrationId" like '%_Ereignisbuch' or "MigrationId" like '%_Umbenennung' or "MigrationId" like '%_BetriebsmittelEnergie' or "MigrationId" like '%_EnergieGetrennt' or "MigrationId" like '%_Technologien' or "MigrationId" like '%_Arbeitsraum' or "MigrationId" like '%_Partnerzuordnung' or "MigrationId" like '%_SaegeHobel' or "MigrationId" like '%_Pressen' or "MigrationId" like '%_Pressplan' or "MigrationId" like '%_Betriebsmitteluebergabe';
        update "{q}fertigungsplanung".aenderung set aenderungen = replace(aenderungen::text, '"ressourcen.', '"fertigungsplanung.')::jsonb;
        update "{q}benutzer".rolle_berechtigung set schluessel = replace(schluessel, 'ressourcen.', 'fertigungsplanung.') where schluessel like 'ressourcen.%';
        insert into "{q}benutzer".rolle (id, name, beschreibung, mitgeliefert, version) values ('0f0e0d0c-0b0a-4908-8706-050403020100', 'Planer (eigene Rolle)', 'aus v2026.12.1', false, 0);
        insert into "{q}benutzer".rolle_berechtigung (rolle_id, schluessel) values
            ('0f0e0d0c-0b0a-4908-8706-050403020100', 'fertigungsplanung.arbeitsplatz.sehen'),
            ('0f0e0d0c-0b0a-4908-8706-050403020100', 'fertigungsplanung.saetze.sehen'),
            ('0f0e0d0c-0b0a-4908-8706-050403020100', 'fertigungsplanung.kalender.sehen'),
            ('0f0e0d0c-0b0a-4908-8706-050403020100', 'ressourcen.kalender.sehen'),
            ('0f0e0d0c-0b0a-4908-8706-050403020100', 'material.artikel.sehen');
        """);

    [DatenbankFact]
    public async Task Stand_v2026_12_1_zieht_beim_Migrieren_nach_ressourcen_um()
    {
        var q = db.Praefix + "alt_";

        // 1. Heutiger Stand mit Demodaten und einer Satzänderung im Änderungsprotokoll (Feldrecht saetze.sehen).
        Guid platz;
        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q }))
        {
            using var admin = host.Als(Systemrollen.Administrator, "900");
            var liste = (await admin.GetFromJsonAsync<JsonArray>(U("/api/ressourcen/arbeitsplaetze")))!;
            var ap = liste.Select(x => x!.AsObject()).First(x => x["maschinenstundensatzEuro"] is not null);
            platz = ap["id"]!.GetValue<Guid>();
            ap["maschinenstundensatzEuro"] = ap["maschinenstundensatzEuro"]!.GetValue<decimal>() + 7.5m;
            using var aendern = await admin.PutAsJsonAsync(U($"/api/ressourcen/arbeitsplaetze/{platz}"), ap);
            Assert.Equal(HttpStatusCode.OK, aendern.StatusCode);
        }
        var plaetze = await Zaehle(q, """select count(*) from "{q}ressourcen".arbeitsplatz""");
        var eintraege = await Zaehle(q, """select count(*) from "{q}ressourcen".aenderung""");
        Assert.True(plaetze >= 6);
        Assert.True(await Zaehle(q, """select count(*) from "{q}ressourcen".aenderung where aenderungen::text like '%"ressourcen.saetze.sehen"%'""") >= 1);

        // 2. Zurück auf den Stand v2026.12.1.
        await AltenStandHerstellen(q);
        Assert.Equal(0, await Zaehle(q, "select count(*) from pg_namespace where nspname = '{q}ressourcen'"));
        Assert.Equal(4, await Zaehle(q, """select count(*) from "{q}fertigungsplanung".__ef_migrations_history"""));
        Assert.True(await Zaehle(q, """select count(*) from "{q}benutzer".rolle_berechtigung where schluessel like 'fertigungsplanung.%'""") > 3);

        // 3. Migrieren wie twerp-betrieb (TwErp.Host migrieren): zuerst steht nur der Umzug aus.
        await using (var dienste = Dienste(q))
        {
            await using (var scope = dienste.CreateAsyncScope())
            {
                var ressourcen = scope.ServiceProvider.GetServices<IModulDatenbank>().Single(d => d.Schema == q + "ressourcen");
                Assert.Equal([$"Schema {q}fertigungsplanung → {q}ressourcen umbenennen"], await ressourcen.AusstehendeMigrationenAsync());
            }
            var ergebnis = await dienste.MigrierenAsync(markeSetzen: false);
            Assert.True(ergebnis.Angewendet >= 1);
            Assert.Equal(new Migrationsergebnis(0, false), await dienste.MigrierenAsync(markeSetzen: false));
        }

        // Schema samt Daten, Historie (4 alte + Ereignisbuch + Umbenennung + BetriebsmittelEnergie + EnergieGetrennt + Technologien + Arbeitsraum + Partnerzuordnung + SaegeHobel + Pressen + Pressplan + Betriebsmitteluebergabe) und Protokoll umgezogen.
        Assert.Equal(0, await Zaehle(q, "select count(*) from pg_namespace where nspname = '{q}fertigungsplanung'"));
        Assert.Equal(15, await Zaehle(q, """select count(*) from "{q}ressourcen".__ef_migrations_history"""));
        Assert.Equal(2, await Zaehle(q, "select count(*) from information_schema.tables where table_schema = '{q}ressourcen' and table_name in ('ausgang', 'eingang')"));
        Assert.Equal(plaetze, await Zaehle(q, """select count(*) from "{q}ressourcen".arbeitsplatz"""));
        Assert.Equal(eintraege, await Zaehle(q, """select count(*) from "{q}ressourcen".aenderung"""));
        Assert.Equal(0, await Zaehle(q, """select count(*) from "{q}ressourcen".aenderung where aenderungen::text like '%fertigungsplanung.%'"""));

        // 4. Start: Rollenabgleich schreibt die Rechte um (eigene Rolle ohne Doppel, mitgelieferte aus dem Manifest).
        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q }))
        {
            using var admin = host.Als(Systemrollen.Administrator, "900");
            Assert.Equal(0, await Zaehle(q, """select count(*) from "{q}benutzer".rolle_berechtigung where schluessel like 'fertigungsplanung.%'"""));
            var eigene = await RechteAsync(q, EigeneRolle);
            Assert.Equal(["material.artikel.sehen", "ressourcen.arbeitsplatz.sehen", "ressourcen.kalender.sehen", "ressourcen.saetze.sehen"], eigene);
            Assert.True(await Zaehle(q, """select count(*) from "{q}benutzer".rolle_berechtigung r join "{q}benutzer".rolle o on o.id = r.rolle_id where o.name = 'Arbeitsvorbereitung' and r.schluessel like 'ressourcen.%'""") >= 9);

            // Alte Protokolleinträge bleiben lesbar: Sätze mit Feldrecht sichtbar, ohne Feldrecht weiterhin verborgen.
            var mitRecht = await FelderAsync(admin, platz);
            Assert.Contains(mitRecht, f => f.Contains("stundensatz", StringComparison.OrdinalIgnoreCase));
            using var werker = host.Als(Systemrollen.Werker, "900");
            Assert.DoesNotContain(await FelderAsync(werker, platz), f => f.Contains("stundensatz", StringComparison.OrdinalIgnoreCase));
        }
    }

    [DatenbankFact]
    public async Task Altes_und_neues_Schema_zugleich_bricht_den_Umzug_ab()
    {
        var q = db.Praefix + "dop_";
        await Ausfuehren(q, """create schema "{q}fertigungsplanung"; create schema "{q}ressourcen";""");
        await using var dienste = Dienste(q);
        var fehler = await Assert.ThrowsAsync<InvalidOperationException>(() => dienste.MigrierenAsync(markeSetzen: false));
        Assert.Contains("lässt sich nicht übernehmen", fehler.Message, StringComparison.Ordinal);
        // Nichts verloren: beide Schemas stehen noch.
        Assert.Equal(2, await Zaehle(q, "select count(*) from pg_namespace where nspname in ('{q}fertigungsplanung', '{q}ressourcen')"));
    }

    private async Task<List<string>> RechteAsync(string q, Guid rolle)
    {
        var rechte = new List<string>();
        foreach (var schluessel in new[] { "material.artikel.sehen", "ressourcen.arbeitsplatz.sehen", "ressourcen.kalender.sehen", "ressourcen.saetze.sehen", "fertigungsplanung.arbeitsplatz.sehen" })
        {
            var anzahl = await Zaehle(q, $"""select count(*) from "{q}benutzer".rolle_berechtigung where rolle_id = '{rolle}' and schluessel = '{schluessel}'""");
            for (var i = 0; i < anzahl; i++)
            {
                rechte.Add(schluessel);
            }
        }
        Assert.Equal(rechte.Count, await Zaehle(q, $"""select count(*) from "{q}benutzer".rolle_berechtigung where rolle_id = '{rolle}'"""));
        return rechte;
    }

    private static async Task<List<string>> FelderAsync(HttpClient client, Guid platz)
    {
        using var antwort = await client.GetAsync(U($"/api/ressourcen/arbeitsplaetze/{platz}/aenderungen"));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var zeilen = await antwort.Content.ReadFromJsonAsync<JsonElement>();
        return [.. zeilen.EnumerateArray().SelectMany(z => z.GetProperty("felder").EnumerateArray()).Select(f => f.GetProperty("feld").GetString() ?? "")];
    }
}
