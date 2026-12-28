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

    /// <summary>Prüft eine Zusage; null = zulässig.</summary>
    /// <param name="fruehester">null = lässt sich nicht rechnen (Lieferzeit oder Material fehlt).</param>
    /// <param name="darfZusagen">Recht der Arbeitsvorbereitung.</param>
    /// <param name="selbst">Positionsart, deren Termin der Vertrieb innerhalb der Lieferzeit selbst zusagt.</param>
    public static string? Fehler(DateOnly termin, DateOnly heute, DateOnly? fruehester, bool arbeitstag, bool darfZusagen, bool selbst, string? grund)
    {
        if (termin < heute)
        {
            return "Der Termin liegt in der Vergangenheit.";
        }
        if (termin > heute.AddDays(Auftragsregeln.TerminMaxTage))
        {
            return "Der Termin liegt mehr als drei Jahre voraus.";
        }
        if (!arbeitstag)
        {
            return $"Der {Auftragsregeln.Tag(termin)} ist kein Arbeitstag.";
        }
        if (!darfZusagen && !selbst)
        {
            return "Diesen Termin sagt die Arbeitsvorbereitung zu.";
        }
        if (fruehester is not { } f || termin >= f)
        {
            return !darfZusagen && fruehester is null ? "Ohne Lieferzeit sagt die Arbeitsvorbereitung den Termin zu." : null;
        }
        return !darfZusagen ? $"Früher als der {Auftragsregeln.Tag(f)} sagt nur die Arbeitsvorbereitung zu."
            : Auftragsregeln.Leer(grund) is null ? $"Früher als der früheste Termin ({Auftragsregeln.Tag(f)}): bitte den Grund angeben." : null;
    }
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
