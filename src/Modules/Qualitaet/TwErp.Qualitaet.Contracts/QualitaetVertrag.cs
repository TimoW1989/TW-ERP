using TwErp.Kernel.Sicherheit;

namespace TwErp.Qualitaet.Contracts;

/// <summary>Feldberechtigungen der Qualität für sensible Felder in Verträgen (<see cref="FeldrechtAttribute"/>).</summary>
public static class QualitaetFeldrechte
{
    /// <summary>Kunde, Lieferant, Kundenauftrag und deren Nummern.</summary>
    public const string PartnerSehen = "qualitaet.partner.sehen";

    /// <summary>Direkte Kosten einer Reklamation.</summary>
    public const string KostenSehen = "qualitaet.kosten.sehen";
}

/// <summary>Woher ein Befund kommt.</summary>
public enum Befundherkunft
{
    /// <summary>Ausschuss, Nacharbeit oder „unklar“ in der Rückmeldung.</summary>
    Rueckmeldung,
    Stoerung,
    Wareneingang,
    Kunde,

    /// <summary>Von Hand erfasst, z. B. bei einer Prüfung im Haus.</summary>
    Intern,
}

public enum Befundstatus
{
    /// <summary>Es ist noch etwas zu entscheiden.</summary>
    Offen,

    /// <summary>Der Rest wartet auf eine Sonderfreigabe.</summary>
    Beantragt,
    Entschieden,

    /// <summary>Die Meldung dahinter ist zurückgenommen.</summary>
    Zurueckgenommen,
}

/// <summary>Bei wem der Fehler entstanden ist.</summary>
public enum Verursacher
{
    Eigen,
    Lieferant,
    Kunde,
}

public enum Entscheidart
{
    /// <summary>Geprüft und doch gut.</summary>
    InOrdnung,

    /// <summary>Weicht ab und darf mit Auflage trotzdem weiter.</summary>
    Sonderfreigabe,
    Nacharbeit,
    Ausschuss,
}

public enum Reklamationsrichtung
{
    /// <summary>Der Kunde beanstandet unsere Ware.</summary>
    Kunde,

    /// <summary>Wir beanstanden Ware eines Lieferanten.</summary>
    Lieferant,
    Intern,
}

/// <summary>Befund, den ein anderes Modul meldet.</summary>
/// <param name="Schluessel">Vom Aufrufer erzeugt; derselbe Schlüssel legt nur einen Befund an.</param>
/// <param name="Fehlerart">Schlüssel aus dem Fehlerkatalog.</param>
public sealed record Befundmeldung(Guid Schluessel, Befundherkunft Herkunft, string Fehlerart)
{
    /// <summary>Betroffene Stück; null = noch nicht bekannt.</summary>
    public int? Menge { get; init; }

    public string? Beschreibung { get; init; }

    public Verursacher Verursacher { get; init; }

    public string? Fertigungsauftrag { get; init; }

    /// <summary>Mit ihm und einer Menge gehen die gutgemeldeten Stück dieses Arbeitsgangs in die Klärung.</summary>
    public Guid? Arbeitsgang { get; init; }

    public string? Artikel { get; init; }

    public string? Index { get; init; }

    public string? Charge { get; init; }
}

/// <param name="Nummer">Nummer des Befunds, auch wenn er schon da war; null bei <paramref name="Fehler"/>.</param>
/// <param name="Fehler">Je Feld eine Meldung; leer = angelegt.</param>
public sealed record Befundergebnis(string? Nummer, IReadOnlyDictionary<string, string> Fehler);

/// <summary>Befund anlegen für andere Module; beliebig oft wiederholbar. Die Fertigung meldet stattdessen über ihre Ereignisse.</summary>
public interface IBefundMelden
{
    Task<Befundergebnis> MeldenAsync(Befundmeldung meldung, CancellationToken ct = default);
}
