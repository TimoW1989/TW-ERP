using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.Fertigungsplanung.Persistenz;

/// <summary>Arbeitsplätze, Gruppen, Schichtmodelle und Betriebskalender im Schema <c>fertigungsplanung</c>, je Mandant gefiltert.</summary>
internal sealed class FertigungsplanungDbContext(DbContextOptions<FertigungsplanungDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, FertigungsplanungModule.Kennung)
{
    public DbSet<ArbeitsplatzgruppeEintrag> Gruppen => Set<ArbeitsplatzgruppeEintrag>();

    public DbSet<SchichtmodellEintrag> Schichtmodelle => Set<SchichtmodellEintrag>();

    public DbSet<ArbeitsplatzEintrag> Arbeitsplaetze => Set<ArbeitsplatzEintrag>();

    public DbSet<KalendertagEintrag> Kalendertage => Set<KalendertagEintrag>();

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ArbeitsplatzgruppeEintrag>(g =>
        {
            g.ToTable("arbeitsplatzgruppe");
            g.HasKey(x => x.Id);
            g.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            g.Property(x => x.Nummer).HasMaxLength(Domain.ArbeitsplatzRegeln.NummerMaxLaenge).IsRequired();
            g.Property(x => x.Bezeichnung).HasMaxLength(Domain.ArbeitsplatzRegeln.BezeichnungMaxLaenge).IsRequired();
            g.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<SchichtmodellEintrag>(s =>
        {
            s.ToTable("schichtmodell");
            s.HasKey(x => x.Id);
            s.HasIndex(x => new { x.MandantNummer, x.Name }).IsUnique();
            s.Property(x => x.Name).HasMaxLength(Domain.Schichtmodell.NameMaxLaenge).IsRequired();
            s.Property(x => x.Version).IsConcurrencyToken();
            s.OwnsMany(x => x.Schichten, d =>
            {
                d.ToJson("schichten");
                d.Property(x => x.Beginn).HasMaxLength(5);
                d.Property(x => x.Ende).HasMaxLength(5);
            });
        });

        modelBuilder.Entity<ArbeitsplatzEintrag>(a =>
        {
            a.ToTable("arbeitsplatz");
            a.HasKey(x => x.Id);
            a.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            a.Property(x => x.Nummer).HasMaxLength(Domain.ArbeitsplatzRegeln.NummerMaxLaenge).IsRequired();
            a.Property(x => x.Bezeichnung).HasMaxLength(Domain.ArbeitsplatzRegeln.BezeichnungMaxLaenge).IsRequired();
            a.Property(x => x.Kostenstelle).HasMaxLength(Domain.ArbeitsplatzRegeln.KostenstelleMaxLaenge).IsRequired();
            a.Property(x => x.MaschinenstundensatzEuro).HasPrecision(8, 2);
            a.Property(x => x.LohnstundensatzEuro).HasPrecision(8, 2);
            a.Property(x => x.NutzungsgradProzent).HasPrecision(4, 1);
            a.Property(x => x.AntriebsleistungKw).HasPrecision(6, 1);
            a.Property(x => x.WerkzeugwechselS).HasPrecision(5, 1);
            a.Property(x => x.VerteilzeitProzent).HasPrecision(4, 1);
            a.Property(x => x.GrundruestzeitMin).HasPrecision(6, 1);
            a.Property(x => x.RuestzeitJeWerkzeugMin).HasPrecision(5, 1);
            a.Property(x => x.WerkstueckwechselS).HasPrecision(6, 1);
            a.Property(x => x.NebenzeitJeSchnittS).HasPrecision(4, 1);
            a.Property(x => x.Kalibrierfaktor).HasPrecision(4, 2);
            a.Property(x => x.Version).IsConcurrencyToken();
            // Gruppen und Schichtmodelle, die noch verwendet werden, lassen sich nicht löschen.
            a.HasOne<ArbeitsplatzgruppeEintrag>().WithMany().HasForeignKey(x => x.GruppeId).OnDelete(DeleteBehavior.Restrict);
            a.HasOne<SchichtmodellEintrag>().WithMany().HasForeignKey(x => x.SchichtmodellId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<KalendertagEintrag>(k =>
        {
            k.ToTable("kalendertag");
            k.HasKey(x => x.Id);
            k.HasIndex(x => new { x.MandantNummer, x.Datum }).IsUnique();
            k.Property(x => x.Bezeichnung).HasMaxLength(100).IsRequired();
            k.Property(x => x.Art).HasMaxLength(20).IsRequired();
            k.Property(x => x.Version).IsConcurrencyToken();
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class FertigungsplanungDesignTimeFactory : IDesignTimeDbContextFactory<FertigungsplanungDbContext>
{
    public FertigungsplanungDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<FertigungsplanungDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
