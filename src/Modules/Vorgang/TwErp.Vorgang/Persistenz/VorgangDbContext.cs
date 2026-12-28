using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Aufgaben mit Verlauf und ihre Einstellungen im Schema <c>vorgang</c>, je Mandant gefiltert.</summary>
internal sealed class VorgangDbContext(DbContextOptions<VorgangDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, VorgangModule.Kennung)
{
    private const int RolleMaxLaenge = 100;

    public DbSet<AufgabeEintrag> Aufgaben => Set<AufgabeEintrag>();

    public DbSet<VerlaufEintrag> Verlauf => Set<VerlaufEintrag>();

    public DbSet<EinstellungEintrag> Einstellungen => Set<EinstellungEintrag>();

    public DbSet<WaechterlaufEintrag> Waechterlaeufe => Set<WaechterlaufEintrag>();

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AufgabeEintrag>(a =>
        {
            a.ToTable("aufgabe");
            a.HasKey(x => x.Id);
            // Idempotenz: auch zwei gleichzeitige Läufe legen denselben Anlass nur einmal an.
            a.HasIndex(x => new { x.MandantNummer, x.Typ, x.Objektschluessel, x.Anlass }).IsUnique();
            a.HasIndex(x => new { x.MandantNummer, x.Status, x.Frist });
            a.HasIndex(x => new { x.MandantNummer, x.EskaliertAb }).HasFilter("eskaliert_ab IS NOT NULL");
            a.Property(x => x.Typ).HasMaxLength(60).IsRequired();
            a.Property(x => x.Objektschluessel).HasMaxLength(Aufgabenregeln.SchluesselMaxLaenge).IsRequired();
            a.Property(x => x.Anlass).HasMaxLength(Aufgabenregeln.AnlassMaxLaenge).IsRequired();
            a.Property(x => x.Text).HasMaxLength(Aufgabenregeln.TextMaxLaenge).IsRequired();
            a.Property(x => x.Titel).HasMaxLength(Aufgabenregeln.TitelMaxLaenge);
            a.Property(x => x.Dringlich).HasComputedColumnSql("coalesce(bedarf::timestamp AT TIME ZONE 'UTC', frist)", stored: true);
            a.Property(x => x.Automatik).HasMaxLength(AutomatikDefinition.KennungMaxLaenge);
            a.Property(x => x.AngelegtVon).HasMaxLength(100).IsRequired();
            a.Property(x => x.Rolle).HasMaxLength(RolleMaxLaenge).IsRequired();
            a.Property(x => x.Zustaendig).HasMaxLength(200);
            a.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            a.Property(x => x.EskalationsRolle).HasMaxLength(RolleMaxLaenge);
            a.Property(x => x.ErledigtVon).HasMaxLength(100);
            a.Property(x => x.Version).IsConcurrencyToken();
            a.HatSuchspalte(x => x.Suche, "objektschluessel", "text", "zustaendig");
        });
        modelBuilder.Entity<VerlaufEintrag>(v =>
        {
            v.ToTable("verlauf");
            v.HasKey(x => x.Id);
            v.HasIndex(x => new { x.AufgabeId, x.Zeit });
            v.Property(x => x.Art).HasConversion<string>().HasMaxLength(16);
            v.Property(x => x.Wer).HasMaxLength(100).IsRequired();
            // Kommentar samt Vorspann („An …“, „Bis …“).
            v.Property(x => x.Text).HasMaxLength(Aufgabenregeln.KommentarMaxLaenge + 300);
            v.HasOne<AufgabeEintrag>().WithMany().HasForeignKey(x => x.AufgabeId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<EinstellungEintrag>(e =>
        {
            e.ToTable("einstellung");
            e.HasKey(x => x.MandantNummer);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasMany(x => x.Typen).WithOne().HasForeignKey(x => x.MandantNummer).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Eskalationen).WithOne().HasForeignKey(x => x.MandantNummer).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<TypEinstellungEintrag>(t =>
        {
            t.ToTable("typeinstellung");
            t.HasKey(x => new { x.MandantNummer, x.Typ });
            t.Property(x => x.Typ).HasMaxLength(60);
            t.Property(x => x.Rolle).HasMaxLength(RolleMaxLaenge).IsRequired();
        });
        modelBuilder.Entity<EskalationEintrag>(k =>
        {
            k.ToTable("eskalation");
            k.HasKey(x => new { x.MandantNummer, x.Rolle });
            k.Property(x => x.Rolle).HasMaxLength(RolleMaxLaenge);
            k.Property(x => x.NaechsteRolle).HasMaxLength(RolleMaxLaenge);
        });
        modelBuilder.Entity<WaechterlaufEintrag>(w =>
        {
            w.ToTable("waechterlauf");
            w.HasKey(x => x.MandantNummer);
            w.Property(x => x.Fehler).HasMaxLength(500);
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class VorgangDesignTimeFactory : IDesignTimeDbContextFactory<VorgangDbContext>
{
    public VorgangDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<VorgangDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
