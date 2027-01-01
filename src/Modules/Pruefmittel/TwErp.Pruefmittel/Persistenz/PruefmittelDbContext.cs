using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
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

    public DbSet<SendungEintrag> Sendungen => Set<SendungEintrag>();

    public DbSet<PositionEintrag> Positionen => Set<PositionEintrag>();

    public DbSet<AusleiheEintrag> Ausleihen => Set<AusleiheEintrag>();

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
        return await Pruefmittel.Include(p => p.Messpunkte).FirstOrDefaultAsync(p => p.Nummer == nummer, ct);
    }

    /// <summary>Sperrt die Sendung bis zum Ende der Transaktion und lädt sie danach mit ihren Positionen. Immer vor den Prüfmitteln, sonst warten zwei Buchungen aufeinander.</summary>
    public async Task<SendungEintrag?> SendungSperrenAsync(string nummer, CancellationToken ct)
    {
        var sql = "SELECT 1 FROM \"" + Schema + "\".sendung WHERE nummer = {0} AND mandant_nummer = {1} FOR UPDATE";
        await Database.ExecuteSqlRawAsync(sql, [nummer, MandantFuerFilter], ct);
        ChangeTracker.Clear();
        return await Sendungen.Include(s => s.Positionen).FirstOrDefaultAsync(s => s.Nummer == nummer, ct);
    }

    /// <summary>Sperrt mehrere Prüfmittel in fester Reihenfolge. Geladen wird danach, damit jeder Stand aus der Zeit nach der Sperre stammt.</summary>
    public async Task AlleSperrenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct)
    {
        var sql = "SELECT 1 FROM \"" + Schema + "\".pruefmittel WHERE nummer = ANY({0}) AND mandant_nummer = {1} ORDER BY id FOR UPDATE";
        await Database.ExecuteSqlRawAsync(sql, [nummern.ToArray(), MandantFuerFilter], ct);
        ChangeTracker.Clear();
    }

    /// <summary>Geänderte Prüfmittel melden, damit ihre Aufgaben gleich folgen; gerechnet wird im Hintergrund.</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var geaendert = ChangeTracker.Entries<PruefmittelEintrag>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).Select(e => (e.Entity.MandantNummer, e.Entity.Nummer)).ToList();
        var sendungen = ChangeTracker.Entries<SendungEintrag>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).Select(e => (e.Entity.MandantNummer, e.Entity.Nummer))
            .Concat(ChangeTracker.Entries<PositionEintrag>().Where(e => e.State == EntityState.Modified && e.Entity.Sendung is not null).Select(e => (e.Entity.MandantNummer, e.Entity.Sendung!.Nummer))).Distinct().ToList();
        // Ein anderer Vorlauf kann jede Aufgabe betreffen.
        var vorlauf = ChangeTracker.Entries<EinstellungEintrag>().Any(e => e.State is EntityState.Added or EntityState.Modified);
        var zeilen = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (Dienst<IAufgabenanstoss>() is { } aufgaben)
        {
            foreach (var g in geaendert.GroupBy(a => a.MandantNummer.Length > 0 ? a.MandantNummer : MandantNummer))
            {
                foreach (var d in Pruefmittelaufgaben.JePruefmittel)
                {
                    aufgaben.Anstossen(g.Key, d.Kennung, [.. g.Select(a => a.Nummer)]);
                }
            }
            foreach (var g in sendungen.GroupBy(s => s.MandantNummer.Length > 0 ? s.MandantNummer : MandantNummer))
            {
                aufgaben.Anstossen(g.Key, Ruecklaufaufgabe.Definition.Kennung, [.. g.Select(s => s.Nummer)]);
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
            p.Ignore(x => x.Plan);
            p.HasMany(x => x.Messpunkte).WithOne().HasForeignKey(m => m.PruefmittelId).OnDelete(DeleteBehavior.Cascade);
            Planfelder(p);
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
            // Zwei Tablets, ein Prüfmittel: Es gibt nur ein angefangenes Protokoll, das zweite setzt es fort.
            v.HasIndex(x => x.PruefmittelId, "ux_kalibriervorgang_in_arbeit").IsUnique().HasFilter("status = 'InArbeit'");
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
            v.Property(x => x.Sendung).HasMaxLength(Pruefmittelregeln.NummerMaxLaenge);
            v.Property(x => x.Bemerkung).HasMaxLength(Pruefmittelregeln.BemerkungMaxLaenge);
            v.Property(x => x.ErfasstVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge).IsRequired();
            v.Property(x => x.AbgeschlossenVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge);
            v.Property(x => x.Stornogrund).HasMaxLength(Pruefmittelregeln.GrundMaxLaenge);
            v.Property(x => x.StorniertVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge);
            v.Property(x => x.Regel).HasConversion<string>().HasMaxLength(20);
            v.Property(x => x.Messunsicherheit).HasPrecision(18, Kalibrierplan.Nachkommastellen);
            v.Property(x => x.Temperatur).HasPrecision(5, 2);
            v.Property(x => x.TemperaturVon).HasPrecision(5, 2);
            v.Property(x => x.TemperaturBis).HasPrecision(5, 2);
            v.Property(x => x.Feuchte).HasPrecision(5, 2);
            v.Property(x => x.FeuchteBis).HasPrecision(5, 2);
            v.Property(x => x.GeforderteNormale).HasMaxLength(Normalliste.MaxLaenge);
            v.Property(x => x.Entscheidungsgrund).HasMaxLength(Pruefmittelregeln.GrundMaxLaenge);
            v.HasMany(x => x.Messwerte).WithOne().HasForeignKey(m => m.VorgangId).OnDelete(DeleteBehavior.Cascade);
            v.HasMany(x => x.Normale).WithOne().HasForeignKey(n => n.VorgangId).OnDelete(DeleteBehavior.Cascade);
            v.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<MesswertEintrag>(m =>
        {
            m.ToTable("messwert");
            m.HasKey(x => x.Id);
            m.Property(x => x.Id).ValueGeneratedNever();
            m.HasIndex(x => new { x.VorgangId, x.Nr }).IsUnique();
            m.Property(x => x.Text).HasMaxLength(Kalibrierplan.PunkttextMaxLaenge);
            m.Property(x => x.Soll).HasPrecision(18, Kalibrierplan.Nachkommastellen);
            // Anteil je Länge (9 Stellen) mal Soll (6 Stellen): ungerundet, sonst kippt ein Urteil genau an der Grenze.
            m.Property(x => x.Grenze).HasPrecision(24, 15);
            m.Property(x => x.Vorgefunden).HasPrecision(18, Kalibrierplan.Nachkommastellen);
            m.Property(x => x.Hinterlassen).HasPrecision(18, Kalibrierplan.Nachkommastellen);
        });

        modelBuilder.Entity<VerwendetesNormalEintrag>(n =>
        {
            n.ToTable("verwendetes_normal");
            n.HasKey(x => x.Id);
            n.Property(x => x.Id).ValueGeneratedNever();
            n.HasIndex(x => new { x.VorgangId, x.Nummer }).IsUnique();
            n.Property(x => x.Nummer).HasMaxLength(Pruefmittelregeln.NummerMaxLaenge).IsRequired();
            n.Property(x => x.Bezeichnung).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge).IsRequired();
            n.Property(x => x.Typ).HasMaxLength(Pruefmittelregeln.TypMaxLaenge);
            n.Property(x => x.Seriennummer).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            n.Property(x => x.Kalibrierung).HasMaxLength(Pruefmittelregeln.NummerMaxLaenge).IsRequired();
            n.Property(x => x.Zeugnisnummer).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            n.Property(x => x.Labor).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
        });

        Messpunkte<MesspunktEintrag>(modelBuilder, "messpunkt", nameof(MesspunktEintrag.PruefmittelId));
        Messpunkte<TypmesspunktEintrag>(modelBuilder, "typmesspunkt", nameof(TypmesspunktEintrag.TypId));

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

        modelBuilder.Entity<SendungEintrag>(s =>
        {
            s.ToTable("sendung");
            s.HasKey(x => x.Id);
            s.Property(x => x.Id).ValueGeneratedNever();
            s.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            s.Ignore(x => x.Status);
            s.HasMany(x => x.Positionen).WithOne(p => p.Sendung).HasForeignKey(p => p.SendungId).OnDelete(DeleteBehavior.Cascade);
            s.Property(x => x.Nummer).HasMaxLength(Pruefmittelregeln.NummerMaxLaenge).IsRequired();
            s.Property(x => x.Labor).HasMaxLength(Pruefmittelregeln.TextMaxLaenge);
            s.Property(x => x.Anschrift).HasMaxLength(Versandregeln.AnschriftMaxLaenge);
            s.Property(x => x.Bemerkung).HasMaxLength(Pruefmittelregeln.BemerkungMaxLaenge);
            s.Property(x => x.VersendetVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge);
            s.Property(x => x.Stornogrund).HasMaxLength(Pruefmittelregeln.GrundMaxLaenge);
            s.Property(x => x.StorniertVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge);
            s.Property(x => x.ErstelltVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge).IsRequired();
            s.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<PositionEintrag>(p =>
        {
            p.ToTable("sendungsposition");
            p.HasKey(x => x.Id);
            p.Property(x => x.Id).ValueGeneratedNever();
            p.HasIndex(x => new { x.SendungId, x.PruefmittelId }).IsUnique();
            p.HasIndex(x => x.PruefmittelId);
            // Ein Prüfmittel kann nur in einem Paket liegen.
            p.HasIndex(x => x.PruefmittelId, "ux_sendungsposition_offen").IsUnique().HasFilter("stand IN ('Vorgesehen', 'Unterwegs')");
            p.HasOne<PruefmittelEintrag>().WithMany().HasForeignKey(x => x.PruefmittelId).OnDelete(DeleteBehavior.Cascade);
            p.Property(x => x.Pruefmittel).HasMaxLength(Pruefmittelregeln.NummerMaxLaenge).IsRequired();
            p.Property(x => x.Bezeichnung).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge).IsRequired();
            p.Property(x => x.Angaben).HasMaxLength(Versandregeln.AngabenMaxLaenge);
            p.Property(x => x.Weg).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Stand).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.ZurueckVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge);
            p.Property(x => x.KostenEuro).HasPrecision(10, 2);
        });

        modelBuilder.Entity<AusleiheEintrag>(a =>
        {
            a.ToTable("ausleihe");
            a.HasKey(x => x.Id);
            a.Property(x => x.Id).ValueGeneratedNever();
            a.HasIndex(x => x.PruefmittelId);
            // Zwei Tablets, ein Prüfmittel: Nur eines gibt es aus.
            a.HasIndex(x => x.PruefmittelId, "ux_ausleihe_offen").IsUnique().HasFilter("zurueck_am IS NULL");
            a.HasIndex(x => new { x.MandantNummer, x.Seit }).HasDatabaseName("ix_ausleihe_seit");
            a.HasOne<PruefmittelEintrag>().WithMany().HasForeignKey(x => x.PruefmittelId).OnDelete(DeleteBehavior.Cascade);
            a.Property(x => x.An).HasMaxLength(Pruefmittelregeln.TextMaxLaenge).IsRequired();
            a.Property(x => x.Arbeitsplatz).HasMaxLength(20);
            a.Property(x => x.AusgegebenVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge).IsRequired();
            a.Property(x => x.ZurueckVon).HasMaxLength(Pruefmittelregeln.BezeichnungMaxLaenge);
            a.Property(x => x.Rueckgabe).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<PruefmitteltypEintrag>(t =>
        {
            t.ToTable("pruefmitteltyp");
            t.HasKey(x => x.Id);
            t.Property(x => x.Id).ValueGeneratedNever();
            t.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique();
            t.Ignore(x => x.Typ);
            t.Ignore(x => x.Plan);
            t.HasMany(x => x.Messpunkte).WithOne().HasForeignKey(m => m.TypId).OnDelete(DeleteBehavior.Cascade);
            Planfelder(t);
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

    /// <summary>Vorgabe für das Messprotokoll, gleich am Prüfmittel und am Typ.</summary>
    private static void Planfelder<T>(EntityTypeBuilder<T> b)
        where T : class
    {
        b.Property<Entscheidungsregel>(nameof(PruefmittelEintrag.Regel)).HasConversion<string>().HasMaxLength(20);
        b.Property<decimal?>(nameof(PruefmittelEintrag.Messunsicherheit)).HasPrecision(18, Kalibrierplan.Nachkommastellen);
        b.Property<decimal?>(nameof(PruefmittelEintrag.TemperaturVon)).HasPrecision(5, 2);
        b.Property<decimal?>(nameof(PruefmittelEintrag.TemperaturBis)).HasPrecision(5, 2);
        b.Property<decimal?>(nameof(PruefmittelEintrag.FeuchteBis)).HasPrecision(5, 2);
        b.Property<string?>(nameof(PruefmittelEintrag.GeforderteNormale)).HasMaxLength(Normalliste.MaxLaenge);
    }

    private static void Messpunkte<T>(ModelBuilder modelBuilder, string tabelle, string kopf)
        where T : class, IPlanpunkt => modelBuilder.Entity<T>(m =>
        {
            m.ToTable(tabelle);
            m.HasKey("Id");
            m.Property<Guid>("Id").ValueGeneratedNever();
            m.HasIndex(kopf, nameof(IPlanpunkt.Nr)).IsUnique();
            m.Property(x => x.Soll).HasPrecision(18, Kalibrierplan.Nachkommastellen);
            m.Property(x => x.Grenze).HasPrecision(18, Kalibrierplan.Nachkommastellen);
            m.Property(x => x.Text).HasMaxLength(Kalibrierplan.PunkttextMaxLaenge);
        });
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class PruefmittelDesignTimeFactory : IDesignTimeDbContextFactory<PruefmittelDbContext>
{
    public PruefmittelDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<PruefmittelDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
