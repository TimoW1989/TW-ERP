using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Preislisten im Schema <c>preise</c>, je Mandant gefiltert.</summary>
internal sealed class PreiseDbContext(DbContextOptions<PreiseDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, PreiseModule.Kennung)
{
    public DbSet<PreislisteEintrag> Preislisten => Set<PreislisteEintrag>();

    public DbSet<PreiszeileEintrag> Zeilen => Set<PreiszeileEintrag>();

    public DbSet<RegelEintrag> Regeln => Set<RegelEintrag>();

    public DbSet<EinstellungEintrag> Einstellungen => Set<EinstellungEintrag>();

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PreislisteEintrag>(l =>
        {
            l.ToTable("preisliste");
            l.HasKey(x => x.Id);
            l.HasIndex(x => new { x.MandantNummer, x.Nummer, x.Versionsnummer }).IsUnique();
            // Je Liste höchstens ein Entwurf: Zwei gleichzeitige „Neue Version“ ergeben nicht zwei.
            l.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique().HasFilter("status = 'Entwurf'").HasDatabaseName("ix_preisliste_entwurf");
            l.HasIndex(x => new { x.MandantNummer, x.Kunde });
            l.Ignore(x => x.Kennung);
            l.Property(x => x.Nummer).HasMaxLength(Listenregeln.NummerMaxLaenge).IsRequired();
            l.Property(x => x.Bezeichnung).HasMaxLength(Listenregeln.BezeichnungMaxLaenge).IsRequired();
            l.Property(x => x.Preisart).HasConversion<string>().HasMaxLength(20);
            l.Property(x => x.Kunde).HasMaxLength(Listenregeln.NummerMaxLaenge);
            l.Property(x => x.Kundenname).HasMaxLength(100);
            l.Property(x => x.Waehrung).HasMaxLength(3).IsRequired();
            l.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            l.Property(x => x.Bemerkung).HasMaxLength(Listenregeln.BemerkungMaxLaenge);
            l.Property(x => x.ErstelltVon).HasMaxLength(100).IsRequired();
            l.Property(x => x.GeaendertVon).HasMaxLength(100).IsRequired();
            l.Property(x => x.FreigegebenVon).HasMaxLength(100);
            l.Property(x => x.Rueckzugsgrund).HasMaxLength(Listenregeln.GrundMaxLaenge);
            l.Property(x => x.Version).IsConcurrencyToken();
            l.HatSuchspalte(x => x.Suche, "nummer", "bezeichnung", "kunde", "kundenname");
            l.HasMany(x => x.Zeilen).WithOne().HasForeignKey(z => z.ListeId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PreiszeileEintrag>(z =>
        {
            z.ToTable("preiszeile");
            z.HasKey(x => x.Id);
            // Schlüssel vergibt die Anwendung: Neue Zeilen an einer geladenen Liste sind sonst für EF geänderte.
            z.Property(x => x.Id).ValueGeneratedNever();
            z.HasIndex(x => new { x.ListeId, x.Artikel });
            z.HasIndex(x => new { x.ListeId, x.Werkstoff, x.Form });
            z.HasIndex(x => x.Artikel).HasFilter("artikel IS NOT NULL");
            z.Ignore(x => x.Kurztext);
            z.Ignore(x => x.Stufen);
            z.Property(x => x.Artikel).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            z.Property(x => x.ArtikelIndex).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            z.Property(x => x.Werkstoff).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            z.Property(x => x.Sorte).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            z.Property(x => x.Form).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            z.Property(x => x.Farbe).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            z.Property(x => x.Oberflaeche).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            z.Property(x => x.DickeVon).HasPrecision(12, 3);
            z.Property(x => x.DickeBis).HasPrecision(12, 3);
            z.Property(x => x.Basis).HasMaxLength(8).IsRequired();
            z.Property(x => x.Preismenge).HasPrecision(18, 6);
            z.Property(x => x.Mindestpreis).HasPrecision(18, 2);
            z.Property(x => x.Staffel).HasColumnType("jsonb").IsRequired();
            z.Property(x => x.Bemerkung).HasMaxLength(Listenregeln.ZeilenbemerkungMaxLaenge);
        });

        modelBuilder.Entity<RegelEintrag>(r =>
        {
            r.ToTable("regel");
            r.HasKey(x => x.Id);
            // Zwei gleich genaue Regeln mit gleichem Beginn ließen offen, welche gilt.
            r.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique();
            r.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            r.Property(x => x.Bezug).HasConversion<string>().HasMaxLength(20);
            r.Property(x => x.Wert).HasPrecision(18, 4);
            r.Property(x => x.Kunde).HasMaxLength(Listenregeln.NummerMaxLaenge);
            r.Property(x => x.Kundenname).HasMaxLength(100);
            r.Property(x => x.Werkstoff).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            r.Property(x => x.Sorte).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            r.Property(x => x.Form).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            r.Property(x => x.Farbe).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            r.Property(x => x.Oberflaeche).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            r.Property(x => x.DickeVon).HasPrecision(12, 3);
            r.Property(x => x.DickeBis).HasPrecision(12, 3);
            r.Property(x => x.Belegtext).HasMaxLength(Zuschlagsregeln.BelegtextMaxLaenge);
            r.Property(x => x.Bemerkung).HasMaxLength(Zuschlagsregeln.BemerkungMaxLaenge);
            r.Property(x => x.Schluessel).HasMaxLength(400).IsRequired();
            r.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<EinstellungEintrag>(e =>
        {
            e.ToTable("einstellung");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.MandantNummer).IsUnique();
            e.Property(x => x.AbgelaufenesKundenblatt).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Basisvorgabe).HasMaxLength(8).IsRequired();
            e.Property(x => x.Rundung).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Mindermenge).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Mindermengenpauschale).HasPrecision(18, 2);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class PreiseDesignTimeFactory : IDesignTimeDbContextFactory<PreiseDbContext>
{
    public PreiseDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<PreiseDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
