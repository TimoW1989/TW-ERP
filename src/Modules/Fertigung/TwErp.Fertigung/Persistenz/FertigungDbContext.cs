using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Vorgang.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Fertigungsaufträge im Schema <c>fertigung</c>, je Mandant gefiltert.</summary>
internal sealed class FertigungDbContext(DbContextOptions<FertigungDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, FertigungModule.Kennung)
{
    /// <summary>Aufträge, an denen noch etwas zu tun ist.</summary>
    private const string Offen = "status NOT IN ('Abgeschlossen', 'Abgebrochen')";

    public DbSet<FertigungsauftragEintrag> Fertigungsauftraege => Set<FertigungsauftragEintrag>();

    public DbSet<ArbeitsgangEintrag> Arbeitsgaenge => Set<ArbeitsgangEintrag>();

    public DbSet<HaltEintrag> Halte => Set<HaltEintrag>();

    public DbSet<KarteEintrag> Karten => Set<KarteEintrag>();

    public DbSet<MaterialeinsatzEintrag> Einsaetze => Set<MaterialeinsatzEintrag>();

    public DbSet<RueckmeldungEintrag> Rueckmeldungen => Set<RueckmeldungEintrag>();

    public DbSet<GrundEintrag> Gruende => Set<GrundEintrag>();

    public DbSet<EinstellungEintrag> Einstellungen => Set<EinstellungEintrag>();

    public DbSet<OhneAuftragEintrag> OhneAuftrag => Set<OhneAuftragEintrag>();

    /// <summary>Mit allem, was zum Auftrag gehört, außer den Rückmeldungen.</summary>
    public IQueryable<FertigungsauftragEintrag> Voll => Fertigungsauftraege.Include(a => a.Arbeitsgaenge).ThenInclude(g => g.Pruefpflichten).Include(a => a.Material).Include(a => a.Halte).Include(a => a.Karten).Include(a => a.Einsaetze).AsSplitQuery();

    /// <summary>Sperrt den Auftrag bis zum Ende der Transaktion und lädt ihn danach: Meldungen zweier Terminals laufen nacheinander.</summary>
    public async Task<FertigungsauftragEintrag?> SperrenAsync(Guid id, CancellationToken ct)
    {
        // Der Schemaname ist geprüft (Präfix und Kennung nur a-z, 0-9, _), alle Werte sind Parameter.
        var sql = "SELECT 1 FROM \"" + Schema + "\".fertigungsauftrag WHERE id = {0} AND mandant_nummer = {1} FOR UPDATE";
        await Database.ExecuteSqlRawAsync(sql, [id, MandantFuerFilter], ct);
        ChangeTracker.Clear();
        return await Voll.FirstOrDefaultAsync(a => a.Id == id, ct);
    }

    /// <summary>Geltende Zuordnungen und Reste aller Aufträge.</summary>
    public IQueryable<MaterialeinsatzEintrag> GebuchteEinsaetze => Einsaetze.Where(e => e.Art != Materialbuchung.Storno && !Einsaetze.Any(s => s.Storniert == e.Id));

    /// <summary>Zwei Aufträge, die aus derselben Charge nehmen, buchen nacheinander; bis zum Ende der Transaktion.</summary>
    public Task ChargeSperrenAsync(string charge, CancellationToken ct) =>
        Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended({0}, 0))", [$"{Schema}/charge/{MandantFuerFilter}/{charge}"], ct);

    /// <summary>Geänderte Aufträge melden, damit ihre Aufgaben gleich folgen; gerechnet wird im Hintergrund.</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var geaendert = ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).Select(e => e.Entity switch
        {
            FertigungsauftragEintrag a => a.Id,
            ArbeitsgangEintrag g => g.FertigungsauftragId,
            HaltEintrag h => h.FertigungsauftragId,
            _ => Guid.Empty,
        }).ToHashSet();
        var auftraege = ChangeTracker.Entries<FertigungsauftragEintrag>().Select(e => e.Entity).Where(a => geaendert.Contains(a.Id)).Select(a => (a.MandantNummer, a.Nummer)).ToList();
        var eingestellt = ChangeTracker.Entries<EinstellungEintrag>().Any(e => e.State is EntityState.Added or EntityState.Modified);
        var zeilen = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if ((auftraege.Count > 0 || eingestellt) && Dienst<IAufgabenanstoss>() is { } aufgaben)
        {
            if (eingestellt)
            {
                aufgaben.Anstossen(MandantNummer, Uebergangsaufgabe.Definition.Kennung, [Uebergangsaufgabe.Schluessel]);
            }
            foreach (var g in auftraege.GroupBy(a => a.MandantNummer.Length > 0 ? a.MandantNummer : MandantNummer))
            {
                foreach (var d in Fertigungsaufgaben.Definitionen)
                {
                    aufgaben.Anstossen(g.Key, d.Kennung, [.. g.Select(a => a.Nummer)]);
                }
            }
        }
        return zeilen;
    }

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FertigungsauftragEintrag>(a =>
        {
            a.ToTable("fertigungsauftrag");
            a.HasKey(x => x.Id);
            a.Property(x => x.Id).ValueGeneratedNever();
            a.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            // Ein Ereignis darf doppelt ankommen: Je Teillieferung läuft selbsttätig nur ein Fertigungsauftrag; nach dem Abschluss darf für mehr ein weiterer entstehen, nach einem Abbruch ein neuer.
            a.HasIndex(x => new { x.MandantNummer, x.Auftrag, x.Auftragsposition, x.Einteilung }).IsUnique().HasFilter("selbsttaetig AND " + Offen).HasDatabaseName("ix_fertigungsauftrag_einteilung");
            a.HasIndex(x => new { x.MandantNummer, x.Auftrag }).HasFilter("auftrag IS NOT NULL").HasDatabaseName("ix_fertigungsauftrag_kundenauftrag");
            a.HasIndex(x => new { x.MandantNummer, x.Status, x.Endtermin }).HasFilter(Offen).HasDatabaseName("ix_fertigungsauftrag_offen");
            a.HasIndex(x => new { x.MandantNummer, x.Artikel, x.ArtikelIndex }).HasFilter("artikel IS NOT NULL").HasDatabaseName("ix_fertigungsauftrag_artikel");
            a.HasIndex(x => new { x.MandantNummer, x.Partner }).HasFilter("partner IS NOT NULL").HasDatabaseName("ix_fertigungsauftrag_partner");
            a.HasIndex(x => new { x.MandantNummer, x.Fertigungslos }).HasFilter("fertigungslos IS NOT NULL").HasDatabaseName("ix_fertigungsauftrag_fertigungslos");
            a.HasIndex(x => new { x.MandantNummer, x.Id }).HasFilter("abgleich_offen").HasDatabaseName("ix_fertigungsauftrag_abgleich");
            a.Ignore(x => x.Folge);
            a.Ignore(x => x.Gebucht);
            a.Ignore(x => x.Chargen);
            a.Ignore(x => x.OhneAufkleber);
            a.Ignore(x => x.Letzter);
            a.Ignore(x => x.Begonnen);
            a.Ignore(x => x.Offen);
            a.Ignore(x => x.Stand);
            a.Property(x => x.Nummer).HasMaxLength(Fertigungsregeln.NummerMaxLaenge).IsRequired();
            a.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.Artikel).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge);
            a.Property(x => x.ArtikelIndex).HasMaxLength(20);
            a.Property(x => x.Fertigungslos).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge);
            a.Property(x => x.NeuerIndex).HasMaxLength(20);
            a.Property(x => x.Abgleichhindernis).HasMaxLength(Losabgleich.HindernisMaxLaenge);
            a.Property(x => x.Zeichnungsnummer).HasMaxLength(Fertigungsregeln.ReferenzMaxLaenge);
            a.Property(x => x.Bezeichnung).HasMaxLength(Fertigungsregeln.NameMaxLaenge).IsRequired();
            a.Property(x => x.Werkstoff).HasMaxLength(Fertigungsregeln.ReferenzMaxLaenge);
            a.Property(x => x.Masse).HasMaxLength(Fertigungsregeln.ReferenzMaxLaenge);
            a.Property(x => x.Oberflaeche).HasMaxLength(Fertigungsregeln.NameMaxLaenge);
            a.Property(x => x.AusschussProzent).HasPrecision(6, 3);
            a.Property(x => x.Partner).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge);
            a.Property(x => x.Kunde).HasMaxLength(Fertigungsregeln.NameMaxLaenge);
            a.Property(x => x.Bestellnummer).HasMaxLength(Fertigungsregeln.ReferenzMaxLaenge);
            a.Property(x => x.Auftrag).HasMaxLength(Fertigungsregeln.NummerMaxLaenge);
            a.Property(x => x.Zeugnis).HasMaxLength(Fertigungsregeln.ReferenzMaxLaenge);
            a.Property(x => x.Forderungen).HasColumnType("jsonb");
            a.Property(x => x.Wunsch).HasColumnType("jsonb");
            a.Property(x => x.Kundenstand).HasColumnType("jsonb");
            a.Property(x => x.Bemerkung).HasMaxLength(Fertigungsregeln.BemerkungMaxLaenge);
            a.Property(x => x.FreigegebenVon).HasMaxLength(Fertigungsregeln.NameMaxLaenge);
            a.Property(x => x.Abbruchgrund).HasMaxLength(Fertigungsregeln.GrundMaxLaenge);
            a.Property(x => x.ErstelltVon).HasMaxLength(Fertigungsregeln.NameMaxLaenge).IsRequired();
            a.Property(x => x.Version).IsConcurrencyToken();
            a.HatSuchspalte(x => x.Suche, "nummer", "artikel", "zeichnungsnummer", "bezeichnung", "werkstoff");
            a.HatSuchspalte(x => x.Kundensuche, "auftrag", "kunde", "bestellnummer");
            a.HasMany(x => x.Arbeitsgaenge).WithOne().HasForeignKey(g => g.FertigungsauftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Material).WithOne().HasForeignKey(m => m.FertigungsauftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Halte).WithOne().HasForeignKey(h => h.FertigungsauftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Karten).WithOne().HasForeignKey(k => k.FertigungsauftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Einsaetze).WithOne().HasForeignKey(e => e.FertigungsauftragId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ArbeitsgangEintrag>(g =>
        {
            g.ToTable("arbeitsgang");
            g.HasKey(x => x.Id);
            g.Property(x => x.Id).ValueGeneratedNever();
            g.HasIndex(x => new { x.FertigungsauftragId, x.Nummer }).IsUnique();
            // Arbeitsvorrat eines Arbeitsplatzes; Fertiges sammelt sich an und bleibt draußen.
            g.HasIndex(x => new { x.MandantNummer, x.Arbeitsplatz }).HasFilter("status IN ('Offen', 'Laeuft', 'Unterbrochen')").HasDatabaseName("ix_arbeitsgang_vorrat");
            g.Ignore(x => x.Mengen);
            g.Ignore(x => x.IstMin);
            g.Property(x => x.Nummer).HasMaxLength(Fertigungsregeln.GangnummerMaxLaenge).IsRequired();
            g.Property(x => x.Bezeichnung).HasMaxLength(Fertigungsregeln.NameMaxLaenge).IsRequired();
            g.Property(x => x.Arbeitsplatz).HasMaxLength(20);
            g.Property(x => x.Gruppe).HasMaxLength(20);
            g.Property(x => x.RuestzeitMin).HasPrecision(18, 6);
            g.Property(x => x.StueckzeitMin).HasPrecision(18, 6);
            g.Property(x => x.Bedienanteil).HasPrecision(5, 3);
            g.Property(x => x.Programm).HasMaxLength(Fertigungsregeln.ReferenzMaxLaenge);
            g.Property(x => x.Werkzeugliste).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge);
            g.Property(x => x.Werkzeuge).HasMaxLength(Fertigungsregeln.BemerkungMaxLaenge);
            g.Property(x => x.Pruefmitteltyp).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge);
            g.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            g.Property(x => x.Phase).HasConversion<string>().HasMaxLength(20);
            g.Property(x => x.IstRuestenMin).HasPrecision(18, 6);
            g.Property(x => x.IstFertigenMin).HasPrecision(18, 6);
            g.Property(x => x.IstUngetrenntMin).HasPrecision(18, 6);
            g.Property(x => x.Version).IsConcurrencyToken();
            g.HasMany(x => x.Pruefpflichten).WithOne().HasForeignKey(p => p.ArbeitsgangId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PruefpflichtEintrag>(p =>
        {
            p.ToTable("pruefpflicht");
            p.HasKey(x => x.Id);
            p.Property(x => x.Id).ValueGeneratedNever();
            p.HasIndex(x => new { x.ArbeitsgangId, x.Art }).IsUnique();
            p.Property(x => x.Art).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge).IsRequired();
            p.Property(x => x.Herkunft).HasMaxLength(Fertigungsregeln.ReferenzMaxLaenge).IsRequired();
        });

        modelBuilder.Entity<MaterialEintrag>(m =>
        {
            m.ToTable("materialposition");
            m.HasKey(x => x.Id);
            m.Property(x => x.Id).ValueGeneratedNever();
            m.HasIndex(x => new { x.FertigungsauftragId, x.Zeile }).IsUnique();
            m.Property(x => x.Bezeichnung).HasMaxLength(Fertigungsregeln.NameMaxLaenge).IsRequired();
            m.Property(x => x.Artikel).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge);
            m.Property(x => x.ArtikelIndex).HasMaxLength(20);
            m.Property(x => x.Werkstoff).HasMaxLength(Fertigungsregeln.ReferenzMaxLaenge);
            m.Property(x => x.Masse).HasMaxLength(Fertigungsregeln.ReferenzMaxLaenge);
            m.Property(x => x.KgJeZuschnitt).HasPrecision(18, 6);
            m.Property(x => x.MengeJeTeil).HasPrecision(18, 6);
            m.Property(x => x.Einheit).HasMaxLength(10).IsRequired();
            m.Property(x => x.VerschnittProzent).HasPrecision(6, 3);
        });

        modelBuilder.Entity<HaltEintrag>(h =>
        {
            h.ToTable("halt");
            h.HasKey(x => x.Id);
            h.Property(x => x.Id).ValueGeneratedNever();
            h.HasIndex(x => new { x.FertigungsauftragId, x.Modul, x.Objektart, x.Schluessel }).IsUnique();
            h.Property(x => x.Modul).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge).IsRequired();
            h.Property(x => x.Objektart).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge).IsRequired();
            h.Property(x => x.Schluessel).HasMaxLength(Fertigungsregeln.NameMaxLaenge).IsRequired();
            h.Property(x => x.Grund).HasMaxLength(Fertigungsregeln.GrundMaxLaenge).IsRequired();
        });

        modelBuilder.Entity<KarteEintrag>(k =>
        {
            k.ToTable("karte");
            k.HasKey(x => x.Id);
            k.Property(x => x.Id).ValueGeneratedNever();
            k.HasIndex(x => new { x.FertigungsauftragId, x.Nummer }).IsUnique();
            k.Property(x => x.Chargen).HasMaxLength(Fertigungsregeln.BemerkungMaxLaenge);
        });

        modelBuilder.Entity<MaterialeinsatzEintrag>(e =>
        {
            e.ToTable("materialeinsatz");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique();
            e.HasIndex(x => x.Storniert).IsUnique().HasFilter("storniert IS NOT NULL");
            e.HasIndex(x => x.FertigungsauftragId);
            // „Wohin ging die Charge?“ in beiden Richtungen, auch nach Jahren.
            e.HasIndex(x => new { x.MandantNummer, x.Charge }).HasFilter("charge IS NOT NULL").HasDatabaseName("ix_materialeinsatz_charge");
            e.HasIndex(x => new { x.MandantNummer, x.Restcharge }).HasFilter("restcharge IS NOT NULL").HasDatabaseName("ix_materialeinsatz_restcharge");
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Material).HasMaxLength(Fertigungsregeln.NameMaxLaenge).IsRequired();
            e.Property(x => x.Charge).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge);
            e.Property(x => x.Restcharge).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge);
            e.Property(x => x.Menge).HasPrecision(18, 6);
            e.Property(x => x.Einheit).HasMaxLength(10).IsRequired();
            e.Property(x => x.MasseKg).HasPrecision(18, 6);
            e.Property(x => x.AbzugKg).HasPrecision(18, 6);
            e.Property(x => x.LaengeMm).HasPrecision(18, 6);
            e.Property(x => x.BreiteMm).HasPrecision(18, 6);
            e.Property(x => x.DickeMm).HasPrecision(18, 6);
            e.Property(x => x.Masse).HasMaxLength(Fertigungsregeln.ReferenzMaxLaenge);
            e.Property(x => x.Melder).HasMaxLength(Fertigungsregeln.NameMaxLaenge).IsRequired();
            e.Property(x => x.Grund).HasMaxLength(Fertigungsregeln.GrundMaxLaenge);
        });

        modelBuilder.Entity<RueckmeldungEintrag>(r =>
        {
            r.ToTable("rueckmeldung");
            r.HasKey(x => x.Id);
            r.Property(x => x.Id).ValueGeneratedNever();
            r.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique();
            r.HasIndex(x => new { x.ArbeitsgangId, x.Stand }).IsUnique();
            r.HasIndex(x => x.Storniert).IsUnique().HasFilter("storniert IS NOT NULL");
            r.HasIndex(x => x.FertigungsauftragId);
            r.HasOne<FertigungsauftragEintrag>().WithMany().HasForeignKey(x => x.FertigungsauftragId).OnDelete(DeleteBehavior.Cascade);
            r.HasOne<ArbeitsgangEintrag>().WithMany().HasForeignKey(x => x.ArbeitsgangId).OnDelete(DeleteBehavior.Cascade);
            r.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            r.Property(x => x.Quelle).HasConversion<string>().HasMaxLength(20);
            r.Property(x => x.Phase).HasConversion<string>().HasMaxLength(20);
            r.Property(x => x.Melder).HasMaxLength(Fertigungsregeln.NameMaxLaenge).IsRequired();
            r.Property(x => x.Person).HasMaxLength(Fertigungsregeln.NameMaxLaenge);
            r.Property(x => x.DauerMin).HasPrecision(18, 6);
            r.Property(x => x.Grund).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge);
            r.Property(x => x.Begruendung).HasMaxLength(Fertigungsregeln.GrundMaxLaenge);
            r.Property(x => x.Materialgrund).HasMaxLength(Fertigungsregeln.GrundMaxLaenge);
            r.Property(x => x.Bemerkung).HasMaxLength(Fertigungsregeln.BemerkungMaxLaenge);
            r.Property(x => x.Vorstand).HasColumnType("jsonb");
            r.HasMany(x => x.Zeilen).WithOne().HasForeignKey(z => z.RueckmeldungId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RueckmeldezeileEintrag>(z =>
        {
            z.ToTable("rueckmeldung_zeile");
            z.HasKey(x => x.Id);
            z.Property(x => x.Id).ValueGeneratedNever();
            z.HasIndex(x => x.RueckmeldungId);
            z.Property(x => x.Topf).HasConversion<string>().HasMaxLength(20);
            z.Property(x => x.Grund).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge);
        });

        modelBuilder.Entity<GrundEintrag>(g =>
        {
            g.ToTable("grund");
            g.HasKey(x => x.Id);
            g.Property(x => x.Id).ValueGeneratedNever();
            g.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique();
            g.Property(x => x.Schluessel).HasMaxLength(Fertigungsregeln.SchluesselMaxLaenge).IsRequired();
            g.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            g.Property(x => x.Bezeichnung).HasMaxLength(Fertigungsregeln.ReferenzMaxLaenge).IsRequired();
            g.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<OhneAuftragEintrag>(o =>
        {
            o.ToTable("ohne_auftrag");
            o.HasKey(x => x.Id);
            o.Property(x => x.Id).ValueGeneratedNever();
            o.HasIndex(x => new { x.MandantNummer, x.Auftrag, x.Auftragsposition }).IsUnique();
            o.Property(x => x.Auftrag).HasMaxLength(Fertigungsregeln.NummerMaxLaenge).IsRequired();
            o.Property(x => x.Von).HasMaxLength(Fertigungsregeln.NameMaxLaenge).IsRequired();
            o.Ignore(x => x.Bezug);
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
internal sealed class FertigungDesignTimeFactory : IDesignTimeDbContextFactory<FertigungDbContext>
{
    public FertigungDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<FertigungDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
