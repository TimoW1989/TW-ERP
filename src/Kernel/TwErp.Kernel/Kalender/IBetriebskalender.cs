using TwErp.Kernel.Modules;

namespace TwErp.Kernel.Kalender;

/// <summary>
/// Betriebskalender des aktiven Mandanten (Zielmodell „Betriebskalender“): Kern-Schnittstelle, damit Plattform- und
/// Abwicklungsmodule (Fristen im Vorgang, Termine in Einkauf und Versand) Arbeitstage rechnen können, ohne das
/// Stammdatenmodul zu kennen. Implementiert vom Modul mit dem Kalender
/// (<c>ressourcen</c>); ohne dieses Modul gibt es keine Implementierung (<c>GetService</c> liefert null).
/// </summary>
[Erweiterungspunkt(mehrfach: false)]
public interface IBetriebskalender
{
    /// <summary>Arbeitstag: kein Wochenende, kein Feiertag, kein Betriebsurlaub.</summary>
    Task<bool> IstArbeitstagAsync(DateOnly tag, CancellationToken ct = default);

    /// <summary>
    /// Der Tag <paramref name="arbeitstage"/> Arbeitstage nach <paramref name="ab"/> (0: <paramref name="ab"/> selbst, wenn
    /// Arbeitstag, sonst der nächste Arbeitstag); negative Werte zählen rückwärts.
    /// </summary>
    Task<DateOnly> ArbeitstagAsync(DateOnly ab, int arbeitstage, CancellationToken ct = default);

    /// <summary>Anzahl Arbeitstage von <paramref name="von"/> bis <paramref name="bis"/> (beide eingeschlossen; 0, wenn bis vor von).</summary>
    Task<int> ArbeitstageAsync(DateOnly von, DateOnly bis, CancellationToken ct = default);

    /// <summary>
    /// Arbeitstage nach jedem der Tage bis <paramref name="bis"/> (der Tag selbst zählt nicht, <paramref name="bis"/> zählt), z. B. der Verzug vieler Termine einer Liste mit einem Zugriff.
    /// </summary>
    async Task<IReadOnlyDictionary<DateOnly, int>> ArbeitstageNachAsync(IReadOnlyCollection<DateOnly> tage, DateOnly bis, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tage);
        Dictionary<DateOnly, int> l = [];
        foreach (var tag in tage.Distinct())
        {
            l[tag] = await ArbeitstageAsync(tag.AddDays(1), bis, ct);
        }
        return l;
    }
}
