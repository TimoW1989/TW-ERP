namespace TwErp.Auftrag.Domain;

/// <summary>
/// Frühester Versandtag ab Werk aus Starttag und Lieferzeit in Arbeitstagen (Konzept Auftrag, 6). Ein Vorschlag, keine Kapazitätsprüfung; zugesagt wird von Hand.
/// </summary>
public static class Terminregel
{
    /// <summary>Tag der Bestätigung, bei beigestelltem Material dessen Eingang.</summary>
    /// <returns>null, solange das beigestellte Material fehlt.</returns>
    public static DateOnly? Starttag(DateOnly bestaetigung, bool beistellung, DateOnly? materialeingang) =>
        !beistellung ? bestaetigung : materialeingang is { } da ? (da > bestaetigung ? da : bestaetigung) : null;

    /// <summary>Der Tag <paramref name="tage"/> Arbeitstage nach <paramref name="ab"/>, wenn es keinen Betriebskalender gibt: Montag bis Freitag.</summary>
    public static DateOnly MontagBisFreitag(DateOnly ab, int tage)
    {
        static bool Frei(DateOnly t) => t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        while (tage == 0 && Frei(ab))
        {
            ab = ab.AddDays(1);
        }
        for (var rest = tage; rest > 0;)
        {
            ab = ab.AddDays(1);
            rest -= Frei(ab) ? 0 : 1;
        }
        return ab;
    }

    /// <summary>Arbeitstage von Montag bis Freitag, beide Tage eingeschlossen, wenn es keinen Betriebskalender gibt; 0, wenn bis vor von.</summary>
    public static int ArbeitstageMontagBisFreitag(DateOnly von, DateOnly bis)
    {
        if (bis < von)
        {
            return 0;
        }
        var tage = bis.DayNumber - von.DayNumber + 1;
        return tage / 7 * 5 + Enumerable.Range(0, tage % 7).Count(i => von.AddDays(i).DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));
    }

    /// <summary>Prüft eine Zusage der Arbeitsvorbereitung; null = zulässig.</summary>
    /// <param name="fruehester">null = lässt sich nicht rechnen (Lieferzeit oder Material fehlt).</param>
    public static string? Fehler(DateOnly termin, DateOnly heute, DateOnly? fruehester, bool arbeitstag, string? grund) =>
        termin < heute ? "Der Termin liegt in der Vergangenheit."
        : termin > heute.AddDays(Auftragsregeln.TerminMaxTage) ? "Der Termin liegt mehr als drei Jahre voraus."
        : !arbeitstag ? $"Der {Auftragsregeln.Tag(termin)} ist kein Arbeitstag."
        : fruehester is { } f && termin < f && Auftragsregeln.Leer(grund) is null ? $"Früher als der früheste Termin ({Auftragsregeln.Tag(f)}): bitte den Grund angeben."
        : null;

    /// <summary>Was der Vertrieb mit der Bestätigung selbst zusagt: den Wunsch des Kunden, aber nie früher als möglich.</summary>
    public static DateOnly Selbstzusage(DateOnly fruehester, DateOnly? wunsch) => wunsch is { } w && w > fruehester ? w : fruehester;
}

/// <summary>Der Status des Kopfs folgt immer aus den Positionen und wird nie für sich gesetzt.</summary>
public static class Statusregel
{
    public static Auftragsstatus Kopf(IReadOnlyCollection<Positionsstatus> positionen)
    {
        ArgumentNullException.ThrowIfNull(positionen);
        if (positionen.Count == 0)
        {
            return Auftragsstatus.Erfasst;
        }
        var laufend = positionen.Where(p => p != Positionsstatus.Storniert).ToList();
        return laufend.Count == 0 ? Auftragsstatus.Storniert
            : laufend.Contains(Positionsstatus.Offen) ? Auftragsstatus.Erfasst
            : laufend.TrueForAll(p => p == Positionsstatus.Berechnet) ? Auftragsstatus.Abgeschlossen
            : laufend.TrueForAll(p => p is Positionsstatus.Geliefert or Positionsstatus.Berechnet) ? Auftragsstatus.Geliefert
            : laufend.Exists(p => p != Positionsstatus.Bestaetigt) ? Auftragsstatus.Teilgeliefert
            : Auftragsstatus.Bestaetigt;
    }
}
