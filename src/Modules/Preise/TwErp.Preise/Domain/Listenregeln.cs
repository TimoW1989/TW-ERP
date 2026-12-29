using TwErp.Kernel.Mengen;

namespace TwErp.Preise.Domain;

/// <summary>Gespeicherter Status einer Listenversion. Gültig, abgelaufen und abgelöst sind keine Status, sie folgen aus dem Datum (<see cref="Listenstand"/>).</summary>
public enum Listenstatus
{
    Entwurf,
    Freigegeben,
    Zurueckgezogen,
}

/// <summary>Stand einer Version an einem Tag.</summary>
public enum Listenstand
{
    Entwurf,

    /// <summary>Freigegeben, gilt noch nicht.</summary>
    Kuenftig,
    Gueltig,
    Abgelaufen,

    /// <summary>Eine neuere freigegebene Version derselben Liste hat begonnen.</summary>
    Abgeloest,
    Zurueckgezogen,

    /// <summary>Nur bei Vereinbarungen: Eine zweite Person muss entscheiden, bis dahin gilt sie nicht.</summary>
    WartetAufFreigabe,

    /// <summary>Nur bei Vereinbarungen: mit einem Grund zurück, gilt nicht.</summary>
    Zurueckgegeben,
}

/// <summary>Kopf einer Liste, wie er gesichert werden soll.</summary>
public sealed record Listenkopf(string? Bezeichnung, string Waehrung, DateOnly? GueltigAb, DateOnly? GueltigBis, string? Bemerkung);

/// <summary>Prüfregeln für Kopf, Zeilen und Staffeln. Fehler je Feld: <c>gueltigBis</c>, <c>zeilen[2].staffel</c>.</summary>
public static class Listenregeln
{
    public const string Nummernkreis = "preise.liste";
    public const string Nummernformat = "{N:6}";
    public const int NummerVon = 500_000;
    public const int NummerBis = 999_999;

    public const int NummerMaxLaenge = 20;
    public const int BezeichnungMaxLaenge = 80;
    public const int BemerkungMaxLaenge = 1000;
    public const int ZeilenbemerkungMaxLaenge = 200;
    public const int GrundMaxLaenge = 200;
    public const int SchluesselMaxLaenge = 40;
    public const int StufenMax = 10;
    public const int ZeilenMax = 1000;
    public const decimal PreisMax = 1_000_000_000m;
    public const decimal MengeMax = 1_000_000_000m;
    public const decimal PreismengeMax = 1_000_000m;
    public const decimal DickeMax = 100_000m;

    /// <summary>Einheiten, je die ein Preis gelten kann.</summary>
    public static IReadOnlyList<string> Basen { get; } = ["KG", "M2", "M", "STK"];

    public static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Schreibweisen vergleichen wie der Materialstamm: ohne Leerzeichen, Bindestriche und Groß-/Kleinschreibung. Leer ist nur gleich leer.</summary>
    public static bool Gleich(string? a, string? b) => Schluessel(a) == Schluessel(b);

    internal static string Schluessel(string? text) => new([.. (text ?? "").Where(c => !char.IsWhiteSpace(c) && c != '-').Select(char.ToLowerInvariant)]);

    /// <param name="abgeloest">Es gibt eine höhere freigegebene Version, deren Gültigkeit begonnen hat.</param>
    public static Listenstand Stand(Listenstatus status, DateOnly ab, DateOnly? bis, bool abgeloest, DateOnly heute) => status switch
    {
        Listenstatus.Entwurf => Listenstand.Entwurf,
        Listenstatus.Zurueckgezogen => Listenstand.Zurueckgezogen,
        _ when abgeloest => Listenstand.Abgeloest,
        _ when ab > heute => Listenstand.Kuenftig,
        _ when bis < heute => Listenstand.Abgelaufen,
        _ => Listenstand.Gueltig,
    };

    /// <summary>Preise ohne überflüssige Nullen, Stufen aufsteigend.</summary>
    public static IReadOnlyList<Staffelstufe> Geordnet(IEnumerable<Staffelstufe> staffel) =>
        [.. staffel.Select(s => new Staffelstufe(Kurz(s.AbMenge), Kurz(s.Preis))).OrderBy(s => s.AbMenge)];

    /// <summary>6,80 und 6,8 sind derselbe Preis und sollen gleich gespeichert sein.</summary>
    public static decimal Kurz(decimal wert) => wert / 1.0000000000000000000000000000m;

    /// <param name="zeilennummern">Nummer je Zeile, wie sie der Benutzer sieht (Zeile der eingelesenen Datei); null = Position in der Liste.</param>
    public static Dictionary<string, string> Pruefe(Listenkopf kopf, IReadOnlyList<Blattzeile> zeilen, IReadOnlyList<int>? zeilennummern = null)
    {
        ArgumentNullException.ThrowIfNull(kopf);
        ArgumentNullException.ThrowIfNull(zeilen);
        var fehler = new Dictionary<string, string>();
        if (kopf.Bezeichnung is null)
        {
            fehler["bezeichnung"] = "Die Bezeichnung fehlt.";
        }
        else if (kopf.Bezeichnung.Length > BezeichnungMaxLaenge)
        {
            fehler["bezeichnung"] = $"Höchstens {BezeichnungMaxLaenge} Zeichen.";
        }
        if (kopf.Waehrung.Length != 3 || !kopf.Waehrung.All(char.IsAsciiLetterUpper))
        {
            fehler["waehrung"] = "Die Währung als Kürzel mit drei Buchstaben angeben, z. B. EUR.";
        }
        if (kopf.GueltigAb is null)
        {
            fehler["gueltigAb"] = "„Gültig ab“ fehlt.";
        }
        else if (kopf.GueltigBis < kopf.GueltigAb)
        {
            fehler["gueltigBis"] = "„Gültig bis“ liegt vor „Gültig ab“.";
        }
        if (kopf.Bemerkung?.Length > BemerkungMaxLaenge)
        {
            fehler["bemerkung"] = $"Höchstens {BemerkungMaxLaenge} Zeichen.";
        }
        if (zeilen.Count > ZeilenMax)
        {
            fehler["zeilen"] = $"Höchstens {ZeilenMax} Zeilen je Liste.";
            return fehler;
        }
        for (var i = 0; i < zeilen.Count; i++)
        {
            Pruefe(zeilen[i], $"zeilen[{i}]", fehler);
        }
        Eindeutig(zeilen, i => zeilennummern?[i] ?? i + 1, fehler);
        return fehler;
    }

    private static void Pruefe(Blattzeile z, string pfad, Dictionary<string, string> fehler)
    {
        if (z.Artikel is null == z.Gruppe is null)
        {
            fehler[$"{pfad}.artikel"] = "Entweder einen Artikel oder Werkstoff und Form angeben.";
        }
        if (z.Artikel?.Length > SchluesselMaxLaenge)
        {
            fehler[$"{pfad}.artikel"] = $"Höchstens {SchluesselMaxLaenge} Zeichen.";
        }
        if (z.Index is not null && z.Artikel is null)
        {
            fehler[$"{pfad}.index"] = "Einen Index gibt es nur mit Artikel.";
        }
        if (z.Index?.Length > SchluesselMaxLaenge)
        {
            fehler[$"{pfad}.index"] = $"Höchstens {SchluesselMaxLaenge} Zeichen.";
        }
        if (z.Gruppe is { } g)
        {
            if (g.Werkstoff.Length == 0)
            {
                fehler[$"{pfad}.werkstoff"] = "Der Werkstoff fehlt.";
            }
            if (g.Form.Length == 0)
            {
                fehler[$"{pfad}.form"] = "Die Form fehlt.";
            }
            foreach (var (feld, wert) in new[] { ("werkstoff", g.Werkstoff), ("sorte", g.Sorte), ("form", g.Form), ("farbe", g.Farbe), ("oberflaeche", g.Oberflaeche) })
            {
                if (wert?.Length > SchluesselMaxLaenge)
                {
                    fehler[$"{pfad}.{feld}"] = $"Höchstens {SchluesselMaxLaenge} Zeichen.";
                }
            }
            if ((g.DickeVon ?? g.DickeBis) is not null && g.Form is not ("Platte" or "Blech"))
            {
                // Andere Formen haben keine Nenndicke: Die Zeile träfe nie einen Artikel.
                fehler[$"{pfad}.dickeVon"] = "Eine Dicke gibt es nur bei Platte und Blech.";
            }
            else if (g.DickeVon is <= 0 or > DickeMax || g.DickeBis is <= 0 or > DickeMax)
            {
                fehler[$"{pfad}.dickeVon"] = "Die Dicke in mm muss größer als 0 sein.";
            }
            else if (g.DickeBis < g.DickeVon)
            {
                fehler[$"{pfad}.dickeBis"] = "„Dicke bis“ ist kleiner als „Dicke von“.";
            }
        }
        if (!Basen.Contains(z.Basis))
        {
            fehler[$"{pfad}.basis"] = "Der Preis gilt je kg, m², m oder Stück.";
        }
        if (z.Preismenge is <= 0 or > PreismengeMax)
        {
            fehler[$"{pfad}.preismenge"] = "Die Preismenge muss größer als 0 und höchstens 1.000.000 sein.";
        }
        if (z.Mindestpreis is { } mindest && (mindest is <= 0 or > PreisMax || decimal.Round(mindest, 2) != mindest))
        {
            fehler[$"{pfad}.mindestpreis"] = "Der Mindestpreis je Position muss größer als 0 sein und höchstens zwei Nachkommastellen haben.";
        }
        if (PruefeStaffel(z.Staffel) is { } staffel)
        {
            fehler[$"{pfad}.staffel"] = staffel;
        }
    }

    /// <summary>Meldung zur ersten falschen Stufe oder null; die Stufen stehen aufsteigend.</summary>
    /// <param name="abNull">Listen decken jede Menge ab; eine Vereinbarung darf erst ab einer Menge gelten.</param>
    public static string? PruefeStaffel(IReadOnlyList<Staffelstufe> staffel, bool abNull = true)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        if (staffel.Count == 0)
        {
            return "Der Preis fehlt.";
        }
        if (staffel.Count > StufenMax)
        {
            return $"Höchstens {StufenMax} Staffelstufen.";
        }
        if (abNull ? staffel[0].AbMenge != 0m : staffel[0].AbMenge < 0m)
        {
            return abNull ? "Die erste Stufe beginnt bei 0." : "Eine Staffelmenge darf nicht kleiner als 0 sein.";
        }
        for (var i = 0; i < staffel.Count; i++)
        {
            if (staffel[i].Preis is <= 0 or > PreisMax)
            {
                return "Ein Preis muss größer als 0 und höchstens 1.000.000.000 sein.";
            }
            if (decimal.Round(staffel[i].Preis, 6) != staffel[i].Preis || decimal.Round(staffel[i].AbMenge, 6) != staffel[i].AbMenge)
            {
                return "Preise und Staffelmengen haben höchstens sechs Nachkommastellen.";
            }
            if (staffel[i].AbMenge > MengeMax || (i > 0 && staffel[i].AbMenge <= staffel[i - 1].AbMenge))
            {
                return $"Jede Staffelmenge darf nur einmal vorkommen und höchstens 1.000.000.000 sein ({Preistext.Zahl(staffel[i].AbMenge)}).";
            }
        }
        return null;
    }

    /// <summary>
    /// Zu jedem Artikel darf höchstens eine Zeile gleich gut passen: Artikel und Index nur einmal; bei gleicher Preisgruppe liegen zwei Dickenbereiche
    /// getrennt oder einer ganz im anderen (dann gewinnt der engere).
    /// </summary>
    private static void Eindeutig(IReadOnlyList<Blattzeile> zeilen, Func<int, int> nummerZu, Dictionary<string, string> fehler)
    {
        var artikel = new Dictionary<(string, string?), int>();
        for (var i = 0; i < zeilen.Count; i++)
        {
            if (zeilen[i].Artikel is { } nummer && !artikel.TryAdd((nummer, zeilen[i].Index), i))
            {
                fehler.TryAdd($"zeilen[{i}].artikel", $"Artikel {nummer}{(zeilen[i].Index is { } x ? $" Index {x}" : "")} steht schon in der Zeile {nummerZu(artikel[(nummer, zeilen[i].Index)])}.");
            }
        }
        foreach (var gruppe in zeilen.Select((z, i) => (z.Gruppe, i)).Where(x => x.Gruppe is not null)
            .GroupBy(x => (Schluessel(x.Gruppe!.Werkstoff), Schluessel(x.Gruppe.Sorte), x.Gruppe.Form, Schluessel(x.Gruppe.Farbe), x.Gruppe.Oberflaeche)))
        {
            var liste = gruppe.ToList();
            for (var j = 1; j < liste.Count; j++)
            {
                if (liste.Take(j).FirstOrDefault(v => Unklar(v.Gruppe!, liste[j].Gruppe!)) is { Gruppe: not null } vorher)
                {
                    fehler.TryAdd($"zeilen[{liste[j].i}].dickeVon", $"Der Dickenbereich überschneidet sich mit der Zeile {nummerZu(vorher.i)}. Beide Grenzen zählen mit.");
                }
            }
        }
    }

    private static bool Unklar(Preisgruppe a, Preisgruppe b)
    {
        var (av, ab) = (a.DickeVon ?? 0m, a.DickeBis ?? decimal.MaxValue);
        var (bv, bb) = (b.DickeVon ?? 0m, b.DickeBis ?? decimal.MaxValue);
        if (ab < bv || bb < av)
        {
            return false;
        }
        var bInA = av <= bv && bb <= ab;
        var aInB = bv <= av && ab <= bb;
        return bInA == aInB;
    }
}
