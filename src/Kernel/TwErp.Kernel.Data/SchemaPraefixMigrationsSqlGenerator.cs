// EF1001: INpgsqlSingletonOptions ist "internal"-API von Npgsql; nur der Konstruktor des
// Basisgenerators braucht sie. Bei Npgsql-Updates prüfen (Integrationstests decken das ab).
#pragma warning disable EF1001
using System.Collections;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Migrations;

using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal;

namespace TwErp.Kernel.Data;

/// <summary>
/// Migrationen enthalten das logische Schema (z. B. "kalkulation"). Ist ein Schemapräfix gesetzt
/// (Integrationstests in einer gemeinsamen Datenbank), schreibt dieser Generator die Operationen
/// vor der SQL-Erzeugung auf das physische Schema um. Ohne Präfix ändert er nichts.
/// </summary>
internal sealed class SchemaPraefixMigrationsSqlGenerator(
    MigrationsSqlGeneratorDependencies dependencies,
    INpgsqlSingletonOptions npgsqlOptions)
    : NpgsqlMigrationsSqlGenerator(dependencies, npgsqlOptions)
{
    private static readonly string[] Schemaeigenschaften = ["Schema", "PrincipalSchema", "NewSchema"];

    public override IReadOnlyList<MigrationCommand> Generate(
        IReadOnlyList<MigrationOperation> operations,
        IModel? model = null,
        MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default)
    {
        if (Dependencies.CurrentContext.Context is ModulDbContext { SchemaPraefix.Length: > 0 } kontext)
        {
            foreach (var operation in operations)
            {
                Umschreiben(operation, kontext.LogischesSchema, kontext.Schema);
            }
        }
        return base.Generate(operations, model, options);
    }

    private static void Umschreiben(object operation, string logisch, string physisch)
    {
        switch (operation)
        {
            case EnsureSchemaOperation ensure when ensure.Name == logisch:
                ensure.Name = physisch;
                break;
            case DropSchemaOperation drop when drop.Name == logisch:
                drop.Name = physisch;
                break;
            // Eigenes SQL in Migrationen schreibt das Schema immer in Anführungszeichen: "kalkulation".tabelle
            case SqlOperation sql:
                sql.Sql = sql.Sql.Replace($"\"{logisch}\".", $"\"{physisch}\".", StringComparison.Ordinal);
                break;
        }

        foreach (var eigenschaft in operation.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (eigenschaft.GetIndexParameters().Length > 0)
            {
                continue;
            }

            if (eigenschaft.PropertyType == typeof(string) && eigenschaft.CanWrite && Schemaeigenschaften.Contains(eigenschaft.Name))
            {
                if ((string?)eigenschaft.GetValue(operation) == logisch)
                {
                    eigenschaft.SetValue(operation, physisch);
                }
            }
            else if (typeof(MigrationOperation).IsAssignableFrom(eigenschaft.PropertyType))
            {
                if (eigenschaft.GetValue(operation) is { } kind)
                {
                    Umschreiben(kind, logisch, physisch);
                }
            }
            else if (eigenschaft.PropertyType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(eigenschaft.PropertyType)
                     && eigenschaft.GetValue(operation) is IEnumerable kinder)
            {
                foreach (var kind in kinder.OfType<MigrationOperation>())
                {
                    Umschreiben(kind, logisch, physisch);
                }
            }
        }
    }
}
