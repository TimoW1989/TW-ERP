using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Prüfmittel im Schema <c>pruefmittel</c>, je Mandant gefiltert.</summary>
internal sealed class PruefmittelDbContext(DbContextOptions<PruefmittelDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, PruefmittelModule.Kennung)
{
    public DbSet<PruefmittelEintrag> Pruefmittel => Set<PruefmittelEintrag>();

    public DbSet<KalibriervorgangEintrag> Vorgaenge => Set<KalibriervorgangEintrag>();

    public DbSet<MeldungEintrag> Meldungen => Set<MeldungEintrag>();

    public DbSet<PruefmitteltypEintrag> Typen => Set<PruefmitteltypEintrag>();

    public DbSet<EinstellungEintrag> Einstellungen => Set<EinstellungEintrag>();

    public IPartnerverzeichnis? Partnerverzeichnis => Dienst<IPartnerverzeichnis>();

    /// <summary>Sperrt das Prüfmittel bis zum Ende der Transaktion und lädt es danach: Meldung und Abschluss laufen nacheinander.</summary>
    public async Task<PruefmittelEintrag?> SperrenAsync(string nummer, CancellationToken ct)
    {
        // Der Schemaname ist geprüft (Präfix und Kennung nur a-z, 0-9, _), alle Werte sind Parameter.
        var sql = "SELECT 1 FROM \"" + Schema + "\".pruefmittel WHERE nummer = {0} AND mandant_nummer = {1} FOR UPDATE";
        await Database.ExecuteSqlRawAsync(sql, [nummer, MandantFuerFilter], ct);
        ChangeTracker.Clear();
        return await Pruefmittel.FirstOrDefaultAsync(p => p.Nummer == nummer, ct);
    }

    /// <summary>Geänderte Prüfmittel melden, damit ihre Aufgaben gleich folgen; gerechnet wird im Hintergrund.</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var geaendert = ChangeTracker.Entries<PruefmittelEintrag>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).Select(e => (e.Entity.MandantNummer, e.Entity.Nummer)).ToList();
        // Ein anderer Vorlauf kann jede Aufgabe betreffen.
        var vorlauf = ChangeTracker.Entries<EinstellungEintrag>().Any(e => e.State is EntityState.Added or EntityState.Modified);
        var zeilen = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (Dienst<IAufgabenanstoss>() is { } aufgaben)
        {
            foreach (var g in geaendert.GroupBy(a => a.MandantNummer.Length > 0 ? a.MandantNummer : MandantNummer))
            {
                foreach (var d in Pruefmittelaufgaben.Definitionen)
                {
                    aufgaben.Anstossen(g.Key, d.Kennung, [.. g.Select(a => a.Nummer)]);
                }
            }
            if (vorlauf)
            {
                aufgaben.Anstossen(MandantNummer, Fristaufgabe.Definition.Kennung, null);
            }
        }
        return zeilen;
    }

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PruefmittelEintrag>(p =>
        {
            p.ToTable("pruefmittel");
            p.HasKey(x => x.Id);
            p.Property(x => x.Id).ValueGeneratedNever();
            p.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            // Fälligkeitsliste und Aufgaben; Ausgemustertes sammelt sich an und bleibt draußen.
            p.HasIndex(x => new { x.MandantNummer, x.FaelligAm }).HasFilter("status <> 'Ausgemustert'").HasDatabaseName("ix_pruefmittel_faellig");
            p.HasIndex(x => new { x.MandantNummer, x.Status }).HasDatabaseName("ix_pruefmittel_status");
            p.HasIndex(x => new { x.MandantNummer, x.Arbeitsplatz }).HasFilter("arbeitsplatz IS NOT NULL").HasDatabaseName("ix_pruefmittel_arbeitsplatz");
            p.HasIndex(x => new { x.MandantNummer, x.Partner }).HasFilter("partner IS NOT NULL").HasDatabaseName("ix_pruefmittel_partner");
            p.Ignore(x => x.Stand);
            p.Ignore(x => x.GeltendesSeit);
            p.Ignore(x => x.GeltendBis);
            p.Ignore(x => x.Fehlergrenze);
            p.Property(x => x.Nummer).HasMaxLength(Pruefmittelregeln.NummerMaxLaenge).IsRequired();
            p.Property(x => x.Bezeichnung).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge).IsRequired();
            p.Property(x => x.Typ).HasMaxLength(Pruefmittelregeln.TypMaxLaenge);
            p.Property(x => x.Klasse).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Sperrtext).HasMaxLength(Pruefmittelregeln.BemerkungMaxLaenge);
            p.Property(x => x.Hersteller).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            p.Property(x => x.Modell).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            p.Property(x => x.Seriennummer).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            p.Property(x => x.MessbereichVon).HasPrecision(18, 6);
            p.Property(x => x.MessbereichBis).HasPrecision(18, 6);
            p.Property(x => x.Einheit).HasMaxLength(10);
            p.Property(x => x.Aufloesung).HasPrecision(18, 6);
            p.Property(x => x.FehlergrenzeFest).HasPrecision(18, 6);
            p.Property(x => x.FehlergrenzeJeLaenge).HasPrecision(18, 9);
            p.Property(x => x.Einschraenkung).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            p.Property(x => x.Arbeitsplatz).HasMaxLength(20);
            p.Property(x => x.Standort).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            p.Property(x => x.Eigentum).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Kunde).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            p.Property(x => x.Partner).HasMaxLength(Partnerangabe.NummerMaxLaenge);
            p.Property(x => x.Mitarbeiter).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            p.Property(x => x.Fremdkennzeichnung).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            p.Property(x => x.AnschaffungswertEuro).HasPrecision(10, 2);
            p.Property(x => x.Bemerkung).HasMaxLength(Pruefmittelregeln.BemerkungMaxLaenge);
            p.Property(x => x.Weg).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Labor).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            p.Property(x => x.UebersteuertGrund).HasMaxLength(Pruefmittelregeln.GrundMaxLaenge);
            p.Property(x => x.UebersteuertVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge);
            p.Property(x => x.ErstelltVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge).IsRequired();
            p.Property(x => x.Version).IsConcurrencyToken();
            p.HatSuchspalte(x => x.Suche, "nummer", "bezeichnung", "seriennummer", "hersteller", "modell", "arbeitsplatz", "standort");
        });

        modelBuilder.Entity<KalibriervorgangEintrag>(v =>
        {
            v.ToTable("kalibriervorgang");
            v.HasKey(x => x.Id);
            v.Property(x => x.Id).ValueGeneratedNever();
            v.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            v.HasIndex(x => x.PruefmittelId);
            v.HasIndex(x => x.MandantNummer).HasFilter("status = 'Erfasst'").HasDatabaseName("ix_kalibriervorgang_erfasst");
            v.HasOne<PruefmittelEintrag>().WithMany().HasForeignKey(x => x.PruefmittelId).OnDelete(DeleteBehavior.Cascade);
            v.Property(x => x.Nummer).HasMaxLength(Pruefmittelregeln.NummerMaxLaenge).IsRequired();
            v.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            v.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            v.Property(x => x.Weg).HasConversion<string>().HasMaxLength(20);
            v.Property(x => x.Pruefer).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            v.Property(x => x.Zeugnisnummer).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            v.Property(x => x.Vorgefunden).HasConversion<string>().HasMaxLength(20);
            v.Property(x => x.Hinterlassen).HasConversion<string>().HasMaxLength(20);
            v.Property(x => x.GroessteAbweichung).HasPrecision(18, 6);
            v.Property(x => x.Einheit).HasMaxLength(10);
            v.Property(x => x.Fehlergrenze).HasPrecision(18, 6);
            v.Property(x => x.Rueckwirkung).HasMaxLength(Pruefmittelregeln.BemerkungMaxLaenge);
            v.Property(x => x.KostenEuro).HasPrecision(10, 2);
            v.Property(x => x.Bemerkung).HasMaxLength(Pruefmittelregeln.BemerkungMaxLaenge);
            v.Property(x => x.ErfasstVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge).IsRequired();
            v.Property(x => x.AbgeschlossenVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge);
            v.Property(x => x.Stornogrund).HasMaxLength(Pruefmittelregeln.GrundMaxLaenge);
            v.Property(x => x.StorniertVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge);
            v.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<MeldungEintrag>(m =>
        {
            m.ToTable("meldung");
            m.HasKey(x => x.Id);
            m.Property(x => x.Id).ValueGeneratedNever();
            m.HasIndex(x => x.PruefmittelId);
            m.HasIndex(x => new { x.PruefmittelId, x.Bezug }).IsUnique().HasFilter("bezug IS NOT NULL");
            m.HasOne<PruefmittelEintrag>().WithMany().HasForeignKey(x => x.PruefmittelId).OnDelete(DeleteBehavior.Cascade);
            m.Property(x => x.Grund).HasConversion<string>().HasMaxLength(20);
            m.Property(x => x.Text).HasMaxLength(Pruefmittelregeln.GrundMaxLaenge);
            m.Property(x => x.Bezug).HasMaxLength(200);
            m.Property(x => x.Von).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge).IsRequired();
            m.Property(x => x.ErledigtDurch).HasMaxLength(Pruefmittelregeln.NummerMaxLaenge);
        });

        modelBuilder.Entity<PruefmitteltypEintrag>(t =>
        {
            t.ToTable("pruefmitteltyp");
            t.HasKey(x => x.Id);
            t.Property(x => x.Id).ValueGeneratedNever();
            t.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique();
            t.Ignore(x => x.Typ);
            t.Property(x => x.Schluessel).HasMaxLength(Pruefmittelregeln.TypMaxLaenge).IsRequired();
            t.Property(x => x.Bezeichnung).HasMaxLength(Pruefmittelregeln.TextMaxLaenge).IsRequired();
            t.Property(x => x.Messgroesse).HasMaxLength(Pruefmittelregeln.TextMaxLaenge).IsRequired();
            t.Property(x => x.Klasse).HasConversion<string>().HasMaxLength(20);
            t.Property(x => x.Weg).HasConversion<string>().HasMaxLength(20);
            t.Property(x => x.Einheit).HasMaxLength(10);
            t.Property(x => x.MessbereichVon).HasPrecision(18, 6);
            t.Property(x => x.MessbereichBis).HasPrecision(18, 6);
            t.Property(x => x.Aufloesung).HasPrecision(18, 6);
            t.Property(x => x.FehlergrenzeFest).HasPrecision(18, 6);
            t.Property(x => x.FehlergrenzeJeLaenge).HasPrecision(18, 9);
            t.Property(x => x.VorEinsatz).HasMaxLength(Pruefmittelregeln.GrundMaxLaenge);
            t.Property(x => x.Richtlinie).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            t.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<EinstellungEintrag>(e =>
        {
            e.ToTable("einstellung");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => x.MandantNummer).IsUnique();
            e.Property(x => x.Version).IsConcurrencyToken();
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class PruefmittelDesignTimeFactory : IDesignTimeDbContextFactory<PruefmittelDbContext>
{
    public PruefmittelDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<PruefmittelDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
