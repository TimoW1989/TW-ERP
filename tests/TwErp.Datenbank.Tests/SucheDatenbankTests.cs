using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Material.Contracts;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Gemeinsame Suchlogik in SQL (dieselben Fälle wie Server und Browser, <c>tests/suchfaelle.json</c>), Suche in Artikeln,
/// Chargen und Werkstoffen auf den Demodaten, Werkstoff am Artikel über den Kurznamen.
/// </summary>
public sealed class SucheDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private sealed record Fall(string Suche, string?[] Felder, bool Trifft);

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        return dokument.RootElement.Clone();
    }

    private static async Task<List<string>> Treffer(HttpClient client, string liste, string suche)
    {
        using var antwort = await client.GetAsync(U($"/api/material/{liste}?suche={Uri.EscapeDataString(suche)}"));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        return [.. (await Json(antwort)).Zeilen().Select(x => x.GetProperty("nummer").GetString()!).Order(StringComparer.Ordinal)];
    }

    [DatenbankFact]
    public async Task Suchfaelle_in_SQL_wie_im_Speicher_nur_mit_Parametern()
    {
        var faelle = JsonSerializer.Deserialize<List<Fall>>(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "suchfaelle.json")), JsonSerializerOptions.Web)!;
        await using var scope = db.Factory.Services.CreateAsyncScope();
        var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
        var m = new MandantEintrag { Nummer = "SUCHE", Name = "x" };
        kern.Mandanten.Add(m);
        foreach (var f in faelle)
        {
            m.Name = string.Join("|", f.Felder);
            await kern.SaveChangesAsync();
            var abfrage = kern.Mandanten.AsNoTracking().Where(x => x.Nummer == "SUCHE").Suche(f.Suche, x => x.Name);
            Assert.True(f.Trifft == await abfrage.AnyAsync(), $"{f.Suche} in {m.Name}");
        }
        kern.Mandanten.Remove(m);
        await kern.SaveChangesAsync();

        // Suchwörter stehen nie im SQL-Text, sondern als Parameter.
        var sql = kern.Mandanten.Suche("geheim'; drop table x --", x => x.Name).ToQueryString();
        Assert.DoesNotContain("geheim", string.Join('\n', sql.Split('\n').Where(z => !z.StartsWith("--", StringComparison.Ordinal))), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Artikel_Chargen_und_Werkstoffe_wortweise()
    {
        using var client = db.Client();
        foreach (var suche in new[] { "rundstahl 40", "Ø40", "rund c45", "C45 RUND", "⌀ 40 1.0503" })
        {
            Assert.Contains("20000001", await Treffer(client, "artikel", suche));
        }
        Assert.Equal(["20000001"], await Treffer(client, "artikel", "rundstahl 40"));
        Assert.Equal(["20000003"], await Treffer(client, "artikel", "60.3x5"));
        Assert.Empty(await Treffer(client, "artikel", "rundstahl 4_"));
        Assert.Empty(await Treffer(client, "artikel", "%rund"));

        Assert.Equal(["26-000013", "26-000014"], await Treffer(client, "chargen", "1.0503"));
        Assert.Equal(["26-000013"], await Treffer(client, "chargen", "rund c45"));
        Assert.Equal(["26-000013"], await Treffer(client, "chargen", "rundstahl S-26-04417"));
        Assert.Equal(["1.0503"], await Treffer(client, "werkstoffe", "vergütungsstahl c45"));
    }

    [DatenbankFact]
    public async Task Suche_bleibt_im_Mandanten()
    {
        await db.MandantAnlegenAsync("904");
        using var fremd = db.Client("904");
        Assert.Empty(await Treffer(fremd, "artikel", "rundstahl 40"));
        Assert.Empty(await Treffer(fremd, "chargen", "1.0503"));
        using var werker = db.Factory.Als(Systemrollen.Werker);
        Assert.Equal(["20000001"], await Treffer(werker, "artikel", "rundstahl 40"));
    }

    [DatenbankFact]
    public async Task Werkstoff_am_Artikel_ueber_Kurznamen_mehrdeutig_mit_Treffern()
    {
        using var client = db.Importeur();
        static JsonObject Artikel(string nummer, string werkstoff) => new()
        {
            ["nummer"] = nummer,
            ["bezeichnung"] = $"Drehteil {werkstoff}",
            ["vorlage"] = "fertigteil-sonstig",
            ["werkstoff"] = werkstoff,
            ["basiseinheit"] = "STK",
            ["lagereinheit"] = "STK",
            ["rezyklat"] = "Neuware",
        };
        using var angelegt = await client.PostAsJsonAsync(U("/api/material/artikel"), Artikel("K-1", "c45"));
        var a = await Json(angelegt);
        Assert.True(angelegt.StatusCode == HttpStatusCode.Created, a.ToString());
        Assert.Equal(("1.0503", "C45"), (a.GetProperty("werkstoff").GetString(), a.GetProperty("werkstoffBezeichnung").GetString()));
        var vorschau = await Json(await client.PostAsJsonAsync(U("/api/material/artikel/vorschau"), Artikel("K-2", "PE 1000")));
        Assert.Empty(vorschau.GetProperty("fehler").EnumerateObject());
        Assert.Equal(0.93m, vorschau.GetProperty("dichteWirksam").GetDecimal());

        // Zweiter Werkstoff mit gleichem Kurznamen: Meldung nennt beide; die Nummer bleibt eindeutig.
        using var zweiter = await client.PostAsJsonAsync(U("/api/material/werkstoffe"), new { nummer = "1.1191", bezeichnung = "C45E", kurzname = "C45", art = "Stahl", dichteGcm3 = 7.85m, zerspanungsgruppe = "P2" });
        Assert.Equal(HttpStatusCode.Created, zweiter.StatusCode);
        using var mehrdeutig = await client.PostAsJsonAsync(U("/api/material/artikel"), Artikel("K-3", "C45"));
        Assert.Equal(HttpStatusCode.BadRequest, mehrdeutig.StatusCode);
        var meldung = (await Json(mehrdeutig)).GetProperty("errors").GetProperty("werkstoff")[0].GetString()!;
        Assert.Contains("„C45“ passt zu mehreren Werkstoffen: 1.0503 (C45, Vergütungsstahl), 1.1191 (C45E, C45). Bitte die Nummer eintragen.", meldung, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(U("/api/material/artikel"), Artikel("K-3", "1.1191"))).StatusCode);

        // Gesperrte zählen nicht mehr mit; unbekannte Namen bekommen Vorschläge.
        var w = await Json(zweiter);
        using var gesperrt = await client.PutAsJsonAsync(U($"/api/material/werkstoffe/{w.GetProperty("id").GetGuid()}"), new { nummer = "1.1191", bezeichnung = "C45E", kurzname = "C45", art = "Stahl", dichteGcm3 = 7.85m, zerspanungsgruppe = "P2", gesperrt = true, version = 1 });
        Assert.Equal(HttpStatusCode.OK, gesperrt.StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(U("/api/material/artikel"), Artikel("K-4", "C45"))).StatusCode);
        var unbekannt = (await Json(await client.PostAsJsonAsync(U("/api/material/artikel"), Artikel("K-5", "C4")))).GetProperty("errors").GetProperty("werkstoff")[0].GetString()!;
        Assert.Contains("Den Werkstoff C4 gibt es für diesen Mandanten nicht. Ähnlich: 1.0503 (C45, Vergütungsstahl)", unbekannt, StringComparison.Ordinal);
    }

    /// <summary>Welle 11: Bindestriche, Punkte und Leerzeichen in Kennungen sind egal, in Maßen nicht; die genaue Nummer steht zuerst, auch gesperrt.</summary>
    [DatenbankFact]
    public async Task Kennungen_mit_anderen_Trennzeichen_und_die_genaue_Nummer_zuerst()
    {
        using var client = db.Importeur();
        async Task Anlegen(string nummer, string bezeichnung)
        {
            using var antwort = await client.PostAsJsonAsync(U("/api/material/artikel"), new { nummer, bezeichnung, vorlage = "fertigteil-sonstig", werkstoff = "PE1000", basiseinheit = "STK", lagereinheit = "STK", rezyklat = "Neuware" });
            Assert.True(antwort.StatusCode == HttpStatusCode.Created, await antwort.Content.ReadAsStringAsync());
        }
        await Anlegen("TR-1", "Winkel SG-9118");
        await Anlegen("TR-2", "Winkel SG.9118");
        await Anlegen("TR-3", "Winkel SG 9118");
        await Anlegen("TR-4", "Winkel SG-9119, Maß 2-5");
        await Anlegen("TR-5", "Buchse zu 99990001");
        await Anlegen("ZZ-99990001", "Zylinder mit gleicher Endung");
        await Anlegen("99990001", "Zylinder");
        foreach (var suche in new[] { "SG9118", "sg-9118", "SG 9118", "SG.9118" })
        {
            Assert.Equal(["TR-1", "TR-2", "TR-3"], await Treffer(client, "artikel", suche));
        }
        // Ein Punkt in einem Maß ist ein Komma.
        Assert.DoesNotContain("TR-4", await Treffer(client, "artikel", "2.5"));

        await db.AusfuehrenAsync("update {p}material.artikel set gesperrt = true where nummer = '99990001'; update {p}material.artikel set bezeichnung = 'Aa zu 99990001', nummer = '10-A' where nummer = 'TR-5'");
        using var antwort = await client.GetAsync(U("/api/material/artikel?suche=99990001"));
        Assert.Equal([("99990001", true), ("10-A", false), ("ZZ-99990001", false)], (await Json(antwort)).Zeilen().Select(z => (z.GetProperty("nummer").GetString()!, z.GetProperty("gesperrt").GetBoolean())));
        // Auswahl der Kalkulation: Ein gesperrter Artikel ist dort nicht wählbar, dann aber auch kein anderer an seiner Stelle.
        await using var scope = db.Factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<MandantKontext>().Setze("900");
        var auskunft = scope.ServiceProvider.GetRequiredService<IArtikelAuskunft>();
        Assert.Equal(["99990001"], (await auskunft.SucheAsync("99990001", 50)).Select(a => a.Nummer));
        Assert.Contains("10-A", (await auskunft.SucheAsync("9999000", 50)).Select(a => a.Nummer));
    }

    /// <summary>Aufwand statt Zeit: Bei 20.000 Artikeln mit ähnlichen Kennungen liest die Suche über den Trigramm-Index nur einen Bruchteil der Tabelle.</summary>
    [DatenbankFact]
    public async Task Kennungssuche_liest_bei_zwanzigtausend_Artikeln_ueber_den_Index()
    {
        await db.AusfuehrenAsync("""
            do $$
            declare spalten text; werte text;
            begin
              select string_agg(quote_ident(column_name), ','), string_agg(case column_name when 'id' then 'gen_random_uuid()' when 'nummer' then '''LAST-'' || g'
                when 'bezeichnung' then '''Halter SG-'' || (100000 + g)' else 'a.' || quote_ident(column_name) end, ',') into spalten, werte
              from information_schema.columns where table_schema = '{p}material' and table_name = 'artikel' and is_generated = 'NEVER';
              execute 'insert into {p}material.artikel(' || spalten || ') select ' || werte || ' from generate_series(1, 20000) g, {p}material.artikel a where a.nummer = ''40000001''';
            end $$;
            """);
        await db.AusfuehrenAsync("vacuum analyze {p}material.artikel");
        try
        {
            using var client = db.Client();
            Assert.Equal(["LAST-15678"], await Treffer(client, "artikel", "SG115678"));
            // Nur die Suche selbst: Den Bestand („von 20.000“) zählt jede Liste einmal über die ganze Tabelle.
            async Task<Abfrageplan> Plan(string suche) =>
                (await Abfragemesser.MessenAsync(db, client, c => Treffer(c, "artikel", suche))).Plaene.Where(p => p.Sql.Contains(".suche", StringComparison.Ordinal)).MaxBy(p => p.Seiten)!;
            var tabelle = await db.ZaehleAsync("select pg_relation_size('{p}material.artikel') / 8192");
            foreach (var suche in new[] { "SG-115678", "SG115678" })
            {
                var plan = await Plan(suche);
                Assert.True(plan.Seiten * 2 < tabelle && plan.Plan.Contains("Bitmap Index Scan", StringComparison.Ordinal), $"{suche}: {plan.Seiten} von {tabelle} Seiten\n{plan.Plan}");
            }
        }
        finally
        {
            await db.AusfuehrenAsync("delete from {p}material.artikel where nummer like 'LAST-%'");
        }
    }

    /// <summary>„fraeser“ findet „Fräser“ und umgekehrt, in jeder Liste mit Suchspalte; wie getippt steht zuerst, wo die Liste selbst ordnet. Der Index hilft weiter.</summary>
    [DatenbankFact]
    public async Task Umlaut_und_Umschrift_finden_einander_wie_getippt_zuerst()
    {
        await db.AusfuehrenAsync("""
            do $$
            declare spalten text; werte text;
            begin
              select string_agg(quote_ident(column_name), ','), string_agg(case column_name when 'id' then 'gen_random_uuid()' when 'nummer' then '''UML-'' || lpad(g::text, 5, ''0'')'
                when 'bezeichnung' then 'case g when 7 then ''Fräsdorn Straße'' when 9 then ''Fraesdorn Strasse'' else ''Halter '' || g end' else 'a.' || quote_ident(column_name) end, ',') into spalten, werte
              from information_schema.columns where table_schema = '{p}material' and table_name = 'artikel' and is_generated = 'NEVER';
              execute 'insert into {p}material.artikel(' || spalten || ') select ' || werte || ' from generate_series(1, 20000) g, {p}material.artikel a where a.nummer = ''40000001''';
            end $$;
            """);
        await db.AusfuehrenAsync("vacuum analyze {p}material.artikel");
        try
        {
            using var client = db.Client();
            async Task<string[]> Reihe(string suche) =>
                [.. (await Json(await client.GetAsync(U($"/api/material/artikel?suche={Uri.EscapeDataString(suche)}")))).Zeilen().Select(z => z.GetProperty("nummer").GetString()!)];
            Assert.Equal(["UML-00009", "UML-00007"], await Reihe("fraesdorn"));
            Assert.Equal(["UML-00007", "UML-00009"], await Reihe("fräsdorn"));
            Assert.Equal(["UML-00009", "UML-00007"], await Reihe("fraesdorn strasse"));
            Assert.Equal(["UML-00007", "UML-00009"], await Reihe("FRÄSDORN STRAßE"));
            await using var scope = db.Factory.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<MandantKontext>().Setze("900");
            Assert.Equal(["UML-00009", "UML-00007"], (await scope.ServiceProvider.GetRequiredService<IArtikelAuskunft>().SucheAsync("fraesdorn", 50)).Select(a => a.Nummer));

            var tabelle = await db.ZaehleAsync("select pg_relation_size('{p}material.artikel') / 8192");
            foreach (var suche in new[] { "fraesdorn", "fraesdorn strasse" })
            {
                var plan = (await Abfragemesser.MessenAsync(db, client, c => Treffer(c, "artikel", suche))).Plaene.Where(p => p.Sql.Contains(".suche", StringComparison.Ordinal)).MaxBy(p => p.Seiten)!;
                Assert.True(plan.Seiten * 2 < tabelle && plan.Plan.Contains("Bitmap Index Scan", StringComparison.Ordinal), $"{suche}: {plan.Seiten} von {tabelle} Seiten\n{plan.Plan}");
            }
        }
        finally
        {
            await db.AusfuehrenAsync("delete from {p}material.artikel where nummer like 'UML-%'");
        }
    }
}
