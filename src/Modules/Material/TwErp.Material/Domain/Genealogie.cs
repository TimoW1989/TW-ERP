namespace TwErp.Material.Domain;

/// <summary>Kante Eltern → Kind mit der verwendeten Teilmenge der Eltern-Charge.</summary>
public sealed record Chargenkante(Guid Eltern, Guid Kind, decimal Menge, string Einheit, decimal MasseKg);

/// <summary>
/// Knoten der aufgelösten Kette: <paramref name="Charge"/> in <paramref name="Ebene"/> (1 = direkt), erreicht über
/// <paramref name="Ueber"/>; <paramref name="Pfad"/> von der Startcharge bis hierher. Ein Knoten erscheint je Weg einmal
/// (Baum wie im Verwendungsnachweis).
/// </summary>
public sealed record Genealogieknoten(Guid Charge, int Ebene, Guid Ueber, decimal Menge, string Einheit, decimal MasseKg, IReadOnlyList<Guid> Pfad);

/// <summary>Aufgelöste Kette; <paramref name="Abgeschnitten"/> = es gäbe Knoten unterhalb der Tiefengrenze.</summary>
public sealed record Genealogieergebnis(IReadOnlyList<Genealogieknoten> Knoten, bool Abgeschnitten)
{
    public IReadOnlySet<Guid> Chargen => Knoten.Select(k => k.Charge).ToHashSet();
}

/// <summary>
/// Genealogie als reine Funktion über einer Kantenliste (Konzept 4.3), gleiche Logik wie die rekursive Abfrage in der
/// Datenbank: rückwärts (woraus?) und vorwärts (wohin?), Tiefe höchstens <see cref="MaxTiefe"/>, Ringe werden nicht
/// verfolgt. <see cref="WuerdeRingBilden"/> prüft einen neuen Bezug vor dem Sichern.
/// </summary>
public static class Genealogie
{
    public const int MaxTiefe = 50;

    public static Genealogieergebnis Rueckwaerts(Guid start, IReadOnlyCollection<Chargenkante> kanten, int maxTiefe = MaxTiefe) =>
        Aufloesen(start, kanten, rueckwaerts: true, maxTiefe);

    public static Genealogieergebnis Vorwaerts(Guid start, IReadOnlyCollection<Chargenkante> kanten, int maxTiefe = MaxTiefe) =>
        Aufloesen(start, kanten, rueckwaerts: false, maxTiefe);

    /// <summary>Eltern = Kind oder Eltern schon Nachfahre des Kindes ⇒ der Bezug schlösse einen Ring.</summary>
    public static bool WuerdeRingBilden(Guid eltern, Guid kind, IReadOnlyCollection<Chargenkante> kanten) =>
        eltern == kind || Vorwaerts(kind, kanten, int.MaxValue).Chargen.Contains(eltern);

    private static Genealogieergebnis Aufloesen(Guid start, IReadOnlyCollection<Chargenkante> kanten, bool rueckwaerts, int maxTiefe)
    {
        ArgumentNullException.ThrowIfNull(kanten);
        var nachbarn = kanten.GroupBy(k => rueckwaerts ? k.Kind : k.Eltern).ToDictionary(g => g.Key, g => g.OrderBy(k => rueckwaerts ? k.Eltern : k.Kind).ToList());
        var knoten = new List<Genealogieknoten>();
        var abgeschnitten = false;
        var stapel = new Stack<(Guid Charge, int Ebene, List<Guid> Pfad)>();
        stapel.Push((start, 0, [start]));
        while (stapel.Count > 0)
        {
            var (charge, ebene, pfad) = stapel.Pop();
            if (!nachbarn.TryGetValue(charge, out var naechste))
            {
                continue;
            }
            if (ebene >= maxTiefe)
            {
                abgeschnitten |= naechste.Any(k => !pfad.Contains(rueckwaerts ? k.Eltern : k.Kind));
                continue;
            }
            // Umgekehrt auf den Stapel, damit die Ausgabe in Kantenreihenfolge (Tiefe zuerst) entsteht.
            foreach (var k in Enumerable.Reverse(naechste))
            {
                var ziel = rueckwaerts ? k.Eltern : k.Kind;
                if (pfad.Contains(ziel))
                {
                    continue;
                }
                List<Guid> weiter = [.. pfad, ziel];
                stapel.Push((ziel, ebene + 1, weiter));
            }
            foreach (var k in naechste)
            {
                var ziel = rueckwaerts ? k.Eltern : k.Kind;
                if (!pfad.Contains(ziel))
                {
                    knoten.Add(new(ziel, ebene + 1, charge, k.Menge, k.Einheit, k.MasseKg, [.. pfad, ziel]));
                }
            }
        }
        return new(knoten, abgeschnitten);
    }
}
