namespace TwErp.Werkzeuge.Domain;

/// <summary>Was die Werkzeugliste von einem Komplettwerkzeug verlangt. Steht es auf mehreren Plätzen, teilen sie sich die Arbeit.</summary>
/// <param name="Bedarf">Stück × Eingriff je Teil, in Minuten, Metern oder Stück; null ohne Eingriff.</param>
/// <param name="Standgroesse">Einer neuen Schneide; null, wenn sie niemand kennt.</param>
/// <param name="Plaetze">So viele Plätze nennt die Liste, mindestens 1.</param>
public sealed record Listenbedarf(string Werkzeug, decimal? Bedarf, decimal? Standgroesse, int Plaetze = 1);

/// <summary>Ein Werkzeug im Magazin.</summary>
/// <param name="Rest">Zuletzt eingetragener Reststand; null = unbekannt, 0 = verbraucht.</param>
/// <param name="Verbraucht">Gebrochen, verschlissen oder gesperrt: Es belegt den Platz, zählt aber nicht.</param>
/// <param name="Fest">Standardwerkzeug, das immer steckt.</param>
public sealed record Magazinwerkzeug(int Platz, string Werkzeug, decimal? Rest, bool Verbraucht = false, bool Fest = false)
{
    public bool Verbraucht { get; } = Verbraucht || Rest <= 0;
}

public enum Ruestlage
{
    /// <summary>Steckt schon und reicht.</summary>
    Steckt,

    /// <summary>Es stecken genug, aber von einem weiß niemand, wie viel es noch schafft: Das muss ein Mensch ansehen.</summary>
    RestUnbekannt,

    /// <summary>Kein brauchbares im Magazin.</summary>
    Fehlt,

    /// <summary>Steckt, aber der Reststand oder die Zahl genügt nicht.</summary>
    ReichtNicht,
}

/// <param name="Fehlen">So viele Werkzeuge dieser Nummer sind noch einzusetzen.</param>
/// <param name="Rest">Summe der Reststände im Magazin; null, wenn einer davon unbekannt ist oder keines steckt.</param>
/// <param name="Offen">Bedarf, den der Reststand nicht deckt.</param>
public sealed record Nettobedarf(string Werkzeug, Ruestlage Lage, int Fehlen, decimal? Bedarf, decimal? Rest, decimal? Offen);

/// <param name="Frei">Freie Plätze; null, solange kein Magazin eingerichtet ist.</param>
/// <param name="Entladen">So viele Plätze müssen vorher frei werden.</param>
/// <param name="Vorschlag">Plätze zum Entladen, der beste zuerst; höchstens <paramref name="Entladen"/>.</param>
public sealed record Ruestergebnis(IReadOnlyList<Nettobedarf> Zeilen, int Fehlen, int? Frei, int Entladen, IReadOnlyList<int> Vorschlag);

/// <summary>Netto-Rüstliste: was gegenüber dem Magazin fehlt. Rein, ohne Datenbank. Den Reststand trägt ein Mensch ein; gerechnet wird mit dem letzten bekannten Wert.</summary>
public static class Ruestrechnung
{
    /// <param name="magazinplaetze">Platzzahl der Maschine; null ohne eingerichtetes Magazin.</param>
    /// <param name="wartend">Werkzeuge der Listen, die an dieser Maschine als Nächstes dran sind, das nächste zuerst.</param>
    public static Ruestergebnis Rechnen(IReadOnlyList<Listenbedarf> liste, IReadOnlyList<Magazinwerkzeug> magazin, int? magazinplaetze, IReadOnlyList<string> wartend)
    {
        ArgumentNullException.ThrowIfNull(liste);
        ArgumentNullException.ThrowIfNull(magazin);
        ArgumentNullException.ThrowIfNull(wartend);
        List<Nettobedarf> zeilen = [.. liste.Select(l => Netto(l, [.. magazin.Where(m => !m.Verbraucht && m.Werkzeug == l.Werkzeug)]))];
        var fehlen = zeilen.Sum(z => z.Fehlen);
        if (magazinplaetze is not { } plaetze)
        {
            return new(zeilen, fehlen, null, 0, []);
        }
        var frei = Math.Max(0, plaetze - magazin.Count);
        var entladen = Math.Max(0, fehlen - frei);
        var gebraucht = liste.Select(l => l.Werkzeug).ToHashSet(StringComparer.Ordinal);
        var naechste = wartend.Distinct(StringComparer.Ordinal).Select((w, i) => (w, i)).ToDictionary(x => x.w, x => x.i, StringComparer.Ordinal);
        // Zuerst Verbrauchtes, dann was kein wartender Arbeitsgang braucht, zuletzt was erst später gebraucht wird.
        var vorschlag = magazin.Where(m => m.Verbraucht || (!m.Fest && !gebraucht.Contains(m.Werkzeug)))
            .OrderBy(m => m.Verbraucht ? 0 : naechste.ContainsKey(m.Werkzeug) ? 2 : 1).ThenByDescending(m => m.Verbraucht ? 0 : naechste.GetValueOrDefault(m.Werkzeug)).ThenBy(m => m.Platz).Take(entladen).Select(m => m.Platz);
        return new(zeilen, fehlen, frei, entladen, [.. vorschlag]);
    }

    private static Nettobedarf Netto(Listenbedarf l, List<Magazinwerkzeug> da)
    {
        var plaetze = Math.Max(1, l.Plaetze);
        var unbekannt = da.Exists(m => m.Rest is null);
        decimal? rest = da.Count == 0 || unbekannt ? null : da.Sum(m => m.Rest);
        // Ohne Angabe lässt sich nichts ausrechnen: Dann zählt, ob genug Werkzeuge stecken.
        decimal? offen = l.Bedarf is { } bedarf && !unbekannt ? Math.Max(0, bedarf - (rest ?? 0)) : null;
        var nachStand = offen is > 0 && l.Standgroesse is > 0 ? Werkzeugregeln.Anzahl(offen, l.Standgroesse) : 0;
        var fehlen = Math.Max(nachStand, plaetze - da.Count);
        var lage = da.Count == 0 ? Ruestlage.Fehlt : fehlen > 0 || offen > 0 ? Ruestlage.ReichtNicht : unbekannt && l.Bedarf is not null ? Ruestlage.RestUnbekannt : Ruestlage.Steckt;
        return new(l.Werkzeug, lage, Math.Max(0, lage == Ruestlage.ReichtNicht ? Math.Max(1, fehlen) : fehlen), l.Bedarf, rest, offen);
    }

    /// <summary>So viele Werkzeuge lassen sich aus dem Schrank zusammenbauen: Das knappste Teil entscheidet.</summary>
    /// <param name="teile">Je Teil die Menge für ein Werkzeug und was davon da ist.</param>
    public static int Montierbar(IReadOnlyList<(int Menge, int Da)> teile)
    {
        ArgumentNullException.ThrowIfNull(teile);
        return teile.Count == 0 ? 0 : teile.Min(t => t.Menge < 1 ? 0 : Math.Max(0, t.Da) / t.Menge);
    }
}
