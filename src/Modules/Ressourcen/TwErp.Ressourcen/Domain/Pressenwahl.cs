namespace TwErp.Ressourcen.Domain;

/// <summary>Plattenpresse mit den gepflegten Grenzen; was fehlt, ist null.</summary>
public sealed record Presse(string Nummer, string Bezeichnung, bool Gesperrt, int? Etagen, decimal? DickeVonMm, decimal? DickeBisMm)
{
    public Dickenbereich? Bereich => DickeVonMm is { } von && DickeBisMm is { } bis ? new(von, bis) : null;
}

/// <summary>Pressform mit Format. <paramref name="Status"/> ist der lesbare Status, wenn sie gerade nicht verwendbar ist, sonst null.</summary>
public sealed record Pressform(string Nummer, string Bezeichnung, string? Presse, int LaengeMm, int BreiteMm, string? Status = null);

/// <summary>Gesuchte Platte; ohne Format zählt jede Form.</summary>
/// <param name="MasshaltigBisMm">Pressblank: so dick darf die Platte werden; null = gehobelt.</param>
public sealed record Pressanfrage(decimal RohdickeMm, decimal? LaengeMm, decimal? BreiteMm, decimal? MasshaltigBisMm = null);

/// <param name="Gruende">Warum die Presse nicht geht; leer = geeignet.</param>
/// <param name="Formen">Verwendbare Formen, in die das Format passt, die kleinste zuerst.</param>
/// <param name="Zeit">Gepflegte Presszeit; null = keine.</param>
public sealed record Pressenurteil(Presse Presse, IReadOnlyList<string> Gruende, IReadOnlyList<Pressform> Formen, Presszeit? Zeit)
{
    public bool Geeignet => Gruende.Count == 0;
}

/// <summary>Auskunft „Welche Presse kann das?“: prüft jede Presse gegen Rohdicke und Format und nennt alle Hindernisse, nicht nur das erste.
/// Geeignete stehen vorn, die schnellste je Platte zuerst; ohne Zeit dahinter, bei Gleichstand nach Nummer.</summary>
public static class Pressenwahl
{
    public static IReadOnlyList<Pressenurteil> Waehle(Pressanfrage anfrage, IEnumerable<Presse> pressen, IReadOnlyList<Pressform> formen, IReadOnlyList<Presszeit> zeiten)
    {
        ArgumentNullException.ThrowIfNull(anfrage);
        return [.. pressen.Select(p => Beurteile(anfrage, p, [.. formen.Where(f => f.Presse == p.Nummer)], zeiten))
            .OrderByDescending(u => u.Geeignet).ThenBy(u => u.Geeignet ? u.Zeit?.JePlatteMin(u.Presse.Etagen) ?? decimal.MaxValue : 0m).ThenBy(u => u.Presse.Nummer, StringComparer.Ordinal)];
    }

    private static Pressenurteil Beurteile(Pressanfrage a, Presse p, IReadOnlyList<Pressform> formen, IReadOnlyList<Presszeit> zeiten)
    {
        var gruende = new List<string>();
        if (p.Gesperrt)
        {
            gruende.Add("Die Presse ist gesperrt.");
        }
        if (p.Bereich is not { } b)
        {
            gruende.Add("Der Dickenbereich ist nicht gepflegt (CR02).");
        }
        else if (a.RohdickeMm > b.BisMm)
        {
            gruende.Add($"Zu dick: Rohdicke {Presszeitregeln.Zahl(a.RohdickeMm)} mm, die Presse geht bis {Presszeitregeln.Zahl(b.BisMm)} mm.");
        }
        else if (a.RohdickeMm < b.VonMm)
        {
            gruende.Add($"Zu dünn: Rohdicke {Presszeitregeln.Zahl(a.RohdickeMm)} mm, die Presse beginnt bei {Presszeitregeln.Zahl(b.VonMm)} mm."
                + (b.VonMm <= a.MasshaltigBisMm ? $" Eine Platte mit {Presszeitregeln.Zahl(b.VonMm)} mm läge zwar noch in der Toleranz bis {Presszeitregeln.Zahl(a.MasshaltigBisMm.Value)} mm, geprüft wird aber die bestellte Dicke: Dafür {Presszeitregeln.Zahl(b.VonMm)} mm eingeben." : ""));
        }

        var passend = formen.Where(f => Passt(a, f)).OrderBy(f => (long)f.LaengeMm * f.BreiteMm).ThenBy(f => f.Nummer, StringComparer.Ordinal).ToList();
        var verwendbar = passend.Where(f => f.Status is null).ToList();
        if (formen.Count == 0)
        {
            gruende.Add("Der Presse ist keine Pressform zugeordnet (CF02).");
        }
        else if (passend.Count == 0)
        {
            var groesste = formen.MaxBy(f => (long)f.LaengeMm * f.BreiteMm)!;
            gruende.Add($"Das Format {Presszeitregeln.Zahl(a.LaengeMm!.Value)} × {Presszeitregeln.Zahl(a.BreiteMm!.Value)} mm passt in keine Form (größte: {Presszeitregeln.Zahl(groesste.LaengeMm)} × {Presszeitregeln.Zahl(groesste.BreiteMm)} mm).");
        }
        else if (verwendbar.Count == 0)
        {
            gruende.Add($"Keine passende Form ist verfügbar: {string.Join(", ", passend.Select(f => $"{f.Nummer} {f.Status}"))}.");
        }
        return new(p, gruende, verwendbar, Presszeitregeln.Finde(zeiten, p.Nummer, a.RohdickeMm));
    }

    /// <summary>Das Format passt in die Form, auch um 90° gedreht.</summary>
    private static bool Passt(Pressanfrage a, Pressform f) =>
        a is not { LaengeMm: { } l, BreiteMm: { } b } || (l <= f.LaengeMm && b <= f.BreiteMm) || (b <= f.LaengeMm && l <= f.BreiteMm);
}
