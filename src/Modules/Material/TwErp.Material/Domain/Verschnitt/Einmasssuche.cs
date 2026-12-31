namespace TwErp.Material.Domain.Verschnitt;

/// <summary>
/// Vollständige Suche für ein einziges Maß: größte Stückzahl auf einem Rechteck bei durchgehenden Schnitten und begrenzten Schnittstufen; bei gleicher Stückzahl
/// die größte verwertbare Restfläche, dann die wenigsten Schnittstufen und Schnitte. Vollständig heißt: Jeder Plan lässt sich so zusammenschieben, dass jede Streifenbreite eine
/// Summe aus Teilmaßen und Fugen ist, ohne ein Teil zu verlieren; genau diese Breiten werden alle geprüft.
/// </summary>
/// <param name="durchlaeufeHoechstens">So viele Durchläufe (je Schnittstufe erst X, dann Y) und nicht mehr, siehe <see cref="Durchlaeufe"/>.</param>
internal sealed class Einmasssuche(Suchrahmen rahmen, Teilsorte teil, long schrittgrenze, CancellationToken ct, int durchlaeufeHoechstens = int.MaxValue)
{
    private readonly record struct Wert(int Stueck, long Rest, int Schnitte)
    {
        public static Wert operator +(Wert a, Wert b) => new(a.Stueck + b.Stueck, a.Rest + b.Rest, a.Schnitte + b.Schnitte);

        public bool BesserAls(Wert b) => Stueck != b.Stueck ? Stueck > b.Stueck : Rest != b.Rest ? Rest > b.Rest : Schnitte < b.Schnitte;
    }

    /// <param name="Frei">Ein Streifen dieser Kette reicht schon für den Klemmrand.</param>
    private readonly record struct Zustand(int W, int H, Achse Achse, int Stufen, bool Frei);

    private readonly Dictionary<Zustand, (Wert Wert, int Mass)> bekannt = [];
    private readonly int[] kanten = teil.Drehbar && teil.A != teil.B ? [teil.A, teil.B] : [teil.A];
    private int[] breitenX = [];
    private int[] breitenY = [];
    private long schritte;
    private int tiefe;

    /// <summary>Die Schrittgrenze ist erreicht: Der Plan ist sägbar und gut, aber nur für weniger Schnittstufen vollständig gesucht.</summary>
    public bool Abgebrochen { get; private set; }

    /// <summary>So viele Durchläufe sind vollständig gerechnet; nur sie bestimmen das Ergebnis.</summary>
    public int Durchlaeufe { get; private set; }

    public (int Stueck, Knoten? Plan) Suchen()
    {
        breitenX = Summen(rahmen.Laenge, Achse.X);
        breitenY = Summen(rahmen.Breite, Achse.Y);
        if (IstTeil(rahmen.Laenge, rahmen.Breite) is { } ganz)
        {
            return (1, ganz);
        }
        // Eine Stufe mehr heißt einmal mehr drehen: nur, wenn es dafür mehr Teile oder mehr verwertbaren Rest gibt.
        Wert bester = default;
        Zustand? start = null;
        for (var stufen = 1; stufen <= rahmen.Stufen && !Abgebrochen; stufen++)
        {
            foreach (var achse in new[] { Achse.X, Achse.Y })
            {
                if (Durchlaeufe == durchlaeufeHoechstens)
                {
                    break;
                }
                var z = new Zustand(rahmen.Laenge, rahmen.Breite, achse, stufen, rahmen.Frei);
                var wert = Ketten(z);
                if (Abgebrochen)
                {
                    break;
                }
                Durchlaeufe++;
                if (wert.Stueck > 0 && (start is null || (wert.Stueck, wert.Rest).CompareTo((bester.Stueck, bester.Rest)) > 0
                    || (start.Value.Stufen == stufen && wert.BesserAls(bester))))
                {
                    (bester, start) = (wert, z);
                }
            }
        }
        return start is { } s ? (bester.Stueck, Bauen(s)) : (0, null);
    }

    private int[] Kanten(Achse achse) => achse == Achse.X || kanten.Length == 2 ? kanten : [teil.B];

    /// <summary>Alle Summen aus Teilmaßen und Fugen bis zur Grenze.</summary>
    private int[] Summen(int grenze, Achse achse)
    {
        var erreichbar = new bool[grenze + 1];
        var liste = new List<int>();
        for (var i = 1; i <= grenze; i++)
        {
            foreach (var k in Kanten(achse))
            {
                if (i == k || (i - k - rahmen.Fuge > 0 && erreichbar[i - k - rahmen.Fuge]))
                {
                    erreichbar[i] = true;
                    liste.Add(i);
                    break;
                }
            }
        }
        return [.. liste];
    }

    private Teilknoten? IstTeil(int w, int h)
    {
        foreach (var (x, y, gedreht) in teil.Lagen)
        {
            if (x == w && y == h)
            {
                return new Teilknoten(0, gedreht);
            }
        }
        return null;
    }

    /// <summary>Bester Wert für ein Rechteck, das nur in Richtung der Achse geschnitten wird, die Streifen danach in der anderen.</summary>
    private Wert Ketten(Zustand z)
    {
        if (Abgebrochen)
        {
            return default;
        }
        if (bekannt.TryGetValue(z, out var fertig))
        {
            return fertig.Wert;
        }
        if (++tiefe > Suchrahmen.Suchtiefe)
        {
            Abgebrochen = true;
            return default;
        }
        var (w, h, achse, stufen, frei) = z;
        var laenge = achse == Achse.X ? w : h;
        var quer = achse == Achse.X ? h : w;
        var bester = new Wert(0, rahmen.Restwert(w, h), 0);
        var mass = 0;
        // Auf den letzten zwei Stufen muss der Streifen schon ein Teilmaß breit sein, sonst fehlt ein Schnitt.
        var breiten = stufen <= 2 ? Kanten(achse) : achse == Achse.X ? breitenX : breitenY;
        foreach (var p in quer <= rahmen.Schnittlaenge || breiten.Contains(laenge) ? breiten : [])
        {
            if (p > laenge)
            {
                if (stufen > 2)
                {
                    break;
                }
                continue;
            }
            if ((p < laenge && quer > rahmen.Schnittlaenge) || !rahmen.Messbar(laenge, p) || (p < laenge && !frei && !rahmen.Haelt(p, laenge - p - rahmen.Fuge)))
            {
                continue;
            }
            if (++schritte > schrittgrenze)
            {
                Abgebrochen = true;
                return default;
            }
            if ((schritte & 0xFFFF) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }
            var (sw, sh) = achse == Achse.X ? (p, h) : (w, p);
            Wert streifen;
            if (IstTeil(sw, sh) is not null)
            {
                streifen = new Wert(1, 0, 0);
            }
            else if (stufen > 1)
            {
                streifen = Ketten(new(sw, sh, Andere(achse), stufen - 1, rahmen.Frei));
                if (streifen.Stueck == 0)
                {
                    continue;
                }
            }
            else
            {
                continue;
            }
            var wert = streifen;
            if (p < laenge)
            {
                wert += new Wert(0, 0, 1);
                if (laenge - p - rahmen.Fuge is > 0 and var bleibt)
                {
                    wert += Ketten(achse == Achse.X ? new(bleibt, h, achse, stufen, frei || p >= rahmen.Klemmrand) : new(w, bleibt, achse, stufen, frei || p >= rahmen.Klemmrand));
                }
            }
            if (wert.BesserAls(bester))
            {
                (bester, mass) = (wert, p);
            }
        }
        if (Abgebrochen)
        {
            return default;
        }
        tiefe--;
        bekannt[z] = (bester, mass);
        return bester;
    }

    private Kette Bauen(Zustand z)
    {
        var streifen = new List<(int, Knoten)>();
        var (w, h, achse, stufen, frei) = z;
        while (bekannt.TryGetValue(new(w, h, achse, stufen, frei), out var b) && b.Mass > 0)
        {
            var p = b.Mass;
            var (sw, sh) = achse == Achse.X ? (p, h) : (w, p);
            streifen.Add((p, IstTeil(sw, sh) as Knoten ?? Bauen(new(sw, sh, Andere(achse), stufen - 1, rahmen.Frei))));
            frei |= p >= rahmen.Klemmrand;
            var bleibt = (achse == Achse.X ? w : h) - p - rahmen.Fuge;
            if (bleibt <= 0)
            {
                break;
            }
            (w, h) = achse == Achse.X ? (bleibt, h) : (w, bleibt);
        }
        return new Kette(achse, streifen);
    }

    internal static Achse Andere(Achse a) => a == Achse.X ? Achse.Y : Achse.X;
}
