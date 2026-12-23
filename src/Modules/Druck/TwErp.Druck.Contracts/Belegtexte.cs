namespace TwErp.Druck.Contracts;

/// <summary>Wo ein Textbaustein steht.</summary>
public enum Textplatz
{
    Kopf,
    Fuss,
    Position,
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
