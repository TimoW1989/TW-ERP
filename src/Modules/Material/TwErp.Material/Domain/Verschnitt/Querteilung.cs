namespace TwErp.Material.Domain.Verschnitt;

/// <summary>
/// Eine Pressplatte, die länger ist als der längste Schnitt, wird zuerst quer auf sägbare Längen geteilt; danach verliert jedes Stück den Rand an seinen beiden Enden.
/// Die Suche kennt den Rand nicht und darf mehrere Streifen zu einem überlangen zusammenfassen. Hier werden daraus wieder Stücke, die durch die Säge passen; kein Teil geht verloren.
/// </summary>
internal static class Querteilung
{
    /// <summary>Holt Streifen gleicher Richtung aus überlangen Stücken in die erste Teilung; ihre Reste liegen danach zusammen.</summary>
    public static Knoten Auflisten(Knoten plan, Suchrahmen r, Achse achse)
    {
        if (Plattenlayout.Ausgepackt(plan, r.Laenge, r.Breite) is not Kette kette || kette.Achse != achse)
        {
            return plan;
        }
        var streifen = new List<(int, Knoten)>();
        void Sammeln(Kette k)
        {
            foreach (var (mass, inhalt) in k.Streifen)
            {
                if (Plattenlayout.Ausgepackt(inhalt, achse == Achse.X ? mass : r.Laenge, achse == Achse.X ? r.Breite : mass) is Kette innen && innen.Achse == achse)
                {
                    Sammeln(innen);
                }
                else
                {
                    streifen.Add((mass, inhalt));
                }
            }
        }
        Sammeln(kette);
        return new Kette(achse, streifen);
    }

    /// <summary>
    /// Fasst benachbarte Teile in voller Plattenbreite zu Stücken bis zur längsten Schnittlänge zusammen: Vier Lagerplatten werden so mit zwei statt acht Schnitten besäumt.
    /// Kostet eine Schnittstufe mehr. Teile schmaler als der Klemmrand bleiben einzeln, sonst hielte der Spanner sie am Ende nicht.
    /// </summary>
    public static Knoten Zusammenfassen(Knoten plan, Suchrahmen r, Achse achse)
    {
        if (plan is not Kette kette || kette.Achse != achse || r.Stufen < 3)
        {
            return plan;
        }
        var hoechstens = Math.Min(r.Schnittlaenge, r.Anschlag);
        var stuecke = new List<(int, Knoten)>();
        var gruppe = new List<(int Mass, Knoten Inhalt)>();
        var laenge = 0;
        void Fertig()
        {
            if (gruppe.Count > 0)
            {
                stuecke.Add(gruppe.Count == 1 ? gruppe[0] : (laenge, new Kette(achse, [.. gruppe])));
            }
            gruppe.Clear();
            laenge = 0;
        }
        foreach (var s in kette.Streifen)
        {
            var ganz = s.Mass >= r.Klemmrand && Plattenlayout.Ausgepackt(s.Inhalt, achse == Achse.X ? s.Mass : r.Laenge, achse == Achse.X ? r.Breite : s.Mass) is Teilknoten;
            if (!ganz || (gruppe.Count > 0 && laenge + r.Fuge + s.Mass > hoechstens))
            {
                Fertig();
            }
            if (!ganz)
            {
                stuecke.Add(s);
                continue;
            }
            laenge += s.Mass + (gruppe.Count > 0 ? r.Fuge : 0);
            gruppe.Add(s);
        }
        Fertig();
        return new Kette(achse, stuecke);
    }
}
