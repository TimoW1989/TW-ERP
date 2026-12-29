using TwErp.Fertigung.Contracts;

namespace TwErp.Fertigung.Domain;

/// <summary>Gründe für Ausschuss, Nacharbeit, Klärung, Unterbrechung und Störung.</summary>
public static class Grundregeln
{
    /// <summary>Gelten ohne Pflege; OCO1 kann sie umbenennen und sperren.</summary>
    public static IReadOnlyList<Grund> AbWerk { get; } =
    [
        new("MASS", Grundart.Ausschuss, "Maß nicht eingehalten"),
        new("OBERFLAECHE", Grundart.Ausschuss, "Oberfläche beschädigt"),
        new("MATERIAL", Grundart.Ausschuss, "Materialfehler"),
        new("EINRICHTEN", Grundart.Ausschuss, "Einrichtteil"),
        new("WERKZEUGBRUCH", Grundart.Ausschuss, "Werkzeugbruch"),
        new("N_ENTGRATEN", Grundart.Nacharbeit, "Entgraten"),
        new("N_MASS", Grundart.Nacharbeit, "Maß nacharbeiten"),
        new("N_OBERFLAECHE", Grundart.Nacharbeit, "Oberfläche nacharbeiten"),
        new("K_PRUEFEN", Grundart.Klaerung, "Prüfung offen"),
        new("K_KUNDE", Grundart.Klaerung, "Rückfrage beim Kunden"),
        new("U_PAUSE", Grundart.Unterbrechung, "Schichtende"),
        new("U_EILAUFTRAG", Grundart.Unterbrechung, "Eilauftrag dazwischen"),
        new("U_MATERIAL", Grundart.Unterbrechung, "Material fehlt"),
        new("S_MASCHINE", Grundart.Stoerung, "Maschine steht"),
        new("S_WERKZEUGBRUCH", Grundart.Stoerung, "Werkzeug gebrochen"),
        new("S_WERKZEUG", Grundart.Stoerung, "Werkzeug fehlt"),
        new("S_PROGRAMM", Grundart.Stoerung, "Programm fehlt oder falsch"),
        new("S_ZEICHNUNG", Grundart.Stoerung, "Zeichnung unklar"),
    ];

    /// <summary>Katalog ab Werk mit den eigenen Zeilen darüber.</summary>
    public static IReadOnlyList<Grund> Mit(IEnumerable<Grund> eigene)
    {
        var gepflegt = eigene.ToDictionary(g => g.Schluessel, StringComparer.Ordinal);
        return [.. AbWerk.Select(g => gepflegt.Remove(g.Schluessel, out var e) ? e : g), .. gepflegt.Values.OrderBy(g => g.Art).ThenBy(g => g.Bezeichnung, StringComparer.CurrentCulture)];
    }
}
