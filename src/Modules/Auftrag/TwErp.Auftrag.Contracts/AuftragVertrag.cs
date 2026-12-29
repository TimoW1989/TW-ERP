using TwErp.Kernel.Modules;

namespace TwErp.Auftrag.Contracts;

/// <summary>Was eine Auftragsposition liefert.</summary>
public enum Positionsinhalt
{
    /// <summary>Teil nach Zeichnung.</summary>
    Fertigteil,
    Handelsware,

    /// <summary>Nach Maß aus einer Platte.</summary>
    Zuschnitt,

    /// <summary>Lieferung oder Leistung ohne Artikel.</summary>
    Frei,
}

/// <summary>Teillieferung mit ihrem Stand.</summary>
/// <param name="Termin">Bestätigter Versandtag ab Werk; null, solange keiner zugesagt ist.</param>
/// <param name="Erledigt">Geliefert, auch mit weniger als bestellt: Es kommt nichts mehr nach.</param>
public sealed record Auftragsteilmenge(int Nummer, decimal Menge, decimal Geliefert, DateOnly? Termin, bool Erledigt);

/// <summary>Bestätigte Position, wie sie jetzt gilt, ohne Preis.</summary>
/// <param name="Masse">Zuschnitt in Klartext, z. B. „PE-HD 500 × 300 × 20 mm“.</param>
/// <param name="Erstmuster">Der Kunde verlangt Erstmuster, und Artikel mit Index ist noch nie bestätigt worden.</param>
/// <param name="Halt">Position oder Auftrag ruht.</param>
/// <param name="Erledigt">Geliefert oder berechnet.</param>
public sealed record AuftragspositionInfo(int Position, Positionsinhalt Inhalt, string? Artikel, string? Index, string? Zeichnungsnummer, string Bezeichnung, string? Werkstoff, string? Masse, string? Oberflaeche,
    decimal Menge, string Einheit, bool Beistellung, bool Erstmuster, string? Zeugnis, int? Kalkulation, int? Kalkulationsversion, bool Halt, string? Haltgrund, bool Storniert, bool Erledigt, IReadOnlyList<Auftragsteilmenge> Teilmengen);

/// <summary>Bestätigter Kundenauftrag für Folgemodule.</summary>
/// <param name="Partner">Partnernummer des Kunden.</param>
/// <param name="Positionen">Nur zu liefernde, ohne Einmalkosten und Texte.</param>
public sealed record AuftragInfo(string Nummer, string Partner, string Kunde, string? Bestellnummer, IReadOnlyList<AuftragspositionInfo> Positionen);

/// <summary>Bestätigte Position, von der noch etwas zu liefern ist.</summary>
/// <param name="Halt">Position oder Auftrag ruht.</param>
/// <param name="Teilmengen">Alle Teillieferungen; von mindestens einer steht noch etwas aus.</param>
public sealed record OffenePosition(string Auftrag, string Kunde, int Position, Positionsinhalt Inhalt, string? Artikel, string? Index, string Bezeichnung, decimal Menge, string Einheit, bool Halt, IReadOnlyList<Auftragsteilmenge> Teilmengen);

/// <summary>Kundenaufträge des aktiven Mandanten, ohne Preise.</summary>
public interface IAuftragAuskunft
{
    /// <summary>Null, wenn es den Auftrag nicht gibt oder er noch nicht bestätigt ist.</summary>
    Task<AuftragInfo?> LesenAsync(string nummer, CancellationToken ct = default);

    /// <summary>Alle Positionen, von denen noch etwas zu liefern ist, in zwei Abfragen und ohne Reihenfolge.</summary>
    Task<IReadOnlyList<OffenePosition>> OffeneAsync(CancellationToken ct = default);
}

/// <summary>Erweiterungspunkt „Was ist zu diesem Auftrag schon geschehen?“: Fertigung, später Einkauf und Versand, antworten in Klartext, bevor jemand den Auftrag ändert oder storniert.</summary>
[Erweiterungspunkt]
public interface IAuftragsbindung
{
    /// <summary>Je Vorgang eine Zeile; leer, wenn nichts begonnen ist.</summary>
    Task<IReadOnlyList<Auftragsbindung>> StandAsync(string auftrag, CancellationToken ct = default);
}

/// <summary>Ein Vorgang zum Auftrag.</summary>
/// <param name="Position">Position im Auftrag.</param>
/// <param name="Text">Z. B. „40 von 100 gefertigt“.</param>
/// <param name="Begonnen">Daran ist schon gearbeitet worden; Geplantes und Freigegebenes noch nicht.</param>
/// <param name="Transaktion">Transaktion, die den Vorgang öffnet, z. B. <c>CO03 4000123</c>.</param>
public sealed record Auftragsbindung(int Position, string Text, string? Transaktion, bool Begonnen);
