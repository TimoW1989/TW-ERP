using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Vorgang.Contracts;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>Arbeitsplätze, Gruppen, Schichtmodelle und Betriebskalender im Schema <c>ressourcen</c>, je Mandant gefiltert.</summary>
internal sealed class RessourcenDbContext(DbContextOptions<RessourcenDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, RessourcenModule.Kennung)
{
    /// <summary>Partnerstamm, wenn das Modul Partner installiert ist.</summary>
    public IPartnerverzeichnis? Partnerverzeichnis => Dienst<IPartnerverzeichnis>();

    public DbSet<ArbeitsplatzgruppeEintrag> Gruppen => Set<ArbeitsplatzgruppeEintrag>();

    public DbSet<SchichtmodellEintrag> Schichtmodelle => Set<SchichtmodellEintrag>();

    public DbSet<ArbeitsplatzEintrag> Arbeitsplaetze => Set<ArbeitsplatzEintrag>();

    public DbSet<KalendertagEintrag> Kalendertage => Set<KalendertagEintrag>();

    /// <summary>Betriebsmittel, die hier geführt werden.</summary>
    public IQueryable<BetriebsmittelEintrag> Betriebsmittel => AlleBetriebsmittel.Where(b => b.UebergebenAm == null);

    /// <summary>Auch in ein anderes Modul umgezogene: nur zum Anlegen und für alles, was Nummern vergibt.</summary>
    public DbSet<BetriebsmittelEintrag> AlleBetriebsmittel => Set<BetriebsmittelEintrag>();

    public DbSet<EnergiepreisEintrag> Energiepreise => Set<EnergiepreisEintrag>();

    public DbSet<PresszeitEintrag> Presszeiten => Set<PresszeitEintrag>();

    /// <summary>Geänderte Betriebsmittel melden, damit ihre Prüfaufgabe gleich folgt; gerechnet wird im Hintergrund.</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var geaendert = ChangeTracker.Entries<BetriebsmittelEintrag>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => (e.Entity.MandantNummer, e.Entity.Nummer)).ToList();
        var zeilen = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (geaendert.Count > 0 && Dienst<IAufgabenanstoss>() is { } aufgaben)
        {
            foreach (var mandant in geaendert.GroupBy(g => g.MandantNummer.Length > 0 ? g.MandantNummer : MandantNummer))
            {
                aufgaben.Anstossen(mandant.Key, Pruefaufgaben.Definition.Kennung, [.. mandant.Select(g => g.Nummer)]);
            }
        }
        return zeilen;
    }

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ArbeitsplatzgruppeEintrag>(g =>
        {
            g.ToTable("arbeitsplatzgruppe");
            g.HasKey(x => x.Id);
            g.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            g.Property(x => x.Nummer).HasMaxLength(Domain.ArbeitsplatzRegeln.NummerMaxLaenge).IsRequired();
            g.Property(x => x.Bezeichnung).HasMaxLength(Domain.ArbeitsplatzRegeln.BezeichnungMaxLaenge).IsRequired();
            g.Property(x => x.Technologie).HasMaxLength(Domain.Technologiezuordnung.KennungMaxLaenge);
            g.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<SchichtmodellEintrag>(s =>
        {
            s.ToTable("schichtmodell");
            s.HasKey(x => x.Id);
            s.HasIndex(x => new { x.MandantNummer, x.Name }).IsUnique();
            s.Property(x => x.Name).HasMaxLength(Domain.Schichtmodell.NameMaxLaenge).IsRequired();
            s.Property(x => x.Version).IsConcurrencyToken();
            s.OwnsMany(x => x.Schichten, d =>
            {
                d.ToJson("schichten");
                d.Property(x => x.Beginn).HasMaxLength(5);
                d.Property(x => x.Ende).HasMaxLength(5);
            });
        });

        modelBuilder.Entity<ArbeitsplatzEintrag>(a =>
        {
            a.ToTable("arbeitsplatz");
            a.HasKey(x => x.Id);
            a.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            a.Property(x => x.Nummer).HasMaxLength(Domain.ArbeitsplatzRegeln.NummerMaxLaenge).IsRequired();
            a.Property(x => x.Bezeichnung).HasMaxLength(Domain.ArbeitsplatzRegeln.BezeichnungMaxLaenge).IsRequired();
            a.Property(x => x.Kostenstelle).HasMaxLength(Domain.ArbeitsplatzRegeln.KostenstelleMaxLaenge).IsRequired();
            a.Property(x => x.Technologien).HasMaxLength(Domain.Technologiezuordnung.ListeMaxLaenge);
            a.Property(x => x.MaschinenstundensatzEuro).HasPrecision(8, 2);
            a.Property(x => x.LohnstundensatzEuro).HasPrecision(8, 2);
            a.Property(x => x.NutzungsgradProzent).HasPrecision(4, 1);
            a.Property(x => x.AntriebsleistungKw).HasPrecision(6, 1);
            a.Property(x => x.WerkzeugwechselS).HasPrecision(5, 1);
            a.Property(x => x.VerteilzeitProzent).HasPrecision(4, 1);
            a.Property(x => x.GrundruestzeitMin).HasPrecision(6, 1);
            a.Property(x => x.RuestzeitJeWerkzeugMin).HasPrecision(5, 1);
            a.Property(x => x.WerkstueckwechselS).HasPrecision(6, 1);
            a.Property(x => x.NebenzeitJeSchnittS).HasPrecision(4, 1);
            a.Property(x => x.Kalibrierfaktor).HasPrecision(4, 2);
            a.Property(x => x.HobelSpanMm).HasPrecision(4, 1);
            a.Property(x => x.PressDickeVonMm).HasPrecision(5, 1);
            a.Property(x => x.PressDickeBisMm).HasPrecision(5, 1);
            a.Property(x => x.Version).IsConcurrencyToken();
            a.OwnsMany(x => x.Energiebedarf, d =>
            {
                d.ToJson("energiebedarf");
                d.Property(x => x.Energieart).HasMaxLength(20);
                d.Property(x => x.Einheit).HasMaxLength(8);
            });
            // Gruppen und Schichtmodelle, die noch verwendet werden, lassen sich nicht löschen.
            a.HasOne<ArbeitsplatzgruppeEintrag>().WithMany().HasForeignKey(x => x.GruppeId).OnDelete(DeleteBehavior.Restrict);
            a.HasOne<SchichtmodellEintrag>().WithMany().HasForeignKey(x => x.SchichtmodellId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<KalendertagEintrag>(k =>
        {
            k.ToTable("kalendertag");
            k.HasKey(x => x.Id);
            k.HasIndex(x => new { x.MandantNummer, x.Datum }).IsUnique();
            k.Property(x => x.Bezeichnung).HasMaxLength(100).IsRequired();
            k.Property(x => x.Art).HasMaxLength(20).IsRequired();
            k.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<BetriebsmittelEintrag>(b =>
        {
            b.ToTable("betriebsmittel");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            b.HasIndex(x => new { x.MandantNummer, x.ArbeitsplatzNummer });
            b.Property(x => x.Nummer).HasMaxLength(Domain.Betriebsmittelregeln.NummerMaxLaenge).IsRequired();
            b.Property(x => x.Bezeichnung).HasMaxLength(Domain.Betriebsmittelregeln.BezeichnungMaxLaenge).IsRequired();
            b.Property(x => x.Art).HasMaxLength(20).IsRequired();
            b.Property(x => x.Status).HasMaxLength(20).IsRequired();
            b.Property(x => x.Eigentum).HasMaxLength(10).IsRequired();
            b.Property(x => x.Kunde).HasMaxLength(Domain.Betriebsmittelregeln.KundeMaxLaenge);
            b.Property(x => x.Partner).HasMaxLength(Partnerangabe.NummerMaxLaenge);
            b.HasIndex(x => new { x.MandantNummer, x.Partner }).HasFilter("partner IS NOT NULL");
            b.Property(x => x.Kundenkennzeichnung).HasMaxLength(Domain.Betriebsmittelregeln.KennzeichnungMaxLaenge);
            b.Property(x => x.ArbeitsplatzNummer).HasMaxLength(Domain.ArbeitsplatzRegeln.NummerMaxLaenge);
            b.Property(x => x.Standort).HasMaxLength(Domain.Betriebsmittelregeln.StandortMaxLaenge);
            b.Property(x => x.StandmengeWert).HasPrecision(14, 3);
            b.Property(x => x.BesaeumrandMm).HasPrecision(4, 1);
            b.Property(x => x.StandmengeEinheit).HasMaxLength(8);
            b.Property(x => x.AnschaffungswertEuro).HasPrecision(10, 2);
            b.Property(x => x.Bemerkung).HasMaxLength(Domain.Betriebsmittelregeln.BemerkungMaxLaenge);
            b.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<EnergiepreisEintrag>(e =>
        {
            e.ToTable("energiepreis");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.MandantNummer, x.Energieart, x.GueltigAb }).IsUnique();
            e.Property(x => x.Energieart).HasMaxLength(20).IsRequired();
            e.Property(x => x.EnergiepreisEuro).HasPrecision(12, 6);
            e.Property(x => x.Preismenge).HasPrecision(12, 3);
            e.Property(x => x.Preiseinheit).HasMaxLength(8).IsRequired();
            e.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<PresszeitEintrag>(z =>
        {
            z.ToTable("presszeit");
            z.HasKey(x => x.Id);
            // Überlappungen verhindert die Pflege unter einer Sperre je Mandant; der Index fängt denselben Beginn auch ohne sie ab.
            z.HasIndex(x => new { x.MandantNummer, x.Werkstoff, x.Presse, x.DickeVonMm }).IsUnique().AreNullsDistinct(false);
            z.Property(x => x.Werkstoff).HasMaxLength(Domain.Presszeitregeln.WerkstoffMaxLaenge).IsRequired();
            z.Property(x => x.Presse).HasMaxLength(Domain.ArbeitsplatzRegeln.NummerMaxLaenge);
            z.Property(x => x.DickeVonMm).HasPrecision(5, 1);
            z.Property(x => x.DickeBisMm).HasPrecision(5, 1);
            z.Property(x => x.VorbereitungMin).HasPrecision(5, 1);
            z.Property(x => x.HeizenMin).HasPrecision(5, 1);
            z.Property(x => x.HaltenMin).HasPrecision(5, 1);
            z.Property(x => x.KuehlenMin).HasPrecision(5, 1);
            z.Property(x => x.EntnahmeMin).HasPrecision(5, 1);
            z.Property(x => x.Bemerkung).HasMaxLength(Domain.Presszeitregeln.BemerkungMaxLaenge);
            z.Property(x => x.Version).IsConcurrencyToken();
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class RessourcenDesignTimeFactory : IDesignTimeDbContextFactory<RessourcenDbContext>
{
    public RessourcenDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<RessourcenDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
