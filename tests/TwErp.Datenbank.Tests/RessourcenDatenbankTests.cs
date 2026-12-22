using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Kern;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Modul Ressourcen gegen die echte PostgreSQL-Datenbank: Demodaten, CRUD, Validierung, Konflikte,
/// Kapazität mit Betriebskalender und Mandantentrennung. Eigene Fixture, also eigenes Schemapräfix.
/// </summary>
public sealed class RessourcenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Api = "/api/ressourcen";

    private static Uri U(string pfad) => new(Api + pfad, UriKind.Relative);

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
        return [.. (await Json(antwort)).EnumerateArray()];
    }

    private static async Task<Guid> Id(HttpClient client, string pfad, string feld, string wert) =>
        (await Liste(client, pfad)).Single(e => e.GetProperty(feld).GetString() == wert).GetProperty("id").GetGuid();

    private static async Task<object> NeuerPlatz(HttpClient client, string nummer) => new
    {
        nummer,
        bezeichnung = "Kantpresse TruBend 5130 (2)",
        gruppeId = await Id(client, "/gruppen", "nummer", "BLE"),
        kostenstelle = "3200",
        maschinenstundensatzEuro = 58m,
        lohnstundensatzEuro = 37m,
        plaetze = 1,
        nutzungsgradProzent = 80m,
        schichtmodellId = await Id(client, "/schichtmodelle", "name", "2-Schicht Mo–Fr"),
    };

    private async Task MandantAnlegen(string nummer)
    {
        await using var scope = db.Factory.Services.CreateAsyncScope();
        var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
        if (await kern.Mandanten.FindAsync(nummer) is null)
        {
            kern.Mandanten.Add(new MandantEintrag { Nummer = nummer, Name = $"Testmandant {nummer}", IstDemo = false });
            await kern.SaveChangesAsync();
        }
    }

    [DatenbankFact]
    public async Task Schema_hat_vier_Tabellen()
    {
        Assert.Equal(4, await db.ZaehleAsync("select count(*) from information_schema.tables where table_schema = '{p}ressourcen' and table_name in ('arbeitsplatz', 'arbeitsplatzgruppe', 'schichtmodell', 'kalendertag')"));
    }

    /// <summary>Paket 5a: Vorgabe der Gruppe, eigene Liste geht vor, leere Liste nimmt wieder die Vorgabe; Auskunft liefert die wirksamen.</summary>
    [DatenbankFact]
    public async Task Technologien_erben_von_der_Gruppe_und_lassen_sich_uebersteuern()
    {
        using var client = db.Client();
        static string Text(JsonElement p) => $"{string.Join(',', p.GetProperty("technologien").EnumerateArray().Select(t => t.GetString()))}|{p.GetProperty("technologienAusGruppe").GetBoolean()}";
        var demo = (await Liste(client, "/arbeitsplaetze")).ToDictionary(p => p.GetProperty("nummer").GetString()!, Text);
        Assert.Equal(("drehen|False", "fraesen,bohren|False", "schweissen|True", "sonstige|True"), (demo["2101"], demo["2201"], demo["4101"], demo["3301"]));

        using var falsch = await client.PostAsJsonAsync(U("/gruppen"), new { nummer = "T5A", bezeichnung = "Technologietest", technologie = "blech" });
        Assert.Equal(HttpStatusCode.BadRequest, falsch.StatusCode);
        Assert.Contains("unbekannt", (await Json(falsch)).GetProperty("errors").GetProperty("technologie")[0].GetString(), StringComparison.Ordinal);
        using var angelegt = await client.PostAsJsonAsync(U("/gruppen"), new { nummer = "T5A", bezeichnung = "Technologietest" });
        var gruppe = await Json(angelegt);
        var gruppeId = gruppe.GetProperty("id").GetGuid();
        Assert.Equal(JsonValueKind.Null, gruppe.GetProperty("technologie").ValueKind);

        var modell = await Id(client, "/schichtmodelle", "name", "1-Schicht");
        object Platz(int version, string[]? technologien) => new
        {
            nummer = "T5A1",
            bezeichnung = "Technologietest",
            gruppeId,
            kostenstelle = "1",
            maschinenstundensatzEuro = 1m,
            lohnstundensatzEuro = 1m,
            plaetze = 1,
            nutzungsgradProzent = 80m,
            schichtmodellId = modell,
            technologien,
            version,
        };
        using var neu = await client.PostAsJsonAsync(U("/arbeitsplaetze"), Platz(0, null));
        Assert.Equal(HttpStatusCode.Created, neu.StatusCode);
        var platz = await Json(neu);
        var pfad = $"/arbeitsplaetze/{platz.GetProperty("id").GetGuid()}";
        Assert.Equal("|True", Text(platz));

        using var gruppeNeu = await client.PutAsJsonAsync(U($"/gruppen/{gruppeId}"), new { nummer = "T5A", bezeichnung = "Technologietest", technologie = "kanten", version = 1 });
        Assert.Equal("kanten", (await Json(gruppeNeu)).GetProperty("technologie").GetString());
        using var geerbt = await client.GetAsync(U(pfad));
        Assert.Equal("kanten|True", Text(await Json(geerbt)));

        using var eigene = await client.PutAsJsonAsync(U(pfad), Platz(1, ["drehen", "fraesen"]));
        Assert.Equal("drehen,fraesen|False", Text(await Json(eigene)));
        // Ohne das Feld (ältere Aufrufer) bleibt die Liste stehen.
        using var ohneFeld = await client.PutAsJsonAsync(U(pfad), Platz(2, null));
        Assert.Equal("drehen,fraesen|False", Text(await Json(ohneFeld)));
        using var ungueltig = await client.PutAsJsonAsync(U(pfad), Platz(3, ["drehen", "sonstige"]));
        Assert.Contains("steht allein", (await Json(ungueltig)).GetProperty("errors").GetProperty("technologien")[0].GetString(), StringComparison.Ordinal);

        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<TwErp.Kernel.Tenancy.MandantKontext>().Setze("900");
            var auskunft = scope.ServiceProvider.GetRequiredService<TwErp.Ressourcen.Contracts.IArbeitsplatzAuskunft>();
            Assert.Equal(["drehen", "fraesen"], (await auskunft.LesenAsync(["T5A1"]))["T5A1"].Technologien);
        }

        using var wiederGruppe = await client.PutAsJsonAsync(U(pfad), Platz(3, []));
        Assert.Equal("kanten|True", Text(await Json(wiederGruppe)));
        var verlauf = await Liste(client, $"{pfad}/aenderungen");
        Assert.Contains(verlauf, a => a.GetRawText().Contains("drehen,fraesen", StringComparison.Ordinal));
        using var weg = await client.DeleteAsync(U(pfad));
        using var gruppeWeg = await client.DeleteAsync(U($"/gruppen/{gruppeId}"));
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (weg.StatusCode, gruppeWeg.StatusCode));
    }

    [DatenbankFact]
    public async Task Demodaten_Maschinenpark_mit_Saetzen_und_Kapazitaet()
    {
        using var client = db.Client();
        var plaetze = await Liste(client, "/arbeitsplaetze");
        var nummern = plaetze.Select(p => p.GetProperty("nummer").GetString()).ToList();
        Assert.Superset(new HashSet<string?> { "2101", "2201", "3101", "3201", "3301", "4101" }, nummern.ToHashSet());

        var laser = plaetze.Single(p => p.GetProperty("nummer").GetString() == "3101");
        Assert.Equal(145m, laser.GetProperty("stundensatzEuro").GetDecimal());
        Assert.Equal(63.75m, laser.GetProperty("kapazitaetStundenJeWoche").GetDecimal());
        Assert.Equal("Blech", laser.GetProperty("gruppeBezeichnung").GetString());
        var schweissen = plaetze.Single(p => p.GetProperty("nummer").GetString() == "4101");
        Assert.Equal((2, 60m, "1-Schicht"), (schweissen.GetProperty("plaetze").GetInt32(), schweissen.GetProperty("kapazitaetStundenJeWoche").GetDecimal(), schweissen.GetProperty("schichtmodellName").GetString()));

        Assert.Equal(["BLE", "NAC", "SWE", "ZER"], (await Liste(client, "/gruppen")).Select(g => g.GetProperty("nummer").GetString()));
        Assert.Equal(9, (await Liste(client, "/kalender?jahr=2027")).Count(k => k.GetProperty("art").GetString() == "Feiertag"));
    }

    [DatenbankFact]
    public async Task Kapazitaet_der_Osterwochen_2027_fuer_den_Laser()
    {
        using var client = db.Client();
        var laser = await Id(client, "/arbeitsplaetze", "nummer", "3101");

        using var antwort = await client.GetAsync(U($"/arbeitsplaetze/{laser}/kapazitaet?von=2027-03-22&bis=2027-04-18"));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var k = await Json(antwort);
        Assert.Equal([51m, 51m, 63.75m, 63.75m], k.GetProperty("wochen").EnumerateArray().Select(w => w.GetProperty("stunden").GetDecimal()));
        Assert.Equal(229.5m, k.GetProperty("summe").GetDecimal());

        using var falsch = await client.GetAsync(U($"/arbeitsplaetze/{laser}/kapazitaet?von=2027-03-22&bis=2027-03-01"));
        Assert.Equal(HttpStatusCode.BadRequest, falsch.StatusCode);
    }

    [DatenbankFact]
    public async Task Arbeitsplatz_anlegen_aendern_konflikt_loeschen()
    {
        using var client = db.Client();
        using var angelegt = await client.PostAsJsonAsync(U("/arbeitsplaetze"), await NeuerPlatz(client, "3202"));
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        var platz = await Json(angelegt);
        var id = platz.GetProperty("id").GetGuid();
        Assert.Equal((1, 95m, 60m), (platz.GetProperty("version").GetInt32(), platz.GetProperty("stundensatzEuro").GetDecimal(), platz.GetProperty("kapazitaetStundenJeWoche").GetDecimal()));

        using var doppelt = await client.PostAsJsonAsync(U("/arbeitsplaetze"), await NeuerPlatz(client, "3202"));
        Assert.Equal(HttpStatusCode.BadRequest, doppelt.StatusCode);
        Assert.Equal("Den Arbeitsplatz 3202 gibt es schon.", (await Json(doppelt)).GetProperty("errors").GetProperty("nummer")[0].GetString());

        var aenderung = JsonSerializer.SerializeToNode(await NeuerPlatz(client, "3202"), JsonSerializerOptions.Web)!;
        aenderung["plaetze"] = 2;
        aenderung["gesperrt"] = true;
        aenderung["version"] = 1;
        using var geaendert = await client.PutAsJsonAsync(U($"/arbeitsplaetze/{id}"), aenderung);
        Assert.Equal(HttpStatusCode.OK, geaendert.StatusCode);
        var neu = await Json(geaendert);
        Assert.Equal((2, 2, true, 120m), (neu.GetProperty("version").GetInt32(), neu.GetProperty("plaetze").GetInt32(), neu.GetProperty("gesperrt").GetBoolean(), neu.GetProperty("kapazitaetStundenJeWoche").GetDecimal()));

        using var veraltet = await client.PutAsJsonAsync(U($"/arbeitsplaetze/{id}"), aenderung);
        Assert.Equal(HttpStatusCode.Conflict, veraltet.StatusCode);
        var konflikt = await Json(veraltet);
        Assert.Equal(2, konflikt.GetProperty("aktuelleVersion").GetInt32());
        Assert.Contains("inzwischen", konflikt.GetProperty("detail").GetString(), StringComparison.Ordinal);

        aenderung["version"] = 2;
        aenderung["nummer"] = "3203";
        using var umbenannt = await client.PutAsJsonAsync(U($"/arbeitsplaetze/{id}"), aenderung);
        Assert.Equal(HttpStatusCode.BadRequest, umbenannt.StatusCode);

        using var geloescht = await client.DeleteAsync(U($"/arbeitsplaetze/{id}?version=2"));
        Assert.Equal(HttpStatusCode.NoContent, geloescht.StatusCode);
        using var weg = await client.GetAsync(U($"/arbeitsplaetze/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, weg.StatusCode);
    }

    [DatenbankFact]
    public async Task Ungueltige_Werte_liefern_400_mit_deutschen_Feldmeldungen()
    {
        using var client = db.Client();
        var eingabe = JsonSerializer.SerializeToNode(await NeuerPlatz(client, "9901"), JsonSerializerOptions.Web)!;
        eingabe["plaetze"] = 0;
        eingabe["nutzungsgradProzent"] = 150;
        eingabe["gruppeId"] = null;

        using var antwort = await client.PostAsJsonAsync(U("/arbeitsplaetze"), eingabe);
        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        var problem = await Json(antwort);
        Assert.Equal("Arbeitsplatz ungültig", problem.GetProperty("title").GetString());
        Assert.Equal(["gruppeId", "nutzungsgradProzent", "plaetze"], problem.GetProperty("errors").EnumerateObject().Select(e => e.Name).Order());
        Assert.Contains("Der Nutzungsgrad muss zwischen 1 und 100 % liegen", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}ressourcen\".arbeitsplatz where nummer = '9901'"));
    }

    [DatenbankFact]
    public async Task Verwendete_Gruppen_und_Schichtmodelle_lassen_sich_nicht_loeschen()
    {
        using var client = db.Client();
        using var gruppe = await client.DeleteAsync(U($"/gruppen/{await Id(client, "/gruppen", "nummer", "SWE")}"));
        using var modell = await client.DeleteAsync(U($"/schichtmodelle/{await Id(client, "/schichtmodelle", "name", "1-Schicht")}"));

        Assert.Equal(HttpStatusCode.Conflict, gruppe.StatusCode);
        Assert.Contains("noch von 1 Arbeitsplatz verwendet", (await Json(gruppe)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, modell.StatusCode);
    }

    [DatenbankFact]
    public async Task Schichtmodell_mit_Nachtschicht_anlegen_und_Ueberschneidung_ablehnen()
    {
        using var client = db.Client();
        var schichten = Enumerable.Range(1, 5).SelectMany(t => new[]
        {
            new { wochentag = t, beginn = "06:00", ende = "14:00", pauseMinuten = 30 },
            new { wochentag = t, beginn = "14:00", ende = "22:00", pauseMinuten = 30 },
            new { wochentag = t, beginn = "22:00", ende = "06:00", pauseMinuten = 30 },
        }).ToList();

        using var drei = await client.PostAsJsonAsync(U("/schichtmodelle"), new { name = "3-Schicht Mo–Fr", schichten });
        Assert.Equal(HttpStatusCode.Created, drei.StatusCode);
        Assert.Equal(112.5m, (await Json(drei)).GetProperty("stundenJeWoche").GetDecimal());

        using var ueberschneidung = await client.PostAsJsonAsync(U("/schichtmodelle"), new
        {
            name = "Falsch",
            schichten = new[] { new { wochentag = 1, beginn = "06:00", ende = "14:00", pauseMinuten = 30 }, new { wochentag = 1, beginn = "13:00", ende = "21:00", pauseMinuten = 30 } },
        });
        Assert.Equal(HttpStatusCode.BadRequest, ueberschneidung.StatusCode);
        Assert.Contains("überschneiden sich", (await Json(ueberschneidung)).GetProperty("detail").GetString(), StringComparison.Ordinal);

        using var uhrzeit = await client.PostAsJsonAsync(U("/schichtmodelle"), new { name = "Uhr", schichten = new[] { new { wochentag = 1, beginn = "6 Uhr", ende = "14:00", pauseMinuten = 0 } } });
        Assert.Equal(HttpStatusCode.BadRequest, uhrzeit.StatusCode);
    }

    [DatenbankFact]
    public async Task Betriebsurlaub_von_bis_nimmt_die_Kapazitaet_und_Feiertage_sind_idempotent()
    {
        using var client = db.Client();
        using var urlaub = await client.PostAsJsonAsync(U("/kalender/zeitraum"), new { von = "2027-08-02", bis = "2027-08-15", bezeichnung = "Betriebsurlaub Sommer" });
        Assert.Equal(HttpStatusCode.OK, urlaub.StatusCode);
        Assert.Equal(14, (await Json(urlaub)).GetProperty("angelegt").GetArrayLength());

        var laser = await Id(client, "/arbeitsplaetze", "nummer", "3101");
        using var kapazitaet = await client.GetAsync(U($"/arbeitsplaetze/{laser}/kapazitaet?von=2027-08-02&bis=2027-08-22"));
        var wochen = (await Json(kapazitaet)).GetProperty("wochen").EnumerateArray().Select(w => w.GetProperty("stunden").GetDecimal());
        Assert.Equal([0m, 0m, 63.75m], wochen);

        using var nochmal = await client.PostAsync(U("/kalender/feiertage?jahr=2027"), null);
        var ergebnis = await Json(nochmal);
        Assert.Equal((0, 9), (ergebnis.GetProperty("angelegt").GetArrayLength(), ergebnis.GetProperty("vorhanden").GetInt32()));

        using var doppelt = await client.PostAsJsonAsync(U("/kalender"), new { datum = "2027-12-25", bezeichnung = "Doppelt", art = "Feiertag" });
        Assert.Equal(HttpStatusCode.BadRequest, doppelt.StatusCode);
    }

    [DatenbankFact]
    public async Task Mandant_100_sieht_keine_Arbeitsplaetze_von_900()
    {
        await MandantAnlegen("100");
        using var andere = db.Client("100");
        using var demo = db.Client("900");
        var laser = await Id(demo, "/arbeitsplaetze", "nummer", "3101");

        Assert.Empty(await Liste(andere, "/arbeitsplaetze"));
        Assert.Empty(await Liste(andere, "/gruppen"));
        using var fremd = await andere.GetAsync(U($"/arbeitsplaetze/{laser}"));
        Assert.Equal(HttpStatusCode.NotFound, fremd.StatusCode);

        // Bezug auf eine Gruppe des anderen Mandanten wird abgelehnt.
        using var fremdeGruppe = await andere.PostAsJsonAsync(U("/arbeitsplaetze"), await NeuerPlatz(demo, "1000"));
        Assert.Equal(HttpStatusCode.BadRequest, fremdeGruppe.StatusCode);
        Assert.Equal("Die Arbeitsplatzgruppe gibt es für diesen Mandanten nicht.", (await Json(fremdeGruppe)).GetProperty("errors").GetProperty("gruppeId")[0].GetString());
    }

    [DatenbankFact]
    public async Task Demo_zuruecksetzen_stellt_den_Maschinenpark_wieder_her()
    {
        using var client = db.Client();
        using (var neu = await client.PostAsJsonAsync(U("/arbeitsplaetze"), await NeuerPlatz(client, "7777")))
        {
            Assert.Equal(HttpStatusCode.Created, neu.StatusCode);
        }

        using var zurueck = await client.PostAsync(new Uri("/api/system/demo/zuruecksetzen", UriKind.Relative), null);
        Assert.Equal(HttpStatusCode.OK, zurueck.StatusCode);

        var plaetze = await Liste(client, "/arbeitsplaetze");
        Assert.Equal(["2101", "2201", "3101", "3201", "3301", "4101"], plaetze.Select(p => p.GetProperty("nummer").GetString()));
        Assert.All(plaetze, p => Assert.Equal(1, p.GetProperty("version").GetInt32()));
        Assert.Equal(2, (await Liste(client, "/schichtmodelle")).Count);
        Assert.Equal(18, (await Liste(client, "/kalender")).Count);
    }

    [DatenbankFact]
    public async Task Feiertage_Bayern_mit_Heiligabend_und_Silvester_uebernehmen()
    {
        using var client = db.Client();
        using var erst = await client.PostAsync(U("/kalender/feiertage?jahr=2030&bundesland=BY&heiligabendSilvester=true"), null);
        Assert.Equal(HttpStatusCode.OK, erst.StatusCode);
        var ergebnis = await Json(erst);
        Assert.Equal((15, 0), (ergebnis.GetProperty("angelegt").GetArrayLength(), ergebnis.GetProperty("vorhanden").GetInt32()));

        var tage = await Liste(client, "/kalender?jahr=2030");
        Assert.Contains(tage, t => t.GetProperty("datum").GetString() == "2030-01-06" && t.GetProperty("bezeichnung").GetString() == "Heilige Drei Könige");
        Assert.Equal("Betriebsurlaub", tage.Single(t => t.GetProperty("datum").GetString() == "2030-12-24").GetProperty("art").GetString());

        using var nochmal = await client.PostAsync(U("/kalender/feiertage?jahr=2030&bundesland=by&heiligabendSilvester=true"), null);
        var zweit = await Json(nochmal);
        Assert.Equal((0, 15), (zweit.GetProperty("angelegt").GetArrayLength(), zweit.GetProperty("vorhanden").GetInt32()));

        using var falsch = await client.PostAsync(U("/kalender/feiertage?jahr=2030&bundesland=Bayern"), null);
        Assert.Equal(HttpStatusCode.BadRequest, falsch.StatusCode);
        Assert.True((await Json(falsch)).GetProperty("errors").TryGetProperty("bundesland", out _));

        foreach (var t in tage)
        {
            using var weg = await client.DeleteAsync(U($"/kalender/{t.GetProperty("id").GetGuid()}"));
        }
    }

    [DatenbankFact]
    public async Task Schichtmodell_aendern_wirkt_auf_die_Arbeitsplaetze_mit_Konflikt_und_eindeutigem_Namen()
    {
        using var client = db.Client();
        using var neu = await client.PostAsJsonAsync(U("/schichtmodelle"), new { name = "Früh Mo–Fr (Test)", schichten = Enumerable.Range(1, 5).Select(t => new { wochentag = t, beginn = "06:00", ende = "14:00", pauseMinuten = 30 }) });
        Assert.Equal(HttpStatusCode.Created, neu.StatusCode);
        var modell = await Json(neu);
        var id = modell.GetProperty("id").GetGuid();
        Assert.Equal(0, modell.GetProperty("anzahlArbeitsplaetze").GetInt32());

        var platz = JsonSerializer.SerializeToNode(await NeuerPlatz(client, "3290"), JsonSerializerOptions.Web)!;
        platz["schichtmodellId"] = id;
        using var angelegt = await client.PostAsJsonAsync(U("/arbeitsplaetze"), platz);
        var platzId = (await Json(angelegt)).GetProperty("id").GetGuid();
        Assert.Equal(1, (await Liste(client, "/schichtmodelle")).Single(m => m.GetProperty("id").GetGuid() == id).GetProperty("anzahlArbeitsplaetze").GetInt32());

        // Samstag dazu und umbenennen: 6 × 7,5 h = 45 h; Kantpresse 80 % → 36 h je Woche.
        var schichten = Enumerable.Range(1, 6).Select(t => new { wochentag = t, beginn = "06:00", ende = "14:00", pauseMinuten = 30 }).ToList();
        using var geaendert = await client.PutAsJsonAsync(U($"/schichtmodelle/{id}"), new { name = "Früh Mo–Sa (Test)", schichten, version = 1 });
        Assert.Equal(HttpStatusCode.OK, geaendert.StatusCode);
        var g = await Json(geaendert);
        Assert.Equal(("Früh Mo–Sa (Test)", 45m, 2, 1), (g.GetProperty("name").GetString(), g.GetProperty("stundenJeWoche").GetDecimal(), g.GetProperty("version").GetInt32(), g.GetProperty("anzahlArbeitsplaetze").GetInt32()));
        Assert.Equal(36m, (await Liste(client, "/arbeitsplaetze?nummer=3290")).Single().GetProperty("kapazitaetStundenJeWoche").GetDecimal());

        using var veraltet = await client.PutAsJsonAsync(U($"/schichtmodelle/{id}"), new { name = "Früh", schichten, version = 1 });
        Assert.Equal(HttpStatusCode.Conflict, veraltet.StatusCode);
        Assert.Equal(2, (await Json(veraltet)).GetProperty("aktuelleVersion").GetInt32());

        using var doppelt = await client.PutAsJsonAsync(U($"/schichtmodelle/{id}"), new { name = "1-Schicht", schichten, version = 2 });
        Assert.Equal(HttpStatusCode.BadRequest, doppelt.StatusCode);
        Assert.Equal("Das Schichtmodell „1-Schicht“ gibt es schon.", (await Json(doppelt)).GetProperty("errors").GetProperty("name")[0].GetString());

        using var lesen = await client.GetAsync(U($"/schichtmodelle/{id}"));
        Assert.Equal(1, (await Json(lesen)).GetProperty("anzahlArbeitsplaetze").GetInt32());

        using var p = await client.DeleteAsync(U($"/arbeitsplaetze/{platzId}"));
        using var m = await client.DeleteAsync(U($"/schichtmodelle/{id}"));
        Assert.Equal(HttpStatusCode.NoContent, m.StatusCode);
    }

    [DatenbankFact]
    public async Task Kapazitaetsuebersicht_je_Gruppe_und_Woche_ohne_gesperrte()
    {
        using var client = db.Client();
        using var antwort = await client.GetAsync(U("/kapazitaet/uebersicht?ab=2027-01-06&wochen=2"));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var u = await Json(antwort);
        Assert.Equal(("2027-01-04", "2027-01-17"), (u.GetProperty("von").GetString(), u.GetProperty("bis").GetString()));
        Assert.Equal([1, 2], u.GetProperty("wochen").EnumerateArray().Select(w => w.GetProperty("kalenderwoche").GetInt32()));
        Assert.Equal(["BLE", "NAC", "SWE", "ZER"], u.GetProperty("gruppen").EnumerateArray().Select(g => g.GetProperty("nummer").GetString()));
        var ble = u.GetProperty("gruppen")[0];
        Assert.Equal([123.75m, 123.75m], ble.GetProperty("stunden").EnumerateArray().Select(s => s.GetDecimal()));
        Assert.Equal(["3101", "3201"], ble.GetProperty("arbeitsplaetze").EnumerateArray().Select(p => p.GetProperty("nummer").GetString()));
        Assert.Equal(JsonValueKind.Null, ble.GetProperty("arbeitsplaetze")[0].GetProperty("belastungStunden").ValueKind);
        Assert.Equal((694.5m, 0), (u.GetProperty("summe").GetDecimal(), u.GetProperty("gesperrteNichtEnthalten").GetInt32()));

        var gesperrt = JsonSerializer.SerializeToNode(await NeuerPlatz(client, "3291"), JsonSerializerOptions.Web)!;
        gesperrt["gesperrt"] = true;
        using var angelegt = await client.PostAsJsonAsync(U("/arbeitsplaetze"), gesperrt);
        var platzId = (await Json(angelegt)).GetProperty("id").GetGuid();
        using var mitGesperrtem = await client.GetAsync(U("/kapazitaet/uebersicht?ab=2027-01-06&wochen=2"));
        var u2 = await Json(mitGesperrtem);
        Assert.Equal((694.5m, 1), (u2.GetProperty("summe").GetDecimal(), u2.GetProperty("gesperrteNichtEnthalten").GetInt32()));
        using var weg = await client.DeleteAsync(U($"/arbeitsplaetze/{platzId}"));

        using var standard = await client.GetAsync(U("/kapazitaet/uebersicht"));
        Assert.Equal(8, (await Json(standard)).GetProperty("wochen").GetArrayLength());
        using var zuViel = await client.GetAsync(U("/kapazitaet/uebersicht?wochen=27"));
        Assert.Equal(HttpStatusCode.BadRequest, zuViel.StatusCode);

        await MandantAnlegen("100");
        using var andere = db.Client("100");
        using var leer = await andere.GetAsync(U("/kapazitaet/uebersicht?ab=2027-01-06&wochen=2"));
        Assert.Equal(0, (await Json(leer)).GetProperty("gruppen").GetArrayLength());
    }
}
