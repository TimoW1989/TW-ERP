using TwErp.Fertigung.Contracts;

namespace TwErp.Qualitaet.Domain;

/// <summary>Grund aus dem gemeinsamen Katalog.</summary>
/// <param name="MitBefund">Wer ihn meldet, bekommt einen Befund dazu. „In Klärung“ bekommt immer einen: Darüber muss jemand entscheiden.</param>
internal sealed record Fehlergrund(string Schluessel, Grundart Art, string Bezeichnung, bool Gesperrt, bool MitBefund);

/// <summary>Die eine Quelle für Fehler und Gründe: was die Fertigung mitbringt, der Störgrund der Qualität und darüber die gepflegten Zeilen. Gelöscht wird nie, denn an alten Meldungen steht der Schlüssel.</summary>
internal static class Fehlerkatalog
{
    /// <summary>Störgrund, mit dem der Werker am Gerät einen Befund meldet.</summary>
    public const string Stoergrund = "S_QUALITAET";

    /// <summary>Einrichtteile fallen bei jedem Auftrag an und sind kein Fehler.</summary>
    private const string Einrichtteil = "EINRICHTEN";

    public static IReadOnlyList<Grund> Eigene { get; } = [new(Stoergrund, Grundart.Stoerung, "Teil oder Material nicht in Ordnung")];

    public static bool BefundAbWerk(Grund g) => g.Schluessel == Stoergrund || (g.Art is Grundart.Ausschuss or Grundart.Nacharbeit or Grundart.Klaerung && g.Schluessel != Einrichtteil);

    /// <param name="grundlage">Gründe der Fertigung, in ihrer Reihenfolge.</param>
    /// <param name="gepflegt">Eigene Zeilen; gleicher Schlüssel geht vor.</param>
    public static IReadOnlyList<Fehlergrund> Mit(IReadOnlyList<Grund> grundlage, IEnumerable<Fehlergrund> gepflegt)
    {
        var eigene = gepflegt.ToDictionary(g => g.Schluessel, StringComparer.Ordinal);
        var bekannt = grundlage.Concat(Eigene.Where(e => grundlage.All(g => g.Schluessel != e.Schluessel)));
        return [.. bekannt.Select(g => eigene.Remove(g.Schluessel, out var e) ? e : new Fehlergrund(g.Schluessel, g.Art, g.Bezeichnung, g.Gesperrt, BefundAbWerk(g))), .. eigene.Values.OrderBy(g => g.Art).ThenBy(g => g.Bezeichnung, StringComparer.Ordinal)];
    }

    /// <summary>Gründe, die einen Fehler am Teil beschreiben und deshalb an einem Befund von Hand stehen können.</summary>
    public static bool IstFehler(Grundart art) => art is Grundart.Ausschuss or Grundart.Nacharbeit or Grundart.Klaerung;
}
