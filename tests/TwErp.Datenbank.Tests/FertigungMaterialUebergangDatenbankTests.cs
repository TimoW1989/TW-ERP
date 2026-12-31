using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Persistenz;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang.Contracts;
using TwErp.Vorgang;

namespace TwErp.Datenbank.Tests;

/// <summary>Update einer Firma, die schon Fertigungsaufträge hat, und die Frist „Melden ohne Charge erlaubt bis“ (OCO1).</summary>
public sealed partial class FertigungMaterialDatenbankTests
{
    /// <summary>Letzte Migration vor der Materialzuordnung.</summary>
    private const string VorMaterial = "20261229103332_OhneAuftrag";

    private static DateOnly Heute => Zeitgrenzen.Zu(DateTimeOffset.UtcNow).Heute;

    private static string Tag(DateOnly tag) => tag.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task Wandern(IServiceProvider dienste, params string?[] ziele)
    {
        await using var scope = Systemkontext.Beginnen(dienste, "900", "Test");
        var wanderer = scope.ServiceProvider.GetRequiredService<FertigungDbContext>().GetService<IMigrator>();
        foreach (var ziel in ziele)
        {
            await wanderer.MigrateAsync(ziel);
        }
    }

    private static async Task Frist(HttpClient av, DateOnly? bis, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        var e = await Get(av, $"{F}/einstellung");
        string[] Gruppen(string feld) => [.. Liste(e, "gruppen").Where(g => g[feld]!.GetValue<bool>()).Select(g => T(g, "gruppe")!)];
        await Put(av, $"{F}/einstellung", new { version = I(e, "version"), nurFertig = Gruppen("nurFertig"), mitPerson = Gruppen("mitPerson"), ohneChargeBis = bis is { } b ? Tag(b) : null }, erwartet);
    }

    /// <summary>
    /// Bestand aus der Version davor: Wer schon Aufträge hat, meldet noch 90 Tage ohne Charge weiter; andere Einstellungen bleiben, und der Eintrag steht im Protokoll. Wer keine hat, beginnt gleich mit Chargen.
    /// </summary>
    [DatenbankFact]
    public async Task Update_laesst_laufende_Auftraege_noch_90_Tage_ohne_Charge_weiterlaufen()
    {
        var q = db.Praefix + "u1_";
        string S(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var av = host.Als(Systemrollen.Arbeitsvorbereitung);
        using var werker = host.Als(Systemrollen.Werker);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
            kern.Mandanten.AddRange(new MandantEintrag { Nummer = "961", Name = "Mit Auftrag" }, new MandantEintrag { Nummer = "962", Name = "Nur eingestellt" }, new MandantEintrag { Nummer = "963", Name = "Leer" });
            await kern.SaveChangesAsync();
        }

        var gruppe = T(Liste(await Get(av, $"{F}/einstellung"), "gruppen")[0], "gruppe")!;
        await Put(av, $"{F}/einstellung", new { version = 0, nurFertig = Array.Empty<string>(), mitPerson = new[] { gruppe }, ohneChargeBis = Tag(Heute) });
        using var zweiter = host.Als(Systemrollen.Arbeitsvorbereitung, "961");
        await Post(zweiter, A, new { art = "Muster", bezeichnung = "Probestück", menge = 3 }, HttpStatusCode.Created);
        using var ohne = host.Als(Systemrollen.Arbeitsvorbereitung, "962");
        await Put(ohne, $"{F}/einstellung", new { version = 0, nurFertig = Array.Empty<string>(), mitPerson = Array.Empty<string>() });

        async Task<JsonNode> Fertig(JsonNode a, int menge)
        {
            foreach (var gang in new[] { "0010", "0020" })
            {
                await Melden(werker, a, gang, "Start");
                a = await Melden(werker, a, gang, "Fertig", Gut(menge));
            }
            return a;
        }
        var angefangen = await Melden(werker, await Achsen(av, 10), "0010", "Start");
        var halb = await Achsen(av, 10);
        await Melden(werker, halb, "0010", "Start");
        await Melden(werker, halb, "0010", "Teilmenge", Gut(4));
        var frei = await Achsen(av, 10);
        var zu = await Fertig(await Achsen(av, 10), 10);
        zu = await Post(av, $"{A}/{T(zu, "nummer")}/abschliessen", new { version = I(zu, "version") });
        var weg = await Achsen(av, 10);
        weg = await Post(av, $"{A}/{T(weg, "nummer")}/abbrechen", new { version = I(weg, "version"), grund = "Probe" });

        var vorher = Heute;
        await Wandern(host.Services, VorMaterial, null);
        var nachher = Heute;

        var stand = await Get(av, $"{F}/einstellung");
        Assert.InRange(DateOnly.Parse(T(stand, "ohneChargeBis")!, CultureInfo.InvariantCulture), vorher.AddDays(90), nachher.AddDays(90));
        Assert.Equal((2, "true"), (I(stand, "version"), T(Liste(stand, "gruppen").Single(g => T(g, "gruppe") == gruppe), "mitPerson")));
        Assert.Equal((T(stand, "ohneChargeBis"), 1), (T(await Get(zweiter, $"{F}/einstellung"), "ohneChargeBis"), I(await Get(zweiter, $"{F}/einstellung"), "version")));
        Assert.Null(T(await Get(ohne, $"{F}/einstellung"), "ohneChargeBis"));
        Assert.Equal(2, await db.ZaehleAsync(S("select count(*) from \"{q}fertigung\".einstellung where ohne_charge_bis is not null")));
        Assert.Equal(2, await db.ZaehleAsync(S("select count(*) from \"{q}fertigung\".aenderung a join \"{q}fertigung\".einstellung e on a.objektschluessel = e.id::text and a.mandant_nummer = e.mandant_nummer where a.benutzer_name = 'system' and a.aenderungen -> 0 ->> 'feld' = 'OhneChargeBis' and a.aenderungen -> 0 ->> 'neu' = e.ohne_charge_bis::text")));

        // Angefangene, halb gemeldete und erst freigegebene Aufträge laufen ohne Charge bis zum Abschluss.
        angefangen = await Melden(werker, angefangen, "0010", "Fertig", Gut(10));
        Assert.Contains("nicht nachgewiesen", T(angefangen, "materialhinweis"), StringComparison.Ordinal);
        await Melden(werker, halb, "0010", "Fertig", Gut(6));
        await Melden(werker, halb, "0020", "Start");
        halb = await Melden(werker, halb, "0020", "Fertig", Gut(10));
        halb = await Post(av, $"{A}/{T(halb, "nummer")}/abschliessen", new { version = I(halb, "version") });
        frei = await Fertig(frei, 10);
        Assert.Equal(("Abgeschlossen", "Fertig", "Abgeschlossen", "Abgebrochen"), (T(halb, "status"), T(frei, "status"), T(await Get(av, $"{A}/{T(zu, "nummer")}"), "status"), T(await Get(av, $"{A}/{T(weg, "nummer")}"), "status")));
    }

    /// <summary>Eine Version ohne Fertigung bekommt das Modul neu: keine Aufträge, keine Frist, die Chargenpflicht gilt vom ersten Auftrag an.</summary>
    [DatenbankFact]
    public async Task Update_ohne_Fertigungsauftraege_setzt_keine_Frist()
    {
        var q = db.Praefix + "u2_";
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var av = host.Als(Systemrollen.Arbeitsvorbereitung);
        await Wandern(host.Services, Migration.InitialDatabase, null);
        Assert.Equal(0, await db.ZaehleAsync($"select count(*) from \"{q}fertigung\".einstellung"));
        Assert.Null(T(await Get(av, $"{F}/einstellung"), "ohneChargeBis"));
        Assert.Contains("Bitte den Aufkleber", T(await Achsen(av, 10), "materialhinweis"), StringComparison.Ordinal);
    }

    /// <summary>Solange die Frist läuft, steht sie über der Liste; 30 Tage vor dem Ende bekommt die Arbeitsvorbereitung eine Aufgabe, die mit dem Verlängern, Beenden oder Ablaufen verschwindet.</summary>
    [DatenbankFact]
    public async Task Vor_dem_Ende_der_Frist_erinnert_eine_Aufgabe()
    {
        using var av = Av();
        async Task<List<JsonNode>> Aufgaben()
        {
            await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);
            return [.. Liste(await Get(av, "/api/vorgang/aufgaben?sicht=Gruppe&nummern=OCO1"), "zeilen").Where(z => T(z, "typ") == "fertigung.uebergang.offen")];
        }
        try
        {
            await Frist(av, Heute.AddDays(31));
            Assert.Equal(Tag(Heute.AddDays(31)), T(await Get(av, A), "ohneChargeBis"));
            Assert.Empty(await Aufgaben());
            var ende = Heute.AddDays(30);
            await Frist(av, ende);
            var aufgabe = Assert.Single(await Aufgaben());
            Assert.Contains(ende.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), T(aufgabe, "text"), StringComparison.Ordinal);
            Assert.Contains("OCO1", aufgabe.ToJsonString(), StringComparison.Ordinal);
            await Frist(av, Heute.AddDays(90));
            Assert.Empty(await Aufgaben());
            // Der letzte Tag zählt noch, der danach nicht mehr.
            await Frist(av, Heute);
            Assert.Single(await Aufgaben());
            await db.AusfuehrenAsync("update \"{p}fertigung\".einstellung set ohne_charge_bis = ohne_charge_bis - 1 where mandant_nummer = '900'");
            Assert.Empty(await Aufgaben());
            Assert.Null(T(await Get(av, A), "ohneChargeBis"));
        }
        finally
        {
            await Frist(av, null);
        }
    }
}
