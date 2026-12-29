using TwErp.Fertigung.Contracts;

namespace TwErp.Fertigung.Domain;

/// <summary>Teillieferung einer Position, von der noch etwas zu liefern ist.</summary>
/// <param name="Geliefert">Davon schon versandt.</param>
public sealed record Teilbedarf(int Nummer, decimal Menge, decimal Geliefert);

/// <summary>Fertigungsauftrag zu einer Position, soweit er für die Deckung zählt.</summary>
/// <param name="Teillieferung">Nur bei selbsttätig angelegten.</param>
/// <param name="Kundenmenge">Menge des Kunden, die ein abgeschlossener Auftrag erledigt hat, mit dem davor Gelieferten.</param>
public sealed record Deckung(string Nummer, bool Selbsttaetig, int? Teillieferung, Fertigungsstatus Status, int Menge, long Kundenmenge);

/// <summary>Teillieferung, die noch einen Fertigungsauftrag braucht.</summary>
/// <param name="Gedeckt">Schon geliefert oder abgeschlossen gefertigt; gefertigt wird nur der Rest.</param>
public sealed record Fehlmenge(int Nummer, decimal Gedeckt, decimal Rest);

/// <summary>
/// Was einer Position an Fertigungsaufträgen fehlt, je Teillieferung: Ein Auftrag über die eine verdeckt nicht, dass die andere keinen mehr hat.
/// Die Liste in CO05 und das Anlegen fragen dieselbe Regel, sonst zeigte die eine, was das andere nicht anlegt.
/// </summary>
public static class Deckungsregel
{
    public static IReadOnlyList<Fehlmenge> Fehlend(IEnumerable<Teilbedarf> teile, IEnumerable<Deckung> auftraege)
    {
        ArgumentNullException.ThrowIfNull(teile);
        ArgumentNullException.ThrowIfNull(auftraege);
        var alle = auftraege.ToList();
        var selbst = alle.FindAll(a => a.Selbsttaetig);
        var vonHand = alle.Where(a => !a.Selbsttaetig && a.Status != Fertigungsstatus.Abgebrochen).OrderBy(a => a.Nummer, StringComparer.Ordinal).Select(a => new Vorrat(a.Nummer, a.Menge)).ToList();
        var nurVonHand = !selbst.Exists(a => a.Status != Fertigungsstatus.Abgebrochen);
        List<Fehlmenge> fehlend = [];
        foreach (var t in teile.OrderBy(t => t.Nummer))
        {
            var eigene = selbst.FindAll(a => a.Teillieferung == t.Nummer);
            if (eigene.Exists(a => Fertigungsregeln.Offen(a.Status)))
            {
                continue;
            }
            var gedeckt = Math.Max(t.Geliefert, eigene.Where(a => a.Status == Fertigungsstatus.Abgeschlossen).Select(a => a.Kundenmenge).DefaultIfEmpty().Max());
            if (gedeckt >= t.Menge)
            {
                continue;
            }
            // Neben einem selbsttätigen ist ein von Hand angelegter Zusatz; Ersatz ist nur, was nach ihm kam.
            var seit = nurVonHand ? "" : (eigene.Count > 0 ? eigene : selbst).Select(a => a.Nummer).Max(StringComparer.Ordinal)!;
            var rest = t.Menge - gedeckt;
            if (!Entnehmen(vonHand.FindAll(v => string.CompareOrdinal(v.Nummer, seit) > 0), rest))
            {
                fehlend.Add(new(t.Nummer, gedeckt, rest));
            }
        }
        return fehlend;
    }

    /// <summary>Wer von Hand weniger anlegt als bestellt, hat das so entschieden: Auch das deckt die Teillieferung, aber keine zweite.</summary>
    private static bool Entnehmen(List<Vorrat> ersatz, decimal rest)
    {
        var etwas = false;
        foreach (var v in ersatz.Where(v => v.Menge > 0m))
        {
            if (rest <= 0m)
            {
                break;
            }
            var nimm = Math.Min(rest, v.Menge);
            (v.Menge, rest, etwas) = (v.Menge - nimm, rest - nimm, true);
        }
        return etwas;
    }

    private sealed class Vorrat(string nummer, decimal menge)
    {
        public string Nummer { get; } = nummer;

        public decimal Menge { get; set; } = menge;
    }
}
