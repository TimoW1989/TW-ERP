using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Listen seitenweise gegen PostgreSQL: lückenlose Seiten bei gleichen Sortierwerten, Grenzen und Feldrechte an jedem
/// Listenendpunkt, Suchspalte mit denselben Regeln wie Server und Browser, Kennzahlen gleich dem Schnappschuss.
/// </summary>
public sealed class ListenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string A = "/api/material/artikel";
    private const string C = "/api/material/chargen";
    private const string K = "/api/kalkulation";

    private sealed record Fall(string Suche, string?[] Felder, bool Trifft);

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Get(HttpClient client, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        using var antwort = await client.GetAsync(U(pfad));
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{pfad}: {antwort.StatusCode} {text}");
        using var dokument = JsonDocument.Parse(text);
        return dokument.RootElement.Clone();
    }

    private static (int Treffer, int Gesamt) Zahlen(JsonElement l) => (l.GetProperty("treffer").GetInt32(), l.GetProperty("gesamt").GetInt32());

    private static List<string> Nummern(JsonElement l) => [.. l.Zeilen().Select(z => z.GetProperty("nummer").ToString())];

    /// <summary>Vervielfältigt einen Demoartikel samt Charge; berechnete Spalten füllt die Datenbank.</summary>
    private Task VervielfaeltigenAsync(int anzahl) => db.AusfuehrenAsync($$"""
        do $$
        declare spalten text; werte text;
        begin
          select string_agg(quote_ident(column_name), ','), string_agg(case column_name when 'id' then 'gen_random_uuid()' when 'nummer' then '''SEITE-'' || lpad(g::text, 4, ''0'')'
            when 'bezeichnung' then '''Seitenteil ''|| g % 3' else 'a.' || quote_ident(column_name) end, ',') into spalten, werte
          from information_schema.columns where table_schema = '{p}material' and table_name = 'artikel' and is_generated = 'NEVER';
          execute 'insert into {p}material.artikel(' || spalten || ') select ' || werte || ' from generate_series(1, {{anzahl}}) g, {p}material.artikel a where a.nummer = ''40000001''';
        end $$;
        """);

    [DatenbankFact]
    public async Task Seiten_haengen_lueckenlos_aneinander_auch_bei_gleicher_Bezeichnung()
    {
        await VervielfaeltigenAsync(230);
        using var client = db.Client();
        foreach (var sortierung in new[] { "", "nummer", "-nummer", "bezeichnung", "-bezeichnung", "zeichnungsnummer", "-geaendertAm" })
        {
            var gesehen = new List<string>();
            for (var seite = 1; seite <= 5; seite++)
            {
                var l = await Get(client, $"{A}?suche=seitenteil&groesse=50&seite={seite}&sortierung={sortierung}");
                Assert.Equal(230, Zahlen(l).Treffer);
                Assert.True(Zahlen(l).Gesamt > 230);
                Assert.Equal((seite, 50), (l.GetProperty("seite").GetInt32(), l.GetProperty("groesse").GetInt32()));
                gesehen.AddRange(Nummern(l));
            }
            Assert.Equal((230, 230), (gesehen.Count, gesehen.Distinct().Count()));
        }
        // Hinter dem Ende: keine Zeilen, aber die Trefferzahl, mit der die Oberfläche auf die letzte Seite geht.
        var dahinter = await Get(client, $"{A}?suche=seitenteil&groesse=50&seite=6");
        Assert.Equal((0, 230), (dahinter.Zeilen().Count(), Zahlen(dahinter).Treffer));
        // Ohne Angabe 100 Zeilen; Filter und Suche gelten über den ganzen Bestand, nicht nur über die Seite.
        Assert.Equal(100, (await Get(client, A)).Zeilen().Count());
        Assert.Equal(["SEITE-0230"], Nummern(await Get(client, $"{A}?suche=seite-0230")));
        var bezeichnungen = (await Get(client, $"{A}?suche=seitenteil&groesse=200&sortierung=-bezeichnung")).Zeilen().Select(z => z.GetProperty("bezeichnung").GetString()).ToList();
        Assert.Equal(bezeichnungen.OrderDescending(StringComparer.Ordinal), bezeichnungen);
    }

    private const string Buchungen = "/api/werkzeuge/komponenten/{nummer}/buchungen";

    /// <summary>Listen unter einem Objekt brauchen eines, das es gibt. Wer hier fehlt, fällt auf, statt mit 404 als geprüft zu gelten.</summary>
    private static readonly Dictionary<string, string> Beispiele = new() { [Buchungen] = "/api/werkzeuge/komponenten/WK-000001/buchungen" };

    private static string MitBeispiel(string pfad)
    {
        var fertig = Beispiele.GetValueOrDefault(pfad, pfad);
        Assert.False(fertig.Contains('{', StringComparison.Ordinal), $"{pfad}: Bitte ein vorhandenes Objekt in „Beispiele“ eintragen.");
        return fertig;
    }

    private List<(string Pfad, SeitenweiseMetadata Seiten)> Listenendpunkte() =>
        [.. db.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<SeitenweiseMetadata>() is not null)
            .Select(e => (MitBeispiel("/" + e.RoutePattern.RawText!.Trim('/')), e.Metadata.GetMetadata<SeitenweiseMetadata>()!))];

    [DatenbankFact]
    public async Task Jeder_Listenendpunkt_haelt_die_Grenzen_ein()
    {
        using var client = db.Client();
        var endpunkte = Listenendpunkte();
        Assert.True(endpunkte.Count >= 5);
        foreach (var (pfad, seiten) in endpunkte)
        {
            foreach (var (abfrage, feld) in new[] { ("groesse=201", "groesse"), ("groesse=0", "groesse"), ("seite=0", "seite"), ("sortierung=id", "sortierung"), ($"suche={new string('x', 201)}", "suche") })
            {
                var problem = await Get(client, $"{pfad}?{abfrage}", HttpStatusCode.BadRequest);
                Assert.True(problem.GetProperty("errors").TryGetProperty(feld, out _), $"{pfad}?{abfrage}: {problem}");
            }
            foreach (var feld in seiten.Sortierfelder.SelectMany(f => new[] { f, "-" + f }))
            {
                var l = await Get(client, $"{pfad}?groesse=2&sortierung={feld}");
                Assert.InRange(l.Zeilen().Count(), 0, 2);
            }
            Assert.Equal(200, (await Get(client, $"{pfad}?groesse=200")).GetProperty("groesse").GetInt32());
        }
    }

    [DatenbankFact]
    public async Task Buchungen_einer_Komponente_blaettern_und_sortieren()
    {
        using var client = db.Client();
        var platz = (await Get(client, "/api/werkzeuge/lagerorte")).EnumerateArray().First(l => l.GetProperty("pfad").GetString()!.Contains("Fach 1", StringComparison.Ordinal)).GetProperty("id").GetGuid();
        for (var menge = 1; menge <= 5; menge++)
        {
            using var antwort = await client.PostAsJsonAsync(U("/api/werkzeuge/komponenten/WK-000001/buchungen"), new { schluessel = Guid.NewGuid(), art = "Zugang", menge, nachLagerortId = platz });
            Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        }
        var pfad = Beispiele[Buchungen];
        async Task<List<int>> Mengen(string abfrage) => [.. (await Get(client, $"{pfad}?{abfrage}")).Zeilen().Select(z => z.GetProperty("menge").GetInt32())];
        // Neueste zuerst, auch ohne Angabe; die zweite Seite setzt fort.
        Assert.Equal([5, 4], await Mengen("groesse=2"));
        Assert.Equal([3, 2], await Mengen("groesse=2&seite=2&sortierung=-zeit"));
        Assert.Equal([1, 2, 3, 4, 5], (await Mengen("groesse=200&sortierung=zeit"))[^5..]);
        Assert.InRange(Zahlen(await Get(client, $"{pfad}?groesse=2")).Treffer, 5, int.MaxValue);
    }

    [DatenbankFact]
    public async Task Nach_verborgenen_Feldern_sortiert_niemand()
    {
        var katalog = db.Factory.Services.GetRequiredService<Berechtigungskatalog>();
        var geprueft = new List<string>();
        foreach (var (pfad, seiten) in Listenendpunkte())
        {
            foreach (var rolle in Systemrollen.Alle)
            {
                using var client = db.Factory.Als(rolle);
                using var ohne = await client.GetAsync(U(pfad));
                if (ohne.StatusCode != HttpStatusCode.OK)
                {
                    continue;
                }
                foreach (var feld in seiten.Sortierfelder)
                {
                    var recht = katalog.Alle.FirstOrDefault(b => b.IstFeld && pfad.StartsWith($"/api/{b.Modul}", StringComparison.Ordinal) && b.Felder?.Contains(feld) == true)?.Schluessel
                        ?? seiten.Zeile.GetProperty(feld, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance)!.GetCustomAttribute<FeldrechtAttribute>()?.Schluessel;
                    var verborgen = recht is not null && !katalog.Rolle(rolle).Contains(recht);
                    foreach (var sortierung in new[] { feld, "-" + feld })
                    {
                        var antwort = await Get(client, $"{pfad}?sortierung={sortierung}", verborgen ? HttpStatusCode.Forbidden : HttpStatusCode.OK);
                        if (verborgen)
                        {
                            Assert.Equal(recht, antwort.GetProperty("berechtigung").GetString());
                            geprueft.Add($"{rolle} {feld}");
                        }
                    }
                }
            }
        }
        Assert.Contains($"{Systemrollen.Vertrieb} herstellkostenJeStueck", geprueft);
        // Auch die Suche verrät nichts: Herstellkosten stehen in keiner Suchspalte, und die Zeile enthält sie nicht.
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        var zeile = (await Get(vertrieb, $"{K}?sortierung=-positionswert")).Zeilen().First();
        Assert.False(zeile.TryGetProperty("herstellkostenJeStueck", out _));
        Assert.True(zeile.TryGetProperty("preisJePreiseinheit", out _));
    }

    [DatenbankFact]
    public async Task Kennzahlen_der_Kalkulationsliste_sind_immer_gleich_dem_Schnappschuss()
    {
        using var client = db.Client();
        string[] felder = ["herstellkostenJeStueck", "verkaufspreisJeStueck", "preisJePreiseinheit", "positionswert"];
        async Task<List<string>> Abgleich()
        {
            var zeilen = (await Get(client, K)).Zeilen().ToList();
            Assert.NotEmpty(zeilen);
            foreach (var z in zeilen)
            {
                var schnappschuss = (await Get(client, $"{K}/{z.GetProperty("id").GetGuid()}")).GetProperty("schnappschuss");
                Assert.All(felder, f => Assert.Equal(schnappschuss.GetProperty(f).GetDecimal(), z.GetProperty(f).GetDecimal()));
            }
            return [.. zeilen.Select(z => z.ToString())];
        }
        var vorher = await Abgleich();

        // Ändern: neue Losgröße, neuer Schnappschuss, neue Spalten im selben Schreibvorgang.
        var erste = (await Get(client, $"{K}?nummer=1")).Zeilen().Single();
        var pfad = $"{K}/{erste.GetProperty("id").GetGuid()}";
        var detail = await Get(client, pfad);
        var auftrag = System.Text.Json.Nodes.JsonNode.Parse(detail.GetProperty("auftrag").GetRawText())!;
        auftrag["losgroesse"] = 77;
        using (var antwort = await client.PutAsJsonAsync(U(pfad), new { version = detail.GetProperty("version").GetInt32(), auftrag }))
        {
            Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        }
        var nachher = await Abgleich();
        Assert.NotEqual(vorher, nachher);

        // Berechnete Spalten lassen sich nicht von Hand setzen; ohne Schnappschuss (Start-Aufgabe fehlt noch) rechnet die Liste dasselbe.
        await Assert.ThrowsAsync<PostgresException>(() => db.AusfuehrenAsync("update {p}kalkulation.kalkulation set positionswert = 1"));
        await db.AusfuehrenAsync("update {p}kalkulation.kalkulation set schnappschuss = null");
        Assert.Equal(0, await db.ZaehleAsync("select count(positionswert) + count(herstellkosten_je_stueck) from {p}kalkulation.kalkulation"));
        Assert.Equal(nachher, (await Get(client, K)).Zeilen().Select(z => z.ToString()));
    }

    [DatenbankFact]
    public async Task Suchspalte_findet_wie_Server_und_Browser()
    {
        var faelle = JsonSerializer.Deserialize<List<Fall>>(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "suchfaelle.json")), JsonSerializerOptions.Web)!;
        faelle.Add(new("ÄÖÜß größe", ["äöüß", "GRÖSSE Größe\u202F5"], true));
        await using var verbindung = new NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        await using (var anlegen = new NpgsqlCommand($"create temp table faelle(a text, b text, c text, d text, suche text generated always as ({Suchspalte.Ausdruck("a", "b", "c", "d")}) stored)", verbindung))
        {
            await anlegen.ExecuteNonQueryAsync();
        }
        foreach (var f in faelle)
        {
            await using var schreiben = new NpgsqlCommand("truncate faelle; insert into faelle(a, b, c, d) values (@a, @b, @c, @d)", verbindung);
            for (var i = 0; i < 4; i++)
            {
                schreiben.Parameters.AddWithValue($"{(char)('a' + i)}", NpgsqlTypes.NpgsqlDbType.Text, (object?)f.Felder.ElementAtOrDefault(i) ?? DBNull.Value);
            }
            await schreiben.ExecuteNonQueryAsync();
            var trifft = true;
            foreach (var wort in Suchtext.Woerter(f.Suche))
            {
                await using var suchen = new NpgsqlCommand("select suche like any(@m) from faelle", verbindung);
                suchen.Parameters.AddWithValue("m", Fachbegriffe.Suchformen(wort).Select(Suchtext.Muster).ToArray());
                trifft &= (bool)(await suchen.ExecuteScalarAsync())!;
            }
            Assert.True(f.Trifft == trifft, $"{f.Suche} in {string.Join("|", f.Felder)}");
        }
    }

    [DatenbankFact]
    public async Task Suchspalten_haben_einen_Trigramm_Index()
    {
        Assert.Equal(3, await db.ZaehleAsync("""
            select count(*) from pg_indexes where case when (schemaname, tablename) in (('{p}material', 'artikel'), ('{p}material', 'charge'), ('{p}kalkulation', 'kalkulation'))
              then indexdef like '%USING gin (suche%gin_trgm_ops)' end -- erst das Schema: andere löscht ein Test nebenan vielleicht gerade
            """));
    }

    [DatenbankFact]
    public async Task Genannte_Nummern_liefern_nur_diese_im_eigenen_Mandanten()
    {
        await db.MandantAnlegenAsync("905");
        using var client = db.Client();
        using var fremd = db.Client("905");
        // „Zuletzt bearbeitet“: auch Vorartikel und gesperrte, die die Liste sonst ausblendet; Unbekanntes fehlt einfach.
        Assert.Equal(["20000001", "50000004"], Nummern(await Get(client, $"{A}?nummern=50000004&nummern=20000001&nummern=gibtesnicht")));
        Assert.Equal(["26-000002", "26-000001"], Nummern(await Get(client, $"{C}?nummern=26-000001&nummern=26-000002")));
        Assert.Equal(["2", "1"], Nummern(await Get(client, $"{K}?nummern=1&nummern=2&nummern=x")));
        Assert.Equal(["3101"], Nummern(await Get(client, "/api/ressourcen/arbeitsplaetze?nummern=3101")));
        Assert.Equal(["1.0503", "PE1000"], Nummern(await Get(client, "/api/material/werkstoffe?nummern=PE1000&nummern=1.0503")));
        Assert.Equal(["BM-00001"], Nummern(await Get(client, "/api/ressourcen/betriebsmittel?nummern=BM-00001")));
        foreach (var pfad in new[] { $"{A}?nummern=20000001", $"{C}?nummern=26-000001", $"{K}?nummern=1", "/api/material/werkstoffe?nummern=PE1000" })
        {
            Assert.Empty(Nummern(await Get(fremd, pfad)));
        }
    }

    [DatenbankFact]
    public async Task Filter_der_Auswahllisten_wirken_am_Server()
    {
        using var client = db.Client();
        var platten = (await Get(client, $"{A}?art=Halbzeug&art=Eigenhalbzeug&form=Platte&form=Blech&gesperrt=false")).Zeilen().ToList();
        Assert.NotEmpty(platten);
        Assert.All(platten, a => Assert.True(a.GetProperty("art").GetString() is "Halbzeug" or "Eigenhalbzeug" && a.GetProperty("form").GetString() is "Platte" or "Blech" && !a.GetProperty("gesperrt").GetBoolean()));
        var pflicht = (await Get(client, $"{A}?chargenpflichtig=true")).Zeilen().ToList();
        Assert.NotEmpty(pflicht);
        Assert.All(pflicht, a => Assert.True(a.GetProperty("chargenpflichtig").GetBoolean()));
        // Zähler neben den Filtern: gesperrte im gewählten Status, unabhängig von Suche und Schalter.
        var gesperrt = (await Get(client, $"{A}?gesperrt=true")).GetProperty("treffer").GetInt32();
        Assert.Equal(gesperrt, (await Get(client, $"{A}?gesperrt=false&suche=gibtesnicht")).GetProperty("gesperrt").GetInt32());
        // Chargen über Bezeichnung und Werkstoff ihres Artikels.
        Assert.Contains("26-000013", Nummern(await Get(client, $"{C}?suche=rundstahl%20c45")));
    }
}
