namespace TwErp.Auftrag.Domain;

/// <summary>Wer die Änderung nach der Bestätigung auslöst.</summary>
public enum Aenderungsausloeser
{
    Kunde,
    Wir,
}

/// <summary>Fester Katalog der Stornogründe (Konzept Auftrag, 8).</summary>
public enum Stornogrund
{
    BedarfEntfallen,
    Termin,
    Preis,
    Fehlbestellung,
    Sonstiges,
}

/// <summary>Was ein Änderungsantrag an einem bestätigten Auftrag anders macht.</summary>
public enum Aenderungsmerkmal
{
    NeuePosition,
    Storno,
    Artikel,
    Index,
    Menge,
    Termin,
    Preis,
    Zuschlag,
    Netto,

    /// <summary>Nur am Rahmen.</summary>
    Laufzeit,
}

/// <summary>Einteilungen und Lieferungen einer Position (Konzept Auftrag, 8).</summary>
public static class Lieferregel
{
    public const int EinteilungenMax = 50;

    /// <summary>Summe der Einteilungen = Menge der Position, jede größer als 0.</summary>
    public static string? Einteilungsfehler(decimal menge, IReadOnlyCollection<decimal?> teile, string einheit)
    {
        ArgumentNullException.ThrowIfNull(teile);
        if (teile.Count > EinteilungenMax)
        {
            return $"Höchstens {EinteilungenMax} Teillieferungen.";
        }
        if (teile.Select(t => Auftragsregeln.Mengenfehler(t, einheit)).OfType<string>().FirstOrDefault() is { } fehler)
        {
            return $"Teillieferung: {fehler}";
        }
        var summe = teile.Sum() ?? 0m;
        return summe == menge ? null : $"Die Teillieferungen ergeben {Auftragsregeln.Zahl(summe)}, bestellt sind {Auftragsregeln.Zahl(menge)}.";
    }

    /// <summary>Erledigt ab Menge × (1 − Unterlieferung); ohne Lieferung nie.</summary>
    public static bool Erledigt(decimal menge, decimal geliefert, decimal unterlieferungProzent) => geliefert > 0 && geliefert >= menge * (100m - Math.Clamp(unterlieferungProzent, 0m, 100m)) / 100m;

    /// <summary>So viel darf höchstens geliefert werden.</summary>
    public static decimal Hoechstens(decimal menge, decimal ueberlieferungProzent) => menge * (100m + Math.Max(0m, ueberlieferungProzent)) / 100m;

    public static decimal Offen(decimal menge, decimal geliefert, bool erledigt) => erledigt ? 0m : Math.Max(0m, menge - geliefert);

    /// <summary>Status einer bestätigten Position aus ihren Einteilungen.</summary>
    public static Positionsstatus Position(IReadOnlyCollection<(decimal Geliefert, bool Erledigt)> einteilungen)
    {
        ArgumentNullException.ThrowIfNull(einteilungen);
        return einteilungen.Count > 0 && einteilungen.All(e => e.Erledigt) ? Positionsstatus.Geliefert
            : einteilungen.Any(e => e.Geliefert > 0) ? Positionsstatus.Teilgeliefert : Positionsstatus.Bestaetigt;
    }
}
