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

    public DbSet<SchnittwertEintrag> Schnittwerte => Set<SchnittwertEintrag>();

    public DbSet<BausteinvorlageEintrag> Bausteinvorlagen => Set<BausteinvorlageEintrag>();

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
            a.Property(x => x.Detail).HasColumnType("jsonb");
        });

        modelBuilder.Entity<SchnittwertEintrag>(s =>
        {
            s.ToTable("schnittwert");
            s.HasKey(x => x.Id);
            s.HasIndex(x => new { x.MandantNummer, x.Werkstoffgruppe, x.Bearbeitung, x.Schneidstoff }).IsUnique();
            s.Property(x => x.Werkstoffgruppe).HasMaxLength(2).IsRequired();
            s.Property(x => x.Bearbeitung).HasMaxLength(30).IsRequired();
            s.Property(x => x.Schneidstoff).HasMaxLength(10).IsRequired();
            s.Property(x => x.VcMMin).HasPrecision(8, 2);
            s.Property(x => x.FMmU).HasPrecision(8, 4);
            s.Property(x => x.ApMm).HasPrecision(8, 3);
            s.Property(x => x.FzMm).HasPrecision(8, 4);
            s.Property(x => x.AeProzent).HasPrecision(5, 1);
            s.Property(x => x.Herkunft).HasMaxLength(20).IsRequired();
            s.Property(x => x.Hinweis).HasMaxLength(200);
            s.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<BausteinvorlageEintrag>(b =>
        {
            b.ToTable("bausteinvorlage");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.MandantNummer, x.Name }).IsUnique();
            b.Property(x => x.Name).HasMaxLength(BausteinvorlageEintrag.NameMaxLaenge).IsRequired();
            b.Property(x => x.Elemente).HasColumnType("jsonb").IsRequired();
            b.Property(x => x.Version).IsConcurrencyToken();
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
