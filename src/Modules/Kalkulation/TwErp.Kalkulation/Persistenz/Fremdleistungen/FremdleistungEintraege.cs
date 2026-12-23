using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Folgen;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Kernel.Data;

namespace TwErp.Kalkulation.Persistenz.Fremdleistungen;

/// <summary>
/// Fremdleistungsart des Mandanten (Tabelle <c>kalkulation.fremdleistungsart</c>), z. B. Verzinken. Die Preise dazu sind eigene Sätze mit eigener Zeilenversion.
/// Vorschlagswerte der Vorkalkulation; Einkaufskonditionen gehören später nach <c>einkauf</c>.
/// </summary>
[Protokolliert("Fremdleistung", Schluessel = nameof(Kennung))]
internal sealed class FremdleistungsartEintrag : IMandantEigen
{
    public const int KennungMaxLaenge = 20;
    public const int BezeichnungMaxLaenge = 60;
    public const int SuchbegriffeMaxLaenge = 500;

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Aus der Bezeichnung gebildet („PULVERBESCHICHTEN“), nach dem Anlegen fest: Kalkulationen und Arbeitsgangfolgen verweisen darauf.</summary>
    public string Kennung { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    /// <summary>Wörter der Zeichnung, durch Komma getrennt (<see cref="Oberflaechenerkennung"/>).</summary>
    public string Suchbegriffe { get; set; } = "";

    /// <summary>Nicht mehr wählbar; vorhandene Kalkulationen bleiben.</summary>
    public bool Gesperrt { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Preis einer Fremdleistungsart bei einem Lieferanten (Tabelle <c>kalkulation.fremdleistungspreis</c>).</summary>
[Protokolliert("Fremdleistungspreis")]
internal sealed class FremdleistungspreisEintrag : IMandantEigen
{
    public const int LieferantMaxLaenge = 200;
    public const int NummerMaxLaenge = 20;
    public const int BemerkungMaxLaenge = 200;

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Kennung der <see cref="FremdleistungsartEintrag"/>.</summary>
    [NichtProtokolliert]
    public string Art { get; set; } = "";

    [AuchBeimAnlegen]
    public string? Lieferant { get; set; }

    /// <summary>Partnernummer (fachlicher Schlüssel, T5); null = Freitext.</summary>
    public string? Lieferantennummer { get; set; }

    /// <summary>Lauf der Zuordnungsliste, der die Nummer eingetragen hat; null = von Hand gewählt.</summary>
    [NichtProtokolliert]
    public Guid? LieferantLauf { get; set; }

    [AuchBeimAnlegen]
    public Abrechnungsbasis Basis { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details), AuchBeimAnlegen]
    public decimal MindestpreisEuro { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details), AuchBeimAnlegen]
    public decimal TransportEuro { get; set; }

    public int? LieferzeitAt { get; set; }

    [AuchBeimAnlegen]
    public DateOnly Stand { get; set; }

    public DateOnly? GueltigAb { get; set; }

    public DateOnly? GueltigBis { get; set; }

    public string? Bemerkung { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<FremdleistungsstaffelEintrag> Staffel { get; } = [];

    public IReadOnlyList<Preisstufe> Stufen => [.. Staffel.OrderBy(s => s.AbMenge).Select(s => new Preisstufe(s.AbMenge, s.PreisEuro))];

    public Fremdpreis ZuDomain() => new(Id, Lieferant, Lieferantennummer, Basis, Stufen, MindestpreisEuro, TransportEuro, LieferzeitAt, Stand, GueltigAb, GueltigBis);
}

/// <summary>Preisstufe (Tabelle <c>kalkulation.fremdleistungsstaffel</c>).</summary>
[ProtokollTeil("Staffel ab", Bezeichner = nameof(AbMenge))]
internal sealed class FremdleistungsstaffelEintrag
{
    public long Id { get; set; }

    public Guid PreisId { get; set; }

    [NichtProtokolliert]
    public decimal AbMenge { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal PreisEuro { get; set; }
}

/// <summary>Arbeitsgangfolge (Tabelle <c>kalkulation.arbeitsgangfolge</c>), siehe <see cref="Folgenangabe"/>.</summary>
[Protokolliert("Arbeitsgangfolge")]
internal sealed class ArbeitsgangfolgeEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [AuchBeimAnlegen]
    public string Bezeichnung { get; set; } = "";

    /// <summary>Vorlage des Artikels, zu der die Folge vorgeschlagen wird.</summary>
    public string? Verfahren { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<ArbeitsgangfolgezeileEintrag> Zeilen { get; } = [];
}

[ProtokollTeil("Arbeitsgang", Bezeichner = nameof(Nummer))]
internal sealed class ArbeitsgangfolgezeileEintrag
{
    public long Id { get; set; }

    public Guid FolgeId { get; set; }

    public int Position { get; set; }

    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public string? Arbeitsplatz { get; set; }

    public decimal RuestzeitMin { get; set; }

    public decimal? StueckzeitMin { get; set; }

    public decimal Bedienanteil { get; set; } = 1m;

    public Zeitbezug Zeitbezug { get; set; }

    public int? TeileJeAufspannung { get; set; }

    public string? FremdArt { get; set; }

    public static ArbeitsgangfolgezeileEintrag Aus(Folgenzeile z, int position)
    {
        var fremd = Materialstamm.Leer(z.FremdArt);
        return new()
        {
            Position = position,
            Nummer = z.Nummer!.Trim(),
            Bezeichnung = z.Bezeichnung!.Trim(),
            Arbeitsplatz = fremd is null ? Materialstamm.Leer(z.Arbeitsplatz) : null,
            RuestzeitMin = fremd is null ? z.RuestzeitMin : 0m,
            StueckzeitMin = fremd is null ? z.StueckzeitMin : null,
            Bedienanteil = fremd is null ? z.Bedienanteil : 1m,
            Zeitbezug = fremd is null ? z.Zeitbezug : Zeitbezug.JeTeil,
            TeileJeAufspannung = fremd is null && z.Zeitbezug == Zeitbezug.JeAufspannung ? z.TeileJeAufspannung : null,
            FremdArt = fremd,
        };
    }

    public Folgenzeile ZuDomain() => new(Nummer, Bezeichnung, Arbeitsplatz, RuestzeitMin, StueckzeitMin, Bedienanteil, Zeitbezug, TeileJeAufspannung, FremdArt);
}

internal static class FremdleistungModell
{
    public static void KonfiguriereFremdleistungen(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FremdleistungsartEintrag>(a =>
        {
            a.ToTable("fremdleistungsart");
            a.HasKey(x => x.Id);
            // Fachlicher Schlüssel; die Preise verweisen darauf.
            a.HasAlternateKey(x => new { x.MandantNummer, x.Kennung });
            a.Property(x => x.Kennung).HasMaxLength(FremdleistungsartEintrag.KennungMaxLaenge).IsRequired();
            a.Property(x => x.Bezeichnung).HasMaxLength(FremdleistungsartEintrag.BezeichnungMaxLaenge).IsRequired();
            a.Property(x => x.Suchbegriffe).HasMaxLength(FremdleistungsartEintrag.SuchbegriffeMaxLaenge).IsRequired();
            a.Property(x => x.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<FremdleistungspreisEintrag>(p =>
        {
            p.ToTable("fremdleistungspreis");
            p.HasKey(x => x.Id);
            p.HasIndex(x => new { x.MandantNummer, x.Art });
            p.Property(x => x.Art).HasMaxLength(FremdleistungsartEintrag.KennungMaxLaenge).IsRequired();
            p.HasOne<FremdleistungsartEintrag>().WithMany().HasPrincipalKey(a => new { a.MandantNummer, a.Kennung }).HasForeignKey(x => new { x.MandantNummer, x.Art }).OnDelete(DeleteBehavior.Cascade);
            p.Property(x => x.Lieferant).HasMaxLength(FremdleistungspreisEintrag.LieferantMaxLaenge);
            p.Property(x => x.Lieferantennummer).HasMaxLength(FremdleistungspreisEintrag.NummerMaxLaenge);
            p.HasIndex(x => x.LieferantLauf).HasFilter("lieferant_lauf IS NOT NULL");
            p.Property(x => x.Basis).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.MindestpreisEuro).HasPrecision(18, 6);
            p.Property(x => x.TransportEuro).HasPrecision(18, 6);
            p.Property(x => x.Bemerkung).HasMaxLength(FremdleistungspreisEintrag.BemerkungMaxLaenge);
            p.Property(x => x.Version).IsConcurrencyToken();
            p.Ignore(x => x.Stufen);
            p.HasMany(x => x.Staffel).WithOne().HasForeignKey(s => s.PreisId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FremdleistungsstaffelEintrag>(s =>
        {
            s.ToTable("fremdleistungsstaffel");
            s.HasKey(x => x.Id);
            s.HasIndex(x => new { x.PreisId, x.AbMenge }).IsUnique();
            s.Property(x => x.AbMenge).HasPrecision(18, 6);
            s.Property(x => x.PreisEuro).HasPrecision(18, 6);
        });

        modelBuilder.Entity<ArbeitsgangfolgeEintrag>(f =>
        {
            f.ToTable("arbeitsgangfolge");
            f.HasKey(x => x.Id);
            f.HasIndex(x => new { x.MandantNummer, x.Bezeichnung }).IsUnique();
            f.Property(x => x.Bezeichnung).HasMaxLength(Folgenregeln.BezeichnungMaxLaenge).IsRequired();
            f.Property(x => x.Verfahren).HasMaxLength(20);
            f.Property(x => x.Version).IsConcurrencyToken();
            f.HasMany(x => x.Zeilen).WithOne().HasForeignKey(z => z.FolgeId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ArbeitsgangfolgezeileEintrag>(z =>
        {
            z.ToTable("arbeitsgangfolgezeile");
            z.HasKey(x => x.Id);
            z.HasIndex(x => new { x.FolgeId, x.Position }).IsUnique();
            z.Property(x => x.Nummer).HasMaxLength(20).IsRequired();
            z.Property(x => x.Bezeichnung).HasMaxLength(200).IsRequired();
            z.Property(x => x.Arbeitsplatz).HasMaxLength(Arbeitsplatzzuordnung.NummerMaxLaenge);
            z.Property(x => x.RuestzeitMin).HasPrecision(14, 4);
            z.Property(x => x.StueckzeitMin).HasPrecision(14, 4);
            z.Property(x => x.Bedienanteil).HasPrecision(8, 4);
            z.Property(x => x.Zeitbezug).HasConversion<string>().HasMaxLength(20);
            z.Property(x => x.FremdArt).HasMaxLength(FremdleistungsartEintrag.KennungMaxLaenge);
        });
    }
}
