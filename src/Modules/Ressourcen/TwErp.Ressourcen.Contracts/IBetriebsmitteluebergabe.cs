using TwErp.Kernel.Sicherheit;

namespace TwErp.Ressourcen.Contracts;

/// <summary>Betriebsmittel mit allen Angaben des Stamms, die ein anderes Modul übernehmen kann.</summary>
public sealed record Uebergabesatz(string Nummer, string Bezeichnung, Betriebsmittelstatus Status, Eigentum Eigentum, string? Kunde, string? Partner, string? Kundenkennzeichnung, string? Arbeitsplatz, string? Standort, DateOnly? FaelligAm,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal? AnschaffungswertEuro, string? Bemerkung);

/// <summary>
/// Umzug einer Art in ein eigenes Modul, z. B. der Prüfmittel. Bis zur Bestätigung bleibt der Satz hier in Gebrauch, danach zeigt ihn dieses Modul nicht mehr; seine Nummer bleibt vergeben.
/// </summary>
public interface IBetriebsmitteluebergabe
{
    /// <summary>Noch nicht übergebene Betriebsmittel der Art im aktuellen Mandanten, nach Nummer.</summary>
    Task<IReadOnlyList<Uebergabesatz>> OffeneAsync(Betriebsmittelart art, CancellationToken ct = default);

    /// <summary>Erst aufrufen, wenn der Satz im neuen Modul gesichert ist. Wiederholen schadet nicht.</summary>
    Task BestaetigenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default);
}
