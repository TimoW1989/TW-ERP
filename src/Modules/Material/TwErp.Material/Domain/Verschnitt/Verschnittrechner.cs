using System.Runtime.ExceptionServices;
using TwErp.Material.Contracts;

namespace TwErp.Material.Domain.Verschnitt;

/// <summary>Implementiert <see cref="IVerschnittrechner"/> (Konzept Verschnittplan, Abschnitt 2).</summary>
public sealed class Verschnittrechner : IVerschnittrechner
{
    public const int TeileHoechstens = 30;
    public const int LagerformateHoechstens = 20;
    public const int MengeHoechstens = 100_000;
    public const int PlattenHoechstens = 2_000;
    /// <summary>Kleinere Teile oder mehr auf einer Platte plant niemand an der Plattensäge.</summary>
    public const int TeileJePlatteHoechstens = 10_000;
    public const decimal TeilMindestens = 10m;
    public const decimal MassHoechstens = 20_000m;
    public const decimal FugeHoechstens = 20m;
    public const int StufenHoechstens = 5;

    /// <summary>Ohne gepflegte Säge: Längs-, Quer- und Nachschnitt.</summary>
    public const int StufenVorgabe = 3;

    /// <summary>So beginnt die Meldung, wenn ein fertiger Plan die Probe an der Säge nicht besteht (<see cref="Saegeprobe"/>).</summary>
    internal const string NichtSaegbar = "Aus dieser Platte ist kein sägbarer Plan gefunden worden:";

    /// <summary>Aufrufstapel einer Rechnung in Byte; <see cref="Suchrahmen.Suchtiefe"/> braucht rund ein Sechstel davon.</summary>
    internal const int Stapel = 16 * 1024 * 1024;

    /// <summary>Rechenschritte der vollständigen Suche, bei mehreren Maßen auf alle verteilt (dort dient sie nur der unteren Schranke).</summary>
    private const long Suchschritte = 1_500_000;

    public IReadOnlyDictionary<string, string> Pruefen(Verschnittauftrag auftrag)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        var fehler = new Dictionary<string, string>();
        void Mass(string feld, string name, decimal wert, decimal min, decimal max)
        {
            if (wert < min || wert > max || decimal.Round(wert, 1) != wert)
            {
                fehler[feld] = FormattableString.Invariant($"{name}: {min:0.#} bis {max:0} mm, höchstens eine Nachkommastelle.").Replace("0.", "0,", StringComparison.Ordinal);
            }
        }
        if (auftrag.Teile.Count is 0 or > TeileHoechstens)
        {
            fehler["teile"] = auftrag.Teile.Count == 0 ? "Mindestens einen Zuschnitt eingeben." : $"Höchstens {TeileHoechstens} verschiedene Zuschnitte.";
        }
        for (var i = 0; i < auftrag.Teile.Count; i++)
        {
            var t = auftrag.Teile[i];
            Mass($"teile[{i}].laengeMm", "Länge", t.LaengeMm, TeilMindestens, MassHoechstens);
            Mass($"teile[{i}].breiteMm", "Breite", t.BreiteMm, TeilMindestens, MassHoechstens);
            if (t.Menge is < 1 or > MengeHoechstens)
            {
                fehler[$"teile[{i}].menge"] = "Menge: 1 bis 100.000 Stück.";
            }
        }
        var p = auftrag.Platte;
        Mass("platte.laengeMm", "Plattenlänge", p.LaengeMm, 1m, MassHoechstens);
        Mass("platte.breiteMm", "Plattenbreite", p.BreiteMm, 1m, MassHoechstens);
        Mass("platte.besaeumrandMm", "Besäumrand", p.BesaeumrandMm, 0m, 500m);
        if (p.Anzahl is < 1 or > PlattenHoechstens)
        {
            fehler["platte.anzahl"] = "Anzahl: 1 bis 2.000 Platten oder leer.";
        }
        Mass("fugeMm", "Schnittfuge", auftrag.FugeMm, 0.1m, FugeHoechstens);
        Mass("restKurzMm", "Mindestrest kurze Kante", auftrag.RestKurzMm, 0m, MassHoechstens);
        Mass("restLangMm", "Mindestrest lange Kante", auftrag.RestLangMm, 0m, MassHoechstens);
        if (auftrag.Grenzen?.Schnittstufen is < 1 or > StufenHoechstens)
        {
            fehler["grenzen.schnittstufen"] = $"Schnittstufen: 1 bis {StufenHoechstens}.";
        }
        if (auftrag.Grenzen?.KlemmrandMm is { } klemm)
        {
            Mass("grenzen.klemmrandMm", "Klemmrand", klemm, 0m, 5_000m);
        }
        var lager = auftrag.Lagerplatten ?? [];
        if (lager.Count > LagerformateHoechstens)
        {
            fehler["lagerplatten"] = $"Höchstens {LagerformateHoechstens} Lagerformate.";
        }
        for (var i = 0; i < lager.Count; i++)
        {
            Mass($"lagerplatten[{i}].laengeMm", "Länge", lager[i].LaengeMm, TeilMindestens, MassHoechstens);
            Mass($"lagerplatten[{i}].breiteMm", "Breite", lager[i].BreiteMm, TeilMindestens, MassHoechstens);
            if (lager[i].Menge is < 1 or > MengeHoechstens)
            {
                fehler[$"lagerplatten[{i}].menge"] = "Höchstzahl: 1 bis 100.000 Stück.";
            }
        }
        return fehler;
    }

    public Verschnittergebnis Rechnen(Verschnittauftrag auftrag, CancellationToken ct = default)
    {
        if (Pruefen(auftrag) is { Count: > 0 } fehler)
        {
            throw new ArgumentException(string.Join(" ", fehler.Values), nameof(auftrag));
        }
        // Viele kleine Teile in einer Reihe verschachteln die Suche tief. Ein voller Stapel beendete den Server, deshalb ein eigener Faden mit genug davon.
        Verschnittergebnis? ergebnis = null;
        ExceptionDispatchInfo? ausnahme = null;
        var faden = new Thread(() =>
        {
            try
            {
                ergebnis = Planen(auftrag, ct);
            }
            catch (Exception ex)
            {
                ausnahme = ExceptionDispatchInfo.Capture(ex);
            }
        }, Stapel)
        { IsBackground = true, Name = "Verschnittplan" };
        faden.Start();
        faden.Join();
        ausnahme?.Throw();
        return ergebnis!;
    }

    private static Verschnittergebnis Planen(Verschnittauftrag auftrag, CancellationToken ct)
    {
        var platte = auftrag.Platte;
        var rand = Zehntel(platte.BesaeumrandMm);
        var (rohL, rohB) = (Zehntel(platte.LaengeMm), Zehntel(platte.BreiteMm));
        var g = auftrag.Grenzen ?? new Verschnittgrenzen();
        var rahmen = new Suchrahmen(rohL - (2 * rand), rohB - (2 * rand), Zehntel(auftrag.FugeMm), Zehntel(auftrag.RestKurzMm), Zehntel(auftrag.RestLangMm),
            Grenze(g.SchnittlaengeMm), Grenze(g.AnschlagMm), g.Schnittstufen ?? StufenVorgabe, Zehntel(g.KlemmrandMm ?? 0m));
        var roh = new Rohplatte(rohL, rohB, rand, rahmen.Schnittlaenge);

        // Gleiche Maße sind eine Sorte; danach zählt nur noch die Größe, nicht die Reihenfolge der Eingabe.
        var gruppen = auftrag.Teile
            .GroupBy(t => t.Drehen
                ? (A: Zehntel(Math.Max(t.LaengeMm, t.BreiteMm)), B: Zehntel(Math.Min(t.LaengeMm, t.BreiteMm)), t.Drehen)
                : (A: Zehntel(t.LaengeMm), B: Zehntel(t.BreiteMm), t.Drehen))
            .OrderByDescending(x => (long)x.Key.A * x.Key.B).ThenByDescending(x => x.Key.A).ThenBy(x => x.Key.Drehen)
            .ToList();
        var sorten = gruppen.ConvertAll(x => Sorte(x.Key.A, x.Key.B, x.Key.Drehen, rahmen, roh));
        var bedarf = gruppen.ConvertAll(x => x.Sum(t => t.Menge)).ToArray();
        if (Hindernis(platte, rahmen, roh, g, sorten, bedarf) is { } grund)
        {
            return new Verschnittergebnis(grund, [], 0, 0, false, auftrag.Teile.Sum(t => t.Menge), 0, new(0m, 0m, 0m, 0m, 0m), null);
        }

        var einzeln = sorten.Select((s, i) => Einzeln(rahmen, s, bedarf[i], Suchschritte / (sorten.Count == 1 ? 1 : 2 * sorten.Count), ct)).ToList();
        var schranke = Mindestplatten(rahmen, sorten, bedarf, einzeln);
        if (schranke > PlattenHoechstens && platte.Anzahl is null)
        {
            return new Verschnittergebnis($"Das wären mindestens {schranke:N0} Platten; der Rechner plant höchstens {PlattenHoechstens:N0}. Die Menge aufteilen.".Replace(',', '.'),
                [], 0, schranke, false, bedarf.Sum(), 0, new(0m, 0m, 0m, 0m, 0m), null);
        }

        var hoechstens = platte.Anzahl ?? PlattenHoechstens;
        var plaene = sorten.Count == 1 ? EinMass(rahmen, sorten[0], bedarf[0], einzeln[0], hoechstens, ct) : Gemischt(rahmen, sorten, bedarf, hoechstens, ct);
        // Lagerplatten kommen erst jetzt: Die Teile und die Zahl der Platten stehen fest und ändern sich nicht mehr.
        var lager = (auftrag.Lagerplatten ?? [])
            .Select(t => (Teil: t, Sorte: Sorte(Zehntel(t.LaengeMm), Zehntel(t.BreiteMm), t.Drehen, rahmen, roh)))
            .Where(x => TeilHindernis(rahmen, roh, g, x.Sorte, 1) is null)
            .OrderByDescending(x => x.Sorte.Flaeche).ThenByDescending(x => Math.Max(x.Sorte.A, x.Sorte.B)).ThenBy(x => x.Teil.Kennung, StringComparer.Ordinal).ToList();
        List<List<Verschnittteil>> herkunft = [.. gruppen.Select(x => x.ToList()), .. lager.Select(x => new List<Verschnittteil> { x.Teil })];
        var ohneLager = plaene;
        if (lager.Count > 0)
        {
            plaene = new Lagerfuellung(rahmen, sorten, lager.ConvertAll(x => x.Sorte), ct).Fuellen(plaene, [.. lager.Select(x => x.Teil.Menge)]);
        }
        var ergebnis = Ergebnis(plaene, herkunft, sorten, bedarf, einzeln, schranke, rahmen, roh);
        // Zuletzt wird die fertige Schnittfolge geprüft. Scheitert sie am Auffüllen, bleibt der Platz frei; sonst gibt es keinen Plan, auch keinen halben.
        if (Verstoss(ergebnis) is not null && lager.Count > 0)
        {
            ergebnis = Ergebnis(ohneLager, herkunft, sorten, bedarf, einzeln, schranke, rahmen, roh);
        }
        return Verstoss(ergebnis) is { } verstoss
            ? new Verschnittergebnis($"{NichtSaegbar} {verstoss}", [], 0, 0, false, bedarf.Sum(), 0, new(0m, 0m, 0m, 0m, 0m), null)
            : ergebnis;

        string? Verstoss(Verschnittergebnis e) => e.Plaene.Select(p => Saegeprobe.Verstoss(p, rahmen, roh)).FirstOrDefault(v => v is not null);
    }

    /// <summary>
    /// Eine Sorte ohne die Lagen, die diese Säge nicht kann: Wird der Rand erst je Streifen besäumt, reicht ein Teil in voller Plattenbreite nur so weit wie der längste Schnitt.
    /// </summary>
    private static Teilsorte Sorte(int a, int b, bool drehen, Suchrahmen r, Rohplatte roh)
    {
        var s = new Teilsorte(a, b, drehen);
        return roh.JeStreifen is not { } achse ? s : s with { Lagen = [.. s.Lagen.Where(l => (achse == Achse.X ? l.X : l.Y) <= r.Schnittlaenge)] };
    }

    /// <summary>Größte Stückzahl einer Sorte auf einer Platte, mit Plan.</summary>
    /// <param name="OhneSpanner">Stückzahl ohne Klemmrand, nur wenn der Klemmrand für dieses Maß eine Rolle spielt.</param>
    /// <param name="Durchlaeufe">Vollständige Durchläufe der Suche, siehe <see cref="Einmasssuche.Durchlaeufe"/>.</param>
    private sealed record Einzelplan(int Stueck, Knoten Plan, bool Bewiesen, int? OhneSpanner, int Durchlaeufe);

    private static Einzelplan Einzeln(Suchrahmen rahmen, Teilsorte s, int bedarf, long schritte, CancellationToken ct)
    {
        if (ZuViele(rahmen, s))
        {
            // Wie viele höchstens auf die Platte gehen, lohnt die Suche nicht; gebraucht werden wenige.
            var (wenige, davon) = new Mischsuche(rahmen, [s], [s.Flaeche], ct).Suchen([bedarf])!.Value;
            return new(davon[0], wenige, false, null, 0);
        }
        // Ist jedes Teil in beiden Richtungen so breit wie der Klemmrand, liegt immer genug im Spanner.
        rahmen = Math.Min(s.A, s.B) >= rahmen.Klemmrand ? rahmen with { Klemmrand = 0 } : rahmen;
        // Die Rechnung ohne Klemmrand legt fest, wie weit gesucht wird. Mit Klemmrand sind es dieselben Durchläufe und höchstens doppelt so viele Schritte, weil jedes Rechteck
        // nur mit und ohne offene Forderung vorkommt. So greift die Schrittgrenze bei jedem Klemmrand an derselben Stelle, und mehr Klemmrand bringt nie mehr Teile.
        var ohne = rahmen.Frei ? null : Einzeln(rahmen with { Klemmrand = 0 }, s, bedarf, schritte, ct);
        var suche = ohne is null ? new Einmasssuche(rahmen, s, schritte, ct) : new Einmasssuche(rahmen, s, 2 * schritte, ct, ohne.Durchlaeufe);
        var (stueck, plan) = suche.Suchen();
        if (plan is null)
        {
            var (ersatz, verbraucht) = new Mischsuche(rahmen, [s], [s.Flaeche], ct).Suchen([(int)rahmen.Flaechenschranke(rahmen.Laenge, rahmen.Breite, s)])!.Value;
            (stueck, plan) = (verbraucht[0], ersatz);
        }
        // Ein knapper Anschlag kann eine Lage verhindern, die nur mit einem anderen Rest messbar wäre: dann nicht als bewiesen ausgeben.
        var bewiesen = !suche.Abgebrochen && rahmen.Anschlag >= Math.Max(rahmen.Laenge, rahmen.Breite);
        int? ohneSpanner = null;
        if (ohne is not null)
        {
            // Mit Spanner ist die Zahl bewiesen, wenn auch ohne ihn nicht mehr geht.
            (ohneSpanner, bewiesen) = (Math.Max(ohne.Stueck, stueck), ohne.Bewiesen && ohne.Stueck == stueck);
        }
        return new(stueck, plan, bewiesen || stueck == rahmen.Flaechenschranke(rahmen.Laenge, rahmen.Breite, s), ohneSpanner, suche.Durchlaeufe);
    }

    private static bool ZuViele(Suchrahmen r, Teilsorte t) => r.Flaechenschranke(r.Laenge, r.Breite, t) > TeileJePlatteHoechstens;

    private static List<(Knoten Plan, int Anzahl)> EinMass(Suchrahmen rahmen, Teilsorte s, int bedarf, Einzelplan voll, int hoechstens, CancellationToken ct)
    {
        var plaene = new List<(Knoten, int)>();
        var ganze = Math.Min(bedarf / voll.Stueck, hoechstens);
        if (ganze > 0)
        {
            plaene.Add((voll.Plan, ganze));
        }
        var rest = bedarf - (ganze * voll.Stueck);
        if (rest > 0 && ganze < hoechstens)
        {
            // Die letzte Platte so, dass möglichst viel zusammenhängt. Passt dabei nicht alles, tut es der volle Plan ohne die überzähligen Teile.
            var gesucht = new Mischsuche(rahmen, [s], [s.Flaeche], ct).Suchen([rest]);
            plaene.Add((gesucht is { } g && g.Verbraucht[0] == rest ? g.Plan : Kuerzen(voll.Plan, voll.Stueck - rest)!, 1));
        }
        return plaene;
    }

    private static List<(Knoten Plan, int Anzahl)> Gemischt(Suchrahmen rahmen, List<Teilsorte> sorten, int[] bedarf, int hoechstens, CancellationToken ct)
    {
        // Zweimal: einmal zählt nur die Fläche, einmal gehen lange Teile vor, die später schwer unterzubringen sind.
        var laengste = sorten.Max(s => Math.Max(s.A, s.B));
        List<long>[] gewichtungen = [sorten.ConvertAll(s => s.Flaeche), sorten.ConvertAll(s => s.Flaeche * (1000 + (1000L * Math.Max(s.A, s.B) / laengste)) / 1000)];
        List<(Knoten, int)>? bester = null;
        (long Fehlt, int Platten, long Letzte) besteWertung = default;
        foreach (var gewichte in gewichtungen)
        {
            var suche = new Mischsuche(rahmen, sorten, gewichte, ct);
            var offen = (int[])bedarf.Clone();
            var plaene = new List<(Knoten, int)>();
            var platten = 0;
            long letzte = 0;
            while (platten < hoechstens && offen.Any(o => o > 0) && suche.Suchen(offen) is { } p)
            {
                var mal = Math.Min(hoechstens - platten, Enumerable.Range(0, offen.Length).Where(i => p.Verbraucht[i] > 0).Min(i => offen[i] / p.Verbraucht[i]));
                plaene.Add((p.Plan, mal));
                platten += mal;
                letzte = 0;
                for (var i = 0; i < offen.Length; i++)
                {
                    offen[i] -= mal * p.Verbraucht[i];
                    letzte += p.Verbraucht[i] * sorten[i].Flaeche;
                }
            }
            var wertung = (Enumerable.Range(0, offen.Length).Sum(i => offen[i] * sorten[i].Flaeche), platten, letzte);
            if (bester is null || wertung.CompareTo(besteWertung) < 0)
            {
                (bester, besteWertung) = (plaene, wertung);
            }
        }
        return bester!;
    }

    /// <summary>Untere Schranke: aus der Fläche und, wo die größte Stückzahl bewiesen ist, aus jeder Sorte für sich.</summary>
    private static int Mindestplatten(Suchrahmen rahmen, List<Teilsorte> sorten, int[] bedarf, List<Einzelplan> einzeln)
    {
        long flaeche = 0;
        long schranke = 1;
        for (var i = 0; i < sorten.Count; i++)
        {
            flaeche += bedarf[i] * (long)(sorten[i].A + rahmen.Fuge) * (sorten[i].B + rahmen.Fuge);
            if (einzeln[i].Bewiesen)
            {
                schranke = Math.Max(schranke, Aufgerundet(bedarf[i], einzeln[i].Stueck));
            }
        }
        return (int)Math.Min(int.MaxValue, Math.Max(schranke, Aufgerundet(flaeche, (long)(rahmen.Laenge + rahmen.Fuge) * (rahmen.Breite + rahmen.Fuge))));
    }

    private static long Aufgerundet(long a, long b) => ((a - 1) / b) + 1;

    private static Verschnittergebnis Ergebnis(List<(Knoten Plan, int Anzahl)> plaene, List<List<Verschnittteil>> herkunft, List<Teilsorte> sorten, int[] bedarf,
        List<Einzelplan> einzeln, int schranke, Suchrahmen rahmen, Rohplatte roh)
    {
        // Teile gleicher Größe bekommen ihre Herkunft in der Reihenfolge der Eingabe; Platten mit gleicher Aufteilung und Herkunft sind ein Plan.
        var kennungen = herkunft.ConvertAll(h => new Herkunftsfolge(h));
        var fertig = new List<Plattenplan>();
        foreach (var (plan, anzahl) in plaene)
        {
            var geordnet = roh.JeStreifen is { } achse
                ? Querteilung.Zusammenfassen(Ordnen(Querteilung.Auflisten(plan, rahmen, achse), rahmen), rahmen, achse)
                : Ordnen(plan, rahmen);
            var jeSorte = new int[herkunft.Count];
            Zaehlen(geordnet, jeSorte);
            for (var offen = anzahl; offen > 0;)
            {
                // So viele Platten hintereinander sind auch in der Herkunft gleich: Alle Teile einer Sorte stammen noch aus derselben Zeile.
                var gleich = offen;
                for (var i = 0; i < jeSorte.Length; i++)
                {
                    if (jeSorte[i] > 0)
                    {
                        gleich = Math.Min(gleich, kennungen[i].Gleiche / jeSorte[i]);
                    }
                }
                gleich = Math.Max(1, gleich);
                fertig.Add(Plattenlayout.Zeichnen(geordnet, rahmen, roh, sorten.Count, Name(fertig.Count), gleich, s => kennungen[s].Naechste()));
                for (var i = 0; i < jeSorte.Length; i++)
                {
                    kennungen[i].Weiter((gleich - 1) * jeSorte[i]);
                }
                offen -= gleich;
            }
        }
        var platten = fertig.Sum(p => p.Anzahl);
        var fehlt = bedarf.Sum() - fertig.Sum(p => p.Anzahl * p.Teile.Count(t => !t.Lager));
        Stueckzahl? jePlatte = sorten.Count > 1 || ZuViele(rahmen, sorten[0]) ? null : new(einzeln[0].Stueck, Raster(rahmen, sorten[0].A, sorten[0].B),
            sorten[0].Drehbar ? Raster(rahmen, sorten[0].B, sorten[0].A) : 0, einzeln[0].Bewiesen, einzeln[0].OhneSpanner);
        decimal Summe(Func<Flaechenbilanz, decimal> feld) => fertig.Sum(p => p.Anzahl * feld(p.Flaechen));
        return new Verschnittergebnis(null, fertig, platten, schranke, fehlt == 0 && platten <= schranke, fehlt, fertig.Sum(p => p.Anzahl * p.Schnitte.Count),
            new(Summe(f => f.Einsatz), Summe(f => f.Teile), Summe(f => f.Reste), Summe(f => f.Abfall), Summe(f => f.Fugen), Summe(f => f.Lager), Summe(f => f.Rand)), jePlatte);
    }

    /// <summary>Gibt die Kennungen gleich großer Teile in der Reihenfolge der Eingabe aus.</summary>
    private sealed class Herkunftsfolge(List<Verschnittteil> zeilen)
    {
        private int zeile;
        private int verbraucht;

        /// <summary>So viele Teile stammen als Nächstes noch aus derselben Zeile.</summary>
        public int Gleiche => zeilen[zeile].Menge - verbraucht;

        public string Naechste()
        {
            var kennung = zeilen[zeile].Kennung;
            Weiter(1);
            return kennung;
        }

        public void Weiter(int teile)
        {
            verbraucht += teile;
            while (zeile < zeilen.Count - 1 && verbraucht >= zeilen[zeile].Menge)
            {
                verbraucht -= zeilen[zeile++].Menge;
            }
        }
    }

    private static string Name(int i) => i < 26 ? ((char)('A' + i)).ToString() : $"{(char)('A' + (i / 26) - 1)}{(char)('A' + (i % 26))}";

    /// <summary>Gerade Reihen. Teile schmaler als der Klemmrand lassen am Ende so viel stehen, wie der Spanner braucht.</summary>
    private static int Raster(Suchrahmen r, int a, int b)
    {
        int Reihe(int strecke, int mass) => mass >= r.Klemmrand || mass == strecke ? r.Anzahl(strecke, mass) : Math.Max(0, (strecke - r.Klemmrand) / (mass + r.Fuge));
        return Reihe(r.Laenge, a) * Reihe(r.Breite, b);
    }

    internal static void Zaehlen(Knoten k, int[] jeSorte)
    {
        if (k is Teilknoten t)
        {
            jeSorte[t.Sorte]++;
        }
        else
        {
            foreach (var (_, inhalt) in ((Kette)k).Streifen)
            {
                Zaehlen(inhalt, jeSorte);
            }
        }
    }

    /// <summary>
    /// Gleiche Streifen hintereinander, breite zuerst: Der Anschlag wird seltener verstellt, und der Rest hängt am Ende zusammen. Ein Streifen, der breiter ist als
    /// das größte Anschlagmaß, kommt zuletzt, denn dort wird das Reststück gemessen.
    /// </summary>
    private static Knoten Ordnen(Knoten k, Suchrahmen rahmen) => k is not Kette kette ? k : new Kette(kette.Achse,
        [.. kette.Streifen.Select(s => (s.Mass, Inhalt: Ordnen(s.Inhalt, rahmen)))
            .Select(s => (s.Mass, s.Inhalt, Bild: Bild(s.Inhalt)))
            .OrderBy(s => s.Mass > rahmen.Anschlag).ThenByDescending(s => s.Mass).ThenByDescending(s => s.Bild.Length).ThenBy(s => s.Bild, StringComparer.Ordinal)
            .Select(s => (s.Mass, s.Inhalt))]);

    private static string Bild(Knoten k) => k is Teilknoten t
        ? $"{t.Sorte}{(t.Gedreht ? "g" : "")}"
        : $"({string.Join(',', ((Kette)k).Streifen.Select(s => $"{s.Mass}:{Bild(s.Inhalt)}"))})";

    /// <summary>Nimmt <paramref name="weg"/> Teile aus dem Plan, zuerst ganze Streifen vom Ende; null, wenn nichts übrig bleibt.</summary>
    private static Knoten? Kuerzen(Knoten k, int weg)
    {
        if (weg == 0)
        {
            return k;
        }
        if (k is not Kette kette)
        {
            return null;
        }
        var streifen = kette.Streifen.ToList();
        while (weg > 0 && streifen.Count > 0)
        {
            var (mass, inhalt) = streifen[^1];
            var stueck = Stueck(inhalt);
            streifen.RemoveAt(streifen.Count - 1);
            if (stueck > weg)
            {
                streifen.Add((mass, Kuerzen(inhalt, weg)!));
                weg = 0;
            }
            else
            {
                weg -= stueck;
            }
        }
        return streifen.Count == 0 ? null : new Kette(kette.Achse, streifen);
    }

    private static int Stueck(Knoten k) => k is Kette kette ? kette.Streifen.Sum(s => Stueck(s.Inhalt)) : 1;

    /// <summary>Warum aus dieser Platte nichts oder nicht alles geht; ein nicht sägbarer Plan erscheint nie als gültig.</summary>
    private static string? Hindernis(Verschnittplatte platte, Suchrahmen r, Rohplatte roh, Verschnittgrenzen g, List<Teilsorte> sorten, int[] bedarf)
    {
        var kurz = Math.Min(platte.LaengeMm, platte.BreiteMm);
        if (r.Laenge <= 0 || r.Breite <= 0)
        {
            return "Der Besäumrand ist breiter als die Platte.";
        }
        if (g.SchnittlaengeMm is { } s && kurz > s)
        {
            return $"Die Platte ist {Zahl(kurz)} mm breit, die Säge schneidet höchstens {Zahl(s)} mm.";
        }
        if (roh.JeStreifen is not null && r.Stufen < 2)
        {
            return "Die lange Seite ist zu lang für einen Schnitt. Sie lässt sich nur je Streifen besäumen, dafür braucht die Säge zwei Schnittstufen.";
        }
        if (roh.Rand > 0 && Math.Min(roh.Laenge, roh.Breite) - (2 * roh.Rand) < r.Klemmrand)
        {
            return $"Beim Besäumen bleiben weniger als {Zahl(Plattenlayout.Mm(r.Klemmrand))} mm im Spanner.";
        }
        return sorten.Select((t, i) => TeilHindernis(r, roh, g, t, bedarf[i])).FirstOrDefault(x => x is not null);
    }

    /// <summary>Warum dieses Maß nicht aus der Platte geht; null, wenn mindestens ein Stück sägbar ist.</summary>
    private static string? TeilHindernis(Suchrahmen r, Rohplatte roh, Verschnittgrenzen g, Teilsorte t, int bedarf)
    {
        var name = $"{Zahl(Plattenlayout.Mm(t.A))} × {Zahl(Plattenlayout.Mm(t.B))}";
        if (g.TeilMinMm is { } min && Math.Min(t.A, t.B) < Zehntel(min))
        {
            return $"Zuschnitt {name} ist schmaler als das kleinste Teil der Säge ({Zahl(min)} mm).";
        }
        if (!new Teilsorte(t.A, t.B, t.Drehbar).Lagen.Any(l => l.X <= r.Laenge && l.Y <= r.Breite))
        {
            return $"Zuschnitt {name} ist größer als die {(roh.Rand > 0 ? "besäumte " : "")}Platte{(t.Drehbar || t.A > r.Breite || t.B > r.Laenge ? "" : "; gedreht würde er passen")}.";
        }
        if (bedarf > TeileJePlatteHoechstens && ZuViele(r, t))
        {
            return $"Zuschnitt {name} ist für diese Platte zu klein: Mehr als {Zahl(TeileJePlatteHoechstens)} Teile je Platte plant der Rechner nicht.";
        }
        if (!t.Lagen.Any(l => l.X <= r.Laenge && l.Y <= r.Breite && Saegbar(r, l.X, l.Y)))
        {
            if (!r.Frei && t.Lagen.Any(l => l.X <= r.Laenge && l.Y <= r.Breite && Saegbar(r with { Klemmrand = 0 }, l.X, l.Y)))
            {
                return $"Zuschnitt {name} lässt sich aus dieser Platte nicht sägen: Im Spanner müssen mindestens {Zahl(Plattenlayout.Mm(r.Klemmrand))} mm bleiben.";
            }
            return $"Zuschnitt {name} lässt sich mit den Grenzen der Säge nicht aus dieser Platte schneiden.";
        }
        return null;
    }

    /// <summary>Ein einzelnes Teil in der Ecke: erst quer, dann längs oder umgekehrt.</summary>
    private static bool Saegbar(Suchrahmen r, int x, int y)
    {
        bool Trennen(int strecke, int mass, int quer) => mass == strecke || (quer <= r.Schnittlaenge && r.Messbar(strecke, mass) && r.Haelt(mass, strecke - mass - r.Fuge));
        var schnitte = (x == r.Laenge ? 0 : 1) + (y == r.Breite ? 0 : 1);
        return schnitte <= r.Stufen
            && ((Trennen(r.Laenge, x, r.Breite) && Trennen(r.Breite, y, x)) || (Trennen(r.Breite, y, r.Laenge) && Trennen(r.Laenge, x, y)));
    }

    private static int Zehntel(decimal mm) => (int)(mm * 10m);

    private static int Grenze(decimal? mm) => mm is { } m ? Zehntel(m) : int.MaxValue;

    internal static string Zahl(decimal mm) => mm.ToString("#,##0.#", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));
}
