using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.Dms.Persistenz;

/// <summary>
/// Inhalt einer Datei, je Mandant und Prüfsumme genau einmal. Er liegt in Blöcken in der Datenbank: Sicherung, Update und Rückfall
/// erfassen ihn damit ohne eigenen Weg, und Verweis und Inhalt können nicht auseinanderlaufen (Begründung: docs/konzepte/dokumente.md).
/// </summary>
internal sealed class DateiEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>SHA-256 hexadezimal, klein.</summary>
    public string Sha256 { get; set; } = "";

    public long Groesse { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }
}

/// <summary>Block einer Datei. Trägt keinen Mandanten: gelesen wird nur über die Datei.</summary>
internal sealed class DateiblockEintrag
{
    public Guid DateiId { get; set; }

    public int Nummer { get; set; }

    public byte[] Daten { get; set; } = [];
}

/// <summary>Dokument an einem Objekt. Entfernen setzt nur das Kennzeichen; Versionen und Inhalte bleiben.</summary>
[Protokolliert("Dokument")]
internal sealed class DokumentEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [AuchBeimAnlegen]
    public string Modul { get; set; } = "";

    [AuchBeimAnlegen]
    public string Objektart { get; set; } = "";

    /// <summary>Fachlicher Schlüssel in der Schreibweise des Stamms.</summary>
    [AuchBeimAnlegen]
    public string Schluessel { get; set; } = "";

    [AuchBeimAnlegen]
    public Dokumentart Art { get; set; }

    /// <summary>Name der neuesten Version.</summary>
    [AuchBeimAnlegen]
    public string Dateiname { get; set; } = "";

    /// <summary>Name in Kleinschreibung; unter den nicht entfernten Dokumenten eines Objekts eindeutig.</summary>
    [NichtProtokolliert]
    public string Namensschluessel { get; set; } = "";

    public DateTimeOffset? EntferntAm { get; set; }

    public string? EntferntVon { get; set; }

    /// <summary>Begründung des Entfernens bzw. der letzten Änderung der Art.</summary>
    public string? Grund { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    /// <summary>Stand für die Konflikterkennung.</summary>
    public int Version { get; set; }

    public List<DokumentversionEintrag> Versionen { get; } = [];
}

[ProtokollTeil("Version", Bezeichner = nameof(Nummer))]
internal sealed class DokumentversionEintrag
{
    public Guid Id { get; set; }

    public Guid DokumentId { get; set; }

    [NichtProtokolliert]
    public int Nummer { get; set; }

    [NichtProtokolliert]
    public Guid DateiId { get; set; }

    [AuchBeimAnlegen]
    public string Dateiname { get; set; } = "";

    /// <summary>Aus dem Inhalt erkannt, nie aus der Anfrage.</summary>
    [NichtProtokolliert]
    public string Inhaltstyp { get; set; } = "";

    [NichtProtokolliert]
    public long Groesse { get; set; }

    [AuchBeimAnlegen]
    public string Sha256 { get; set; } = "";

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    /// <summary>Begründung, wenn die Version eine festgeschriebene Datei ersetzt hat.</summary>
    [AuchBeimAnlegen]
    public string? Grund { get; set; }
}

/// <summary>Dokumente, Versionen und Dateiinhalte im Schema <c>dms</c>, je Mandant gefiltert.</summary>
internal sealed class DmsDbContext(DbContextOptions<DmsDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, DmsModule.Kennung)
{
    public DbSet<DokumentEintrag> Dokumente => Set<DokumentEintrag>();

    public DbSet<DateiEintrag> Dateien => Set<DateiEintrag>();

    public DbSet<DateiblockEintrag> Bloecke => Set<DateiblockEintrag>();

    public DbSet<SchriftfeldvorlageEintrag> Schriftfeldvorlagen => Set<SchriftfeldvorlageEintrag>();

    public DbSet<SchriftfeldbestaetigungEintrag> Schriftfeldbestaetigungen => Set<SchriftfeldbestaetigungEintrag>();

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.MitSchriftfeldvorlagen();
        modelBuilder.Entity<DateiEintrag>(d =>
        {
            d.ToTable("datei");
            d.HasKey(x => x.Id);
            d.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
            d.HasIndex(x => new { x.MandantNummer, x.Sha256 }).IsUnique();
        });
        modelBuilder.Entity<DateiblockEintrag>(b =>
        {
            b.ToTable("dateiblock");
            b.HasKey(x => new { x.DateiId, x.Nummer });
            b.HasOne<DateiEintrag>().WithMany().HasForeignKey(x => x.DateiId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<DokumentEintrag>(d =>
        {
            d.ToTable("dokument");
            d.HasKey(x => x.Id);
            d.Property(x => x.Modul).HasMaxLength(40).IsRequired();
            d.Property(x => x.Objektart).HasMaxLength(40).IsRequired();
            d.Property(x => x.Schluessel).HasMaxLength(100).IsRequired();
            d.Property(x => x.Art).HasConversion<string>().HasMaxLength(12);
            d.Property(x => x.Dateiname).HasMaxLength(Dateiname.MaxLaenge).IsRequired();
            d.Property(x => x.Namensschluessel).HasMaxLength(2 * Dateiname.MaxLaenge).IsRequired();
            d.Property(x => x.EntferntVon).HasMaxLength(100);
            d.Property(x => x.Grund).HasMaxLength(Ablageregeln.GrundMaxLaenge);
            d.Property(x => x.Version).IsConcurrencyToken();
            d.HasIndex(x => new { x.MandantNummer, x.Modul, x.Objektart, x.Schluessel, x.Namensschluessel }).IsUnique().HasFilter("entfernt_am IS NULL").HasDatabaseName("ix_dokument_objekt_name");
            d.HasMany(x => x.Versionen).WithOne().HasForeignKey(v => v.DokumentId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<DokumentversionEintrag>(v =>
        {
            v.ToTable("dokumentversion");
            v.HasKey(x => x.Id);
            v.HasIndex(x => new { x.DokumentId, x.Nummer }).IsUnique();
            v.Property(x => x.Dateiname).HasMaxLength(Dateiname.MaxLaenge).IsRequired();
            v.Property(x => x.Inhaltstyp).HasMaxLength(100).IsRequired();
            v.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
            v.Property(x => x.ErstelltVon).HasMaxLength(100).IsRequired();
            v.Property(x => x.Grund).HasMaxLength(Ablageregeln.GrundMaxLaenge);
            // Eine Datei, auf die eine Version zeigt, lässt sich nicht löschen.
            v.HasOne<DateiEintrag>().WithMany().HasForeignKey(x => x.DateiId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class DmsDesignTimeFactory : IDesignTimeDbContextFactory<DmsDbContext>
{
    public DmsDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<DmsDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}

/// <summary>Der Demomandant startet ohne Dokumente; das Zurücksetzen räumt abgelegte samt Inhalten weg.</summary>
internal sealed class DmsDemodaten(DmsDbContext db) : IDemodaten
{
    public Task AnlegenAsync(string mandant, CancellationToken ct = default) => Task.CompletedTask;

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await db.Dokumente.IgnoreQueryFilters().Where(d => d.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Dateien.IgnoreQueryFilters().Where(d => d.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Schriftfeldvorlagen.IgnoreQueryFilters().Where(v => v.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Schriftfeldbestaetigungen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await transaktion.CommitAsync(ct);
    }
}
