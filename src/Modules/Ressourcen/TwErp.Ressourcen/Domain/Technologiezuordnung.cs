using TwErp.Ressourcen.Contracts;

namespace TwErp.Ressourcen.Domain;

/// <summary>
/// Technologien eines Arbeitsplatzes: eigene Liste (erste = Haupttechnologie) oder die Vorgabe der Arbeitsplatzgruppe.
/// Gespeichert als Text „drehen,fraesen“; so steht die Änderung lesbar im Änderungsprotokoll.
/// </summary>
public static class Technologiezuordnung
{
    public const int KennungMaxLaenge = 30;
    public const int ListeMaxLaenge = 200;

    /// <summary>Liste zum Speichern: getrimmt, ohne Leereinträge.</summary>
    public static string ZuText(IEnumerable<string?>? technologien) =>
        string.Join(',', (technologien ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim()));

    public static IReadOnlyList<string> AusText(string? text) =>
        string.IsNullOrEmpty(text) ? [] : text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Wirksame Technologien: eigene vor Vorgabe der Gruppe; leer = Technologie fehlt.</summary>
    public static IReadOnlyList<string> Wirksam(string? eigene, string? gruppe) =>
        AusText(eigene) is { Count: > 0 } liste ? liste : string.IsNullOrEmpty(gruppe) ? [] : [gruppe];

    /// <summary>Fehlermeldung oder null: Kennungen aus dem Katalog, keine doppelt, „Sonstige“ nur allein.</summary>
    public static string? Pruefe(IEnumerable<string?>? technologien)
    {
        var liste = AusText(ZuText(technologien));
        if (liste.FirstOrDefault(t => Technologie.Finde(t) is null) is { } unbekannt)
        {
            return $"Technologie „{unbekannt}“ ist unbekannt.";
        }
        if (liste.Distinct(StringComparer.Ordinal).Count() != liste.Count)
        {
            return "Eine Technologie ist doppelt gewählt.";
        }
        return liste.Count > 1 && liste.Contains(Technologie.Sonstige)
            ? "„Sonstige“ (nur Zeitvorgabe) steht allein, nicht neben anderen Technologien."
            : null;
    }

    /// <summary>Technologie einer Gruppe: höchstens eine aus dem Katalog.</summary>
    public static string? PruefeGruppe(string? technologie) =>
        string.IsNullOrWhiteSpace(technologie) || Technologie.Finde(technologie.Trim()) is not null ? null : $"Technologie „{technologie}“ ist unbekannt.";
}
