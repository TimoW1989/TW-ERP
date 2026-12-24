using TwErp.Material.Contracts;

namespace TwErp.Material.Domain.Verschnitt;

/// <summary>Rohe Platte und ihr Rand in Zehntelmillimetern, dazu, wann besäumt wird.</summary>
/// <param name="Schnittlaenge">Längster Schnitt der Säge; int.MaxValue = keine Grenze.</param>
internal sealed record Rohplatte(int Laenge, int Breite, int Rand, int Schnittlaenge)
{
    /// <summary>Diese Seite ist länger als der längste Schnitt, auch wenn ihre beiden Enden schon ab sind.</summary>
    private bool ZuLang(int seite) => Rand > 0 && seite - (2 * Rand) > Schnittlaenge;

    /// <summary>
    /// Die Seiten in dieser Richtung sind für einen Schnitt zu lang: Erst werden die kurzen Seiten besäumt, dann wird quer geteilt, und jeder Streifen verliert den Rand an
    /// seinen beiden Enden nach dem Drehen. Ein Rest wird dabei nicht besäumt. null = die ganze Platte wird zuerst besäumt.
    /// </summary>
    public Achse? JeStreifen => ZuLang(Laenge) ? Achse.X : ZuLang(Breite) ? Achse.Y : null;

    public long Flaeche => (long)Laenge * Breite;

    public long Randflaeche => Flaeche - ((long)(Laenge - (2 * Rand)) * (Breite - (2 * Rand)));
}

/// <summary>
/// Macht aus einem Schnittbaum Lage, Schnittfolge und Flächen. Die Folge ist der Baum Stufe für Stufe, jeder Schnitt trifft also ein Stück, das es schon gibt. Hier steht auch,
/// was beim Sägen im Spanner bleibt: Reicht der Rest einer Kette nicht für den Klemmrand (<see cref="Suchrahmen.Haelt"/>), wird er zuerst abgetrennt und ein breiter Streifen bleibt hinten.
/// </summary>
internal sealed class Plattenlayout
{
    /// <param name="Besaeumen">Der Streifen hat an beiden Enden noch den Pressrand; X, Y, W und H gelten ohne ihn.</param>
    /// <param name="Lage">Zuletzt geklemmte Seite; danach richtet sich, ob gedreht oder gewendet wird.</param>
    /// <param name="Fertig">Steht als Teil schon im Plan, es fehlt nur das Besäumen.</param>
    private sealed record Stueck(string Name, Knoten Inhalt, int X, int Y, int W, int H, int Stufe, Klemmseite? Lage, bool Besaeumen = false, bool Fertig = false);

    private readonly Suchrahmen rahmen;
    private readonly Rohplatte roh;
    private readonly int lagerAb;
    private readonly Func<int, string> kennung;
    private readonly List<Planteil> teile = [];
    private readonly List<Planrest> reste = [];
    private readonly List<Planschnitt> schnitte = [];
    private readonly List<Planklemmung> klemmungen = [];
    private long fugen;
    private readonly List<Planstreifen> zwischenstuecke = [];
    /// <summary>Klemmseite des letzten Schnitts am Stück, das gerade aufliegt.</summary>
    private Klemmseite? lage;
    private int streifen;
    private int maxStufe;

    private Plattenlayout(Suchrahmen rahmen, Rohplatte roh, int lagerAb, Func<int, string> kennung) =>
        (this.rahmen, this.roh, this.lagerAb, this.kennung) = (rahmen, roh, lagerAb, kennung);

    /// <param name="lagerAb">Ab dieser Sorte sind es Lagerplatten.</param>
    /// <param name="kennung">Herkunft des nächsten Teils einer Sorte.</param>
    public static Plattenplan Zeichnen(Knoten plan, Suchrahmen rahmen, Rohplatte roh, int lagerAb, string name, int anzahl, Func<int, string> kennung)
    {
        var l = new Plattenlayout(rahmen, roh, lagerAb, kennung);
        l.PlatteBesaeumen();
        var offen = new Queue<Stueck>();
        plan = Ausgepackt(plan, rahmen.Laenge, rahmen.Breite);
        if (plan is Teilknoten ganze)
        {
            l.teile.Add(new Planteil(1, kennung(ganze.Sorte), Mm(roh.Rand), Mm(roh.Rand), Mm(rahmen.Laenge), Mm(rahmen.Breite), ganze.Gedreht, ganze.Sorte >= lagerAb));
        }
        else
        {
            offen.Enqueue(new Stueck("Platte", plan, roh.Rand, roh.Rand, rahmen.Laenge, rahmen.Breite, 1, l.lage));
        }
        while (offen.TryDequeue(out var s))
        {
            l.Zerlegen(s, offen);
        }
        var fertig = l.teile;
        var einsatz = Qmm(roh.Flaeche);
        var teileflaeche = fertig.Where(t => !t.Lager).Sum(t => t.Laenge * t.Breite);
        var lagerflaeche = fertig.Where(t => t.Lager).Sum(t => t.Laenge * t.Breite);
        var restflaeche = l.reste.Where(r => r.Verwertbar).Sum(r => r.Laenge * r.Breite);
        return new Plattenplan(name, anzahl, fertig, l.reste, l.schnitte,
            new Flaechenbilanz(einsatz, teileflaeche, restflaeche, einsatz - teileflaeche - lagerflaeche - restflaeche, Qmm(l.fugen), lagerflaeche, Qmm(roh.Randflaeche)),
            l.maxStufe, l.schnitte.Where((s, i) => i == 0 || s.AnschlagMm != l.schnitte[i - 1].AnschlagMm || s.Art != l.schnitte[i - 1].Art).Count(),
            Mm(rahmen.Laenge - l.Belegt(plan, Achse.X, rahmen.Laenge, rahmen.Breite)), Mm(rahmen.Breite - l.Belegt(plan, Achse.Y, rahmen.Laenge, rahmen.Breite)), l.klemmungen, [.. l.zwischenstuecke.OrderBy(s => s.Nr)]);
    }

    /// <summary>So lang muss das Rechteck in der gefragten Richtung mindestens sein, damit der Plan noch aufgeht.</summary>
    private int Belegt(Knoten k, Achse richtung, int w, int h)
    {
        if (k is not Kette kette)
        {
            return richtung == Achse.X ? w : h;
        }
        var inX = kette.Achse == Achse.X;
        var streifen = kette.Streifen.Select(s => Belegt(s.Inhalt, richtung, inX ? s.Mass : w, inX ? h : s.Mass));
        return kette.Achse == richtung ? streifen.Sum() + ((kette.Streifen.Count - 1) * rahmen.Fuge) : streifen.Max();
    }

    /// <summary>
    /// Der Rand fällt samt Fuge weg, zuerst an den langen Seiten. Nach dem ersten Schnitt wird die Platte gewendet, der Spanner hält immer die schon besäumte Seite. Ist eine
    /// Seite zu lang für die Säge, kommen die kurzen zuerst.
    /// </summary>
    private void PlatteBesaeumen()
    {
        var (w, h, rand) = (roh.Laenge, roh.Breite, roh.Rand);
        if (rand == 0)
        {
            return;
        }
        var kurzeZuerst = w > roh.Schnittlaenge;
        if (roh.JeStreifen != Achse.X && !kurzeZuerst)
        {
            Rand("Platte", 0, Achse.Y, 0, 0, w, h);
        }
        if (roh.JeStreifen != Achse.Y)
        {
            Rand("Platte", 0, Achse.X, 0, kurzeZuerst ? 0 : rand, w, kurzeZuerst ? h : h - (2 * rand));
        }
        if (roh.JeStreifen != Achse.X && kurzeZuerst)
        {
            Rand("Platte", 0, Achse.Y, rand, 0, w - (2 * rand), h);
        }
    }

    /// <summary>Zwei Randschnitte an den Enden in Richtung <paramref name="achse"/>; Lage und Maß mit Rand.</summary>
    private void Rand(string stueck, int stufe, Achse achse, int x, int y, int w, int h)
    {
        var inX = achse == Achse.X;
        var strecke = inX ? w : h;
        foreach (var (an, haelt, seite) in new[]
        {
            (roh.Rand, strecke - roh.Rand, inX ? Klemmseite.Rechts : Klemmseite.Unten), (strecke - roh.Rand, strecke - (2 * roh.Rand), inX ? Klemmseite.Links : Klemmseite.Oben),
        })
        {
            // Wie bei jedem Schnitt misst der Anschlag, was abfällt; die Fuge kommt dazu und steckt im Rand.
            var auf = haelt + roh.Rand;
            schnitte.Add(new(schnitte.Count + 1, stufe, Schnittart.Besaeumen, stueck, Mm(Math.Max(0, roh.Rand - rahmen.Fuge)), Mm(inX ? h : w), "Rand", Mm(inX ? x + an : x),
                Mm(inX ? y : y + an), Mm(haelt), seite, Mm(inX ? auf : w), Mm(inX ? h : auf), lage));
            lage = seite;
        }
        maxStufe = Math.Max(maxStufe, stufe);
    }

    /// <summary>Ein Streifen, der sein Stück ganz ausfüllt, ist kein eigenes Stück: Es wird gleich in der anderen Richtung weiter geteilt.</summary>
    internal static Knoten Ausgepackt(Knoten k, int w, int h)
    {
        while (k is Kette { Streifen: [var (mass, inhalt)] } kette && mass == (kette.Achse == Achse.X ? w : h))
        {
            k = inhalt;
        }
        return k;
    }

    private void Zerlegen(Stueck s, Queue<Stueck> offen)
    {
        lage = s.Lage;
        if (s.Besaeumen)
        {
            var rand = roh.Rand;
            if (roh.JeStreifen == Achse.X)
            {
                Rand(s.Name, s.Stufe, Achse.Y, s.X, s.Y - rand, s.W, s.H + (2 * rand));
            }
            else
            {
                Rand(s.Name, s.Stufe, Achse.X, s.X - rand, s.Y, s.W + (2 * rand), s.H);
            }
        }
        if (s.Fertig)
        {
            return;
        }
        var kette = (Kette)s.Inhalt;
        if (s.Besaeumen && kette.Achse == roh.JeStreifen)
        {
            // Nach dem Besäumen geht es in der Richtung der ersten Teilung weiter: Dafür wird noch einmal gedreht.
            offen.Enqueue(s with { Stufe = s.Stufe + 1, Lage = lage, Besaeumen = false });
            return;
        }
        maxStufe = Math.Max(maxStufe, s.Stufe);
        var inX = kette.Achse == Achse.X;
        // Der erste Schnitt geht noch über den Rand, wenn er erst danach je Streifen fällt.
        var mitRand = s.Stufe == 1 && roh.JeStreifen == kette.Achse;
        var (x, y, bleibt, quer) = (s.X, s.Y, inX ? s.W : s.H, inX ? s.H : s.W);

        void Schnitt(int an, int haelt, string ergebnis, string? dahinter = null)
        {
            var (cx, cy, lang) = (inX ? x + an : x, inX ? y : y + an, quer);
            if (mitRand)
            {
                (cx, cy, lang) = (inX ? cx : cx - roh.Rand, inX ? cy - roh.Rand : cy, quer + (2 * roh.Rand));
            }
            var seite = inX ? Klemmseite.Rechts : Klemmseite.Unten;
            schnitte.Add(new(schnitte.Count + 1, s.Stufe, inX ? Schnittart.Quer : Schnittart.Laengs, s.Name, Mm(an), Mm(lang), ergebnis, Mm(cx), Mm(cy), Mm(haelt),
                seite, Mm(inX ? bleibt : lang), Mm(inX ? lang : bleibt), lage, dahinter));
            lage = seite;
            fugen += (long)(bleibt - an - haelt) * quer;
        }
        void Weiter(int um) => (x, y, bleibt) = (inX ? x + um : x, inX ? y : y + um, bleibt - um);
        void Rest(int mass)
        {
            var (w, h) = inX ? (mass, s.H) : (s.W, mass);
            // Fällt er vor dem Besäumen ab, behält er den Rand an beiden Enden.
            var rand = mitRand ? 2 * roh.Rand : 0;
            reste.Add(new Planrest(reste.Count + 1, Mm(x), Mm(y), Mm(w), Mm(h), rahmen.Restwert(w, h) > 0, Mm(inX ? w : w + rand), Mm(inX ? h + rand : h)));
        }

        var folge = kette.Streifen.ToList();
        var ueber = bleibt - folge.Sum(f => f.Mass) - ((folge.Count - 1) * rahmen.Fuge);
        if (!rahmen.Frei && (ueber > 0 || folge.Count > 1))
        {
            var k = rahmen.Klemmrand;
            klemmungen.Add(new(s.Stufe, s.Name, inX ? Schnittart.Quer : Schnittart.Laengs, Mm(inX ? x + bleibt - k : x), Mm(inX ? y : y + bleibt - k), Mm(inX ? k : s.W), Mm(inX ? s.H : k)));
        }
        // Vorn weg kommt der Rest, wenn er zu schmal für den Spanner ist oder der letzte Streifen nicht an den Anschlag passt. So misst der Anschlag immer das Stück, das abfällt.
        var restVorn = ueber > 0 && ((!rahmen.Frei && ueber - rahmen.Fuge < rahmen.Klemmrand) || folge[^1].Mass > rahmen.Anschlag);
        if ((restVorn || ueber == 0) && folge[^1].Mass < rahmen.Klemmrand && folge.FindLastIndex(f => f.Mass >= rahmen.Klemmrand) is >= 0 and var breit)
        {
            var breiter = folge[breit];
            folge.RemoveAt(breit);
            folge.Add(breiter);
        }
        // Zuerst die Namen: Der letzte Schnitt nennt auch das Stück, das hinter ihm fertig liegen bleibt.
        var stuecke = folge.ConvertAll(f =>
        {
            var inhalt = Ausgepackt(f.Inhalt, inX ? f.Mass : s.W, inX ? s.H : f.Mass);
            var nummer = inhalt is Teilknoten n ? kennung(n.Sorte) : "";
            return (f.Mass, Inhalt: inhalt, Kennung: nummer, Name: inhalt is not Teilknoten t ? $"Streifen {++streifen}" : t.Sorte >= lagerAb ? $"Lagerplatte {nummer}" : $"Zuschnitt {nummer}");
        });
        while (restVorn && ueber > 0)
        {
            var rest = Math.Min(Math.Max(0, ueber - rahmen.Fuge), rahmen.Anschlag);
            var weg = Math.Min(ueber, rest + rahmen.Fuge);
            Schnitt(rest, bleibt - weg, rest > 0 ? "Rest" : "Anschnitt", stuecke.Count == 1 && weg == ueber ? stuecke[0].Name : null);
            if (rest > 0)
            {
                Rest(rest);
            }
            Weiter(weg);
            ueber -= weg;
        }
        for (var i = 0; i < stuecke.Count; i++)
        {
            var (mass, inhalt, nummer, name) = stuecke[i];
            if (mass < bleibt)
            {
                var haelt = Math.Max(0, bleibt - mass - rahmen.Fuge);
                var dahinter = i == stuecke.Count - 1 ? haelt > 0 ? "Rest" : null : i == stuecke.Count - 2 && stuecke[^1].Mass == haelt ? stuecke[^1].Name : null;
                Schnitt(mass, haelt, name, dahinter);
            }
            var stueck = new Stueck(name, inhalt, x, y, inX ? mass : s.W, inX ? s.H : mass, s.Stufe + 1, lage, mitRand);
            if (inhalt is Teilknoten teil)
            {
                teile.Add(new Planteil(teile.Count + 1, nummer, Mm(x), Mm(y), Mm(stueck.W), Mm(stueck.H), teil.Gedreht, teil.Sorte >= lagerAb));
                if (mitRand)
                {
                    offen.Enqueue(stueck with { Fertig = true });
                }
            }
            else
            {
                zwischenstuecke.Add(new(int.Parse(name.AsSpan("Streifen ".Length), System.Globalization.CultureInfo.InvariantCulture), Mm(x), Mm(y), Mm(stueck.W), Mm(stueck.H)));
                offen.Enqueue(stueck);
            }
            Weiter(Math.Min(mass + rahmen.Fuge, bleibt));
        }
        if (bleibt > 0)
        {
            Rest(bleibt);
        }
    }

    internal static decimal Mm(long zehntel) => zehntel / 10m;

    private static decimal Qmm(long zehntelquadrat) => zehntelquadrat / 100m;
}
