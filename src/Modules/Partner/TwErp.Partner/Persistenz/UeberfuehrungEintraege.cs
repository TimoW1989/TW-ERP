using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Objekte;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

internal enum Laufstatus
{
    /// <summary>Wird gerade ausgeführt oder zurückgenommen; je Mandant höchstens einer.</summary>
    Laeuft,

    Ausgefuehrt,

    Zurueckgenommen,

    /// <summary>Abgebrochen und nicht vollständig zurückgesetzt: noch einmal zurücknehmen.</summary>
    Unvollstaendig,
}

/// <summary>
/// Tabelle <c>partner.zuordnungslauf</c>: eine Ausführung der Zuordnungsliste (BP09) über alle Module. Die Module tragen die Kennung an ihren
/// Sätzen, darum lässt sich der ganze Lauf zurücknehmen.
/// </summary>
[Protokolliert("Zuordnungslauf")]
internal sealed class ZuordnungslaufEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary><see cref="Laufstatus"/>.</summary>
    [AuchBeimAnlegen]
    public string Status { get; set; } = nameof(Laufstatus.Laeuft);

    /// <summary>Zahl der geänderten Objekte aller Module.</summary>
    public int Objekte { get; set; }

    [NichtProtokolliert]
    public string AusgefuehrtVon { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset? ZurueckgenommenAm { get; set; }

    [NichtProtokolliert]
    public string? ZurueckgenommenVon { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<ZuordnungszeileEintrag> Zeilen { get; } = [];
}

/// <summary>Tabelle <c>partner.zuordnungszeile</c>: welcher Text welchem Partner zugeordnet wurde.</summary>
[ProtokollTeil("Zuordnung", Bezeichner = nameof(Text))]
internal sealed class ZuordnungszeileEintrag
{
    public Guid LaufId { get; set; }

    [AuchBeimAnlegen]
    public string Text { get; set; } = "";

    /// <summary><see cref="Partnerbezugsart"/>.</summary>
    [AuchBeimAnlegen]
    public string Bezug { get; set; } = "";

    [AuchBeimAnlegen]
    public string Partner { get; set; } = "";
}

/// <summary>Tabelle <c>partner.importlauf</c>: was ein Import (BP08) getan hat. Die Datei selbst wird nicht aufgehoben.</summary>
[Protokolliert("Partnerimport")]
internal sealed class ImportlaufEintrag : IMandantEigen, IVersioniert
{
    public const int DateinameMaxLaenge = 120;

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [AuchBeimAnlegen]
    public string Dateiname { get; set; } = "";

    /// <summary>Zeilen der Datei ohne Überschrift.</summary>
    [AuchBeimAnlegen]
    public int Zeilen { get; set; }

    [AuchBeimAnlegen]
    public int Angelegt { get; set; }

    /// <summary>Gab es schon.</summary>
    [AuchBeimAnlegen]
    public int Vorhanden { get; set; }

    /// <summary>Bewusst nicht angelegt: Prüffälle ohne Entscheidung und fehlerhafte Zeilen.</summary>
    [AuchBeimAnlegen]
    public int Ausgelassen { get; set; }

    [AuchBeimAnlegen]
    public string? ErsteNummer { get; set; }

    [AuchBeimAnlegen]
    public string? LetzteNummer { get; set; }

    [NichtProtokolliert]
    public string AusgefuehrtVon { get; set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public int Version { get; set; }
}

/// <summary>
/// Tabelle <c>partner.importzuordnung</c>: gemerkte Spaltenzuordnung je Aufbau der Datei (Überschriften), ohne personenbezogene Spalten. Eine
/// Bedienhilfe, kein Fachobjekt; deshalb ohne Protokoll.
/// </summary>
internal sealed class ImportzuordnungEintrag : IMandantEigen
{
    public string MandantNummer { get; set; } = "";

    /// <summary>SHA-256 der normalisierten Überschriften.</summary>
    public string Kopfschluessel { get; set; } = "";

    /// <summary><see cref="Domain.Import.Importfeld"/> je Spalte mit Komma.</summary>
    public string Spalten { get; set; } = "";

    public DateTimeOffset GeaendertAm { get; set; }
}

internal static class Ueberfuehrungsmodell
{
    public const string IndexLaeuft = "ix_zuordnungslauf_laeuft";
    public const int TextMaxLaenge = 200;

    public static void KonfiguriereUeberfuehrung(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ZuordnungslaufEintrag>(l =>
        {
            l.ToTable("zuordnungslauf");
            l.HasKey(x => x.Id);
            l.HasIndex(x => new { x.MandantNummer, x.ErstelltAm });
            l.HasIndex(x => x.MandantNummer, IndexLaeuft).IsUnique().HasFilter("status = 'Laeuft'").HasDatabaseName(IndexLaeuft);
            l.Property(x => x.Status).HasMaxLength(20).IsRequired();
            l.Property(x => x.AusgefuehrtVon).HasMaxLength(100).IsRequired();
            l.Property(x => x.ZurueckgenommenVon).HasMaxLength(100);
            l.Property(x => x.Version).IsConcurrencyToken();
            l.HasMany(x => x.Zeilen).WithOne().HasForeignKey(z => z.LaufId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ZuordnungszeileEintrag>(z =>
        {
            z.ToTable("zuordnungszeile");
            z.HasKey(x => new { x.LaufId, x.Bezug, x.Text });
            z.HasIndex(x => x.Partner);
            z.Property(x => x.Text).HasMaxLength(TextMaxLaenge);
            z.Property(x => x.Bezug).HasMaxLength(20);
            z.Property(x => x.Partner).HasMaxLength(Partnerregeln.SchluesselMaxLaenge).IsRequired();
        });
        modelBuilder.Entity<ImportlaufEintrag>(i =>
        {
            i.ToTable("importlauf");
            i.HasKey(x => x.Id);
            i.HasIndex(x => new { x.MandantNummer, x.ErstelltAm });
            i.Property(x => x.Dateiname).HasMaxLength(ImportlaufEintrag.DateinameMaxLaenge).IsRequired();
            i.Property(x => x.ErsteNummer).HasMaxLength(Partnerregeln.SchluesselMaxLaenge);
            i.Property(x => x.LetzteNummer).HasMaxLength(Partnerregeln.SchluesselMaxLaenge);
            i.Property(x => x.AusgefuehrtVon).HasMaxLength(100).IsRequired();
        });
        modelBuilder.Entity<ImportzuordnungEintrag>(i =>
        {
            i.ToTable("importzuordnung");
            i.HasKey(x => new { x.MandantNummer, x.Kopfschluessel });
            i.Property(x => x.Kopfschluessel).HasMaxLength(64);
            i.Property(x => x.Spalten).HasMaxLength(4000).IsRequired();
        });
    }
}
