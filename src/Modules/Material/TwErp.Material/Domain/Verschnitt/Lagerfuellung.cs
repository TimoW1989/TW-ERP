namespace TwErp.Material.Domain.Verschnitt;

/// <summary>
/// Füllt fertige Pläne mit Lagerplatten auf. Jede Platte behält genau ihre Teile, es kommt nie eine Platte dazu. Je Platte werden mehrere Wege gerechnet: die Reste des
/// vorhandenen Plans füllen, oder dieselben Teile zusammen mit Lagerplatten neu legen. Es zählt die Fläche der Lagerplatten, dann der verwertbare Rest. Gute Pläne, kein Beweis.
/// </summary>
/// <param name="lager">Nach Fläche sortiert; im Schnittbaum tragen sie die Nummern hinter den Teilen.</param>
internal sealed class Lagerfuellung(Suchrahmen rahmen, List<Teilsorte> teile, List<Teilsorte> lager, CancellationToken ct)
{
    /// <summary>So viel zählt die Fläche eines Teils gegen die einer Lagerplatte: einmal gleich viel, einmal gehen Teile klar vor.</summary>
    private static readonly long[] Vorrang = [1, 25];

    private readonly int sorten = teile.Count + lager.Count;

    private readonly List<Mischsuche> neuLegen =
        [.. Vorrang.Select(v => new Mischsuche(rahmen, [.. teile, .. lager], [.. teile.Select(t => v * t.Flaeche), .. lager.Select(l => l.Flaeche)], ct))];

    /// <param name="hoechstens">Höchstzahl je Lagerformat über alle Platten.</param>
    public List<(Knoten Plan, int Anzahl)> Fuellen(List<(Knoten Plan, int Anzahl)> plaene, int[] hoechstens)
    {
        var frei = (int[])hoechstens.Clone();
        var ergebnis = new List<(Knoten, int)>();
        foreach (var (plan, anzahl) in plaene)
        {
            for (var offen = anzahl; offen > 0;)
            {
                var gefuellt = Platte(plan, frei);
                var verbraucht = Zaehlen(gefuellt)[teile.Count..];
                // Die Höchstzahl kann mitten in einer Reihe gleicher Platten enden; der Rest der Reihe wird dann neu gefüllt.
                var mal = Enumerable.Range(0, frei.Length).Where(i => verbraucht[i] > 0).Select(i => frei[i] / verbraucht[i]).Append(offen).Min();
                ergebnis.Add((gefuellt, mal));
                for (var i = 0; i < frei.Length; i++)
                {
                    frei[i] -= mal * verbraucht[i];
                }
                offen -= mal;
            }
        }
        return ergebnis;
    }

    private Knoten Platte(Knoten plan, int[] frei)
    {
        var bedarf = Zaehlen(plan);
        frei.CopyTo(bedarf, teile.Count);
        var offen = (int[])bedarf.Clone();
        Array.Clear(offen, 0, teile.Count);

        var bester = Reste(plan, rahmen.Laenge, rahmen.Breite, rahmen.Stufen, offen);
        var wertung = Wertung(bester);
        foreach (var suche in neuLegen)
        {
            if (suche.Suchen(bedarf) is { } neu && neu.Verbraucht.AsSpan(0, teile.Count).SequenceEqual(bedarf.AsSpan(0, teile.Count))
                && Wertung(neu.Plan) is var w && w.CompareTo(wertung) > 0)
            {
                (bester, wertung) = (neu.Plan, w);
            }
        }
        return bester;
    }

    /// <summary>Hängt an jede Kette mit Rest weitere Streifen aus Lagerplatten, außen zuerst: Dort sind die Reste am größten.</summary>
    /// <param name="offen">Was noch gelegt werden darf; wird vermindert.</param>
    private Knoten Reste(Knoten knoten, int w, int h, int stufen, int[] offen)
    {
        if (knoten is not Kette kette)
        {
            return knoten;
        }
        var inX = kette.Achse == Achse.X;
        var bleibt = Bleibt(kette, w, h);
        IReadOnlyList<(int Mass, Knoten Inhalt)> dazu = [];
        if (bleibt > 0)
        {
            var frei = rahmen.Frei || kette.Streifen.Any(s => s.Mass >= rahmen.Klemmrand);
            (dazu, var verbraucht) = neuLegen[0].Fortsetzen(inX ? bleibt : w, inX ? h : bleibt, kette.Achse, stufen, frei, offen);
            for (var i = 0; i < offen.Length; i++)
            {
                offen[i] -= verbraucht[i];
            }
        }
        return new Kette(kette.Achse, [.. kette.Streifen.Select(s => (s.Mass, Reste(s.Inhalt, inX ? s.Mass : w, inX ? h : s.Mass, stufen - 1, offen))), .. dazu]);
    }

    /// <summary>Was hinter dem letzten Streifen und seiner Fuge übrig ist; höchstens 0 = nichts.</summary>
    private int Bleibt(Kette kette, int w, int h) => (kette.Achse == Achse.X ? w : h) - kette.Streifen.Sum(s => s.Mass + rahmen.Fuge);

    private int[] Zaehlen(Knoten plan)
    {
        var gezaehlt = new int[sorten];
        Verschnittrechner.Zaehlen(plan, gezaehlt);
        return gezaehlt;
    }

    private (long Lagerflaeche, long Restflaeche) Wertung(Knoten plan)
    {
        var gezaehlt = Zaehlen(plan);
        return (lager.Select((l, i) => gezaehlt[teile.Count + i] * l.Flaeche).Sum(), Restflaeche(plan, rahmen.Laenge, rahmen.Breite));
    }

    private long Restflaeche(Knoten knoten, int w, int h)
    {
        if (knoten is not Kette kette)
        {
            return 0;
        }
        var inX = kette.Achse == Achse.X;
        var bleibt = Bleibt(kette, w, h);
        return kette.Streifen.Sum(s => Restflaeche(s.Inhalt, inX ? s.Mass : w, inX ? h : s.Mass)) + (bleibt > 0 ? rahmen.Restwert(inX ? bleibt : w, inX ? h : bleibt) : 0);
    }
}
