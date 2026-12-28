namespace TwErp.Angebot.Domain;

/// <summary>Was ein neues Angebot aus einem alten übernimmt.</summary>
public enum Kopierart
{
    /// <summary>Das ganze Angebot, etwa als Vorlage oder für einen anderen Kunden.</summary>
    Alles,

    /// <summary>Was der Kunde nach einer Teilabsage oder Teilbestellung noch nicht bestellt hat.</summary>
    Offene,
}

/// <summary>Position des alten Angebots, soweit sie für die Auswahl zählt.</summary>
/// <param name="Mengen">Angebotene Mengen; leer bei Text.</param>
public sealed record Kopierposten(Guid Id, int Nummer, bool Einmalkosten, Zaehlweise Zaehlweise, Guid? Bezug, Positionsantwort? Antwort, decimal? Bestellt, IReadOnlyList<decimal> Mengen);

/// <summary>Vorschlag zu einer Position.</summary>
/// <param name="Uebernehmen">Vorausgewählt.</param>
/// <param name="Grund">Warum sie nicht vorausgewählt ist.</param>
/// <param name="Restmenge">Nicht bestellte Menge; sie tritt an die Stelle der angebotenen.</param>
public sealed record Kopiervorschlag(Guid Id, bool Uebernehmen, string? Grund = null, decimal? Restmenge = null);

/// <summary>Auswahl der Positionen beim Kopieren, ohne Datenbank.</summary>
public static class Kopierregeln
{
    public static IReadOnlyList<Kopiervorschlag> Vorschlag(Kopierart art, IReadOnlyList<Kopierposten> posten)
    {
        ArgumentNullException.ThrowIfNull(posten);
        return art == Kopierart.Alles ? [.. posten.Select(p => new Kopiervorschlag(p.Id, true))] : Offene(posten);
    }

    /// <summary>Gibt es nach einer Teilabsage oder Teilbestellung etwas zu übernehmen? Eine nicht bestellte Teilmenge zählt mit.</summary>
    public static bool HatOffene(IReadOnlyList<Kopierposten> posten) =>
        posten.Any(p => p.Antwort is not null) && Offene(posten).Any(v => v.Uebernehmen || v.Restmenge is not null);

    /// <summary>
    /// Ist etwas bestellt, ist alles Übrige offen, auch was mit der Bestellung als nicht gewollt festgehalten ist. Ist nur abgesagt, ist offen, wozu noch nichts gesagt ist. Von einer Gruppe aus Hauptposition und
    /// Alternativen geht genau eine; ist sie bestellt, ist die Gruppe erledigt. Einmalkosten folgen ihrem Teil.
    /// </summary>
    private static List<Kopiervorschlag> Offene(IReadOnlyList<Kopierposten> posten)
    {
        var alle = posten.ToDictionary(p => p.Id);
        var bestellung = posten.Any(p => p.Antwort == Positionsantwort.Bestellt);
        Guid Gruppe(Kopierposten p) => p.Zaehlweise == Zaehlweise.Alternative && p.Bezug is { } b && alle.ContainsKey(b) ? b : p.Id;
        var bestellt = posten.Where(p => p.Antwort == Positionsantwort.Bestellt && !p.Einmalkosten).GroupBy(Gruppe).ToDictionary(g => g.Key, g => g.First());

        Kopiervorschlag Teil(Kopierposten p)
        {
            if (p.Mengen.Count == 0)
            {
                return new(p.Id, false, "Text");
            }
            if (p.Antwort == Positionsantwort.Bestellt)
            {
                // Mehrere Mengen sind eine Auswahl, kein gemeinsamer Bedarf: Dort zählt nur, was unter der kleinsten bleibt.
                return p is { Einmalkosten: false, Bestellt: { } menge } && p.Mengen.Min() - menge is > 0 and var rest
                    ? new(p.Id, false, $"{Angebotstext.Zahl(menge)} von {Angebotstext.Zahl(p.Mengen.Min())} sind bestellt", rest) : new(p.Id, false, "bestellt");
            }
            if (bestellt.TryGetValue(Gruppe(p), out var statt))
            {
                return new(p.Id, false, $"stattdessen ist Position {statt.Nummer} bestellt");
            }
            if (!bestellung && p.Antwort == Positionsantwort.Abgesagt)
            {
                return new(p.Id, false, "abgesagt");
            }
            return p.Zaehlweise == Zaehlweise.Optional ? new(p.Id, false, "war nur auf Wunsch angeboten") : new(p.Id, true);
        }

        var teile = posten.Where(p => !Folgt(p, alle)).ToDictionary(p => p.Id, Teil);
        return [.. posten.Select(p => teile.TryGetValue(p.Id, out var selbst) ? selbst : FolgtTeil(p, teile[p.Bezug!.Value], alle[p.Bezug.Value]))];
    }

    private static Kopiervorschlag FolgtTeil(Kopierposten p, Kopiervorschlag teil, Kopierposten zu) =>
        teil.Uebernehmen ? new(p.Id, true) : new(p.Id, false, zu.Antwort == Positionsantwort.Bestellt ? $"mit Position {zu.Nummer} bestellt" : $"gehört zu Position {zu.Nummer}");

    private static bool Folgt(Kopierposten p, Dictionary<Guid, Kopierposten> alle) => p is { Einmalkosten: true, Bezug: { } b } && b != p.Id && alle.TryGetValue(b, out var zu) && !zu.Einmalkosten;

    /// <summary>Einmalkosten, deren Teil nicht mitkommt, bleiben weg.</summary>
    public static HashSet<Guid> Auswahl(IReadOnlyList<Kopierposten> posten, IReadOnlySet<Guid> gewaehlt)
    {
        var alle = posten.ToDictionary(p => p.Id);
        return [.. posten.Where(p => gewaehlt.Contains(p.Id) && (!Folgt(p, alle) || gewaehlt.Contains(p.Bezug!.Value))).Select(p => p.Id)];
    }

    /// <summary>
    /// Zählweise und Hauptposition nach der Auswahl: Fehlt die Hauptposition, wird die erste ihrer Alternativen zur Hauptposition der übrigen; eine Wunschposition steht dann für sich.
    /// </summary>
    public static IReadOnlyDictionary<Guid, (Zaehlweise Zaehlweise, Guid? Bezug)> Bezuege(IReadOnlyList<Kopierposten> posten, IReadOnlySet<Guid> gewaehlt)
    {
        ArgumentNullException.ThrowIfNull(posten);
        var ersatz = posten.Where(p => gewaehlt.Contains(p.Id) && p is { Zaehlweise: Zaehlweise.Alternative, Bezug: { } b } && !gewaehlt.Contains(b))
            .GroupBy(p => p.Bezug!.Value).ToDictionary(g => g.Key, g => g.MinBy(p => p.Nummer)!.Id);
        return posten.Where(p => gewaehlt.Contains(p.Id)).ToDictionary(p => p.Id, p =>
        {
            var bezug = p.Bezug is not { } b ? null : gewaehlt.Contains(b) ? b : ersatz.TryGetValue(b, out var neu) ? neu : (Guid?)null;
            return bezug == p.Id || (bezug is null && p.Zaehlweise == Zaehlweise.Alternative) ? (Zaehlweise.Normal, (Guid?)null) : (p.Zaehlweise, bezug);
        });
    }

    /// <summary>Änderung des Preises je Einheit in %, positiv = teurer; auf eine Nachkommastelle. 35,22 je 10 → 3,70 je 1: +5,1 %.</summary>
    public static decimal? Aenderung(decimal? alt, int altJe, decimal? neu, int neuJe) =>
        alt is { } a and > 0 && neu is { } n ? Math.Round(((n / neuJe) - (a / altJe)) / (a / altJe) * 100m, 1, MidpointRounding.AwayFromZero) : null;
}
