using Npgsql;
using TwErp.Betrieb.Plattform;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Prüft die SQL-Texte des Betriebswerkzeugs gegen ein echtes PostgreSQL. Anlass: In v2026.12.2 scheiterte
/// „einrichten“ an <c>int || int</c>, weil die Betriebstests psql nur simulieren.
/// </summary>
public sealed class BetriebSqlDatenbankTests
{
    private static async Task<string> AbfragenAsync(string sql)
    {
        await using var verbindung = new NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        await using var befehl = new NpgsqlCommand(sql, verbindung);
        return (string)(await befehl.ExecuteScalarAsync())!;
    }

    [DatenbankFact]
    public async Task Vorhanden_Abfrage_meldet_fehlende_Rolle_und_Datenbank_als_00()
    {
        Assert.Equal("00", await AbfragenAsync(PostgresSql.VorhandenAbfrage("gibt_es_nicht_rolle", "gibt_es_nicht_db")));
    }

    [DatenbankFact]
    public async Task Vorhanden_Abfrage_erkennt_vorhandene_Rolle_und_Datenbank()
    {
        var aktuell = new NpgsqlConnectionStringBuilder(TestDatenbank.Verbindung);
        Assert.Equal("11", await AbfragenAsync(PostgresSql.VorhandenAbfrage(aktuell.Username!, aktuell.Database!)));
    }
}
