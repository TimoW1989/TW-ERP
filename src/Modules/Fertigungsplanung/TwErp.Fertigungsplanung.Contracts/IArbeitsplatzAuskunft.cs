using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Fertigungsplanung.Contracts;

/// <summary>Feldberechtigungen der Fertigungsplanung für sensible Felder in Verträgen (Regel R8, <see cref="FeldrechtAttribute"/>).</summary>
public static class FertigungsplanungFeldrechte
{
    /// <summary>Maschinen-, Lohn- und Gesamtstundensatz, Kostenstelle.</summary>
    public const string SaetzeSehen = "fertigungsplanung.saetze.sehen";
}

/// <summary>Arbeitsplatz aus Sicht anderer Module, z. B. der Kalkulation.</summary>
/// <param name="Nummer">Arbeitsplatznummer, z. B. "3101".</param>
/// <param name="Bezeichnung">z. B. "Laser TruLaser 3030".</param>
/// <param name="Gruppe">Nummer der Arbeitsplatzgruppe, z. B. "BLE".</param>
/// <param name="StundensatzEuro">Stundensatz gesamt (Maschine + Lohn) in €/h; sensibel: nur mit <c>fertigungsplanung.saetze.sehen</c>, auch wenn ein anderes Modul den record ausliefert.</param>
/// <param name="Gesperrt">Gesperrt: für neue Arbeitsgänge nicht wählbar.</param>
/// <param name="DrehzahlMax">Maschinenparameter: Höchstdrehzahl der Hauptspindel in 1/min (leer = unbekannt).</param>
/// <param name="AntriebsleistungKw">Maschinenparameter: Antriebsleistung der Hauptspindel in kW.</param>
/// <param name="WerkzeugwechselS">Maschinenparameter: Span-zu-Span-Zeit je Werkzeugwechsel in s.</param>
/// <param name="Vorgaben">Zeitvorgaben für die Detailkalkulation (leer = Standard der Kalkulation).</param>
public sealed record ArbeitsplatzInfo(
    string Nummer,
    string Bezeichnung,
    string Gruppe,
    [property: Feldrecht(FertigungsplanungFeldrechte.SaetzeSehen)] decimal StundensatzEuro,
    bool Gesperrt,
    int? DrehzahlMax = null,
    decimal? AntriebsleistungKw = null,
    decimal? WerkzeugwechselS = null,
    Zeitvorgaben? Vorgaben = null);

/// <summary>Zeitvorgaben eines Arbeitsplatzes für die Detailkalkulation; jeder Wert darf fehlen.</summary>
/// <param name="VerteilzeitProzent">Verteilzeitzuschlag zv in %.</param>
/// <param name="GrundruestzeitMin">Grundrüsten je Los in min.</param>
/// <param name="RuestzeitJeWerkzeugMin">Rüsten je Werkzeug in min.</param>
/// <param name="WerkstueckwechselS">Werkstückwechsel je Stück in s.</param>
/// <param name="NebenzeitJeSchnittS">Nebenzeit je Schnitt in s.</param>
/// <param name="Kalibrierfaktor">Faktor auf die Hauptzeit th; leer = 1,0.</param>
public sealed record Zeitvorgaben(
    decimal? VerteilzeitProzent,
    decimal? GrundruestzeitMin,
    decimal? RuestzeitJeWerkzeugMin,
    decimal? WerkstueckwechselS,
    decimal? NebenzeitJeSchnittS,
    decimal? Kalibrierfaktor);

/// <summary>
/// Lesender Zugriff auf den Arbeitsplatzstamm des aktuellen Mandanten. Implementiert die Fertigungsplanung;
/// ist das Modul nicht installiert, ist der Dienst nicht registriert.
/// </summary>
public interface IArbeitsplatzAuskunft
{
    /// <summary>Alle Arbeitsplätze des Mandanten nach Nummer, gesperrte eingeschlossen.</summary>
    Task<IReadOnlyList<ArbeitsplatzInfo>> AlleAsync(CancellationToken ct = default);

    /// <summary>Die Arbeitsplätze mit den angegebenen Nummern; unbekannte fehlen im Ergebnis.</summary>
    Task<IReadOnlyDictionary<string, ArbeitsplatzInfo>> LesenAsync(IEnumerable<string> nummern, CancellationToken ct = default);
}

/// <summary>
/// Erweiterungspunkt „Arbeitsplatz in Verwendung?“ (Regel R4): höhere Module (Kalkulation, später Arbeitsplan, Plantafel)
/// melden, wo sie eine Arbeitsplatznummer verwenden. Die Fertigungsplanung fragt alle Implementierungen vor dem Löschen
/// (verwendet → 409, sperren statt löschen, Leitplanke F13) und kennt die Belege selbst nicht.
/// </summary>
[Erweiterungspunkt]
public interface IArbeitsplatzverwendung
{
    /// <summary>Verwendungen im aktiven Mandanten als Klartext, z. B. „Kalkulation 12“; leer = nicht verwendet.</summary>
    Task<IReadOnlyList<string>> VerwendungAsync(string arbeitsplatznummer, CancellationToken ct = default);
}
