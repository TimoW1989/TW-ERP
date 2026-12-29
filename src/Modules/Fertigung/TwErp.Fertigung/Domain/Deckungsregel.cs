using TwErp.Fertigung.Contracts;

namespace TwErp.Fertigung.Domain;

/// <summary>Teillieferung einer Position.</summary>
/// <param name="Geliefert">Davon schon versandt.</param>
/// <param name="Erledigt">Es kommt nichts mehr, auch wenn weniger geliefert ist als bestellt.</param>
public sealed record Teilbedarf(int Nummer, decimal Menge, decimal Geliefert, bool Erledigt = false);

/// <summary>Stück, die ein von Hand angelegter Fertigungsauftrag zu einer Teillieferung beiträgt.</summary>
public sealed record Anrechnung(string Nummer, decimal Menge);

/// <summary>Fertigungsauftrag zu einer Position, soweit er für die Deckung zählt.</summary>
/// <param name="Teillieferung">Nur bei selbsttätig angelegten.</param>
/// <param name="Bedarf">Stück, die er für den Kunden fertigen soll; die eigene Menge der Arbeitsvorbereitung kann abweichen.</param>
/// <param name="Geliefert">Beim Anlegen schon geliefert; von Hand angelegt: zur ganzen Position.</param>
/// <param name="Angerechnet">Was neben ihm von Hand angelegte beitragen; er fertigt nur den Rest.</param>
public sealed record Deckung(string Nummer, bool Selbsttaetig, int? Teillieferung, Fertigungsstatus Status, int Menge, int Bedarf, int Geliefert, IReadOnlyList<Anrechnung> Angerechnet);

/// <summary>Teillieferung, die noch einen Fertigungsauftrag braucht.</summary>
/// <param name="Gedeckt">Schon geliefert oder abgeschlossen gefertigt.</param>
/// <param name="Rest">So viel ist noch zu fertigen; mit <paramref name="Gedeckt"/> und <paramref name="Angerechnet"/> ist es die ganze Teillieferung.</param>
public sealed record Fehlmenge(int Nummer, decimal Gedeckt, decimal Rest, IReadOnlyList<Anrechnung> Angerechnet);

/// <summary>
/// Was einer Position an Fertigungsaufträgen fehlt, je Teillieferung. Von Hand angelegte zählen mit ihrer Menge, jedes Stück einmal: Sonst fertigte die Automatik neben 60 von Hand noch einmal alle 100.
/// Die Liste in CO05, das Anlegen und jede Änderung des Kunden fragen dieselbe Rechnung.
/// </summary>
public sealed class Deckungsrechnung
{
    private readonly Dictionary<int, Teilbedarf> _teile;
    private readonly Dictionary<string, Deckung> _selbst;
    private readonly List<Vorrat> _vonHand;
    private readonly Dictionary<string, IReadOnlyList<Anrechnung>> _gilt = new(StringComparer.Ordinal);
    private readonly List<Fehlmenge> _fehlend = [];

    public Deckungsrechnung(IEnumerable<Teilbedarf> teile, IEnumerable<Deckung> auftraege)
    {
        ArgumentNullException.ThrowIfNull(teile);
        ArgumentNullException.ThrowIfNull(auftraege);
        _teile = teile.ToDictionary(t => t.Nummer);
        var alle = auftraege.Where(a => a.Status != Fertigungsstatus.Abgebrochen).OrderBy(a => a.Nummer, StringComparer.Ordinal).ToList();
        _selbst = alle.Where(a => a.Selbsttaetig).ToDictionary(a => a.Nummer, StringComparer.Ordinal);
        var vonHand = alle.FindAll(a => !a.Selbsttaetig);
        _vonHand = vonHand.ConvertAll(a => new Vorrat(a.Nummer, a.Menge));
        // Was schon verplant ist. Ist ein von Hand angelegter inzwischen abgebrochen oder kleiner, gilt entsprechend weniger.
        foreach (var a in alle.Where(a => a.Selbsttaetig))
        {
            _gilt[a.Nummer] = [.. a.Angerechnet.Select(x => new Anrechnung(x.Nummer, _vonHand.Find(v => v.Nummer == x.Nummer)?.Nehmen(x.Menge) ?? 0m)).Where(x => x.Menge > 0m)];
        }
        // Hat die Arbeitsvorbereitung einen selbsttätigen gekürzt, hat sie über so viel schon anders entschieden.
        Nehmen(alle.Where(a => a.Selbsttaetig).Sum(a => (decimal)Math.Max(0, a.Bedarf - a.Menge)));
        // Vor dem ersten von Hand angelegten geliefert; alles danach kann aus ihnen stammen.
        var davor = vonHand.Count == 0 ? decimal.MaxValue : vonHand.Min(a => a.Geliefert);
        foreach (var t in _teile.Values.OrderBy(t => t.Nummer))
        {
            var fremd = Math.Min(t.Geliefert, davor);
            davor -= fremd;
            var eigene = _selbst.Values.Where(a => a.Teillieferung == t.Nummer).ToList();
            if (eigene.Exists(a => Fertigungsregeln.Offen(a.Status)))
            {
                continue;
            }
            // Abgeschlossenes bleibt, wie es ist: Was der Kunde darüber hinaus will, wird ein neuer Auftrag.
            var erledigt = eigene.Select(a => a.Geliefert + Math.Max(a.Menge, a.Bedarf) + _gilt[a.Nummer].Sum(x => x.Menge)).DefaultIfEmpty().Max();
            var menge = t.Erledigt ? Math.Min(t.Menge, t.Geliefert) : t.Menge;
            var offen = Math.Max(0m, menge - Math.Max(fremd, erledigt));
            var angerechnet = Nehmen(offen);
            var rest = Math.Min(offen - angerechnet.Sum(x => x.Menge), menge - t.Geliefert);
            if (rest > 0m)
            {
                _fehlend.Add(new(t.Nummer, menge - rest - angerechnet.Sum(x => x.Menge), rest, angerechnet));
            }
        }
    }

    public IReadOnlyList<Fehlmenge> Fehlend => _fehlend;

    /// <summary>
    /// Was ein offener selbsttätiger Auftrag jetzt fertigen soll und was ihm angerechnet wird. Will der Kunde mehr, zählt zuerst, was von Hand angelegt und noch nicht verplant ist.
    /// Null oder weniger heißt: Die von Hand angelegten genügen.
    /// </summary>
    public (decimal Menge, IReadOnlyList<Anrechnung> Angerechnet) Ausgleichen(int teillieferung, string nummer)
    {
        var a = _selbst[nummer];
        var bedarf = _teile[teillieferung].Menge - a.Geliefert;
        var mehr = Nehmen(bedarf - a.Bedarf - _gilt[nummer].Sum(x => x.Menge));
        if (mehr.Count > 0)
        {
            _gilt[nummer] = [.. _gilt[nummer].Concat(mehr).GroupBy(x => x.Nummer, StringComparer.Ordinal).Select(g => new Anrechnung(g.Key, g.Sum(x => x.Menge)))];
        }
        return (bedarf - _gilt[nummer].Sum(x => x.Menge), _gilt[nummer]);
    }

    private List<Anrechnung> Nehmen(decimal menge)
    {
        List<Anrechnung> genommen = [];
        foreach (var v in _vonHand)
        {
            if (v.Nehmen(menge) is > 0m and var stueck)
            {
                genommen.Add(new(v.Nummer, stueck));
                menge -= stueck;
            }
        }
        return genommen;
    }

    private sealed class Vorrat(string nummer, decimal menge)
    {
        private decimal _menge = menge;

        public string Nummer { get; } = nummer;

        public decimal Nehmen(decimal hoechstens)
        {
            var stueck = Math.Clamp(hoechstens, 0m, _menge);
            _menge -= stueck;
            return stueck;
        }
    }
}
