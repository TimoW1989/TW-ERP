namespace TwErp.Partner.Domain;

/// <summary>Partner, der für einen Freitext in Frage kommt.</summary>
/// <param name="Nachfolger">Nummer, die an die Stelle dieses gesperrten Satzes tritt.</param>
internal sealed record Zuordnungskandidat(string Nummer, string Name, string? Name2, string Kurzname, string? Debitorennummer, string? Kreditorennummer, bool Gesperrt, string? Nachfolger);

/// <param name="Eindeutig">Sicher genug, um ihn gesammelt zu übernehmen; bestätigt wird trotzdem.</param>
internal sealed record Zuordnungsvorschlag(string Nummer, string Grund, bool Eindeutig);

/// <summary>
/// Vorschläge zu einem Freitext mit Begründung. Es wird nie von selbst zugeordnet; „eindeutig“ ist ein Vorschlag nur, wenn kein zweiter Partner
/// ebenso gut passt.
/// </summary>
internal sealed class Zuordnungsregel
{
    private const int Hoechstens = 3;
    private const double Mindestaehnlichkeit = 0.45;

    private sealed record Merkmale(Zuordnungskandidat Partner, string Kurzform, string Kurzschluessel, string Namensschluessel, string Zahlen, IReadOnlySet<string> Gruppen);

    private readonly List<Merkmale> _partner;
    private readonly Dictionary<string, Zuordnungskandidat> _nummern;

    public Zuordnungsregel(IEnumerable<Zuordnungskandidat> partner)
    {
        _partner = [.. partner.Select(p =>
        {
            var schluessel = Namensform.Schluessel(p.Name);
            return new Merkmale(p, Kurzform(p.Kurzname), Namensform.Schluessel(p.Kurzname), schluessel, Aehnlichkeit.Zahlen(schluessel), Aehnlichkeit.Gruppen(schluessel));
        })];
        _nummern = _partner.ToDictionary(m => m.Partner.Nummer, m => m.Partner, StringComparer.Ordinal);
    }

    /// <summary>Schreibweisen mit demselben Schlüssel stehen in der Liste zusammen; Texte nur aus Zeichen oder Rechtsform bleiben für sich.</summary>
    public static string Gruppenschluessel(string text) => Namensform.Schluessel(text) is { Length: > 0 } s ? s : text.Trim();

    /// <param name="frueher">Partner, denen genau dieser Text schon zugeordnet wurde.</param>
    public IReadOnlyList<Zuordnungsvorschlag> Vorschlagen(string text, IReadOnlyCollection<string>? frueher = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (kurz, schluessel) = (Kurzform(text), Namensform.Schluessel(text));
        var (zahlen, gruppen) = (Aehnlichkeit.Zahlen(schluessel), Aehnlichkeit.Gruppen(schluessel));
        var worte = text.Split([' ', ',', ';', '(', ')', '/', ':'], StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var treffer = new List<(string Nummer, double Guete, string Grund)>();
        foreach (var m in _partner)
        {
            var p = m.Partner;
            (double, string)? befund =
                frueher?.Contains(p.Nummer) == true ? (5, "diese Schreibweise ist ihm schon zugeordnet")
                : worte.Contains(p.Nummer) ? (4.5, "die Partnernummer steht im Text")
                : p.Debitorennummer is { } d && worte.Contains(d) ? (4.5, $"die Debitorennummer {d} steht im Text")
                : p.Kreditorennummer is { } k && worte.Contains(k) ? (4.5, $"die Kreditorennummer {k} steht im Text")
                : kurz == m.Kurzform ? (4, "gleicher Kurzname")
                : schluessel.Length > 0 && schluessel == m.Namensschluessel ? (3, "gleicher Name ohne Rechtsform")
                : schluessel.Length > 0 && schluessel == m.Kurzschluessel ? (3, "gleicher Kurzname in anderer Schreibweise")
                : schluessel.Length == 0 || zahlen != m.Zahlen ? null
                : Math.Min(schluessel.Length, m.Namensschluessel.Length) >= Dublettenregel.MindestlaengeTeil
                    && (m.Namensschluessel.StartsWith(schluessel, StringComparison.Ordinal) || schluessel.StartsWith(m.Namensschluessel, StringComparison.Ordinal)) ? (1.5, "der Name beginnt gleich")
                : Aehnlichkeit.Zwischen(gruppen, m.Gruppen) is >= Mindestaehnlichkeit and var w ? (w, $"ähnlicher Name ({w * 100:0} %)")
                : null;
            if (befund is not { } b || Geltend(p) is not { } gilt)
            {
                continue;
            }
            treffer.Add((gilt.Nummer, b.Item1, gilt == p ? b.Item2 : $"{b.Item2}: {p.Nummer} {p.Kurzname}, ersetzt durch {gilt.Nummer}"));
        }
        // Führt ein ersetzter Satz zum selben Partner, zählt der bessere Grund.
        var beste = treffer.GroupBy(t => t.Nummer, StringComparer.Ordinal).Select(g => g.MaxBy(t => t.Guete)).OrderByDescending(t => t.Guete).ThenBy(t => t.Nummer, StringComparer.Ordinal).ToList();
        return [.. beste.Take(Hoechstens).Select((t, i) => new Zuordnungsvorschlag(t.Nummer, t.Grund, i == 0 && t.Guete >= 3 && (beste.Count == 1 || beste[1].Guete < 3)))];
    }

    /// <summary>Nicht gesperrter Partner, zu dem dieser führt; null, wenn die Kette an einem gesperrten endet.</summary>
    private Zuordnungskandidat? Geltend(Zuordnungskandidat p)
    {
        for (var i = 0; i < 10; i++)
        {
            if (!p.Gesperrt)
            {
                return p;
            }
            if (p.Nachfolger is null || !_nummern.TryGetValue(p.Nachfolger, out var naechster))
            {
                return null;
            }
            p = naechster;
        }
        return null;
    }

    private static string Kurzform(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
}
