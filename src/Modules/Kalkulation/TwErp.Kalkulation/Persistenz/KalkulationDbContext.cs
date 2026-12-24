using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Persistenz.Anfragen;
using TwErp.Kalkulation.Persistenz.Baugruppen;
using TwErp.Kalkulation.Persistenz.Fremdleistungen;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Vorgang.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Gespeicherte Kalkulationen im Schema <c>kalkulation</c>, je Mandant gefiltert.</summary>
internal sealed class KalkulationDbContext(DbContextOptions<KalkulationDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, KalkulationModule.Kennung)
{
    public DbSet<KalkulationEintrag> Kalkulationen => Set<KalkulationEintrag>();

    public DbSet<RichtpreisEintrag> Richtpreise => Set<RichtpreisEintrag>();

    public DbSet<SchnittwertEintrag> Schnittwerte => Set<SchnittwertEintrag>();

    public DbSet<RichtwertEintrag> Richtwerte => Set<RichtwertEintrag>();

    public DbSet<BausteinvorlageEintrag> Bausteinvorlagen => Set<BausteinvorlageEintrag>();

    public DbSet<SchemaEintrag> Schemata => Set<SchemaEintrag>();

    public DbSet<AnfrageEintrag> Anfragen => Set<AnfrageEintrag>();

    public DbSet<AnfragepositionEintrag> Anfragepositionen => Set<AnfragepositionEintrag>();

    public DbSet<FremdleistungsartEintrag> Fremdleistungsarten => Set<FremdleistungsartEintrag>();

    public DbSet<FremdleistungspreisEintrag> Fremdleistungspreise => Set<FremdleistungspreisEintrag>();

    public DbSet<ArbeitsgangfolgeEintrag> Arbeitsgangfolgen => Set<ArbeitsgangfolgeEintrag>();

    /// <summary>
    /// Freigegebene, abgelöste und gelöschte Versionen melden, damit die Aufgabe des Vertriebs gleich folgt; ebenso Änderungen an Anfragen und Positionen.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var geaendert = ChangeTracker.Entries<KalkulationEintrag>()
            .Where(e => e.State == EntityState.Modified && e.Property(k => k.Status).IsModified)
            .Select(e => (e.Entity.MandantNummer, e.Entity.Nummer)).ToList();
        // Kalkulationen einer Anfrage meldet die Anfrage; hängt eine Kalkulation neu an einer Position, entfällt ihre eigene Aufgabe.
        geaendert.AddRange(ChangeTracker.Entries<AnfragepositionEintrag>().Where(e => e.State == EntityState.Modified && e.Property(p => p.Kalkulation).IsModified && e.Entity.Kalkulation is not null)
            .Select(e => (e.Entity.MandantNummer, e.Entity.Kalkulation!.Value)));
        var anfragen = ChangeTracker.Entries<AnfrageEintrag>().Where(e => e.State is EntityState.Added or EntityState.Modified).Select(e => (e.Entity.MandantNummer, e.Entity.Nummer))
            .Concat(ChangeTracker.Entries<AnfragepositionEintrag>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).Select(e => (e.Entity.MandantNummer, Nummer: e.Entity.Anfrage)))
            .Distinct().ToList();
        // Die Aufgabe wechselt zwischen Position und Anfrage als Ziel: Dann gleicht sie sich ganz ab, nicht nur für die geänderten Nummern.
        var nachkalkulation = ChangeTracker.Entries<AnfragepositionEintrag>().Any(e => e.State == EntityState.Modified && (e.Entity.Nachkalkulation is not null || e.Property(p => p.Nachkalkulation).IsModified))
            || ChangeTracker.Entries<AnfrageEintrag>().Any(e => e.State == EntityState.Modified);
        var zeilen = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (geaendert.Count + anfragen.Count > 0 && Dienst<IAufgabenanstoss>() is { } aufgaben)
        {
            foreach (var mandant in geaendert.GroupBy(g => g.MandantNummer))
            {
                aufgaben.Anstossen(mandant.Key, Kalkulationsaufgaben.Definition.Kennung, [.. mandant.Select(g => g.Nummer.ToString(CultureInfo.InvariantCulture)).Distinct()]);
            }
            // Der Mandant eines neuen Satzes steht erst nach dem Sichern fest; er ist immer der des Kontexts.
            if (anfragen.Count > 0)
            {
                IReadOnlyCollection<string> nummern = [.. anfragen.Select(a => a.Nummer.ToString(CultureInfo.InvariantCulture)).Distinct()];
                if (nachkalkulation)
                {
                    aufgaben.Anstossen(MandantNummer, Nachkalkulationsaufgabe.Definition.Kennung, null);
                }
                foreach (var automatik in Anfrageaufgabe.Definitionen.Where(d => d != Nachkalkulationsaufgabe.Definition))
                {
                    aufgaben.Anstossen(MandantNummer, automatik.Kennung, nummern);
                }
            }
        }
        return zeilen;
    }

    /// <summary>Zahl aus dem Schnappschuss; <paramref name="feld"/> ist der JSON-Name in <see cref="Schnappschuss"/>.</summary>
    private static string Kennzahl(string feld) => $"(schnappschuss ->> '{feld}')::numeric";

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.KonfiguriereAnfragen();
        modelBuilder.KonfiguriereFremdleistungen();
        modelBuilder.KonfigurierePartnerbezug();
        modelBuilder.Entity<KalkulationEintrag>(k =>
        {
            k.ToTable("kalkulation");
            k.HasKey(x => x.Id);
            k.HasIndex(x => new { x.MandantNummer, x.Nummer, x.Versionsnummer }).IsUnique();
            // Höchstens eine Version in Arbeit und eine freigegeben, auch bei gleichzeitigen Anfragen.
            k.HasIndex(x => new { x.MandantNummer, x.Nummer }, "ix_kalkulation_in_arbeit").IsUnique().HasFilter("status = 'InArbeit'").HasDatabaseName("ix_kalkulation_in_arbeit");
            k.HasIndex(x => new { x.MandantNummer, x.Nummer }, "ix_kalkulation_freigegeben").IsUnique().HasFilter("status = 'Freigegeben'").HasDatabaseName("ix_kalkulation_freigegeben");
            k.HasIndex(x => new { x.MandantNummer, x.Artikel });
            k.Property(x => x.Versionsnummer).HasDefaultValue(1);
            k.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Versionsstatus.InArbeit).HasSentinel(Versionsstatus.InArbeit);
            k.Property(x => x.Aenderungsgrund).HasMaxLength(Versionsregeln.GrundMaxLaenge);
            k.Property(x => x.Verwerfungsgrund).HasMaxLength(Versionsregeln.GrundMaxLaenge);
            k.Property(x => x.FreigegebenVon).HasMaxLength(100);
            k.Property(x => x.Artikel).HasMaxLength(KalkulationEintrag.ArtikelMaxLaenge);
            k.Property(x => x.Zeichnungsindex).HasMaxLength(KalkulationEintrag.IndexMaxLaenge);
            k.Property(x => x.Zeichnungsnummer).HasMaxLength(KalkulationEintrag.TextMaxLaenge);
            k.Property(x => x.Kunde).HasMaxLength(KalkulationEintrag.TextMaxLaenge);
            k.Property(x => x.Staffelmengen).HasMaxLength(200).IsRequired().HasDefaultValue("");
            k.Ignore(x => x.Stand);
            k.Ignore(x => x.Kennung);
            k.Property(x => x.Bezeichnung).HasMaxLength(KalkulationEintrag.BezeichnungMaxLaenge).IsRequired();
            k.Property(x => x.FertiggewichtKg).HasPrecision(14, 6);
            k.Property(x => x.OberflaecheM2).HasPrecision(14, 6);
            k.Property(x => x.AusschussProzent).HasPrecision(7, 4);
            k.Property(x => x.Schnappschuss).HasColumnType("jsonb");
            // Kennzahlen immer gleich dem Schnappschuss: berechnete Spalten statt einer zweiten Schreibstelle.
            k.Property(x => x.HerstellkostenJeStueck).HasColumnType("numeric").HasComputedColumnSql(Kennzahl("herstellkostenJeStueck"), stored: true);
            k.Property(x => x.VerkaufspreisJeStueck).HasColumnType("numeric").HasComputedColumnSql(Kennzahl("verkaufspreisJeStueck"), stored: true);
            k.Property(x => x.PreisJePreiseinheit).HasColumnType("numeric").HasComputedColumnSql(Kennzahl("preisJePreiseinheit"), stored: true);
            k.Property(x => x.Positionswert).HasColumnType("numeric").HasComputedColumnSql(Kennzahl("positionswert"), stored: true);
            k.HatSuchspalte(x => x.Suche, "nummer::text", "bezeichnung", "artikel", "zeichnungsnummer", "kunde");
            k.Property(x => x.SchemaKennung).HasMaxLength(Schemapruefung.KennungMaxLaenge).IsRequired().HasDefaultValue(Standardschema.Kennung);
            k.Property(x => x.SchemaVersion).HasDefaultValue(1);
            k.Property(x => x.Saetze).HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb");
            k.HasIndex(x => new { x.MandantNummer, x.SchemaKennung, x.SchemaVersion });
            k.Property(x => x.Version).IsConcurrencyToken();
            k.OwnsOne(x => x.Material, m => m.ToJson("material"));
            k.HasMany(x => x.Arbeitsgaenge).WithOne().HasForeignKey(a => a.KalkulationId).OnDelete(DeleteBehavior.Cascade);
            k.HasMany(x => x.Materialpositionen).WithOne().HasForeignKey(p => p.KalkulationId).OnDelete(DeleteBehavior.Cascade);
            k.HasMany(x => x.Unterteile).WithOne().HasForeignKey(u => u.KalkulationId).OnDelete(DeleteBehavior.Cascade);
            k.HasMany(x => x.Einmalkosten).WithOne().HasForeignKey(f => f.KalkulationId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ArbeitsgangEintrag>(a =>
        {
            a.ToTable("arbeitsgang");
            a.HasKey(x => x.Id);
            a.HasIndex(x => new { x.KalkulationId, x.Position }).IsUnique();
            a.Property(x => x.Nummer).HasMaxLength(20).IsRequired();
            a.Property(x => x.Bezeichnung).HasMaxLength(200).IsRequired();
            a.Property(x => x.RuestzeitMin).HasPrecision(14, 4);
            a.Property(x => x.StueckzeitMin).HasPrecision(14, 4);
            a.Property(x => x.MaschinensatzEuro).HasPrecision(14, 4);
            a.Property(x => x.LohnsatzEuro).HasPrecision(14, 4);
            a.Property(x => x.RuestlohnsatzEuro).HasPrecision(14, 4);
            a.Property(x => x.Bedienanteil).HasPrecision(8, 4);
            a.Property(x => x.EnergieBetriebEuro).HasPrecision(14, 4);
            a.Property(x => x.EnergieBereitschaftEuro).HasPrecision(14, 4);
            a.Property(x => x.VerbrauchJeStueckEuro).HasPrecision(18, 6);
            a.Property(x => x.FremdBasis).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.FremdPreisEuro).HasPrecision(18, 6);
            a.Property(x => x.FremdMindestpreisEuro).HasPrecision(18, 6);
            a.Property(x => x.FremdTransportEuro).HasPrecision(18, 6);
            a.Property(x => x.FremdLieferant).HasMaxLength(200);
            a.Property(x => x.FremdLieferantennummer).HasMaxLength(FremdleistungspreisEintrag.NummerMaxLaenge);
            a.Property(x => x.FremdArt).HasMaxLength(FremdleistungsartEintrag.KennungMaxLaenge);
            a.Property(x => x.FremdStaffel).HasColumnType("jsonb");
            a.HasIndex(x => x.FremdArt);
            a.Property(x => x.Arbeitsplatz).HasMaxLength(Arbeitsplatzzuordnung.NummerMaxLaenge);
            a.Property(x => x.Detail).HasColumnType("jsonb");
            a.Property(x => x.Baustein).HasColumnType("jsonb");
            a.Property(x => x.Zeitbezug).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Zeitbezug.JeTeil).HasSentinel(Zeitbezug.JeTeil);
        });

        modelBuilder.Entity<UnterteilEintrag>(u =>
        {
            u.ToTable("unterteil");
            u.HasKey(x => x.Id);
            u.HasIndex(x => new { x.KalkulationId, x.Position }).IsUnique();
            u.HasIndex(x => new { x.Teilnummer, x.Teilversion });
            u.Property(x => x.Teilstatus).HasConversion<string>().HasMaxLength(20);
            u.Property(x => x.Bezeichnung).HasMaxLength(KalkulationEintrag.BezeichnungMaxLaenge).IsRequired();
            u.Property(x => x.Auftrag).HasColumnType("jsonb").IsRequired();
            u.Property(x => x.Teilschema).HasColumnType("jsonb").IsRequired();
        });

        modelBuilder.Entity<MaterialpositionEintrag>(m =>
        {
            m.ToTable("materialposition");
            m.HasKey(x => x.Id);
            m.HasIndex(x => new { x.KalkulationId, x.Position }).IsUnique();
            m.HasIndex(x => x.Artikel);
            m.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            m.Property(x => x.Bezeichnung).HasMaxLength(KalkulationEintrag.BezeichnungMaxLaenge).IsRequired();
            m.Property(x => x.Artikel).HasMaxLength(KalkulationEintrag.ArtikelMaxLaenge);
            m.Property(x => x.Werkstoff).HasMaxLength(KalkulationEintrag.ArtikelMaxLaenge);
            m.Property(x => x.Form).HasMaxLength(20);
            m.Property(x => x.Mass1).HasPrecision(12, 4);
            m.Property(x => x.Mass2).HasPrecision(12, 4);
            m.Property(x => x.Mass3).HasPrecision(12, 4);
            m.Property(x => x.Laenge).HasPrecision(12, 4);
            m.Property(x => x.Breite).HasPrecision(12, 4);
            m.Property(x => x.Endstaerke).HasPrecision(12, 4);
            m.Property(x => x.DichteGcm3).HasPrecision(10, 5);
            m.Property(x => x.MengeJeTeil).HasPrecision(18, 6);
            m.Property(x => x.VerschnittProzent).HasPrecision(9, 4);
            m.Property(x => x.Einheit).HasMaxLength(10).IsRequired();
            m.Property(x => x.PreisEuro).HasPrecision(18, 6);
            m.Property(x => x.Preisherkunft).HasConversion<string>().HasMaxLength(20);
            m.Property(x => x.KgJeZuschnitt).HasPrecision(18, 9);
            m.Property(x => x.Gewichtsweg).HasMaxLength(300);
            m.Property(x => x.Preisnachweis).HasMaxLength(Materialpreise.NachweisMaxLaenge);
            m.Property(x => x.Verschnittnachweis).HasMaxLength(Materialposition.VerschnittnachweisMaxLaenge);
        });

        modelBuilder.Entity<RichtpreisEintrag>(r =>
        {
            r.ToTable("materialrichtpreis");
            r.HasKey(x => x.Id);
            r.HasIndex(x => new { x.MandantNummer, x.Werkstoff }).IsUnique();
            r.Property(x => x.Werkstoff).HasMaxLength(KalkulationEintrag.ArtikelMaxLaenge).IsRequired();
            r.Property(x => x.PreisEuro).HasPrecision(18, 6);
            r.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<SchnittwertEintrag>(s =>
        {
            s.ToTable("schnittwert");
            s.HasKey(x => x.Id);
            s.HasIndex(x => new { x.MandantNummer, x.Werkstoffgruppe, x.Bearbeitung, x.Schneidstoff }).IsUnique();
            s.Property(x => x.Werkstoffgruppe).HasMaxLength(2).IsRequired();
            s.Property(x => x.Bearbeitung).HasMaxLength(30).IsRequired();
            s.Property(x => x.Schneidstoff).HasMaxLength(10).IsRequired();
            s.Property(x => x.VcMMin).HasPrecision(8, 2);
            s.Property(x => x.FMmU).HasPrecision(8, 4);
            s.Property(x => x.ApMm).HasPrecision(8, 3);
            s.Property(x => x.FzMm).HasPrecision(8, 4);
            s.Property(x => x.AeProzent).HasPrecision(5, 1);
            s.Property(x => x.Herkunft).HasMaxLength(20).IsRequired();
            s.Property(x => x.Hinweis).HasMaxLength(200);
            s.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<RichtwertEintrag>(r =>
        {
            r.ToTable("richtwert");
            r.HasKey(x => x.Id);
            r.HasIndex(x => new { x.MandantNummer, x.Technologie, x.Tabelle, x.Schluessel1, x.Schluessel2, x.Schluessel3, x.Schluessel4 }).IsUnique();
            r.Property(x => x.Technologie).HasMaxLength(30).IsRequired();
            r.Property(x => x.Tabelle).HasMaxLength(30).IsRequired();
            r.Property(x => x.Schluessel1).HasMaxLength(RichtwertEintrag.SchluesselMaxLaenge).IsRequired();
            r.Property(x => x.Schluessel2).HasMaxLength(RichtwertEintrag.SchluesselMaxLaenge).IsRequired();
            r.Property(x => x.Schluessel3).HasMaxLength(RichtwertEintrag.SchluesselMaxLaenge).IsRequired();
            r.Property(x => x.Schluessel4).HasMaxLength(RichtwertEintrag.SchluesselMaxLaenge).IsRequired();
            r.Property(x => x.Werte).HasColumnType("jsonb").IsRequired();
            r.Property(x => x.Herkunft).HasMaxLength(20).IsRequired();
            r.Property(x => x.Hinweis).HasMaxLength(200);
            r.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<BausteinvorlageEintrag>(b =>
        {
            b.ToTable("bausteinvorlage");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.MandantNummer, x.Name }).IsUnique();
            b.Property(x => x.Name).HasMaxLength(BausteinvorlageEintrag.NameMaxLaenge).IsRequired();
            b.Property(x => x.Elemente).HasColumnType("jsonb").IsRequired();
            b.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<SchemaEintrag>(s =>
        {
            s.ToTable("schema");
            s.HasKey(x => x.Id);
            s.HasIndex(x => new { x.MandantNummer, x.Kennung, x.SchemaVersion }).IsUnique();
            s.Property(x => x.Kennung).HasMaxLength(Schemapruefung.KennungMaxLaenge).IsRequired();
            s.Property(x => x.Bezeichnung).HasMaxLength(Schemapruefung.BezeichnungMaxLaenge).IsRequired();
            s.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            s.Property(x => x.Version).IsConcurrencyToken();
            s.Ignore(x => x.Bezugstext);
            s.HasMany(x => x.Zeilen).WithOne().HasForeignKey(z => z.SchemaId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SchemazeileEintrag>(z =>
        {
            z.ToTable("schemazeile");
            z.HasKey(x => x.Id);
            z.HasIndex(x => new { x.SchemaId, x.Position }).IsUnique();
            z.Property(x => x.Nummer).HasMaxLength(Schemapruefung.NummerMaxLaenge).IsRequired();
            z.Property(x => x.Bezeichnung).HasMaxLength(Schemapruefung.BezeichnungMaxLaenge).IsRequired();
            z.Property(x => x.Typ).HasConversion<string>().HasMaxLength(30);
            z.Property(x => x.Kostenarten).HasMaxLength(300).IsRequired();
            z.Property(x => x.Basis).HasMaxLength(300).IsRequired();
            z.Property(x => x.SatzProzent).HasPrecision(14, 4);
            z.Property(x => x.BetragEuro).HasPrecision(18, 6);
            z.Property(x => x.Bezug).HasConversion<string>().HasMaxLength(20);
            z.Property(x => x.Rolle).HasConversion<string>().HasMaxLength(30);
        });

        modelBuilder.Entity<EinmalkostenEintrag>(e =>
        {
            e.ToTable("einmalkosten");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.KalkulationId, x.Position }).IsUnique();
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Bezeichnung).HasMaxLength(200).IsRequired();
            e.Property(x => x.BetragEuro).HasPrecision(18, 6);
            e.Property(x => x.Verrechnung).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Eigentum).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Betriebsmittel).HasMaxLength(200);
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class KalkulationDesignTimeFactory : IDesignTimeDbContextFactory<KalkulationDbContext>
{
    public KalkulationDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<KalkulationDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
