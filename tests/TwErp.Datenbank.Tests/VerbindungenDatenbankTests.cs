using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Kernel.Data;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Material.Contracts;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Knappe Datenbankverbindungen: niemand wartet im Kreis, und ohne freie Verbindung kommt 503 in Klartext statt 500.</summary>
public sealed class VerbindungenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private static object Teil(string zeichnung) =>
        new { kunde = "Demo Pool", zeichnungsnummer = zeichnung, index = "A", bezeichnung = "Probe", vorlage = "drehteil" };

    private static string Knapp(int pool, int sekunden) =>
        new NpgsqlConnectionStringBuilder(TestDatenbank.Verbindung) { MaxPoolSize = pool, Timeout = sekunden, ApplicationName = $"knapp{pool}" }.ConnectionString;

    [DatenbankFact]
    public async Task Vierzig_gleichzeitig_mit_zwei_Verbindungen_und_nur_sechs_im_Pool()
    {
        await using var host = db.NeuerHost(new() { ["ConnectionStrings:TwErp"] = Knapp(6, 15) });
        using var client = host.Als(Systemrollen.Administrator);

        var schreiben = Enumerable.Range(1, 40).Select(i => client.PostAsJsonAsync("/api/material/vorartikel", Teil($"POOL-{i}")));
        var lesen = Enumerable.Range(1, 40).Select(_ => client.GetAsync("/api/partner"));
        var antworten = await Task.WhenAll(schreiben.Concat(lesen));

        Assert.All(antworten, a => Assert.True(a.IsSuccessStatusCode, $"{a.RequestMessage?.Method} {a.RequestMessage?.RequestUri}: {a.StatusCode}"));
    }

    /// <summary>Über den Vertrag, ohne Endpunkt: Der Dienst begrenzt selbst (daran hing der erste Lauf mit kleinem Pool).</summary>
    [DatenbankFact]
    public async Task Vertrag_Vorartikel_vierzig_gleichzeitig_mit_sechs_Verbindungen()
    {
        await using var host = db.NeuerHost(new() { ["ConnectionStrings:TwErp"] = Knapp(6, 15) });

        var ergebnisse = await Task.WhenAll(Enumerable.Range(1, 40).Select(async i =>
        {
            await using var scope = Systemkontext.Beginnen(host.Services, "900", "Test");
            return await scope.ServiceProvider.GetRequiredService<IVorartikel>().AnlegenOderFindenAsync(new("Demo Pool", $"VERTRAG-{i}", "A", "Probe", "drehteil"));
        }));

        Assert.All(ergebnisse, e => Assert.Equal(Vorartikelbefund.Angelegt, e.Befund));
    }

    /// <summary>Hält eine Rücksetzung an, bis der Test sie weiterlässt.</summary>
    private sealed class Haltemodul : IDemodaten
    {
        public SemaphoreSlim Begonnen { get; } = new(0);

        public SemaphoreSlim Weiter { get; } = new(0);

        public Task AnlegenAsync(string mandant, CancellationToken ct = default) => Task.CompletedTask;

        public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
        {
            Begonnen.Release();
            await Weiter.WaitAsync(ct);
        }
    }

    /// <summary>
    /// Erst anstellen, dann einen Platz im Vorrat belegen. Umgekehrt nähmen wartende Klicks der Rücksetzung vor ihnen und allen anderen
    /// die Plätze weg, und diese endeten nach zehn Sekunden mit 503.
    /// </summary>
    [DatenbankFact]
    public async Task Klicks_auf_Testdaten_warten_hinter_einer_Ruecksetzung_ohne_Plaetze_zu_belegen()
    {
        var hoechstens = TimeSpan.FromMinutes(2);
        await using var host = db.NeuerHost(new() { ["ConnectionStrings:TwErp"] = Knapp(6, 15) });
        using var client = host.Als(Systemrollen.Administrator);
        var paket = new Uri("/api/system/demo/zusatz/lagerplatten", UriKind.Relative);
        var modul = new Haltemodul();
        await using var scope = host.Services.CreateAsyncScope();
        var zuruecksetzen = ActivatorUtilities.CreateInstance<DemoMandant>(scope.ServiceProvider, (IEnumerable<IDemodaten>)[modul]).ZuruecksetzenAsync("900");
        Assert.True(await modul.Begonnen.WaitAsync(hoechstens));

        using var aufgegeben = new CancellationTokenSource();
        var klicks = Enumerable.Range(0, 3).Select(_ => client.PostAsync(paket, null)).ToList();
        var abgebrochen = client.PostAsync(paket, null, aufgegeben.Token);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            Assert.All(klicks, k => Assert.False(k.IsCompleted, "Ein Klick hat neben der Rücksetzung begonnen."));
            // Zwei Plätze hat der Vorrat, einen braucht die Rücksetzung.
            using var frist = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var platz = await host.Services.GetRequiredService<Verbindungsvorrat>().BelegenAsync(frist.Token);
            await aufgegeben.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abgebrochen.WaitAsync(hoechstens));
        }
        finally
        {
            modul.Weiter.Release();
        }
        Assert.Equal(DemoErgebnis.Zurueckgesetzt, await zuruecksetzen.WaitAsync(hoechstens));

        var angelegt = new List<int>();
        foreach (var antwort in await Task.WhenAll(klicks).WaitAsync(hoechstens))
        {
            Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
            angelegt.Add((await antwort.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("angelegt").GetInt32());
        }
        Assert.Equal([0, 0, 375], angelegt.Order());
    }

    [DatenbankFact]
    public async Task Ohne_freie_Verbindung_503_in_Klartext_und_nichts_gesichert()
    {
        await using var host = db.NeuerHost(new() { ["ConnectionStrings:TwErp"] = Knapp(1, 1), ["Datenbank:MigrationBeimStart"] = "false" });
        using var client = host.Als(Systemrollen.Administrator);

        // Die Nummer braucht eine zweite Verbindung, der Pool hat nur eine.
        using var antwort = await client.PostAsJsonAsync("/api/material/vorartikel", Teil("POOL-LEER"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, antwort.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(1), antwort.Headers.RetryAfter?.Delta);
        var problem = await antwort.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("Der Server ist gerade ausgelastet", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from {p}material.artikel where zeichnungsnummer = 'POOL-LEER'"));
    }

    [DatenbankFact]
    public async Task Lehnt_der_Server_die_Verbindung_ab_kommt_dieselbe_503_andere_Datenbankfehler_nicht()
    {
        foreach (var (code, erwartet) in new[] { ("53300", true), ("57P03", true), ("23505", false), ("40001", false) })
        {
            var http = new DefaultHttpContext { RequestServices = db.Factory.Services, Response = { Body = new MemoryStream() } };
            var fehler = new InvalidOperationException("beim Abfragen", new PostgresException("too many connections", "FATAL", "FATAL", code));
            var behandelt = false;
            foreach (var h in db.Factory.Services.GetServices<IExceptionHandler>())
            {
                behandelt |= await h.TryHandleAsync(http, fehler, CancellationToken.None);
            }
            Assert.Equal(erwartet, behandelt);
            Assert.Equal(erwartet ? 503 : 200, http.Response.StatusCode);
        }
    }

    [DatenbankFact]
    public async Task Unerwarteter_Fehler_nennt_eine_Kennung_auf_Deutsch_und_nichts_Technisches()
    {
        using var client = db.Client();
        await db.AusfuehrenAsync("alter table \"{p}partner\".partner rename to partner_weg");
        try
        {
            using var antwort = await client.GetAsync("/api/partner");

            Assert.Equal(HttpStatusCode.InternalServerError, antwort.StatusCode);
            var text = await antwort.Content.ReadAsStringAsync();
            Assert.Contains("Der Server konnte die Anfrage nicht ausf", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Npgsql", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("partner_weg", text, StringComparison.Ordinal);
            Assert.DoesNotContain("relation", text, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await db.AusfuehrenAsync("alter table \"{p}partner\".partner_weg rename to partner");
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(6, 2)]
    [InlineData(60, 20)]
    public void Der_Vorrat_laesst_immer_Verbindungen_fuer_die_zweite_frei(int pool, int plaetze) => Assert.Equal(plaetze, Verbindungsvorrat.Plaetze(pool));
}
