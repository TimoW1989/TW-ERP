namespace TwErp.Material.Domain.Verschnitt;

/// <summary>
/// Suche für mehrere Maße und begrenzte Mengen auf einer Platte: Streifen für Streifen die aussichtsreichsten Breiten zuerst, jede Runde mit mehr Auswahl. Findet
/// gute Pläne, beweist aber nichts. Es zählen die belegte Fläche, dann der verwertbare Rest in ganzen Prozent, dann
/// der größte zusammenhängende Rest, dann die Schnitte.
/// </summary>
internal sealed class Mischsuche(Suchrahmen rahmen, IReadOnlyList<Teilsorte> sorten, IReadOnlyList<long> gewichte, CancellationToken ct)
{
    /// <summary>Runden: so viele Streifenbreiten je Schritt, so viele Rechenschritte höchstens.</summary>
    private static readonly (int Auswahl, int Schritte)[] Runden = [(1, 1_000), (2, 4_000), (4, 12_000), (12, 20_000)];

    /// <summary>Mehr Maße machen jeden Schritt teurer; so bleibt die Rechenzeit ähnlich.</summary>
    private readonly int kosten = 1 + (sorten.Count / 3);

    /// <summary>Schritte für alle Platten zusammen; danach rechnet jede weitere Platte nur noch die ersten beiden Runden.</summary>
    private int vorrat = 400_000;


    private readonly record struct Wert(long Belegt, long Rest, long GroessterRest, int Schnitte)
    {
        public static Wert operator +(Wert a, Wert b) => new(a.Belegt + b.Belegt, a.Rest + b.Rest, Math.Max(a.GroessterRest, b.GroessterRest), a.Schnitte + b.Schnitte);

        /// <summary>Größer 0, wenn dieser Wert besser ist, ohne auf die Schnitte zu sehen. Kleinstunterschiede unter <paramref name="prozent"/> der Platte entscheiden nicht.</summary>
        public int Vergleich(Wert b, long prozent) => (Belegt, Rest / prozent, GroessterRest).CompareTo((b.Belegt, b.Rest / prozent, b.GroessterRest));

        public bool BesserAls(Wert b, long prozent) => Vergleich(b, prozent) is not 0 and var v ? v > 0 : Schnitte < b.Schnitte;
    }

    /// <summary>Teilergebnis: Streifen als verkettete Liste, der erste zuerst.</summary>
    private sealed record Loesung(Wert Wert, int[] Verbraucht, Glied? Streifen);

    private sealed record Glied(int Mass, Knoten? Teil, Achse Achse, Loesung? Inhalt, Glied? Weiter);

    private readonly record struct Schluessel(int W, int H, Achse Achse, int Stufen, bool Frei, int[] Bedarf);

    private sealed class Schluesselvergleich : IEqualityComparer<Schluessel>
    {
        public bool Equals(Schluessel x, Schluessel y) => x.W == y.W && x.H == y.H && x.Achse == y.Achse && x.Stufen == y.Stufen && x.Frei == y.Frei && x.Bedarf.AsSpan().SequenceEqual(y.Bedarf);

        public int GetHashCode(Schluessel s)
        {
            var hash = HashCode.Combine(s.W, s.H, s.Achse, s.Stufen, s.Frei);
            foreach (var b in s.Bedarf)
            {
                hash = (hash * 31) + b;
            }
            return hash;
        }
    }

    private readonly Dictionary<Schluessel, Loesung> bekannt = new(new Schluesselvergleich());
    private readonly long prozent = Math.Max(1, (long)rahmen.Laenge * rahmen.Breite / 100);
    private int auswahl;
    private int offen;
    private int tiefe;

    /// <returns>Den besten gefundenen Plan mit dem Verbrauch je Sorte oder null, wenn kein Teil Platz hat.</returns>
    public (Knoten Plan, int[] Verbraucht)? Suchen(int[] bedarf)
    {
        for (var i = 0; i < sorten.Count; i++)
        {
            foreach (var (x, y, gedreht) in sorten[i].Lagen)
            {
                if (bedarf[i] > 0 && x == rahmen.Laenge && y == rahmen.Breite)
                {
                    var eins = new int[sorten.Count];
                    eins[i] = 1;
                    return (new Teilknoten(i, gedreht), eins);
                }
            }
        }
        Loesung? beste = null;
        var achse = Achse.X;
        // Wie in der vollständigen Suche: eine Stufe mehr nur, wenn sie mehr unterbringt oder mehr Rest lässt.
        foreach (var stufen in rahmen.Stufen > 2 ? [2, rahmen.Stufen] : new[] { rahmen.Stufen })
        {
            var mitWenigerStufen = beste?.Wert;
            ct.ThrowIfCancellationRequested();
            foreach (var (breite, schritte) in Runden.Take(vorrat > 0 ? Runden.Length : 2))
            {
                var vollstaendig = true;
                foreach (var a in new[] { Achse.X, Achse.Y })
                {
                    bekannt.Clear();
                    (auswahl, offen) = (breite, schritte);
                    var l = Ketten(rahmen.Laenge, rahmen.Breite, a, stufen, rahmen.Frei, bedarf);
                    if (beste is null || (l.Wert.BesserAls(beste.Wert, prozent) && !(mitWenigerStufen is { } w && w.Vergleich(l.Wert, prozent) == 0)))
                    {
                        (beste, achse) = (l, a);
                    }
                    vollstaendig &= offen > 0;
                    vorrat -= schritte - offen;
                }
                if (!vollstaendig && breite > 1)
                {
                    break;
                }
            }
        }
        return beste!.Streifen is null ? null : (Bauen(achse, beste), beste.Verbraucht);
    }

    /// <summary>Füllt den Rest einer Kette mit weiteren Streifen in derselben Richtung.</summary>
    /// <param name="frei">Ein Streifen der Kette reicht schon für den Klemmrand.</param>
    public (IReadOnlyList<(int Mass, Knoten Inhalt)> Streifen, int[] Verbraucht) Fortsetzen(int w, int h, Achse achse, int stufen, bool frei, int[] bedarf)
    {
        Loesung? beste = null;
        foreach (var (breite, schritte) in Runden)
        {
            bekannt.Clear();
            (auswahl, offen) = (breite, schritte);
            var l = Ketten(w, h, achse, stufen, frei, bedarf);
            if (beste is null || l.Wert.BesserAls(beste.Wert, prozent))
            {
                beste = l;
            }
            if (offen <= 0)
            {
                break;
            }
        }
        return (Bauen(achse, beste!).Streifen, beste!.Verbraucht);
    }

    private static Kette Bauen(Achse achse, Loesung l)
    {
        var streifen = new List<(int, Knoten)>();
        for (var g = l.Streifen; g is not null; g = g.Weiter)
        {
            streifen.Add((g.Mass, g.Teil ?? Bauen(g.Achse, g.Inhalt!)));
        }
        return new Kette(achse, streifen);
    }

    private Loesung Ketten(int w, int h, Achse achse, int stufen, bool frei, int[] bedarf)
    {
        // Mehr, als der Fläche nach hineinpasst, ändert nichts: So treffen sich gleiche Teilaufgaben.
        var wirksam = new int[bedarf.Length];
        var leer = true;
        for (var i = 0; i < bedarf.Length; i++)
        {
            var passt = false;
            foreach (var (x, y, _) in sorten[i].Lagen)
            {
                passt |= x <= w && y <= h;
            }
            wirksam[i] = passt ? (int)Math.Min(bedarf[i], rahmen.Flaechenschranke(w, h, sorten[i])) : 0;
            leer &= wirksam[i] == 0;
        }
        var rest = rahmen.Restwert(w, h);
        var bester = new Loesung(new Wert(0, rest, rest, 0), new int[bedarf.Length], null);
        if (leer || tiefe >= Suchrahmen.Suchtiefe)
        {
            return bester;
        }
        var schluessel = new Schluessel(w, h, achse, stufen, frei, wirksam);
        if (bekannt.TryGetValue(schluessel, out var fertig))
        {
            return fertig;
        }
        var laenge = achse == Achse.X ? w : h;
        var quer = achse == Achse.X ? h : w;
        var geprueft = 0;
        tiefe++;
        foreach (var p in Breiten(laenge, quer, achse, stufen, frei, wirksam))
        {
            if (geprueft >= (offen > 0 ? auswahl : 1))
            {
                break;
            }
            offen -= kosten;
            var (sw, sh) = achse == Achse.X ? (p, h) : (w, p);
            var (wert, verbraucht, glied) = Streifen(sw, sh, achse, stufen, wirksam);
            if (wert.Belegt == 0)
            {
                continue;
            }
            geprueft++;
            Loesung? weiter = null;
            if (p < laenge)
            {
                wert += new Wert(0, 0, 0, 1);
                if (laenge - p - rahmen.Fuge is > 0 and var bleibt)
                {
                    weiter = Ketten(achse == Achse.X ? bleibt : w, achse == Achse.X ? h : bleibt, achse, stufen, frei || p >= rahmen.Klemmrand, Minus(wirksam, verbraucht));
                    wert += weiter.Wert;
                }
            }
            if (wert.BesserAls(bester.Wert, prozent))
            {
                bester = new Loesung(wert, weiter is null ? verbraucht : Plus(verbraucht, weiter.Verbraucht), glied with { Mass = p, Weiter = weiter?.Streifen });
            }
        }
        tiefe--;
        return bekannt[schluessel] = bester;
    }

    private (Wert Wert, int[] Verbraucht, Glied Glied) Streifen(int w, int h, Achse achse, int stufen, int[] bedarf)
    {
        for (var i = 0; i < sorten.Count; i++)
        {
            if (bedarf[i] == 0)
            {
                continue;
            }
            foreach (var (x, y, gedreht) in sorten[i].Lagen)
            {
                if (x == w && y == h)
                {
                    var eins = new int[bedarf.Length];
                    eins[i] = 1;
                    return (new Wert(gewichte[i], 0, 0, 0), eins, new Glied(0, new Teilknoten(i, gedreht), achse, null, null));
                }
            }
        }
        var andere = Einmasssuche.Andere(achse);
        if (stufen <= 1)
        {
            return (default, bedarf, new Glied(0, null, andere, null, null));
        }
        var l = Ketten(w, h, andere, stufen - 1, rahmen.Frei, bedarf);
        return (l.Wert, l.Verbraucht, new Glied(0, null, andere, l, null));
    }

    /// <summary>
    /// Sinnvolle Streifenbreiten, die vielversprechendste zuerst: ein oder mehrere Teile gleicher Breite nebeneinander, bewertet danach, wie voll ein Streifen
    /// mit nur dieser Sorte würde. Bei Gleichstand geht die breitere vor, damit große Teile zuerst liegen.
    /// </summary>
    private List<int> Breiten(int laenge, int quer, Achse achse, int stufen, bool frei, int[] bedarf)
    {
        var guete = new Dictionary<int, long>();
        for (var i = 0; i < sorten.Count; i++)
        {
            if (bedarf[i] == 0)
            {
                continue;
            }
            foreach (var (x, y, _) in sorten[i].Lagen)
            {
                var (t, q) = achse == Achse.X ? (x, y) : (y, x);
                if (t > laenge || q > quer)
                {
                    continue;
                }
                var reihen = rahmen.Anzahl(quer, q);
                var spalten = stufen <= 2 ? 1 : Math.Min(rahmen.Anzahl(laenge, t), ((bedarf[i] - 1) / reihen) + 1);
                for (var n = 1; n <= spalten; n++)
                {
                    var p = (n * t) + ((n - 1) * rahmen.Fuge);
                    var schneidbar = p == laenge || (quer <= rahmen.Schnittlaenge && rahmen.Messbar(laenge, p) && (frei || rahmen.Haelt(p, laenge - p - rahmen.Fuge)));
                    if (!schneidbar)
                    {
                        continue;
                    }
                    var wert = Math.Min((long)n * reihen, bedarf[i]) * gewichte[i] * 10_000 / ((long)(p + rahmen.Fuge) * (quer + rahmen.Fuge));
                    guete[p] = Math.Max(guete.GetValueOrDefault(p), wert);
                }
            }
        }
        return [.. guete.OrderByDescending(g => g.Value).ThenByDescending(g => g.Key).Select(g => g.Key)];
    }

    private static int[] Minus(int[] a, int[] b)
    {
        var c = new int[a.Length];
        for (var i = 0; i < c.Length; i++)
        {
            c[i] = a[i] - b[i];
        }
        return c;
    }

    private static int[] Plus(int[] a, int[] b)
    {
        var c = new int[a.Length];
        for (var i = 0; i < c.Length; i++)
        {
            c[i] = a[i] + b[i];
        }
        return c;
    }
}
