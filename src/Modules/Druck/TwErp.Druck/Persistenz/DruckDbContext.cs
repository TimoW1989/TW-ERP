using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Druck.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.Druck.Persistenz;

/// <summary>Briefkopf, Logo und Textbausteine im Schema <c>druck</c>, je Mandant gefiltert.</summary>
internal sealed class DruckDbContext(DbContextOptions<DruckDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, DruckModule.Kennung)
{
    public const string IndexVorgabe = "ix_textbaustein_vorgabe";

    public DbSet<BriefkopfEintrag> Briefkoepfe => Set<BriefkopfEintrag>();

    public DbSet<LogoEintrag> Logos => Set<LogoEintrag>();

    public DbSet<TextbausteinEintrag> Textbausteine => Set<TextbausteinEintrag>();

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BriefkopfEintrag>(b =>
        {
            b.ToTable("briefkopf");
            b.HasKey(x => x.Id);
            b.HasIndex(x => x.MandantNummer).IsUnique();
            b.Property(x => x.Firma).HasMaxLength(Briefkopfregeln.FirmaMaxLaenge).IsRequired();
            b.Property(x => x.Absenderzeile).HasMaxLength(Briefkopfregeln.AbsenderMaxLaenge);
            b.Property(x => x.Kopfzeilen).HasMaxLength(Briefkopfregeln.KopfMaxLaenge);
            foreach (var spalte in new[] { nameof(BriefkopfEintrag.Fuss1), nameof(BriefkopfEintrag.Fuss2), nameof(BriefkopfEintrag.Fuss3), nameof(BriefkopfEintrag.Fuss4), nameof(BriefkopfEintrag.FussEn1), nameof(BriefkopfEintrag.FussEn2), nameof(BriefkopfEintrag.FussEn3), nameof(BriefkopfEintrag.FussEn4) })
            {
                b.Property(spalte).HasMaxLength(Briefkopfregeln.FussMaxLaenge);
            }
            b.Ignore(x => x.Fuss);
            b.Ignore(x => x.FussEn);
            b.Property(x => x.Version).IsConcurrencyToken();
        });
        modelBuilder.Entity<LogoEintrag>(l =>
        {
            l.ToTable("logo");
            l.HasKey(x => x.Id);
            l.HasIndex(x => x.MandantNummer).IsUnique();
            l.Property(x => x.Dateiname).HasMaxLength(Textregeln.BezeichnungMaxLaenge).IsRequired();
            l.Property(x => x.Pruefsumme).HasMaxLength(64).IsRequired();
            l.Property(x => x.Version).IsConcurrencyToken();
        });
        modelBuilder.Entity<TextbausteinEintrag>(t =>
        {
            t.ToTable("textbaustein");
            t.HasKey(x => x.Id);
            t.HasIndex(x => new { x.MandantNummer, x.Kennung, x.Sprache }).IsUnique();
            t.HasIndex(x => new { x.MandantNummer, x.Belegart, x.Platz, x.Sprache, x.Partner }).IsUnique().AreNullsDistinct(false).HasFilter("vorgabe").HasDatabaseName(IndexVorgabe);
            t.Property(x => x.Kennung).HasMaxLength(Textregeln.KennungMaxLaenge).IsRequired();
            t.Property(x => x.Belegart).HasConversion<string>().HasMaxLength(30);
            t.Property(x => x.Platz).HasConversion<string>().HasMaxLength(10);
            t.Property(x => x.Sprache).HasConversion<string>().HasMaxLength(2);
            t.Property(x => x.Bezeichnung).HasMaxLength(Textregeln.BezeichnungMaxLaenge).IsRequired();
            t.Property(x => x.Text).HasMaxLength(Textregeln.TextMaxLaenge).IsRequired();
            t.Property(x => x.Partner).HasMaxLength(Partnerangabe.NummerMaxLaenge);
            t.Property(x => x.Version).IsConcurrencyToken();
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class DruckDesignTimeFactory : IDesignTimeDbContextFactory<DruckDbContext>
{
    public DruckDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<DruckDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
