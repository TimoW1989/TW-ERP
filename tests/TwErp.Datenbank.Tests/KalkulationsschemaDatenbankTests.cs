using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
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
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Material;
using TwErp.Ressourcen;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Kalkulationsschema als Daten (Konzept Kalkulation-Ausbau, Paket 2): Lebenszyklus Entwurf → aktiv → abgelöst,
/// eingefrorener Schnappschuss beim Sichern, fachliche Prüfung beim Aktivieren, Mandantentrennung, Feldrecht und
/// Migration M5 (Zuschläge je Kalkulation → Übersteuerungen am Standardschema, auch zurück).
/// </summary>
public sealed class KalkulationsschemaDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string VorSchema = "20261221191252_Rechenkern";
    private const string KS = "/api/kalkulation/schemata";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Json(HttpResponseMessage antwort, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{(int)antwort.StatusCode}: {text}");
        return JsonNode.Parse(text) ?? throw new InvalidOperationException("leere Antwort");
    }

    private static string Kennung() => $"T{Random.Shared.Next(100000, 999999)}";

    private static IReadOnlyList<Schemazeilenvorgabe> Zeilen(decimal vtgk) =>
        Standardschema.Mit(Standardschema.Vorgabesaetze with { VertriebsgemeinkostenProzent = vtgk }).Zeilen;

    private static object Auftrag(string bezeichnung, Schemabezug? schema) =>
        Beispielkalkulation.Konsole() with { Bezeichnung = bezeichnung, Schema = schema };

    private static int V(JsonNode n) => n["version"]!.GetValue<int>();

    [DatenbankFact]
    public async Task Entwurf_aktivieren_neue_Version_und_der_Schnappschuss_bleibt_eingefroren()
    {
        using var k = db.Factory.Als(Systemrollen.Kalkulator);
        var kennung = Kennung();
        var v1 = await Json(await k.PostAsJsonAsync(U(KS), new { kennung = kennung.ToLowerInvariant(), bezeichnung = "Höherer Vertrieb", zeilen = Zeilen(9m) }), HttpStatusCode.Created);
        var id1 = v1["id"]!.GetValue<Guid>();
        Assert.Equal((kennung, 1, "Entwurf"), (v1["kennung"]!.GetValue<string>(), v1["schemaVersion"]!.GetValue<int>(), v1["status"]!.GetValue<string>()));

        // Entwurf ist in der Kalkulation nicht wählbar.
        using (var entwurf = await k.PostAsJsonAsync(U("/api/kalkulation"), Auftrag("Schematest Entwurf", new(kennung, 1))))
        {
            Assert.Equal(HttpStatusCode.BadRequest, entwurf.StatusCode);
        }

        v1 = await Json(await k.PostAsJsonAsync(U($"{KS}/{id1}/aktivieren"), new { version = V(v1) }));
        Assert.Equal("Aktiv", v1["status"]!.GetValue<string>());
        Assert.Equal(DateOnly.FromDateTime(DateTime.Today), DateOnly.Parse(v1["gueltigAb"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture));
        // Aktive Versionen sind unveränderlich.
        Assert.Equal(HttpStatusCode.Conflict, (await k.PutAsJsonAsync(U($"{KS}/{id1}"), new { version = V(v1), bezeichnung = "x", zeilen = Zeilen(1m) })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await k.DeleteAsync(U($"{KS}/{id1}?version={V(v1)}"))).StatusCode);

        var angelegt = await Json(await k.PostAsJsonAsync(U("/api/kalkulation"), Auftrag("Schematest", new(kennung, 1))), HttpStatusCode.Created);
        var kid = angelegt["id"]!.GetValue<Guid>();
        try
        {
            var preis1 = angelegt["ergebnis"]!["preisJePreiseinheit"]!.GetValue<decimal>();
            var stand1 = angelegt["schnappschuss"]!.ToJsonString();
            Assert.True(preis1 > 25.03m, $"VtGK 9 % statt 6 %: {preis1}");
            Assert.Equal(kennung, angelegt["schnappschuss"]!["schemaBezug"]!["kennung"]!.GetValue<string>());
            Assert.Equal("test", angelegt["schnappschuss"]!["benutzer"]!.GetValue<string>());
            Assert.Equal($"{kennung} 1", angelegt["ergebnis"]!["schemaKennung"]!.GetValue<string>());

            // Neue Version mit VtGK 12 %, aktivieren: Version 1 ist abgelöst.
            var v2 = await Json(await k.PostAsJsonAsync(U($"{KS}/{id1}/neue-version"), new { version = V(v1) }), HttpStatusCode.Created);
            var id2 = v2["id"]!.GetValue<Guid>();
            Assert.Equal((2, "Entwurf"), (v2["schemaVersion"]!.GetValue<int>(), v2["status"]!.GetValue<string>()));
            Assert.Equal(HttpStatusCode.BadRequest, (await k.PostAsJsonAsync(U($"{KS}/{id1}/neue-version"), new { version = V(v1) })).StatusCode);
            v2 = await Json(await k.PutAsJsonAsync(U($"{KS}/{id2}"), new { version = V(v2), bezeichnung = "Höherer Vertrieb 12 %", zeilen = Zeilen(12m) }));
            await Json(await k.PostAsJsonAsync(U($"{KS}/{id2}/aktivieren"), new { version = V(v2) }));
            Assert.Equal("Abgeloest", (await Json(await k.GetAsync(U($"{KS}/{id1}"))))["status"]!.GetValue<string>());

            // Gesicherte Kalkulation: Preis und Schnappschuss unverändert, Schema bleibt Version 1.
            var gelesen = await Json(await k.GetAsync(U($"/api/kalkulation/{kid}")));
            Assert.Equal(stand1, gelesen["schnappschuss"]!.ToJsonString());
            Assert.Equal(preis1, gelesen["ergebnis"]!["preisJePreiseinheit"]!.GetValue<decimal>());
            Assert.Equal(1, gelesen["auftrag"]!["schema"]!["version"]!.GetValue<int>());

            // Unverändert neu sichern bleibt bei der abgelösten Version; neue Kalkulationen dürfen sie nicht mehr wählen.
            var auftrag = gelesen["auftrag"]!.DeepClone();
            var wieder = await Json(await k.PutAsJsonAsync(U($"/api/kalkulation/{kid}"), new { version = V(gelesen), auftrag }));
            Assert.Equal(preis1, wieder["schnappschuss"]!["preisJePreiseinheit"]!.GetValue<decimal>());
            Assert.Equal(HttpStatusCode.BadRequest, (await k.PostAsJsonAsync(U("/api/kalkulation"), Auftrag("Schematest alt", new(kennung, 1)))).StatusCode);

            // Umstellen auf Version 2: neuer Preis, neuer Schnappschuss.
            auftrag["schema"] = new JsonObject { ["kennung"] = kennung, ["version"] = 2 };
            var umgestellt = await Json(await k.PutAsJsonAsync(U($"/api/kalkulation/{kid}"), new { version = V(wieder), auftrag }));
            Assert.True(umgestellt["schnappschuss"]!["preisJePreiseinheit"]!.GetValue<decimal>() > preis1);
            Assert.Equal(2, umgestellt["schnappschuss"]!["schemaBezug"]!["version"]!.GetValue<int>());
            var zeile = (await Json(await k.GetAsync(U($"/api/kalkulation?nummer={umgestellt["nummer"]!.GetValue<int>()}")))).AsArray().Single()!;
            Assert.Equal($"{kennung} 2", zeile["kalkulationsschema"]!.GetValue<string>());

            // Vertrieb sieht den eingefrorenen Belegwert, nicht Schema und Kosten des Schnappschusses.
            using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
            var gefiltert = (await Json(await vertrieb.GetAsync(U($"/api/kalkulation/{kid}"))))["schnappschuss"]!;
            Assert.NotNull(gefiltert["preisJePreiseinheit"]);
            Assert.Null(gefiltert["ergebnis"]!["schema"]);
            Assert.Null(gefiltert["ergebnis"]!["herstellkosten"]);

            // Änderungsprotokoll je Schemaversion (T13).
            var protokoll = (await Json(await k.GetAsync(U($"{KS}/{id2}/aenderungen")))).AsArray();
            Assert.Contains(protokoll, p => p!["aktion"]!.GetValue<string>() == "Angelegt");
            Assert.Contains(protokoll, p => p!["aktion"]!.GetValue<string>() == "Geändert");
        }
        finally
        {
            var aktuell = await Json(await k.GetAsync(U($"/api/kalkulation/{kid}")));
            await k.DeleteAsync(U($"/api/kalkulation/{kid}?version={V(aktuell)}"));
        }
    }

    [DatenbankFact]
    public async Task Aktivieren_prueft_fachlich_und_meldet_am_Feld()
    {
        using var k = db.Factory.Als(Systemrollen.Kalkulator);
        var zeilen = Zeilen(6m).Select(z => z.Nummer == "20" ? z with { Basis = ["30"] } : z).ToList();
        var s = await Json(await k.PostAsJsonAsync(U(KS), new { kennung = Kennung(), bezeichnung = "Zyklus", zeilen }), HttpStatusCode.Created);
        var id = s["id"]!.GetValue<Guid>();
        Assert.Contains(s["fehler"]!.AsArray(), f => f!["feld"]!.GetValue<string>() == "zeilen[1].basis");

        var problem = await Json(await k.PostAsJsonAsync(U($"{KS}/{id}/aktivieren"), new { version = V(s) }), HttpStatusCode.BadRequest);
        var meldung = problem["errors"]!["zeilen[1].basis"]![0]!.GetValue<string>();
        Assert.Equal("Zeile 20: Basis 30 ist keine frühere Zeile (Vorwärtsbezug oder Zyklus).", meldung);

        // Formale Prüfung schon beim Sichern: Kennung.
        var falsch = await Json(await k.PostAsJsonAsync(U(KS), new { kennung = "mit leer", bezeichnung = "x", zeilen }), HttpStatusCode.BadRequest);
        Assert.NotNull(falsch["errors"]!["kennung"]);

        Assert.Equal(HttpStatusCode.NoContent, (await k.DeleteAsync(U($"{KS}/{id}?version={V(s)}"))).StatusCode);
    }

    [DatenbankFact]
    public async Task Stilllegen_nur_aktiv_unbenutzt_und_nicht_Vorgabe()
    {
        using var k = db.Factory.Als(Systemrollen.Kalkulator);
        var kennung = Kennung();
        var s = await Json(await k.PostAsJsonAsync(U(KS), new { kennung, bezeichnung = "Fehlanlage", zeilen = Zeilen(6m) }), HttpStatusCode.Created);
        var id = s["id"]!.GetValue<Guid>();
        Assert.Equal(HttpStatusCode.Conflict, (await k.PostAsJsonAsync(U($"{KS}/{id}/stilllegen"), new { version = V(s) })).StatusCode);
        s = await Json(await k.PostAsJsonAsync(U($"{KS}/{id}/aktivieren"), new { version = V(s) }));

        // Verwendet: 409 mit Anzahl; veraltete Version: 409 mit aktueller Version.
        var angelegt = await Json(await k.PostAsJsonAsync(U("/api/kalkulation"), Auftrag("Stilllegen", new(kennung, 1))), HttpStatusCode.Created);
        var verwendet = await Json(await k.PostAsJsonAsync(U($"{KS}/{id}/stilllegen"), new { version = V(s) }), HttpStatusCode.Conflict);
        Assert.Contains("in 1 Kalkulation verwendet", verwendet["detail"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, (await k.DeleteAsync(U($"/api/kalkulation/{angelegt["id"]!.GetValue<Guid>()}?version=1"))).StatusCode);
        var veraltet = await Json(await k.PostAsJsonAsync(U($"{KS}/{id}/stilllegen"), new { version = V(s) - 1 }), HttpStatusCode.Conflict);
        Assert.Equal(V(s), veraltet["aktuelleVersion"]!.GetValue<int>());

        using (var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung))
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await av.PostAsJsonAsync(U($"{KS}/{id}/stilllegen"), new { version = V(s) })).StatusCode);
        }

        s = await Json(await k.PostAsJsonAsync(U($"{KS}/{id}/stilllegen"), new { version = V(s) }));
        Assert.Equal("Abgeloest", s["status"]!.GetValue<string>());
        var auswahl = (await Json(await k.GetAsync(U($"{KS}/auswahl")))).AsArray();
        Assert.DoesNotContain(auswahl, x => x!["kennung"]!.GetValue<string>() == kennung);
        Assert.Equal(HttpStatusCode.BadRequest, (await k.PostAsJsonAsync(U("/api/kalkulation"), Auftrag("Stilllegen", new(kennung, 1)))).StatusCode);

        // Zurück über eine neue Version.
        var v2 = await Json(await k.PostAsJsonAsync(U($"{KS}/{id}/neue-version"), new { version = V(s) }), HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.NoContent, (await k.DeleteAsync(U($"{KS}/{v2["id"]!.GetValue<Guid>()}?version={V(v2)}"))).StatusCode);

        // Die Vorgabe bleibt aktiv.
        var vorgabe = (await Json(await k.GetAsync(U(KS)))).AsArray().Single(x => x!["vorgabe"]!.GetValue<bool>())!;
        var abgelehnt = await Json(await k.PostAsJsonAsync(U($"{KS}/{vorgabe["id"]!.GetValue<Guid>()}/stilllegen"), new { version = V(vorgabe) }), HttpStatusCode.Conflict);
        Assert.Contains("Vorgabe", abgelehnt["detail"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Schemata_sind_je_Mandant_getrennt_und_Saetze_brauchen_das_Feldrecht()
    {
        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
            if (await kern.Mandanten.FindAsync("100") is null)
            {
                kern.Mandanten.Add(new MandantEintrag { Nummer = "100", Name = "Testmandant 100", IstDemo = false });
                await kern.SaveChangesAsync();
            }
        }
        using var k = db.Factory.Als(Systemrollen.Kalkulator);
        var kennung = Kennung();
        var s = await Json(await k.PostAsJsonAsync(U(KS), new { kennung, bezeichnung = "Nur 900", zeilen = Zeilen(6m) }), HttpStatusCode.Created);
        try
        {
            var hier = (await Json(await k.GetAsync(U(KS)))).AsArray().Select(x => x!["kennung"]!.GetValue<string>()).ToList();
            Assert.Contains(kennung, hier);
            Assert.Contains(Beispielkalkulation.FgkSchemaKennung, hier);

            using var andere = db.Client("100");
            var dort = (await Json(await andere.GetAsync(U(KS)))).AsArray().Select(x => x!["kennung"]!.GetValue<string>()).ToList();
            Assert.Equal([Standardschema.Kennung], dort);
            Assert.Equal(HttpStatusCode.NotFound, (await andere.GetAsync(U($"{KS}/{s["id"]!.GetValue<Guid>()}"))).StatusCode);

            var fgk = (await Json(await k.GetAsync(U(KS)))).AsArray().First(x => x!["kennung"]!.GetValue<string>() == Beispielkalkulation.FgkSchemaKennung)!["id"]!.GetValue<Guid>();
            using var lesen = db.Factory.Als(Systemrollen.NurLesen);
            var ohne = await Json(await lesen.GetAsync(U($"{KS}/{fgk}")));
            Assert.All(ohne["zeilen"]!.AsArray(), z => Assert.Null(z!["satzProzent"]));
            var mit = await Json(await k.GetAsync(U($"{KS}/{fgk}")));
            Assert.Equal(60m, mit["zeilen"]!.AsArray().Single(z => z!["nummer"]!.GetValue<string>() == "42")!["satzProzent"]!.GetValue<decimal>());
            Assert.Equal(HttpStatusCode.Forbidden, (await db.Factory.Als(Systemrollen.Vertrieb).GetAsync(U(KS))).StatusCode);
        }
        finally
        {
            await k.DeleteAsync(U($"{KS}/{s["id"]!.GetValue<Guid>()}?version={V(s)}"));
        }
    }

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
        var kontext = dienste.First(d => d.ServiceType.IsSubclassOf(typeof(ModulDbContext)) && d.ServiceType.Name == "KalkulationDbContext").ServiceType;
        return (dienste.BuildServiceProvider(), kontext);
    }

    [DatenbankFact]
    public async Task Migration_M5_macht_aus_Zuschlaegen_Uebersteuerungen_am_Standardschema_und_zurueck()
    {
        var q = db.Praefix + "m5_";
        var konsole = Beispielkalkulation.Konsole().Bezeichnung;
        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q, ["Kalkulation:AltbestandBeimStart"] = "false" }))
        {
            host.CreateClient().Dispose();
        }
        var (dienste, kontext) = Dienste(q);
        await using (dienste)
        {
            await using (var scope = dienste.CreateAsyncScope())
            {
                await ((DbContext)scope.ServiceProvider.GetRequiredService(kontext)).GetService<IMigrator>().MigrateAsync(VorSchema);
            }
            // Zurück: Zuschläge aus Vorgaben und Übersteuerungen (hier keine) wiederhergestellt.
            Assert.Equal(1, await db.ZaehleAsync($"""select count(*) from "{q}kalkulation".kalkulation where bezeichnung = '{konsole}' and (zuschlaege->>'gewinn_prozent')::numeric = 12 and (zuschlaege->>'vertriebsgemeinkosten_prozent')::numeric = 6 and (zuschlaege->>'einmalkosten_separat_prozent')::numeric = 10"""));
            await db.AusfuehrenAsync($$"""update "{{q}}kalkulation".kalkulation set zuschlaege = jsonb_set(zuschlaege, '{gewinn_prozent}', '15') where bezeichnung = '{{konsole}}'""");

            Assert.True((await dienste.MigrierenAsync(markeSetzen: false)).Angewendet >= 1);
        }

        Assert.Equal(1, await db.ZaehleAsync($$"""select count(*) from "{{q}}kalkulation".kalkulation where bezeichnung = '{{konsole}}' and saetze = '[{"zeile": "120", "wert": 15}]'::jsonb and schema_kennung = 'STANDARD' and schema_version = 1"""));
        Assert.Equal(0, await db.ZaehleAsync($"""select count(*) from "{q}kalkulation".kalkulation where bezeichnung <> '{konsole}' and saetze <> '[]'::jsonb"""));

        // Die Übersteuerung rechnet: Preis wie der Rechenkern mit Gewinn 15 %.
        await using var neustart = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var admin = neustart.Als(Systemrollen.Administrator, "900");
        var liste = (await Json(await admin.GetAsync(U("/api/kalkulation")))).AsArray();
        var id = liste.Single(x => x!["bezeichnung"]!.GetValue<string>() == konsole)!["id"]!.GetValue<Guid>();
        var detail = await Json(await admin.GetAsync(U($"/api/kalkulation/{id}")));
        var berechnet = await Json(await admin.PostAsJsonAsync(U("/api/kalkulation/berechnen"), detail["auftrag"]));
        var erwartet = Rechenkern.Berechne(Beispielkalkulation.Konsole() with { Saetze = [new Satzwert("120", 15m)] }).PreisJePreiseinheit;
        Assert.Equal(erwartet, berechnet["preisJePreiseinheit"]!.GetValue<decimal>());
        Assert.Equal(Satzherkunft.Uebersteuert.ToString(), berechnet["schema"]!.AsArray().Single(z => z!["zeile"]!.GetValue<string>() == "120")!["herkunft"]!.GetValue<string>());
    }
}
