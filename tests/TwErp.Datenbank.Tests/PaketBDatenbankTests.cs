using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Benutzerverwaltung Paket B: Feldfilter (generisch über alle GET-Endpunkte), Sätze bleiben ohne Feldrecht stehen,
/// Änderungsprotokoll in derselben Transaktion, Anmeldeprotokoll, Mandantenverwaltung und Einrichtung ohne Mandant.
/// </summary>
public sealed class PaketBDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Startpasswort = "Start-Passwort-2027";
    private const string Passwort = "Eigenes-Passwort-2027";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Json(HttpResponseMessage antwort) =>
        JsonNode.Parse(await antwort.Content.ReadAsStringAsync()) ?? throw new InvalidOperationException("leere Antwort");

    /// <summary>Alle Eigenschaftsnamen eines JSON-Baums in jeder Tiefe.</summary>
    private static IEnumerable<string> Namen(JsonNode? knoten) => knoten switch
    {
        JsonObject o => o.SelectMany(p => Namen(p.Value).Prepend(p.Key)),
        JsonArray a => a.SelectMany(Namen),
        _ => [],
    };

    private async Task<(Guid Kalkulation, string Arbeitsgang, Guid Arbeitsplatz, Guid Schichtmodell)> DemoIdsAsync()
    {
        using var admin = db.Client();
        var liste = (await admin.GetFromJsonAsync<JsonNode>(U("/api/kalkulation")))!.Zeilen();
        var id = liste[0]!["id"]!.GetValue<Guid>();
        var kalkulation = await admin.GetFromJsonAsync<JsonNode>(U($"/api/kalkulation/{id}"));
        var arbeitsgang = kalkulation!["auftrag"]!["arbeitsgaenge"]![0]!["nummer"]!.GetValue<string>();
        var platz = (await admin.GetFromJsonAsync<JsonArray>(U("/api/ressourcen/arbeitsplaetze")))![0]!["id"]!.GetValue<Guid>();
        var modell = (await admin.GetFromJsonAsync<JsonArray>(U("/api/ressourcen/schichtmodelle")))![0]!["id"]!.GetValue<Guid>();
        return (id, arbeitsgang, platz, modell);
    }

    [DatenbankFact]
    public async Task Ohne_Feldberechtigung_steht_kein_sensibles_Feld_in_einer_GET_Antwort()
    {
        var (kalkulation, arbeitsgang, arbeitsplatz, modell) = await DemoIdsAsync();
        using var admin = db.Client();
        var mittel = (await admin.GetFromJsonAsync<JsonArray>(U("/api/ressourcen/betriebsmittel")))![0]!["id"]!.GetValue<Guid>();
        var preis = (await admin.GetFromJsonAsync<JsonArray>(U("/api/ressourcen/energiepreise")))![0]!["id"]!.GetValue<Guid>();
        using (var presszeit = await admin.PostAsJsonAsync(U("/api/ressourcen/presszeiten"), new { werkstoff = "PE1000", dickeVonMm = 10, dickeBisMm = 20, vorbereitungMin = 1, heizenMin = 1, haltenMin = 1, kuehlenMin = 1, entnahmeMin = 1 }))
        {
            Assert.Equal(HttpStatusCode.Created, presszeit.StatusCode);
        }
        var zeit = (await admin.GetFromJsonAsync<JsonNode>(U("/api/ressourcen/presszeiten")))!["zeilen"]![0]!["id"]!.GetValue<Guid>();
        var partner = (await admin.GetFromJsonAsync<JsonNode>(U("/api/partner?nummern=100001")))!.Zeilen()[0]!["id"]!.GetValue<Guid>();
        var katalog = db.Factory.Services.GetRequiredService<Berechtigungskatalog>();
        var routen = db.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("GET") == true)
            .Select(e => e.RoutePattern.RawText ?? "")
            .ToList();
        var geprueft = 0;

        foreach (var feld in katalog.Alle.Where(b => b.IstFeld && b.Felder is { Count: > 0 }))
        {
            var verboten = feld.Felder!.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var rolle in Systemrollen.Alle.Where(r => !katalog.Rolle(r).Contains(feld.Schluessel)))
            {
                using var client = db.Factory.Als(rolle);
                foreach (var route in routen.Where(r => r.StartsWith($"/api/{feld.Modul}", StringComparison.Ordinal)))
                {
                    var pfad = route
                        .Replace("/betriebsmittel/{id:guid}", $"/betriebsmittel/{mittel}", StringComparison.Ordinal)
                        .Replace("/energiepreise/{id:guid}", $"/energiepreise/{preis}", StringComparison.Ordinal)
                        .Replace("/presszeiten/{id:guid}", $"/presszeiten/{zeit}", StringComparison.Ordinal)
                        .Replace("/arbeitsplaetze/{id:guid}", $"/arbeitsplaetze/{arbeitsplatz}", StringComparison.Ordinal)
                        .Replace("/schichtmodelle/{id:guid}", $"/schichtmodelle/{modell}", StringComparison.Ordinal)
                        .Replace("/api/partner/{id:guid}", $"/api/partner/{partner}", StringComparison.Ordinal)
                        .Replace("/api/partner/nummer/{nummer}", "/api/partner/nummer/100001", StringComparison.Ordinal)
                        .Replace("{id:guid}", kalkulation.ToString(), StringComparison.Ordinal)
                        .Replace("{nummer}", arbeitsgang, StringComparison.Ordinal);
                    using var antwort = await client.GetAsync(U(pfad));
                    if (antwort.StatusCode != HttpStatusCode.OK)
                    {
                        continue;
                    }
                    var gefunden = Namen(await Json(antwort)).Where(verboten.Contains).Distinct().ToList();
                    Assert.True(gefunden.Count == 0, $"{rolle} GET {pfad}: {string.Join(", ", gefunden)} ohne {feld.Schluessel}");
                    geprueft++;
                }
            }
        }
        Assert.True(geprueft >= 20, $"nur {geprueft} Antworten geprüft");
    }

    [DatenbankFact]
    public async Task Vertrieb_sieht_Kalkulation_mit_Preisen_ohne_Saetze_und_Zuschlaege()
    {
        var (kalkulation, _, _, _) = await DemoIdsAsync();
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        var k = await Json(await vertrieb.GetAsync(U($"/api/kalkulation/{kalkulation}")));
        Assert.NotNull(k["ergebnis"]!["preisJePreiseinheit"]);
        Assert.NotNull(k["auftrag"]!["arbeitsgaenge"]![0]!["stueckzeitMin"]);
        Assert.Null(k["auftrag"]!["saetze"]);
        Assert.Null(k["ergebnis"]!["schema"]);
        Assert.Null(k["auftrag"]!["arbeitsgaenge"]![0]!["maschinensatzEuro"]);
        Assert.Null(k["auftrag"]!["arbeitsgaenge"]![0]!["lohnsatzEuro"]);
        Assert.NotNull(k["ergebnis"]!["positionswert"]);

        // Freie Kosten rechnen nur mit Sicht auf die Kosten (RueckschlussHostTests).
        var auftrag = await (await db.Client().GetAsync(U("/api/kalkulation/beispiel/auftrag"))).Content.ReadFromJsonAsync<JsonNode>();
        Assert.Equal(HttpStatusCode.Forbidden, (await vertrieb.PostAsJsonAsync(U("/api/kalkulation/berechnen"), auftrag)).StatusCode);
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        Assert.NotNull((await Json(await kalkulator.PostAsJsonAsync(U("/api/kalkulation/berechnen"), auftrag)))["selbstkosten"]);

        using var sichern = await vertrieb.PutAsJsonAsync(U($"/api/kalkulation/{kalkulation}"), new { version = 1, auftrag });
        Assert.Equal(HttpStatusCode.Forbidden, sichern.StatusCode);
    }

    [DatenbankFact]
    public async Task Arbeitsplatz_aendern_ohne_saetze_sehen_laesst_Saetze_stehen()
    {
        var (_, _, arbeitsplatz, _) = await DemoIdsAsync();
        using var admin = db.Client();
        var vorher = (await admin.GetFromJsonAsync<JsonObject>(U($"/api/ressourcen/arbeitsplaetze/{arbeitsplatz}")))!;
        using var ohneSaetze = db.Factory.MitBerechtigungen("ressourcen.arbeitsplatz.sehen", "ressourcen.arbeitsplatz.aendern");
        var eingabe = (JsonObject)vorher.DeepClone();
        eingabe["maschinenstundensatzEuro"] = 1m;
        eingabe["lohnstundensatzEuro"] = 1m;
        eingabe["kostenstelle"] = "X";
        eingabe["bezeichnung"] = "Ohne Sätze geändert";
        using var antwort = await ohneSaetze.PutAsJsonAsync(U($"/api/ressourcen/arbeitsplaetze/{arbeitsplatz}"), eingabe);
        Assert.True(antwort.StatusCode == HttpStatusCode.OK, await antwort.Content.ReadAsStringAsync());
        Assert.Null((await Json(antwort))["maschinenstundensatzEuro"]);

        var nachher = (await admin.GetFromJsonAsync<JsonObject>(U($"/api/ressourcen/arbeitsplaetze/{arbeitsplatz}")))!;
        Assert.Equal("Ohne Sätze geändert", nachher["bezeichnung"]!.GetValue<string>());
        foreach (var feld in new[] { "maschinenstundensatzEuro", "lohnstundensatzEuro", "kostenstelle" })
        {
            Assert.Equal(vorher[feld]!.ToJsonString(), nachher[feld]!.ToJsonString());
        }
    }

    [DatenbankFact]
    public async Task Satz_uebersteuern_steht_im_Protokoll_und_ist_nur_mit_Feldrecht_lesbar()
    {
        var (kalkulation, _, _, _) = await DemoIdsAsync();
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        var k = await Json(await kalkulator.GetAsync(U($"/api/kalkulation/{kalkulation}")));
        var auftrag = k["auftrag"]!.DeepClone();
        Assert.Empty(auftrag["saetze"]!.AsArray());
        auftrag["saetze"] = new JsonArray(new JsonObject { ["zeile"] = "120", ["wert"] = 13.5m });
        auftrag["bezeichnung"] = "Protokolltest";
        using (var put = await kalkulator.PutAsJsonAsync(U($"/api/kalkulation/{kalkulation}"), new { version = k["version"]!.GetValue<int>(), auftrag }))
        {
            Assert.True(put.StatusCode == HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        }

        var zeilen = (await kalkulator.GetFromJsonAsync<JsonArray>(U($"/api/kalkulation/{kalkulation}/aenderungen")))!;
        var zeile = zeilen[0]!;
        Assert.Equal("Geändert", zeile["aktion"]!.GetValue<string>());
        Assert.Equal("test", zeile["benutzer"]!.GetValue<string>());
        var felder = zeile["felder"]!.AsArray();
        var saetze = felder.Single(f => f!["feld"]!.GetValue<string>() == "Saetze")!;
        Assert.Equal("[]", saetze["alt"]!.GetValue<string>());
        Assert.Equal("[{\"wert\":13.5,\"zeile\":\"120\"}]", saetze["neu"]!.GetValue<string>());
        Assert.Contains(felder, f => f!["feld"]!.GetValue<string>() == "Bezeichnung");
        // Unveränderte Arbeitsgänge (neu angelegte Kindzeilen beim Sichern) erzeugen keine Einträge.
        Assert.True(!felder.Any(f => f!["feld"]!.GetValue<string>().StartsWith("Arbeitsgang", StringComparison.Ordinal)), felder.ToJsonString());

        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        var gesehen = (await vertrieb.GetFromJsonAsync<JsonArray>(U($"/api/kalkulation/{kalkulation}/aenderungen")))![0]!;
        Assert.DoesNotContain(gesehen["felder"]!.AsArray(), f => f!["feld"]!.GetValue<string>().StartsWith("Saetze", StringComparison.Ordinal));
        Assert.True(gesehen["verborgen"]!.GetValue<int>() >= 1);

        // Zentral (SM20) nur mit system.protokoll.sehen.
        Assert.Equal(HttpStatusCode.Forbidden, (await kalkulator.GetAsync(U("/api/system/protokoll"))).StatusCode);
        var zentral = (await db.Client().GetFromJsonAsync<JsonArray>(U("/api/system/protokoll?objektart=Kalkulation")))!;
        Assert.Contains(zentral, z => z!["id"]!.GetValue<Guid>() == zeile["id"]!.GetValue<Guid>());
    }

    [DatenbankFact]
    public async Task Neue_Kindzeile_protokolliert_nur_gefuellte_Felder()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        var auftrag = (JsonObject)(await kalkulator.GetFromJsonAsync<JsonNode>(U("/api/kalkulation/beispiel/auftrag")))!;
        auftrag["bezeichnung"] = "Neue Kindzeile";
        var angelegt = await Json(await kalkulator.PostAsJsonAsync(U("/api/kalkulation"), auftrag));
        var id = angelegt["id"]!.GetValue<Guid>();
        var zeilen = (JsonArray)angelegt["auftrag"]!["arbeitsgaenge"]!;
        zeilen.Add(new JsonObject { ["nummer"] = "0090", ["bezeichnung"] = "Prüfen", ["ruestzeitMin"] = 5, ["stueckzeitMin"] = 0.5, ["maschinensatzEuro"] = 10, ["lohnsatzEuro"] = 40 });
        using var geaendert = await kalkulator.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new { version = 1, auftrag = angelegt["auftrag"] });
        Assert.True(geaendert.StatusCode == HttpStatusCode.OK, await geaendert.Content.ReadAsStringAsync());

        async Task<List<JsonNode>> NeuesteFelder() =>
            [.. ((JsonArray)(await kalkulator.GetFromJsonAsync<JsonArray>(U($"/api/kalkulation/{id}/aenderungen")))![0]!["felder"]!)
                .Where(f => f!["feld"]!.GetValue<string>().StartsWith("Arbeitsgang 0090.", StringComparison.Ordinal)).Select(f => f!)];
        var neu = await NeuesteFelder();
        Assert.Contains(neu, f => f["feld"]!.GetValue<string>() == "Arbeitsgang 0090.StueckzeitMin" && f["neu"]!.GetValue<string>() == "0.5");
        // Ohne Arbeitsplatz, Rüstlohn, Fremdbezug und Detail: keine Einträge „leer → leer“, auch nicht als „geändert“ (Detail ohne Wert).
        Assert.All(neu, f => Assert.NotNull(f["neu"]));

        // Entfernen genauso: nur Felder, die einen Wert hatten.
        zeilen.RemoveAt(zeilen.Count - 1);
        using var entfernt = await kalkulator.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new { version = 2, auftrag = angelegt["auftrag"] });
        Assert.True(entfernt.StatusCode == HttpStatusCode.OK, await entfernt.Content.ReadAsStringAsync());
        var weg = await NeuesteFelder();
        Assert.NotEmpty(weg);
        Assert.All(weg, f => Assert.NotNull(f["alt"]));
        using var geloescht = await kalkulator.DeleteAsync(U($"/api/kalkulation/{id}?version=3"));
        Assert.Equal(HttpStatusCode.NoContent, geloescht.StatusCode);
    }

    [DatenbankFact]
    public async Task Protokoll_und_Aenderung_sind_eine_Transaktion()
    {
        await db.MandantAnlegenAsync("PT1");
        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
            var m = await kern.Mandanten.SingleAsync(x => x.Nummer == "PT1");
            m.Name = "Soll nicht bleiben";
            // Erzwungener Fehler im selben SaveChanges: Name ist Pflicht (not null).
            kern.Mandanten.Add(new MandantEintrag { Nummer = "PT2", Name = null! });
            await Assert.ThrowsAsync<DbUpdateException>(() => kern.SaveChangesAsync());
        }
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}kern\".aenderung where objektschluessel in ('PT1', 'PT2') and aktion <> 'Angelegt'"));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}kern\".mandant where name = 'Soll nicht bleiben'"));

        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
            (await kern.Mandanten.SingleAsync(x => x.Nummer == "PT1")).Name = "Umbenannt";
            await kern.SaveChangesAsync();
        }
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}kern\".aenderung where objektschluessel = 'PT1' and aktion = 'Geändert' and aenderungen::text like '%Umbenannt%'"));
    }

    [DatenbankFact]
    public async Task Demo_zuruecksetzen_protokolliert_nur_einen_Hinweis()
    {
        using var admin = db.Client();
        var vorher = await db.ZaehleAsync("select count(*) from \"{p}kalkulation\".aenderung");
        using var antwort = await admin.PostAsync(U("/api/system/demo/zuruecksetzen"), null);
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        Assert.Equal(vorher, await db.ZaehleAsync("select count(*) from \"{p}kalkulation\".aenderung"));
        Assert.True(await db.ZaehleAsync("select count(*) from \"{p}kern\".aenderung where aktion = 'Hinweis' and aenderungen::text like '%Demomandant zurückgesetzt%'") >= 1);
    }

    private async Task<HttpClient> SystemverwalterAsync()
    {
        var name = $"sv{Guid.NewGuid():N}"[..16];
        using (var admin = db.Client())
        {
            var rollen = (await admin.GetFromJsonAsync<JsonArray>(U("/api/system/rollen")))!;
            var adminRolle = rollen.Single(r => r!["name"]!.GetValue<string>() == Systemrollen.Administrator)!["id"]!.GetValue<Guid>();
            using var anlegen = await admin.PostAsJsonAsync(U("/api/system/benutzer"), new
            {
                anmeldename = name,
                name = "Systemverwalter Test",
                startpasswort = Startpasswort,
                aktiv = true,
                systemverwalter = true,
                mandanten = new[] { new { nummer = "900", rollen = new[] { adminRolle } } },
            });
            Assert.True(anlegen.StatusCode == HttpStatusCode.Created, await anlegen.Content.ReadAsStringAsync());
        }
        var client = db.Anonym();
        using (var anmeldung = await client.PostAsJsonAsync(U("/api/system/anmeldung"), new { anmeldename = name, passwort = Startpasswort }))
        {
            Assert.Equal(HttpStatusCode.OK, anmeldung.StatusCode);
        }
        using (var wechsel = await client.PostAsJsonAsync(U("/api/system/ich/passwort"), new { alt = Startpasswort, neu = Passwort }))
        {
            Assert.Equal(HttpStatusCode.OK, wechsel.StatusCode);
        }
        return client;
    }

    /// <summary>Welle 12: Der Demo-Systemverwalter hat ein bekanntes Passwort. Er sieht die Seiten, ändert aber nichts über den Demomandanten hinaus.</summary>
    [DatenbankFact]
    public async Task Demo_Systemverwalter_sieht_nur_an_und_erreicht_keinen_anderen_Mandanten()
    {
        using var sv = await SystemverwalterAsync();
        var nummer = $"D{Guid.NewGuid():N}"[..8];
        using (var anlegen = await sv.PostAsJsonAsync(U("/api/system/mandantenverwaltung"), new { nummer, name = "Echter Betrieb" }))
        {
            Assert.Equal(HttpStatusCode.Created, anlegen.StatusCode);
        }
        var d = Demobenutzer.Alle.Single(x => x.Systemverwalter);
        using var demo = db.Anonym();
        using (var anmeldung = await demo.PostAsJsonAsync(U("/api/system/anmeldung"), new { anmeldename = d.Anmeldename, passwort = d.Passwort }))
        {
            Assert.Equal(HttpStatusCode.OK, anmeldung.StatusCode);
        }
        Assert.True((await Json(await demo.GetAsync(U("/api/system/ich"))))["benutzer"]!["systemverwalter"]!.GetValue<bool>());
        var liste = (await Json(await demo.GetAsync(U("/api/system/mandantenverwaltung")))).AsArray().Select(m => m!["nummer"]!.GetValue<string>()).ToList();
        Assert.Equal((string[])["900"], liste);
        using var neu = await demo.PostAsJsonAsync(U("/api/system/mandantenverwaltung"), new { nummer = "D1", name = "x" });
        Assert.Equal(HttpStatusCode.Forbidden, neu.StatusCode);
        Assert.Contains("bekannte Passwörter", await neu.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var umbenennen = await demo.PutAsJsonAsync(U($"/api/system/mandantenverwaltung/{nummer}"), new { name = "x" });
        Assert.Equal(HttpStatusCode.Forbidden, umbenennen.StatusCode);

        // Benutzer: weder fremde sehen noch jemanden zum Systemverwalter oder in einen anderen Mandanten bringen.
        var benutzer = (await Json(await demo.GetAsync(U("/api/system/benutzer")))).AsArray().ToList();
        Assert.Contains(benutzer, b => b!["anmeldename"]!.GetValue<string>() == "demo.vertrieb");
        Assert.DoesNotContain(benutzer, b => b!["anmeldename"]!.GetValue<string>()!.StartsWith("sv", StringComparison.Ordinal));
        Assert.Equal(["900"], (await Json(await demo.GetAsync(U("/api/system/mandanten")))).AsArray().Select(m => m!["nummer"]!.GetValue<string>()));
        async Task<HttpStatusCode> Anlegen(string mandant, bool systemverwalter)
        {
            using var antwort = await demo.PostAsJsonAsync(U("/api/system/benutzer"), new
            {
                anmeldename = $"x{Guid.NewGuid():N}"[..16],
                name = "Versuch",
                startpasswort = Startpasswort,
                aktiv = true,
                systemverwalter,
                mandanten = new[] { new { nummer = mandant, rollen = Array.Empty<Guid>() } },
            });
            return antwort.StatusCode;
        }
        Assert.Equal(HttpStatusCode.Forbidden, await Anlegen("900", true));
        Assert.Equal(HttpStatusCode.Forbidden, await Anlegen(nummer, false));

        // Er zählt nicht als Systemverwalter der Installation: Ohne eigenen bleibt die Ersteinrichtung offen.
        using var bereich = db.Factory.Services.CreateScope();
        var kontext = bereich.ServiceProvider.GetRequiredService<BenutzerDbContext>();
        Assert.True(await kontext.Benutzer.AnyAsync(b => b.Demo && b.Systemverwalter));
        await using var transaktion = await kontext.Database.BeginTransactionAsync();
        await kontext.Benutzer.Where(b => b.Systemverwalter && !b.Demo).ExecuteUpdateAsync(s => s.SetProperty(b => b.Aktiv, false));
        Assert.True(await BenutzerStart.EinrichtungNoetigAsync(kontext));
        await transaktion.RollbackAsync();
    }

    [DatenbankFact]
    public async Task Systemverwalter_legt_Mandanten_an_wechselt_benennt_um_und_sperrt()
    {
        using var sv = await SystemverwalterAsync();
        var nummer = $"M{Random.Shared.Next(100000, 999999)}";
        using (var anlegen = await sv.PostAsJsonAsync(U("/api/system/mandantenverwaltung"), new { nummer, name = "Zweiter Betrieb" }))
        {
            Assert.True(anlegen.StatusCode == HttpStatusCode.Created, await anlegen.Content.ReadAsStringAsync());
        }
        using (var doppelt = await sv.PostAsJsonAsync(U("/api/system/mandantenverwaltung"), new { nummer, name = "Nochmal" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, doppelt.StatusCode);
        }
        var ich = await Json(await sv.GetAsync(U("/api/system/ich")));
        Assert.Contains(ich["mandanten"]!.AsArray(), m => m!["nummer"]!.GetValue<string>() == nummer);

        using (var wechsel = await sv.PostAsJsonAsync(U("/api/system/ich/mandant"), new { nummer }))
        {
            Assert.Equal(HttpStatusCode.OK, wechsel.StatusCode);
            var neu = await Json(wechsel);
            Assert.Equal(nummer, neu["mandant"]!["nummer"]!.GetValue<string>());
            Assert.Contains(neu["berechtigungen"]!.AsArray(), b => b!.GetValue<string>() == "kalkulation.kalkulation.anlegen");
        }
        using (var selbst = await sv.PutAsJsonAsync(U($"/api/system/mandantenverwaltung/{nummer}"), new { name = "Zweiter Betrieb", gesperrt = true }))
        {
            Assert.Equal(HttpStatusCode.Conflict, selbst.StatusCode);
        }
        using (var zurueck = await sv.PostAsJsonAsync(U("/api/system/ich/mandant"), new { nummer = "900" }))
        {
            Assert.Equal(HttpStatusCode.OK, zurueck.StatusCode);
        }
        using (var sperren = await sv.PutAsJsonAsync(U($"/api/system/mandantenverwaltung/{nummer}"), new { name = "Zweiter Betrieb GmbH", gesperrt = true }))
        {
            Assert.Equal(HttpStatusCode.OK, sperren.StatusCode);
        }
        using (var gesperrt = await sv.PostAsJsonAsync(U("/api/system/ich/mandant"), new { nummer }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, gesperrt.StatusCode);
        }
        var liste = await Json(await sv.GetAsync(U("/api/system/mandantenverwaltung")));
        var eintrag = liste.AsArray().Single(m => m!["nummer"]!.GetValue<string>() == nummer)!;
        Assert.Equal("Zweiter Betrieb GmbH", eintrag["name"]!.GetValue<string>());
        Assert.True(eintrag["gesperrt"]!.GetValue<bool>());
        Assert.DoesNotContain((await Json(await sv.GetAsync(U("/api/system/ich"))))["mandanten"]!.AsArray(), m => m!["nummer"]!.GetValue<string>() == nummer);

        // Mandanten-Administrator ohne Systemverwalter-Kennzeichen: 403 mit Hinweis.
        using var demoAdmin = db.Anonym();
        using (var anmeldung = await demoAdmin.PostAsJsonAsync(U("/api/system/anmeldung"), new { anmeldename = "demo.admin", passwort = "Demo-Admin-900!" }))
        {
            Assert.Equal(HttpStatusCode.OK, anmeldung.StatusCode);
        }
        using var verboten = await demoAdmin.PostAsJsonAsync(U("/api/system/mandantenverwaltung"), new { nummer = "M1", name = "x" });
        Assert.Equal(HttpStatusCode.Forbidden, verboten.StatusCode);
        Assert.Equal("systemverwalter", (await Json(verboten))["berechtigung"]!.GetValue<string>());

        // Anmeldeereignisse des Systemverwalters für SU01.
        var svId = ich["benutzer"]!["id"]!.GetValue<Guid>();
        var ereignisse = (await db.Client().GetFromJsonAsync<JsonArray>(U($"/api/system/anmeldeprotokoll?benutzer={svId}")))!;
        Assert.Contains(ereignisse, e => e!["art"]!.GetValue<string>() == "Anmeldung" && e["erfolg"]!.GetValue<bool>());
        Assert.Contains(ereignisse, e => e!["art"]!.GetValue<string>() == "Passwort geändert");
    }

    [DatenbankFact]
    public async Task Einrichtung_ohne_Mandant_legt_den_ersten_Mandanten_an()
    {
        // Unterhalb des Fixture-Präfixes: das Aufräumen dort löscht jedes Schema, auch die künftiger Module.
        var praefix = db.Praefix + "er_";
        var datei = Path.Combine(Path.GetTempPath(), $"twerp-einrichtung-{Guid.NewGuid():N}.txt");
        try
        {
            await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = praefix, ["Datenbank:DemoBeimStart"] = "false", ["Anmeldung:Einrichtungsdatei"] = datei });
            var client = host.CreateClient();
            client.DefaultRequestHeaders.Add("X-TW-Anfrage", "1");
            var system = await client.GetFromJsonAsync<JsonNode>(U("/api/system"));
            Assert.True(system!["ersterMandantNoetig"]!.GetValue<bool>());
            var code = (await File.ReadAllTextAsync(datei)).Split("Einrichtungscode: ")[1][..8];

            using (var ohne = await client.PostAsJsonAsync(U("/api/system/einrichtung"), new { code, anmeldename = "chef", name = "Chef", passwort = Passwort }))
            {
                Assert.Equal(HttpStatusCode.BadRequest, ohne.StatusCode);
                Assert.NotNull((await Json(ohne))["errors"]!["mandantNummer"]);
            }
            using var ok = await client.PostAsJsonAsync(U("/api/system/einrichtung"), new { code, anmeldename = "chef", name = "Chef", passwort = Passwort, mandantNummer = "100", mandantName = "Meine Firma GmbH" });
            Assert.True(ok.StatusCode == HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
            var ich = await Json(ok);
            Assert.Equal("100", ich["mandant"]!["nummer"]!.GetValue<string>());
            Assert.Equal("Meine Firma GmbH", ich["mandant"]!["name"]!.GetValue<string>());
        }
        finally
        {
            File.Delete(datei);
        }
    }
}
