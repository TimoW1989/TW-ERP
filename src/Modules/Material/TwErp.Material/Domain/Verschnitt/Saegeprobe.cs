using TwErp.Material.Contracts;

namespace TwErp.Material.Domain.Verschnitt;

/// <summary>
/// Die Grundregel an einer Stelle: Kein Schnitt ist länger als der längste Schnitt der Säge, keiner misst über den Anschlag hinaus, und jeder lässt dem Spanner genug Platz.
/// Geprüft wird die fertige Schnittfolge selbst, mit dem Rand, den die Stücke in diesem Augenblick noch haben: Sie wird an einer gedachten Platte nachgesägt.
/// </summary>
internal static class Saegeprobe
{
    private readonly record struct Stueck(decimal X, decimal Y, decimal L, decimal B);

    /// <returns>Der erste Verstoß als Satz; null = die Folge ist sägbar und ergibt genau die Teile des Plans.</returns>
    public static string? Verstoss(Plattenplan plan, Suchrahmen r, Rohplatte roh)
    {
        var (schnittlaenge, anschlag, klemmrand, rand) = (Plattenlayout.Mm(r.Schnittlaenge), Plattenlayout.Mm(r.Anschlag), Plattenlayout.Mm(r.Klemmrand), Plattenlayout.Mm(roh.Rand));
        var tisch = new List<Stueck> { new(0m, 0m, Plattenlayout.Mm(roh.Laenge), Plattenlayout.Mm(roh.Breite)) };
        foreach (var s in plan.Schnitte)
        {
            var inX = s.Klemmseite is Klemmseite.Rechts or Klemmseite.Links;
            var i = tisch.FindIndex(t => inX ? t.Y == s.Y && t.B == s.LaengeMm && t.X <= s.X && s.X <= t.X + t.L : t.X == s.X && t.L == s.LaengeMm && t.Y <= s.Y && s.Y <= t.Y + t.B);
            if (i < 0)
            {
                return $"Schnitt {s.Nr} trifft kein Stück von Kante zu Kante.";
            }
            var t = tisch[i];
            var (laenge, strecke) = inX ? (t.B, t.L) : (t.L, t.B);
            var ab = inX ? s.X - t.X : s.Y - t.Y;
            // Beim Besäumen liegt die Marke an der Kante, die stehen bleibt; vom zweiten Ende her ist das die andere Seite.
            var haelt = s.Klemmseite is Klemmseite.Links or Klemmseite.Oben ? ab : s.Art == Schnittart.Besaeumen ? strecke - ab : s.HaltMm;
            if (laenge > schnittlaenge)
            {
                return $"Schnitt {s.Nr} wäre {Verschnittrechner.Zahl(laenge)} mm lang, die Säge schneidet höchstens {Verschnittrechner.Zahl(schnittlaenge)} mm.";
            }
            if (s.AnschlagMm < 0m || s.AnschlagMm > anschlag)
            {
                return $"Schnitt {s.Nr} braucht {Verschnittrechner.Zahl(s.AnschlagMm)} mm am Anschlag, möglich sind {Verschnittrechner.Zahl(anschlag)} mm.";
            }
            if (haelt != s.HaltMm || haelt < klemmrand)
            {
                return $"Bei Schnitt {s.Nr} bleiben {Verschnittrechner.Zahl(haelt)} mm im Spanner, nötig sind {Verschnittrechner.Zahl(klemmrand)} mm.";
            }
            if (s.Stufe > r.Stufen)
            {
                return $"Schnitt {s.Nr} braucht {s.Stufe} Schnittstufen, die Säge hat {r.Stufen}.";
            }
            tisch.RemoveAt(i);
            if (s.Klemmseite is Klemmseite.Links or Klemmseite.Oben)
            {
                tisch.Add(inX ? t with { L = ab } : t with { B = ab });
                continue;
            }
            tisch.Add(inX ? t with { X = t.X + strecke - haelt, L = haelt } : t with { Y = t.Y + strecke - haelt, B = haelt });
            if (s.Art != Schnittart.Besaeumen && ab > 0m)
            {
                tisch.Add(inX ? t with { L = ab } : t with { B = ab });
            }
        }
        var teile = plan.Teile.Select(x => new Stueck(x.X, x.Y, x.Laenge, x.Breite)).ToHashSet();
        return teile.Count == plan.Teile.Count && teile.IsSubsetOf(tisch) ? null : "Die Schnittfolge ergibt nicht alle Teile des Plans.";
    }
}
