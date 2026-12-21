using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Werkstoffe und Artikel mit Umrechnung im Schema <c>material</c>, je Mandant gefiltert.</summary>
internal sealed class MaterialDbContext(DbContextOptions<MaterialDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, MaterialModule.Kennung)
{
    public DbSet<WerkstoffEintrag> Werkstoffe => Set<WerkstoffEintrag>();

    public DbSet<ArtikelEintrag> Artikel => Set<ArtikelEintrag>();

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WerkstoffEintrag>(w =>
        {
            w.ToTable("werkstoff");
            w.HasKey(x => x.Id);
            w.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            w.Property(x => x.Nummer).HasMaxLength(Werkstoffregeln.NummerMaxLaenge).IsRequired();
            w.Property(x => x.Bezeichnung).HasMaxLength(Werkstoffregeln.BezeichnungMaxLaenge).IsRequired();
            w.Property(x => x.Kurzname).HasMaxLength(Werkstoffregeln.KurznameMaxLaenge);
            w.Property(x => x.Art).HasMaxLength(20).IsRequired();
            w.Property(x => x.DichteGcm3).HasPrecision(8, 4);
            w.Property(x => x.Zerspanungsgruppe).HasMaxLength(4);
            w.Property(x => x.Norm).HasMaxLength(Werkstoffregeln.NormMaxLaenge);
            w.Property(x => x.Werkstoffnummer).HasMaxLength(Werkstoffregeln.NummerMaxLaenge);
            w.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<ArtikelEintrag>(a =>
        {
            a.ToTable("artikel");
            a.HasKey(x => x.Id);
            a.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            a.Property(x => x.Nummer).HasMaxLength(Artikelregeln.NummerMaxLaenge).IsRequired();
            a.Property(x => x.Bezeichnung).HasMaxLength(Artikelregeln.BezeichnungMaxLaenge).IsRequired();
            a.Property(x => x.Art).HasMaxLength(20).IsRequired();
            a.Property(x => x.Form).HasMaxLength(20).IsRequired();
            a.Property(x => x.Mass1).HasPrecision(12, 3);
            a.Property(x => x.Mass2).HasPrecision(12, 3);
            a.Property(x => x.Mass3).HasPrecision(12, 3);
            a.Property(x => x.Laenge).HasPrecision(12, 3);
            a.Property(x => x.Breite).HasPrecision(12, 3);
            a.Property(x => x.DichteGcm3).HasPrecision(8, 4);
            a.Property(x => x.Farbe).HasMaxLength(Artikelregeln.TextMaxLaenge);
            a.Property(x => x.Sorte).HasMaxLength(Artikelregeln.TextMaxLaenge);
            a.Property(x => x.Zeichnungsnummer).HasMaxLength(Artikelregeln.TextMaxLaenge);
            a.Property(x => x.Zeichnungsindex).HasMaxLength(Indexregeln.IndexMaxLaenge);
            a.HasIndex(x => x.Zeichnungsnummer);
            a.HasMany(x => x.Indizes).WithOne().HasForeignKey(i => i.ArtikelId).OnDelete(DeleteBehavior.Cascade);
            a.Property(x => x.Rezyklat).HasMaxLength(20).IsRequired();
            a.Property(x => x.Basiseinheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge).IsRequired();
            a.Property(x => x.Lagereinheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge).IsRequired();
            a.Property(x => x.Einkaufseinheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge);
            a.Property(x => x.Verkaufseinheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge);
            a.Property(x => x.Version).IsConcurrencyToken();
            // Werkstoffe, die noch an Artikeln hängen, lassen sich nicht löschen (409).
            a.HasOne<WerkstoffEintrag>().WithMany().HasForeignKey(x => x.WerkstoffId).OnDelete(DeleteBehavior.Restrict);
            a.HasMany(x => x.Einheiten).WithOne().HasForeignKey(e => e.ArtikelId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ArtikelIndexEintrag>(i =>
        {
            i.ToTable("artikel_index");
            i.HasKey(x => x.Id);
            i.HasIndex(x => new { x.ArtikelId, x.Index }).IsUnique();
            // „Aktuell“ steht nur einmal je Artikel (artikel.zeichnungsindex) und wird beim Laden gesetzt.
            i.Ignore(x => x.Aktuell);
            i.Property(x => x.Index).HasMaxLength(Indexregeln.IndexMaxLaenge).IsRequired();
            i.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            i.Property(x => x.Aenderungsgrund).HasMaxLength(Indexregeln.GrundMaxLaenge).IsRequired();
            i.Property(x => x.Aenderungsnotiz).HasMaxLength(Indexregeln.NotizMaxLaenge);
            i.Property(x => x.Sperrgrund).HasMaxLength(Indexregeln.GrundMaxLaenge);
        });

        modelBuilder.Entity<ArtikelEinheitEintrag>(e =>
        {
            e.ToTable("artikel_einheit");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ArtikelId, x.Einheit }).IsUnique();
            e.Property(x => x.Einheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge).IsRequired();
            e.Property(x => x.Zaehler).HasPrecision(18, 9);
            e.Property(x => x.Nenner).HasPrecision(18, 9);
            e.Property(x => x.Herkunft).HasMaxLength(10).IsRequired();
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class MaterialDesignTimeFactory : IDesignTimeDbContextFactory<MaterialDbContext>
{
    public MaterialDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<MaterialDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
