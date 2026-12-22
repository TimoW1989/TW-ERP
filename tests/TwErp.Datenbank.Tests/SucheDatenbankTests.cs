using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Sicherheit;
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
        return [.. (await Json(antwort)).EnumerateArray().Select(x => x.GetProperty("nummer").GetString()!).Order(StringComparer.Ordinal)];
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
            Assert.Contains("100001", await Treffer(client, "artikel", suche));
        }
        Assert.Equal(["100001"], await Treffer(client, "artikel", "rundstahl 40"));
        Assert.Equal(["100003"], await Treffer(client, "artikel", "60.3x5"));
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
        Assert.Equal(["100001"], await Treffer(werker, "artikel", "rundstahl 40"));
    }

    [DatenbankFact]
    public async Task Werkstoff_am_Artikel_ueber_Kurznamen_mehrdeutig_mit_Treffern()
    {
        using var client = db.Client();
        static JsonObject Artikel(string nummer, string werkstoff) => new()
        {
            ["nummer"] = nummer,
            ["bezeichnung"] = $"Drehteil {werkstoff}",
            ["art"] = "Teil",
            ["form"] = "Teil",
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
}
