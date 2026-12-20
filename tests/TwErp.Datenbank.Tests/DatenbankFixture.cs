using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using TwErp.Kernel.Tenancy;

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

    private static string? Lesen() =>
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

/// <summary>
/// Startet den Host gegen die lokale Datenbank, isoliert über ein Schemapräfix je Testlauf
/// (<c>t_xxxxxxxx_kern</c>, <c>t_xxxxxxxx_kalkulation</c>). Die Rolle twerp darf keine Datenbanken
/// anlegen (kein CREATEDB), daher Schemas statt einer eigenen Datenbank. Nach dem Lauf werden
/// alle Schemas mit dem Präfix gelöscht.
/// </summary>
public sealed class DatenbankFixture : IAsyncLifetime
{
    public string Praefix { get; } = $"t_{Guid.NewGuid():N}"[..10] + "_";

    public WebApplicationFactory<Program> Factory => _factory ?? throw new InvalidOperationException(TestDatenbank.Hinweis);

    private WebApplicationFactory<Program>? _factory;

    public Task InitializeAsync()
    {
        if (!TestDatenbank.Verfuegbar)
        {
            return Task.CompletedTask;
        }

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, konfiguration) => konfiguration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:TwErp"] = TestDatenbank.Verbindung,
                ["Datenbank:SchemaPraefix"] = Praefix,
                ["Datenbank:MigrationBeimStart"] = "true",
                ["Datenbank:DemoBeimStart"] = "true",
            })));

        // Erster Client startet den Host: Migrationen und Demomandant laufen beim Start.
        _factory.CreateClient().Dispose();
        return Task.CompletedTask;
    }

    public HttpClient Client(string? mandant = null)
    {
        var client = Factory.CreateClient();
        if (mandant is not null)
        {
            client.DefaultRequestHeaders.Add(MandantKontext.Header, mandant);
        }
        return client;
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
