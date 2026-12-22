using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;

namespace TwErp.Kernel.Automatik;

/// <summary>Stufe einer Automatik (Leitplanke F16).</summary>
public enum Automatikstufe
{
    /// <summary>Füllt ein Feld, das der Benutzer vor dem Sichern sieht.</summary>
    Vorbelegen,

    /// <summary>Macht einen Vorschlag, den ein Mensch annimmt, ändert oder ablehnt.</summary>
    Vorschlagen,

    /// <summary>Handelt selbst, protokolliert als „vom System“ und umkehrbar.</summary>
    Selbsttaetig,
}

/// <summary>Automatik, die ein Modul im Manifest anmeldet; je Mandant abschaltbar (<see cref="IAutomatiken"/>).</summary>
/// <param name="Kennung"><c>&lt;modul&gt;.&lt;objekt&gt;.&lt;tun&gt;</c>, stabil: steht im Änderungsprotokoll und am Vorschlag.</param>
/// <param name="Bezeichnung">Kurzer Klartext, z. B. „Offene Freigaben melden“.</param>
/// <param name="Beschreibung">Was sie tut und wann, für die Pflegeseite.</param>
/// <param name="Ruecknahme">Wie sich die Wirkung zurücknehmen lässt; Pflicht für <see cref="Automatikstufe.Selbsttaetig"/>.</param>
public sealed record AutomatikDefinition(string Kennung, string Bezeichnung, string Beschreibung, Automatikstufe Stufe, string? Ruecknahme = null)
{
    /// <summary>Länge, mit der die Kennung samt „system (Automatik …)“ in den Benutzernamen des Protokolls passt.</summary>
    public const int KennungMaxLaenge = 60;

    /// <summary>Vorgabe für Mandanten, die nichts eingestellt haben.</summary>
    public bool StandardAn { get; init; } = true;
}

/// <summary>Schalter der Automatiken im aktiven Mandanten. Jede Automatik fragt ihn, bevor sie etwas vorbelegt, vorschlägt oder tut.</summary>
public interface IAutomatiken
{
    /// <summary>Eingeschaltet? Wirft bei einer Kennung, die kein Manifest anmeldet.</summary>
    Task<bool> IstAktivAsync(string kennung, CancellationToken ct = default);
}

/// <summary>Wird nach dem Umschalten einer Automatik benachrichtigt, damit sie sofort wirkt bzw. zurücknimmt.</summary>
[Erweiterungspunkt]
public interface IAutomatikbeobachter
{
    /// <summary>Kehrt sofort zurück; die Arbeit läuft im Hintergrund.</summary>
    void Geschaltet(string mandant, string kennung);
}

/// <summary>Vorschlag einer Automatik der Stufe <see cref="Automatikstufe.Vorschlagen"/> für ein Feld eines Objekts.</summary>
/// <param name="Feld">Feld des Objekts, z. B. <c>werkstoff</c>; je Objekt, Feld und Automatik ist höchstens ein Vorschlag offen.</param>
/// <param name="Wert">Vorgeschlagener Wert als Text (Zahlen und Daten in der Schreibweise der Schnittstelle).</param>
/// <param name="Quelle">Woher er stammt, in Klartext, z. B. „Kalkulation 4711 vom 12.11.2026“.</param>
/// <param name="Sicherheit">0 bis 1, wenn die Automatik sie angeben kann.</param>
public sealed record Vorschlag(string Automatik, Objektbezug Objekt, string Feld, string Wert, string Quelle, decimal? Sicherheit = null);

public enum Vorschlagsentscheidung
{
    Offen,
    Angenommen,

    /// <summary>Übernommen, aber mit anderem Wert.</summary>
    Geaendert,
    Abgelehnt,

    /// <summary>Durch einen neueren Vorschlag derselben Automatik ersetzt, bevor jemand entschied.</summary>
    Ueberholt,
}

/// <summary>Gespeicherter Vorschlag mit Entscheidung und Endwert.</summary>
public sealed record Vorschlagsstand(Guid Id, Vorschlag Vorschlag, DateTimeOffset ErstelltAm, Vorschlagsentscheidung Entscheidung, string? Endwert, string? EntschiedenVon, DateTimeOffset? EntschiedenAm);

/// <summary>
/// Vorschlagsspeicher (Leitplanke F16, Stufe „vorschlagen und bestätigen“): hält fest, was vorgeschlagen und was daraus wurde. Er ändert
/// nie ein Objekt; das übernimmt das besitzende Modul mit den Rechten des Benutzers und meldet danach die Entscheidung.
/// </summary>
public interface IVorschlaege
{
    /// <summary>
    /// Speichert einen Vorschlag. Derselbe Wert ergibt denselben Vorschlag, ein anderer löst den offenen ab. Null, wenn die Automatik
    /// im Mandanten ausgeschaltet ist.
    /// </summary>
    Task<Vorschlagsstand?> VorschlagenAsync(Vorschlag vorschlag, CancellationToken ct = default);

    Task<IReadOnlyList<Vorschlagsstand>> OffeneAsync(Objektbezug objekt, CancellationToken ct = default);

    /// <summary>
    /// Entscheidung des angemeldeten Benutzers: <paramref name="endwert"/> null lehnt ab, der vorgeschlagene Wert nimmt an, jeder andere
    /// zählt als geändert. Eine frühere Entscheidung bleibt stehen. Null, wenn es den Vorschlag im Mandanten nicht gibt.
    /// </summary>
    Task<Vorschlagsstand?> EntscheidenAsync(Guid id, string? endwert, CancellationToken ct = default);
}
