using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Vorgang.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Werkzeuge im Schema <c>werkzeuge</c>, je Mandant gefiltert.</summary>
internal sealed class WerkzeugeDbContext(DbContextOptions<WerkzeugeDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, WerkzeugeModule.Kennung)
{
    public DbSet<KomponenteEintrag> Komponenten => Set<KomponenteEintrag>();

    public DbSet<LagerortEintrag> Lagerorte => Set<LagerortEintrag>();

    public DbSet<BestandEintrag> Bestaende => Set<BestandEintrag>();

    public DbSet<BuchungEintrag> Buchungen => Set<BuchungEintrag>();

    public DbSet<KomplettwerkzeugEintrag> Komplettwerkzeuge => Set<KomplettwerkzeugEintrag>();

    public DbSet<WerkzeuglisteEintrag> Werkzeuglisten => Set<WerkzeuglisteEintrag>();

    public DbSet<ListenversionEintrag> Listenversionen => Set<ListenversionEintrag>();

    public DbSet<KlasseEintrag> Klassen => Set<KlasseEintrag>();

    public DbSet<EinstellungEintrag> Einstellungen => Set<EinstellungEintrag>();

    public DbSet<ExemplarEintrag> Exemplare => Set<ExemplarEintrag>();

    public DbSet<ExemplarbewegungEintrag> Exemplarbewegungen => Set<ExemplarbewegungEintrag>();

    public DbSet<MagazinEintrag> Magazine => Set<MagazinEintrag>();

    public IPartnerverzeichnis? Partnerverzeichnis => Dienst<IPartnerverzeichnis>();

    /// <summary>Sperrt die Komponente bis zum Ende der Transaktion und lädt sie danach: Buchungen auf dieselbe laufen nacheinander.</summary>
    public async Task<KomponenteEintrag?> SperrenAsync(string nummer, CancellationToken ct)
    {
        await ZeileSperrenAsync("komponente", nummer, ct);
        return await Komponenten.Include(k => k.Merkmale).FirstOrDefaultAsync(k => k.Nummer == nummer, ct);
    }

    /// <summary>Sperrt den Kopf der Werkzeugliste: Freigeben, neue Version und Sperren laufen nacheinander.</summary>
    public async Task<WerkzeuglisteEintrag?> ListeSperrenAsync(string nummer, CancellationToken ct)
    {
        await ZeileSperrenAsync("werkzeugliste", nummer, ct);
        return await Werkzeuglisten.FirstOrDefaultAsync(l => l.Nummer == nummer, ct);
    }

    /// <summary>Alles an einem Halter läuft nacheinander, auch das erste Zusammenbauen: Die Sperre gilt dem Kennzeichen, nicht der Zeile.</summary>
    public async Task<ExemplarEintrag?> HalterSperrenAsync(string kennzeichen, CancellationToken ct)
    {
        await SperrwortAsync("halter", kennzeichen, ct);
        ChangeTracker.Clear();
        return await Exemplare.Include(e => e.Teile).FirstOrDefaultAsync(e => e.Kennzeichen == kennzeichen, ct);
    }

    /// <summary>Magazine immer in derselben Reihenfolge und nach dem Halter: So tauschen zwei Werker Plätze, ohne sich gegenseitig aufzuhalten.</summary>
    public async Task MagazineSperrenAsync(IEnumerable<string?> arbeitsplaetze, CancellationToken ct)
    {
        foreach (var platz in arbeitsplaetze.OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            await SperrwortAsync("magazin", platz, ct);
        }
    }

    /// <summary>Komponenten eines Zusammenbaus, nach dem Magazin und immer in derselben Reihenfolge.</summary>
    public async Task<List<KomponenteEintrag>> KomponentenSperrenAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }
        // Schema ist fest, alle Werte sind Parameter.
        var sql = "SELECT 1 FROM \"" + Schema + "\".komponente WHERE id = ANY({0}) AND mandant_nummer = {1} ORDER BY nummer COLLATE \"C\" FOR UPDATE";
        await Database.ExecuteSqlRawAsync(sql, [ids.ToArray(), MandantFuerFilter], ct);
        return await Komponenten.Where(k => ids.Contains(k.Id)).ToListAsync(ct);
    }

    /// <summary>Dieselbe Bewegung zweimal zugleich gesendet: Die zweite wartet und findet die erste. Kommt vor allen anderen Sperren.</summary>
    public Task SchluesselSperrenAsync(Guid schluessel, CancellationToken ct) => SperrwortAsync("schluessel", schluessel.ToString("N"), ct);

    private Task<int> SperrwortAsync(string was, string schluessel, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', Schema, MandantFuerFilter, was, schluessel)}, 0))", ct);

    /// <summary>Hält Plätze beim Buchen fest, damit sie niemand gleichzeitig sperrt.</summary>
    public Task OrteFesthaltenAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) => OrteSperrenAsync(ids, "SHARE", ct);

    /// <summary>Sperrt Plätze zum Ändern: Laufende Buchungen dorthin sind danach fertig, neue warten.</summary>
    public Task OrteSperrenAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) => OrteSperrenAsync(ids, "UPDATE", ct);

    private async Task OrteSperrenAsync(IReadOnlyCollection<Guid> ids, string art, CancellationToken ct)
    {
        // Schema und Sperrart sind fest bzw. geprüft, alle Werte sind Parameter.
        var sql = "SELECT 1 FROM \"" + Schema + "\".lagerort WHERE id = ANY({0}) AND mandant_nummer = {1} ORDER BY id FOR " + art;
        await Database.ExecuteSqlRawAsync(sql, [ids.ToArray(), MandantFuerFilter], ct);
    }

    private async Task ZeileSperrenAsync(string tabelle, string nummer, CancellationToken ct)
    {
        // Schema- und Tabellenname sind fest bzw. geprüft (nur a-z, 0-9, _), alle Werte sind Parameter.
        var sql = "SELECT 1 FROM \"" + Schema + "\"." + tabelle + " WHERE nummer = {0} AND mandant_nummer = {1} FOR UPDATE";
        await Database.ExecuteSqlRawAsync(sql, [nummer, MandantFuerFilter], ct);
        ChangeTracker.Clear();
    }

    /// <summary>Komponenten mit neuem Bestand oder Meldebestand melden, damit ihre Aufgabe gleich folgt; gerechnet wird im Hintergrund.</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var geaendert = ChangeTracker.Entries<KomponenteEintrag>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).Select(e => (e.Entity.MandantNummer, e.Entity.Nummer)).ToList();
        var zeilen = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (geaendert.Count > 0 && Dienst<IAufgabenanstoss>() is { } aufgaben)
        {
            foreach (var g in geaendert.GroupBy(k => k.MandantNummer.Length > 0 ? k.MandantNummer : MandantNummer))
            {
                aufgaben.Anstossen(g.Key, Nachbestellaufgabe.Definition.Kennung, [.. g.Select(k => k.Nummer)]);
            }
        }
        return zeilen;
    }

    /// <summary>Eindeutig je Mandant: Hersteller und Bestellnummer.</summary>
    internal const string Bestellindex = "ix_komponente_bestellkennung";

    /// <summary>Eindeutig je Mandant: ein Magazinplatz, ein Halter.</summary>
    internal const string Platzindex = "ix_exemplar_magazinplatz";

    /// <summary>Entweder leer oder montiert an genau einem Ort; Bereites liegt im Lager, in der Maschine heißt auf einem Platz.</summary>
    private const string Halterort = """
        CASE WHEN zustand = 'Zerlegt' THEN komplettwerkzeug_id IS NULL AND lagerort_id IS NULL AND arbeitsplatz IS NULL AND platz IS NULL
        ELSE komplettwerkzeug_id IS NOT NULL AND (lagerort_id IS NULL) <> (platz IS NULL) AND (arbeitsplatz IS NULL) = (platz IS NULL)
        AND (zustand <> 'Bereit' OR lagerort_id IS NOT NULL) AND (zustand <> 'InMaschine' OR platz IS NOT NULL) END
        """;

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<KomponenteEintrag>(k =>
        {
            k.ToTable("komponente");
            k.HasKey(x => x.Id);
            k.Property(x => x.Id).ValueGeneratedNever();
            k.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            k.HasIndex(x => new { x.MandantNummer, x.Klasse }).HasDatabaseName("ix_komponente_klasse");
            // Dasselbe Teil gibt es einmal, auch wenn zwei es zugleich anlegen.
            k.HasIndex(x => new { x.MandantNummer, x.Bestellkennung }).IsUnique().HasFilter("bestellkennung IS NOT NULL").HasDatabaseName(Bestellindex);
            // Bestellvorschläge: nur was einen Meldebestand hat.
            k.HasIndex(x => x.MandantNummer).HasFilter("NOT gesperrt AND meldebestand IS NOT NULL AND bestand_neu + bestellt <= meldebestand").HasDatabaseName("ix_komponente_melden");
            k.HasIndex(x => new { x.MandantNummer, x.Partner }).HasFilter("partner IS NOT NULL").HasDatabaseName("ix_komponente_partner");
            k.Property(x => x.Nummer).HasMaxLength(Werkzeugregeln.NummerMaxLaenge).IsRequired();
            k.Property(x => x.Bezeichnung).HasMaxLength(Werkzeugregeln.BezeichnungMaxLaenge).IsRequired();
            k.Property(x => x.Klasse).HasMaxLength(Werkzeugregeln.KlasseMaxLaenge).IsRequired();
            k.Property(x => x.Schneidstoff).HasMaxLength(Werkzeugregeln.TextMaxLaenge);
            k.Property(x => x.Hersteller).HasMaxLength(Werkzeugregeln.TextMaxLaenge);
            k.Property(x => x.Bestellnummer).HasMaxLength(Werkzeugregeln.TextMaxLaenge);
            k.Property(x => x.Lieferant).HasMaxLength(Werkzeugregeln.TextMaxLaenge);
            k.Property(x => x.Partner).HasMaxLength(Partnerangabe.NummerMaxLaenge);
            k.Property(x => x.PreisEuro).HasPrecision(10, 2);
            k.Property(x => x.Standgroesse).HasPrecision(12, 3);
            k.Property(x => x.StandgroesseNachSchliff).HasPrecision(12, 3);
            k.Property(x => x.Bemerkung).HasMaxLength(Werkzeugregeln.BemerkungMaxLaenge);
            k.Property(x => x.Kurztext).HasMaxLength(1000);
            k.Property(x => x.ErstelltVon).HasMaxLength(Werkzeugregeln.BezeichnungMaxLaenge).IsRequired();
            k.Property(x => x.BestelltVon).HasMaxLength(Werkzeugregeln.BezeichnungMaxLaenge);
            k.Property(x => x.Version).IsConcurrencyToken();
            k.Property(x => x.Bestellkennung).HasComputedColumnSql("lower(bestellnummer || E'\\n' || coalesce(hersteller, ''))", stored: true);
            k.HatSuchspalte(x => x.Suche, "nummer", "bezeichnung", "hersteller", "bestellnummer", "schneidstoff", "kurztext");
            k.HatSuchspalte(x => x.SucheEinkauf, "nummer", "bezeichnung", "hersteller", "bestellnummer", "schneidstoff", "lieferant", "kurztext");
            k.HasMany(x => x.Merkmale).WithOne().HasForeignKey(m => m.KomponenteId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MerkmalEintrag>(m =>
        {
            m.ToTable("merkmal");
            m.HasKey(x => x.Id);
            m.Property(x => x.Id).ValueGeneratedNever();
            m.HasIndex(x => new { x.KomponenteId, x.Kuerzel }).IsUnique();
            // Suche nach Maß, z. B. alle mit Ø 12.
            m.HasIndex(x => new { x.MandantNummer, x.Kuerzel, x.Zahl }).HasFilter("zahl IS NOT NULL").HasDatabaseName("ix_merkmal_zahl");
            m.Property(x => x.Kuerzel).HasMaxLength(Werkzeugregeln.KuerzelMaxLaenge).IsRequired();
            m.Property(x => x.Zahl).HasPrecision(12, 4);
            m.Property(x => x.Text).HasMaxLength(Werkzeugregeln.TextMaxLaenge);
        });

        modelBuilder.Entity<LagerortEintrag>(l =>
        {
            l.ToTable("lagerort");
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).ValueGeneratedNever();
            l.HasIndex(x => new { x.MandantNummer, x.Pfad }).IsUnique().HasDatabaseName("ix_lagerort_pfad");
            l.HasIndex(x => x.ElternId);
            l.HasOne<LagerortEintrag>().WithMany().HasForeignKey(x => x.ElternId).OnDelete(DeleteBehavior.Restrict);
            l.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            l.Property(x => x.Bezeichnung).HasMaxLength(60).IsRequired();
            l.Property(x => x.Pfad).HasMaxLength(200).IsRequired();
            l.Property(x => x.Arbeitsplatz).HasMaxLength(20);
            l.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<BestandEintrag>(b =>
        {
            b.ToTable("bestand", t => t.HasCheckConstraint("ck_bestand_menge", "menge > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.KomponenteId, x.LagerortId, x.Zustand }).IsUnique();
            b.HasIndex(x => x.LagerortId);
            b.HasOne<KomponenteEintrag>().WithMany().HasForeignKey(x => x.KomponenteId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<LagerortEintrag>().WithMany().HasForeignKey(x => x.LagerortId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Zustand).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<BuchungEintrag>(b =>
        {
            b.ToTable("buchung");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique().HasDatabaseName("ix_buchung_schluessel");
            b.HasIndex(x => new { x.KomponenteId, x.Zeit });
            b.HasIndex(x => x.StornoZuId).IsUnique().HasFilter("storno_zu_id IS NOT NULL");
            b.HasIndex(x => x.VonLagerortId);
            b.HasIndex(x => x.NachLagerortId);
            b.HasIndex(x => x.ExemplarbewegungId).HasFilter("exemplarbewegung_id IS NOT NULL");
            // Verbrauch zu einem Beleg.
            b.HasIndex(x => new { x.MandantNummer, x.BezugModul, x.BezugObjektart, x.BezugSchluessel }).HasFilter("bezug_schluessel IS NOT NULL").HasDatabaseName("ix_buchung_bezug");
            b.HasOne<KomponenteEintrag>().WithMany().HasForeignKey(x => x.KomponenteId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<LagerortEintrag>().WithMany().HasForeignKey(x => x.VonLagerortId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<LagerortEintrag>().WithMany().HasForeignKey(x => x.NachLagerortId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<BuchungEintrag>().WithMany().HasForeignKey(x => x.StornoZuId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ExemplarbewegungEintrag>().WithMany().HasForeignKey(x => x.ExemplarbewegungId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.VonZustand).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.NachZustand).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Bemerkung).HasMaxLength(Werkzeugregeln.BemerkungMaxLaenge);
            b.Property(x => x.BezugModul).HasMaxLength(50);
            b.Property(x => x.BezugObjektart).HasMaxLength(50);
            b.Property(x => x.BezugSchluessel).HasMaxLength(100);
            b.Property(x => x.Von).HasMaxLength(Werkzeugregeln.BezeichnungMaxLaenge).IsRequired();
        });

        modelBuilder.Entity<KomplettwerkzeugEintrag>(t =>
        {
            t.ToTable("komplettwerkzeug");
            t.HasKey(x => x.Id);
            t.Property(x => x.Id).ValueGeneratedNever();
            t.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            t.Property(x => x.Nummer).HasMaxLength(Werkzeugregeln.NummerMaxLaenge).IsRequired();
            t.Property(x => x.Bezeichnung).HasMaxLength(Werkzeugregeln.BezeichnungMaxLaenge).IsRequired();
            t.Property(x => x.Klasse).HasMaxLength(Werkzeugregeln.KlasseMaxLaenge).IsRequired();
            t.Property(x => x.LaengeMm).HasPrecision(9, 3);
            t.Property(x => x.LaengeToleranzMm).HasPrecision(9, 3);
            t.Property(x => x.DurchmesserMm).HasPrecision(9, 3);
            t.Property(x => x.DurchmesserToleranzMm).HasPrecision(9, 3);
            t.Property(x => x.AuskraglaengeMm).HasPrecision(9, 3);
            t.Property(x => x.AuskraglaengeToleranzMm).HasPrecision(9, 3);
            t.Property(x => x.Standgroesse).HasPrecision(12, 3);
            t.Property(x => x.Aufnahme).HasMaxLength(Werkzeugregeln.TextMaxLaenge);
            t.Property(x => x.Bemerkung).HasMaxLength(Werkzeugregeln.BemerkungMaxLaenge);
            t.Property(x => x.ErstelltVon).HasMaxLength(Werkzeugregeln.BezeichnungMaxLaenge).IsRequired();
            t.Property(x => x.Version).IsConcurrencyToken();
            t.HatSuchspalte(x => x.Suche, "nummer", "bezeichnung", "aufnahme", "bemerkung");
            t.HasMany(x => x.Stueckliste).WithOne().HasForeignKey(z => z.KomplettwerkzeugId).OnDelete(DeleteBehavior.Cascade);
            t.HasMany(x => x.Maschinen).WithOne().HasForeignKey(z => z.KomplettwerkzeugId).OnDelete(DeleteBehavior.Cascade);
            t.HasMany(x => x.Schnittwerte).WithOne().HasForeignKey(z => z.KomplettwerkzeugId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StuecklistenEintrag>(z =>
        {
            z.ToTable("stuecklistenzeile");
            z.HasKey(x => x.Id);
            z.Property(x => x.Id).ValueGeneratedNever();
            z.HasIndex(x => new { x.KomplettwerkzeugId, x.KomponenteId }).IsUnique();
            z.HasIndex(x => x.KomponenteId);
            z.HasOne<KomponenteEintrag>().WithMany().HasForeignKey(x => x.KomponenteId).OnDelete(DeleteBehavior.Restrict);
            z.Property(x => x.Komponente).HasMaxLength(Werkzeugregeln.NummerMaxLaenge).IsRequired();
        });

        modelBuilder.Entity<MaschineEintrag>(m =>
        {
            m.ToTable("passende_maschine");
            m.HasKey(x => x.Id);
            m.Property(x => x.Id).ValueGeneratedNever();
            m.HasIndex(x => new { x.KomplettwerkzeugId, x.Arbeitsplatz }).IsUnique();
            m.HasIndex(x => new { x.MandantNummer, x.Arbeitsplatz }).HasDatabaseName("ix_passende_maschine_arbeitsplatz");
            m.Property(x => x.Arbeitsplatz).HasMaxLength(20).IsRequired();
        });

        modelBuilder.Entity<SchnittwertEintrag>(s =>
        {
            s.ToTable("schnittwert");
            s.HasKey(x => x.Id);
            s.Property(x => x.Id).ValueGeneratedNever();
            s.HasIndex(x => new { x.KomplettwerkzeugId, x.Gruppe }).IsUnique();
            s.Property(x => x.Gruppe).HasMaxLength(10).IsRequired();
            s.Property(x => x.Vc).HasPrecision(8, 2);
            s.Property(x => x.Vorschub).HasPrecision(8, 4);
        });

        modelBuilder.Entity<WerkzeuglisteEintrag>(l =>
        {
            l.ToTable("werkzeugliste");
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).ValueGeneratedNever();
            l.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            l.HasIndex(x => new { x.MandantNummer, x.Arbeitsplatz, x.Programmschluessel }).IsUnique().HasDatabaseName("ix_werkzeugliste_programm");
            l.Property(x => x.Nummer).HasMaxLength(Werkzeugregeln.NummerMaxLaenge).IsRequired();
            l.Property(x => x.Arbeitsplatz).HasMaxLength(20).IsRequired();
            l.Property(x => x.Programm).HasMaxLength(Werkzeugregeln.ProgrammMaxLaenge).IsRequired();
            l.Property(x => x.Programmschluessel).HasMaxLength(Werkzeugregeln.ProgrammMaxLaenge).IsRequired();
            l.Property(x => x.ErstelltVon).HasMaxLength(Werkzeugregeln.BezeichnungMaxLaenge).IsRequired();
            l.Property(x => x.Version).IsConcurrencyToken();
            l.HatSuchspalte(x => x.Suche, "nummer", "arbeitsplatz", "programm");
        });

        modelBuilder.Entity<ListenversionEintrag>(v =>
        {
            v.ToTable("werkzeuglistenversion");
            v.HasKey(x => x.Id);
            v.Property(x => x.Id).ValueGeneratedNever();
            v.HasIndex(x => new { x.WerkzeuglisteId, x.Versionsnummer }).IsUnique();
            v.HasIndex(x => x.WerkzeuglisteId).IsUnique().HasFilter("status = 'InArbeit'").HasDatabaseName("ix_werkzeuglistenversion_in_arbeit");
            v.HasIndex(x => new { x.MandantNummer, x.Artikel }).HasFilter("artikel IS NOT NULL").HasDatabaseName("ix_werkzeuglistenversion_artikel");
            v.HasOne<WerkzeuglisteEintrag>().WithMany().HasForeignKey(x => x.WerkzeuglisteId).OnDelete(DeleteBehavior.Cascade);
            v.Ignore(x => x.Bezeichner);
            v.Property(x => x.Nummer).HasMaxLength(Werkzeugregeln.NummerMaxLaenge).IsRequired();
            v.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            v.Property(x => x.Bezeichnung).HasMaxLength(Werkzeugregeln.BezeichnungMaxLaenge);
            v.Property(x => x.Artikel).HasMaxLength(40);
            v.Property(x => x.ArtikelIndex).HasMaxLength(20);
            v.Property(x => x.Arbeitsgang).HasMaxLength(Werkzeugregeln.ArbeitsgangMaxLaenge);
            v.Property(x => x.FreigegebenVon).HasMaxLength(Werkzeugregeln.BezeichnungMaxLaenge);
            v.Property(x => x.ErstelltVon).HasMaxLength(Werkzeugregeln.BezeichnungMaxLaenge).IsRequired();
            v.Property(x => x.Version).IsConcurrencyToken();
            v.HatSuchspalte(x => x.Suche, "bezeichnung", "artikel");
            v.HasMany(x => x.Zeilen).WithOne().HasForeignKey(z => z.ListenversionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ListenzeileEintrag>(z =>
        {
            z.ToTable("werkzeuglistenzeile", t => t.HasCheckConstraint("ck_werkzeuglistenzeile_eines", "(komplettwerkzeug IS NULL) <> (betriebsmittel IS NULL)"));
            z.HasKey(x => x.Id);
            z.Property(x => x.Id).ValueGeneratedNever();
            z.HasIndex(x => new { x.ListenversionId, x.Zeile }).IsUnique();
            z.HasIndex(x => x.KomplettwerkzeugId);
            z.HasOne<KomplettwerkzeugEintrag>().WithMany().HasForeignKey(x => x.KomplettwerkzeugId).OnDelete(DeleteBehavior.Restrict);
            z.Property(x => x.Platz).HasMaxLength(Werkzeugregeln.PlatzMaxLaenge);
            z.Property(x => x.Komplettwerkzeug).HasMaxLength(Werkzeugregeln.NummerMaxLaenge);
            z.Property(x => x.Betriebsmittel).HasMaxLength(20);
            z.Property(x => x.EingriffJeTeil).HasPrecision(10, 3);
            z.Property(x => x.Bemerkung).HasMaxLength(Werkzeugregeln.BemerkungMaxLaenge);
        });

        modelBuilder.Entity<KlasseEintrag>(k =>
        {
            k.ToTable("werkzeugklasse");
            k.HasKey(x => x.Id);
            k.Property(x => x.Id).ValueGeneratedNever();
            k.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique();
            k.Property(x => x.Schluessel).HasMaxLength(Werkzeugregeln.KlasseMaxLaenge).IsRequired();
            k.Property(x => x.Bezeichnung).HasMaxLength(Werkzeugregeln.TextMaxLaenge).IsRequired();
            k.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            k.Property(x => x.Standgroessenart).HasConversion<string>().HasMaxLength(20);
            k.Property(x => x.Standgroesse).HasPrecision(12, 3);
            k.Property(x => x.Merkmale).HasColumnType("jsonb").IsRequired();
            k.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<EinstellungEintrag>(e =>
        {
            e.ToTable("einstellung");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => x.MandantNummer).IsUnique();
            e.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<ExemplarEintrag>(e =>
        {
            e.ToTable("exemplar", t => t.HasCheckConstraint("ck_exemplar_ort", Halterort.ReplaceLineEndings(" ")));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.MandantNummer, x.Kennzeichen }).IsUnique();
            // Auf einem Platz steckt höchstens eines, auch wenn zwei es zugleich melden.
            e.HasIndex(x => new { x.MandantNummer, x.Arbeitsplatz, x.Platz }).IsUnique().HasFilter("platz IS NOT NULL").HasDatabaseName(Platzindex);
            e.HasIndex(x => x.KomplettwerkzeugId);
            e.HasIndex(x => x.LagerortId);
            e.HasOne<KomplettwerkzeugEintrag>().WithMany().HasForeignKey(x => x.KomplettwerkzeugId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LagerortEintrag>().WithMany().HasForeignKey(x => x.LagerortId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kennzeichen).HasMaxLength(Werkzeugregeln.NummerMaxLaenge).IsRequired();
            e.Property(x => x.Zustand).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Komplettwerkzeug).HasMaxLength(Werkzeugregeln.NummerMaxLaenge);
            e.Property(x => x.Arbeitsplatz).HasMaxLength(20);
            e.Property(x => x.LaengeMm).HasPrecision(9, 3);
            e.Property(x => x.RadiusMm).HasPrecision(9, 3);
            e.Property(x => x.Messquelle).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Rest).HasPrecision(12, 3);
            e.Property(x => x.Statt).HasMaxLength(Werkzeugregeln.NummerMaxLaenge);
            e.Property(x => x.StattFuer).HasMaxLength(100);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HatSuchspalte(x => x.Suche, "kennzeichen", "komplettwerkzeug");
            e.HasMany(x => x.Teile).WithOne().HasForeignKey(t => t.ExemplarId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExemplarteilEintrag>(t =>
        {
            t.ToTable("exemplarteil");
            t.HasKey(x => x.Id);
            t.Property(x => x.Id).ValueGeneratedNever();
            t.HasIndex(x => new { x.ExemplarId, x.KomponenteId }).IsUnique();
            t.HasIndex(x => x.KomponenteId);
            t.HasOne<KomponenteEintrag>().WithMany().HasForeignKey(x => x.KomponenteId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ExemplarbewegungEintrag>(b =>
        {
            b.ToTable("exemplarbewegung");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.MandantNummer, x.Schluessel }).IsUnique().HasDatabaseName("ix_exemplarbewegung_schluessel");
            b.HasIndex(x => new { x.ExemplarId, x.Stand }).IsUnique();
            b.HasIndex(x => x.StornoZuId).IsUnique().HasFilter("storno_zu_id IS NOT NULL");
            b.HasIndex(x => x.LagerortId);
            b.HasIndex(x => new { x.MandantNummer, x.Tag }).HasFilter("art = 'Bruch'").HasDatabaseName("ix_exemplarbewegung_bruch");
            b.HasOne<ExemplarEintrag>().WithMany().HasForeignKey(x => x.ExemplarId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<LagerortEintrag>().WithMany().HasForeignKey(x => x.LagerortId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ExemplarbewegungEintrag>().WithMany().HasForeignKey(x => x.StornoZuId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Komplettwerkzeug).HasMaxLength(Werkzeugregeln.NummerMaxLaenge);
            b.Property(x => x.Arbeitsplatz).HasMaxLength(20);
            b.Property(x => x.Vorher).HasColumnType("jsonb").IsRequired();
            b.Property(x => x.BezugModul).HasMaxLength(50);
            b.Property(x => x.BezugObjektart).HasMaxLength(50);
            b.Property(x => x.BezugSchluessel).HasMaxLength(100);
            b.Property(x => x.Von).HasMaxLength(Werkzeugregeln.BezeichnungMaxLaenge).IsRequired();
        });

        modelBuilder.Entity<MagazinEintrag>(m =>
        {
            m.ToTable("magazin", t => t.HasCheckConstraint("ck_magazin_plaetze", "plaetze > 0"));
            m.HasKey(x => x.Id);
            m.Property(x => x.Id).ValueGeneratedNever();
            m.HasIndex(x => new { x.MandantNummer, x.Arbeitsplatz }).IsUnique().HasDatabaseName("ix_magazin_arbeitsplatz");
            m.Property(x => x.Arbeitsplatz).HasMaxLength(20).IsRequired();
            m.Property(x => x.Version).IsConcurrencyToken();
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class WerkzeugeDesignTimeFactory : IDesignTimeDbContextFactory<WerkzeugeDbContext>
{
    public WerkzeugeDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<WerkzeugeDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
