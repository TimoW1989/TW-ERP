using TwErp.Kernel.Mengen;

namespace TwErp.Preise.Contracts;

/// <summary>Wofür ein Preis gilt. Ein Kunde kann für dasselbe Halbzeug beide haben, sie werden nie vermischt.</summary>
public enum Preisart
{
    /// <summary>Verkauf der Ware.</summary>
    Verkauf,

    /// <summary>Material, das in der Bearbeitung eingesetzt wird. Listen dafür gibt es noch nicht; die Auskunft antwortet mit „kein Preis“.</summary>
    Einsatzmaterial,
}

/// <summary>Quelle eines Preises, in der Reihenfolge des Vorrangs: Die frühere gewinnt immer, auch wenn sie teurer ist.</summary>
public enum Preisquelle
{
    /// <summary>Einzelvereinbarung zu Kunde, Artikel und Index (noch nicht erfassbar).</summary>
    Vereinbarung,
    KundeArtikel,
    KundePreisgruppe,
    StandardArtikel,
    StandardPreisgruppe,
}

public enum Preishinweisart
{
    /// <summary>Das Preisblatt des Kunden ist abgelaufen; der Text sagt, was stattdessen gilt.</summary>
    KundenblattAbgelaufen,

    /// <summary>Mehr bestellen kostet weniger.</summary>
    StaffelGuenstiger,

    /// <summary>Der Standardpreis wäre niedriger als der des Kunden.</summary>
    StandardGuenstiger,

    /// <summary>Die Liste hat eine andere Währung als der Kunde; umgerechnet wird nicht.</summary>
    Waehrung,

    /// <summary>Der gerundete Preis verändert den Positionswert spürbar; besser je 100 oder 1.000 anfragen.</summary>
    Rundung,

    /// <summary>Der gefragte Kundensatz ist durch einen anderen ersetzt.</summary>
    KundeErsetzt,
}

/// <summary>Frage nach dem Verkaufspreis einer Position.</summary>
/// <param name="Stichtag">Tag, der den Preis bestimmt; den legt der Beleg fest (Angebotsdatum, Bestelleingang). Die Auskunft liest keine Uhr.</param>
/// <param name="Menge">Menge der ganzen Position; danach richtet sich die Staffel.</param>
/// <param name="Artikel">Artikelnummer.</param>
/// <param name="Kunde">Partnernummer; null = Standardpreis.</param>
/// <param name="Index">Zeichnungsindex; Preise, die für einen Index vereinbart sind, gelten nur für ihn.</param>
/// <param name="Preismenge">Preis je so viele Einheiten der Menge, z. B. 100; null = wie in der Liste, sonst 1.</param>
public sealed record Preisanfrage(DateOnly Stichtag, Menge Menge, string Artikel, string? Kunde = null, string? Index = null, decimal? Preismenge = null, Preisart Preisart = Preisart.Verkauf);

/// <summary>Woher ein Preis kommt; der Beleg speichert das als Stand von damals.</summary>
/// <param name="Liste">Nummer der Preisliste.</param>
/// <param name="Zeile">Nummer der Zeile in dieser Version.</param>
/// <param name="AbMenge">Erreichte Staffelstufe in <paramref name="Basis"/>.</param>
/// <param name="Listenpreis">Preis der Stufe, wie er in der Liste steht: je <paramref name="Listenpreismenge"/> <paramref name="Basis"/>.</param>
/// <param name="Text">Lesbar, z. B. „Kundenblatt 500001/1, Zeile 2, Stufe ab 100 kg, gültig bis 30.06.2027“.</param>
public sealed record Preisherkunft(Preisquelle Quelle, string Liste, int Version, int Zeile, decimal AbMenge, string Basis, decimal Listenpreis, decimal Listenpreismenge, DateOnly GueltigAb,
    DateOnly? GueltigBis, string Text);

/// <summary>Gefundener Preis.</summary>
/// <param name="Betrag">Gerundeter Preis je <paramref name="Preismenge"/> <paramref name="Einheit"/>; größer als 0.</param>
/// <param name="Ungerundet">Vor dem Runden, zum Nachvollziehen.</param>
/// <param name="Positionswert"><c>Betrag × Menge ÷ Preismenge</c>, auf Cent.</param>
/// <param name="GewichtKg">Gewicht der ganzen Position; null, wenn der Artikel keines hat.</param>
public sealed record Preisangabe(decimal Betrag, decimal Ungerundet, decimal Preismenge, string Einheit, string Waehrung, decimal Positionswert, decimal? GewichtKg, Preisherkunft Herkunft);

/// <param name="Warnung">Der Benutzer muss den Hinweis sehen; sonst genügt es, ihn anzubieten.</param>
public sealed record Preishinweis(Preishinweisart Art, string Text, bool Warnung);

/// <summary>Ein Schritt des Rechenwegs, z. B. „Preis je Stk“ · „6,80 € je kg × 11,625 kg“ · „79,05 €“.</summary>
public sealed record Preisschritt(string Bezeichnung, string Rechnung, string Ergebnis);

/// <summary>Antwort: genau ein Preis oder der Grund, warum es keinen gibt. 0 ist nie ein Ergebnis.</summary>
/// <param name="KeinPreis">Grund in Klartext; null, wenn <paramref name="Preis"/> gesetzt ist.</param>
public sealed record Preisergebnis(Preisangabe? Preis, string? KeinPreis, IReadOnlyList<Preishinweis> Hinweise, IReadOnlyList<Preisschritt> Rechenweg);

/// <summary>
/// Verkaufspreise des aktiven Mandanten. Rechte prüft der Aufrufer (<see cref="PreiseRechte.ListeSehen"/>).
/// </summary>
public interface IPreisAuskunft
{
    Task<Preisergebnis> PreisAsync(Preisanfrage anfrage, CancellationToken ct = default);
}

/// <summary>Schlüssel, die Aufrufer der Auskunft brauchen.</summary>
public static class PreiseRechte
{
    public const string ListeSehen = "preise.liste.sehen";
}
