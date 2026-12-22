using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TwErp.Kernel.Data.Betrieb;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data.Kern;

/// <summary>Zeile im Mandantenstamm <c>kern.mandant</c>.</summary>
[Protokolliert("Mandant", Schluessel = nameof(Nummer))]
public sealed class MandantEintrag
{
    public string Nummer { get; set; } = "";

    public string Name { get; set; } = "";

    public bool IstDemo { get; set; }

    /// <summary>Gesperrt: niemand kann sich dort anmelden oder hinwechseln, Daten bleiben erhalten.</summary>
    public bool Gesperrt { get; set; }

    public Mandant ZuMandant() => new(Nummer, Name, IstDemo, Gesperrt);
}

/// <summary>
/// Umgebungsmarke <c>kern.installation</c> (genau eine Zeile): Prod- oder Dev-Datenbank. Der Host vergleicht sie beim
/// Start mit <c>Umgebung:Kennung</c> und verweigert bei Abweichung den Start. Gesetzt wird sie nur bei der Einrichtung
/// (<c>TwErp.Host migrieren --marke-setzen</c>).
/// </summary>
public sealed class InstallationEintrag
{
    public const int EinzigeId = 1;

    public int Id { get; set; } = EinzigeId;

    public string Umgebung { get; set; } = "";

    public DateTimeOffset AngelegtAm { get; set; }

    public Guid InstallationsId { get; set; }
}

/// <summary>
/// Mandanteneigene Zähleinheit <c>kern.mengeneinheit</c> (Dimension Anzahl, kein fester Faktor; der Inhalt kommt aus der
/// Artikelumrechnung). Die Kennung überdeckt keine Katalogkennung und ist nach dem Anlegen fest.
/// </summary>
[Protokolliert("Mengeneinheit", Schluessel = nameof(Kennung))]
public sealed class MengeneinheitEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Kennung { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public bool Gesperrt { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public int Version { get; set; }
}

/// <summary>
/// Stand eines Nummernkreises <c>kern.nummernkreis</c> je Mandant, Kreis und Jahr (0 = Kreis ohne Jahr). Den Stand schreibt nur
/// der <see cref="Nummernkreisdienst"/> per Einzelanweisung (Zeilensperre); Bereich und Warnschwelle pflegt SNRO
/// (<see cref="Nummernkreispflege"/>) mit Änderungsprotokoll. Leer = Vorgabe des Moduls.
/// </summary>
[Protokolliert("Nummernkreis", Schluessel = nameof(Kreis))]
public sealed class NummernkreisEintrag : IMandantEigen
{
    public string MandantNummer { get; set; } = "";

    public string Kreis { get; set; } = "";

    public int Jahr { get; set; }

    [NichtProtokolliert]
    public long LetzterWert { get; set; }

    /// <summary>Bereich des Mandanten; null = Vorgabe aus dem Manifest.</summary>
    public long? Von { get; set; }

    public long? Bis { get; set; }

    /// <summary>Ab diesem Füllgrad (in %) warnt SNRO.</summary>
    public int WarnschwelleProzent { get; set; } = Nummern.Nummernbereiche.WarnschwelleVorgabe;

    public DateTimeOffset GeaendertAm { get; set; }

    /// <summary>Steigt mit jeder Pflege des Bereichs, nicht beim Ziehen.</summary>
    public int Version { get; set; }
}

/// <summary>Schalter einer Automatik <c>kern.automatik</c>; ohne Zeile gilt die Vorgabe des Manifests.</summary>
[Protokolliert("Automatik", Schluessel = nameof(Kennung))]
public sealed class AutomatikEintrag : IMandantEigen
{
    public string MandantNummer { get; set; } = "";

    public string Kennung { get; set; } = "";

    [AuchBeimAnlegen]
    public bool Aktiv { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>
/// Vorschlag einer Automatik <c>kern.vorschlag</c> mit Entscheidung und Endwert. Trägt selbst, wer wann entschieden hat; deshalb nicht
/// zusätzlich im Änderungsprotokoll.
/// </summary>
public sealed class VorschlagEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Automatik { get; set; } = "";

    public string Modul { get; set; } = "";

    public string Objektart { get; set; } = "";

    public string Objektschluessel { get; set; } = "";

    public string Feld { get; set; } = "";

    public string Wert { get; set; } = "";

    public string Quelle { get; set; } = "";

    public decimal? Sicherheit { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public Kernel.Automatik.Vorschlagsentscheidung Entscheidung { get; set; }

    public string? Endwert { get; set; }

    public string? EntschiedenVon { get; set; }

    public DateTimeOffset? EntschiedenAm { get; set; }
}

/// <summary>Daten des Kerns im Schema <c>kern</c>: Mandantenstamm, Umgebungsmarke, eigene Zähleinheiten, Nummernkreise, Automatiken, Updates.</summary>
public sealed class KernDbContext(DbContextOptions<KernDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, LogischerName)
{
    public const string LogischerName = "kern";

    public DbSet<MandantEintrag> Mandanten => Set<MandantEintrag>();

    public DbSet<InstallationEintrag> Installation => Set<InstallationEintrag>();

    public DbSet<MengeneinheitEintrag> Mengeneinheiten => Set<MengeneinheitEintrag>();

    public DbSet<NummernkreisEintrag> Nummernkreise => Set<NummernkreisEintrag>();

    public DbSet<AutomatikEintrag> Automatiken => Set<AutomatikEintrag>();

    public DbSet<VorschlagEintrag> Vorschlaege => Set<VorschlagEintrag>();

    public DbSet<UpdatelaufEintrag> Updatelaeufe => Set<UpdatelaufEintrag>();

    public DbSet<UpdateeinstellungEintrag> Updateeinstellungen => Set<UpdateeinstellungEintrag>();

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MandantEintrag>(m =>
        {
            m.ToTable("mandant");
            m.HasKey(x => x.Nummer);
            m.Property(x => x.Nummer).HasMaxLength(10);
            m.Property(x => x.Name).HasMaxLength(200).IsRequired();
        });
        modelBuilder.Entity<InstallationEintrag>(i =>
        {
            i.ToTable("installation", t => t.HasCheckConstraint("ck_installation_eine_zeile", "id = 1"));
            i.HasKey(x => x.Id);
            i.Property(x => x.Id).ValueGeneratedNever();
            i.Property(x => x.Umgebung).HasMaxLength(10).IsRequired();
        });
        modelBuilder.Entity<MengeneinheitEintrag>(e =>
        {
            e.ToTable("mengeneinheit");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.MandantNummer, x.Kennung }).IsUnique();
            e.Property(x => x.Kennung).HasMaxLength(global::TwErp.Kernel.Data.Kern.Mengeneinheiten.KennungMaxLaenge).IsRequired();
            e.Property(x => x.Bezeichnung).HasMaxLength(global::TwErp.Kernel.Data.Kern.Mengeneinheiten.BezeichnungMaxLaenge).IsRequired();
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        modelBuilder.Entity<NummernkreisEintrag>(n =>
        {
            n.ToTable("nummernkreis", t =>
            {
                t.HasCheckConstraint("ck_nummernkreis_wert", "letzter_wert >= 0");
                // Zweites Netz unter den Regeln von SNRO: der Bereich endet nie vor dem vergebenen Stand.
                t.HasCheckConstraint("ck_nummernkreis_bereich", "bis IS NULL OR (bis >= letzter_wert AND bis >= coalesce(von, 1))");
            });
            n.Property(x => x.WarnschwelleProzent).HasDefaultValue(Nummern.Nummernbereiche.WarnschwelleVorgabe);
            n.Property(x => x.Version).HasDefaultValue(0).IsConcurrencyToken();
            n.HasKey(x => new { x.MandantNummer, x.Kreis, x.Jahr });
            n.Property(x => x.Kreis).HasMaxLength(60);
        });
        modelBuilder.Entity<AutomatikEintrag>(a =>
        {
            a.ToTable("automatik");
            a.HasKey(x => new { x.MandantNummer, x.Kennung });
            a.Property(x => x.Kennung).HasMaxLength(Kernel.Automatik.AutomatikDefinition.KennungMaxLaenge);
            a.Property(x => x.Version).IsConcurrencyToken();
        });
        modelBuilder.Entity<VorschlagEintrag>(v =>
        {
            v.ToTable("vorschlag");
            v.HasKey(x => x.Id);
            v.Property(x => x.Automatik).HasMaxLength(Kernel.Automatik.AutomatikDefinition.KennungMaxLaenge).IsRequired();
            v.Property(x => x.Modul).HasMaxLength(30).IsRequired();
            v.Property(x => x.Objektart).HasMaxLength(50).IsRequired();
            v.Property(x => x.Objektschluessel).HasMaxLength(100).IsRequired();
            v.Property(x => x.Feld).HasMaxLength(60).IsRequired();
            v.Property(x => x.Wert).HasMaxLength(Vorschlagsspeicher.WertMaxLaenge).IsRequired();
            v.Property(x => x.Quelle).HasMaxLength(Vorschlagsspeicher.QuelleMaxLaenge).IsRequired();
            v.Property(x => x.Sicherheit).HasPrecision(4, 3);
            v.Property(x => x.Entscheidung).HasConversion<string>().HasMaxLength(12);
            v.Property(x => x.Endwert).HasMaxLength(Vorschlagsspeicher.WertMaxLaenge);
            v.Property(x => x.EntschiedenVon).HasMaxLength(100);
            // Höchstens ein offener Vorschlag je Objekt, Feld und Automatik, auch bei gleichzeitigen Läufen.
            v.HasIndex(x => new { x.MandantNummer, x.Modul, x.Objektart, x.Objektschluessel, x.Feld, x.Automatik }).IsUnique()
                .HasFilter("entscheidung = 'Offen'").HasDatabaseName("ix_vorschlag_offen");
            v.HasIndex(x => new { x.MandantNummer, x.Automatik, x.Entscheidung });
        });
        modelBuilder.Entity<UpdatelaufEintrag>(u =>
        {
            u.ToTable("updatelauf");
            u.HasKey(x => x.Id);
            u.Property(x => x.Id).ValueGeneratedNever();
            u.Property(x => x.Von).HasMaxLength(12).IsRequired();
            u.Property(x => x.Auf).HasMaxLength(12).IsRequired();
            u.Property(x => x.Anmeldename).HasMaxLength(100).IsRequired();
            u.Property(x => x.Status).HasMaxLength(20).IsRequired();
            u.Property(x => x.Grund).HasMaxLength(1000);
            u.HasIndex(x => x.AngelegtAm);
            // Eindeutig über einen festen Ausdruck: höchstens ein geplantes oder laufendes Update (Index in der Migration).
        });
        modelBuilder.Entity<UpdateeinstellungEintrag>(u =>
        {
            u.ToTable("updateeinstellung", t => t.HasCheckConstraint("ck_updateeinstellung_eine_zeile", "id = 1"));
            u.HasKey(x => x.Id);
            u.Property(x => x.Id).ValueGeneratedNever();
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung, Verbindung bei Bundles per <c>--connection</c>.</summary>
internal sealed class KernDesignTimeFactory : IDesignTimeDbContextFactory<KernDbContext>
{
    public KernDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<KernDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}

/// <summary>
/// Verbindung für Entwurfszeitwerkzeuge (<c>dotnet ef</c>, Migration-Bundles): Umgebungsvariable
/// <c>ConnectionStrings__TwErp</c>, sonst ein Platzhalter. <c>migrations add</c> öffnet keine Verbindung.
/// </summary>
public static class DesignZeit
{
    public const string Platzhalter = "Host=localhost;Database=twerp_entwurf";

    public static string Verbindung =>
        Environment.GetEnvironmentVariable("ConnectionStrings__" + DatenbankOptionen.Verbindungsname) is { Length: > 0 } v ? v : Platzhalter;
}

/// <summary>Mandanten aus <c>kern.mandant</c>.</summary>
internal sealed class MandantVerzeichnis(KernDbContext kern) : IMandantVerzeichnis
{
    public async Task<Mandant?> FindeAsync(string nummer, CancellationToken ct = default)
    {
        var eintrag = await kern.Mandanten.AsNoTracking().FirstOrDefaultAsync(m => m.Nummer == nummer, ct);
        return eintrag?.ZuMandant();
    }

    public async Task<IReadOnlyList<Mandant>> AlleAsync(CancellationToken ct = default) =>
        [.. (await kern.Mandanten.AsNoTracking().OrderBy(m => m.Nummer).ToListAsync(ct)).Select(m => m.ZuMandant())];
}
