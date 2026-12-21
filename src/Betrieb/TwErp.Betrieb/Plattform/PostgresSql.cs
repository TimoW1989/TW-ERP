namespace TwErp.Betrieb.Plattform;

/// <summary>
/// SQL, das <see cref="Postgres"/> über psql ausführt. Eigene Datei ohne Abhängigkeiten, damit die Datenbanktests
/// genau diesen Text gegen ein echtes PostgreSQL prüfen können (die Betriebstests simulieren psql nur).
/// </summary>
public static class PostgresSql
{
    /// <summary>Liefert „RD“ als Text: R = 1, wenn die Rolle existiert, D = 1, wenn die Datenbank existiert.</summary>
    public static string VorhandenAbfrage(string benutzer, string datenbank) =>
        $"select exists(select 1 from pg_roles where rolname = '{benutzer}')::int::text || exists(select 1 from pg_database where datname = '{datenbank}')::int::text;";
}
