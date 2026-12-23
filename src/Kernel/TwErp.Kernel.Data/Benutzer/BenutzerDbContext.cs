using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data.Benutzer;

/// <summary>
/// Benutzer der Installation (installationsweit, Anmeldename eindeutig). Identity-Felder (Hash, Stempel, Sperre)
/// liegen unter deutschen Spaltennamen; Telefon, Zwei-Faktor und E-Mail-Bestätigung werden nicht gespeichert.
/// </summary>
[Protokolliert("Benutzer", Schluessel = nameof(UserName))]
public sealed class BenutzerEintrag : IdentityUser<Guid>
{
    public string Name { get; set; } = "";

    /// <summary>Durchwahl; steht mit der E-Mail auf den Belegen der Person.</summary>
    public string? Telefon { get; set; }

    public bool Aktiv { get; set; } = true;

    /// <summary>Installationsweite Rechte: Rollen definieren, Mandanten zuordnen, alle Benutzer verwalten.</summary>
    public bool Systemverwalter { get; set; }

    /// <summary>Demobenutzer des Mandanten 900; beim Zurücksetzen des Demomandanten wiederhergestellt.</summary>
    public bool Demo { get; set; }

    public bool PasswortWechselNoetig { get; set; }

    /// <summary>SHA-256 der Ausweisnummer (Werker-Anmeldung, Paket B).</summary>
    [OhneWert]
    public string? AusweisHash { get; set; }

    [OhneWert]
    public string? PinHash { get; set; }

    [NichtProtokolliert]
    public int PinFehlversuche { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? PinGesperrtBis { get; set; }

    public string? StandardMandant { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? LetzteAnmeldung { get; set; }

    public int Version { get; set; }

    public List<BenutzerMandant> Mandanten { get; } = [];

    public List<BenutzerRolle> Rollen { get; } = [];
}

/// <summary>Zuordnung Benutzer ↔ Mandant (fachlicher Schlüssel, kein Fremdschlüssel nach <c>kern</c>).</summary>
[ProtokollTeil("Mandant", Bezeichner = nameof(MandantNummer))]
public sealed class BenutzerMandant
{
    public Guid BenutzerId { get; set; }

    public string MandantNummer { get; set; } = "";
}

/// <summary>Rolle eines Benutzers in einem Mandanten.</summary>
[ProtokollTeil("Rolle", Bezeichner = nameof(Protokollname))]
public sealed class BenutzerRolle
{
    /// <summary>„900 Kalkulator“ für das Änderungsprotokoll.</summary>
    public string Protokollname => $"{MandantNummer} {Rolle?.Name ?? RolleId.ToString()}";

    public Guid BenutzerId { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid RolleId { get; set; }

    public RolleEintrag? Rolle { get; set; }
}

/// <summary>Rolle (installationsweit, Name eindeutig). Mitgelieferte Rollen werden beim Start aus den Manifesten abgeglichen.</summary>
[Protokolliert("Rolle", Schluessel = nameof(Name))]
public sealed class RolleEintrag
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public string Beschreibung { get; set; } = "";

    public bool Mitgeliefert { get; set; }

    public int Version { get; set; }

    public List<RolleBerechtigung> Berechtigungen { get; } = [];
}

[ProtokollTeil("Berechtigung", Bezeichner = nameof(Schluessel))]
public sealed class RolleBerechtigung
{
    public Guid RolleId { get; set; }

    public string Schluessel { get; set; } = "";
}

/// <summary>Anmeldung, Fehlversuch, Sperre, Abmeldung, Passwort geändert …</summary>
public sealed class Anmeldeereignis
{
    public Guid Id { get; set; }

    public DateTimeOffset Zeit { get; set; }

    public string Art { get; set; } = "";

    public string Anmeldename { get; set; } = "";

    public Guid? BenutzerId { get; set; }

    public string? MandantNummer { get; set; }

    public Guid? TerminalId { get; set; }

    public string? Ip { get; set; }

    public bool Erfolg { get; set; }
}

/// <summary>Einstellung der Installation, z. B. der Hash des Einrichtungscodes.</summary>
public sealed class Einstellung
{
    public string Schluessel { get; set; } = "";

    public string Wert { get; set; } = "";
}

/// <summary>Benutzer, Rollen und Anmeldung im Schema <c>benutzer</c> (nicht mandanteneigen; Mandantenbezug steht in den Abfragen).</summary>
public sealed class BenutzerDbContext(DbContextOptions<BenutzerDbContext> options, DatenbankOptionen datenbank, IMandantKontext mandant)
    : ModulDbContext(options, datenbank, mandant, LogischerName), IDataProtectionKeyContext
{
    public const string LogischerName = "benutzer";

    /// <summary>Identity-Verwaltungsfelder erscheinen nicht im Protokoll; das Passwort nur als „geändert“.</summary>
    private static readonly HashSet<string> IdentityIntern = new(StringComparer.Ordinal)
    {
        nameof(BenutzerEintrag.SecurityStamp), nameof(BenutzerEintrag.ConcurrencyStamp), nameof(BenutzerEintrag.NormalizedUserName),
        nameof(BenutzerEintrag.NormalizedEmail), nameof(BenutzerEintrag.AccessFailedCount), nameof(BenutzerEintrag.LockoutEnd),
        nameof(BenutzerEintrag.LockoutEnabled), nameof(BenutzerEintrag.EmailConfirmed), nameof(BenutzerEintrag.PhoneNumberConfirmed),
        nameof(BenutzerEintrag.TwoFactorEnabled),
    };

    protected internal override bool NichtProtokolliert(IProperty eigenschaft) =>
        eigenschaft.DeclaringType.ClrType == typeof(BenutzerEintrag) && IdentityIntern.Contains(eigenschaft.Name);

    protected internal override bool OhneWert(IProperty eigenschaft) =>
        eigenschaft.DeclaringType.ClrType == typeof(BenutzerEintrag) && eigenschaft.Name == nameof(BenutzerEintrag.PasswordHash);

    public DbSet<BenutzerEintrag> Benutzer => Set<BenutzerEintrag>();

    public DbSet<BenutzerMandant> BenutzerMandanten => Set<BenutzerMandant>();

    public DbSet<BenutzerRolle> BenutzerRollen => Set<BenutzerRolle>();

    public DbSet<RolleEintrag> Rollen => Set<RolleEintrag>();

    public DbSet<Anmeldeereignis> Anmeldeereignisse => Set<Anmeldeereignis>();

    public DbSet<Einstellung> Einstellungen => Set<Einstellung>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>Das Schlüssel-Repository von Data Protection speichert synchron – nur Schlüsseleinträge.</summary>
    protected override bool SynchronErlaubt() =>
        ChangeTracker.Entries().Where(e => e.State != EntityState.Unchanged).All(e => e.Entity is DataProtectionKey);

    protected override void KonfiguriereModell(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BenutzerEintrag>(b =>
        {
            b.ToTable("benutzer");
            b.HasKey(x => x.Id);
            b.Property(x => x.UserName).HasColumnName("anmeldename").HasMaxLength(100).IsRequired();
            b.Property(x => x.NormalizedUserName).HasColumnName("anmeldename_normalisiert").HasMaxLength(100).IsRequired();
            b.HasIndex(x => x.NormalizedUserName).IsUnique();
            b.Property(x => x.Email).HasMaxLength(256);
            b.Property(x => x.Telefon).HasMaxLength(40);
            b.Property(x => x.PasswordHash).HasColumnName("passwort_hash");
            b.Property(x => x.SecurityStamp).HasColumnName("sicherheitsstempel");
            b.Property(x => x.ConcurrencyStamp).HasColumnName("aenderungsstempel").IsConcurrencyToken();
            b.Property(x => x.AccessFailedCount).HasColumnName("fehlversuche");
            b.Property(x => x.LockoutEnd).HasColumnName("gesperrt_bis");
            b.Property(x => x.LockoutEnabled).HasColumnName("sperre_moeglich");
            b.Ignore(x => x.NormalizedEmail);
            b.Ignore(x => x.EmailConfirmed);
            b.Ignore(x => x.PhoneNumber);
            b.Ignore(x => x.PhoneNumberConfirmed);
            b.Ignore(x => x.TwoFactorEnabled);
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.AusweisHash).HasMaxLength(64);
            b.HasIndex(x => x.AusweisHash).IsUnique();
            b.Property(x => x.StandardMandant).HasMaxLength(10);
            b.HasMany(x => x.Mandanten).WithOne().HasForeignKey(x => x.BenutzerId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(x => x.Rollen).WithOne().HasForeignKey(x => x.BenutzerId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BenutzerMandant>(b =>
        {
            b.ToTable("benutzer_mandant");
            b.HasKey(x => new { x.BenutzerId, x.MandantNummer });
            b.Property(x => x.MandantNummer).HasMaxLength(10);
        });

        modelBuilder.Entity<RolleEintrag>(b =>
        {
            b.ToTable("rolle");
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(100).IsRequired();
            b.HasIndex(x => x.Name).IsUnique();
            b.Property(x => x.Beschreibung).HasMaxLength(500).IsRequired();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasMany(x => x.Berechtigungen).WithOne().HasForeignKey(x => x.RolleId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RolleBerechtigung>(b =>
        {
            b.ToTable("rolle_berechtigung");
            b.HasKey(x => new { x.RolleId, x.Schluessel });
            b.Property(x => x.Schluessel).HasMaxLength(100);
        });

        modelBuilder.Entity<BenutzerRolle>(b =>
        {
            b.ToTable("benutzer_rolle");
            b.HasKey(x => new { x.BenutzerId, x.MandantNummer, x.RolleId });
            b.Property(x => x.MandantNummer).HasMaxLength(10);
            b.HasOne(x => x.Rolle).WithMany().HasForeignKey(x => x.RolleId).OnDelete(DeleteBehavior.Restrict);
        });

        // Vom UserOnlyStore verlangt: Logins (später Windows/AD: Anbieter + SID), Claims und Tokens.
        modelBuilder.Entity<IdentityUserLogin<Guid>>(b =>
        {
            b.ToTable("benutzer_login");
            b.HasKey(x => new { x.LoginProvider, x.ProviderKey });
            b.Property(x => x.LoginProvider).HasColumnName("anbieter").HasMaxLength(100);
            b.Property(x => x.ProviderKey).HasColumnName("schluessel").HasMaxLength(200);
            b.Property(x => x.ProviderDisplayName).HasColumnName("anzeigename").HasMaxLength(200);
            b.Property(x => x.UserId).HasColumnName("benutzer_id");
            b.HasOne<BenutzerEintrag>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<IdentityUserClaim<Guid>>(b =>
        {
            b.ToTable("benutzer_claim");
            b.HasKey(x => x.Id);
            b.Property(x => x.UserId).HasColumnName("benutzer_id");
            b.Property(x => x.ClaimType).HasColumnName("art");
            b.Property(x => x.ClaimValue).HasColumnName("wert");
            b.HasOne<BenutzerEintrag>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<IdentityUserToken<Guid>>(b =>
        {
            b.ToTable("benutzer_token");
            b.HasKey(x => new { x.UserId, x.LoginProvider, x.Name });
            b.Property(x => x.UserId).HasColumnName("benutzer_id");
            b.Property(x => x.LoginProvider).HasColumnName("anbieter").HasMaxLength(100);
            b.Property(x => x.Name).HasMaxLength(100);
            b.Property(x => x.Value).HasColumnName("wert");
            b.HasOne<BenutzerEintrag>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Anmeldeereignis>(b =>
        {
            b.ToTable("anmeldeereignis");
            b.HasKey(x => x.Id);
            b.Property(x => x.Art).HasMaxLength(40).IsRequired();
            b.Property(x => x.Anmeldename).HasMaxLength(100).IsRequired();
            b.Property(x => x.MandantNummer).HasMaxLength(10);
            b.Property(x => x.Ip).HasMaxLength(64);
            b.HasIndex(x => x.Zeit);
            b.HasIndex(x => x.BenutzerId);
        });

        modelBuilder.Entity<Einstellung>(b =>
        {
            b.ToTable("einstellung");
            b.HasKey(x => x.Schluessel);
            b.Property(x => x.Schluessel).HasMaxLength(100);
            b.Property(x => x.Wert).IsRequired();
        });

        modelBuilder.Entity<DataProtectionKey>(b =>
        {
            b.ToTable("schluessel");
            b.HasKey(x => x.Id);
        });
    }
}

/// <summary>Für <c>dotnet ef</c>: Modell ohne Datenbankverbindung.</summary>
internal sealed class BenutzerDesignTimeFactory : IDesignTimeDbContextFactory<BenutzerDbContext>
{
    public BenutzerDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<BenutzerDbContext>().UseNpgsql(DesignZeit.Verbindung).Options,
        new DatenbankOptionen(DesignZeit.Verbindung),
        new MandantKontext());
}
