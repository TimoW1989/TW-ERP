using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Objekte;

namespace TwErp.Preise.Contracts;

/// <summary>Eine Version einer Preisliste ist freigegeben. Sie gilt ab <paramref name="GueltigAb"/>, das kann in der Zukunft liegen; der Beginn selbst löst nichts mehr aus.</summary>
/// <param name="Kunde">Partnernummer; null = Standardliste, dann sind alle Kunden ohne eigenen Preis betroffen.</param>
[Ereignis("preise.liste.gueltig", 1)]
public sealed record PreislisteGueltig(string Nummer, int Version, string? Kunde, DateOnly GueltigAb, DateOnly? GueltigBis) : IEreignis;

/// <summary>Ab dieser Menge gilt der Preis für die ganze Menge.</summary>
/// <param name="AbMenge">Einschließlich, in der Einheit der Vereinbarung.</param>
/// <param name="Preis">Je Preismenge, höchstens zwei Nachkommastellen: So wie er auf dem Beleg steht, wird er übernommen.</param>
public sealed record Vereinbarungsstufe(decimal AbMenge, decimal Preis);

/// <summary>Beleg, aus dem der Preis stammt.</summary>
/// <param name="Belegart">Wie er heißt, z. B. „Angebot“.</param>
/// <param name="Position">Position im Beleg. Belegart, Nummer, Version und Position zusammen gibt es nur einmal; ein zweiter Aufruf legt nichts Zweites an.</param>
/// <param name="Objekt">Sprungziel; null, wenn der Beleg nicht im System steht.</param>
public sealed record Vereinbarungsherkunft(string Belegart, string Nummer, int? Version = null, string? Position = null, Objektbezug? Objekt = null);

/// <summary>Preis, der für Kunde, Artikel und Index gelten soll. Er geht Kundenblatt und Standard vor, auch wenn er höher ist.</summary>
/// <param name="Kunde">Partnernummer; gespeichert wird die wirksame, wenn der Satz ersetzt ist.</param>
/// <param name="Index">Zeichnungsindex; bei Zeichnungsteilen Pflicht. Ein anderer Index bekommt den Preis nicht.</param>
/// <param name="Einheit">KG, M2, M oder STK.</param>
/// <param name="Stufen">Unter der kleinsten Menge gilt die Vereinbarung nicht.</param>
/// <param name="GueltigAb">Einschließlich, verglichen mit dem Tag des Bestelleingangs.</param>
/// <param name="GueltigBis">Einschließlich; null = unbefristet.</param>
public sealed record Vereinbarungswunsch(string Kunde, string Artikel, string? Index, string Einheit, decimal Preismenge, IReadOnlyList<Vereinbarungsstufe> Stufen, DateOnly GueltigAb, DateOnly? GueltigBis,
    Vereinbarungsherkunft Herkunft)
{
    /// <summary>Ohne Angabe die des Kunden.</summary>
    public string? Waehrung { get; init; }

    /// <summary>Für eine spätere Gleitklausel: Material je Stück in kg und der Materialpreis je kg, auf dem der Preis beruht. Wird nur aufbewahrt.</summary>
    public decimal? MaterialgewichtKg { get; init; }

    public decimal? Materialbasispreis { get; init; }

    public string? Bemerkung { get; init; }

    /// <summary>
    /// Wer genau diese Preise im Beleg als zweite Person freigegeben hat, ohne selbst daran gearbeitet zu haben; null, wenn das niemand getan hat. Dann braucht die Vereinbarung keine eigene Freigabe.
    /// Der Aufrufer nennt nur Preise, die seit dieser Freigabe unverändert sind.
    /// </summary>
    public string? ImBelegFreigegebenVon { get; init; }
}

public enum Vereinbarungsbefund
{
    /// <summary>Nur beim Vorschlagen: Lässt sich so anlegen.</summary>
    Moeglich,
    Angelegt,

    /// <summary>Zu dieser Belegposition gibt es schon eine; nichts geändert.</summary>
    Vorhanden,
    Ungueltig,

    /// <summary>Der angemeldete Benutzer darf keine Vereinbarung anlegen; sonst steht nichts im Ergebnis.</summary>
    KeinRecht,
}

/// <param name="Beendet">Zurückgezogen: gilt für keinen Tag mehr.</param>
/// <param name="Aus">Herkunft als Text, z. B. „Angebot 2000001/2 Pos. 10“.</param>
public sealed record VereinbarungInfo(string Nummer, string Kunde, string Artikel, string? Index, string Waehrung, string Einheit, decimal Preismenge, IReadOnlyList<Vereinbarungsstufe> Stufen, DateOnly GueltigAb,
    DateOnly? GueltigBis, string Aus, bool Beendet)
{
    /// <summary>Weiter unter dem Standardpreis, als die Grenze erlaubt: Sie gilt noch nicht, erst muss eine zweite Person sie freigeben.</summary>
    public bool WartetAufFreigabe { get; init; }
}

/// <param name="Vereinbarung">Die angelegte, vorhandene oder vorgeschlagene (dann ohne Nummer); null bei Fehlern.</param>
/// <param name="Fehler">Je Feld, z. B. <c>artikel</c>, <c>stufen</c>.</param>
/// <param name="Hinweise">Hält nichts auf, vor dem Bestätigen zeigen: Überschneidung mit einer anderen Vereinbarung, Beginn in der Vergangenheit.</param>
public sealed record Vereinbarungsergebnis(Vereinbarungsbefund Befund, VereinbarungInfo? Vereinbarung, IReadOnlyDictionary<string, string> Fehler, IReadOnlyList<string> Hinweise)
{
    /// <summary>Bestehende Vereinbarungen, vor denen die neue an gemeinsamen Tagen gilt. Vor dem Anlegen zeigen und bestätigen lassen.</summary>
    public IReadOnlyList<Verdraengung> Verdraengt { get; init; } = [];

    /// <summary>Warum der Preis erst nach einer Freigabe gilt, oder dass es keinen Standardpreis zum Vergleichen gibt; null, wenn es nichts zu sagen gibt. Nennt Preise.</summary>
    public string? Freigabehinweis { get; init; }
}

/// <summary>Bestehende Vereinbarung, vor der eine neue gilt, mit beiden Preisen je Menge.</summary>
/// <param name="Aus">Herkunft als Text.</param>
/// <param name="Stufen">Mengen, für die beide gelten; leer, wenn sich die Preise nicht vergleichen lassen.</param>
/// <param name="Teurer">Mindestens eine Menge kostet den Kunden künftig mehr.</param>
/// <param name="Vergleichbar">false: andere Einheit oder Währung.</param>
public sealed record Verdraengung(string Nummer, string Aus, DateOnly GueltigAb, DateOnly? GueltigBis, IReadOnlyList<Verdraengungsstufe> Stufen, bool Teurer, bool Vergleichbar);

/// <param name="Bisher">Je Preismenge der neuen Vereinbarung.</param>
public sealed record Verdraengungsstufe(decimal AbMenge, decimal Bisher, decimal Neu);

/// <summary>
/// Preise mit einem Kunden festhalten, die in einem Beleg stehen (angenommenes Angebot, später Auftrag). Ablauf: <see cref="VorschlagenAsync"/> zeigt je Position, was entstünde, der
/// Vertrieb bestätigt, <see cref="AnlegenAsync"/> legt an.
/// </summary>
public interface IPreisvereinbarung
{
    /// <summary>Prüft und schreibt nichts; ein Ergebnis je Wunsch in derselben Reihenfolge.</summary>
    Task<IReadOnlyList<Vereinbarungsergebnis>> VorschlagenAsync(IReadOnlyList<Vereinbarungswunsch> wuensche, CancellationToken ct = default);

    /// <summary>
    /// Alle oder keine: Ist ein Wunsch ungültig, entsteht nichts, und die übrigen kommen als <see cref="Vereinbarungsbefund.Moeglich"/> zurück. Idempotent je Belegposition, eigene Transaktion;
    /// nach dem Sichern des Belegs aufrufen. Prüft <see cref="PreiseRechte.VereinbarungAendern"/> des angemeldeten Benutzers.
    /// </summary>
    Task<IReadOnlyList<Vereinbarungsergebnis>> AnlegenAsync(IReadOnlyList<Vereinbarungswunsch> wuensche, CancellationToken ct = default);

    /// <summary>
    /// Geltende und abgelaufene Vereinbarungen zu Kunde und Artikel, ohne wartende und zurückgegebene, die mit dem spätesten Beginn zuerst; für „zuletzt vereinbarter Preis“ am Wiederholteil. Enthält Preise: Das Recht
    /// <see cref="PreiseRechte.ListeSehen"/> prüft der Aufrufer.
    /// </summary>
    Task<IReadOnlyList<VereinbarungInfo>> ZuAsync(string kunde, string artikel, CancellationToken ct = default);
}
