using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data;

/// <summary>Daten, die einem Mandanten gehören. Jede Abfrage wird automatisch danach gefiltert.</summary>
public interface IMandantEigen
{
    string MandantNummer { get; set; }
}

/// <summary>
/// Basis jedes Modul-DbContexts: eigenes Standardschema (Modulkennung), eigene
/// Migrationshistorie im Schema, snake_case-Namen und Mandantenfilter für alle
/// <see cref="IMandantEigen"/>-Entitäten.
/// </summary>
public abstract class ModulDbContext : DbContext
{
    public const string Historientabelle = "__ef_migrations_history";

    private readonly IMandantKontext _mandant;

    protected ModulDbContext(DbContextOptions options, DatenbankOptionen datenbank, IMandantKontext mandant, string logischesSchema)
        : base(options)
    {
        ArgumentNullException.ThrowIfNull(datenbank);
        _mandant = mandant;
        LogischesSchema = logischesSchema;
        SchemaPraefix = datenbank.SchemaPraefix;
        Schema = datenbank.Schema(logischesSchema);
    }

    /// <summary>Schema ohne Präfix, wie es in den Migrationen steht (Modulkennung).</summary>
    public string LogischesSchema { get; }

    /// <summary>Präfix vor dem Schema; leer außer in Tests.</summary>
    public string SchemaPraefix { get; }

    /// <summary>Physischer Schemaname.</summary>
    public string Schema { get; }

    /// <summary>Mandant der aktuellen Anfrage; der Mandantenfilter liest ihn bei jeder Abfrage neu.</summary>
    public string MandantNummer => _mandant.Nummer;

    protected abstract void KonfiguriereModell(ModelBuilder modelBuilder);

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        optionsBuilder.UseNpgsql(n => n.MigrationsHistoryTable(Historientabelle, Schema));
        optionsBuilder.ReplaceService<IModelCacheKeyFactory, SchemaModelCacheKeyFactory>();
        optionsBuilder.ReplaceService<IMigrationsSqlGenerator, SchemaPraefixMigrationsSqlGenerator>();
        optionsBuilder.ConfigureWarnings(w =>
        {
            // Kindtabellen erreicht man nur über den gefilterten Kopf.
            w.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning);
            if (SchemaPraefix.Length > 0)
            {
                // Mit Präfix weicht das Laufzeitmodell nur im Schemanamen vom Snapshot ab.
                w.Ignore(RelationalEventId.PendingModelChangesWarning);
            }
        });
    }

    protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        KonfiguriereModell(modelBuilder);

        foreach (var entitaet in modelBuilder.Model.GetEntityTypes().ToList())
        {
            if (!typeof(IMandantEigen).IsAssignableFrom(entitaet.ClrType) || entitaet.BaseType is not null)
            {
                continue;
            }

            var builder = modelBuilder.Entity(entitaet.ClrType);
            builder.Property(nameof(IMandantEigen.MandantNummer)).HasMaxLength(10).IsRequired();
            builder.HasIndex(nameof(IMandantEigen.MandantNummer));

            // e => e.MandantNummer == this.MandantNummer; EF setzt zur Abfragezeit den aktuellen Kontext ein.
            var e = Expression.Parameter(entitaet.ClrType, "e");
            var filter = Expression.Lambda(
                Expression.Equal(
                    Expression.Property(e, nameof(IMandantEigen.MandantNummer)),
                    Expression.Property(Expression.Constant(this), nameof(MandantNummer))),
                e);
            builder.HasQueryFilter(filter);
        }

        SnakeCase.Anwenden(modelBuilder.Model);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        foreach (var eintrag in ChangeTracker.Entries<IMandantEigen>())
        {
            if (eintrag.State == EntityState.Added && string.IsNullOrEmpty(eintrag.Entity.MandantNummer))
            {
                eintrag.Entity.MandantNummer = MandantNummer;
            }
        }
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Synchrones Speichern ist gesperrt; Ausnahme nur für Fremdcode, der es braucht (Data-Protection-Schlüssel im
    /// Benutzer-Schema). Mandanteneigene Einträge dürfen dabei nicht im Spiel sein.
    /// </summary>
    protected virtual bool SynchronErlaubt() => false;

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SynchronErlaubt() && !ChangeTracker.Entries<IMandantEigen>().Any()
            ? base.SaveChanges(acceptAllChangesOnSuccess)
            : throw new NotSupportedException("Bitte SaveChangesAsync verwenden.");
}

/// <summary>Das Modell hängt vom physischen Schema ab; je Schema ein eigenes Modell im Cache.</summary>
internal sealed class SchemaModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) =>
        (context.GetType(), (context as ModulDbContext)?.Schema, designTime);
}
