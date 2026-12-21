namespace TwErp.Kalkulation.Domain;

/// <summary>
/// Vorgabe der Verrechnung je Einmalkostenart (Konzept 3.5, Frage 2 entschieden 21.12.2026: Empfehlung (a)). Werkzeug und
/// Vorrichtung werden in der Lohnfertigung meist getrennt angeboten, Programmier- und Erstmusteraufwand verschwindet im
/// Stückpreis. Die Vorgabe spart Klicks; der Kalkulator wählt je Position frei. Änderungen nur hier – die Oberfläche
/// liest die Tabelle über <c>GET /api/kalkulation/vorgaben</c>.
/// </summary>
public static class Einmalkostenvorgaben
{
    /// <summary>Verrechnung, die eine neue Position der Art vorbelegt bekommt.</summary>
    public static IReadOnlyDictionary<Einmalkostenart, Verrechnung> Verrechnung { get; } = new Dictionary<Einmalkostenart, Verrechnung>
    {
        [Einmalkostenart.Programmierung] = Domain.Verrechnung.Umlegen,
        [Einmalkostenart.Vorrichtung] = Domain.Verrechnung.Separat,
        [Einmalkostenart.Werkzeug] = Domain.Verrechnung.Separat,
        [Einmalkostenart.Erstmuster] = Domain.Verrechnung.Umlegen,
        [Einmalkostenart.Sonstiges] = Domain.Verrechnung.Umlegen,
    };

    /// <summary>Vorgabe für eine Art (fehlt sie in der Tabelle: umlegen, damit nichts unter den Tisch fällt).</summary>
    public static Verrechnung Fuer(Einmalkostenart art) => Verrechnung.TryGetValue(art, out var v) ? v : Domain.Verrechnung.Umlegen;
}
