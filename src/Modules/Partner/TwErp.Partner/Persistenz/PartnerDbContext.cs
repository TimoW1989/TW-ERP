using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

/// <summary>Geschäftspartner im Schema <c>partner</c>, je Mandant gefiltert.</summary>
internal sealed class PartnerDbContext(DbContextOptions<PartnerDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, PartnerModule.Kennung)
{
    public const string IndexNummer = "ix_partner_mandant_nummer_nummer";
    public const string IndexDebitor = "ix_partner_debitorennummer";
    public const string IndexKreditor = "ix_partner_kreditorennummer";
    public const string IndexAktiveSperre = "ix_sperre_aktiv";
    public const string IndexVorgabeadresse = "ix_adresse_vorgabe";

    public DbSet<PartnerEintrag> Partner => Set<PartnerEintrag>();

    public DbSet<RolleEintrag> Rollen => Set<RolleEintrag>();

    public DbSet<AdresseEintrag> Adressen => Set<AdresseEintrag>();

    public DbSet<AnsprechpartnerEintrag> Ansprechpartner => Set<AnsprechpartnerEintrag>();

    public DbSet<SperreEintrag> Sperren => Set<SperreEintrag>();

    public DbSet<VorgabeEintrag> Vorgaben => Set<VorgabeEintrag>();

    public DbSet<BedingungEintrag> Bedingungen => Set<BedingungEintrag>();

    public DbSet<EinstellungEintrag> Einstellungen => Set<EinstellungEintrag>();

    public DbSet<ZuordnungslaufEintrag> Zuordnungslaeufe => Set<ZuordnungslaufEintrag>();

    public DbSet<ImportlaufEintrag> Importlaeufe => Set<ImportlaufEintrag>();

    public DbSet<ImportzuordnungEintrag> Importzuordnungen => Set<ImportzuordnungEintrag>();

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.KonfiguriereUeberfuehrung();
        modelBuilder.Entity<PartnerEintrag>(p =>
        {
            p.ToTable("partner");
            p.HasKey(x => x.Id);
            p.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique().HasDatabaseName(IndexNummer);
            p.HasIndex(x => new { x.MandantNummer, x.Debitorennummer }).IsUnique().HasFilter("debitorennummer IS NOT NULL").HasDatabaseName(IndexDebitor);
            p.HasIndex(x => new { x.MandantNummer, x.Kreditorennummer }).IsUnique().HasFilter("kreditorennummer IS NOT NULL").HasDatabaseName(IndexKreditor);
            p.HasIndex(x => new { x.MandantNummer, x.UstIdNr });
            p.HasIndex(x => new { x.MandantNummer, x.Namensschluessel });
            p.Property(x => x.Nummer).HasMaxLength(Partnerregeln.SchluesselMaxLaenge).IsRequired();
            p.Property(x => x.Name).HasMaxLength(Partnerregeln.NameMaxLaenge).IsRequired();
            p.Property(x => x.Name2).HasMaxLength(Partnerregeln.NameMaxLaenge);
            p.Property(x => x.Kurzname).HasMaxLength(Partnerregeln.KurznameMaxLaenge).IsRequired();
            p.Property(x => x.Land).HasMaxLength(2).IsRequired();
            p.Property(x => x.Sprache).HasMaxLength(2);
            p.Property(x => x.Waehrung).HasMaxLength(3).IsRequired();
            p.Property(x => x.Betreuer).HasMaxLength(100);
            p.Property(x => x.Telefon).HasMaxLength(Partnerregeln.TelefonMaxLaenge);
            p.Property(x => x.EMail).HasMaxLength(Partnerregeln.KontaktMaxLaenge);
            p.Property(x => x.UstIdNr).HasMaxLength(UstIdNr.MaxLaenge);
            p.Property(x => x.Steuernummer).HasMaxLength(Partnerregeln.SteuernummerMaxLaenge);
            p.Property(x => x.Steuerfall).HasMaxLength(20);
            p.Property(x => x.Debitorennummer).HasMaxLength(Partnerregeln.BuchungsnummerMaxLaenge);
            p.Property(x => x.Kreditorennummer).HasMaxLength(Partnerregeln.BuchungsnummerMaxLaenge);
            p.Property(x => x.Bemerkung).HasMaxLength(Partnerregeln.BemerkungMaxLaenge);
            p.Property(x => x.Dublettengrund).HasMaxLength(Partnerregeln.GrundMaxLaenge);
            p.Property(x => x.ErsetztDurch).HasMaxLength(Partnerregeln.SchluesselMaxLaenge);
            p.Property(x => x.Plz).HasMaxLength(Partnerregeln.PlzMaxLaenge);
            p.Property(x => x.Ort).HasMaxLength(Partnerregeln.OrtMaxLaenge);
            p.Property(x => x.Telefonschluessel).HasMaxLength(Partnerregeln.TelefonMaxLaenge);
            p.Property(x => x.EMailDomaene).HasMaxLength(Partnerregeln.KontaktMaxLaenge);
            p.Property(x => x.Version).IsConcurrencyToken();
            p.HatSuchspalte(x => x.Suche, "nummer", "name", "name2", "kurzname", "plz", "ort", "suchbegriffe", "ortschluessel");
            p.HasMany(x => x.Rollen).WithOne().HasForeignKey(r => r.PartnerId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RolleEintrag>(r =>
        {
            r.ToTable("rolle");
            r.HasKey(x => new { x.PartnerId, x.Rolle });
            r.Property(x => x.Rolle).HasMaxLength(20);
            r.Property(x => x.Status).HasMaxLength(20).IsRequired();
            r.Property(x => x.Zahlungsbedingung).HasMaxLength(Partnerregeln.SchluesselMaxLaenge);
            r.Property(x => x.Lieferbedingung).HasMaxLength(Partnerregeln.SchluesselMaxLaenge);
            r.Property(x => x.Versandart).HasMaxLength(20);
            r.Property(x => x.Regelspediteur).HasMaxLength(Partnerregeln.SchluesselMaxLaenge);
            r.Property(x => x.UnsereKundennummer).HasMaxLength(30);
            r.Property(x => x.MindestbestellwertEuro).HasPrecision(12, 2);
            r.Property(x => x.MindestauftragswertEuro).HasPrecision(12, 2);
            r.Property(x => x.Verfahren).HasMaxLength(200);
        });

        modelBuilder.Entity<AdresseEintrag>(a =>
        {
            Teil(a, "adresse");
            a.HasIndex(x => new { x.PartnerId, x.Nummer }).IsUnique();
            a.HasIndex(x => new { x.PartnerId, x.Art }).IsUnique().HasFilter("vorgabe").HasDatabaseName(IndexVorgabeadresse);
            a.Property(x => x.Art).HasMaxLength(20).IsRequired();
            a.Property(x => x.Bezeichnung).HasMaxLength(Partnerregeln.OrtMaxLaenge);
            a.Property(x => x.Empfaenger).HasMaxLength(Partnerregeln.NameMaxLaenge);
            a.Property(x => x.Strasse).HasMaxLength(Partnerregeln.StrasseMaxLaenge);
            a.Property(x => x.Zusatz).HasMaxLength(Partnerregeln.StrasseMaxLaenge);
            a.Property(x => x.Plz).HasMaxLength(Partnerregeln.PlzMaxLaenge);
            a.Property(x => x.Ort).HasMaxLength(Partnerregeln.OrtMaxLaenge);
            a.Property(x => x.Land).HasMaxLength(2).IsRequired();
            a.Property(x => x.Anlieferzeiten).HasMaxLength(Partnerregeln.HinweisMaxLaenge);
            a.Property(x => x.Fahrerhinweis).HasMaxLength(Partnerregeln.HinweisMaxLaenge);
            a.Property(x => x.RechnungsEMail).HasMaxLength(Partnerregeln.KontaktMaxLaenge);
            a.Property(x => x.ERechnungKennung).HasMaxLength(50);
        });

        modelBuilder.Entity<AnsprechpartnerEintrag>(a =>
        {
            Teil(a, "ansprechpartner");
            a.HasIndex(x => new { x.PartnerId, x.Nummer }).IsUnique();
            a.Property(x => x.Name).HasMaxLength(Partnerregeln.NameMaxLaenge).IsRequired();
            a.Property(x => x.Aufgaben).HasMaxLength(100);
            a.Property(x => x.Telefon).HasMaxLength(Partnerregeln.TelefonMaxLaenge);
            a.Property(x => x.Mobil).HasMaxLength(Partnerregeln.TelefonMaxLaenge);
            a.Property(x => x.EMail).HasMaxLength(Partnerregeln.KontaktMaxLaenge);
            a.Property(x => x.Sprache).HasMaxLength(2);
            a.Property(x => x.VorgabeFuer).HasMaxLength(100);
            a.Property(x => x.Bemerkung).HasMaxLength(Partnerregeln.HinweisMaxLaenge);
            a.Property(x => x.Telefonschluessel).HasMaxLength(Partnerregeln.TelefonMaxLaenge);
            a.Property(x => x.Mobilschluessel).HasMaxLength(Partnerregeln.TelefonMaxLaenge);
            a.Property(x => x.EMailDomaene).HasMaxLength(Partnerregeln.KontaktMaxLaenge);
        });

        modelBuilder.Entity<SperreEintrag>(s =>
        {
            Teil(s, "sperre");
            s.HasIndex(x => new { x.PartnerId, x.Art }).IsUnique().HasFilter("aufgehoben_am IS NULL").HasDatabaseName(IndexAktiveSperre);
            s.Property(x => x.Art).HasMaxLength(20).IsRequired();
            s.Property(x => x.Sperrgrund).HasMaxLength(20).IsRequired();
            s.Property(x => x.Sperrtext).HasMaxLength(Sperrregel.TextMaxLaenge);
            s.Property(x => x.GesetztVon).HasMaxLength(100).IsRequired();
            s.Property(x => x.AufgehobenVon).HasMaxLength(100);
            s.Property(x => x.Aufhebungsgrund).HasMaxLength(Sperrregel.TextMaxLaenge);
        });

        modelBuilder.Entity<VorgabeEintrag>(v =>
        {
            Teil(v, "vorgabe");
            v.HasIndex(x => new { x.PartnerId, x.Art, x.Lieferadresse, x.Artikel, x.GueltigAb }).IsUnique().AreNullsDistinct(false);
            v.Property(x => x.Art).HasMaxLength(20).IsRequired();
            v.Property(x => x.Wert).HasMaxLength(60).IsRequired();
            v.Property(x => x.Zusatz).HasMaxLength(Domain.Vorgaben.ZusatzMaxLaenge);
            v.Property(x => x.Artikel).HasMaxLength(40);
            v.Property(x => x.Quelle).HasMaxLength(Domain.Vorgaben.QuelleMaxLaenge);
            v.Property(x => x.GeaendertVon).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<EinstellungEintrag>(e =>
        {
            e.ToTable("einstellung");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.MandantNummer).IsUnique();
            e.Property(x => x.MindestauftragswertEuro).HasPrecision(12, 2);
            e.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<BedingungEintrag>(b =>
        {
            b.ToTable("bedingung");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.MandantNummer, x.Art, x.Schluessel }).IsUnique();
            b.HasIndex(x => new { x.MandantNummer, x.Art }).IsUnique().HasFilter("vorgabe");
            b.Property(x => x.Art).HasMaxLength(20).IsRequired();
            b.Property(x => x.Schluessel).HasMaxLength(Partnerregeln.SchluesselMaxLaenge).IsRequired();
            b.Property(x => x.Bezeichnung).HasMaxLength(Partnerregeln.NameMaxLaenge).IsRequired();
            b.Property(x => x.SkontoProzent).HasPrecision(4, 2);
            b.Property(x => x.Ort).HasMaxLength(Partnerregeln.OrtMaxLaenge);
            b.Property(x => x.Belegtext).HasMaxLength(Partnerregeln.HinweisMaxLaenge);
            b.Property(x => x.BelegtextEn).HasMaxLength(Partnerregeln.HinweisMaxLaenge);
            b.Property(x => x.Version).IsConcurrencyToken();
        });
    }

    private static void Teil<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> t, string tabelle)
        where T : class, IPartnerteil
    {
        t.ToTable(tabelle);
        t.HasKey(x => x.Id);
        t.HasOne<PartnerEintrag>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Cascade);
        t.Property(x => x.PartnerNummer).HasMaxLength(Partnerregeln.SchluesselMaxLaenge).IsRequired();
        t.Property(x => x.Version).IsConcurrencyToken();
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class PartnerDesignTimeFactory : IDesignTimeDbContextFactory<PartnerDbContext>
{
    public PartnerDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<PartnerDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
