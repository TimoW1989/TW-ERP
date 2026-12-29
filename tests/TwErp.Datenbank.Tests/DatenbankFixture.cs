using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

// Jede Testklasse startet eigene Hosts mit eigenen Schemas; mehr als acht zugleich bremsen sich nur gegenseitig aus.
[assembly: CollectionBehavior(MaxParallelThreads = 8)]

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Verbindung für die Datenbanktests: Umgebungsvariable <c>TWERP_TEST_DB</c> oder das User Secret
/// <c>ConnectionStrings:TwErp</c> des Hosts. Die Verbindungszeichenfolge wird nie ausgegeben.
/// </summary>
internal static class TestDatenbank
{
    public const string Hinweis =
        "Keine Datenbank konfiguriert (User Secret ConnectionStrings:TwErp des Hosts oder Umgebungsvariable TWERP_TEST_DB) – Datenbanktests übersprungen.";

    public static string? Verbindung { get; } = Lesen();

    public static bool Verfuegbar => !string.IsNullOrWhiteSpace(Verbindung);

    /// <summary>
    /// Ein Lauf brauchte 64 Verbindungen, höchstens 18 davon arbeiteten. Mit 30 passen zwei Arbeitskopien und ein E2E-Host gleichzeitig auf
    /// einen Server mit 100.
    /// </summary>
    private const int Poolgrenze = 30;

    private static string? Lesen() => TwErp.Kernel.Data.DatenbankDienste.MitPoolgrenze(Quelle(), Poolgrenze);

    private static string? Quelle() =>
        Environment.GetEnvironmentVariable("TWERP_TEST_DB") is { Length: > 0 } umgebung
            ? umgebung
            : new ConfigurationBuilder().AddUserSecrets<Program>(optional: true).Build().GetConnectionString("TwErp");
}

/// <summary>Test, der eine Datenbank braucht; ohne Verbindung übersprungen (z. B. in der CI).</summary>
public sealed class DatenbankFactAttribute : FactAttribute
{
    public DatenbankFactAttribute()
    {
        if (!TestDatenbank.Verfuegbar)
        {
            Skip = TestDatenbank.Hinweis;
        }
    }
}

/// <summary>Wie <see cref="DatenbankFactAttribute"/>, mit mehreren Fällen: Test, der eine Datenbank braucht; ohne Verbindung übersprungen (z. B. in der CI).</summary>
public sealed class DatenbankTheoryAttribute : TheoryAttribute
{
    public DatenbankTheoryAttribute()
    {
        if (!TestDatenbank.Verfuegbar)
        {
            Skip = TestDatenbank.Hinweis;
        }
    }
}

/// <summary>
/// Startet den Host gegen die lokale Datenbank, isoliert über ein Schemapräfix je Testlauf
/// (<c>t_xxxxxxxx_kern</c>, <c>t_xxxxxxxx_kalkulation</c>). Anmeldung über das Test-Schema (<see cref="Client"/>)
/// oder echt per Cookie (<see cref="Anonym"/>). Die Rolle twerp darf keine Datenbanken
/// anlegen (kein CREATEDB), daher Schemas statt einer eigenen Datenbank. Nach dem Lauf werden
/// alle Schemas mit dem Präfix gelöscht.
/// </summary>
public sealed class DatenbankFixture : IAsyncLifetime
{
    public string Praefix { get; } = $"t_{Guid.NewGuid():N}"[..10] + "_";

    public WebApplicationFactory<Program> Factory => _factory ?? throw new InvalidOperationException(TestDatenbank.Hinweis);

    /// <summary>Einrichtungscode-Datei dieses Laufs (statt neben der exe, damit parallele Fixtures sich nicht stören).</summary>
    public string Einrichtungsdatei { get; } = Path.Combine(Path.GetTempPath(), $"twerp-einrichtung-{Guid.NewGuid():N}.txt");

    private WebApplicationFactory<Program>? _factory;

    /// <summary>Konfiguration der Testhosts: Schemapräfix, schnelle Hashes, ohne Ratenbegrenzung, Stempel bei jeder Anfrage prüfen.</summary>
    public Dictionary<string, string?> Konfiguration() => new()
    {
        ["ConnectionStrings:TwErp"] = TestDatenbank.Verbindung,
        ["Datenbank:SchemaPraefix"] = Praefix,
        ["Datenbank:MigrationBeimStart"] = "true",
        ["Datenbank:DemoBeimStart"] = "true",
        ["Anmeldung:HashIterationen"] = "1000",
        ["Anmeldung:AnmeldungenJeMinute"] = "0",
        ["Anmeldung:StempelPruefungSekunden"] = "0",
        ["Anmeldung:Einrichtungsdatei"] = Einrichtungsdatei,
        ["Anmeldung:Entwickler"] = "false",
        // Ereignisse stellen die Tests ausdrücklich zu (Ereigniszusteller.ZustellenAsync); der Hintergrunddienst hat einen eigenen Test.
        ["Ereignisse:Zusteller"] = "false",
        // Ebenso der Fristenwächter (Fristenwaechter.LaufAsync).
        ["Vorgang:Waechter"] = "false",
        // Die Paare der Dublettenprüfung rechnet das Öffnen der Liste.
        ["Material:Dublettenlauf"] = "false",
        // Der Chargenabgleich läuft nach jeder Buchung; den Nachholer hat ein eigener Test.
        ["Fertigung:Losabgleich"] = "false",
    };

    /// <summary>Weiterer Host auf denselben Schemas (z. B. „Neustart“); der Aufrufer gibt ihn frei.</summary>
    public WebApplicationFactory<Program> NeuerHost(Dictionary<string, string?>? zusatz = null)
    {
        var konfiguration = Konfiguration();
        foreach (var (k, v) in zusatz ?? [])
        {
            konfiguration[k] = v;
        }
        return new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, k) => k.AddInMemoryCollection(konfiguration));
            b.MitTestAnmeldung();
            b.ConfigureServices(Verbindungszaehler.Einbauen);
        });
    }

    public Task InitializeAsync()
    {
        if (!TestDatenbank.Verfuegbar)
        {
            return Task.CompletedTask;
        }

        _factory = NeuerHost();

        // Erster Client startet den Host: Migrationen und Demomandant laufen beim Start.
        // Auf eigenem Thread: der Hoststart blockiert, und zwanzig Fixtures zugleich nähmen dem Threadpool alle Threads – die
        // Verbindungen der Hosts liefen dann in die Zeitgrenze, obwohl die Datenbank frei ist.
        return Task.Factory.StartNew(() => _factory.CreateClient().Dispose(), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>Client als Administrator (Test-Schema, ohne echte Anmeldung); Mandant per <c>X-Mandant</c>, Standard 900.</summary>
    public HttpClient Client(string? mandant = null) => Factory.Als(Systemrollen.Administrator, mandant);

    /// <summary>Administrator mit dem gezielt vergebenen Importrecht: darf Artikelnummern vorgeben (Tests mit festen Nummern).</summary>
    public HttpClient Importeur(string? mandant = null)
    {
        var katalog = Factory.Services.GetRequiredService<Berechtigungskatalog>();
        var client = Factory.MitBerechtigungen([.. katalog.Alle.Select(b => b.Schluessel)]);
        client.DefaultRequestHeaders.Add(TestAnmeldung.MandantKopf, mandant ?? "900");
        return client;
    }

    /// <summary>Client ohne Test-Kopf: echte Anmeldung per Cookie; sendet den CSRF-Kopf wie die Oberfläche.</summary>
    public HttpClient Anonym()
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-TW-Anfrage", "1");
        return client;
    }

    /// <summary>Legt einen Mandanten im Stamm an, falls es ihn noch nicht gibt.</summary>
    public async Task MandantAnlegenAsync(string nummer, bool demo = false)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
        if (await kern.Mandanten.FindAsync(nummer) is null)
        {
            kern.Mandanten.Add(new MandantEintrag { Nummer = nummer, Name = $"Testmandant {nummer}", IstDemo = demo });
            await kern.SaveChangesAsync();
        }
    }

    /// <summary>Führt SQL aus; <c>{p}</c> wird durch das Schemapräfix ersetzt.</summary>
    public async Task AusfuehrenAsync(string sql)
    {
        await using var verbindung = new NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        await using var befehl = new NpgsqlCommand(sql.Replace("{p}", Praefix, StringComparison.Ordinal), verbindung);
        await befehl.ExecuteNonQueryAsync();
    }

    public async Task<long> ZaehleAsync(string sql)
    {
        await using var verbindung = new NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        await using var befehl = new NpgsqlCommand(sql.Replace("{p}", Praefix, StringComparison.Ordinal), verbindung);
        return Convert.ToInt64(await befehl.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task DisposeAsync()
    {
        if (_factory is null)
        {
            return;
        }
        await _factory.DisposeAsync();
        File.Delete(Einrichtungsdatei);

        await using var verbindung = new NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        var schemas = new List<string>();
        await using (var suche = new NpgsqlCommand("select nspname from pg_namespace where starts_with(nspname, @p)", verbindung))
        {
            suche.Parameters.AddWithValue("p", Praefix);
            await using var leser = await suche.ExecuteReaderAsync();
            while (await leser.ReadAsync())
            {
                schemas.Add(leser.GetString(0));
            }
        }
        foreach (var schema in schemas)
        {
            await using var loeschen = new NpgsqlCommand($"drop schema \"{schema}\" cascade", verbindung);
            await loeschen.ExecuteNonQueryAsync();
        }
    }
}
