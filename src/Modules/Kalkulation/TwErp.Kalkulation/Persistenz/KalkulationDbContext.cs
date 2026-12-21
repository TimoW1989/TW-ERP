using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Gespeicherte Kalkulationen im Schema <c>kalkulation</c>, je Mandant gefiltert.</summary>
internal sealed class KalkulationDbContext(DbContextOptions<KalkulationDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, KalkulationModule.Kennung)
{
    public DbSet<KalkulationEintrag> Kalkulationen => Set<KalkulationEintrag>();

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<KalkulationEintrag>(k =>
        {
            k.ToTable("kalkulation");
            k.HasKey(x => x.Id);
            k.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            k.Property(x => x.Bezeichnung).HasMaxLength(KalkulationEintrag.BezeichnungMaxLaenge).IsRequired();
            k.Property(x => x.SondereinzelkostenFertigungJeLos).HasPrecision(14, 4);
            k.Property(x => x.Version).IsConcurrencyToken();
            k.OwnsOne(x => x.Material, m => m.ToJson("material"));
            k.OwnsOne(x => x.Zuschlaege, z => z.ToJson("zuschlaege"));
            k.HasMany(x => x.Arbeitsgaenge).WithOne().HasForeignKey(a => a.KalkulationId).OnDelete(DeleteBehavior.Cascade);
            k.HasMany(x => x.Fremdleistungen).WithOne().HasForeignKey(f => f.KalkulationId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ArbeitsgangEintrag>(a =>
        {
            a.ToTable("arbeitsgang");
            a.HasKey(x => x.Id);
            a.HasIndex(x => new { x.KalkulationId, x.Position }).IsUnique();
            a.Property(x => x.Nummer).HasMaxLength(20).IsRequired();
            a.Property(x => x.Bezeichnung).HasMaxLength(200).IsRequired();
            a.Property(x => x.RuestzeitMin).HasPrecision(14, 4);
            a.Property(x => x.StueckzeitMin).HasPrecision(14, 4);
            a.Property(x => x.StundensatzEuro).HasPrecision(14, 4);
            a.Property(x => x.Arbeitsplatz).HasMaxLength(Arbeitsplatzzuordnung.NummerMaxLaenge);
        });

        modelBuilder.Entity<FremdleistungEintrag>(f =>
        {
            f.ToTable("fremdleistung");
            f.HasKey(x => x.Id);
            f.HasIndex(x => new { x.KalkulationId, x.Position }).IsUnique();
            f.Property(x => x.Bezeichnung).HasMaxLength(200).IsRequired();
            f.Property(x => x.PreisJeStueck).HasPrecision(14, 4);
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class KalkulationDesignTimeFactory : IDesignTimeDbContextFactory<KalkulationDbContext>
{
    public KalkulationDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<KalkulationDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
