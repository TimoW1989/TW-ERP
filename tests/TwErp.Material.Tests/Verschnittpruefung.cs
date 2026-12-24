using TwErp.Material.Contracts;

namespace TwErp.Material.Tests;

/// <summary>
/// Prüft einen Plan ohne Kenntnis des Rechenkerns: Die Schnittfolge wird an einer gedachten Platte nachgesägt. Jeder Schnitt muss ein vorhandenes Rechteck von
/// Kante zu Kante teilen, und am Ende müssen genau die Teile und Reste des Plans auf dem Tisch liegen.
/// </summary>
internal static class Verschnittpruefung
{
    /// <param name="Name">Wie die Schnittfolge das Stück nennt; bei Teilen und Resten des Plans leer.</param>
    private readonly record struct Rechteck(decimal X, decimal Y, decimal L, decimal B, string Name = "", Klemmseite? Lage = null)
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
        Assert.All(plan.Teile, t => Assert.Contains(t.Lager ? auftrag.Lagerplatten! : auftrag.Teile, a => a.Kennung == t.Kennung
            && ((a.LaengeMm, a.BreiteMm) == (t.Laenge, t.Breite) || (a.Drehen && (a.BreiteMm, a.LaengeMm) == (t.Laenge, t.Breite)))));
        for (var i = 0; i < teile.Count; i++)
        {
            for (var k = i + 1; k < teile.Count; k++)
            {
                var (a, b) = (teile[i], teile[k]);
                Assert.True(a.X + a.L + f <= b.X || b.X + b.L + f <= a.X || a.Y + a.B + f <= b.Y || b.Y + b.B + f <= a.Y, $"Teile {i + 1} und {k + 1} liegen enger als eine Fuge.");
            }
        }

        // Nachsägen. Jeder Schnitt, auch das Besäumen, lässt hinten so viel stehen, wie der Spanner braucht.
        var klemmrand = auftrag.Grenzen?.KlemmrandMm ?? 0m;
        var tisch = new List<Rechteck> { new(0m, 0m, platte.LaengeMm, platte.BreiteMm, "Platte") };
        var stufe = 0;
        foreach (var s in plan.Schnitte)
        {
            Assert.True(s.Stufe >= stufe);
            Assert.True(s.HaltMm >= klemmrand, $"Schnitt {s.Nr}: nur {s.HaltMm} mm im Spanner.");
            stufe = s.Stufe;
            if (s.Art == Schnittart.Besaeumen)
            {
                // Der Rand samt Fuge fällt weg. Erst das eine Ende, nach dem Wenden das andere.
                Assert.Equal(Math.Max(0m, r - f), s.AnschlagMm);
                var (k, inX, vorne) = tisch.SelectMany((t, n) => new[] { (n, true, true), (n, true, false), (n, false, true), (n, false, false) }).Single(x =>
                {
                    var t = tisch[x.Item1];
                    var (an, ab, lang) = x.Item2 ? (t.X, t.X + t.L, t.B) : (t.Y, t.Y + t.B, t.L);
                    return t.Name == s.Stueck && lang == s.LaengeMm && (x.Item2 ? t.Y == s.Y : t.X == s.X) && (x.Item3 ? an + r : ab - r) == (x.Item2 ? s.X : s.Y)
                        && s.HaltMm == ab - an - r && (x.Item3 ? an < r : ab > (x.Item2 ? platte.LaengeMm : platte.BreiteMm) - r);
                });
                Assert.Equal((inX, vorne) switch { (true, true) => Klemmseite.Rechts, (true, false) => Klemmseite.Links, (false, true) => Klemmseite.Unten, _ => Klemmseite.Oben }, s.Klemmseite);
                var t = tisch[k] with { Lage = s.Klemmseite };
                Assert.Equal((tisch[k].L, tisch[k].B, tisch[k].Lage), (s.StueckLaengeMm, s.StueckBreiteMm, s.Lage));
                tisch[k] = inX ? t with { X = vorne ? s.X : t.X, L = t.L - r } : t with { Y = vorne ? s.Y : t.Y, B = t.B - r };
                continue;
            }
            var quer = s.Art == Schnittart.Quer;
            var i = tisch.FindIndex(t => quer
                ? t.X <= s.X && s.X <= t.X + t.L && t.Y == s.Y && t.B == s.LaengeMm
                : t.Y <= s.Y && s.Y <= t.Y + t.B && t.X == s.X && t.L == s.LaengeMm);
            Assert.True(i >= 0, $"Schnitt {s.Nr} trifft kein Stück von Kante zu Kante.");
            var stueck = tisch[i];
            Assert.Equal(s.Stueck, stueck.Name);
            Assert.Equal(quer ? Klemmseite.Rechts : Klemmseite.Unten, s.Klemmseite);
            Assert.Equal((stueck.L, stueck.B, stueck.Lage), (s.StueckLaengeMm, s.StueckBreiteMm, s.Lage));
            stueck = stueck with { Lage = s.Klemmseite };
            tisch.RemoveAt(i);
            var (vorn, hinten) = quer
                ? (stueck with { L = s.X - stueck.X }, stueck with { X = stueck.X + stueck.L - s.HaltMm, L = s.HaltMm })
                : (stueck with { B = s.Y - stueck.Y }, stueck with { Y = stueck.Y + stueck.B - s.HaltMm, B = s.HaltMm });
            var mass = quer ? vorn.L : vorn.B;
            var weg = (quer ? stueck.L : stueck.B) - mass - s.HaltMm;
            Assert.True(weg == f || (weg > 0m && weg < f && (mass == 0m || s.HaltMm == 0m)), $"Schnitt {s.Nr}: {weg} mm Fuge.");
            Assert.True(mass > 0m || s.Ergebnis == "Anschnitt");
            Assert.Equal(mass, s.AnschlagMm);
            vorn = vorn with { Name = s.Ergebnis };
            hinten = hinten with { Name = s.Hinten ?? stueck.Name };
            tisch.AddRange(new[] { vorn, hinten }.Where(t => t.L > 0m && t.B > 0m));
        }

        // Wird der Rand erst je Streifen besäumt, behalten die Reste ihn; im Plan zählt nur das nutzbare Maß.
        var reste = plan.Reste.Select(x => new Rechteck(x.X, x.Y, x.Laenge, x.Breite)).ToList();
        Assert.Equal(Sortiert(teile.Concat(reste)), Sortiert(tisch.Select(t =>
        {
            var (x, y) = (Math.Max(t.X, r), Math.Max(t.Y, r));
            return new Rechteck(x, y, Math.Min(t.X + t.L, platte.LaengeMm - r) - x, Math.Min(t.Y + t.B, platte.BreiteMm - r) - y);
        })));
        // Das echte Maß eines Rests steht im Plan, auch wenn sein Rand noch daran ist; jeder Streifen der Folge hat seinen Platz in der Zeichnung.
        if (plan.Schnitte.Count > 0)
        {
            Assert.Equal(tisch.Where(t => t.Name == "Rest").Select(t => (t.L, t.B)).Order(), plan.Reste.Select(x => (x.RohLaenge, x.RohBreite)).Order());
        }
        Assert.Equal(plan.Schnitte.SelectMany(s => new[] { s.Ergebnis, s.Hinten ?? "" }).Where(n => n.StartsWith("Streifen", StringComparison.Ordinal)).Order(StringComparer.Ordinal),
            plan.Streifen.Select(s => $"Streifen {s.Nr}").Order(StringComparer.Ordinal));
        // Was am Ende liegt, heißt in der Schnittfolge wie in der Zeichnung.
        if (plan.Schnitte.Any(s => s.Art != Schnittart.Besaeumen))
        {
            Assert.Equal(plan.Teile.Select((t, n) => teile[n] with { Name = $"{(t.Lager ? "Lagerplatte" : "Zuschnitt")} {t.Kennung}" }).OrderBy(t => t.X).ThenBy(t => t.Y),
                tisch.Where(t => t.Name != "Rest").Select(t => t with { Lage = null }).OrderBy(t => t.X).ThenBy(t => t.Y));
        }
        Assert.All(plan.Reste, x => Assert.Equal(Math.Min(x.Laenge, x.Breite) >= auftrag.RestKurzMm && Math.Max(x.Laenge, x.Breite) >= auftrag.RestLangMm, x.Verwertbar));

        // Flächenbilanz: Teile + Lagerplatten + Reste + Fugen + Rand = Platte.
        var fl = plan.Flaechen;
        var nutzbar = (platte.LaengeMm - (2m * r)) * (platte.BreiteMm - (2m * r));
        Assert.Equal(platte.LaengeMm * platte.BreiteMm, fl.Einsatz);
        Assert.Equal(fl.Einsatz - nutzbar, fl.Rand);
        Assert.Equal(nutzbar - teile.Sum(t => t.Flaeche) - reste.Sum(t => t.Flaeche), fl.Fugen);
        Assert.Equal(plan.Teile.Where(t => t.Lager).Sum(t => t.Laenge * t.Breite), fl.Lager);
        Assert.Equal(fl.Einsatz, fl.Teile + fl.Lager + fl.Reste + fl.Abfall);
        Assert.Equal(fl.Abfall, fl.Fugen + fl.Rand + plan.Reste.Where(x => !x.Verwertbar).Sum(x => x.Laenge * x.Breite));
        Assert.True(plan.Schnittstufen <= (auftrag.Grenzen?.Schnittstufen ?? 3));
        Assert.Equal(klemmrand > 0m && plan.Schnitte.Any(s => s.Art != Schnittart.Besaeumen), plan.Klemmungen.Count > 0);
        Assert.All(plan.Klemmungen, k => Assert.Equal(klemmrand, k.Art == Schnittart.Quer ? k.Laenge : k.Breite));
    }

    private static List<Rechteck> Sortiert(IEnumerable<Rechteck> r) => [.. r.OrderBy(x => x.X).ThenBy(x => x.Y).ThenBy(x => x.L)];
}
