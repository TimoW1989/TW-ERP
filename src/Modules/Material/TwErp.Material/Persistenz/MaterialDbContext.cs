using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Material.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Material.Persistenz;

/// <summary>Werkstoffe, Artikel mit Umrechnung, Chargen mit Bezügen und Zeugnisse im Schema <c>material</c>, je Mandant gefiltert.</summary>
internal sealed class MaterialDbContext(DbContextOptions<MaterialDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, MaterialModule.Kennung)
{
    public DbSet<WerkstoffEintrag> Werkstoffe => Set<WerkstoffEintrag>();

    public DbSet<ArtikelEintrag> Artikel => Set<ArtikelEintrag>();

    public DbSet<EinstellungEintrag> Einstellungen => Set<EinstellungEintrag>();

    public DbSet<ZuschnittvorgabeEintrag> Zuschnittvorgaben => Set<ZuschnittvorgabeEintrag>();

    public DbSet<BelegvorlageEintrag> Belegvorlagen => Set<BelegvorlageEintrag>();

    public DbSet<ChargeEintrag> Chargen => Set<ChargeEintrag>();

    public DbSet<ChargenbezugEintrag> Chargenbezuege => Set<ChargenbezugEintrag>();

    public DbSet<ZeugnisEintrag> Zeugnisse => Set<ZeugnisEintrag>();

    public DbSet<DublettenpaarEintrag> Dublettenpaare => Set<DublettenpaarEintrag>();

    public DbSet<DublettenentscheidEintrag> Dublettenentscheide => Set<DublettenentscheidEintrag>();

    /// <summary>Beim Nachziehen der Schlüssel ändert sich kein Artikel: keine Aufgaben anstoßen.</summary>
    internal bool NurDublettenschluessel { get; set; }

    /// <summary>Name des eindeutigen Index Mandant + Kunde + Zeichnung (Meldung beim gleichzeitigen Anlegen).</summary>
    internal const string Zeichnungseindeutigkeit = "ix_artikel_kunde_zeichnung";

    /// <summary>Dasselbe mit Partnernummer statt Kundenname.</summary>
    public const string PartnerZeichnungseindeutigkeit = "ix_artikel_partner_zeichnung";

    /// <summary>Partnerstamm, wenn das Modul Partner installiert ist.</summary>
    public IPartnerverzeichnis? Partnerverzeichnis => Dienst<IPartnerverzeichnis>();

    /// <summary>Geänderte Artikel melden, damit ihre Aufgabe gleich folgt; gerechnet wird im Hintergrund.</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        // Vor dem Sichern lesen: danach gelten die Einträge als unverändert. Ein Index ändert immer auch seinen Artikel (Version).
        ChangeTracker.DetectChanges();
        await Dublettenbestand.SchluesselSetzenAsync(ChangeTracker.Entries<ArtikelEintrag>(), cancellationToken);
        var geaendert = ChangeTracker.Entries<ArtikelEintrag>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => (e.Entity.MandantNummer, e.Entity.Nummer)).ToList();
        var zeilen = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (geaendert.Count > 0 && !NurDublettenschluessel && Dienst<IAufgabenanstoss>() is { } aufgaben)
        {
            foreach (var mandant in geaendert.GroupBy(g => g.MandantNummer.Length > 0 ? g.MandantNummer : MandantNummer))
            {
                aufgaben.Anstossen(mandant.Key, Freigabeaufgaben.Definition.Kennung, [.. mandant.Select(g => g.Nummer)]);
            }
        }
        return zeilen;
    }

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WerkstoffEintrag>(w =>
        {
            w.ToTable("werkstoff");
            w.HasKey(x => x.Id);
            w.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            w.Property(x => x.Nummer).HasMaxLength(Werkstoffregeln.NummerMaxLaenge).IsRequired();
            w.Property(x => x.Bezeichnung).HasMaxLength(Werkstoffregeln.BezeichnungMaxLaenge).IsRequired();
            w.Property(x => x.Kurzname).HasMaxLength(Werkstoffregeln.KurznameMaxLaenge);
            w.Property(x => x.Art).HasMaxLength(20).IsRequired();
            w.Property(x => x.DichteGcm3).HasPrecision(8, 4);
            w.Property(x => x.Zerspanungsgruppe).HasMaxLength(4);
            w.Property(x => x.Norm).HasMaxLength(Werkstoffregeln.NormMaxLaenge);
            w.Property(x => x.Werkstoffnummer).HasMaxLength(Werkstoffregeln.NummerMaxLaenge);
            w.Property(x => x.Version).IsConcurrencyToken();
            w.HasMany(x => x.Sorten).WithOne().HasForeignKey(s => s.WerkstoffId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SorteEintrag>(s =>
        {
            s.ToTable("sorte");
            s.HasKey(x => x.Id);
            s.HasIndex(x => new { x.WerkstoffId, x.Bezeichnung }).IsUnique();
            s.Property(x => x.Bezeichnung).HasMaxLength(Artikelregeln.TextMaxLaenge).IsRequired();
        });

        modelBuilder.Entity<ArtikelEintrag>(a =>
        {
            a.ToTable("artikel");
            a.HasKey(x => x.Id);
            a.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            a.Property(x => x.Nummer).HasMaxLength(Artikelregeln.NummerMaxLaenge).IsRequired();
            a.Property(x => x.Bezeichnung).HasMaxLength(Artikelregeln.BezeichnungMaxLaenge).IsRequired();
            a.Property(x => x.Art).HasMaxLength(20).IsRequired();
            a.Property(x => x.Altnummer).HasMaxLength(Artikelregeln.NummerMaxLaenge);
            a.Property(x => x.Vorlage).HasMaxLength(20);
            a.Property(x => x.Status).HasMaxLength(12).IsRequired().HasDefaultValue(nameof(Artikelstatus.Freigegeben));
            a.Property(x => x.Endstaerke).HasPrecision(12, 3);
            a.Property(x => x.Oberflaeche).HasMaxLength(12);
            a.Property(x => x.DickentoleranzMm).HasPrecision(8, 3);
            a.Property(x => x.Kantenausfuehrung).HasMaxLength(12);
            a.Property(x => x.HerstellerTeilenummer).HasMaxLength(Artikelregeln.TextMaxLaenge);
            a.Property(x => x.Hersteller).HasMaxLength(Artikelregeln.HerstellerMaxLaenge);
            a.Property(x => x.Zustand).HasMaxLength(Artikelregeln.ZustandMaxLaenge);
            a.Property(x => x.Ausfuehrung).HasMaxLength(Artikelregeln.AusfuehrungMaxLaenge);
            a.Property(x => x.Beschichtung).HasMaxLength(Artikelregeln.BeschichtungMaxLaenge);
            a.Property(x => x.Farbton).HasMaxLength(Artikelregeln.FarbtonMaxLaenge);
            a.Property(x => x.Glanzgrad).HasMaxLength(20);
            a.Property(x => x.Norm).HasMaxLength(Artikelregeln.NormMaxLaenge);
            a.Property(x => x.Dublettengrund).HasMaxLength(Dublettensuche.GrundspalteMaxLaenge);
            a.Property(x => x.Dublettenabdruck).HasMaxLength(32).IsRequired();
            // Mögliche Dubletten zu einem Artikel: teilen mindestens einen Schlüssel. Ohne fastupdate: Dessen Warteliste läse jede Suche ganz.
            a.HasIndex(x => x.Dublettenschluessel).HasMethod("gin").HasStorageParameter("fastupdate", false);
            a.HasIndex(x => new { x.MandantNummer, x.Id }).HasFilter("dubletten_offen").HasDatabaseName("ix_artikel_dubletten_offen");
            a.HasIndex(x => x.Dublettenregel);
            a.Property(x => x.Ausgangsartikel).HasMaxLength(Artikelregeln.NummerMaxLaenge);
            a.Property(x => x.StueckgewichtKg).HasPrecision(18, 9);
            a.Property(x => x.ZeichnungSchluessel).HasMaxLength(Artikelregeln.TextMaxLaenge);
            a.Property(x => x.Kunde).HasMaxLength(Vorartikelregeln.KundeMaxLaenge);
            a.Property(x => x.KundeSchluessel).HasMaxLength(Vorartikelregeln.KundeMaxLaenge);
            a.Property(x => x.KundenSachnummer).HasMaxLength(Vorartikelregeln.SachnummerMaxLaenge);
            a.Property(x => x.Sperrgrund).HasMaxLength(Artikelregeln.SperrgrundMaxLaenge);
            a.Property(x => x.WerkstoffText).HasMaxLength(Werkstofftext.MaxLaenge);
            a.Property(x => x.OberflaecheText).HasMaxLength(Vorartikelregeln.OberflaecheMaxLaenge);
            a.Property(x => x.GewichtZeichnungKg).HasPrecision(14, 6);
            a.Property(x => x.ErsetztDurch).HasMaxLength(Artikelregeln.NummerMaxLaenge);
            // Dublettenschutz: je Kunde und Zeichnung ein Artikel; ohne Kunde (null) gilt er nicht.
            // Mit Partnernummer zählt sie, sonst der Name. Ein gesperrter, ersetzter Artikel darf neben dem stehen, der gilt.
            a.Property(x => x.Partner).HasMaxLength(Partnerangabe.NummerMaxLaenge);
            a.HasIndex(x => new { x.MandantNummer, x.KundeSchluessel, x.ZeichnungSchluessel }).IsUnique().HasFilter("partner IS NULL").HasDatabaseName(Zeichnungseindeutigkeit);
            a.HasIndex(x => new { x.MandantNummer, x.Partner, x.ZeichnungSchluessel }).IsUnique()
                .HasFilter("partner IS NOT NULL AND NOT (gesperrt AND ersetzt_durch IS NOT NULL)").HasDatabaseName(PartnerZeichnungseindeutigkeit);
            // Suche nach einem Teil über beide Wege: Partnernummer oder Name, auch an schon zugeordneten Artikeln.
            a.HasIndex(x => new { x.MandantNummer, x.ZeichnungSchluessel }).HasFilter("zeichnung_schluessel IS NOT NULL");
            a.HasIndex(x => new { x.MandantNummer, x.KundeSchluessel }).HasFilter("partner IS NOT NULL");
            a.HasIndex(x => x.PartnerLauf).HasFilter("partner_lauf IS NOT NULL");
            // Liste: Reihenfolge und Zähler (auch „Gesperrte“) allein aus dem Index, ohne die breiten Zeilen zu lesen.
            a.HasIndex(x => new { x.MandantNummer, x.Status, x.Nummer, x.Id }).IncludeProperties(x => x.Gesperrt);
            a.HatSuchspalte(x => x.Suche, "nummer", "altnummer", "bezeichnung", "sorte", "farbe", "zeichnungsnummer", "kunde", "kunden_sachnummer", "hersteller_teilenummer");
            // Platten mit Standardzuschnitten lassen sich nicht löschen (409).
            a.HasOne<ArtikelEintrag>().WithMany().HasForeignKey(x => x.AusgangsartikelId).OnDelete(DeleteBehavior.NoAction);
            a.Property(x => x.Form).HasMaxLength(20).IsRequired();
            a.Property(x => x.Mass1).HasPrecision(12, 3);
            a.Property(x => x.Mass2).HasPrecision(12, 3);
            a.Property(x => x.Mass3).HasPrecision(12, 3);
            a.Property(x => x.Laenge).HasPrecision(12, 3);
            a.Property(x => x.Breite).HasPrecision(12, 3);
            a.Property(x => x.DichteGcm3).HasPrecision(8, 4);
            a.Property(x => x.Farbe).HasMaxLength(Artikelregeln.TextMaxLaenge);
            a.Property(x => x.Sorte).HasMaxLength(Artikelregeln.TextMaxLaenge);
            a.Property(x => x.Zeichnungsnummer).HasMaxLength(Artikelregeln.TextMaxLaenge);
            a.Property(x => x.Zeichnungsindex).HasMaxLength(Indexregeln.IndexMaxLaenge);
            a.HasIndex(x => x.Zeichnungsnummer);
            a.HasMany(x => x.Indizes).WithOne().HasForeignKey(i => i.ArtikelId).OnDelete(DeleteBehavior.Cascade);
            a.Property(x => x.Rezyklat).HasMaxLength(20).IsRequired();
            a.Property(x => x.Basiseinheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge).IsRequired();
            a.Property(x => x.Lagereinheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge).IsRequired();
            a.Property(x => x.Einkaufseinheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge);
            a.Property(x => x.Verkaufseinheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge);
            a.Property(x => x.Version).IsConcurrencyToken();
            // Werkstoffe, die noch an Artikeln hängen, lassen sich nicht löschen (409).
            a.HasOne<WerkstoffEintrag>().WithMany().HasForeignKey(x => x.WerkstoffId).OnDelete(DeleteBehavior.Restrict);
            a.HasMany(x => x.Einheiten).WithOne().HasForeignKey(e => e.ArtikelId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DublettenpaarEintrag>(d =>
        {
            d.ToTable("dublettenpaar");
            d.HasKey(x => new { x.ArtikelA, x.ArtikelB });
            d.HasIndex(x => x.ArtikelB);
            d.HasIndex(x => x.MandantNummer);
            d.Property(x => x.Stufe).HasConversion<string>().HasMaxLength(14);
            d.Property(x => x.Grund).HasMaxLength(200).IsRequired();
            d.HasOne<ArtikelEintrag>().WithMany().HasForeignKey(x => x.ArtikelA).OnDelete(DeleteBehavior.Cascade);
            d.HasOne<ArtikelEintrag>().WithMany().HasForeignKey(x => x.ArtikelB).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DublettenentscheidEintrag>(d =>
        {
            d.ToTable("dublettenentscheid");
            d.HasKey(x => x.Id);
            d.HasIndex(x => new { x.ArtikelA, x.ArtikelB }).IsUnique();
            d.HasIndex(x => x.ArtikelB);
            d.HasIndex(x => x.MandantNummer);
            d.Property(x => x.Paar).HasMaxLength(2 * Artikelregeln.NummerMaxLaenge + 3).IsRequired();
            d.Property(x => x.AbdruckA).HasMaxLength(32).IsRequired();
            d.Property(x => x.AbdruckB).HasMaxLength(32).IsRequired();
            d.Property(x => x.Grund).HasMaxLength(Artikelregeln.DublettengrundMaxLaenge).IsRequired();
            d.Property(x => x.EntschiedenVon).HasMaxLength(120);
            d.HasOne<ArtikelEintrag>().WithMany().HasForeignKey(x => x.ArtikelA).OnDelete(DeleteBehavior.Cascade);
            d.HasOne<ArtikelEintrag>().WithMany().HasForeignKey(x => x.ArtikelB).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BelegvorlageEintrag>(b =>
        {
            b.ToTable("belegvorlage");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.MandantNummer, x.Vorlage }).IsUnique();
            b.Property(x => x.Vorlage).HasMaxLength(20).IsRequired();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasMany(x => x.Angaben).WithOne().HasForeignKey(x => x.BelegvorlageId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<BelegangabeEintrag>(b =>
        {
            b.ToTable("belegangabe");
            b.HasKey(x => x.Id);
            // Schlüssel vergibt die Anwendung: Neue Zeilen an einer geladenen Vorlage sind sonst für EF geänderte.
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.BelegvorlageId, x.Angabe }).IsUnique();
            b.Property(x => x.Angabe).HasMaxLength(30).IsRequired();
            b.Property(x => x.Lieferantenanfrage).HasConversion<string>().HasMaxLength(12);
            b.Property(x => x.Bestellung).HasConversion<string>().HasMaxLength(12);
            b.Property(x => x.Angebot).HasConversion<string>().HasMaxLength(12);
            b.Property(x => x.Auftragsbestaetigung).HasConversion<string>().HasMaxLength(12);
            b.Property(x => x.Lieferschein).HasConversion<string>().HasMaxLength(12);
            b.Property(x => x.Rechnung).HasConversion<string>().HasMaxLength(12);
        });
        modelBuilder.Entity<EinstellungEintrag>(e =>
        {
            e.ToTable("einstellung");
            e.HasKey(x => x.MandantNummer);
            e.Property(x => x.GehobeltMinusMm).HasPrecision(8, 3);
            e.Property(x => x.GehobeltPlusMm).HasPrecision(8, 3);
            e.Property(x => x.PressblankMinusMm).HasPrecision(8, 3);
            e.Property(x => x.PressblankPlusMm).HasPrecision(8, 3);
            e.Property(x => x.PlatteDuennBisMm).HasPrecision(8, 3);
            e.Property(x => x.PlatteDuennMinusMm).HasPrecision(8, 3);
            e.Property(x => x.PlatteDuennPlusMm).HasPrecision(8, 3);
            e.Property(x => x.PlatteMittelBisMm).HasPrecision(8, 3);
            e.Property(x => x.PlatteMittelMinusMm).HasPrecision(8, 3);
            e.Property(x => x.PlatteMittelPlusMm).HasPrecision(8, 3);
            e.Property(x => x.PlatteDickMinusMm).HasPrecision(8, 3);
            e.Property(x => x.PlatteDickPlusMm).HasPrecision(8, 3);
            e.Property(x => x.LaengeBreiteNorm).HasMaxLength(Toleranzvorgaben.NormMaxLaenge);
            e.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<ZuschnittvorgabeEintrag>(z =>
        {
            z.ToTable("zuschnittvorgabe");
            z.HasKey(x => x.MandantNummer);
            z.Property(x => x.FugeMm).HasPrecision(6, 1);
            z.Property(x => x.FugeGrenzdickeMm).HasPrecision(6, 1);
            z.Property(x => x.FugeDickMm).HasPrecision(6, 1);
            z.Property(x => x.FesteFugeMm).HasPrecision(6, 1);
            z.Property(x => x.RestKurzMm).HasPrecision(6, 1);
            z.Property(x => x.RestLangMm).HasPrecision(6, 1);
            z.Property(x => x.BesaeumrandMm).HasPrecision(6, 1);
            z.Property(x => x.PressrandMm).HasPrecision(6, 1).HasDefaultValue(15m);
            z.Property(x => x.KlemmrandMm).HasPrecision(6, 1).HasDefaultValue(150m);
            z.Property(x => x.HobelzugabeMm).HasPrecision(6, 1);
            z.Property(x => x.AufmassMm).HasPrecision(6, 1);
            z.Property(x => x.TeileabstandMm).HasPrecision(6, 1);
            z.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<ArtikelIndexEintrag>(i =>
        {
            i.ToTable("artikel_index");
            i.HasKey(x => x.Id);
            i.HasIndex(x => new { x.ArtikelId, x.Index }).IsUnique();
            // „Aktuell“ steht nur einmal je Artikel (artikel.zeichnungsindex) und wird beim Laden gesetzt.
            i.Ignore(x => x.Aktuell);
            i.Property(x => x.Index).HasMaxLength(Indexregeln.IndexMaxLaenge).IsRequired();
            i.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            i.Property(x => x.Aenderungsgrund).HasMaxLength(Indexregeln.GrundMaxLaenge).IsRequired();
            i.Property(x => x.Aenderungsnotiz).HasMaxLength(Indexregeln.NotizMaxLaenge);
            i.Property(x => x.Sperrgrund).HasMaxLength(Indexregeln.GrundMaxLaenge);
        });

        modelBuilder.Entity<ArtikelEinheitEintrag>(e =>
        {
            e.ToTable("artikel_einheit");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ArtikelId, x.Einheit }).IsUnique();
            e.Property(x => x.Einheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge).IsRequired();
            e.Property(x => x.Zaehler).HasPrecision(18, 9);
            e.Property(x => x.Nenner).HasPrecision(18, 9);
            e.Property(x => x.Herkunft).HasMaxLength(10).IsRequired();
        });

        modelBuilder.Entity<ChargeEintrag>(c =>
        {
            c.ToTable("charge");
            c.HasKey(x => x.Id);
            c.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique().IncludeProperties(x => x.Id);
            c.HasIndex(x => x.ArtikelId);
            c.HatSuchspalte(x => x.Suche, "nummer", "artikel_nummer", "lieferanten_charge", "schmelze", "herkunftsbeleg");
            c.Property(x => x.Nummer).HasMaxLength(Chargenregeln.NummerMaxLaenge).IsRequired();
            c.Property(x => x.ArtikelNummer).HasMaxLength(Artikelregeln.NummerMaxLaenge).IsRequired();
            c.Property(x => x.ArtikelIndex).HasMaxLength(Indexregeln.IndexMaxLaenge);
            c.Property(x => x.Stufe).HasMaxLength(20).IsRequired();
            c.Property(x => x.Menge).HasPrecision(18, 6);
            c.Property(x => x.Einheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge).IsRequired();
            c.Property(x => x.LaengeMm).HasPrecision(12, 3);
            c.Property(x => x.BreiteMm).HasPrecision(12, 3);
            c.Property(x => x.DickeMm).HasPrecision(12, 3);
            c.Property(x => x.MasseKg).HasPrecision(18, 6);
            c.Property(x => x.MasseHerkunft).HasMaxLength(12).IsRequired();
            c.Property(x => x.MasseRechenweg).HasMaxLength(Chargenregeln.RechenwegMaxLaenge).IsRequired();
            // Ungerundet gespeichert (F8): 10 Nachkommastellen reichen für jede Mischung mit Massen ab 1 g.
            c.Property(x => x.RezyklatAnteilProzent).HasPrecision(18, 10);
            c.Property(x => x.RezyklatEingabe).HasPrecision(18, 10);
            c.Property(x => x.Lieferant).HasMaxLength(Chargenregeln.TextMaxLaenge);
            c.Property(x => x.LieferantenCharge).HasMaxLength(Chargenregeln.KurzMaxLaenge);
            c.Property(x => x.Schmelze).HasMaxLength(Chargenregeln.KurzMaxLaenge);
            c.Property(x => x.Status).HasMaxLength(12).IsRequired();
            c.Property(x => x.Sperrgrund).HasMaxLength(Chargenregeln.TextMaxLaenge);
            c.Property(x => x.Sperrbezug).HasMaxLength(Chargenregeln.TextMaxLaenge);
            c.Property(x => x.Herkunftsbeleg).HasMaxLength(Chargenregeln.TextMaxLaenge);
            c.Property(x => x.Fuehrung).HasMaxLength(Chargenregeln.TextMaxLaenge);
            c.HasIndex(x => new { x.MandantNummer, x.Fuehrung }).HasFilter("fuehrung IS NOT NULL");
            c.Property(x => x.Version).IsConcurrencyToken();
            // Artikel mit Chargen lassen sich nicht löschen (409, sperren statt löschen).
            c.HasOne<ArtikelEintrag>().WithMany().HasForeignKey(x => x.ArtikelId).OnDelete(DeleteBehavior.Restrict);
            c.HasMany(x => x.Eltern).WithOne().HasForeignKey(b => b.KindId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ChargenbezugEintrag>(b =>
        {
            b.ToTable("chargenbezug");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.KindId, x.ElternId, x.Art }).IsUnique();
            b.HasIndex(x => x.ElternId);
            b.Property(x => x.ElternNummer).HasMaxLength(Chargenregeln.NummerMaxLaenge).IsRequired();
            b.Property(x => x.Art).HasMaxLength(12).IsRequired();
            b.Property(x => x.Menge).HasPrecision(18, 6);
            b.Property(x => x.Einheit).HasMaxLength(Mengeneinheiten.KennungMaxLaenge).IsRequired();
            b.Property(x => x.MasseKg).HasPrecision(18, 6);
            b.Property(x => x.Ueberbuchungsgrund).HasMaxLength(Chargenverwendung.GrundMaxLaenge);
            // Eltern mit Kindern lassen sich nicht löschen (409); das Kind nimmt seine Bezüge mit (Cascade oben).
            b.HasOne<ChargeEintrag>().WithMany().HasForeignKey(x => x.ElternId).OnDelete(DeleteBehavior.Restrict);
            b.ToTable(t => t.HasCheckConstraint("ck_chargenbezug_kein_selbstbezug", "eltern_id <> kind_id"));
        });

        modelBuilder.Entity<ZeugnisEintrag>(z =>
        {
            z.ToTable("zeugnis");
            z.HasKey(x => x.Id);
            z.HasIndex(x => new { x.MandantNummer, x.Aussteller, x.Nummer }).IsUnique();
            z.Property(x => x.Art).HasMaxLength(14).IsRequired();
            z.Property(x => x.Nummer).HasMaxLength(Chargenregeln.KurzMaxLaenge).IsRequired();
            z.Property(x => x.Aussteller).HasMaxLength(Chargenregeln.TextMaxLaenge).IsRequired();
            z.Property(x => x.Dokument).HasMaxLength(Chargenregeln.DokumentMaxLaenge);
            z.Property(x => x.Version).IsConcurrencyToken();
            z.HasMany(x => x.Chargen).WithOne().HasForeignKey(x => x.ZeugnisId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ZeugnisChargeEintrag>(zc =>
        {
            zc.ToTable("zeugnis_charge");
            zc.HasKey(x => x.Id);
            zc.HasIndex(x => new { x.ZeugnisId, x.ChargeId }).IsUnique();
            zc.HasIndex(x => x.ChargeId);
            zc.Property(x => x.ChargeNummer).HasMaxLength(Chargenregeln.NummerMaxLaenge).IsRequired();
            zc.HasOne<ChargeEintrag>().WithMany().HasForeignKey(x => x.ChargeId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class MaterialDesignTimeFactory : IDesignTimeDbContextFactory<MaterialDbContext>
{
    public MaterialDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<MaterialDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
