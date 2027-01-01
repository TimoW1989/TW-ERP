using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Qualitaet.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>Befunde, Reklamationen, Maßnahmen und Fehlerkatalog im Schema <c>qualitaet</c>, je Mandant gefiltert.</summary>
internal sealed class QualitaetDbContext(DbContextOptions<QualitaetDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, QualitaetModule.Kennung)
{
    public DbSet<BefundEintrag> Befunde => Set<BefundEintrag>();

    public DbSet<EntscheidEintrag> Entscheide => Set<EntscheidEintrag>();

    public DbSet<ReklamationEintrag> Reklamationen => Set<ReklamationEintrag>();

    public DbSet<MassnahmeEintrag> Massnahmen => Set<MassnahmeEintrag>();

    public DbSet<FehlerartEintrag> Fehlerarten => Set<FehlerartEintrag>();

    public DbSet<EinstellungEintrag> Einstellungen => Set<EinstellungEintrag>();

    /// <summary>Sperrt den Befund bis zum Ende der Transaktion und lädt ihn danach mit seinen Entscheiden.</summary>
    public async Task<BefundEintrag?> BefundSperrenAsync(string nummer, CancellationToken ct)
    {
        // Der Schemaname ist geprüft (Präfix und Kennung nur a-z, 0-9, _), alle Werte sind Parameter.
        var sql = "SELECT 1 FROM \"" + Schema + "\".befund WHERE nummer = {0} AND mandant_nummer = {1} FOR UPDATE";
        await Database.ExecuteSqlRawAsync(sql, [nummer, MandantFuerFilter], ct);
        ChangeTracker.Clear();
        return await Befunde.Include(b => b.Entscheide).FirstOrDefaultAsync(b => b.Nummer == nummer, ct);
    }

    /// <summary>Sperrt die Reklamation und lädt sie mit Maßnahmen und Befunden. Immer vor ihren Befunden, sonst warten zwei Buchungen aufeinander.</summary>
    public async Task<ReklamationEintrag?> ReklamationSperrenAsync(string nummer, CancellationToken ct)
    {
        var sql = "SELECT 1 FROM \"" + Schema + "\".reklamation WHERE nummer = {0} AND mandant_nummer = {1} FOR UPDATE";
        await Database.ExecuteSqlRawAsync(sql, [nummer, MandantFuerFilter], ct);
        ChangeTracker.Clear();
        return await Reklamationen.Include(r => r.Massnahmen).Include(r => r.Befunde).ThenInclude(b => b.Entscheide).AsSplitQuery().FirstOrDefaultAsync(r => r.Nummer == nummer, ct);
    }

    /// <summary>Hält eine offene Reklamation bis zum Ende der Transaktion offen: Niemand schließt sie ab, während ein Befund dazukommt. False, wenn sie es schon ist.</summary>
    public async Task<bool> ReklamationOffenHaltenAsync(Guid id, CancellationToken ct)
    {
        var sql = "SELECT 1 FROM \"" + Schema + "\".reklamation WHERE id = {0} AND mandant_nummer = {1} FOR SHARE";
        await Database.ExecuteSqlRawAsync(sql, [id, MandantFuerFilter], ct);
        return await Reklamationen.AsNoTracking().AnyAsync(r => r.Id == id && r.Status == Reklamationsstatus.Offen, ct);
    }

    /// <summary>Geänderte Objekte melden, damit ihre Aufgaben gleich folgen; gerechnet wird im Hintergrund.</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var befunde = ChangeTracker.Entries<BefundEintrag>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).Select(e => (e.Entity.MandantNummer, e.Entity.Nummer)).ToList();
        var reklamationen = ChangeTracker.Entries<ReklamationEintrag>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).Select(e => (e.Entity.MandantNummer, e.Entity.Nummer)).ToList();
        var zeilen = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (Dienst<IAufgabenanstoss>() is { } aufgaben)
        {
            Anstossen(befunde, Qualitaetsaufgaben.JeBefund);
            Anstossen(reklamationen, Qualitaetsaufgaben.JeReklamation);

            void Anstossen(List<(string Mandant, string Nummer)> geaendert, IReadOnlyList<string> automatiken)
            {
                foreach (var g in geaendert.GroupBy(x => x.Mandant.Length > 0 ? x.Mandant : MandantNummer))
                {
                    foreach (var a in automatiken)
                    {
                        aufgaben.Anstossen(g.Key, a, [.. g.Select(x => x.Nummer)]);
                    }
                }
            }
        }
        return zeilen;
    }

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BefundEintrag>(b =>
        {
            b.ToTable("befund");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            // Dieselbe Rückmeldung kommt nach einem Fehler noch einmal: ein Befund.
            b.HasIndex(x => new { x.MandantNummer, x.Quelle }).IsUnique().HasDatabaseName("ux_befund_quelle");
            b.HasIndex(x => new { x.MandantNummer, x.Klaerungsschluessel }).IsUnique().HasFilter("klaerungsschluessel IS NOT NULL").HasDatabaseName("ux_befund_klaerungsschluessel");
            b.HasIndex(x => new { x.MandantNummer, x.Status, x.GemeldetAm }).HasDatabaseName("ix_befund_status");
            b.HasIndex(x => x.Meldung).HasFilter("meldung IS NOT NULL").HasDatabaseName("ix_befund_meldung");
            b.HasIndex(x => x.ArbeitsgangId).HasFilter("arbeitsgang_id IS NOT NULL").HasDatabaseName("ix_befund_arbeitsgang");
            b.HasIndex(x => x.ReklamationId).HasDatabaseName("ix_befund_reklamation");
            b.Ignore(x => x.Stand);
            b.Ignore(x => x.OffeneMenge);
            b.HasMany(x => x.Entscheide).WithOne().HasForeignKey(e => e.BefundId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.Reklamation).WithMany(r => r.Befunde).HasForeignKey(x => x.ReklamationId).OnDelete(DeleteBehavior.SetNull);
            b.Property(x => x.Nummer).HasMaxLength(Qualitaetsregeln.NummerMaxLaenge).IsRequired();
            b.Property(x => x.Herkunft).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Fehlerart).HasMaxLength(Qualitaetsregeln.SchluesselMaxLaenge).IsRequired();
            b.Property(x => x.Verursacher).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Beschreibung).HasMaxLength(Qualitaetsregeln.BeschreibungMaxLaenge);
            b.Property(x => x.Fertigungsauftrag).HasMaxLength(Qualitaetsregeln.NummerMaxLaenge);
            b.Property(x => x.Arbeitsgangnummer).HasMaxLength(10);
            b.Property(x => x.Arbeitsplatz).HasMaxLength(Qualitaetsregeln.NummerMaxLaenge);
            b.Property(x => x.Artikel).HasMaxLength(Qualitaetsregeln.NummerMaxLaenge);
            b.Property(x => x.ArtikelIndex).HasMaxLength(Qualitaetsregeln.NummerMaxLaenge);
            b.Property(x => x.Charge).HasMaxLength(Qualitaetsregeln.SchluesselMaxLaenge);
            b.Property(x => x.Quelle).HasMaxLength(120).IsRequired();
            b.Property(x => x.GemeldetVon).HasMaxLength(Qualitaetsregeln.BezeichnungMaxLaenge);
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HatSuchspalte(x => x.Suche, "nummer", "fertigungsauftrag", "artikel", "charge", "arbeitsplatz", "beschreibung");
        });

        modelBuilder.Entity<EntscheidEintrag>(e =>
        {
            e.ToTable("entscheid");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.BefundId, x.Nr }).IsUnique();
            e.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique().HasDatabaseName("ux_entscheid_schluessel");
            e.HasIndex(x => x.Meldung).HasFilter("meldung IS NOT NULL").HasDatabaseName("ix_entscheid_meldung");
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Grund).HasMaxLength(Qualitaetsregeln.SchluesselMaxLaenge);
            e.Property(x => x.Auflage).HasMaxLength(Qualitaetsregeln.GrundMaxLaenge);
            e.Property(x => x.Stand).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.BeantragtVon).HasMaxLength(Qualitaetsregeln.BezeichnungMaxLaenge);
            e.Property(x => x.EntschiedenVon).HasMaxLength(Qualitaetsregeln.BezeichnungMaxLaenge);
            e.Property(x => x.Bemerkung).HasMaxLength(Qualitaetsregeln.GrundMaxLaenge);
        });

        modelBuilder.Entity<ReklamationEintrag>(r =>
        {
            r.ToTable("reklamation");
            r.HasKey(x => x.Id);
            r.Property(x => x.Id).ValueGeneratedNever();
            r.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            r.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique().HasDatabaseName("ux_reklamation_schluessel");
            r.HasIndex(x => new { x.MandantNummer, x.Status, x.Frist }).HasDatabaseName("ix_reklamation_status");
            r.HasIndex(x => new { x.MandantNummer, x.Partner }).HasFilter("partner IS NOT NULL").HasDatabaseName("ix_reklamation_partner");
            r.HasMany(x => x.Massnahmen).WithOne(m => m.Reklamation).HasForeignKey(m => m.ReklamationId).OnDelete(DeleteBehavior.Cascade);
            r.Property(x => x.Nummer).HasMaxLength(Qualitaetsregeln.NummerMaxLaenge).IsRequired();
            r.Property(x => x.Richtung).HasConversion<string>().HasMaxLength(20);
            r.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            r.Property(x => x.Partnername).HasMaxLength(Qualitaetsregeln.TextMaxLaenge);
            r.Property(x => x.Partner).HasMaxLength(Partnerangabe.NummerMaxLaenge);
            r.Property(x => x.Auftrag).HasMaxLength(Qualitaetsregeln.NummerMaxLaenge);
            r.Property(x => x.Fremdreferenz).HasMaxLength(Qualitaetsregeln.TextMaxLaenge);
            r.Property(x => x.Team).HasMaxLength(Qualitaetsregeln.GrundMaxLaenge);
            r.Property(x => x.Ursache).HasMaxLength(Qualitaetsregeln.BeschreibungMaxLaenge);
            r.Property(x => x.Abschluss).HasMaxLength(Qualitaetsregeln.BeschreibungMaxLaenge);
            r.Property(x => x.KostenEuro).HasPrecision(10, 2);
            r.Property(x => x.AbgeschlossenVon).HasMaxLength(Qualitaetsregeln.BezeichnungMaxLaenge);
            r.Property(x => x.ErstelltVon).HasMaxLength(Qualitaetsregeln.BezeichnungMaxLaenge).IsRequired();
            r.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<MassnahmeEintrag>(m =>
        {
            m.ToTable("massnahme");
            m.HasKey(x => x.Id);
            m.Property(x => x.Id).ValueGeneratedNever();
            m.Ignore(x => x.Status);
            m.HasIndex(x => new { x.ReklamationId, x.Nr }).IsUnique();
            m.HasIndex(x => new { x.MandantNummer, x.Frist }).HasFilter("erledigt_am IS NULL AND NOT entfallen").HasDatabaseName("ix_massnahme_offen");
            m.HasIndex(x => new { x.MandantNummer, x.PruefenAm }).HasFilter("erledigt_am IS NOT NULL AND wirksam IS NULL AND NOT entfallen").HasDatabaseName("ix_massnahme_pruefen");
            m.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            m.Property(x => x.Text).HasMaxLength(Qualitaetsregeln.BeschreibungMaxLaenge).IsRequired();
            m.Property(x => x.Person).HasMaxLength(Qualitaetsregeln.BezeichnungMaxLaenge);
            m.Property(x => x.ErledigtVon).HasMaxLength(Qualitaetsregeln.BezeichnungMaxLaenge);
            m.Property(x => x.Pruefergebnis).HasMaxLength(Qualitaetsregeln.BeschreibungMaxLaenge);
            m.Property(x => x.GeprueftVon).HasMaxLength(Qualitaetsregeln.BezeichnungMaxLaenge);
        });

        modelBuilder.Entity<FehlerartEintrag>(f =>
        {
            f.ToTable("fehlerart");
            f.HasKey(x => x.Id);
            f.Property(x => x.Id).ValueGeneratedNever();
            f.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique();
            f.Property(x => x.Schluessel).HasMaxLength(Qualitaetsregeln.SchluesselMaxLaenge).IsRequired();
            f.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            f.Property(x => x.Bezeichnung).HasMaxLength(Qualitaetsregeln.BezeichnungMaxLaenge).IsRequired();
            f.Property(x => x.Version).IsConcurrencyToken();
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
internal sealed class QualitaetDesignTimeFactory : IDesignTimeDbContextFactory<QualitaetDbContext>
{
    public QualitaetDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<QualitaetDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
