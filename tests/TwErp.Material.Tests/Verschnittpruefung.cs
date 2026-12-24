using TwErp.Material.Contracts;

namespace TwErp.Material.Tests;

/// <summary>
/// Prüft einen Plan ohne Kenntnis des Rechenkerns: Die Schnittfolge wird an einer gedachten Platte nachgesägt. Jeder Schnitt muss ein vorhandenes Rechteck von
/// Kante zu Kante teilen, und am Ende müssen genau die Teile und Reste des Plans auf dem Tisch liegen.
/// </summary>
internal static class Verschnittpruefung
{
    private readonly record struct Rechteck(decimal X, decimal Y, decimal L, decimal B)
    {
        public decimal Flaeche => L * B;
    }

    public static void Pruefen(Plattenplan plan, Verschnittauftrag auftrag)
    {
        var (platte, f) = (auftrag.Platte, auftrag.FugeMm);
        var teile = plan.Teile.Select(t => new Rechteck(t.X, t.Y, t.Laenge, t.Breite)).ToList();

        // In der besäumten Platte, richtiges Maß, zwischen zwei Teilen mindestens eine Fuge.
        var r = platte.BesaeumrandMm;
        Assert.All(teile, t => Assert.True(t.X >= r && t.Y >= r && t.X + t.L <= platte.LaengeMm - r && t.Y + t.B <= platte.BreiteMm - r));
        Assert.All(plan.Teile, t => Assert.Contains(auftrag.Teile, a => a.Kennung == t.Kennung
            && ((a.LaengeMm, a.BreiteMm) == (t.Laenge, t.Breite) || (a.Drehen && (a.BreiteMm, a.LaengeMm) == (t.Laenge, t.Breite)))));
        for (var i = 0; i < teile.Count; i++)
        {
            for (var k = i + 1; k < teile.Count; k++)
            {
                var (a, b) = (teile[i], teile[k]);
                Assert.True(a.X + a.L + f <= b.X || b.X + b.L + f <= a.X || a.Y + a.B + f <= b.Y || b.Y + b.B + f <= a.Y, $"Teile {i + 1} und {k + 1} liegen enger als eine Fuge.");
            }
        }

        // Nachsägen.
        var tisch = new List<Rechteck> { new(0m, 0m, platte.LaengeMm, platte.BreiteMm) };
        decimal gesaegt = 0m;
        decimal rand = 0m;
        var stufe = 0;
        foreach (var s in plan.Schnitte)
        {
            Assert.True(s.Stufe >= stufe);
            stufe = s.Stufe;
            var quer = s.Art == Schnittart.Quer || (s.Art == Schnittart.Besaeumen && s.Nr > 2);
            var i = tisch.FindIndex(t => quer
                ? t.X <= s.X && s.X <= t.X + t.L && t.Y == s.Y && t.B == s.LaengeMm
                : t.Y <= s.Y && s.Y <= t.Y + t.B && t.X == s.X && t.L == s.LaengeMm);
            Assert.True(i >= 0, $"Schnitt {s.Nr} trifft kein Stück von Kante zu Kante.");
            var stueck = tisch[i];
            tisch.RemoveAt(i);
            if (s.Art == Schnittart.Besaeumen)
            {
                // Der Rand samt Fuge fällt weg, übrig bleibt die Seite, die am Anschlag liegt.
                var neu = s.Nr switch
                {
                    1 => stueck with { Y = s.Y, B = stueck.B - r },
                    2 => stueck with { B = stueck.B - r },
                    3 => stueck with { X = s.X, L = stueck.L - r },
                    _ => stueck with { L = stueck.L - r },
                };
                Assert.Equal(r, s.AnschlagMm);
                rand += stueck.Flaeche - neu.Flaeche;
                tisch.Add(neu);
                continue;
            }
            var (vorn, hinten) = quer
                ? (stueck with { L = s.X - stueck.X }, new Rechteck(s.X + f, stueck.Y, stueck.X + stueck.L - s.X - f, stueck.B))
                : (stueck with { B = s.Y - stueck.Y }, new Rechteck(stueck.X, s.Y + f, stueck.L, stueck.Y + stueck.B - s.Y - f));
            var mass = quer ? vorn.L : vorn.B;
            var dahinter = quer ? hinten.L : hinten.B;
            Assert.True(mass > 0m && dahinter > -f, $"Schnitt {s.Nr} trennt nichts ab.");
            Assert.Equal(s.Ergebnis.EndsWith("(Rest am Anschlag)", StringComparison.Ordinal) ? Math.Max(0m, dahinter) : mass, s.AnschlagMm);
            tisch.Add(vorn);
            if (dahinter > 0m)
            {
                tisch.Add(hinten);
            }
            gesaegt += stueck.Flaeche - vorn.Flaeche - (dahinter > 0m ? hinten.Flaeche : 0m);
        }

        var reste = plan.Reste.Select(x => new Rechteck(x.X, x.Y, x.Laenge, x.Breite)).ToList();
        Assert.Equal(Sortiert(teile.Concat(reste)), Sortiert(tisch));
        Assert.All(plan.Reste, x => Assert.Equal(Math.Min(x.Laenge, x.Breite) >= auftrag.RestKurzMm && Math.Max(x.Laenge, x.Breite) >= auftrag.RestLangMm, x.Verwertbar));

        // Flächenbilanz: Teile + Reste + Fugen + Rand = Platte.
        Assert.Equal(platte.LaengeMm * platte.BreiteMm, teile.Sum(t => t.Flaeche) + reste.Sum(t => t.Flaeche) + gesaegt + rand);
        Assert.Equal(gesaegt, plan.Flaechen.Fugen);
        Assert.Equal(plan.Flaechen.Einsatz, plan.Flaechen.Teile + plan.Flaechen.Reste + plan.Flaechen.Abfall);
        Assert.Equal(plan.Flaechen.Abfall, gesaegt + rand + plan.Reste.Where(x => !x.Verwertbar).Sum(x => x.Laenge * x.Breite));
        Assert.True(plan.Schnittstufen <= (auftrag.Grenzen?.Schnittstufen ?? 3));
    }

    private static List<Rechteck> Sortiert(IEnumerable<Rechteck> r) => [.. r.OrderBy(x => x.X).ThenBy(x => x.Y).ThenBy(x => x.L)];
}
