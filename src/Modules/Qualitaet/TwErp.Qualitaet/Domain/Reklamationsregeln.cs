namespace TwErp.Qualitaet.Domain;

internal enum Reklamationsstatus
{
    Offen,
    Abgeschlossen,
}

/// <summary>Wozu eine Maßnahme dient; im 8D-Bericht die Schritte D3, D5 und D7.</summary>
internal enum Massnahmenart
{
    /// <summary>Schützt den Kunden sofort, z. B. Bestand aussortieren.</summary>
    Sofort,

    /// <summary>Beseitigt die Ursache.</summary>
    Abstellen,

    /// <summary>Verhindert denselben Fehler an anderer Stelle.</summary>
    Vorbeugen,
}

internal enum Massnahmenstatus
{
    Offen,

    /// <summary>Erledigt; die Wirksamkeit ist noch zu prüfen.</summary>
    Pruefen,
    Erledigt,

    /// <summary>Hat nichts gebracht: Es braucht eine andere.</summary>
    Unwirksam,
    Entfallen,
}

/// <summary>Stand einer Maßnahme, soweit er für den Abschluss zählt.</summary>
internal sealed record Massnahmenstand(int Nr, Massnahmenart Art, Massnahmenstatus Status);

internal static class Reklamationsregeln
{
    public const int FristMaxTage = 365;

    /// <summary>Kalendertage bis zur Antwort, wenn niemand etwas anderes einstellt.</summary>
    public const int FristTage = 14;

    /// <summary>So lange läuft eine Maßnahme, bevor jemand ihre Wirkung beurteilt.</summary>
    public const int WirksamkeitTage = 30;

    public static Massnahmenstatus Status(bool entfallen, DateTimeOffset? erledigt, DateOnly? pruefenAm, bool? wirksam) =>
        entfallen ? Massnahmenstatus.Entfallen
        : erledigt is null ? Massnahmenstatus.Offen
        : wirksam == false ? Massnahmenstatus.Unwirksam
        : wirksam is null && pruefenAm is not null ? Massnahmenstatus.Pruefen : Massnahmenstatus.Erledigt;

    /// <summary>Was dem Abschluss noch fehlt, in Klartext; leer = nichts. Traf die Beanstandung nicht zu, genügt die Begründung.</summary>
    public static IReadOnlyList<string> Hindernisse(bool berechtigt, string? ursache, string? abschluss, IReadOnlyCollection<Massnahmenstand> massnahmen)
    {
        List<string> fehlt = [];
        foreach (var m in massnahmen.Where(m => m.Status == Massnahmenstatus.Offen).OrderBy(m => m.Nr))
        {
            fehlt.Add($"Maßnahme {m.Nr} ist noch offen.");
        }
        if (!berechtigt)
        {
            if (abschluss is null)
            {
                fehlt.Add("Bitte kurz begründen, warum die Beanstandung nicht zutrifft (Abschluss).");
            }
            return fehlt;
        }
        foreach (var m in massnahmen.Where(m => m.Status == Massnahmenstatus.Pruefen).OrderBy(m => m.Nr))
        {
            fehlt.Add($"Die Wirksamkeit von Maßnahme {m.Nr} ist noch nicht geprüft.");
        }
        // Eine unwirksame ist erst ausgeglichen, wenn danach eine andere derselben Art gegriffen hat.
        foreach (var m in massnahmen.Where(m => m.Status == Massnahmenstatus.Unwirksam && !massnahmen.Any(x => x.Art == m.Art && x.Nr > m.Nr && x.Status is not Massnahmenstatus.Entfallen)).OrderBy(m => m.Nr))
        {
            fehlt.Add($"Maßnahme {m.Nr} war nicht wirksam. Bitte eine andere anlegen.");
        }
        if (ursache is null)
        {
            fehlt.Add("Die Ursache fehlt.");
        }
        if (!massnahmen.Any(m => m.Art == Massnahmenart.Abstellen && m.Status is not Massnahmenstatus.Entfallen))
        {
            fehlt.Add("Es gibt noch keine Abstellmaßnahme.");
        }
        return fehlt;
    }
}
