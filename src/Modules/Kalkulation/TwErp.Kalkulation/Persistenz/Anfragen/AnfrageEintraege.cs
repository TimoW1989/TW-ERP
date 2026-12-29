using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <summary>
/// Kopf einer Anfragemappe (Tabelle <c>kalkulation.anfrage</c>) mit den Vorgaben für alle Positionen. Die Positionen sind eigene Sätze mit eigener
/// Zeilenversion: Wer an Position 7 arbeitet, stört weder Position 8 noch den Kopf.
/// </summary>
[Protokolliert("Anfrage", Schluessel = nameof(Nummer))]
internal sealed class AnfrageEintrag : IMandantEigen
{
    public const int KundeMaxLaenge = 80;
    public const int ReferenzMaxLaenge = 100;
    public const int BemerkungMaxLaenge = 1000;
    public const int NameMaxLaenge = 100;
    public const int AnsprechpartnerMaxLaenge = 100;

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Aus dem Kreis <c>kalkulation.anfrage</c>; nach dem Anlegen fest.</summary>
    public int Nummer { get; set; }

    /// <summary>Kunde als Text, wie er am Vorartikel steht; mit <see cref="Partner"/> der Kurzname aus dem Partnerstamm.</summary>
    public string Kunde { get; set; } = "";

    /// <summary>Partnernummer (fachlicher Schlüssel, T5); null = Freitext.</summary>
    public string? Partner { get; set; }

    /// <summary>Person beim Kunden, wie sie in der Anfrage steht.</summary>
    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Ansprechpartner { get; set; }

    public string? Kundenreferenz { get; set; }

    public DateOnly Eingang { get; set; }

    public DateOnly? Angebotsfrist { get; set; }

    public DateOnly? Wunschtermin { get; set; }

    [NichtProtokolliert]
    public Guid? VertriebId { get; set; }

    public string? Vertrieb { get; set; }

    [NichtProtokolliert]
    public Guid? KalkulatorId { get; set; }

    public string? Kalkulator { get; set; }

    public string? Bemerkung { get; set; }

    /// <summary>Aufsteigend mit Leerzeichen getrennt, die Hauptmenge eingeschlossen.</summary>
    public string Staffelmengen { get; set; } = "";

    public int Hauptmenge { get; set; } = 1;

    public int Preiseinheit { get; set; } = 1;

    /// <summary>Null = Vorgabeschema des Mandanten beim Anlegen der Kalkulation.</summary>
    public string? SchemaKennung { get; set; }

    public int? SchemaVersion { get; set; }

    public Anfragestatus Status { get; set; }

    public string? Abschlussgrund { get; set; }

    public string? Abschlusstext { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? AbgeschlossenAm { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    public Schemabezug? Schema => SchemaKennung is { } k && SchemaVersion is { } v ? new(k, v) : null;

    public static List<int> Mengen(string? text) => [.. (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m => int.Parse(m, CultureInfo.InvariantCulture))];

    public static string MengenText(IEnumerable<int> mengen) => string.Join(' ', mengen.Distinct().Order());
}

/// <summary>
/// Position einer Anfrage (Tabelle <c>kalkulation.anfrageposition</c>): ein Zeichnungsteil mit Artikel und Index (F5), Bearbeiter, Stand und Rückfrage. Der Preis
/// steht nur in der Kalkulation, auf die <see cref="Kalkulation"/> zeigt.
/// </summary>
[Protokolliert("Anfrageposition", Schluessel = nameof(Kennung))]
internal sealed class AnfragepositionEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public Guid AnfrageId { get; set; }

    /// <summary>Nummer der Anfrage; sie ändert sich nie und spart den Blick in den Kopf (Aufgaben, Verwendung).</summary>
    [NichtProtokolliert]
    public int Anfrage { get; set; }

    public int Position { get; set; }

    /// <summary>„1000001/3“, Schlüssel im Änderungsprotokoll.</summary>
    [NichtProtokolliert]
    public string Kennung { get; set; } = "";

    public string Artikel { get; set; } = "";

    /// <summary>Was diese Position am Stamm angelegt hat; null = nichts (Artikel und Index gab es schon) oder von früher, dann bleibt er beim Entfernen.</summary>
    [NichtProtokolliert]
    public Stammanteil? Angelegt { get; set; }

    /// <summary>Zeichnungsnummer in der Schreibweise der Anfrage; die geltende steht am Artikel.</summary>
    [AuchBeimAnlegen]
    public string Zeichnungsnummer { get; set; } = "";

    [AuchBeimAnlegen]
    public string Zeichnungsindex { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public string? Werkstoff { get; set; }

    public string? Oberflaeche { get; set; }

    /// <summary>Der Kunde stellt das Material bei.</summary>
    public bool Beigestellt { get; set; }

    public decimal? GewichtKg { get; set; }

    public string Verfahren { get; set; } = "";

    public string? KundenSachnummer { get; set; }

    public string? Bemerkung { get; set; }

    /// <summary>Abweichende Vorgaben; null = es gilt die Anfrage.</summary>
    public string? Staffelmengen { get; set; }

    public int? Hauptmenge { get; set; }

    public int? Preiseinheit { get; set; }

    public string? SchemaKennung { get; set; }

    public int? SchemaVersion { get; set; }

    public DateOnly? Wunschtermin { get; set; }

    /// <summary>Unsere Lieferzeit in Arbeitstagen.</summary>
    public int? LieferzeitAt { get; set; }

    public Positionsstand Stand { get; set; }

    public bool RueckfrageOffen { get; set; }

    public string? Rueckfragegrund { get; set; }

    public string? Rueckfrage { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? RueckfrageAm { get; set; }

    [NichtProtokolliert]
    public string? RueckfrageVon { get; set; }

    /// <summary>Wer gefragt hat, bekommt die Antwort als Aufgabe.</summary>
    [NichtProtokolliert]
    public Guid? RueckfrageVonId { get; set; }

    public string? Antwort { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? AntwortAm { get; set; }

    [NichtProtokolliert]
    public string? AntwortVon { get; set; }

    /// <summary>Beantwortet, aber vom Bearbeiter noch nicht gesehen.</summary>
    [NichtProtokolliert]
    public bool AntwortNeu { get; set; }

    public string? Ablehnungsgrund { get; set; }

    public string? Ablehnungstext { get; set; }

    [NichtProtokolliert]
    public Guid? BearbeiterId { get; set; }

    public string? Bearbeiter { get; set; }

    /// <summary>Nummer der Kalkulation oder null.</summary>
    public int? Kalkulation { get; set; }

    /// <summary><see cref="Rechengrundlage"/> als JSON: Angaben, auf denen die Kalkulation beruht; null = keine Kalkulation oder eine von früher.</summary>
    [NichtProtokolliert]
    public string? Kalkulationsgrundlage { get; set; }

    /// <summary>Null = niemand hat eine Nachkalkulation verlangt.</summary>
    public Nachkalkulationsstand? Nachkalkulation { get; set; }

    /// <summary>Zeitpunkt des letzten Schritts: angefragt, danach freigegeben.</summary>
    [NichtProtokolliert]
    public DateTimeOffset? NachkalkulationAm { get; set; }

    [NichtProtokolliert]
    public string? NachkalkulationVon { get; set; }

    /// <summary>Wer sie verlangt hat, bekommt das Ergebnis als Aufgabe.</summary>
    [NichtProtokolliert]
    public Guid? NachkalkulationVonId { get; set; }

    public DateOnly? NachkalkulationBis { get; set; }

    /// <summary><see cref="Nachkalkulationsvorher"/> als JSON, solange sie läuft: der Stand, zu dem eine Rücknahme zurückkehrt.</summary>
    [NichtProtokolliert]
    public string? NachkalkulationVorher { get; set; }

    /// <summary>Version, die sie erledigt hat.</summary>
    public int? NachkalkulationVersion { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public Positionsstatus Status => Positionsregeln.Status(Stand, RueckfrageOffen);

    public Schemabezug? Schema => SchemaKennung is { } k && SchemaVersion is { } v ? new(k, v) : null;

    public Vorgabe Vorgabe(AnfrageEintrag kopf) => Positionsregeln.Vorgabe(AnfrageEintrag.Mengen(kopf.Staffelmengen), kopf.Hauptmenge, kopf.Preiseinheit, kopf.Schema,
        Staffelmengen is null ? null : AnfrageEintrag.Mengen(Staffelmengen), Hauptmenge, Preiseinheit, Schema);

    /// <summary>Eine Nachkalkulation ist verlangt oder in Arbeit.</summary>
    public bool NachkalkulationOffen => Nachkalkulation is Nachkalkulationsstand.Angefragt or Nachkalkulationsstand.Begonnen;

    public Rechengrundlage? Grundlage
    {
        get => Kalkulationsgrundlage is null ? null : JsonSerializer.Deserialize<Rechengrundlage>(Kalkulationsgrundlage, DetailJson.Optionen);
        set => Kalkulationsgrundlage = value is null ? null : JsonSerializer.Serialize(value, DetailJson.Optionen);
    }

    public Nachkalkulationsvorher? Vorher
    {
        get => NachkalkulationVorher is null ? null : JsonSerializer.Deserialize<Nachkalkulationsvorher>(NachkalkulationVorher, DetailJson.Optionen);
        set => NachkalkulationVorher = value is null ? null : JsonSerializer.Serialize(value, DetailJson.Optionen);
    }

    /// <summary>Was der Kunde jetzt anfragt.</summary>
    public Rechengrundlage Angefragt(AnfrageEintrag kopf)
    {
        var v = Vorgabe(kopf);
        return new(Zeichnungsindex, Werkstoff, Oberflaeche, Beigestellt, v.Staffelmengen, v.Hauptmenge);
    }

    /// <summary>Änderung zählen; die gelesene Zeilenversion entscheidet beim Sichern.</summary>
    public void Geaendert(KalkulationDbContext db, int? gelesen = null)
    {
        if (gelesen is { } v)
        {
            db.Entry(this).Property(x => x.Version).OriginalValue = v;
        }
        Version = db.Entry(this).Property(x => x.Version).OriginalValue + 1;
        GeaendertAm = DateTimeOffset.UtcNow;
    }
}

internal static class AnfrageModell
{
    public static void KonfiguriereAnfragen(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AnfrageEintrag>(a =>
        {
            a.ToTable("anfrage");
            a.HasKey(x => x.Id);
            a.HasIndex(x => new { x.MandantNummer, x.Nummer }).IsUnique();
            a.HasIndex(x => new { x.MandantNummer, x.Status, x.Angebotsfrist });
            a.Property(x => x.Kunde).HasMaxLength(AnfrageEintrag.KundeMaxLaenge).IsRequired();
            a.Property(x => x.Partner).HasMaxLength(20);
            a.Property(x => x.Ansprechpartner).HasMaxLength(AnfrageEintrag.AnsprechpartnerMaxLaenge);
            a.Property(x => x.Kundenreferenz).HasMaxLength(AnfrageEintrag.ReferenzMaxLaenge);
            a.Property(x => x.Vertrieb).HasMaxLength(AnfrageEintrag.NameMaxLaenge);
            a.Property(x => x.Kalkulator).HasMaxLength(AnfrageEintrag.NameMaxLaenge);
            a.Property(x => x.Bemerkung).HasMaxLength(AnfrageEintrag.BemerkungMaxLaenge);
            a.Property(x => x.Staffelmengen).HasMaxLength(200).IsRequired();
            a.Property(x => x.SchemaKennung).HasMaxLength(Schemapruefung.KennungMaxLaenge);
            a.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            a.Property(x => x.Abschlussgrund).HasMaxLength(30);
            a.Property(x => x.Abschlusstext).HasMaxLength(Positionsregeln.TextMaxLaenge);
            a.Property(x => x.Version).IsConcurrencyToken();
            a.Ignore(x => x.Schema);
            a.HatSuchspalte(x => x.Suche, "nummer::text", "kunde", "kundenreferenz", "partner");
        });

        modelBuilder.Entity<AnfragepositionEintrag>(p =>
        {
            p.ToTable("anfrageposition");
            p.HasKey(x => x.Id);
            p.HasOne<AnfrageEintrag>().WithMany().HasForeignKey(x => x.AnfrageId).OnDelete(DeleteBehavior.Cascade);
            p.HasIndex(x => new { x.AnfrageId, x.Position }).IsUnique();
            // Gleichzeitig zweimal übernommen: je Anfrage steht ein Teil mit einem Index nur einmal.
            p.HasIndex(x => new { x.AnfrageId, x.Artikel, x.Zeichnungsindex }).IsUnique();
            p.HasIndex(x => new { x.MandantNummer, x.Artikel });
            p.HasIndex(x => new { x.MandantNummer, x.Kalkulation });
            p.HasIndex(x => new { x.MandantNummer, x.Anfrage });
            p.Property(x => x.Kennung).HasMaxLength(20).IsRequired();
            p.Property(x => x.Artikel).HasMaxLength(KalkulationEintrag.ArtikelMaxLaenge).IsRequired();
            p.Property(x => x.Angelegt).HasConversion<string>().HasMaxLength(10);
            p.Property(x => x.Zeichnungsnummer).HasMaxLength(Positionsleser.ZeichnungsnummerMaxLaenge).IsRequired();
            p.Property(x => x.Zeichnungsindex).HasMaxLength(KalkulationEintrag.IndexMaxLaenge).IsRequired();
            p.Property(x => x.Bezeichnung).HasMaxLength(Positionsleser.BezeichnungMaxLaenge).IsRequired();
            p.Property(x => x.Werkstoff).HasMaxLength(Positionsleser.TextMaxLaenge);
            p.Property(x => x.Oberflaeche).HasMaxLength(Positionsleser.TextMaxLaenge);
            p.Property(x => x.GewichtKg).HasPrecision(14, 6);
            p.Property(x => x.Verfahren).HasMaxLength(20).IsRequired();
            p.Property(x => x.KundenSachnummer).HasMaxLength(Positionsleser.SachnummerMaxLaenge);
            p.Property(x => x.Bemerkung).HasMaxLength(Positionsleser.BemerkungMaxLaenge);
            p.Property(x => x.Staffelmengen).HasMaxLength(200);
            p.Property(x => x.SchemaKennung).HasMaxLength(Schemapruefung.KennungMaxLaenge);
            p.Property(x => x.Stand).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Rueckfragegrund).HasMaxLength(30);
            p.Property(x => x.Rueckfrage).HasMaxLength(Positionsregeln.TextMaxLaenge);
            p.Property(x => x.RueckfrageVon).HasMaxLength(AnfrageEintrag.NameMaxLaenge);
            p.Property(x => x.Antwort).HasMaxLength(Positionsregeln.TextMaxLaenge);
            p.Property(x => x.AntwortVon).HasMaxLength(AnfrageEintrag.NameMaxLaenge);
            p.Property(x => x.Ablehnungsgrund).HasMaxLength(30);
            p.Property(x => x.Ablehnungstext).HasMaxLength(Positionsregeln.TextMaxLaenge);
            p.Property(x => x.Bearbeiter).HasMaxLength(AnfrageEintrag.NameMaxLaenge);
            p.Property(x => x.Beigestellt).HasDefaultValue(false);
            p.Property(x => x.Kalkulationsgrundlage).HasColumnType("jsonb");
            p.Property(x => x.Nachkalkulation).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.NachkalkulationVon).HasMaxLength(AnfrageEintrag.NameMaxLaenge);
            p.Property(x => x.NachkalkulationVorher).HasColumnType("jsonb");
            p.HasIndex(x => new { x.MandantNummer, x.Nachkalkulation }).HasFilter("nachkalkulation IS NOT NULL");
            p.Property(x => x.Version).IsConcurrencyToken();
            p.Ignore(x => x.Status);
            p.Ignore(x => x.Schema);
            p.Ignore(x => x.Grundlage);
            p.Ignore(x => x.Vorher);
            p.Ignore(x => x.NachkalkulationOffen);
        });
    }
}
