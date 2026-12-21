namespace TwErp.Fertigungsplanung.Contracts;

/// <summary>Arbeitsplatz aus Sicht anderer Module, z. B. der Kalkulation.</summary>
/// <param name="Nummer">Arbeitsplatznummer, z. B. "3101".</param>
/// <param name="Bezeichnung">z. B. "Laser TruLaser 3030".</param>
/// <param name="Gruppe">Nummer der Arbeitsplatzgruppe, z. B. "BLE".</param>
/// <param name="StundensatzEuro">Stundensatz gesamt (Maschine + Lohn) in €/h.</param>
/// <param name="Gesperrt">Gesperrt: für neue Arbeitsgänge nicht wählbar.</param>
public sealed record ArbeitsplatzInfo(string Nummer, string Bezeichnung, string Gruppe, decimal StundensatzEuro, bool Gesperrt);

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
