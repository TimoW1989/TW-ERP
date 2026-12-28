using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Material;
using TwErp.Material.Contracts;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Dublettenprüfung: Sperre beim Sichern, Nebenläufigkeit, Bestandsliste MM07, Nachziehen nach der Migration. Eigene Fixture.</summary>
public sealed class DublettenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string A = "/api/material/artikel";
    private const string D = "/api/material/dubletten";
    private const string VorDubletten = "20261223035221_Partnerzuordnung";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static string? T(JsonElement e, string feld) => e.GetProperty(feld).ValueKind == JsonValueKind.Null ? null : e.GetProperty(feld).ToString();

    private static async Task<JsonElement> Senden(Task<HttpResponseMessage> anfrage, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        using var antwort = await anfrage;
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.StatusCode}: {text}");
        using var dokument = JsonDocument.Parse(text.Length == 0 ? "null" : text);
        return dokument.RootElement.Clone();
    }

    private static async Task<string> Grundfehler(Task<HttpResponseMessage> anfrage) =>
        (await Senden(anfrage, HttpStatusCode.BadRequest)).GetProperty("errors").GetProperty("dublettengrund")[0].GetString()!;

    private static JsonObject Karton(string bezeichnung, string? teilenummer = null, string? hersteller = null) => new()
    {
        ["vorlage"] = "verpackung",
        ["bezeichnung"] = bezeichnung,
        ["basiseinheit"] = "STK",
        ["herstellerTeilenummer"] = teilenummer,
        ["hersteller"] = hersteller,
    };

    private static JsonObject Platte(decimal dicke, decimal laenge = 2000m, decimal breite = 1000m) => new()
    {
        ["vorlage"] = "pressplatte",
        ["werkstoff"] = "PE1000",
        ["sorte"] = "REIN",
        ["farbe"] = "natur",
        ["mass1"] = dicke,
        ["laenge"] = laenge,
        ["breite"] = breite,
        ["basiseinheit"] = "KG",
        ["lagereinheit"] = "STK",
    };

    private static JsonObject Mit(JsonObject e, string feld, JsonNode? wert)
    {
        var neu = e.DeepClone().AsObject();
        neu[feld] = wert;
        return neu;
    }

    private static Task<JsonElement> Anlegen(HttpClient client, JsonObject e) => Senden(client.PostAsJsonAsync(U(A), e), HttpStatusCode.Created);

    private static async Task<JsonElement> Dubletten(HttpClient client, JsonObject e, string? id = null) =>
        (await Senden(client.PostAsJsonAsync(U($"{A}/vorschau{(id is null ? "" : $"?id={id}")}"), e))).GetProperty("dubletten");

    private static async Task<List<JsonElement>> Gruppen(HttpClient client, string suche, string mehr = "") =>
        [.. (await Senden(client.GetAsync(U($"{D}?suche={Uri.EscapeDataString(suche)}{mehr}")))).Zeilen()];

    private async Task<TErgebnis> ImMandantAsync<TErgebnis>(string mandant, Func<IServiceProvider, Task<TErgebnis>> arbeit)
    {
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, mandant, "Test");
        return await arbeit(scope.ServiceProvider);
    }

    /// <summary>Wird ein Artikel gelöscht, während die Liste seine Paare rechnet, zeigt sie die übrigen, statt mit einem Serverfehler zu enden.</summary>
    [DatenbankFact]
    public async Task Artikel_waehrend_des_Rechnens_geloescht_laesst_die_Liste_nicht_scheitern()
    {
        using var client = db.Client();
        var bleibt = T(await Anlegen(client, Platte(63m)), "nummer")!;
        var geht = T(await Anlegen(client, Platte(63m, 1000m, 2000m)), "nummer")!;

        await using var verbindung = new NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        await using var loeschen = await verbindung.BeginTransactionAsync();
        await using (var befehl = new NpgsqlCommand($"delete from \"{db.Praefix}material\".artikel where nummer = '{geht}'", verbindung, loeschen))
        {
            Assert.Equal(1, await befehl.ExecuteNonQueryAsync());
        }
        // Die Liste sieht den Artikel noch und wartet beim Schreiben seines Paares auf das Löschen.
        var liste = client.GetAsync(U($"{D}?suche={bleibt}"));
        var wartet = 0L;
        for (var i = 0; i < 300 && wartet == 0 && !liste.IsCompleted; i++)
        {
            await Task.Delay(100);
            wartet = await db.ZaehleAsync("select count(*) from pg_stat_activity where wait_event_type = 'Lock' and query like '%{p}material%dublettenpaar%'");
        }
        Assert.Equal(1, wartet);
        await loeschen.CommitAsync();

        Assert.Empty((await Senden(liste)).Zeilen());
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}material\".artikel where dubletten_offen"));
    }

    [DatenbankFact]
    public async Task Sicherer_Treffer_haelt_an_bis_ein_Grund_fuer_die_gesehenen_Artikel_dasteht()
    {
        using var client = db.Client();
        var erste = T(await Anlegen(client, Platte(61m)), "nummer")!;

        // Vertauschte Länge und Breite warnen nur, eine andere Dicke ist ein anderer Artikel.
        Assert.Equal((erste, "false"), (await Dubletten(client, Platte(61m, 1000m, 2000m))).EnumerateArray().Single() is var d ? (T(d, "nummer"), T(d, "sicher")!.ToLowerInvariant()) : default);
        Assert.Empty((await Dubletten(client, Platte(62m))).EnumerateArray());

        Assert.Contains(erste, await Grundfehler(client.PostAsJsonAsync(U(A), Platte(61m))), StringComparison.Ordinal);
        Assert.Contains("Höchstens", await Grundfehler(client.PostAsJsonAsync(U(A), Mit(Platte(61m), "dublettengrund", new string('x', 201)))), StringComparison.Ordinal);
        // Der Grund gilt nicht für einen Artikel, den der Benutzer nicht gesehen hat.
        var begruendet = Mit(Platte(61m), "dublettengrund", "Kundeneigentum");
        Assert.Contains(erste, await Grundfehler(client.PostAsJsonAsync(U(A), Mit(begruendet, "dublettenGesehen", new JsonArray("99999999")))), StringComparison.Ordinal);
        var zweite = await Anlegen(client, Mit(begruendet, "dublettenGesehen", new JsonArray(erste)));
        Assert.Equal($"Trotz {erste}: Kundeneigentum", T(zweite, "dublettengrund"));

        // Sichtbar im Protokoll des Artikels und als Entscheidung.
        var protokoll = (await Senden(client.GetAsync(U($"{A}/{T(zweite, "id")}/aenderungen")))).ToString();
        Assert.Contains("Kundeneigentum", protokoll, StringComparison.Ordinal);
        Assert.Empty(await Gruppen(client, erste));
        var entschieden = (await Gruppen(client, erste, "&ansicht=KeinDuplikat")).Single().GetProperty("paare").EnumerateArray().Single();
        Assert.Equal((erste, T(zweite, "nummer"), "Kundeneigentum"), (T(entschieden, "a"), T(entschieden, "b"), T(entschieden, "entscheidgrund")));
    }

    [DatenbankFact]
    public async Task Hersteller_Teilenummer_ist_nur_beim_selben_Hersteller_sicher()
    {
        using var client = db.Client();
        var erste = T(await Anlegen(client, Karton("Klebeband braun", "KB-50/66", "Muster Verpackung GmbH")), "nummer")!;
        Assert.Contains("gleicher Hersteller", await Grundfehler(client.PostAsJsonAsync(U(A), Karton("Packband", "kb-50/66", "MUSTER Verpackung"))), StringComparison.Ordinal);
        Assert.Contains(erste, await Grundfehler(client.PostAsJsonAsync(U(A), Karton("Packband", "KB-50/66"))), StringComparison.Ordinal);
        var andere = await Anlegen(client, Karton("Etikettenrolle", "KB-50/66", "Beispiel Etiketten AG"));
        Assert.Equal("Beispiel Etiketten AG", T(andere, "hersteller"));
    }

    [DatenbankFact]
    public async Task Gleichzeitige_Anlagen_derselben_Sache_ergeben_genau_einen_Artikel()
    {
        using var client = db.Client();
        for (var runde = 0; runde < 5; runde++)
        {
            var e = Platte(70m + runde);
            var antworten = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => client.PostAsJsonAsync(U(A), e)));
            Assert.Equal(1, antworten.Count(a => a.StatusCode == HttpStatusCode.Created));
            Assert.Equal(11, antworten.Count(a => a.StatusCode == HttpStatusCode.BadRequest));
            foreach (var a in antworten)
            {
                a.Dispose();
            }
        }
        // Zwei verschiedene Artikel gleichzeitig auf dieselben Maße geändert: Nur einer darf.
        var (x, y) = (await Anlegen(client, Platte(81m)), await Anlegen(client, Platte(82m)));
        var beide = await Task.WhenAll(new[] { x, y }.Select(a => client.PutAsJsonAsync(U($"{A}/{T(a, "id")}"), Mit(Mit(Platte(83m), "bezeichnung", T(a, "bezeichnung")), "version", 1))));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.BadRequest], beide.Select(a => a.StatusCode).Order());
    }

    [DatenbankFact]
    public async Task Aendern_haelt_nur_an_wenn_der_Artikel_dadurch_derselbe_wird()
    {
        using var client = db.Client();
        var erste = T(await Anlegen(client, Platte(91m)), "nummer")!;
        var zweite = await Anlegen(client, Platte(92m));
        var pfad = U($"{A}/{T(zweite, "id")}");
        var geaendert = Mit(Mit(Platte(91m), "bezeichnung", "Platte B"), "version", 1);
        Assert.Contains(erste, await Grundfehler(client.PutAsJsonAsync(pfad, geaendert)), StringComparison.Ordinal);
        var gesichert = await Senden(client.PutAsJsonAsync(pfad, Mit(geaendert, "dublettengrund", "liegt beim Kunden")));
        Assert.Equal((2, $"Trotz {erste}: liegt beim Kunden"), (gesichert.GetProperty("version").GetInt32(), T(gesichert, "dublettengrund")));
        // Danach lässt er sich weiter pflegen, ohne noch einmal zu fragen.
        await Senden(client.PutAsJsonAsync(pfad, Mit(Mit(geaendert, "version", 2), "bezeichnung", "Platte B neu")));
        Assert.DoesNotContain((await Dubletten(client, Mit(geaendert, "version", 3), T(zweite, "id"))).EnumerateArray(), d => T(d, "nummer") == erste);
    }

    [DatenbankFact]
    public async Task Bestandsliste_ersetzen_unterscheiden_und_wieder_aufleben()
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var a = await Anlegen(av, Karton("Holzkeil Buche gross"));
        var b = await Anlegen(av, Karton("Buche-Holzkeil, groß"));
        var gruppe = Assert.Single(await Gruppen(av, "Holzkeil"));
        Assert.Equal((T(a, "nummer"), false, 2), (T(gruppe, "nummer"), gruppe.GetProperty("sicher").GetBoolean(), gruppe.GetProperty("artikel").GetArrayLength()));
        Assert.Contains("Schreibweise", T(gruppe.GetProperty("paare")[0], "grund"), StringComparison.Ordinal);
        Assert.Empty(await Gruppen(av, "Holzkeil", "&sicher=true"));

        object Entscheid(int versionB, string? grund) => new { a = T(a, "nummer"), versionA = 1, b = T(b, "nummer"), versionB, grund };
        Assert.True((await Senden(av.PostAsJsonAsync(U($"{D}/kein-duplikat"), Entscheid(1, " ")), HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("grund", out _));
        Assert.Equal(1, (await Senden(av.PostAsJsonAsync(U($"{D}/kein-duplikat"), Entscheid(7, "x")), HttpStatusCode.Conflict)).GetProperty("aktuelleVersion").GetInt32());
        await Senden(av.PostAsJsonAsync(U($"{D}/kein-duplikat"), Entscheid(1, "anderer Winkel")), HttpStatusCode.NoContent);
        Assert.Empty(await Gruppen(av, "Holzkeil"));
        Assert.Single(await Gruppen(av, "Holzkeil", "&ansicht=KeinDuplikat"));

        // Eine Änderung ohne Merkmale (Einheit) lässt die Entscheidung stehen, ein geändertes Merkmal belebt das Paar wieder.
        var pfadB = U($"{A}/{T(b, "id")}");
        await Senden(av.PutAsJsonAsync(pfadB, Mit(Mit(Karton("Buche-Holzkeil, groß"), "verkaufseinheit", "STK"), "version", 1)));
        Assert.Empty(await Gruppen(av, "Holzkeil"));
        await Senden(av.PutAsJsonAsync(pfadB, Mit(Karton("Holzkeil, Buche groß"), "version", 2)));
        gruppe = Assert.Single(await Gruppen(av, "Holzkeil"));
        await Senden(av.PostAsJsonAsync(U($"{D}/kein-duplikat"), Entscheid(3, "wieder geprüft")), HttpStatusCode.NoContent);
        var entscheid = (await Gruppen(av, "Holzkeil", "&ansicht=KeinDuplikat")).Single().GetProperty("paare")[0];
        Assert.Equal("wieder geprüft", T(entscheid, "entscheidgrund"));
        await Senden(av.DeleteAsync(U($"{D}/kein-duplikat/{T(entscheid, "entscheid")}")), HttpStatusCode.NoContent);
        Assert.Single(await Gruppen(av, "Holzkeil"));

        // Ersetzen: b gesperrt, a gilt; die Anlage schlägt den Nachfolger vor, die Liste ist leer.
        Assert.Equal(0, (await Senden(av.GetAsync(U($"{D}/verwendung?artikel={T(b, "nummer")}")))).GetProperty("chargen").GetInt32());
        await Senden(av.PostAsJsonAsync(U($"{D}/ersetzen/{T(b, "id")}"), new { durch = T(a, "nummer"), version = 1 }), HttpStatusCode.Conflict);
        using (var ersetzt = await av.PostAsJsonAsync(U($"{D}/ersetzen/{T(b, "id")}"), new { durch = T(a, "nummer"), version = 3 }))
        {
            Assert.True(ersetzt.IsSuccessStatusCode, await ersetzt.Content.ReadAsStringAsync());
        }
        Assert.Empty(await Gruppen(av, "Holzkeil"));
        var alt = (await Senden(av.GetAsync(U($"{A}?nummer={T(b, "nummer")}")))).Zeilen().Single();
        Assert.Equal((true, T(a, "nummer")), (alt.GetProperty("gesperrt").GetBoolean(), T(alt, "ersetztDurch")));
        await Senden(av.PutAsJsonAsync(U($"{A}/{T(a, "id")}"), Mit(Karton("Unterlegklotz"), "version", 1)));
        var vorschlag = (await Dubletten(av, Karton("holzkeil buche GROSS"))).EnumerateArray().Single();
        Assert.Equal((T(b, "nummer"), T(a, "nummer")), (T(vorschlag, "nummer"), T(vorschlag.GetProperty("nachfolger"), "nummer")));
    }

    [DatenbankFact]
    public async Task Rechte_und_fremde_Kundennamen_nur_fuer_Berechtigte()
    {
        await ImMandantAsync("900", sp => sp.GetRequiredService<IVorartikel>().AnlegenOderFindenAsync(new("Geheimer Testkunde", "DUB-77-10", "A", "Deckel", "drehteil")));
        foreach (var rolle in new[] { Systemrollen.Vertrieb, Systemrollen.Kalkulator, Systemrollen.Werker, Systemrollen.NurLesen })
        {
            using var ohne = db.Factory.Als(rolle);
            Assert.Equal("material.dublette.pruefen", T(await Senden(ohne.GetAsync(U(D)), HttpStatusCode.Forbidden), "berechtigung"));
            await Senden(ohne.PostAsJsonAsync(U($"{D}/kein-duplikat"), new { }), HttpStatusCode.Forbidden);
        }
        const string Frage = "/api/material/vorartikel/aehnlich?kunde=Demokunde+N9&zeichnungsnummer=DUB-77-10&index=A&bezeichnung=Haube&vorlage=drehteil";
        using var mit = db.Factory.Als(Systemrollen.Vertrieb);
        var treffer = (await Senden(mit.GetAsync(U(Frage)))).EnumerateArray().Single();
        Assert.Contains("Geheimer Testkunde", T(treffer, "grund"), StringComparison.Ordinal);
        Assert.Null(T(treffer, "zeichnungsnummer"));

        using var blind = db.Factory.MitBerechtigungen("material.vorartikel.anlegen", "material.artikel.sehen", "material.artikel.anlegen", "material.artikel.aendern", "material.werkstoff.sehen", "material.dublette.pruefen");
        blind.DefaultRequestHeaders.Add(TestAnmeldung.MandantKopf, "900");
        Assert.DoesNotContain("Geheimer", (await Senden(blind.GetAsync(U(Frage)))).ToString(), StringComparison.Ordinal);
        var teil = new JsonObject { ["vorlage"] = "drehteil", ["bezeichnung"] = "Haube", ["zeichnungsnummer"] = "DUB-77-10", ["kunde"] = "Demokunde N9", ["basiseinheit"] = "STK" };
        using var voll = db.Client();
        var dubletten = await Dubletten(blind, teil);
        Assert.Equal(1, dubletten.GetArrayLength());
        Assert.DoesNotContain("Geheimer", dubletten.ToString(), StringComparison.Ordinal);
        Assert.Contains("Geheimer", (await Dubletten(voll, teil)).ToString(), StringComparison.Ordinal);
        await ImMandantAsync("900", sp => sp.GetRequiredService<IVorartikel>().AnlegenOderFindenAsync(new("Demokunde N9", "DUB-77-10", "A", "Haube", "drehteil")));
        var liste = await Gruppen(blind, "DUB-77-10");
        Assert.Single(liste);
        Assert.DoesNotContain("Geheimer", liste[0].ToString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Teile_einer_Liste_finden_andere_Schreibweise_angehaengten_Index_und_einander()
    {
        await ImMandantAsync("900", sp => sp.GetRequiredService<IVorartikel>().AnlegenOderFindenAsync(new("Demokunde N8", "LST-4711", "A", "Lagerbock", "fraesteil")));
        var r = await ImMandantAsync("900", sp => sp.GetRequiredService<IVorartikel>().AehnlicheAsync("Demokunde N8", null,
            [new("LST-4711-B", null, "Lagerbock", "fraesteil"), new("NEU-1000-20", "A", "Achse", "drehteil"), new("NEU-1000-20-B", "B", "Achse", "drehteil"), new("GANZ-9", "A", "Rad", "drehteil")]));
        var a = Assert.Single(r[0].Artikel);
        Assert.Equal(("LST-4711", "B"), (a.Zeichnungsnummer, a.Index));
        Assert.Equal([2], r[1].Zeilen.Select(z => z.Zeile));
        Assert.Equal([1], r[2].Zeilen.Select(z => z.Zeile));
        Assert.Empty(r[3].Artikel);
        Assert.Empty(r[3].Zeilen);
    }

    [DatenbankFact]
    public async Task Bestand_aus_v2026_12_21_bekommt_Schluessel_und_Paare_ohne_neue_Version()
    {
        var q = db.Praefix + "du_";
        string P(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        const string Summe = """select coalesce(sum(hashtext(nummer || bezeichnung || version::text || geaendert_am::text)::bigint), 0) from "{q}material".artikel""";
        long vorher, anzahl;
        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q }))
        {
            host.CreateClient().Dispose();
            await using var scope = host.Services.CreateAsyncScope();
            var kontext = (DbContext)scope.ServiceProvider.GetRequiredService(typeof(MaterialModule).Assembly.GetType("TwErp.Material.Persistenz.MaterialDbContext")!);
            await kontext.GetService<IMigrator>().MigrateAsync(VorDubletten);
            // Echte Demodaten im alten Stand, dazu ein Doppel, das damals noch durchging.
            await db.AusfuehrenAsync(P("""
                insert into "{q}material".artikel (id, mandant_nummer, nummer, bezeichnung, art, vorlage, status, werkstoff_id, form, mass1, laenge, breite, sorte, farbe, oberflaeche, rezyklat,
                    chargenpflichtig, zeichnungsteil, basiseinheit, lagereinheit, gesperrt, erstellt_am, geaendert_am, version)
                select gen_random_uuid(), '900', n, 'Altbestand ' || n, 'Eigenhalbzeug', 'pressplatte', 'Freigegeben', w.id, 'Platte', 47, l, b, 'REIN', 'natur', 'Gehobelt', 'Neuware', true, false, 'KG', 'KG', false, now(), now(), 3
                from "{q}material".werkstoff w, (values ('ALT-D1', 2000, 1000), ('ALT-D2', 2000, 1000)) x (n, l, b) where w.mandant_nummer = '900' and w.nummer = 'PE1000';
                """));
            vorher = await db.ZaehleAsync(P(Summe));
            anzahl = await db.ZaehleAsync(P("""select count(*) from "{q}material".artikel"""));
            Assert.True(anzahl > 10, $"{anzahl} Artikel");
        }
        await using var neu = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var client = neu.Als(Systemrollen.Administrator);
        Assert.Equal(vorher, await db.ZaehleAsync(P(Summe)));
        Assert.Equal(anzahl, await db.ZaehleAsync(P("""select count(*) from "{q}material".artikel where dublettenregel > 0 and dublettenabdruck <> '' and dubletten_offen""")));
        var paar = Assert.Single(await Gruppen(client, "Altbestand"));
        Assert.True(paar.GetProperty("sicher").GetBoolean());
        // Hier liegen nur die Demodaten: Untereinander ist keiner ihrer Artikel sicher doppelt.
        Assert.Equal(["ALT-D1", "ALT-D2"], (await Gruppen(client, "", "&sicher=true&groesse=200")).SelectMany(g => g.GetProperty("artikel").EnumerateArray()).Select(a => T(a, "nummer")).Order());
        Assert.Contains("ALT-D1", await Grundfehler(client.PostAsJsonAsync(U(A), Platte(47m))), StringComparison.Ordinal);
        // Das Nachziehen ist keine Änderung am Artikel und steht in keinem Protokoll.
        Assert.Equal(0, await db.ZaehleAsync(P("""select count(*) from "{q}material".aenderung where objektschluessel like 'ALT-D%'""")));
    }

    [DatenbankFact]
    public async Task Demodaten_sind_untereinander_nicht_sicher_gleich()
    {
        await db.MandantAnlegenAsync("957");
        using var client = db.Client("957");
        Assert.Equal((0, 0), (await Senden(client.GetAsync(U(D)))) is var l ? (l.GetProperty("treffer").GetInt32(), l.GetProperty("inArbeit").GetInt32()) : default);
        using var demo = db.Client();
        foreach (var g in await Gruppen(demo, "", "&sicher=true&groesse=200"))
        {
            // Nur, was andere Tests dieser Klasse angelegt haben; mitgeliefert ist kein sicheres Doppel.
            Assert.DoesNotContain(g.GetProperty("artikel").EnumerateArray(), a => T(a, "nummer")!.EndsWith("000001", StringComparison.Ordinal));
        }
    }
}
