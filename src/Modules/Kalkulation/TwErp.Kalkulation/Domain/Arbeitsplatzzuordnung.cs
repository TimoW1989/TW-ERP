using TwErp.Fertigungsplanung.Contracts;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Domain;

/// <summary>Abgleich eines Arbeitsgangs mit dem aktuellen Arbeitsplatzstamm (für Hinweise in der Oberfläche).</summary>
/// <param name="Index">Position des Arbeitsgangs in der Liste, ab 0.</param>
/// <param name="Arbeitsgang">Arbeitsgangnummer, z. B. "0010".</param>
/// <param name="Arbeitsplatz">Arbeitsplatznummer.</param>
/// <param name="Bekannt">Der Arbeitsplatz steht (noch) im Stamm.</param>
/// <param name="Bezeichnung">Bezeichnung im Stamm.</param>
/// <param name="StammsatzEuro">Aktueller Stundensatz gesamt im Stamm (Feldrecht der Fertigungsplanung, Regel R8).</param>
/// <param name="Gesperrt">Arbeitsplatz ist gesperrt.</param>
/// <param name="Abweichung">Nicht übersteuerter Satz weicht vom aktuellen Stammsatz ab (Stamm hat sich geändert).</param>
public sealed record ArbeitsgangAbgleich(
    int Index,
    string Arbeitsgang,
    string Arbeitsplatz,
    bool Bekannt,
    string? Bezeichnung,
    [property: Feldrecht(FertigungsplanungFeldrechte.SaetzeSehen)] decimal? StammsatzEuro,
    bool Gesperrt,
    bool Abweichung);

/// <summary>
/// Regeln zwischen Arbeitsgang und Arbeitsplatzstamm: Satzübernahme beim Anlegen, Übersteuern,
/// Abweichung bei späterer Stammänderung, gesperrte Arbeitsplätze. Persistenzfrei.
/// </summary>
public static class Arbeitsplatzzuordnung
{
    public const int NummerMaxLaenge = 20;

    /// <summary>Die im Auftrag verwendeten Arbeitsplatznummern.</summary>
    public static IReadOnlyList<string> Nummern(params Kalkulationsauftrag?[] auftraege) =>
        [.. auftraege.Where(a => a is not null).SelectMany(a => a!.Arbeitsgaenge)
            .Select(a => Normalisiert(a.Arbeitsplatz)).OfType<string>().Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Bereitet einen Auftrag zum Sichern vor. Ein Arbeitsgang mit Arbeitsplatz, der nicht übersteuert ist,
    /// bekommt den Stammsatz, wenn er neu ist (kein bisheriger Arbeitsgang mit gleicher Nummer und gleichem
    /// Arbeitsplatz); bestehende behalten ihren Satz, auch wenn der Stamm sich inzwischen geändert hat.
    /// Gesperrte Arbeitsplätze sind nur zulässig, wenn die bisherige Fassung sie schon verwendet.
    /// </summary>
    /// <returns>Den vorbereiteten Auftrag oder eine Fehlermeldung.</returns>
    public static (Kalkulationsauftrag? Auftrag, string? Fehler) FuerSichern(
        Kalkulationsauftrag auftrag,
        Kalkulationsauftrag? bisher,
        IReadOnlyDictionary<string, ArbeitsplatzInfo> stamm)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(stamm);

        var bisherige = bisher?.Arbeitsgaenge ?? [];
        var ergebnis = new List<Arbeitsgang>(auftrag.Arbeitsgaenge.Count);
        foreach (var ag in auftrag.Arbeitsgaenge)
        {
            var nummer = Normalisiert(ag.Arbeitsplatz);
            if (nummer is null)
            {
                ergebnis.Add(ag with { Arbeitsplatz = null, SatzUebersteuert = false });
                continue;
            }
            if (nummer.Length > NummerMaxLaenge)
            {
                return (null, $"Die Arbeitsplatznummer in Arbeitsgang {ag.Nummer} ist länger als {NummerMaxLaenge} Zeichen.");
            }
            if (!stamm.TryGetValue(nummer, out var platz))
            {
                return (null, $"Arbeitsplatz {nummer} (Arbeitsgang {ag.Nummer}) ist im Arbeitsplatzstamm nicht vorhanden.");
            }

            var bestehend = bisherige.Any(b => b.Nummer == ag.Nummer && Normalisiert(b.Arbeitsplatz) == nummer);
            if (platz.Gesperrt && !bisherige.Any(b => Normalisiert(b.Arbeitsplatz) == nummer))
            {
                return (null, $"Arbeitsplatz {nummer} ist gesperrt und für neue Arbeitsgänge nicht wählbar (Arbeitsgang {ag.Nummer}).");
            }

            var satz = ag.SatzUebersteuert || bestehend ? ag.StundensatzEuro : platz.StundensatzEuro;
            ergebnis.Add(ag with { Arbeitsplatz = nummer, StundensatzEuro = satz });
        }

        return (auftrag with { Arbeitsgaenge = ergebnis }, null);
    }

    /// <summary>Hinweise je Arbeitsgang mit Arbeitsplatz: gesperrt, nicht mehr im Stamm, Stammsatz geändert.</summary>
    public static IReadOnlyList<ArbeitsgangAbgleich> Abgleichen(Kalkulationsauftrag auftrag, IReadOnlyDictionary<string, ArbeitsplatzInfo> stamm)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(stamm);

        var liste = new List<ArbeitsgangAbgleich>();
        foreach (var (ag, i) in auftrag.Arbeitsgaenge.Select((ag, i) => (ag, i)))
        {
            if (Normalisiert(ag.Arbeitsplatz) is not { } nummer)
            {
                continue;
            }
            liste.Add(stamm.TryGetValue(nummer, out var p)
                ? new(i, ag.Nummer, nummer, true, p.Bezeichnung, p.StundensatzEuro, p.Gesperrt, !ag.SatzUebersteuert && ag.StundensatzEuro != p.StundensatzEuro)
                : new(i, ag.Nummer, nummer, false, null, null, false, false));
        }
        return liste;
    }

    private static string? Normalisiert(string? nummer) => string.IsNullOrWhiteSpace(nummer) ? null : nummer.Trim();
}
