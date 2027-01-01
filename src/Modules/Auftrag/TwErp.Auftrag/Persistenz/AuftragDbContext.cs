using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Vorgang.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Aufträge im Schema <c>auftrag</c>, je Mandant gefiltert.</summary>
internal sealed class AuftragDbContext(DbContextOptions<AuftragDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, AuftragModule.Kennung)
{
    /// <summary>Teilindex: höchstens ein Auftrag je Bestellung zum Angebot, auch wenn er storniert ist; sonst ließe sich dieselbe Menge noch einmal bestellen.</summary>
    public const string EinAuftragJeAngebot = "ix_auftrag_angebot";

    public DbSet<AuftragEintrag> Auftraege => Set<AuftragEintrag>();

    public DbSet<PositionEintrag> Positionen => Set<PositionEintrag>();

    public DbSet<EinteilungEintrag> Einteilungen => Set<EinteilungEintrag>();

    public DbSet<KlaerungspunktEintrag> Klaerungspunkte => Set<KlaerungspunktEintrag>();

    public DbSet<AenderungsantragEintrag> Antraege => Set<AenderungsantragEintrag>();

    public DbSet<PruefzeileEintrag> Pruefzeilen => Set<PruefzeileEintrag>();

    public DbSet<LiefermeldungEintrag> Lieferungen => Set<LiefermeldungEintrag>();

    public DbSet<TerminvorschlagEintrag> Terminvorschlaege => Set<TerminvorschlagEintrag>();

    public DbSet<EinstellungEintrag> Einstellungen => Set<EinstellungEintrag>();

    /// <summary>
    /// Geänderte Aufträge melden, damit ihre Aufgaben gleich folgen; gerechnet wird im Hintergrund. Auch das Modul Material sieht nach: Was ein Auftrag schon verlangt, meldet es nicht noch einmal.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        // Nummern vor dem Sichern lesen: danach gelten die Einträge als unverändert.
        var geaendert = ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).Select(e => e.Entity switch
        {
            AuftragEintrag a => a.Id,
            PositionEintrag p => p.AuftragId,
            EinteilungEintrag t => t.AuftragId,
            KlaerungspunktEintrag k => k.AuftragId,
            AenderungsantragEintrag x => x.AuftragId,
            _ => Guid.Empty,
        }).Where(id => id != Guid.Empty).ToHashSet();
        var auftraege = ChangeTracker.Entries<AuftragEintrag>().Select(e => e.Entity).Where(a => geaendert.Contains(a.Id)).ToList();
        var artikel = auftraege.SelectMany(a => a.Positionen).Select(p => p.Artikel).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var einstellung = ChangeTracker.Entries<EinstellungEintrag>().Any(e => e.State is EntityState.Added or EntityState.Modified);
        var zeilen = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (einstellung)
        {
            // Andere Grenzen oder Lieferzeiten betreffen alle Aufträge.
            Aufgabenmelden(MandantNummer, null, []);
        }
        else if (auftraege.Count > 0)
        {
            foreach (var mandant in auftraege.GroupBy(a => a.MandantNummer.Length > 0 ? a.MandantNummer : MandantNummer))
            {
                Aufgabenmelden(mandant.Key, [.. mandant.Select(a => a.Nummer)], artikel);
                // Ein Abruf ändert, was am Rahmen übrig ist.
                Dienst<IAufgabenanstoss>()?.Anstossen(mandant.Key, Rahmenaufgabe.Definition.Kennung, [.. mandant.Select(a => a.Rahmen ?? a.Nummer).Distinct()]);
            }
        }
        return zeilen;
    }

    private void Aufgabenmelden(string? mandant, IReadOnlyCollection<string>? nummern, IReadOnlyCollection<string> artikel)
    {
        if (mandant is not null && Dienst<IAufgabenanstoss>() is { } aufgaben)
        {
            aufgaben.Anstossen(mandant, Klaerungsaufgabe.Definition.Kennung, nummern);
            aufgaben.Anstossen(mandant, Bestaetigungsaufgabe.Definition.Kennung, nummern);
            aufgaben.Anstossen(mandant, Preisfreigabeaufgabe.Definition.Kennung, nummern);
            aufgaben.Anstossen(mandant, Lieferaufgabe.Definition.Kennung, nummern);
            aufgaben.Anstossen(mandant, Terminaufgabe.Definition.Kennung, nummern);
            aufgaben.Anstossen(mandant, Freigabemeldung, artikel);
        }
    }

    /// <summary>Automatik des Moduls Material; ohne das Modul bleibt der Anstoß ohne Wirkung.</summary>
    private const string Freigabemeldung = "material.freigabe.melden";

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AuftragEintrag>(a =>
        {
            a.ToTable("auftrag");
            a.HasKey(x => x.Id);
            a.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            a.HasIndex(x => new { x.MandantNummer, x.Partner, x.Bestellschluessel });
            a.HasIndex(x => new { x.MandantNummer, x.BetreuerId }).HasFilter("status NOT IN ('Abgeschlossen', 'Storniert')").HasDatabaseName("ix_auftrag_offen");
            // Zwei gleichzeitige „Auftrag anlegen“ ergeben nicht zwei Aufträge.
            a.Property(x => x.Angebotsbestellung).HasDefaultValue(1).HasSentinel(1);
            a.HasIndex(x => new { x.MandantNummer, x.Angebot, x.Angebotsbestellung }).IsUnique().HasFilter("angebot IS NOT NULL").HasDatabaseName(EinAuftragJeAngebot);
            a.HasIndex(x => new { x.MandantNummer, x.Rahmen }).HasFilter("rahmen IS NOT NULL");
            a.Ignore(x => x.Englisch);
            a.Ignore(x => x.Geordnet);
            a.Ignore(x => x.Antrag);
            a.Ignore(x => x.Aenderbar);
            a.Ignore(x => x.Zuschlagsliste);
            a.Ignore(x => x.Preisfaelle);
            a.Ignore(x => x.Freigabegruende);
            a.Ignore(x => x.Freigegeben);
            a.Ignore(x => x.Freigabepruefsumme);
            a.Ignore(x => x.Abgleichpruefsumme);
            a.Ignore(x => x.Abgeglichen);
            a.Ignore(x => x.Zurueckgegeben);
            a.Ignore(x => x.WartetAufFreigabe);
            a.Ignore(x => x.PreisFehlt);
            a.Ignore(x => x.Freigabeanlass);
            a.Property(x => x.RueckgabeVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            a.Property(x => x.Rueckgabegrund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            a.Property(x => x.Rueckgabestand).HasMaxLength(64);
            a.Ignore(x => x.Grenzen);
            a.Property(x => x.AbgleichVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            a.Property(x => x.Abgleichstand).HasMaxLength(64);
            a.Property(x => x.Nummer).HasMaxLength(Auftragsregeln.NummerMaxLaenge).IsRequired();
            a.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.Rahmen).HasMaxLength(Auftragsregeln.NummerMaxLaenge);
            a.Property(x => x.Abrufnummer).HasMaxLength(Auftragsregeln.ReferenzMaxLaenge);
            a.Property(x => x.Abrufgrund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            a.Property(x => x.Partner).HasMaxLength(Auftragsregeln.NummerMaxLaenge).IsRequired();
            a.Property(x => x.Kunde).HasMaxLength(Auftragsregeln.NameMaxLaenge).IsRequired();
            a.Property(x => x.Angebot).HasMaxLength(Auftragsregeln.NummerMaxLaenge);
            a.Property(x => x.Bestellart).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.Bestellnummer).HasMaxLength(Auftragsregeln.ReferenzMaxLaenge);
            a.Property(x => x.Bestellschluessel).HasMaxLength(Auftragsregeln.ReferenzMaxLaenge);
            a.Property(x => x.Doppelgrund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            a.Property(x => x.Besteller).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            a.Property(x => x.Betreuer).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            a.Property(x => x.BetreuerTelefon).HasMaxLength(Auftragsregeln.TelefonMaxLaenge);
            a.Property(x => x.BetreuerEMail).HasMaxLength(256);
            a.Property(x => x.Sprache).HasMaxLength(2).IsRequired();
            a.Property(x => x.Waehrung).HasMaxLength(3).IsRequired();
            a.Property(x => x.Rechnungsanschrift).HasMaxLength(Auftragsregeln.AnschriftMaxLaenge).IsRequired();
            a.Property(x => x.Lieferanschrift).HasMaxLength(Auftragsregeln.AnschriftMaxLaenge);
            a.Property(x => x.Ansprechpartner).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            a.Property(x => x.AnsprechpartnerEMail).HasMaxLength(Auftragsregeln.EmpfaengerMaxLaenge);
            a.Property(x => x.Zahlungsbedingung).HasMaxLength(Auftragsregeln.BedingungMaxLaenge);
            a.Property(x => x.Zahlungsvorgabe).HasMaxLength(Auftragsregeln.BedingungMaxLaenge);
            a.Property(x => x.Lieferbedingung).HasMaxLength(Auftragsregeln.BedingungMaxLaenge);
            a.Property(x => x.Lieferungsvorgabe).HasMaxLength(Auftragsregeln.BedingungMaxLaenge);
            a.Property(x => x.Eingangsgrund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            a.Property(x => x.Entfallen).HasColumnType("jsonb");
            a.Ignore(x => x.Entfalleneliste);
            a.Ignore(x => x.Antragsbearbeiter);
            a.Ignore(x => x.Freigabefall);
            a.Property(x => x.Steuerfall).HasMaxLength(20);
            a.Property(x => x.Kopftext).HasMaxLength(Auftragsregeln.BelegtextMaxLaenge);
            a.Property(x => x.Fusstext).HasMaxLength(Auftragsregeln.BelegtextMaxLaenge);
            a.Property(x => x.Haltgrund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            a.Property(x => x.Steuersatz).HasPrecision(5, 2);
            a.Property(x => x.Warenwert).HasPrecision(18, 2);
            a.Property(x => x.Netto).HasPrecision(18, 2);
            a.Property(x => x.Steuer).HasPrecision(18, 2);
            a.Property(x => x.Endbetrag).HasPrecision(18, 2);
            a.Property(x => x.Zuschlaege).HasColumnType("jsonb");
            a.Property(x => x.FreigabeVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            a.Property(x => x.Freigabestand).HasMaxLength(64);
            a.Property(x => x.ErstelltVon).HasMaxLength(Auftragsregeln.NameMaxLaenge).IsRequired();
            a.Property(x => x.Version).IsConcurrencyToken();
            a.HatSuchspalte(x => x.Suche, "nummer", "kunde", "partner", "bestellnummer", "angebot", Suchspalte.OhneTrennzeichen("bestellnummer"));
            a.HatSuchspalte(x => x.Bestellersuche, "besteller");
            a.HatSuchspalte(x => x.Abrufsuche, "rahmen", "abrufnummer", Suchspalte.OhneTrennzeichen("abrufnummer"));
            a.HasMany(x => x.Positionen).WithOne().HasForeignKey(p => p.AuftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Einteilungen).WithOne().HasForeignKey(p => p.AuftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Bestaetigungen).WithOne().HasForeignKey(p => p.AuftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Terminhistorie).WithOne().HasForeignKey(p => p.AuftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Abweichungen).WithOne().HasForeignKey(p => p.AuftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Klaerungspunkte).WithOne().HasForeignKey(p => p.AuftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Antraege).WithOne().HasForeignKey(p => p.AuftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Lieferungen).WithOne().HasForeignKey(p => p.AuftragId).OnDelete(DeleteBehavior.Cascade);
            a.HasMany(x => x.Pruefzeilen).WithOne().HasForeignKey(p => p.AuftragId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PositionEintrag>(p =>
        {
            p.ToTable("position");
            p.HasKey(x => x.Id);
            p.Property(x => x.Id).ValueGeneratedNever();
            p.HasIndex(x => new { x.AuftragId, x.Nummer }).IsUnique();
            p.HasIndex(x => new { x.MandantNummer, x.Artikel, x.ArtikelIndex }).HasFilter("artikel IS NOT NULL");
            p.HasIndex(x => new { x.MandantNummer, x.Status }).HasFilter("status NOT IN ('Berechnet', 'Storniert')");
            p.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Artikel).HasMaxLength(Auftragsregeln.SchluesselMaxLaenge);
            p.Property(x => x.ArtikelIndex).HasMaxLength(Auftragsregeln.SchluesselMaxLaenge);
            p.Property(x => x.Artikelgrund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            p.Property(x => x.Zeichnungsnummer).HasMaxLength(Auftragsregeln.SchluesselMaxLaenge);
            p.Property(x => x.KundenSachnummer).HasMaxLength(Auftragsregeln.SchluesselMaxLaenge);
            p.Property(x => x.Bestellposition).HasMaxLength(Auftragsregeln.BestellpositionMaxLaenge);
            p.Property(x => x.Bezeichnung).HasMaxLength(Auftragsregeln.BezeichnungMaxLaenge).IsRequired();
            p.Property(x => x.BezeichnungEn).HasMaxLength(Auftragsregeln.BezeichnungMaxLaenge);
            p.Property(x => x.Text).HasMaxLength(Auftragsregeln.PositionstextMaxLaenge);
            p.Property(x => x.Menge).HasPrecision(18, 6);
            p.Property(x => x.Mindestabruf).HasPrecision(18, 6);
            p.Property(x => x.Einheit).HasMaxLength(8).IsRequired();
            p.Property(x => x.Preis).HasPrecision(18, 2);
            p.Property(x => x.Wert).HasPrecision(18, 2);
            p.Property(x => x.Fundpreis).HasPrecision(18, 2);
            p.Property(x => x.Preisquelle).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Preisgrund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            p.Property(x => x.Preisstand).HasColumnType("jsonb");
            p.Property(x => x.Zuschnitt).HasColumnType("jsonb");
            p.Property(x => x.Werkstoff).HasMaxLength(Auftragsregeln.AngabeMaxLaenge);
            p.Property(x => x.Oberflaeche).HasMaxLength(Auftragsregeln.AngabeMaxLaenge);
            p.Property(x => x.GewichtKg).HasPrecision(14, 6);
            p.Property(x => x.Zeugnis).HasMaxLength(Auftragsregeln.AngabeMaxLaenge);
            p.Property(x => x.Angaben).HasColumnType("jsonb");
            p.Property(x => x.Haltgrund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            p.Property(x => x.Stornogrund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            p.Property(x => x.Vereinbart).HasPrecision(18, 2);
            p.Property(x => x.VereinbartJe).HasDefaultValue(1);
            p.HatSuchspalte(x => x.Suche, "artikel", "zeichnungsnummer", "bezeichnung", "bezeichnung_en", "kunden_sachnummer", Suchspalte.OhneTrennzeichen("zeichnungsnummer"), Suchspalte.OhneTrennzeichen("kunden_sachnummer"));
        });

        modelBuilder.Entity<EinteilungEintrag>(e =>
        {
            e.ToTable("einteilung");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.PositionId, x.Nummer }).IsUnique();
            // VA06 zählt mit jedem Aufruf; mit Position und Auftrag im Index liest das die Tabelle nicht.
            e.HasIndex(x => new { x.MandantNummer, x.BestaetigterTermin }, "ix_einteilung_offen").HasFilter("NOT erledigt").HasDatabaseName("ix_einteilung_mandant_nummer_bestaetigter_termin").IncludeProperties(x => new { x.PositionId, x.AuftragId });
            // Termintreue: Dafür zählen auch die erledigten.
            e.HasIndex(x => new { x.MandantNummer, x.BestaetigterTermin }, "ix_einteilung_termin").HasDatabaseName("ix_einteilung_termin");
            e.HasOne<PositionEintrag>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Cascade);
            e.Ignore(x => x.Kurztext);
            e.Property(x => x.Menge).HasPrecision(18, 6);
            e.Property(x => x.Geliefert).HasPrecision(18, 6);
            e.Property(x => x.Berechnet).HasPrecision(18, 6);
            e.Property(x => x.ZugesagtVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            e.Property(x => x.Hinweis).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            e.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<TerminhistorieEintrag>(t =>
        {
            t.ToTable("terminhistorie");
            t.HasKey(x => x.Id);
            t.Property(x => x.Id).ValueGeneratedNever();
            t.HasIndex(x => x.EinteilungId);
            t.HasOne<EinteilungEintrag>().WithMany().HasForeignKey(x => x.EinteilungId).OnDelete(DeleteBehavior.Cascade);
            t.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            t.Property(x => x.Grund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            t.Property(x => x.Quelle).HasMaxLength(20).IsRequired();
            t.Property(x => x.Von).HasMaxLength(Auftragsregeln.NameMaxLaenge).IsRequired();
        });

        modelBuilder.Entity<TerminvorschlagEintrag>(v =>
        {
            v.ToTable("terminvorschlag");
            v.HasKey(x => x.Id);
            v.Property(x => x.Id).ValueGeneratedNever();
            v.HasIndex(x => new { x.MandantNummer, x.Rueckfrage }).IsUnique();
            v.HasIndex(x => x.AuftragId);
            v.HasOne<AuftragEintrag>().WithMany().HasForeignKey(x => x.AuftragId).OnDelete(DeleteBehavior.Cascade);
            v.Property(x => x.MandantNummer).HasMaxLength(10).IsRequired();
            v.Property(x => x.Rueckfrage).HasMaxLength(30).IsRequired();
            v.Property(x => x.Von).HasMaxLength(Auftragsregeln.NameMaxLaenge).IsRequired();
            v.Property(x => x.ErledigtVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            v.Property(x => x.Stand).HasConversion<string>().HasMaxLength(16);
            v.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<BestaetigungEintrag>(b =>
        {
            b.ToTable("bestaetigung");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.AuftragId, x.Nummer }).IsUnique();
            b.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Abbild).HasColumnType("jsonb");
            b.Property(x => x.Abweichungen).HasColumnType("jsonb");
            b.Property(x => x.Aenderungen).HasColumnType("jsonb");
            b.Property(x => x.Pruefsumme).HasMaxLength(64);
            b.Property(x => x.AusgegebenVon).HasMaxLength(Auftragsregeln.NameMaxLaenge).IsRequired();
            b.Property(x => x.FreigabeVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            b.Property(x => x.Versandweg).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Versandempfaenger).HasMaxLength(Auftragsregeln.EmpfaengerMaxLaenge);
            b.Property(x => x.VersendetVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
        });

        modelBuilder.Entity<AbweichungEintrag>(b =>
        {
            b.ToTable("abweichung");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.AuftragId, x.PositionId, x.Merkmal }).IsUnique().AreNullsDistinct(false);
            b.Ignore(x => x.Kurztext);
            b.HasOne<PositionEintrag>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Cascade);
            b.Property(x => x.Merkmal).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.LautZahl).HasPrecision(18, 6);
            b.Property(x => x.UnserZahl).HasPrecision(18, 6);
            b.Property(x => x.LautBestellung).HasMaxLength(Auftragsregeln.BedingungMaxLaenge);
            b.Property(x => x.UnserWert).HasMaxLength(Auftragsregeln.BedingungMaxLaenge);
            b.Property(x => x.Entscheidung).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Grund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            b.Property(x => x.Von).HasMaxLength(Auftragsregeln.NameMaxLaenge).IsRequired();
        });

        modelBuilder.Entity<KlaerungspunktEintrag>(k =>
        {
            k.ToTable("klaerungspunkt");
            k.HasKey(x => x.Id);
            k.Property(x => x.Id).ValueGeneratedNever();
            k.HasIndex(x => x.AuftragId);
            k.HasIndex(x => new { x.PositionId, x.Art }).IsUnique();
            k.Ignore(x => x.Kurztext);
            k.HasOne<PositionEintrag>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Cascade);
            k.Property(x => x.Art).HasConversion<string>().HasMaxLength(30);
            k.Property(x => x.Menge).HasPrecision(18, 6);
            k.Property(x => x.Vermerk).HasMaxLength(Klaerungsregel.VermerkMaxLaenge);
            k.Property(x => x.Antwort).HasMaxLength(Klaerungsregel.VermerkMaxLaenge);
            k.Property(x => x.Von).HasMaxLength(Auftragsregeln.NameMaxLaenge).IsRequired();
            k.Property(x => x.AntwortVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            k.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<AenderungsantragEintrag>(k =>
        {
            k.ToTable("aenderungsantrag");
            k.HasKey(x => x.Id);
            k.Property(x => x.Id).ValueGeneratedNever();
            k.Ignore(x => x.WartetAuf);
            k.HasIndex(x => new { x.AuftragId, x.Nummer }).IsUnique();
            k.HasIndex(x => x.AuftragId).IsUnique().HasFilter("status = 'Offen'").HasDatabaseName("ix_aenderungsantrag_offen");
            k.Property(x => x.Ausloeser).HasConversion<string>().HasMaxLength(20);
            k.Property(x => x.Grund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            k.Property(x => x.Werte).HasColumnType("jsonb");
            k.Property(x => x.Fertigungsstand).HasMaxLength(Auftragsregeln.PositionstextMaxLaenge);
            k.Property(x => x.StandVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            k.Property(x => x.Warenstand).HasMaxLength(64).IsRequired();
            k.Property(x => x.FreigabeVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            k.Property(x => x.Freigabestand).HasMaxLength(64);
            k.Property(x => x.Verwerfgrund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            k.Property(x => x.ErledigtVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            k.Property(x => x.Status).HasMaxLength(20).IsRequired();
            k.Property(x => x.Von).HasMaxLength(Auftragsregeln.NameMaxLaenge).IsRequired();
            k.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<LiefermeldungEintrag>(l =>
        {
            l.ToTable("liefermeldung");
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).ValueGeneratedNever();
            l.Ignore(x => x.Kurztext);
            l.HasIndex(x => x.AuftragId);
            l.HasIndex(x => x.EinteilungId);
            l.HasIndex(x => new { x.Quelle, x.Beleg, x.EinteilungId }).IsUnique().HasFilter("ruecknahme_am IS NULL");
            l.HasOne<EinteilungEintrag>().WithMany().HasForeignKey(x => x.EinteilungId).OnDelete(DeleteBehavior.Cascade);
            l.Property(x => x.Menge).HasPrecision(18, 6);
            l.Property(x => x.Quelle).HasMaxLength(20).IsRequired();
            l.Property(x => x.Beleg).HasMaxLength(Auftragsregeln.SchluesselMaxLaenge).IsRequired();
            l.Property(x => x.Von).HasMaxLength(Auftragsregeln.NameMaxLaenge).IsRequired();
            l.Property(x => x.Vermerk).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            l.Property(x => x.RuecknahmeVon).HasMaxLength(Auftragsregeln.NameMaxLaenge);
            l.Property(x => x.Ruecknahmegrund).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
        });

        modelBuilder.Entity<PruefzeileEintrag>(z =>
        {
            z.ToTable("pruefzeile");
            z.HasKey(x => x.Id);
            z.Property(x => x.Id).ValueGeneratedNever();
            z.Ignore(x => x.Kurztext);
            z.HasIndex(x => x.AuftragId);
            z.HasIndex(x => new { x.PositionId, x.Anlass, x.Merkmal }).IsUnique();
            z.HasOne<PositionEintrag>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Cascade);
            z.Property(x => x.Anlass).HasConversion<string>().HasMaxLength(20);
            z.Property(x => x.Merkmal).HasMaxLength(Auftragsregeln.SchluesselMaxLaenge).IsRequired();
            z.Property(x => x.Entscheidung).HasConversion<string>().HasMaxLength(20);
            z.Property(x => x.Vermerk).HasMaxLength(Auftragsregeln.GrundMaxLaenge);
            z.Property(x => x.Von).HasMaxLength(Auftragsregeln.NameMaxLaenge);
        });

        modelBuilder.Entity<EinstellungEintrag>(e =>
        {
            e.ToTable("einstellung");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.MandantNummer).IsUnique();
            e.Property(x => x.Steuersatz).HasPrecision(5, 2);
            e.Property(x => x.FreigabeProzent).HasPrecision(5, 2);
            e.Property(x => x.FreigabeFreiEuro).HasPrecision(18, 2);
            e.Ignore(x => x.Grenzen);
            e.Property(x => x.Version).IsConcurrencyToken();
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class AuftragDesignTimeFactory : IDesignTimeDbContextFactory<AuftragDbContext>
{
    public AuftragDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<AuftragDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
