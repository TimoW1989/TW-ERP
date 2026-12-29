using TwErp.Kernel.Ereignisse;

namespace TwErp.Pruefmittel.Contracts;

/// <summary>Das Prüfmittel darf nicht mehr benutzt werden.</summary>
/// <param name="Grund">Klartext.</param>
[Ereignis("pruefmittel.pruefmittel.gesperrt", 1)]
public sealed record PruefmittelGesperrt(string Nummer, string Bezeichnung, string Grund, string? Arbeitsplatz, DateTimeOffset Zeit) : IEreignis;

/// <summary>Das Prüfmittel darf wieder oder erstmals benutzt werden.</summary>
[Ereignis("pruefmittel.pruefmittel.freigegeben", 1)]
public sealed record PruefmittelFreigegeben(string Nummer, string Bezeichnung, DateOnly? FaelligAm) : IEreignis;

/// <summary>Eine Kalibrierung ist bewertet. „Vorgefunden nicht bestanden“ heißt: Was seit der letzten guten Kalibrierung damit geprüft worden ist, steht in Frage.</summary>
/// <param name="Vorgang">Nummer des Kalibriervorgangs.</param>
[Ereignis("pruefmittel.kalibrierung.abgeschlossen", 1)]
public sealed record KalibrierungAbgeschlossen(string Vorgang, string Nummer, Kalibrierart Art, DateOnly Datum, Kalibrierurteil Vorgefunden, Kalibrierurteil Hinterlassen, decimal? GroessteAbweichung, string? Einheit, DateOnly? NaechsteFaelligkeit) : IEreignis;
