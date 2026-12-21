using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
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

/// <summary>Daten des Kerns im Schema <c>kern</c>: Mandantenstamm und Umgebungsmarke.</summary>
public sealed class KernDbContext(DbContextOptions<KernDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, LogischerName)
{
    public const string LogischerName = "kern";

    public DbSet<MandantEintrag> Mandanten => Set<MandantEintrag>();

    public DbSet<InstallationEintrag> Installation => Set<InstallationEintrag>();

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
