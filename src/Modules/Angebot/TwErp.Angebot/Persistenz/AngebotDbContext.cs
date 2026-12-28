using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Angebot.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Vorgang.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>Angebote im Schema <c>angebot</c>, je Mandant gefiltert.</summary>
internal sealed class AngebotDbContext(DbContextOptions<AngebotDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, AngebotModule.Kennung)
{
    public DbSet<AngebotEintrag> Angebote => Set<AngebotEintrag>();

    public DbSet<PositionEintrag> Positionen => Set<PositionEintrag>();

    public DbSet<MengenzeileEintrag> Mengenzeilen => Set<MengenzeileEintrag>();

    public DbSet<NachfassungEintrag> Nachfassungen => Set<NachfassungEintrag>();

    public DbSet<EinstellungEintrag> Einstellungen => Set<EinstellungEintrag>();

    /// <summary>Geänderte Angebote melden, damit Aufgaben zu Freigabe und Nachfassen gleich folgen; gerechnet wird im Hintergrund. Neue Fristen betreffen alle.</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        static bool Geaendert(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry e) => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;
        IReadOnlyCollection<string>? nummern = [.. ChangeTracker.Entries<AngebotEintrag>().Where(Geaendert).Select(e => e.Entity.Kennung).Distinct()];
        var fristen = ChangeTracker.Entries<EinstellungEintrag>().Any(Geaendert);
        var zeilen = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if ((fristen || nummern.Count > 0) && MandantNummer is { Length: > 0 } nr && Dienst<IAufgabenanstoss>() is { } aufgaben)
        {
            foreach (var automatik in new[] { Freigabeaufgabe.Definition, Nachfassaufgabe.Definition })
            {
                aufgaben.Anstossen(nr, automatik.Kennung, fristen ? null : nummern);
            }
        }
        return zeilen;
    }

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AngebotEintrag>(a =>
        {
            a.ToTable("angebot");
            a.HasKey(x => x.Id);
            a.HasIndex(x => new { x.MandantNummer, x.Nummer, x.Versionsnummer }).IsUnique();
            // Je Nummer höchstens ein Entwurf: Zwei gleichzeitige „Neue Version“ ergeben nicht zwei.
            a.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique().HasFilter("status = 'Entwurf'").HasDatabaseName("ix_angebot_entwurf");
            a.HasIndex(x => new { x.MandantNummer, x.Partner });
            a.HasIndex(x => new { x.MandantNummer, x.Anfrage });
            a.HasIndex(x => new { x.MandantNummer, x.Status, x.GueltigBis });
            a.HasIndex(x => new { x.MandantNummer, x.Herkunft }).HasFilter("herkunft IS NOT NULL");
            a.HasIndex(x => new { x.MandantNummer, x.Kopierschluessel }).IsUnique().HasFilter("kopierschluessel IS NOT NULL").HasDatabaseName("ix_angebot_kopierschluessel");
            a.Property(x => x.Herkunft).HasMaxLength(Angebotsregeln.NummerMaxLaenge);
            a.Property(x => x.Kopierart).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.Altwaehrung).HasMaxLength(3);
            a.Ignore(x => x.Kennung);
            a.Ignore(x => x.Geordnet);
            a.Ignore(x => x.Englisch);
            a.Ignore(x => x.Zuschlagsliste);
            a.Property(x => x.Zuschlaege).HasColumnType("jsonb");
            a.Property(x => x.BetreuerTelefon).HasMaxLength(Angebotsregeln.TelefonMaxLaenge);
            a.Property(x => x.BetreuerEMail).HasMaxLength(256);
            a.Property(x => x.Nummer).HasMaxLength(Angebotsregeln.NummerMaxLaenge).IsRequired();
            a.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.Partner).HasMaxLength(Angebotsregeln.NummerMaxLaenge);
            a.Property(x => x.Kunde).HasMaxLength(Angebotsregeln.KundeMaxLaenge).IsRequired();
            a.Property(x => x.Kundenreferenz).HasMaxLength(Angebotsregeln.ReferenzMaxLaenge);
            a.Property(x => x.Betreuer).HasMaxLength(Angebotsregeln.NameMaxLaenge);
            a.Property(x => x.Sprache).HasMaxLength(2).IsRequired();
            a.Property(x => x.Waehrung).HasMaxLength(3).IsRequired();
            a.Property(x => x.Anschrift).HasMaxLength(Angebotsregeln.AnschriftMaxLaenge).IsRequired();
            a.Property(x => x.Ansprechpartner).HasMaxLength(Angebotsregeln.NameMaxLaenge);
            a.Property(x => x.AnsprechpartnerEMail).HasMaxLength(Angebotsregeln.EmpfaengerMaxLaenge);
            a.Property(x => x.Zahlungsbedingung).HasMaxLength(Angebotsregeln.BedingungMaxLaenge);
            a.Property(x => x.Lieferbedingung).HasMaxLength(Angebotsregeln.BedingungMaxLaenge);
            a.Property(x => x.Steuerfall).HasMaxLength(20);
            a.Property(x => x.Kopftext).HasMaxLength(Angebotsregeln.BelegtextMaxLaenge);
            a.Property(x => x.Fusstext).HasMaxLength(Angebotsregeln.BelegtextMaxLaenge);
            a.Property(x => x.Steuersatz).HasPrecision(5, 2);
            a.Property(x => x.Netto).HasPrecision(18, 2);
            a.Property(x => x.Angebotswert).HasPrecision(18, 2);
            a.Property(x => x.Steuer).HasPrecision(18, 2);
            a.Property(x => x.Endbetrag).HasPrecision(18, 2);
            a.Property(x => x.Pruefsumme).HasMaxLength(64);
            a.Property(x => x.AusgegebenVon).HasMaxLength(Angebotsregeln.NameMaxLaenge);
            a.Property(x => x.Versandweg).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.Versandempfaenger).HasMaxLength(Angebotsregeln.EmpfaengerMaxLaenge);
            a.Property(x => x.VersendetVon).HasMaxLength(Angebotsregeln.NameMaxLaenge);
            a.Property(x => x.Aenderungsgrund).HasMaxLength(Angebotsregeln.GrundMaxLaenge);
            a.Property(x => x.Verwerfungsgrund).HasMaxLength(Angebotsregeln.GrundMaxLaenge);
            a.Property(x => x.Freigabe).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.FreigabeAngefordertVon).HasMaxLength(Angebotsregeln.NameMaxLaenge);
            a.Property(x => x.FreigabeBitte).HasMaxLength(Angebotsregeln.GrundMaxLaenge);
            a.Property(x => x.FreigabeVon).HasMaxLength(Angebotsregeln.NameMaxLaenge);
            a.Property(x => x.FreigabeText).HasMaxLength(Angebotsregeln.GrundMaxLaenge);
            a.Property(x => x.Freigabestand).HasColumnType("jsonb");
            a.Property(x => x.Bestellart).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.Bestellnummer).HasMaxLength(Angebotsregeln.ReferenzMaxLaenge);
            a.Property(x => x.Besteller).HasMaxLength(Angebotsregeln.NameMaxLaenge);
            a.Property(x => x.Absagegrund).HasMaxLength(20);
            a.Property(x => x.Absagetext).HasMaxLength(Angebotsregeln.GrundMaxLaenge);
            a.Property(x => x.Entscheidung).HasMaxLength(Angebotsregeln.GrundMaxLaenge);
            a.Property(x => x.AbgeschlossenVon).HasMaxLength(Angebotsregeln.NameMaxLaenge);
            a.HasMany(x => x.Nachfassungen).WithOne().HasForeignKey(n => n.AngebotId).OnDelete(DeleteBehavior.Cascade);
            a.Property(x => x.ErstelltVon).HasMaxLength(Angebotsregeln.NameMaxLaenge).IsRequired();
            a.Property(x => x.Version).IsConcurrencyToken();
            a.HatSuchspalte(x => x.Suche, "nummer", "kunde", "partner", "kundenreferenz", "anfrage::text");
            a.Ignore(x => x.Bestellungen);
            a.Ignore(x => x.Bestellt);
            // Ohne die Folgebestellungen wäre jede Auskunft zur Bestellung falsch; es sind höchstens eine Handvoll.
            a.HasMany(x => x.Folgebestellungen).WithOne().HasForeignKey(b => b.AngebotId).OnDelete(DeleteBehavior.Cascade);
            a.Navigation(x => x.Folgebestellungen).AutoInclude();
            a.HasMany(x => x.Positionen).WithOne().HasForeignKey(p => p.AngebotId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Mengenzeilen).WithOne().HasForeignKey(m => m.AngebotId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PositionEintrag>(p =>
        {
            p.ToTable("position");
            p.HasKey(x => x.Id);
            // Schlüssel vergibt die Anwendung: Neue Zeilen an einem geladenen Angebot sind sonst für EF geänderte.
            p.Property(x => x.Id).ValueGeneratedNever();
            p.HasIndex(x => x.AngebotId);
            p.HasIndex(x => new { x.Artikel, x.ArtikelIndex }).HasFilter("artikel IS NOT NULL");
            p.HasIndex(x => x.Kalkulation).HasFilter("kalkulation IS NOT NULL");
            p.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Artikel).HasMaxLength(Angebotsregeln.SchluesselMaxLaenge);
            p.Property(x => x.ArtikelIndex).HasMaxLength(Angebotsregeln.SchluesselMaxLaenge);
            p.Property(x => x.Zeichnungsnummer).HasMaxLength(Angebotsregeln.SchluesselMaxLaenge);
            p.Property(x => x.KundenSachnummer).HasMaxLength(Angebotsregeln.SchluesselMaxLaenge);
            p.Property(x => x.Bezeichnung).HasMaxLength(Angebotsregeln.BezeichnungMaxLaenge).IsRequired();
            p.Property(x => x.BezeichnungEn).HasMaxLength(Angebotsregeln.BezeichnungMaxLaenge);
            p.Property(x => x.Angaben).HasColumnType("jsonb");
            p.Property(x => x.Eigentum).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Artikelart).HasMaxLength(Angebotsregeln.SchluesselMaxLaenge);
            p.Property(x => x.Werkstoff).HasMaxLength(Angebotsregeln.AngabeMaxLaenge);
            p.Property(x => x.Oberflaeche).HasMaxLength(Angebotsregeln.AngabeMaxLaenge);
            p.Property(x => x.GewichtKg).HasPrecision(14, 6);
            p.Property(x => x.Zaehlweise).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Zaehlweise.Normal).HasSentinel(Zaehlweise.Normal);
            p.Property(x => x.Sorte).HasMaxLength(Angebotsregeln.SchluesselMaxLaenge);
            p.Property(x => x.Farbe).HasMaxLength(Angebotsregeln.SchluesselMaxLaenge);
            p.Property(x => x.Rezyklat).HasMaxLength(20);
            p.Property(x => x.Kante).HasMaxLength(20);
            p.Property(x => x.LaengeMm).HasPrecision(12, 3);
            p.Property(x => x.BreiteMm).HasPrecision(12, 3);
            p.Property(x => x.StaerkeMm).HasPrecision(12, 3);
            p.Property(x => x.AusgangsdickeMm).HasPrecision(12, 3);
            p.Property(x => x.DickentoleranzMm).HasPrecision(12, 3);
            p.Property(x => x.DickentoleranzMinusMm).HasPrecision(12, 3);
            p.Property(x => x.MasstoleranzMm).HasPrecision(12, 3);
            p.Property(x => x.Text).HasMaxLength(Angebotsregeln.PositionstextMaxLaenge);
            p.Property(x => x.Antwort).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.BestellteMenge).HasPrecision(18, 6);
            p.Property(x => x.BestellteStufe).HasPrecision(18, 6);
            p.Property(x => x.Absagegrund).HasMaxLength(20);
            p.Property(x => x.Absagetext).HasMaxLength(Angebotsregeln.GrundMaxLaenge);
            p.Property(x => x.Preisgrund).HasMaxLength(Angebotsregeln.GrundMaxLaenge);
            p.HatSuchspalte(x => x.Suche, "artikel", "zeichnungsnummer", "bezeichnung", "bezeichnung_en", "kunden_sachnummer", Suchspalte.OhneTrennzeichen("zeichnungsnummer"), Suchspalte.OhneTrennzeichen("kunden_sachnummer"));
        });

        modelBuilder.Entity<BestellungEintrag>(b =>
        {
            b.ToTable("bestellung");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.AngebotId, x.Nummer }).IsUnique();
            b.Property(x => x.Bestellart).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Bestellnummer).HasMaxLength(Angebotsregeln.ReferenzMaxLaenge);
            b.Property(x => x.Besteller).HasMaxLength(Angebotsregeln.NameMaxLaenge);
            b.Property(x => x.Entscheidung).HasMaxLength(Angebotsregeln.GrundMaxLaenge);
            b.Property(x => x.Von).HasMaxLength(Angebotsregeln.NameMaxLaenge).IsRequired();
        });

        modelBuilder.Entity<MengenzeileEintrag>(m =>
        {
            m.ToTable("mengenzeile");
            m.HasKey(x => x.Id);
            m.Property(x => x.Id).ValueGeneratedNever();
            m.HasIndex(x => x.AngebotId);
            m.HasOne<PositionEintrag>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Cascade);
            m.Ignore(x => x.Kurztext);
            m.Ignore(x => x.Abweichend);
            m.Property(x => x.Menge).HasPrecision(18, 6);
            m.Property(x => x.Einheit).HasMaxLength(8).IsRequired();
            // Ohne Grenze: Der ungerundete Preis soll beim Wechsel der Preiseinheit genau derselbe sein.
            m.Property(x => x.Grundpreis).HasColumnType("numeric");
            m.Property(x => x.Preisstand).HasColumnType("jsonb");
            m.Property(x => x.Ausgangspreis).HasPrecision(18, 2);
            m.Property(x => x.Altpreis).HasPrecision(18, 2);
            m.Property(x => x.Nachlass).HasPrecision(7, 4);
            m.Property(x => x.Preis).HasPrecision(18, 2);
            m.Property(x => x.Wert).HasPrecision(18, 2);
        });

        modelBuilder.Entity<NachfassungEintrag>(n =>
        {
            n.ToTable("nachfassung");
            n.HasKey(x => x.Id);
            n.Property(x => x.Id).ValueGeneratedNever();
            n.HasIndex(x => new { x.AngebotId, x.Zeit });
            n.Property(x => x.Von).HasMaxLength(Angebotsregeln.NameMaxLaenge).IsRequired();
            n.Property(x => x.Text).HasMaxLength(Angebotsregeln.NotizMaxLaenge).IsRequired();
        });

        modelBuilder.Entity<EinstellungEintrag>(e =>
        {
            e.ToTable("einstellung");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.MandantNummer).IsUnique();
            e.Ignore(x => x.Grenzen);
            e.Property(x => x.Steuersatz).HasPrecision(5, 2);
            e.Property(x => x.FreigabeAbWert).HasPrecision(18, 2);
            e.Property(x => x.FreigabeAbNachlass).HasPrecision(5, 2);
            e.Property(x => x.FreigabeAbFreiemPreis).HasPrecision(18, 2);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class AngebotDesignTimeFactory : IDesignTimeDbContextFactory<AngebotDbContext>
{
    public AngebotDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<AngebotDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
