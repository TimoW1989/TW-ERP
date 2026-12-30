using TwErp.Fertigung.Contracts;

namespace TwErp.Fertigung.Domain;

/// <summary>Teillieferung einer Position.</summary>
/// <param name="Geliefert">Davon schon versandt.</param>
/// <param name="Erledigt">Es kommt nichts mehr, auch wenn weniger geliefert ist als bestellt.</param>
public sealed record Teilbedarf(int Nummer, decimal Menge, decimal Geliefert, bool Erledigt = false);

/// <summary>Stück, die ein von Hand angelegter Fertigungsauftrag zu einer Teillieferung beiträgt.</summary>
public sealed record Anrechnung(string Nummer, decimal Menge);

/// <summary>So viel war zu einer Teillieferung versandt, als der Fertigungsauftrag zuletzt abgeglichen wurde.</summary>
public sealed record Versandstand(int Teillieferung, decimal Menge);

/// <summary>Fertigungsauftrag zu einer Position, soweit er für die Deckung zählt.</summary>
/// <param name="Teillieferung">Nur bei selbsttätig angelegten.</param>
/// <param name="Soll">Stück, die der Kunde nach dem letzten Stand von ihm braucht. Weicht die Menge ab, hat das ein Mensch so entschieden.</param>
/// <param name="Geliefert">Nur ohne <paramref name="Versandt"/>: beim Anlegen schon geliefert; von Hand angelegt: zur ganzen Position.</param>
/// <param name="Ausgeliefert">Aus ihm selbst schon versandt; gilt auch nach dem Abbruch weiter.</param>
/// <param name="Frage">Offene Frage nach einer anderen Menge.</param>
/// <param name="Gut">Nur bei abgeschlossenen: gute Stück.</param>
public sealed record Deckung(string Nummer, bool Selbsttaetig, int? Teillieferung, Fertigungsstatus Status, int Menge, int Soll, int Geliefert = 0, decimal Ausgeliefert = 0m, IReadOnlyList<Versandstand>? Versandt = null, int? Frage = null, int? Gut = null);

/// <summary>Teillieferung, die noch einen Fertigungsauftrag braucht.</summary>
/// <param name="Rest">So viel ist noch zu fertigen, ohne Geliefertes und ohne <paramref name="Angerechnet"/>.</param>
public sealed record Fehlmenge(int Nummer, decimal Rest, IReadOnlyList<Anrechnung> Angerechnet);

/// <summary>Was an einem Fertigungsauftrag nachzuziehen ist.</summary>
/// <param name="Menge">Neue Menge ohne Rückfrage, 0 = abbrechen; null = bleibt.</param>
/// <param name="Frage">Über diese Menge entscheidet ein Mensch, 0 = nicht mehr nötig; null = nichts offen.</param>
public sealed record Planschritt(int Soll, int? Menge, int? Frage, decimal Ausgeliefert, IReadOnlyList<Anrechnung> Angerechnet);

/// <summary>
/// Gleicht Bestellung, Geliefertes und Fertigungsaufträge einer Position ab. Jedes Stück zählt einmal: geliefert, noch eingeplant oder fehlend.
/// Selbsttätige Aufträge folgen dem Bedarf, von Hand angelegte gehen vor. Eine eigene Menge der Arbeitsvorbereitung (<see cref="Deckung.Soll"/> weicht ab) ändert das Programm nicht ohne Frage, einen von Hand angelegten nie.
/// CO01, CO05, das Anlegen und jede Änderung des Kunden fragen dieselbe Rechnung.
/// </summary>
public sealed class Deckungsrechnung
{
    private readonly List<Teilbedarf> _teile;
    private readonly List<Posten> _alle;
    private readonly List<Fehlmenge> _fehlend = [];
    private readonly Dictionary<string, Planschritt> _schritte = new(StringComparer.Ordinal);

    /// <param name="neu">Dieser ist gerade von Hand dazugekommen: Eigene Mengen an den anderen bleiben ohne neue Frage, soweit er sie ersetzt.</param>
    /// <param name="geaendert">Diesen hat gerade ein Mensch geändert: Seine Menge ist entschieden.</param>
    public Deckungsrechnung(IEnumerable<Teilbedarf> teile, IEnumerable<Deckung> auftraege, string? neu = null, string? geaendert = null)
    {
        ArgumentNullException.ThrowIfNull(teile);
        ArgumentNullException.ThrowIfNull(auftraege);
        _teile = [.. teile.OrderBy(t => t.Nummer)];
        _alle = [.. auftraege.OrderBy(a => a.Nummer, StringComparer.Ordinal).Select(a => new Posten(a))];
        Versandt = [.. _teile.Select(t => new Versandstand(t.Nummer, t.Geliefert))];
        Zuteilen();
        Abweichung = Abweichen();
        Rechnen(neu, geaendert);
    }

    public IReadOnlyList<Fehlmenge> Fehlend => _fehlend;

    /// <summary>Je geltendem Fertigungsauftrag, auch abgeschlossenen.</summary>
    public IReadOnlyDictionary<string, Planschritt> Schritte => _schritte;

    /// <summary>Stand der Lieferungen, bis zu dem <see cref="Planschritt.Ausgeliefert"/> gilt.</summary>
    public IReadOnlyList<Versandstand> Versandt { get; }

    public decimal Bestellt => _teile.Sum(t => t.Menge);

    /// <summary>Ganze Stück, die mehr (über null) oder weniger eingeplant sind, als noch zu liefern ist. Abgeschlossene zählen mit ihren guten Stück.</summary>
    public int Abweichung { get; }

    /// <summary>Stück, die von Hand mehr eingeplant sind, als neben den selbsttätigen nötig ist, ohne schon Entschiedenes.</summary>
    public decimal Ueberhang { get; private set; }

    /// <summary>So viel eines gerade von Hand angelegten ist Zusatz: Es fehlte nicht.</summary>
    public static int Zusatz(int menge, Deckungsrechnung ohne, Deckungsrechnung mit)
    {
        ArgumentNullException.ThrowIfNull(ohne);
        ArgumentNullException.ThrowIfNull(mit);
        return (int)Math.Clamp(Math.Floor(mit.Ueberhang - ohne.Ueberhang), 0m, menge);
    }

    /// <summary>Ändert jemand einen von Hand angelegten, gilt die Mehrmenge als gebraucht, dafür weicht der selbsttätige Rest. Wird er kleiner, fällt zuerst der Zusatz weg.</summary>
    public static int SollVonHand(int bisher, int soll, int menge) => menge > bisher ? Math.Min(soll, bisher) + menge - bisher : Math.Min(soll, menge);

    /// <summary>
    /// Was seit dem letzten Abgleich versandt ist, stammt aus dem ältesten Auftrag, der dafür noch Stück hat; was keiner hat, kam aus dem Lager. Ein selbsttätiger liefert nur zu seiner Teillieferung und nicht vor der Freigabe.
    /// </summary>
    private void Zuteilen()
    {
        var liefern = _alle.FindAll(a => a.Gilt && (!a.D.Selbsttaetig || a.D.Status != Fertigungsstatus.Angelegt));
        foreach (var t in _teile)
        {
            decimal Ab(Posten a) => a.D.Versandt is { } v ? v.FirstOrDefault(x => x.Teillieferung == t.Nummer)?.Menge ?? 0m
                : a.D.Selbsttaetig ? a.D.Geliefert
                : Math.Clamp(a.D.Geliefert - _teile.TakeWhile(x => x.Nummer != t.Nummer).Sum(x => x.Geliefert), 0m, t.Geliefert);
            List<decimal> grenzen = [.. liefern.Select(Ab).Append(0m).Where(g => g < t.Geliefert).Distinct().Order(), t.Geliefert];
            foreach (var (von, bis) in grenzen.Zip(grenzen.Skip(1)))
            {
                var menge = bis - von;
                foreach (var a in liefern.Where(a => Ab(a) <= von && (!a.D.Selbsttaetig || a.D.Teillieferung == t.Nummer)))
                {
                    var stueck = Math.Clamp(menge, 0m, Math.Max(0m, a.D.Menge - a.Ausgeliefert));
                    a.Ausgeliefert += stueck;
                    menge -= stueck;
                }
            }
        }
        // Eine Lieferung ist zurückgenommen.
        var zuviel = _alle.Sum(a => a.Ausgeliefert) - _teile.Sum(t => t.Geliefert);
        foreach (var a in Enumerable.Reverse(_alle))
        {
            var stueck = Math.Clamp(zuviel, 0m, a.Ausgeliefert);
            a.Ausgeliefert -= stueck;
            zuviel -= stueck;
        }
    }

    private static decimal Noetig(Teilbedarf t) => t.Erledigt ? 0m : Math.Max(0m, t.Menge - t.Geliefert);

    private int Abweichen()
    {
        var fertig = _teile.TrueForAll(t => t.Erledigt);
        var geplant = _alle.Where(a => a.Gilt && (a.Offen || !fertig)).Sum(a => Math.Max(0m, (a.Offen ? a.D.Menge : Math.Min(a.D.Menge, a.D.Gut ?? a.D.Menge)) - a.Ausgeliefert));
        var mehr = geplant - _teile.Sum(Noetig);
        return (int)(mehr > 0m ? Math.Floor(mehr) : -Math.Ceiling(-mehr));
    }

    private void Rechnen(string? neu, string? geaendert)
    {
        var zeilen = _teile.ConvertAll(t => new Zeile(t, _alle.Find(a => a.Gilt && a.Offen && a.D.Selbsttaetig && a.D.Teillieferung == t.Nummer)));
        var hand = _alle.FindAll(a => a.Gilt && !a.D.Selbsttaetig);
        var fest = _alle.FindAll(a => a.Gilt && !a.Offen && a.D.Selbsttaetig);
        var vorrat = hand.Sum(a => a.Zaehlt);
        foreach (var z in zeilen)
        {
            var bedarf = Noetig(z.Teil) - fest.Where(a => a.D.Teillieferung == z.Teil.Nummer).Sum(a => a.Zaehlt);
            vorrat += Math.Max(0m, -bedarf);
            z.Stueck = Math.Min(z.Auftrag?.Zaehlt ?? 0m, Math.Max(0m, bedarf));
            z.Fehlt = Math.Max(0m, bedarf) - z.Stueck;
        }
        vorrat += fest.Where(a => !_teile.Exists(t => t.Nummer == a.D.Teillieferung)).Sum(a => a.Zaehlt);
        foreach (var z in zeilen)
        {
            z.Decken(ref vorrat);
        }
        // Einer, der nicht von selbst kleiner wird, hat für seine Teillieferung zu viel, einer anderen fehlt etwas: Es ist dasselbe Teil, also bleibt er, wie er ist.
        foreach (var z in zeilen.Where(z => z.Auftrag?.Still == false))
        {
            var frei = z.Auftrag!.Zaehlt - z.Stueck;
            foreach (var andere in zeilen)
            {
                andere.Decken(ref frei);
            }
            z.Stueck = z.Auftrag.Zaehlt - frei;
        }
        // Zusätzlich Angelegtes zählt zuerst, wenn der Kunde mehr will.
        foreach (var a in hand.Concat(fest).Where(a => a.Zusatz > 0m))
        {
            var zusatz = a.Zusatz;
            foreach (var z in zeilen)
            {
                z.Decken(ref zusatz);
            }
            a.Neu = a.Zaehlt + a.Zusatz - zusatz;
        }
        // Auch was an einem selbsttätigen bewusst mehr ist, reicht für die anderen Teillieferungen; über die eigene fragt er selbst.
        foreach (var z in zeilen.Where(z => z.Auftrag?.Zusatz > z.Fehlt))
        {
            var zusatz = z.Auftrag!.Zusatz - z.Fehlt;
            foreach (var andere in zeilen.Where(x => x != z))
            {
                andere.Decken(ref zusatz);
            }
        }
        Ueberhang = vorrat;
        // Von Hand ist mehr da als nötig: Zuerst weichen die selbsttätigen, dann fragt es an den von Hand angelegten, den jüngsten zuerst.
        vorrat = Math.Floor(vorrat);
        foreach (var z in zeilen)
        {
            var weg = Math.Min(vorrat, z.Stueck);
            z.Stueck -= weg;
            vorrat -= weg;
        }
        foreach (var a in hand.Where(a => a.Offen).OrderByDescending(a => a.D.Nummer == geaendert).ThenByDescending(a => a.D.Nummer, StringComparer.Ordinal))
        {
            var weg = Math.Min(vorrat, a.Neu);
            a.Neu -= weg;
            vorrat -= weg;
            a.Gekuerzt = weg > 0m;
        }
        foreach (var z in zeilen)
        {
            // Hat jemand einen inzwischen abgeschlossenen gekürzt, war das seine Entscheidung.
            foreach (var a in fest.Where(a => a.D.Teillieferung == z.Teil.Nummer && a.D.Soll > a.D.Menge))
            {
                var bleibt = Math.Min(z.Fehlt, a.D.Soll - a.D.Menge);
                a.Entschieden = (int)Math.Ceiling(bleibt);
                z.Fehlt -= bleibt;
            }
        }
        foreach (var z in zeilen)
        {
            if (z.Auftrag is { } a)
            {
                a.Neu = z.Stueck + z.Fehlt;
            }
        }
        var angerechnet = Anrechnen(zeilen, hand);
        foreach (var z in zeilen.Where(z => z.Auftrag is null && z.Fehlt > 0m))
        {
            _fehlend.Add(new(z.Teil.Nummer, z.Fehlt, angerechnet[z.Teil.Nummer]));
        }
        foreach (var a in fest)
        {
            _schritte[a.D.Nummer] = new(a.D.Menge + a.Entschieden - (int)Math.Floor(a.Zusatz - Math.Max(0m, a.Neu - a.Zaehlt)), null, null, a.Ausgeliefert, []);
        }
        foreach (var a in hand)
        {
            _schritte[a.D.Nummer] = VonHand(a, a.D.Nummer == geaendert);
        }
        foreach (var z in zeilen.Where(z => z.Auftrag is not null))
        {
            _schritte[z.Auftrag!.D.Nummer] = Selbsttaetig(z.Auftrag, neu is not null, angerechnet[z.Teil.Nummer]);
        }
    }

    private static Planschritt VonHand(Posten a, bool entschieden)
    {
        var ziel = a.Ziel;
        var frage = a.Gekuerzt && !entschieden && ziel != a.D.Menge;
        return new(frage ? Math.Min(a.D.Soll, a.D.Menge) : ziel, null, frage ? ziel : null, a.Ausgeliefert, []);
    }

    private static Planschritt Selbsttaetig(Posten a, bool ersetzt, IReadOnlyList<Anrechnung> angerechnet)
    {
        var (d, ziel) = (a.D, a.Ziel);
        var eigen = d.Menge != d.Soll;
        return ziel == d.Menge || (eigen && ziel == a.Soll) ? new(ziel, null, null, a.Ausgeliefert, angerechnet)
            : eigen && ersetzt && d.Frage is null ? new(ziel, null, null, a.Ausgeliefert, angerechnet)
            : a.Still ? new(ziel, ziel, null, a.Ausgeliefert, angerechnet)
            : new(d.Soll, null, ziel, a.Ausgeliefert, angerechnet);
    }

    /// <summary>Welcher von Hand angelegte welche Teillieferung deckt, der Reihe nach; nur zur Anzeige.</summary>
    private static Dictionary<int, IReadOnlyList<Anrechnung>> Anrechnen(List<Zeile> zeilen, List<Posten> hand)
    {
        var da = hand.ConvertAll(a => (a.D.Nummer, Menge: (decimal)a.D.Menge));
        Dictionary<int, IReadOnlyList<Anrechnung>> je = [];
        foreach (var z in zeilen)
        {
            var offen = z.Teil.Menge - (z.Auftrag is { } a ? a.Ausgeliefert : 0m) - z.Stueck - z.Fehlt;
            List<Anrechnung> teil = [];
            for (var i = 0; i < da.Count; i++)
            {
                var stueck = Math.Clamp(offen, 0m, da[i].Menge);
                if (stueck > 0m)
                {
                    teil.Add(new(da[i].Nummer, stueck));
                    da[i] = (da[i].Nummer, da[i].Menge - stueck);
                    offen -= stueck;
                }
            }
            je[z.Teil.Nummer] = teil;
        }
        return je;
    }

    private sealed class Zeile(Teilbedarf teil, Posten? auftrag)
    {
        public Teilbedarf Teil { get; } = teil;

        /// <summary>Der offene selbsttätige.</summary>
        public Posten? Auftrag { get; } = auftrag;

        /// <summary>Was er davon übernimmt.</summary>
        public decimal Stueck { get; set; }

        public decimal Fehlt { get; set; }

        public void Decken(ref decimal vorrat)
        {
            var stueck = Math.Min(vorrat, Fehlt);
            Fehlt -= stueck;
            vorrat -= stueck;
        }
    }

    private sealed class Posten(Deckung d)
    {
        private decimal? _neu;

        public Deckung D { get; } = d;

        public bool Gilt => D.Status != Fertigungsstatus.Abgebrochen;

        public bool Offen => Fertigungsregeln.Offen(D.Status);

        public decimal Ausgeliefert { get; set; } = d.Ausgeliefert;

        /// <summary>Noch nicht Versandtes, das der Kunde braucht.</summary>
        public decimal Zaehlt => Math.Max(0m, Math.Min(D.Menge, D.Soll) - Ausgeliefert);

        /// <summary>Noch nicht Versandtes, das jemand bewusst darüber hinaus fertigt.</summary>
        public decimal Zusatz => Math.Max(0m, D.Menge - Ausgeliefert) - Zaehlt;

        /// <summary>Soviel braucht der Kunde jetzt noch von ihm.</summary>
        public decimal Neu { get => _neu ?? Zaehlt; set => _neu = value; }

        /// <summary>Vor der Freigabe und ohne eigene Menge der Arbeitsvorbereitung folgt er dem Kunden ohne Frage.</summary>
        public bool Still => D.Status == Fertigungsstatus.Angelegt && D.Menge == D.Soll;

        public bool Gekuerzt { get; set; }

        /// <summary>An einem abgeschlossenen: So viel hat jemand bewusst weniger gefertigt.</summary>
        public int Entschieden { get; set; }

        public int Soll => D.Soll <= Ausgeliefert ? 0 : D.Soll;

        /// <summary><see cref="Neu"/> als Menge des ganzen Auftrags; 0 = nicht mehr nötig.</summary>
        public int Ziel => Neu == Math.Max(0m, D.Menge - Ausgeliefert) ? D.Menge : Neu <= 0m ? 0 : (int)Math.Clamp(Math.Ceiling(Ausgeliefert + Neu), 1m, Fertigungsregeln.MengeMax);
    }
}
