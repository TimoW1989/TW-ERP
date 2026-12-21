namespace TwErp.Fertigungsplanung.Contracts;

/// <summary>Arbeitsplatz aus Sicht anderer Module, z. B. der Kalkulation.</summary>
/// <param name="Nummer">Arbeitsplatznummer, z. B. "3101".</param>
/// <param name="Bezeichnung">z. B. "Laser TruLaser 3030".</param>
/// <param name="Gruppe">Nummer der Arbeitsplatzgruppe, z. B. "BLE".</param>
/// <param name="StundensatzEuro">Stundensatz gesamt (Maschine + Lohn) in €/h.</param>
/// <param name="Gesperrt">Gesperrt: für neue Arbeitsgänge nicht wählbar.</param>
/// <param name="DrehzahlMax">Maschinenparameter: Höchstdrehzahl der Hauptspindel in 1/min (leer = unbekannt).</param>
/// <param name="AntriebsleistungKw">Maschinenparameter: Antriebsleistung der Hauptspindel in kW.</param>
/// <param name="WerkzeugwechselS">Maschinenparameter: Span-zu-Span-Zeit je Werkzeugwechsel in s.</param>
/// <param name="Vorgaben">Zeitvorgaben für die Detailkalkulation (leer = Standard der Kalkulation).</param>
public sealed record ArbeitsplatzInfo(
    string Nummer,
    string Bezeichnung,
    string Gruppe,
    decimal StundensatzEuro,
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
