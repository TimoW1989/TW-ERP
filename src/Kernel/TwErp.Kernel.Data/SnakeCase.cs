using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace TwErp.Kernel.Data;

/// <summary>Tabellen, Spalten, Schlüssel und Indizes in snake_case (PostgreSQL-üblich, ohne Anführungszeichen lesbar).</summary>
public static class SnakeCase
{
    public static string Umwandeln(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var sb = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                var vorher = i > 0 ? name[i - 1] : '_';
                var nachher = i + 1 < name.Length ? name[i + 1] : '_';
                if (vorher != '_' && (char.IsLower(vorher) || char.IsDigit(vorher) || (char.IsUpper(vorher) && char.IsLower(nachher))))
                {
                    sb.Append('_');
                }
                sb.Append(char.ToLower(c, CultureInfo.InvariantCulture));
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    internal static void Anwenden(IMutableModel model)
    {
        var entitaeten = model.GetEntityTypes().ToList();

        foreach (var entitaet in entitaeten)
        {
            if (entitaet.IsMappedToJson())
            {
                foreach (var p in entitaet.GetProperties().Where(p => !p.IsKey() && !p.IsShadowProperty()))
                {
                    p.SetJsonPropertyName(Umwandeln(p.GetJsonPropertyName() ?? p.Name));
                }
                continue;
            }

            if (entitaet.GetTableName() is { } tabelle)
            {
                entitaet.SetTableName(Umwandeln(tabelle));
            }
            foreach (var p in entitaet.GetProperties())
            {
                p.SetColumnName(Umwandeln(p.GetColumnName()));
            }
        }

        // Schlüssel- und Indexnamen leiten sich aus Tabellen- und Spaltennamen ab, daher danach.
        foreach (var entitaet in entitaeten.Where(e => !e.IsMappedToJson()))
        {
            foreach (var key in entitaet.GetKeys())
            {
                if (key.GetName() is { } name)
                {
                    key.SetName(Umwandeln(name));
                }
            }
            foreach (var fk in entitaet.GetForeignKeys())
            {
                if (fk.GetConstraintName() is { } name)
                {
                    fk.SetConstraintName(Umwandeln(name));
                }
            }
            foreach (var index in entitaet.GetIndexes())
            {
                if (index.GetDatabaseName() is { } name)
                {
                    index.SetDatabaseName(Umwandeln(name));
                }
            }
        }
    }
}
