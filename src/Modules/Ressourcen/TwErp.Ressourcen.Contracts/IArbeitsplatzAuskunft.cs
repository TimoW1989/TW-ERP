using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Ressourcen.Contracts;

/// <summary>Feldberechtigungen des Moduls Ressourcen für sensible Felder in Verträgen (Regel R8, <see cref="FeldrechtAttribute"/>).</summary>
public static class RessourcenFeldrechte
{
    /// <summary>Maschinen-, Lohn- und Gesamtstundensatz, Kostenstelle.</summary>
    public const string SaetzeSehen = "ressourcen.saetze.sehen";
}

/// <summary>Arbeitsplatz aus Sicht anderer Module, z. B. der Kalkulation.</summary>
/// <param name="Nummer">Arbeitsplatznummer, z. B. "3101".</param>
/// <param name="Bezeichnung">z. B. "Laser TruLaser 3030".</param>
/// <param name="Gruppe">Nummer der Arbeitsplatzgruppe, z. B. "BLE".</param>
/// <param name="StundensatzEuro">Stundensatz gesamt (Maschine + Lohn) in €/h; sensibel: nur mit <c>ressourcen.saetze.sehen</c>, auch wenn ein anderes Modul den record ausliefert.</param>
/// <param name="Gesperrt">Gesperrt: für neue Arbeitsgänge nicht wählbar.</param>
/// <param name="DrehzahlMax">Maschinenparameter: Höchstdrehzahl der Hauptspindel in 1/min (leer = unbekannt).</param>
/// <param name="AntriebsleistungKw">Maschinenparameter: Antriebsleistung der Hauptspindel in kW.</param>
/// <param name="WerkzeugwechselS">Maschinenparameter: Span-zu-Span-Zeit je Werkzeugwechsel in s.</param>
/// <param name="Vorgaben">Zeitvorgaben für die Detailkalkulation (leer = Standard der Kalkulation).</param>
/// <param name="MaschinenstundensatzEuro">Maschinenstundensatz in €/h; sensibel wie <paramref name="StundensatzEuro"/>.</param>
/// <param name="LohnstundensatzEuro">Lohnstundensatz in €/h; sensibel wie <paramref name="StundensatzEuro"/>.</param>
/// <param name="EnergieGetrennt">Schalter „Energie getrennt rechnen“: die Kalkulation rechnet Energie aus <see cref="IEnergieAuskunft"/>
/// zusätzlich zum Maschinensatz (sonst steckt sie darin; verhindert Doppelzählung, Annahme A1).</param>
/// <param name="Technologien">Kennungen aus <see cref="Technologie.Alle"/>, die erste ist die Haupttechnologie; eigene Liste des
/// Arbeitsplatzes, sonst die Vorgabe der Gruppe. Leer oder null = Technologie fehlt.</param>
/// <param name="Arbeitsraum">Größter Vorschub, Verfahrwege und Vakuumplatte (Fräsen, Bohren); null = nichts davon gepflegt.</param>
/// <param name="Saege">Grenzen der Plattensäge; null = nichts davon gepflegt.</param>
/// <param name="HobelSpanMm">Größter Span je Durchgang und Seite beim Hobeln in mm.</param>
/// <param name="Presse">Angaben der Plattenpresse; null = nichts davon gepflegt.</param>
public sealed record ArbeitsplatzInfo(
    string Nummer,
    string Bezeichnung,
    string Gruppe,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal StundensatzEuro,
    bool Gesperrt,
    int? DrehzahlMax = null,
    decimal? AntriebsleistungKw = null,
    decimal? WerkzeugwechselS = null,
    Zeitvorgaben? Vorgaben = null,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal MaschinenstundensatzEuro = 0m,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal LohnstundensatzEuro = 0m,
    bool EnergieGetrennt = false,
    IReadOnlyList<string>? Technologien = null,
    Arbeitsraumdaten? Arbeitsraum = null,
    Saegedaten? Saege = null,
    decimal? HobelSpanMm = null,
    Pressdaten? Presse = null);

/// <summary>Arbeitsraum einer Fräs- oder Bohrmaschine; jeder Wert darf fehlen und wird dann nicht geprüft.</summary>
/// <param name="VorschubMaxMmMin">Größte Vorschubgeschwindigkeit in mm/min.</param>
/// <param name="VerfahrwegXMm">Verfahrweg X in mm, entsprechend Y und Z.</param>
/// <param name="VakuumLaengeMm">Nutzbare Länge der Vakuumplatte in mm, entsprechend die Breite.</param>
public sealed record Arbeitsraumdaten(
    int? VorschubMaxMmMin,
    int? VerfahrwegXMm,
    int? VerfahrwegYMm,
    int? VerfahrwegZMm,
    int? VakuumLaengeMm,
    int? VakuumBreiteMm);

/// <summary>Grenzen einer Plattensäge für den Verschnittplan; jeder Wert darf fehlen und wird dann nicht geprüft.</summary>
/// <param name="SchnittlaengeMm">Längster Schnitt in mm.</param>
/// <param name="SchnitthoeheMm">Dickste Platte in mm.</param>
/// <param name="AnschlagMm">Größtes Maß am Anschlag in mm.</param>
/// <param name="TeilMinMm">Schmalstes Teil in mm.</param>
/// <param name="Schnittstufen">Schnittstufen (Längs-, Quer-, Nachschnitt = 3).</param>
/// <param name="PlattenmasseKg">Schwerste Platte in kg.</param>
/// <param name="KlemmrandMm">So viel braucht der Spanner bei jedem Schnitt in mm.</param>
public sealed record Saegedaten(
    int? SchnittlaengeMm,
    int? SchnitthoeheMm,
    int? AnschlagMm,
    int? TeilMinMm,
    int? Schnittstufen,
    int? PlattenmasseKg,
    int? KlemmrandMm = null);

/// <summary>Angaben einer Plattenpresse; jeder Wert darf fehlen. Das Format trägt die Pressform (<see cref="BetriebsmittelInfo"/>).</summary>
/// <param name="Etagen">Platten je Presszyklus, eine Form je Etage.</param>
/// <param name="DickeVonMm">Dünnste Rohplatte in mm, einschließlich.</param>
/// <param name="DickeBisMm">Dickste Rohplatte in mm, einschließlich.</param>
public sealed record Pressdaten(int? Etagen, decimal? DickeVonMm, decimal? DickeBisMm);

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
/// Lesender Zugriff auf den Arbeitsplatzstamm des aktuellen Mandanten. Implementiert das Modul Ressourcen;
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
/// melden, wo sie eine Arbeitsplatznummer verwenden. Das Modul Ressourcen fragt alle Implementierungen vor dem Löschen
/// (verwendet → 409, sperren statt löschen, Leitplanke F13) und kennt die Belege selbst nicht.
/// </summary>
[Erweiterungspunkt]
public interface IArbeitsplatzverwendung
{
    /// <summary>Verwendungen im aktiven Mandanten als Klartext, z. B. „Kalkulation 12“; leer = nicht verwendet.</summary>
    Task<IReadOnlyList<string>> VerwendungAsync(string arbeitsplatznummer, CancellationToken ct = default);
}
