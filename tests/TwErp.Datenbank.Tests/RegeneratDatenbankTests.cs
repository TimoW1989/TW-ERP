using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Material;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Umbenennung „(Rezyklat)“ in „(Regenerat)“ in gespeicherten Artikelbezeichnungen.</summary>
public sealed class RegeneratDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Davor = "20261223163640_Belegangaben";

    [DatenbankFact]
    public async Task Migration_aendert_nur_das_Wort_in_der_Bezeichnung_und_die_Suche_findet_beide_Woerter()
    {
        var q = db.Praefix + "rg_";
        string P(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        // Alles außer der Bezeichnung und der Suchspalte, die ihr folgt.
        var summe = P("""select coalesce(sum(hashtext((to_jsonb(a) - 'bezeichnung' - 'suche')::text)::bigint), 0) from "{q}material".artikel a""");
        var lang = new string('x', 110) + "(Rezyklat)";
        long vorher;
        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q }))
        {
            host.CreateClient().Dispose();
            await using var scope = host.Services.CreateAsyncScope();
            var kontext = (DbContext)scope.ServiceProvider.GetRequiredService(typeof(MaterialModule).Assembly.GetType("TwErp.Material.Persistenz.MaterialDbContext")!);
            await kontext.GetService<IMigrator>().MigrateAsync(Davor);
            await db.AusfuehrenAsync(P("""update "{q}material".artikel set bezeichnung = replace(bezeichnung, '(Regenerat)', '(Rezyklat)')"""));
            await db.AusfuehrenAsync(P("""update "{q}material".artikel set bezeichnung = 'Rezyklat von Hand' where nummer = '30000001'"""));
            await db.AusfuehrenAsync(P($"""update "{q}material".artikel set bezeichnung = '{lang}' where nummer = '30000002'"""));
            vorher = await db.ZaehleAsync(summe);
        }

        await using var neu = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var client = neu.Als(Systemrollen.Administrator);
        var alle = await Bezeichnungen(client, "");
        Assert.Equal("Platte PE 1000 schwarz (Regenerat) 20 mm, 3050 × 1250", alle["30000003"]);
        Assert.Equal(("Rezyklat von Hand", lang), (alle["30000001"], alle["30000002"]));
        Assert.Equal(["30000002"], alle.Where(a => a.Value.Contains("(Rezyklat)", StringComparison.Ordinal)).Select(a => a.Key));
        Assert.Equal(vorher, await db.ZaehleAsync(summe));

        var regenerat = await Bezeichnungen(client, "regenerat");
        Assert.Contains("30000003", regenerat.Keys);
        Assert.Contains("30000001", regenerat.Keys);
        foreach (var wort in new[] { "Rezyklat", "(rezyklat)", "rezy", "rege" })
        {
            Assert.Equal(regenerat.Keys.Where(n => wort[0] != '(' || n != "30000001").Order(), (await Bezeichnungen(client, wort)).Keys.Order());
        }
    }

    private static async Task<Dictionary<string, string>> Bezeichnungen(HttpClient client, string suche)
    {
        using var antwort = await client.GetAsync(new Uri($"/api/material/artikel?groesse=200&suche={Uri.EscapeDataString(suche)}", UriKind.Relative));
        antwort.EnsureSuccessStatusCode();
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        return dokument.RootElement.Clone().Zeilen().ToDictionary(a => a.GetProperty("nummer").GetString()!, a => a.GetProperty("bezeichnung").GetString()!);
    }
}
