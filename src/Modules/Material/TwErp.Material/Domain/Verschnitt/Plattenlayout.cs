using TwErp.Material.Contracts;

namespace TwErp.Material.Domain.Verschnitt;

/// <summary>Macht aus einem Schnittbaum Lage, Schnittfolge und Flächen. Die Folge ist der Baum Stufe für Stufe, jeder Schnitt trifft also ein Stück, das es schon gibt.</summary>
internal sealed class Plattenlayout
{
    private sealed record Stueck(string Name, Knoten Inhalt, int X, int Y, int W, int H, int Stufe);

    private readonly Suchrahmen rahmen;
    private readonly int rand;
    private readonly List<(int Sorte, Planteil Teil)> teile = [];
    private readonly List<Planrest> reste = [];
    private readonly List<Planschnitt> schnitte = [];
    private long fugen;
    private int streifen;
    private int maxStufe;

    private Plattenlayout(Suchrahmen rahmen, int rand) => (this.rahmen, this.rand) = (rahmen, rand);

    /// <param name="rohLaenge">Platte vor dem Besäumen in Zehntelmillimetern.</param>
    /// <param name="kennung">Herkunft des nächsten Teils einer Sorte.</param>
    public static Plattenplan Zeichnen(Knoten plan, Suchrahmen rahmen, int rohLaenge, int rohBreite, int rand, string name, int anzahl, Func<int, string> kennung)
    {
        var l = new Plattenlayout(rahmen, rand);
        if (rand > 0)
        {
            l.Besaeumen(rohLaenge, rohBreite);
        }
        var offen = new Queue<Stueck>();
        offen.Enqueue(new Stueck("Platte", plan, rand, rand, rahmen.Laenge, rahmen.Breite, 1));
        while (offen.TryDequeue(out var s))
        {
            l.Zerlegen(s, offen);
        }
        var fertig = l.teile.Select(t => t.Teil with { Kennung = kennung(t.Sorte) }).ToList();
        var einsatz = Qmm((long)rohLaenge * rohBreite);
        var teileflaeche = fertig.Sum(t => t.Laenge * t.Breite);
        var restflaeche = l.reste.Where(r => r.Verwertbar).Sum(r => r.Laenge * r.Breite);
        return new Plattenplan(name, anzahl, fertig, l.reste, l.schnitte, new Flaechenbilanz(einsatz, teileflaeche, restflaeche, einsatz - teileflaeche - restflaeche, Qmm(l.fugen)),
            l.maxStufe, l.schnitte.Where((s, i) => i == 0 || s.AnschlagMm != l.schnitte[i - 1].AnschlagMm || s.Art != l.schnitte[i - 1].Art).Count(),
            Mm(rand + rahmen.Laenge) - fertig.Max(t => t.X + t.Laenge), Mm(rand + rahmen.Breite) - fertig.Max(t => t.Y + t.Breite));
    }

    /// <summary>Erst die beiden Seiten in Plattenlänge, dann die beiden anderen; der Rand fällt samt Fuge weg.</summary>
    private void Besaeumen(int w, int h)
    {
        void Rand(int laenge, int x, int y) => schnitte.Add(new(schnitte.Count + 1, 0, Schnittart.Besaeumen, "Platte", Mm(rand), Mm(laenge), "Rand", Mm(x), Mm(y)));
        Rand(w, 0, rand);
        Rand(w, 0, h - rand);
        Rand(h - (2 * rand), rand, rand);
        Rand(h - (2 * rand), w - rand, rand);
    }

    private void Zerlegen(Stueck s, Queue<Stueck> offen)
    {
        if (s.Inhalt is Teilknoten t)
        {
            teile.Add((t.Sorte, new Planteil(teile.Count + 1, "", Mm(s.X), Mm(s.Y), Mm(s.W), Mm(s.H), t.Gedreht)));
            return;
        }
        var kette = (Kette)s.Inhalt;
        maxStufe = Math.Max(maxStufe, s.Stufe);
        var inX = kette.Achse == Achse.X;
        var (x, y, bleibt, quer) = (s.X, s.Y, inX ? s.W : s.H, inX ? s.H : s.W);
        foreach (var (mass, inhalt) in kette.Streifen)
        {
            // Der Name steht fest, bevor das Teil an der Reihe ist: Teile zählen in der Reihenfolge, in der sie von der Säge kommen.
            var name = inhalt is Teilknoten ? $"Teil {teile.Count + 1}" : $"Streifen {++streifen}";
            if (mass < bleibt)
            {
                // Passt der Streifen nicht an den Anschlag, wird das Stück dahinter gemessen.
                var hinten = mass > rahmen.Anschlag;
                schnitte.Add(new(schnitte.Count + 1, s.Stufe, inX ? Schnittart.Quer : Schnittart.Laengs, s.Name,
                    Mm(hinten ? Math.Max(0, bleibt - mass - rahmen.Fuge) : mass), Mm(quer), hinten ? $"{name} (Rest am Anschlag)" : name, Mm(inX ? x + mass : x), Mm(inX ? y : y + mass)));
                fugen += (long)Math.Min(rahmen.Fuge, bleibt - mass) * quer;
            }
            var stueck = new Stueck(name, inhalt, x, y, inX ? mass : s.W, inX ? s.H : mass, s.Stufe + 1);
            if (inhalt is Teilknoten)
            {
                Zerlegen(stueck, offen);
            }
            else
            {
                offen.Enqueue(stueck);
            }
            var weiter = Math.Min(mass + rahmen.Fuge, bleibt);
            bleibt -= weiter;
            (x, y) = inX ? (x + weiter, y) : (x, y + weiter);
        }
        if (bleibt > 0)
        {
            var (w, h) = inX ? (bleibt, s.H) : (s.W, bleibt);
            reste.Add(new Planrest(reste.Count + 1, Mm(x), Mm(y), Mm(w), Mm(h), rahmen.Restwert(w, h) > 0));
        }
    }

    internal static decimal Mm(long zehntel) => zehntel / 10m;

    private static decimal Qmm(long zehntelquadrat) => zehntelquadrat / 100m;
}
