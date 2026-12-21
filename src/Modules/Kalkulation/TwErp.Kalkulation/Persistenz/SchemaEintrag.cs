using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Data;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Version eines Kalkulationsschemas je Mandant (Tabelle <c>kalkulation.schema</c>, Konzept 4.1). Kennung und Version sind
/// der fachliche Schlüssel, auf den Kalkulationen verweisen; nur ein Entwurf ist änderbar, ein aktives Schema bleibt
/// unverändert (Ändern = neue Version).
/// </summary>
[Protokolliert("Kalkulationsschema", Schluessel = nameof(Bezugstext))]
internal sealed class SchemaEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Vom Anwender vergebene Kennung, z. B. STANDARD; je Mandant mit <see cref="SchemaVersion"/> eindeutig.</summary>
    public string Kennung { get; set; } = "";

    /// <summary>Laufende Version je Kennung, ab 1.</summary>
    public int SchemaVersion { get; set; } = 1;

    public string Bezeichnung { get; set; } = "";

    public Schemastatus Status { get; set; }

    /// <summary>Gültig ab (gesetzt beim Aktivieren).</summary>
    public DateOnly? GueltigAb { get; set; }

    /// <summary>Vorgabe des Mandanten für neue Kalkulationen (genau ein aktives Schema).</summary>
    public bool Vorgabe { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    /// <summary>Optimistic Concurrency: steigt mit jeder Änderung um 1.</summary>
    public int Version { get; set; }

    public ICollection<SchemazeileEintrag> Zeilen { get; } = [];

    /// <summary>„Kennung Version“ für das Änderungsprotokoll.</summary>
    public string Bezugstext => $"{Kennung} {SchemaVersion}";

    public Kalkulationsschema ZuSchema() => new(Kennung, SchemaVersion, [.. Zeilen.OrderBy(z => z.Position).Select(z => z.ZuVorgabe())], Bezeichnung);

    /// <summary>Bezeichnung und Zeilen übernehmen (Kennung und Version bleiben).</summary>
    public void Uebernehmen(string bezeichnung, IReadOnlyList<Schemazeilenvorgabe> zeilen)
    {
        Bezeichnung = bezeichnung.Trim();
        Zeilen.Clear();
        foreach (var (z, i) in zeilen.Select((z, i) => (z, i)))
        {
            Zeilen.Add(SchemazeileEintrag.Aus(z, i + 1));
        }
    }
}

/// <summary>Zeile einer Schemaversion (Tabelle <c>kalkulation.schemazeile</c>); Kostenarten und Basis als kommagetrennte Liste.</summary>
[ProtokollTeil("Zeile", Bezeichner = nameof(Nummer))]
internal sealed class SchemazeileEintrag
{
    public long Id { get; set; }

    public Guid SchemaId { get; set; }

    public int Position { get; set; }

    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public Zeilentyp Typ { get; set; }

    /// <summary>Kostenarten, z. B. „RuestenLohn,LaufenLohn“.</summary>
    public string Kostenarten { get; set; } = "";

    /// <summary>Basiszeilen, z. B. „10,20“.</summary>
    public string Basis { get; set; } = "";

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal SatzProzent { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal BetragEuro { get; set; }

    public Festbetragsbezug Bezug { get; set; } = Festbetragsbezug.JeStaffelmenge;

    public Schemarolle Rolle { get; set; }

    public bool Zwischensumme { get; set; }

    public bool Uebersteuerbar { get; set; }

    public bool ImAngebotAusweisen { get; set; }

    public static SchemazeileEintrag Aus(Schemazeilenvorgabe z, int position) => new()
    {
        Position = position,
        Nummer = z.Nummer.Trim(),
        Bezeichnung = z.Bezeichnung.Trim(),
        Typ = z.Typ,
        Kostenarten = string.Join(",", z.Kostenarten ?? []),
        Basis = string.Join(",", (z.Basis ?? []).Select(b => b.Trim())),
        SatzProzent = z.SatzProzent,
        BetragEuro = z.BetragEuro,
        Bezug = z.Bezug,
        Rolle = z.Rolle,
        Zwischensumme = z.Zwischensumme,
        Uebersteuerbar = z.Uebersteuerbar,
        ImAngebotAusweisen = z.ImAngebotAusweisen,
    };

    public Schemazeilenvorgabe ZuVorgabe() => new(
        Nummer, Bezeichnung, Typ,
        [.. Liste(Kostenarten).Select(Enum.Parse<Kostenart>)],
        Liste(Basis), SatzProzent, Rolle, Zwischensumme, Uebersteuerbar, BetragEuro, Bezug, ImAngebotAusweisen);

    private static string[] Liste(string text) => text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
