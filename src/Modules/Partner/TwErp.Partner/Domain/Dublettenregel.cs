namespace TwErp.Partner.Domain;

/// <summary>Wie sicher ein Treffer ist; nur <see cref="Sicher"/> verlangt beim Anlegen einen Grund.</summary>
internal enum Dublettenstufe
{
    Moeglich,
    Wahrscheinlich,
    Sicher,
}

/// <summary>Angaben eines Partners, soweit sie dem Vergleich dienen; alles in Vergleichsform.</summary>
internal sealed record Dublettenmerkmale(string Namensschluessel, string? Plz, string? Ort, string? UstIdNr, IReadOnlyCollection<string> Domaenen, IReadOnlyCollection<string> Telefone);

internal sealed record Dublettenbefund(Dublettenstufe Stufe, IReadOnlyList<string> Gruende);

/// <summary>Hinweis „gibt es schon“, kein Verbot: Konzerne haben mehrere Werke mit gleichem Namen und gleicher Domäne.</summary>
internal static class Dublettenregel
{
    /// <summary>Ab dieser Länge zählt ein enthaltener Name als ähnlich („beispiel“ in „beispielapparatebau“).</summary>
    public const int MindestlaengeTeil = 5;

    /// <param name="aehnlichkeit">Trigramm-Ähnlichkeit der Namensschlüssel, 0 bis 1.</param>
    /// <returns>null = kein Hinweis.</returns>
    public static Dublettenbefund? Vergleiche(Dublettenmerkmale neu, Dublettenmerkmale vorhanden, double aehnlichkeit)
    {
        ArgumentNullException.ThrowIfNull(neu);
        ArgumentNullException.ThrowIfNull(vorhanden);
        var gruende = new List<string>();
        var stufe = Dublettenstufe.Moeglich;
        void Treffer(Dublettenstufe s, string grund)
        {
            gruende.Add(grund);
            stufe = s > stufe ? s : stufe;
        }

        if (neu.UstIdNr is not null && neu.UstIdNr == vorhanden.UstIdNr)
        {
            Treffer(Dublettenstufe.Sicher, "gleiche USt-IdNr.");
        }
        // Der Ort bestätigt einen Namen, allein sagt er nichts.
        var gleicherOrt = (neu.Plz is not null && neu.Plz == vorhanden.Plz) || (neu.Ort is not null && neu.Ort == vorhanden.Ort);
        var (a, b) = (neu.Namensschluessel, vorhanden.Namensschluessel);
        if (a.Length > 0 && a == b)
        {
            Treffer(gleicherOrt || neu.Ort is null || vorhanden.Ort is null ? Dublettenstufe.Wahrscheinlich : Dublettenstufe.Moeglich, gleicherOrt ? "gleicher Name und Ort" : "gleicher Name");
        }
        else if (aehnlichkeit >= 0.6 || (Math.Min(a.Length, b.Length) >= MindestlaengeTeil && (gleicherOrt || neu.Ort is null)
            && (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal))))
        {
            Treffer(Dublettenstufe.Moeglich, gleicherOrt ? "ähnlicher Name, gleicher Ort" : "ähnlicher Name");
        }
        if (neu.Domaenen.Intersect(vorhanden.Domaenen, StringComparer.Ordinal).Any())
        {
            Treffer(Dublettenstufe.Wahrscheinlich, "gleiche E-Mail-Domäne");
        }
        if (neu.Telefone.Intersect(vorhanden.Telefone, StringComparer.Ordinal).Any())
        {
            Treffer(Dublettenstufe.Wahrscheinlich, "gleiche Telefonnummer");
        }
        return gruende.Count == 0 ? null : new(stufe, gruende);
    }
}
