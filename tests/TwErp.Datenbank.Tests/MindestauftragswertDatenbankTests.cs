using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Partner;
using TwErp.Partner.Contracts;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Mindestauftragswert am Kunden: folgt dem Standard des Mandanten, bis jemand einen eigenen Wert setzt; Rechte, Protokoll, Import und Bestand.</summary>
public sealed class MindestauftragswertDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string P = "/api/partner";

    private static async Task<JsonNode> Lies(Task<HttpResponseMessage> aufruf, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        using var antwort = await aufruf;
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.RequestUri}: {antwort.StatusCode} {text}");
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static Task<JsonNode> Get(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => Lies(c.GetAsync(new Uri(pfad, UriKind.Relative)), erwartet);

    private static Task<JsonNode> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => Lies(c.PostAsJsonAsync(new Uri(pfad, UriKind.Relative), inhalt), erwartet);

    private static Task<JsonNode> Put(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => Lies(c.PutAsJsonAsync(new Uri(pfad, UriKind.Relative), inhalt), erwartet);

    private static decimal? Eigener(JsonNode partner) => partner["rollen"]![0]!["mindestauftragswertEuro"]?.GetValue<decimal>();

    private static decimal Standard(JsonNode partner) => partner["mindestauftragswertStandardEuro"]!.GetValue<decimal>();

    private static Task<JsonNode> Setze(HttpClient c, JsonNode partner, decimal? wert, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        var e = partner.DeepClone();
        e["rollen"]![0]!["mindestauftragswertEuro"] = wert;
        return Put(c, $"{P}/{partner["id"]}", e, erwartet);
    }

    /// <summary>Wirksamer Wert, wie ihn preise und angebot über den Vertrag lesen.</summary>
    private async Task<MindestauftragswertInfo> Auskunft(string nummer)
    {
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, Mandant, "Test");
        return (await scope.ServiceProvider.GetRequiredService<IKundenAuskunft>().LesenAsync(nummer))!.Mindestauftragswert;
    }

    private const string Mandant = "931";

    [DatenbankFact]
    public async Task Vertrieb_setzt_einen_eigenen_Wert_sonst_gilt_der_Standard_des_Mandanten()
    {
        await db.MandantAnlegenAsync(Mandant);
        using var admin = db.Client(Mandant);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb, Mandant);
        var folgt = await Post(vertrieb, P, new { name = "Muster Folgt" }, HttpStatusCode.Created);
        var eigen = await Post(vertrieb, P, new { name = "Muster Eigen" }, HttpStatusCode.Created);
        Assert.Equal((null, 250m), (Eigener(folgt), Standard(folgt)));
        var (nrFolgt, nrEigen) = ((string)folgt["nummer"]!, (string)eigen["nummer"]!);
        Assert.Equal(new(250m, Mindestwertherkunft.Standard), await Auskunft(nrFolgt));

        eigen = await Setze(vertrieb, eigen, 180.5m);
        Assert.Equal(180.5m, Eigener(eigen));
        Assert.Equal(new(180.5m, Mindestwertherkunft.Kunde), await Auskunft(nrEigen));
        foreach (var unsinn in new[] { -1m, 10_000_000m, 1.005m })
        {
            Assert.NotNull((await Setze(vertrieb, eigen, unsinn, HttpStatusCode.BadRequest))["errors"]!["rollen[0].mindestauftragswertEuro"]);
        }

        // Den Standard ändert nur der Administrator; wer keinen eigenen Wert hat, folgt sofort.
        Assert.Equal(0, (int)(await Get(vertrieb, $"{P}/einstellung"))["version"]!);
        await Put(vertrieb, $"{P}/einstellung", new { mindestauftragswertEuro = 1, version = 0 }, HttpStatusCode.Forbidden);
        await Put(admin, $"{P}/einstellung", new { mindestauftragswertEuro = -1, version = 0 }, HttpStatusCode.BadRequest);
        await Put(admin, $"{P}/einstellung", new { version = 0 }, HttpStatusCode.BadRequest);
        Assert.Equal(1, (int)(await Put(admin, $"{P}/einstellung", new { mindestauftragswertEuro = 300, version = 0 }))["version"]!);
        await Put(admin, $"{P}/einstellung", new { mindestauftragswertEuro = 400, version = 0 }, HttpStatusCode.Conflict);
        Assert.Equal(new(300m, Mindestwertherkunft.Standard), await Auskunft(nrFolgt));
        Assert.Equal(new(180.5m, Mindestwertherkunft.Kunde), await Auskunft(nrEigen));
        Assert.Contains("300", (await Get(admin, $"{P}/einstellung/aenderungen")).ToJsonString(), StringComparison.Ordinal);

        // 0 ist ein eigener Wert, null der Weg zurück zum Standard; beides steht im Protokoll.
        eigen = await Setze(vertrieb, eigen, 0m);
        Assert.Equal(new(0m, Mindestwertherkunft.Kunde), await Auskunft(nrEigen));
        eigen = await Setze(vertrieb, eigen, null);
        Assert.Equal(new(300m, Mindestwertherkunft.Standard), await Auskunft(nrEigen));
        var protokoll = await Get(vertrieb, $"{P}/{eigen["id"]}/aenderungen");
        Assert.Equal(3, protokoll.AsArray().Count(a => a!.ToJsonString().Contains("MindestauftragswertEuro", StringComparison.Ordinal)));
    }

    [DatenbankFact]
    public async Task Ohne_Feldrecht_unsichtbar_und_unveraenderlich()
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        foreach (var c in new[] { av, lesen })
        {
            Assert.DoesNotContain("mindestauftragswert", (await Get(c, $"{P}/nummer/100002")).ToJsonString(), StringComparison.OrdinalIgnoreCase);
            await Get(c, $"{P}/einstellung", HttpStatusCode.Forbidden);
            await Get(c, $"{P}/einstellung/aenderungen", HttpStatusCode.Forbidden);
        }
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        var p = await Get(kalkulator, $"{P}/nummer/100002");
        Assert.Equal(150m, Eigener(p));
        await Setze(kalkulator, p, 1m, HttpStatusCode.Forbidden);
    }

    [DatenbankFact]
    public async Task Import_uebernimmt_eigene_Werte_und_laesst_leere_dem_Standard()
    {
        await db.MandantAnlegenAsync("932");
        using var c = db.Client("932");
        object Datei(string text) => new { dateiname = "kunden.csv", inhalt = Encoding.UTF8.GetBytes(text) };
        var schlecht = await Post(c, $"{P}/import/vorschau", Datei("Firma;Ort;Mindestauftragswert\nA GmbH;X;-5\n"));
        Assert.Contains("kein Betrag", schlecht["zeilen"]![0]!["meldungen"]!.ToJsonString(), StringComparison.Ordinal);
        await Post(c, $"{P}/import", Datei("Firma;Ort;Mindestauftragswert\nErste Muster GmbH;Musterstadt;1.250,50 €\nZweite Probe KG;Demoheim;\nDritte Beispiel AG;Musterhafen;0\n"));
        var werte = new Dictionary<string, decimal?>();
        foreach (var z in (await Get(c, $"{P}?groesse=50"))["zeilen"]!.AsArray())
        {
            werte[(string)z!["name"]!] = Eigener(await Get(c, $"{P}/{z["id"]}"));
        }
        Assert.Equal((1250.5m, null, 0m), (werte["Erste Muster GmbH"], werte["Zweite Probe KG"], werte["Dritte Beispiel AG"]));
    }

    /// <summary>Kunden aus dem Stand v2026.12.20 haben nach der Migration keinen eigenen Wert, folgen also dem Standard 250 €; sonst ändert sich an ihnen nichts.</summary>
    [DatenbankFact]
    public async Task Migration_laesst_vorhandene_Kunden_dem_Standard_folgen()
    {
        var q = db.Praefix + "mw_";
        string S(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Vertrieb);
        async Task Wandern(string? ziel)
        {
            await using var scope = host.Services.CreateAsyncScope();
            await ((DbContext)scope.ServiceProvider.GetRequiredService(typeof(PartnerModule).Assembly.GetType("TwErp.Partner.Persistenz.PartnerDbContext")!)).GetService<IMigrator>().MigrateAsync(ziel);
        }
        await Wandern("20261223035144_Ueberfuehrung");
        Assert.Equal(0, await db.ZaehleAsync(S("select count(*) from information_schema.columns where table_schema = '{q}partner' and column_name = 'mindestauftragswert_euro'")));
        var kunden = await db.ZaehleAsync(S("select count(*) from \"{q}partner\".rolle where rolle = 'Kunde' and zahlungsbedingung is not null"));
        Assert.True(kunden >= 4);

        await Wandern(null);
        Assert.Equal(kunden, await db.ZaehleAsync(S("select count(*) from \"{q}partner\".rolle where rolle = 'Kunde' and zahlungsbedingung is not null and mindestauftragswert_euro is null")));
        var p = await Get(c, $"{P}/nummer/100001");
        Assert.Equal((null, 250m), (Eigener(p), Standard(p)));
        Assert.Equal(300m, Eigener(await Setze(c, p, 300m)));
    }
}
