using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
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
    private readonly IServiceProvider? _dienste;

    protected ModulDbContext(DbContextOptions options, DatenbankOptionen datenbank, IMandantKontext mandant, string logischesSchema)
        : base(options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(datenbank);
        _mandant = mandant;
        // Scoped Anwendungsdienste (aktueller Benutzer, Protokollschalter); fehlen zur Entwurfszeit.
        _dienste = options.FindExtension<CoreOptionsExtension>()?.ApplicationServiceProvider;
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

    /// <summary>
    /// Mandant für den Abfragefilter: ohne Mandanten (Hintergrundarbeit ohne Systemkontext) scheitert jede Abfrage auf
    /// mandanteneigene Daten, statt still nichts zu liefern (Zielmodell „Hintergrund ohne Mandant“).
    /// </summary>
    public string MandantFuerFilter => _mandant.Nummer is { Length: > 0 } m
        ? m
        : throw new InvalidOperationException(
            "Abfrage auf mandanteneigene Daten ohne Mandant: Sitzung oder Systemkontext (Systemkontext.Beginnen) fehlt; für bewusst mandantenübergreifende Abfragen IgnoreQueryFilters verwenden.");

    /// <summary>Ausgangsbuch dieses Schemas (Outbox), geschrieben mit <see cref="Veroeffentlichen{T}"/>.</summary>
    public DbSet<Ausgangsereignis> Ausgang => Set<Ausgangsereignis>();

    /// <summary>Eingangsbuch dieses Schemas (Idempotenz der Ereignisbehandler).</summary>
    public DbSet<Eingangsereignis> Eingang => Set<Eingangsereignis>();

    /// <summary>
    /// Legt ein Ereignis ins Ausgangsbuch; es wird mit dem nächsten <c>SaveChangesAsync</c> in derselben Transaktion wie die
    /// fachliche Änderung gespeichert und danach vom Zusteller an die Abonnenten geliefert. Nur Ereignisse, die dieses
    /// Modul im Manifest unter <c>Veroeffentlicht</c> anmeldet; Mandant aus dem Kontext (nie leer).
    /// </summary>
    public Ausgangsereignis Veroeffentlichen<T>(T ereignis)
        where T : class, IEreignis
    {
        ArgumentNullException.ThrowIfNull(ereignis);
        var art = ModuleCatalog.Ereignisart(typeof(T));
        if (_dienste?.GetService<ModuleCatalog>() is { } katalog && katalog.Veroeffentlicher(typeof(T)) != LogischesSchema)
        {
            throw new InvalidOperationException($"Ereignis {art.Art} ist nicht im Manifest von '{LogischesSchema}' unter Veroeffentlicht angemeldet.");
        }
        var mandant = MandantFuerFilter;
        var zeit = (_dienste?.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        var zeile = new Ausgangsereignis
        {
            Id = Guid.CreateVersion7(),
            Art = art.Art,
            Version = art.Version,
            MandantNummer = mandant,
            Zeit = zeit,
            Ausloeser = _dienste?.GetService<IAktuellerBenutzer>()?.Name ?? Systemkontext.Benutzername,
            Daten = JsonSerializer.Serialize(ereignis, Ereignisjson.Optionen),
            NaechsterVersuch = zeit,
        };
        Ausgang.Add(zeile);
        return zeile;
    }

    /// <summary>Änderungsprotokoll dieses Schemas (Konzept Benutzerverwaltung 3.4), geschrieben in derselben Transaktion.</summary>
    public DbSet<Aenderung> Aenderungen => Set<Aenderung>();

    /// <summary>Dienst des Scopes, in dem dieser Kontext läuft; null zur Entwurfszeit und wenn ihn niemand anbietet.</summary>
    protected internal T? Dienst<T>()
        where T : class =>
        _dienste?.GetService<T>();

    protected abstract void KonfiguriereModell(ModelBuilder modelBuilder);

    /// <summary>Eigenschaften fremder Basisklassen (Identity), die nie protokolliert werden.</summary>
    protected internal virtual bool NichtProtokolliert(IProperty eigenschaft) => false;

    /// <summary>Eigenschaften fremder Basisklassen, die nur als „geändert“ erscheinen.</summary>
    protected internal virtual bool OhneWert(IProperty eigenschaft) => false;

    internal Aenderung NeueZeile(string objektart, string objektschluessel, string aktion, string? mandant, IReadOnlyList<AenderungFeld> felder)
    {
        var benutzer = _dienste?.GetService<IAktuellerBenutzer>();
        var zeit = _dienste?.GetService<TimeProvider>() ?? TimeProvider.System;
        return new Aenderung
        {
            Id = Guid.CreateVersion7(),
            Zeit = zeit.GetUtcNow(),
            MandantNummer = mandant ?? (MandantNummer.Length > 0 ? MandantNummer : null),
            BenutzerId = benutzer?.Id,
            BenutzerName = benutzer?.Name ?? "system",
            Objektart = objektart,
            Objektschluessel = objektschluessel.Length > 100 ? objektschluessel[..100] : objektschluessel,
            Aktion = aktion,
            Aenderungen = Aenderungsprotokoll.Serialisieren(felder),
        };
    }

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
        modelBuilder.Entity<Aenderung>(a =>
        {
            a.ToTable("aenderung");
            a.HasKey(x => x.Id);
            a.Property(x => x.MandantNummer).HasMaxLength(10);
            a.Property(x => x.BenutzerName).HasMaxLength(100).IsRequired();
            a.Property(x => x.Objektart).HasMaxLength(50).IsRequired();
            a.Property(x => x.Objektschluessel).HasMaxLength(100).IsRequired();
            a.Property(x => x.Aktion).HasMaxLength(20).IsRequired();
            a.Property(x => x.Aenderungen).HasColumnType("jsonb").IsRequired();
            a.HasIndex(x => new { x.MandantNummer, x.Objektart, x.Objektschluessel });
            a.HasIndex(x => x.Zeit);
        });
        modelBuilder.Entity<Ausgangsereignis>(a =>
        {
            a.ToTable("ausgang");
            a.HasKey(x => x.Id);
            a.Property(x => x.Art).HasMaxLength(100).IsRequired();
            a.Property(x => x.MandantNummer).HasMaxLength(10).IsRequired();
            a.Property(x => x.Ausloeser).HasMaxLength(100).IsRequired();
            a.Property(x => x.Daten).HasColumnType("jsonb").IsRequired();
            a.Property(x => x.Fehler).HasMaxLength(2000);
            a.HasIndex(x => x.NaechsterVersuch).HasFilter("zugestellt_am IS NULL AND NOT tot");
            a.HasIndex(x => x.ZugestelltAm);
        });
        modelBuilder.Entity<Eingangsereignis>(e =>
        {
            e.ToTable("eingang");
            e.HasKey(x => new { x.EreignisId, x.Behandler });
            e.Property(x => x.Behandler).HasMaxLength(200);
            e.Property(x => x.MandantNummer).HasMaxLength(10).IsRequired();
            e.HasIndex(x => x.Zeit);
        });

        foreach (var entitaet in modelBuilder.Model.GetEntityTypes().ToList())
        {
            if (!typeof(IMandantEigen).IsAssignableFrom(entitaet.ClrType) || entitaet.BaseType is not null)
            {
                continue;
            }

            var builder = modelBuilder.Entity(entitaet.ClrType);
            builder.Property(nameof(IMandantEigen.MandantNummer)).HasMaxLength(10).IsRequired();
            builder.HasIndex(nameof(IMandantEigen.MandantNummer));

            // e => e.MandantNummer == this.MandantFuerFilter; EF setzt zur Abfragezeit den aktuellen Kontext ein.
            var e = Expression.Parameter(entitaet.ClrType, "e");
            var filter = Expression.Lambda(
                Expression.Equal(
                    Expression.Property(e, nameof(IMandantEigen.MandantNummer)),
                    Expression.Property(Expression.Constant(this), nameof(MandantFuerFilter))),
                e);
            builder.HasQueryFilter(filter);
        }

        SnakeCase.Anwenden(modelBuilder.Model);
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        foreach (var eintrag in ChangeTracker.Entries<IMandantEigen>())
        {
            if (eintrag.State == EntityState.Added && string.IsNullOrEmpty(eintrag.Entity.MandantNummer))
            {
                eintrag.Entity.MandantNummer = MandantNummer;
            }
        }

        // Protokollzeilen kommen in denselben SaveChanges-Aufruf und damit in dieselbe Transaktion wie die Änderung.
        List<Aenderung> zeilen = [];
        if (_dienste?.GetService<Protokollschalter>() is not { Aus: true })
        {
            ChangeTracker.DetectChanges();
            zeilen = Aenderungsprotokoll.Erfassen(this);
            Aenderungen.AddRange(zeilen);
        }
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch
        {
            // Bei erneutem Versuch nicht doppelt protokollieren.
            foreach (var zeile in zeilen)
            {
                Entry(zeile).State = EntityState.Detached;
            }
            throw;
        }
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
