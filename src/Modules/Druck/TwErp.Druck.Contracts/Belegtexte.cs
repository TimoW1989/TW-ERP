namespace TwErp.Druck.Contracts;

/// <summary>Wo ein Textbaustein steht.</summary>
public enum Textplatz
{
    Kopf,
    Fuss,
    Position,

    // Feste Sätze bei den Konditionen und Positionen. Ohne Baustein gilt der Satz ab Werk; nur die Verpackung hat keinen.

    /// <summary>Hinweis auf Nettopreise.</summary>
    Nettohinweis,

    /// <summary>Beginn der Zahlungs- und Skontofrist.</summary>
    Zahlungsfrist,
    Verpackung,

    /// <summary>Preis für Mengen zwischen den angebotenen Staffeln.</summary>
    Zwischenmengen,

    /// <summary>„ab Auftragsbestätigung“.</summary>
    Lieferbeginn,

    /// <summary>„ab Eingang des beigestellten Materials“.</summary>
    Materialeingang,

    /// <summary>Bezahltes Werkzeug gehört dem Kunden.</summary>
    EigentumKunde,

    /// <summary>Bezahltes Werkzeug bleibt beim Lieferanten.</summary>
    EigentumLieferant,

    /// <summary>Wie der Kunde bestellt.</summary>
    Bestellweg,

    /// <summary>Satz über der Tabelle der Abweichungen von der Bestellung.</summary>
    Abweichungen,

    /// <summary>Satz über der Tabelle der Änderungen gegenüber der vorigen Version.</summary>
    Aenderungen,
}

/// <summary>Werte für die Platzhalter; der Katalog ist fest. Eine Zeile mit fehlendem Wert entfällt.</summary>
public sealed record Belegtextwerte(string? Ansprechpartner = null, string? Kundenreferenz = null, DateOnly? GueltigBis = null);

/// <summary>Textbaustein mit gefüllten Platzhaltern. Der Aufrufer speichert den fertigen Text am Beleg, nicht die Kennung.</summary>
/// <param name="Vorgabe">Höchstens einer der Liste: die Vorgabe des Partners, sonst die allgemeine.</param>
/// <param name="Fehlend">Platzhalter ohne Wert; ihre Zeilen fehlen im Text.</param>
public sealed record Belegtext(string Kennung, string Bezeichnung, string Text, bool Vorgabe, IReadOnlyList<string> Fehlend);

/// <summary>Textbausteine des Mandanten (Pflege: OVT1).</summary>
public interface IBelegtexte
{
    /// <summary>Passende Bausteine, die Vorgabe zuerst; Bausteine anderer Partner nie.</summary>
    /// <param name="partner">Partnernummer des Empfängers, wenn zugeordnet.</param>
    Task<IReadOnlyList<Belegtext>> PassendeAsync(Belegart art, Textplatz platz, Belegsprache sprache, string? partner, Belegtextwerte werte, CancellationToken ct = default);
}
