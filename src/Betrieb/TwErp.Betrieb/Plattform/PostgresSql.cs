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

    /// <summary>
    /// Entfernt alle Schemas, die der angemeldeten Rolle gehören. Nötig vor dem Zurückspielen: <c>pg_restore --clean</c> löscht nur,
    /// was in der Sicherung steht, und scheitert an Tabellen, die eine neuere Version hinzugefügt hat.
    /// </summary>
    public const string EigeneSchemasEntfernen = """
        SET client_min_messages = warning;
        DO $twerp$
        DECLARE s text;
        BEGIN
          FOR s IN SELECT nspname FROM pg_namespace WHERE nspowner = (SELECT oid FROM pg_roles WHERE rolname = current_user) LOOP
            EXECUTE format('DROP SCHEMA %I CASCADE', s);
          END LOOP;
        END $twerp$;
        """;
}
