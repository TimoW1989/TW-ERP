using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang.Contracts;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Freigabe vereinbarter Preise und selbst bearbeiteter Listen gegen PostgreSQL (Konzept Preise, 12a). Artikel 30000001 kostet in der Demoliste 6,80 €/kg, ab 100 kg 6,20 €/kg; 5 % darunter sind 6,46 und 5,89 €.
/// </summary>
public sealed class VereinbarungsfreigabeDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string L = "/api/preise/listen";
    private const string Vb = "/api/preise/vereinbarungen";
    private const string Artikel = "30000001";

    private static DateOnly Heute => DateOnly.FromDateTime(DateTime.Now);

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Get(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.GetAsync(new Uri(pfad, UriKind.Relative)), erwartet);

    private static async Task<JsonNode> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PostAsJsonAsync(new Uri(pfad, UriKind.Relative), inhalt), erwartet);

    private static async Task<JsonNode> Put(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PutAsJsonAsync(new Uri(pfad, UriKind.Relative), inhalt), erwartet);

    private static string T(JsonNode? n, string feld) => n![feld]?.ToString() ?? "";

    private static decimal? D(JsonNode? n, string feld) => n![feld]?.GetValue<decimal>();

    private static int V(JsonNode n) => n["version"]!.GetValue<int>();

    /// <summary>Alle Testclients heißen „test“; diese beiden sind andere Personen.</summary>
    private HttpClient Leitung(string name = "leitung") => db.Factory.AlsZweite(Systemrollen.Vertriebsleitung, name);

    private HttpClient Vertrieb() => db.Factory.Als(Systemrollen.Vertrieb);

    private async Task<string> KundeAsync()
    {
        using var admin = db.Client();
        return T(await Post(admin, "/api/partner", new { name = $"Beispiel Freigabe {Guid.NewGuid():N} GmbH", trotzdem = true }, HttpStatusCode.Created), "nummer");
    }

    private static object Eingabe(string kunde, decimal preis, int version = 0, string waehrung = "EUR", int ab = 0, string artikel = Artikel, string einheit = "KG", decimal preismenge = 1m, decimal? abHundert = null, string? bemerkung = null) => new
    {
        kunde,
        artikel,
        waehrung,
        einheit,
        preismenge,
        stufen = abHundert is { } h ? new[] { new { abMenge = 0m, preis }, new { abMenge = 100m, preis = h } } : [new { abMenge = 0m, preis }],
        gueltigAb = Heute.AddDays(ab),
        belegart = "Bestellung",
        belegnummer = "4711",
        bemerkung,
        version,
    };

    private static async Task<JsonNode> Neu(HttpClient c, object eingabe) => await Post(c, Vb, eingabe, HttpStatusCode.Created);

    private static async Task<JsonNode> Zeile(HttpClient c, JsonNode ergebnis) => Assert.Single((await Get(c, $"{Vb}?nummern={T(ergebnis["vereinbarung"], "nummer")}")).Zeilen())!;

    private static async Task<(decimal Betrag, string Quelle)> PreisAsync(HttpClient c, string kunde, decimal menge = 1m, int tage = 0)
    {
        var e = await Post(c, "/api/preise/auskunft", new { artikel = Artikel, kunde, menge, einheit = "KG", stichtag = Heute.AddDays(tage) });
        return (e["preis"]!["betrag"]!.GetValue<decimal>(), T(e["preis"]!["herkunft"], "quelle"));
    }

    [DatenbankFact]
    public async Task Genau_die_Grenze_gilt_sofort_ein_Cent_darunter_wartet_bis_eine_zweite_Person_freigibt()
    {
        using var vertrieb = Vertrieb();
        using var admin = db.Client();
        using var leitung = Leitung();
        var kunde = await KundeAsync();
        var frei = await Neu(vertrieb, Eingabe(kunde, 6.46m, abHundert: 5.89m));
        Assert.Equal((false, ""), (frei["vereinbarung"]!["wartetAufFreigabe"]!.GetValue<bool>(), T(frei, "freigabehinweis")));
        Assert.Equal((6.46m, "Vereinbarung"), await PreisAsync(vertrieb, kunde));

        // Eine Stufe reicht: ab 100 kg 5,88 statt 6,20 €.
        var neu = await Neu(vertrieb, Eingabe(kunde, 6.46m, abHundert: 5.88m, bemerkung: "Jahresmenge zugesagt"));
        Assert.True(neu["vereinbarung"]!["wartetAufFreigabe"]!.GetValue<bool>());
        Assert.Contains("ab 100 kg", T(neu, "freigabehinweis"), StringComparison.Ordinal);
        // Der bisherige Preis gilt weiter, die Auskunft nennt die wartende.
        Assert.Equal((5.89m, "Vereinbarung"), await PreisAsync(vertrieb, kunde, 100m));
        var z = await Zeile(vertrieb, neu);
        var pfad = $"{Vb}/{T(z, "id")}";
        Assert.Equal(("WartetAufFreigabe", "Wartet"), (T(z, "stand"), T(z, "freigabe")));
        Assert.Equal([T(z, "nummer")], (await Get(vertrieb, $"{Vb}?kunde={kunde}&stand=WartetAufFreigabe")).Zeilen().Select(x => T(x, "nummer")));
        Assert.DoesNotContain(T(z, "nummer"), (await Get(vertrieb, $"{Vb}?kunde={kunde}&stand=Gueltig")).ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(1, (await Get(vertrieb, $"/api/preise/kunden/{kunde}"))["anzahlVereinbarungen"]!.GetValue<int>());

        // Alles für die Entscheidung: Standard, vereinbart, Abweichung, bisher, Grund, wer.
        var ansicht = await Get(leitung, pfad + "/freigabe");
        Assert.True(ansicht["entscheiden"]!.GetValue<bool>());
        var s = ansicht["stufen"]!.AsArray();
        Assert.Equal([(0m, 6.80m, 6.46m, 6.46m, false), (100m, 6.20m, 5.88m, 5.89m, true)], s.Select(x => (D(x, "abMenge")!.Value, D(x, "standard")!.Value, D(x, "preis")!.Value, D(x, "bisher")!.Value, x!["ueberGrenze"]!.GetValue<bool>())));
        Assert.Equal(("Jahresmenge zugesagt", "test", 5m), (T(ansicht["vereinbarung"], "bemerkung"), T(ansicht["vereinbarung"], "erstelltVon"), D(ansicht, "grenze")!.Value));

        // Wer sie angelegt hat, entscheidet nicht, auch nicht als Administrator.
        Assert.False((await Get(admin, pfad + "/freigabe"))["entscheiden"]!.GetValue<bool>());
        await Post(vertrieb, pfad + "/freigeben", new { version = 1 }, HttpStatusCode.Forbidden);
        Assert.Contains("weder angelegt", T(await Post(admin, pfad + "/freigeben", new { version = 1 }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Post(admin, pfad + "/zurueckgeben", new { version = 1, grund = "x" }, HttpStatusCode.Conflict);

        ansicht = await Post(leitung, pfad + "/freigeben", new { version = 1 });
        Assert.Equal(("Erteilt", "leitung", "Gueltig"), (T(ansicht["vereinbarung"], "freigabe"), T(ansicht["vereinbarung"], "freigabeVon"), T(ansicht["vereinbarung"], "stand")));
        Assert.Equal((5.88m, "Vereinbarung"), await PreisAsync(vertrieb, kunde, 100m));
        await Post(leitung, pfad + "/freigeben", new { version = 2 }, HttpStatusCode.Conflict);
        // Was gilt, ändert niemand mehr.
        await Put(vertrieb, pfad, Eingabe(kunde, 1m, version: 2), HttpStatusCode.Conflict);
        Assert.Contains("Wartet", (await Get(vertrieb, pfad + "/aenderungen")).ToJsonString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Zurueckgegeben_geaendert_und_wieder_vorgelegt()
    {
        using var vertrieb = Vertrieb();
        using var leitung = Leitung();
        using var zweiteLeitung = Leitung("leitung2");
        var kunde = await KundeAsync();
        var z = await Zeile(vertrieb, await Neu(vertrieb, Eingabe(kunde, 5m)));
        var pfad = $"{Vb}/{T(z, "id")}";
        Assert.NotNull((await Post(leitung, pfad + "/zurueckgeben", new { version = 1 }, HttpStatusCode.BadRequest))["errors"]!["grund"]);
        Assert.Equal(("Zurueckgegeben", "Zu tief"), (T((await Post(leitung, pfad + "/zurueckgeben", new { version = 1, grund = "Zu tief" }))["vereinbarung"], "stand"), T(await Zeile(vertrieb, new JsonObject { ["vereinbarung"] = new JsonObject { ["nummer"] = T(z, "nummer") } }), "rueckgabegrund")));
        Assert.Equal((6.80m, "StandardPreisgruppe"), await PreisAsync(vertrieb, kunde));

        // Ändert die Leitung sie selbst, ist sie beteiligt und entscheidet nicht mehr.
        await Put(vertrieb, pfad, Eingabe(kunde, 6m, version: 1), HttpStatusCode.Conflict);
        var geaendert = await Put(leitung, pfad, Eingabe(kunde, 6m, version: 2));
        Assert.True(geaendert["vereinbarung"]!["wartetAufFreigabe"]!.GetValue<bool>());
        await Post(leitung, pfad + "/freigeben", new { version = 3 }, HttpStatusCode.Conflict);
        await Post(zweiteLeitung, pfad + "/freigeben", new { version = 2 }, HttpStatusCode.Conflict);
        await Post(zweiteLeitung, pfad + "/freigeben", new { version = 3 });
        Assert.Equal((6m, "Vereinbarung"), await PreisAsync(vertrieb, kunde));

        // Auf einen Preis in der Grenze geändert, gilt sie ohne Freigabe.
        z = await Zeile(vertrieb, await Neu(vertrieb, Eingabe(kunde, 5m, ab: 1)));
        Assert.False((await Put(vertrieb, $"{Vb}/{T(z, "id")}", Eingabe(kunde, 6.46m, version: 1, ab: 1)))["vereinbarung"]!["wartetAufFreigabe"]!.GetValue<bool>());
        Assert.Equal((6.46m, "Vereinbarung"), await PreisAsync(vertrieb, kunde, tage: 1));
    }

    /// <summary>6,80 → 6,50 → 6,20: Jeder Schritt ist klein, gemessen wird aber immer am Standard.</summary>
    [DatenbankFact]
    public async Task Kleine_Schritte_fremde_Waehrung_und_ein_frueher_Beginn_umgehen_die_Freigabe_nicht()
    {
        using var vertrieb = Vertrieb();
        var kunde = await KundeAsync();
        async Task<bool> Wartet(object e) => (await Neu(vertrieb, e))["vereinbarung"]!["wartetAufFreigabe"]!.GetValue<bool>();
        Assert.False(await Wartet(Eingabe(kunde, 6.50m)));
        Assert.True(await Wartet(Eingabe(kunde, 6.20m)));
        Assert.True(await Wartet(Eingabe(kunde, 6.79m, waehrung: "CHF")));
        // Vor dem Beginn der Demoliste (01.01.2026) gab es keinen Standard: Dann zählt der von heute.
        Assert.True(await Wartet(Eingabe(kunde, 6.20m, ab: new DateOnly(2025, 12, 1).DayNumber - Heute.DayNumber)));
        // Je 100 kg: 680,00 €; 646,00 frei, 645,99 nicht.
        Assert.False(await Wartet(Eingabe(kunde, 646m, preismenge: 100m)));
        Assert.True(await Wartet(Eingabe(kunde, 645.99m, preismenge: 100m)));
    }

    /// <summary>Freigeben und Ändern mit derselben Version: Genau eines gewinnt, und nie gilt ein Preis, den niemand freigegeben hat.</summary>
    [DatenbankFact]
    public async Task Gleichzeitig_freigeben_und_aendern()
    {
        using var vertrieb = Vertrieb();
        using var leitung = Leitung();
        var kunde = await KundeAsync();
        for (var i = 0; i < 6; i++)
        {
            var z = await Zeile(vertrieb, await Neu(vertrieb, Eingabe(kunde, 5m, ab: i)));
            var pfad = $"{Vb}/{T(z, "id")}";
            var antworten = await Task.WhenAll(leitung.PostAsJsonAsync(new Uri(pfad + "/freigeben", UriKind.Relative), new { version = 1 }), vertrieb.PutAsJsonAsync(new Uri(pfad, UriKind.Relative), Eingabe(kunde, 1m, version: 1, ab: i)));
            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], antworten.Select(a => a.StatusCode).Order());
            var jetzt = await Zeile(vertrieb, new JsonObject { ["vereinbarung"] = new JsonObject { ["nummer"] = T(z, "nummer") } });
            Assert.Equal(antworten[0].IsSuccessStatusCode ? ("Erteilt", 5m) : ("Wartet", 1m), (T(jetzt, "freigabe"), D(jetzt["stufen"]![0], "preis")!.Value));
        }
    }

    [DatenbankFact]
    public async Task Eigene_Preisliste_unter_der_Grenze_braucht_eine_zweite_Person()
    {
        using var admin = db.Client();
        using var leitung = Leitung();
        var kunde = await KundeAsync();
        async Task<JsonNode> Liste(string? fuer, decimal preis, string sorte = "REIN") => await Post(admin, L, new
        {
            bezeichnung = "Freigabetest",
            kunde = fuer,
            gueltigAb = Heute,
            zeilen = new[] { new { werkstoff = "PE1000", sorte, form = "Platte", dickeVon = 20, dickeBis = 30, basis = "KG", staffel = new[] { new { abMenge = 0m, preis } } } },
        }, HttpStatusCode.Created);

        var genau = await Liste(kunde, 6.46m);
        Assert.False(genau["freigabeDurchAndere"]!.GetValue<bool>());
        await Post(admin, $"{L}/{genau["id"]}/freigeben", new { version = V(genau) });

        var tief = await Liste(kunde, 6.45m);
        Assert.True(tief["freigabeDurchAndere"]!.GetValue<bool>());
        Assert.Contains("Zeile 1 liegt 5,2", T(tief, "freigabegrund"), StringComparison.Ordinal);
        Assert.Contains("weder angelegt noch zuletzt geändert", T(await Post(admin, $"{L}/{tief["id"]}/freigeben", new { version = V(tief) }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        Assert.Equal((6.46m, "KundePreisgruppe"), await PreisAsync(admin, kunde));
        await Post(leitung, $"{L}/{tief["id"]}/freigeben", new { version = V(tief) });
        Assert.Equal("Gueltig", T(await Get(admin, $"{L}/{tief["id"]}"), "stand"));

        // Wer den Standard senkt, hebelte sonst die Grenze für alle Kunden aus.
        var standard = await Liste(null, 6m);
        await Post(admin, $"{L}/{standard["id"]}/freigeben", new { version = V(standard) }, HttpStatusCode.Conflict);
        await Lies(await admin.DeleteAsync(new Uri($"{L}/{standard["id"]}?version={V(standard)}", UriKind.Relative)), HttpStatusCode.NoContent);
        // Ohne Standard für die Sorte gibt es nichts zu vergleichen.
        var ohne = await Liste(kunde, 0.10m, "Regenerat");
        await Post(admin, $"{L}/{ohne["id"]}/freigeben", new { version = V(ohne) });
    }

    /// <summary>100 % schaltet die Prüfung ab, 0 % erlaubt nichts unter dem Standard. Nur wer Regeln ändern darf.</summary>
    [DatenbankFact]
    public async Task Die_Grenze_steht_in_den_Einstellungen()
    {
        using var admin = db.Client();
        using var leitung = Leitung();
        var kunde = await KundeAsync();
        async Task Grenze(decimal prozent, HttpStatusCode erwartet = HttpStatusCode.OK)
        {
            var e = await Get(admin, "/api/preise/einstellung");
            e["freigabeProzent"] = prozent;
            await Put(admin, "/api/preise/einstellung", e, erwartet);
        }
        Assert.Equal(5m, D(await Get(admin, "/api/preise/einstellung"), "freigabeProzent"));
        await Put(leitung, "/api/preise/einstellung", new { }, HttpStatusCode.Forbidden);
        await Grenze(-1m, HttpStatusCode.BadRequest);
        await Grenze(100.01m, HttpStatusCode.BadRequest);
        try
        {
            await Grenze(100m);
            Assert.False((await Post(admin, Vb + "/pruefen", Eingabe(kunde, 0.01m)))["vereinbarung"]!["wartetAufFreigabe"]!.GetValue<bool>());
            await Grenze(0m);
            Assert.True((await Post(admin, Vb + "/pruefen", Eingabe(kunde, 6.79m)))["vereinbarung"]!["wartetAufFreigabe"]!.GetValue<bool>());
            Assert.False((await Post(admin, Vb + "/pruefen", Eingabe(kunde, 6.80m)))["vereinbarung"]!["wartetAufFreigabe"]!.GetValue<bool>());
        }
        finally
        {
            await Grenze(5m);
        }
    }

    /// <summary>Die Aufgabe geht einzeln an alle, die dürfen, nie an Beteiligte, und nennt keinen Preis; eine Rückgabe geht an den, der zuletzt daran gearbeitet hat.</summary>
    [DatenbankFact]
    public async Task Aufgabe_geht_an_alle_Freigeber_ausser_den_Beteiligten()
    {
        async Task<List<Aufgabensoll>> Soll(string typ, string nummer)
        {
            await using var scope = db.Factory.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<MandantKontext>().Setze("900");
            return [.. await scope.ServiceProvider.GetServices<IAufgabenquelle>().Single(q => q.Typ == typ).SollAsync([nummer])];
        }
        IReadOnlyList<Personeninfo> personen;
        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<MandantKontext>().Setze("900");
            personen = await scope.ServiceProvider.GetRequiredService<IBenutzerverzeichnis>().PersonenAsync();
        }
        Guid Id(string name) => personen.Single(p => p.Anmeldename == name).Id;
        var freigeber = personen.Where(p => p.Rollen.Any(r => r is Systemrollen.Administrator or Systemrollen.Vertriebsleitung)).Select(p => p.Id).ToHashSet();
        Assert.Contains(Id("demo.vertriebsleitung"), freigeber);

        using var vertrieb = db.Factory.AlsZweite(Systemrollen.Vertrieb, "demo.vertrieb");
        using var leitung = Leitung("demo.vertriebsleitung");
        using var admin = db.Factory.AlsZweite(Systemrollen.Administrator, "demo.admin");
        var z = await Zeile(vertrieb, await Neu(vertrieb, Eingabe(await KundeAsync(), 4.71m)));
        var (nummer, pfad) = (T(z, "nummer"), $"{Vb}/{T(z, "id")}");
        var soll = await Soll("preise.vereinbarung.offen", nummer);
        Assert.Equal(freigeber, soll.Select(s => s.Person!.Value).ToHashSet());
        Assert.All(soll, s => Assert.DoesNotContain("4,71", s.Text, StringComparison.Ordinal));

        await Post(admin, pfad + "/zurueckgeben", new { version = 1, grund = "Bitte 5,00" });
        Assert.Empty(await Soll("preise.vereinbarung.offen", nummer));
        Assert.Equal(Id("demo.vertrieb"), Assert.Single(await Soll("preise.vereinbarung.zurueck", nummer)).Person);

        // Die Leitung legt selbst eine an: Dann bekommen sie nur die anderen.
        z = await Zeile(leitung, await Neu(leitung, Eingabe(await KundeAsync(), 5m)));
        Assert.Equal(freigeber.Where(id => id != Id("demo.vertriebsleitung")).ToHashSet(), (await Soll("preise.vereinbarung.offen", T(z, "nummer"))).Select(s => s.Person!.Value).ToHashSet());
        await Post(leitung, $"{Vb}/{T(z, "id")}/beenden", new { version = 1, grund = "Irrtum" });
        Assert.Empty(await Soll("preise.vereinbarung.offen", T(z, "nummer")));
    }

    /// <summary>Bestand gilt unverändert weiter, auch weit unter dem Standard; eine eigene Rolle „Vertriebsleitung“ behält ihre Rechte und ihren Namen.</summary>
    [DatenbankFact]
    public async Task Migration_laesst_Bestand_und_eigene_Rollen_wie_sie_sind()
    {
        var eigen = new DatenbankFixture();
        await eigen.InitializeAsync();
        try
        {
            var typ = typeof(TwErp.Preise.PreiseModule).Assembly.GetType("TwErp.Preise.Persistenz.PreiseDbContext", throwOnError: true)!;
            await using var scope = eigen.Factory.Services.CreateAsyncScope();
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261223192608_Einsatzpreise");
            await eigen.AusfuehrenAsync("""
                insert into {p}preise.vereinbarung (id, mandant_nummer, nummer, kunde, kundenname, artikel, waehrung, basis, preismenge, staffel, gueltig_ab, beleg, zurueckgezogen, erstellt_von, erstellt_am, geaendert_am, version)
                values (gen_random_uuid(), '900', 'V-000900', '100001', 'Demokunde', '30000001', 'EUR', 'KG', 1, '[{"abMenge":0,"preis":2.5}]', current_date - 10, 'Rahmenvertrag 1', false, 'alt', now(), now(), 1)
                """);
            await wanderer.MigrateAsync();
            using var admin = eigen.Client();
            Assert.Equal((2.5m, "Vereinbarung"), await PreisAsync(admin, "100001"));
            var z = Assert.Single((await Get(admin, $"{Vb}?nummern=V-000900")).Zeilen())!;
            Assert.Equal(("Bestand", "Gueltig"), (T(z, "freigabe"), T(z, "stand")));
            Assert.Empty((await Get(admin, $"{Vb}/{T(z, "id")}/freigabe"))["stufen"]!.AsArray());

            await eigen.AusfuehrenAsync("""update "{p}benutzer".rolle set mitgeliefert = false, beschreibung = 'Unsere Leitung' where name = 'Vertriebsleitung'""");
            await eigen.AusfuehrenAsync("""delete from "{p}benutzer".rolle_berechtigung where schluessel <> 'partner.stamm.sehen' and rolle_id = (select id from "{p}benutzer".rolle where name = 'Vertriebsleitung')""");
            await scope.ServiceProvider.GetRequiredService<BenutzerStart>().RollenAbgleichenAsync();
            Assert.Equal(1, await eigen.ZaehleAsync("""select count(*) from "{p}benutzer".rolle where name = 'Vertriebsleitung' and not mitgeliefert and beschreibung = 'Unsere Leitung'"""));
            Assert.Equal(1, await eigen.ZaehleAsync("""select count(*) from "{p}benutzer".rolle_berechtigung where rolle_id = (select id from "{p}benutzer".rolle where name = 'Vertriebsleitung')"""));
        }
        finally
        {
            await eigen.DisposeAsync();
        }
    }
}
