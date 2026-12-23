using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using TwErp.Kalkulation;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Data.Betrieb;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Material;
using TwErp.Ressourcen;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Umstellung auf Artikelarten und Nummernkreise mit echten Altdaten: Demodaten im Stand v2026.12.10 (Datei
/// <c>Altstand/material-v2026.12.10.sql</c>), eigene Artikel im Demomandanten und ein Mandant 100 mit handvergebenen Nummern,
/// auch mitten in den neuen Bereichen. Nur der Demomandant wird umnummeriert.
/// </summary>
public sealed class ArtikelumstellungDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string VorArtikelarten = "20261221231606_ChargenUeberbuchung";
    private const string VorBereich = "20261221155030_NummernkreisEreignisse";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private Task<long> Zaehle(string q, string sql) => db.ZaehleAsync(sql.Replace("{q}", q, StringComparison.Ordinal));

    private Task Ausfuehren(string q, string sql) => db.AusfuehrenAsync(sql.Replace("{q}", q, StringComparison.Ordinal));

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static async Task<List<JsonElement>> Liste(HttpClient client, string pfad)
    {
        using var antwort = await client.GetAsync(U(pfad));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        return [.. (await Json(antwort)).Zeilen()];
    }

    private static string? T(JsonElement e, string feld) => e.GetProperty(feld).ValueKind == JsonValueKind.Null ? null : e.GetProperty(feld).ToString();

    /// <summary>Dienste wie <c>TwErp.Host migrieren</c> (ohne Webhost).</summary>
    private (ServiceProvider Dienste, Type Material) Dienste(string praefix)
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
        var kontext = dienste.First(d => d.ServiceType.IsSubclassOf(typeof(ModulDbContext)) && d.ServiceType.Name == "MaterialDbContext").ServiceType;
        return (dienste.BuildServiceProvider(), kontext);
    }

    private static async Task<int> NachAsync(IServiceProvider dienste, Type kontext, string migration)
    {
        await using var scope = dienste.CreateAsyncScope();
        return ((DbContext)scope.ServiceProvider.GetRequiredService(kontext)).Database.GetMigrations().Count(m => string.CompareOrdinal(m, migration) > 0);
    }

    private static async Task WandernAsync(ServiceProvider dienste, Type kontext, string ziel)
    {
        await using var scope = dienste.CreateAsyncScope();
        await ((DbContext)scope.ServiceProvider.GetRequiredService(kontext)).GetService<IMigrator>().MigrateAsync(ziel);
    }

    /// <summary>
    /// Mandant 100 (kein Demo) und eigene Artikel im Demomandanten, abgeleitet aus den Altdaten: Nummern von Hand, zum Teil mitten in
    /// einem neuen Bereich, am Ende eines Bereichs oder im Bereich einer anderen Art.
    /// </summary>
    private const string Handvergeben = """
        insert into "{q}kern".mandant (nummer, name, ist_demo, gesperrt) values ('900', 'Demo Lohnfertigung GmbH', true, false), ('100', 'Altbestand (Test)', false, false);
        insert into "{q}material".werkstoff select gen_random_uuid(), '100', nummer, bezeichnung, kurzname, art, dichte_gcm3, zerspanungsgruppe, norm, werkstoffnummer, gesperrt, erstellt_am, geaendert_am, version
          from "{q}material".werkstoff where mandant_nummer = '900';
        create temp table neu (mandant text, nummer text, vorlage text, versatz int);
        insert into neu values ('100', '50000001', '100011', 1), ('100', '50000002', '100016', 2), ('100', '50000004', '100016', 3), ('100', '59999999', '100016', 4),
          ('100', '30000001', '100001', 5), ('100', 'HAND-7', '100001', 6), ('100', '10000001', '100010', 7), ('100', '20000001', '100005', 8), ('100', 'ALT-ZU', '100014', 9),
          ('900', 'EIGEN-1', '100005', 1), ('900', '50000001', '100016', 2), ('900', '30000002', '100001', 3);
        insert into "{q}material".artikel (id, mandant_nummer, nummer, bezeichnung, art, werkstoff_id, form, mass1, mass2, mass3, laenge, breite, dichte_gcm3, farbe, sorte,
            zeichnungsnummer, zeichnungsindex, zeichnungsteil, rezyklat, chargenpflichtig, basiseinheit, lagereinheit, einkaufseinheit, verkaufseinheit, gesperrt, erstellt_am, geaendert_am, version)
          select gen_random_uuid(), n.mandant, n.nummer, 'Hand ' || a.bezeichnung, a.art, w2.id, a.form, a.mass1, a.mass2, a.mass3, a.laenge, a.breite, a.dichte_gcm3, a.farbe, a.sorte,
            a.zeichnungsnummer, a.zeichnungsindex, a.zeichnungsteil, a.rezyklat, true, a.basiseinheit,
            case when a.lagereinheit in ('KARTON') then 'KG' else a.lagereinheit end, null, a.verkaufseinheit, false, a.erstellt_am + n.versatz * interval '1 minute', a.geaendert_am, 1
          from neu n join "{q}material".artikel a on a.mandant_nummer = '900' and a.nummer = n.vorlage
            left join "{q}material".werkstoff w on w.id = a.werkstoff_id left join "{q}material".werkstoff w2 on w2.mandant_nummer = n.mandant and w2.nummer = w.nummer;
        insert into "{q}material".artikel_einheit (id, artikel_id, einheit, zaehler, nenner, herkunft)
          select gen_random_uuid(), z.id, e.einheit, e.zaehler, e.nenner, e.herkunft
          from neu n join "{q}material".artikel z on z.mandant_nummer = n.mandant and z.nummer = n.nummer join "{q}material".artikel a on a.mandant_nummer = '900' and a.nummer = n.vorlage
            join "{q}material".artikel_einheit e on e.artikel_id = a.id where e.einheit <> 'KARTON';
        insert into "{q}material".artikel_index (id, artikel_id, index, status, gueltig_ab, aenderungsgrund, freigegeben_am, erstellt_am)
          select gen_random_uuid(), z.id, i.index, i.status, i.gueltig_ab, i.aenderungsgrund, i.freigegeben_am, i.erstellt_am
          from neu n join "{q}material".artikel z on z.mandant_nummer = n.mandant and z.nummer = n.nummer join "{q}material".artikel a on a.mandant_nummer = '900' and a.nummer = n.vorlage
            join "{q}material".artikel_index i on i.artikel_id = a.id;
        insert into "{q}material".charge (id, mandant_nummer, nummer, artikel_id, artikel_nummer, artikel_index, stufe, menge, einheit, masse_kg, masse_herkunft, masse_rechenweg,
            rezyklat_anteil_prozent, entstanden_am, status, erstellt_am, geaendert_am, version)
          select gen_random_uuid(), z.mandant_nummer, 'ALT-' || z.nummer, z.id, z.nummer, z.zeichnungsindex, 'Fertigungslos', 5, 'STK', 1, 'Umrechnung', 'alt', 0, date '2026-12-01', 'Frei', now(), now(), 1
          from "{q}material".artikel z where (z.mandant_nummer, z.nummer) in (('100', '50000001'), ('900', '50000001'));
        insert into "{q}material".aenderung (id, zeit, mandant_nummer, benutzer_name, objektart, objektschluessel, aktion, aenderungen)
          select gen_random_uuid(), geaendert_am + interval '1 second', '900', 'demo.av', 'Artikel', '100005', 'Geändert', '[{"feld":"Bezeichnung","alt":"alt","neu":"neu","berechtigung":null}]'
          from "{q}material".artikel where mandant_nummer = '900' and nummer = '100005';
        drop table neu;
        """;

    /// <summary>Datenbank im Stand v2026.12.10 mit Demodaten, eigenen Artikeln und Mandant 100; danach migriert wie <c>twerp-betrieb</c>.</summary>
    private async Task AltstandMigrierenAsync(string q)
    {
        var (dienste, material) = Dienste(q);
        await using (dienste)
        {
            await WandernAsync(dienste, typeof(KernDbContext), VorBereich);
            await WandernAsync(dienste, material, VorArtikelarten);
            await Ausfuehren(q, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Altstand", "material-v2026.12.10.sql")));
            await Ausfuehren(q, Handvergeben);
            Assert.True((await dienste.MigrierenAsync(markeSetzen: false)).Angewendet >= 2);
            // Die Schlüssel der Dublettenprüfung stehen schon hier, nicht erst beim Start: Den misst der Health-Check des Updates.
            Assert.Equal((0, true), ((int)await Zaehle(q, """select count(*) from "{q}material".artikel where dublettenregel = 0"""), await Zaehle(q, """select count(*) from "{q}material".artikel""") > 5));
            Assert.Equal(0, (await dienste.MigrierenAsync(markeSetzen: false)).Angewendet);
        }
    }

    private static readonly string[] Eigene = ["EIGEN-1", "50000001", "30000002"];

    private static readonly string[] Handnummern = ["10000001", "20000001", "30000001", "50000001", "50000002", "50000004", "59999999", "ALT-ZU", "HAND-7"];

    [DatenbankFact]
    public async Task Fremder_Mandant_behaelt_seine_Nummern_und_neue_Artikel_kollidieren_nicht()
    {
        var q = db.Praefix + "um1_";
        await AltstandMigrierenAsync(q);
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var client = host.Als(Systemrollen.Administrator, "100");

        var alle = await Liste(client, "/api/material/artikel");
        Assert.Equal(Handnummern, alle.Select(a => T(a, "nummer")!).Order(StringComparer.Ordinal));
        Assert.All(alle, a => Assert.Equal(("Freigegeben", null), (T(a, "status"), T(a, "altnummer"))));
        var nach = alle.ToDictionary(a => T(a, "nummer")!);
        Assert.Equal(("Fertigteil", null, "0.032400000"), (T(nach["50000001"], "art"), T(nach["50000001"], "vorlage"), T(nach["50000001"], "stueckgewichtKg")));
        Assert.Equal(("Rohstoff", "pulverlack"), (T(nach["10000001"], "art"), T(nach["10000001"], "vorlage")));
        Assert.Equal(("Halbzeug", "stange"), (T(nach["30000001"], "art"), T(nach["30000001"], "vorlage")));
        Assert.Equal(("Eigenhalbzeug", "pressplatte", "Gehobelt"), (T(nach["ALT-ZU"], "art"), T(nach["ALT-ZU"], "vorlage"), T(nach["ALT-ZU"], "oberflaeche")));

        // Bestehende Artikel bleiben voll benutzbar: ändern (auch der formatlose Träger ohne Länge und Breite), Charge anlegen.
        foreach (var nummer in Handnummern)
        {
            var a = JsonNode.Parse(nach[nummer].GetRawText())!.AsObject();
            a["bezeichnung"] = $"geändert {nummer}";
            a["einheiten"] = new JsonArray([.. a["einheiten"]!.AsArray().Where(e => e!["herkunft"]!.GetValue<string>() == "Manuell" && nach[nummer].GetProperty("stueckgewichtKg").ValueKind == JsonValueKind.Null).Select(e => e!.DeepClone())]);
            using var put = await client.PutAsJsonAsync(U($"/api/material/artikel/{T(nach[nummer], "id")}"), a);
            Assert.True(put.StatusCode == HttpStatusCode.OK, $"{nummer}: {await put.Content.ReadAsStringAsync()}");
        }
        using var charge = await client.PostAsJsonAsync(U("/api/material/chargen"), new { artikel = "59999999", stufe = "Fertigungslos", menge = 3m, einheit = "STK" });
        Assert.True(charge.StatusCode == HttpStatusCode.Created, await charge.Content.ReadAsStringAsync());
        Assert.Equal(1, await Zaehle(q, """select count(*) from "{q}material".charge where mandant_nummer = '100' and artikel_nummer = '50000001'"""));

        // Neue Teile: 50000001/2 sind vergeben → 50000003, 50000004 ist vergeben → 50000005, obwohl 59999999 belegt ist.
        static object Teil(int i) => new { bezeichnung = $"Neu {i}", vorlage = "fertigteil-sonstig", werkstoff = "C45", basiseinheit = "STK" };
        var neue = new List<string?>();
        for (var i = 0; i < 3; i++)
        {
            using var post = await client.PostAsJsonAsync(U("/api/material/artikel"), Teil(i));
            Assert.True(post.StatusCode == HttpStatusCode.Created, await post.Content.ReadAsStringAsync());
            neue.Add(T(await Json(post), "nummer"));
        }
        Assert.Equal(["50000003", "50000005", "50000006"], neue);
        // Eine Stange im Bereich 3 stört den Kreis 2 nicht; die Platte auf 20000001 schon.
        using var stange = await client.PostAsJsonAsync(U("/api/material/artikel"), new { bezeichnung = "Rund 20", vorlage = "stange", form = "StangeRund", mass1 = 20m, werkstoff = "C45", basiseinheit = "KG" });
        Assert.Equal("20000002", T(await Json(stange), "nummer"));
        Assert.Equal(1, await Zaehle(q, """select count(*) from "{q}material".aenderung where mandant_nummer = '100' and objektschluessel = '10000001' and aenderungen::text like '%Hilfsstoff%'"""));
        Assert.Equal(0, await Zaehle(q, """select count(*) from "{q}material".aenderung where mandant_nummer = '100' and aenderungen::text like '%Umnummerierung%'"""));
    }

    [DatenbankFact]
    public async Task Demomandant_wird_einmal_umnummeriert_Traeger_loesen_sich_auf()
    {
        var q = db.Praefix + "um2_";
        await AltstandMigrierenAsync(q);
        var chargen = await Zaehle(q, """select count(*) from "{q}material".charge where mandant_nummer = '900'""");
        for (var start = 1; start <= 2; start++)
        {
            await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
            using var client = host.Als(Systemrollen.Administrator, "900");
            var alle = await Liste(client, "/api/material/artikel?auswahl=Alle");
            var nach = alle.ToDictionary(a => T(a, "nummer")!);

            Assert.All(nach.Keys, n => Assert.Matches("^[1-9][0-9]{7}$", n));
            Assert.All(alle, a => Assert.StartsWith(T(a, "ziffer")!, T(a, "nummer"), StringComparison.Ordinal));
            Assert.Equal(("100005", "pressplatte"), (T(nach["30000001"], "altnummer"), T(nach["30000001"], "vorlage")));
            Assert.Equal(("100011", "drehteil", "Z-2041-07", "B"), (T(nach["50000001"], "altnummer"), T(nach["50000001"], "vorlage"), T(nach["50000001"], "zeichnungsnummer"), T(nach["50000001"], "zeichnungsindex")));
            Assert.Equal(("100016", "Z-2041-12", "A"), (T(nach["50000002"], "altnummer"), T(nach["50000002"], "zeichnungsnummer"), T(nach["50000002"], "zeichnungsindex")));
            Assert.Equal(("2000.000", "1000.000"), (T(nach["30000002"], "laenge"), T(nach["30000002"], "breite")));
            Assert.DoesNotContain(alle, a => T(a, "altnummer") is "100014" or "100015");
            Assert.Equal(9, alle.Select(a => T(a, "art")).Distinct().Count());

            // Eigene Artikel im Demomandanten rücken hinter die Demodaten, auch wenn sie eine Demonummer trugen.
            Assert.Equal(["30000006", "50000007", "20000005"], Eigene.Select(alt => T(alle.Single(a => T(a, "altnummer") == alt), "nummer")));

            // Chargen hängen vollständig um: Zuschnitte und Reststück auf der Platte, Maße unverändert.
            Assert.Equal(chargen, await Zaehle(q, """select count(*) from "{q}material".charge where mandant_nummer = '900'"""));
            Assert.Equal(0, await Zaehle(q, """select count(*) from "{q}material".charge c join "{q}material".artikel a on a.id = c.artikel_id where a.nummer <> c.artikel_nummer"""));
            var zuschnitte = await Liste(client, "/api/material/chargen?artikel=30000003");
            Assert.Superset(new HashSet<string?> { "26-000003", "26-000006", "26-000007", "26-000008" }, zuschnitte.Select(c => T(c, "nummer")).ToHashSet());
            Assert.Equal(27.9m, zuschnitte.Single(c => T(c, "nummer") == "26-000006").GetProperty("masseKg").GetDecimal());
            Assert.Contains("26-000012", (await Liste(client, "/api/material/chargen?artikel=30000001")).Select(c => T(c, "nummer")));

            // Protokoll: ein Eintrag Umnummerierung, Einträge unter der alten Nummer bleiben auffindbar.
            var protokoll = await Liste(client, $"/api/material/artikel/{T(nach["30000001"], "id")}/aenderungen");
            Assert.Single(protokoll, p => p.GetRawText().Contains("Umnummerierung 100005", StringComparison.Ordinal));
            Assert.Contains(protokoll, p => T(p, "benutzer") == "demo.av");
            Assert.Contains("30000001", (await Liste(client, "/api/material/artikel?suche=100005")).Select(a => T(a, "nummer")));
        }
    }

    [DatenbankFact]
    public async Task Zurueck_auf_die_alten_Arten_und_wieder_vor()
    {
        var q = db.Praefix + "um3_";
        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q }))
        {
            host.CreateClient().Dispose();
        }
        var artikel = await Zaehle(q, """select count(*) from "{q}material".artikel""");
        var (dienste, material) = Dienste(q);
        await using (dienste)
        {
            await WandernAsync(dienste, material, VorArtikelarten);
            Assert.Equal(0, await Zaehle(q, """select count(*) from "{q}material".artikel where art not in ('Rohstoff', 'Halbzeug', 'Eigenhalbzeug', 'Teil', 'Hilfsstoff')"""));
            Assert.Equal(1, await Zaehle(q, """select count(*) from "{q}material".artikel where nummer = '10000004' and art = 'Hilfsstoff'"""));
            Assert.Equal(artikel, await Zaehle(q, """select count(*) from "{q}material".artikel"""));
            await WandernAsync(dienste, typeof(KernDbContext), VorBereich);
            // Aus den Migrationen gezählt statt von Hand: sonst ändert jede neue Migration diese Zahl.
            Assert.Equal(await NachAsync(dienste, material, VorArtikelarten) + await NachAsync(dienste, typeof(KernDbContext), VorBereich), (await dienste.MigrierenAsync(markeSetzen: false)).Angewendet);
        }
        Assert.Equal(1, await Zaehle(q, """select count(*) from "{q}material".artikel where nummer = '10000004' and art = 'Rohstoff' and vorlage = 'pulverlack'"""));
    }
}
