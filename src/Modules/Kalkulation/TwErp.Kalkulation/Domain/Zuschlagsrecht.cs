namespace TwErp.Kalkulation.Domain;

/// <summary>
/// Was an einer Kalkulation das Recht „Zuschläge und Gewinn ändern“ braucht: abweichende Satzübersteuerungen und bei einer
/// gesicherten Kalkulation der Wechsel des Schemas (es bringt andere Zuschläge mit). Eine neue Kalkulation darf jedes
/// aktive Schema mit dessen freigegebenen Sätzen nehmen.
/// </summary>
public static class Zuschlagsrecht
{
    /// <returns>Klartext der Änderung oder null, wenn das Recht nicht nötig ist.</returns>
    public static string? Aenderung(Kalkulationsauftrag neu, Kalkulationsauftrag? bisher)
    {
        ArgumentNullException.ThrowIfNull(neu);
        if (bisher?.Schema is { } alt && neu.Schema is { } schema && schema != alt)
        {
            return $"Kalkulationsschema {alt} durch {schema} ersetzt";
        }
        // Gleicher Satz mehrfach: der letzte gilt (wie im Rechenkern).
        var vorher = Werte(bisher?.Saetze);
        var nachher = Werte(neu.Saetze);
        var zeilen = vorher.Keys.Union(nachher.Keys)
            .Where(z => vorher.TryGetValue(z, out var a) != nachher.TryGetValue(z, out var b) || a != b)
            .Order(StringComparer.Ordinal).ToList();
        return zeilen.Count == 0 ? null : $"{(zeilen.Count == 1 ? "Satz in Zeile" : "Sätze in den Zeilen")} {string.Join(", ", zeilen)} geändert";
    }

    private static Dictionary<string, decimal> Werte(IReadOnlyList<Satzwert>? saetze)
    {
        var werte = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var s in saetze ?? [])
        {
            werte[s.Zeile] = s.Wert;
        }
        return werte;
    }
}
