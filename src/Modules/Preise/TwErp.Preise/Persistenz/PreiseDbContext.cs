using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Preise.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Preise.Persistenz;

/// <summary>Preislisten im Schema <c>preise</c>, je Mandant gefiltert.</summary>
internal sealed class PreiseDbContext(DbContextOptions<PreiseDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, PreiseModule.Kennung)
{
    public DbSet<PreislisteEintrag> Preislisten => Set<PreislisteEintrag>();

    public DbSet<PreiszeileEintrag> Zeilen => Set<PreiszeileEintrag>();

    public DbSet<RegelEintrag> Regeln => Set<RegelEintrag>();

    public DbSet<EinstellungEintrag> Einstellungen => Set<EinstellungEintrag>();

    public DbSet<VereinbarungEintrag> Vereinbarungen => Set<VereinbarungEintrag>();

    public DbSet<SammellaufEintrag> Sammellaeufe => Set<SammellaufEintrag>();

    public DbSet<EinsatzpreisEintrag> Einsatzpreise => Set<EinsatzpreisEintrag>();

    public DbSet<EinsatzuebernahmeEintrag> Einsatzuebernahmen => Set<EinsatzuebernahmeEintrag>();

    public DbSet<EinlesezuordnungEintrag> Einlesezuordnungen => Set<EinlesezuordnungEintrag>();

    /// <summary>Geänderte Listen melden, damit die Aufgabe zum Ablauf gleich folgt; gerechnet wird im Hintergrund. Eine neue Vorwarnzeit betrifft alle.</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        static bool Geaendert(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry e) => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;
        var listen = ChangeTracker.Entries<PreislisteEintrag>().Where(Geaendert).Select(e => (e.Entity.MandantNummer, e.Entity.Nummer)).ToList();
        var alle = ChangeTracker.Entries<EinstellungEintrag>().Where(Geaendert).Select(e => e.Entity.MandantNummer).ToList();
        var vereinbarungen = ChangeTracker.Entries<VereinbarungEintrag>().Where(e => Geaendert(e) && (e.Entity.Offen || (e.State == EntityState.Modified && e.Property(v => v.Freigabe).IsModified))).Select(e => (e.Entity.MandantNummer, e.Entity.Nummer)).ToList();
        var zeilen = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (listen.Count + alle.Count + vereinbarungen.Count > 0 && Dienst<IAufgabenanstoss>() is { } aufgaben)
        {
            // Ein neuer Satz bekommt seinen Mandanten erst beim Sichern; es ist immer der des Kontexts.
            foreach (var m in alle.Select(m => m.Length > 0 ? m : MandantNummer).Distinct())
            {
                aufgaben.Anstossen(m, Preisblattaufgaben.Definition.Kennung, null);
            }
            foreach (var m in listen.GroupBy(l => l.MandantNummer.Length > 0 ? l.MandantNummer : MandantNummer))
            {
                aufgaben.Anstossen(m.Key, Preisblattaufgaben.Definition.Kennung, [.. m.Select(l => l.Nummer).Distinct()]);
            }
            foreach (var m in vereinbarungen.GroupBy(v => v.MandantNummer.Length > 0 ? v.MandantNummer : MandantNummer))
            {
                aufgaben.Anstossen(m.Key, Vereinbarungsfreigabeaufgabe.Definition.Kennung, [.. m.Select(v => v.Nummer).Distinct()]);
            }
        }
        return zeilen;
    }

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
            l.HasIndex(x => x.LaufId).HasFilter("lauf_id IS NOT NULL");
            l.HasOne<SammellaufEintrag>().WithMany().HasForeignKey(x => x.LaufId).OnDelete(DeleteBehavior.SetNull);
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
            e.Property(x => x.VorwarnzeitTage).HasDefaultValue(Preisblattfrist.VorwarnzeitAbWerk).ValueGeneratedNever();
            e.Property(x => x.FreigabeProzent).HasPrecision(5, 2).HasDefaultValue(Preisfreigabe.ProzentAbWerk).ValueGeneratedNever();
            e.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<VereinbarungEintrag>(v =>
        {
            v.ToTable("vereinbarung");
            v.HasKey(x => x.Id);
            v.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            v.HasIndex(x => new { x.MandantNummer, x.Kunde, x.Artikel });
            v.HasIndex(x => x.Artikel);
            // Ein Beleg legt je Position eine Vereinbarung an, auch wenn zwei gleichzeitig bestätigen.
            v.HasIndex(x => new { x.MandantNummer, x.Belegschluessel }).IsUnique().HasFilter("belegschluessel IS NOT NULL AND NOT zurueckgezogen").HasDatabaseName("ix_vereinbarung_beleg");
            v.Ignore(x => x.Stufen);
            v.Ignore(x => x.Vergleichsstufen);
            v.Ignore(x => x.Offen);
            // Was es schon gibt, zählt als freigegeben.
            v.Property(x => x.Freigabe).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Vereinbarungsfreigabe.Bestand).ValueGeneratedNever();
            v.Property(x => x.FreigabeVon).HasMaxLength(100);
            v.Property(x => x.Rueckgabegrund).HasMaxLength(Listenregeln.GrundMaxLaenge);
            v.Property(x => x.Bearbeiter).HasColumnType("text[]").HasDefaultValueSql("'{}'").ValueGeneratedNever();
            v.Property(x => x.Vergleich).HasColumnType("jsonb");
            v.Property(x => x.Nummer).HasMaxLength(Listenregeln.NummerMaxLaenge).IsRequired();
            v.Property(x => x.Kunde).HasMaxLength(Listenregeln.NummerMaxLaenge).IsRequired();
            v.Property(x => x.Kundenname).HasMaxLength(100).IsRequired();
            v.Property(x => x.Artikel).HasMaxLength(Listenregeln.SchluesselMaxLaenge).IsRequired();
            v.Property(x => x.ArtikelIndex).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            v.Property(x => x.Waehrung).HasMaxLength(3).IsRequired();
            v.Property(x => x.Basis).HasMaxLength(8).IsRequired();
            v.Property(x => x.Preismenge).HasPrecision(18, 6);
            v.Property(x => x.Staffel).HasColumnType("jsonb").IsRequired();
            v.Property(x => x.Beleg).HasMaxLength(200).IsRequired();
            v.Property(x => x.Belegschluessel).HasMaxLength(200);
            v.Property(x => x.Objektmodul).HasMaxLength(40);
            v.Property(x => x.Objektart).HasMaxLength(40);
            v.Property(x => x.Objektschluessel).HasMaxLength(100);
            v.Property(x => x.MaterialgewichtKg).HasPrecision(18, 6);
            v.Property(x => x.Materialbasispreis).HasPrecision(18, 6);
            v.Property(x => x.Bemerkung).HasMaxLength(Vereinbarungsregeln.BemerkungMaxLaenge);
            v.Property(x => x.Endegrund).HasMaxLength(Listenregeln.GrundMaxLaenge);
            v.Property(x => x.ErstelltVon).HasMaxLength(100).IsRequired();
            v.Property(x => x.Version).IsConcurrencyToken();
            v.HatSuchspalte(x => x.Suche, "nummer", "kunde", "kundenname", "artikel", "beleg");
        });

        modelBuilder.Entity<SammellaufEintrag>(l =>
        {
            l.ToTable("sammellauf");
            l.HasKey(x => x.Id);
            l.HasIndex(x => new { x.MandantNummer, x.ErstelltAm });
            l.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            l.Property(x => x.Wert).HasPrecision(18, 4);
            l.Property(x => x.Einheit).HasMaxLength(8);
            l.Property(x => x.ErstelltVon).HasMaxLength(100).IsRequired();
            l.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<EinsatzpreisEintrag>(z =>
        {
            z.ToTable("einsatzpreis");
            z.HasKey(x => x.Id);
            z.Property(x => x.Id).ValueGeneratedNever();
            z.HasIndex(x => new { x.MandantNummer, x.Schluessel, x.GueltigAb }).IsUnique();
            z.HasIndex(x => x.Artikel).HasFilter("artikel IS NOT NULL");
            z.HasIndex(x => new { x.MandantNummer, x.Werkstoff });
            z.HasOne<EinsatzuebernahmeEintrag>().WithMany().HasForeignKey(x => x.LaufId).OnDelete(DeleteBehavior.Restrict);
            z.Property(x => x.Schluessel).HasMaxLength(200).IsRequired();
            z.Property(x => x.Protokollschluessel).HasMaxLength(200).IsRequired();
            z.Property(x => x.Artikel).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            z.Property(x => x.Werkstoff).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            z.Property(x => x.Sorte).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            z.Property(x => x.Form).HasMaxLength(Listenregeln.SchluesselMaxLaenge);
            z.Property(x => x.DickeVon).HasPrecision(12, 3);
            z.Property(x => x.DickeBis).HasPrecision(12, 3);
            z.Property(x => x.Einheit).HasMaxLength(8).IsRequired();
            z.Property(x => x.Preismenge).HasPrecision(18, 6);
            z.Property(x => x.Preis).HasPrecision(18, Einsatzpreisfindung.Stellen);
            z.Property(x => x.Bemerkung).HasMaxLength(Einsatzregeln.BemerkungMaxLaenge);
            z.Property(x => x.GeaendertVon).HasMaxLength(100).IsRequired();
            z.Property(x => x.Version).IsConcurrencyToken();
            z.HatSuchspalte(x => x.Suche, "protokollschluessel", "bemerkung");
        });

        modelBuilder.Entity<EinsatzuebernahmeEintrag>(l =>
        {
            l.ToTable("einsatzuebernahme");
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).ValueGeneratedNever();
            // Höchstens ein geltender Lauf je Mandant.
            l.HasIndex(x => x.MandantNummer).IsUnique().HasFilter("zurueckgenommen_am IS NULL").HasDatabaseName("ix_einsatzuebernahme_aktiv");
            l.Property(x => x.Quelle).HasMaxLength(100).IsRequired();
            l.Property(x => x.ErstelltVon).HasMaxLength(100).IsRequired();
            l.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<EinlesezuordnungEintrag>(z =>
        {
            z.ToTable("einlesezuordnung");
            z.HasKey(x => x.Id);
            z.HasIndex(x => new { x.MandantNummer, x.Kopf }).IsUnique();
            z.Property(x => x.Kopf).HasMaxLength(64).IsRequired();
            z.Property(x => x.Spalten).HasMaxLength(1000).IsRequired();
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
