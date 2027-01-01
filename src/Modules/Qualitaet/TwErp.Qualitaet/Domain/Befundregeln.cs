using TwErp.Qualitaet.Contracts;

namespace TwErp.Qualitaet.Domain;

/// <summary>Wie weit ein Entscheid ist.</summary>
internal enum Entscheidstand
{
    /// <summary>Sonderfreigabe, über die noch eine zweite Person befindet.</summary>
    Beantragt,

    /// <summary>Gilt, die Buchung in der Fertigung läuft noch.</summary>
    Vorgemerkt,
    Gebucht,
    Abgelehnt,

    /// <summary>Die Buchung in der Fertigung ist zurückgenommen; die Stück sind wieder offen.</summary>
    Zurueckgenommen,
}

/// <summary>Was zum Rechnen an einem Entscheid zählt.</summary>
internal sealed record Teilentscheid(Entscheidstand Stand, int Menge);

/// <summary>Offene Menge und Status eines Befunds.</summary>
internal static class Befundregeln
{
    /// <summary>Zählt der Entscheid gegen die offene Menge? Ein Antrag reserviert seine Stück, damit niemand sie zugleich anders entscheidet.</summary>
    public static bool Zaehlt(Entscheidstand s) => s is Entscheidstand.Beantragt or Entscheidstand.Vorgemerkt or Entscheidstand.Gebucht;

    public static int Offen(int? menge, IEnumerable<Teilentscheid> entscheide) => Math.Max(0, (menge ?? 0) - entscheide.Where(e => Zaehlt(e.Stand)).Sum(e => e.Menge));

    /// <param name="menge">0 = die Meldung ist zurückgenommen; null = keine Menge bekannt, dann gilt ein Entscheid für alles.</param>
    /// <param name="abgeschlossen">Mit der Reklamation erledigt.</param>
    public static Befundstatus Status(int? menge, bool abgeschlossen, IReadOnlyCollection<Teilentscheid> entscheide)
    {
        if (menge == 0)
        {
            return Befundstatus.Zurueckgenommen;
        }
        if (abgeschlossen)
        {
            return Befundstatus.Entschieden;
        }
        // Solange die Buchung aussteht, liegen die Stück noch in der Klärung.
        if (entscheide.Any(e => e.Stand == Entscheidstand.Vorgemerkt) || (menge is null ? !entscheide.Any(e => Zaehlt(e.Stand)) : Offen(menge, entscheide) > 0))
        {
            return Befundstatus.Offen;
        }
        return entscheide.Any(e => e.Stand == Entscheidstand.Beantragt) ? Befundstatus.Beantragt : Befundstatus.Entschieden;
    }

    /// <summary>Offene Stück eines Befunds am selben Arbeitsgang.</summary>
    internal sealed record Topf(Guid Befund, string Grund, int Offen);

    /// <summary>Verteilt Stück, über die jemand in der Fertigung direkt entschieden hat, auf die offenen Befunde: erst die mit demselben Grund, der älteste zuerst.</summary>
    /// <param name="toepfe">Älteste zuerst.</param>
    /// <returns>Anteile je Befund und was übrig bleibt, weil kein Befund mehr offen ist.</returns>
    public static (IReadOnlyList<(Guid Befund, int Menge)> Anteile, int Uebrig) Verteile(IReadOnlyList<Topf> toepfe, string? grund, int menge)
    {
        List<(Guid, int)> anteile = [];
        foreach (var t in toepfe.OrderByDescending(t => t.Grund == grund))
        {
            var teil = Math.Min(menge, t.Offen);
            if (teil > 0)
            {
                anteile.Add((t.Befund, teil));
                menge -= teil;
            }
        }
        return (anteile, menge);
    }
}
