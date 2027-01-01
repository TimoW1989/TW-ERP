using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Fertigung.Contracts;

/// <summary>Arbeitsgang in einem Ereignis.</summary>
public sealed record Ereignisgang(Guid Id, string Nummer, string Bezeichnung, string? Arbeitsplatz, bool Fremd, int Sollmenge);

/// <summary>Der Fertigungsauftrag darf gefertigt werden; seine Karten sind gedruckt.</summary>
/// <param name="Auftrag">Kundenauftrag; null bei Lager- und Musteraufträgen ohne Bestellung.</param>
/// <param name="Kalkulation">Herkunft des Arbeitsplans.</param>
[Ereignis("fertigung.fertigungsauftrag.freigegeben", 1)]
public sealed record FertigungsauftragFreigegeben(string Nummer, Fertigungsart Art, string? Artikel, string? Index, int Menge, int Fertigungsmenge, DateOnly? Endtermin, [property: Feldrecht(FertigungFeldrechte.KundeSehen)] string? Auftrag, int? Position, [property: Feldrecht(FertigungFeldrechte.KundeSehen)] int? Einteilung,
    int? Kalkulation, int? Kalkulationsversion, IReadOnlyList<Ereignisgang> Arbeitsgaenge) : IEreignis;

/// <summary>Menge, Termin, Arbeitsplan oder Halt eines freigegebenen Auftrags haben sich geändert.</summary>
/// <param name="Halt">Klartext der offenen Haltgründe; leer = kein Halt.</param>
[Ereignis("fertigung.fertigungsauftrag.geaendert", 1)]
public sealed record FertigungsauftragGeaendert(string Nummer, string? Artikel, string? Index, int Menge, int Fertigungsmenge, DateOnly? Endtermin, IReadOnlyList<string> Halt, IReadOnlyList<Ereignisgang> Arbeitsgaenge) : IEreignis;

/// <param name="Gut">Schon gutgemeldete Stück des letzten Arbeitsgangs.</param>
[Ereignis("fertigung.fertigungsauftrag.abgebrochen", 1)]
public sealed record FertigungsauftragAbgebrochen(string Nummer, string? Artikel, string? Index, int Menge, int Gut, [property: Feldrecht(FertigungFeldrechte.KundeSehen)] string? Auftrag, int? Position, [property: Feldrecht(FertigungFeldrechte.KundeSehen)] int? Einteilung, string Grund) : IEreignis;

/// <summary>Der letzte Arbeitsgang ist fertig gemeldet. Nimmt jemand die Meldung zurück und meldet neu, folgt das Ereignis noch einmal.</summary>
[Ereignis("fertigung.fertigungsauftrag.fertig", 1)]
public sealed record FertigungsauftragFertig(string Nummer, Fertigungsart Art, string? Artikel, string? Index, int Menge, Mengenstand Mengen, [property: Feldrecht(FertigungFeldrechte.KundeSehen)] string? Auftrag, int? Position, [property: Feldrecht(FertigungFeldrechte.KundeSehen)] int? Einteilung) : IEreignis;

/// <summary>Jede gebuchte Meldung, auch das Storno mit umgekehrten Vorzeichen.</summary>
/// <param name="Meldung">Schlüssel der Rückmeldung; bleibt gleich.</param>
/// <param name="Storniert">Nur beim Storno: die zurückgenommene Meldung.</param>
/// <param name="Gebucht">Mengen dieser Meldung.</param>
/// <param name="Stand">Mengen des Arbeitsgangs danach.</param>
/// <param name="ZeitMin">Zeit, die mit dieser Meldung dazukam, ohne Pausen.</param>
/// <param name="Fertigungslos">Charge der gefertigten Teile; null, solange keine geführt wird.</param>
/// <param name="Grund">Schlüssel des Grundes bei Unterbrechung und Störung.</param>
[Ereignis("fertigung.arbeitsgang.gemeldet", 1)]
public sealed record ArbeitsgangGemeldet(Guid Meldung, Meldungsart Art, Guid? Storniert, string Fertigungsauftrag, Guid Arbeitsgang, string Arbeitsgangnummer, string? Arbeitsplatz, string? Artikel, string? Index,
    Mengenstand Gebucht, Mengenstand Stand, Zeitphase? Phase, decimal ZeitMin, Meldequelle Quelle, string? Fertigungslos, Guid? Sammelgang, string? Grund = null) : IEreignis;

/// <summary>Stück, die nicht gut sind.</summary>
public sealed record Ausschusszeile(Mengentopf Topf, string Grund, string Bezeichnung, int Menge);

/// <summary>Eine Meldung enthielt Ausschuss, Nacharbeit oder Stück in Klärung; beim Storno und beim Klären auch mit umgekehrten Vorzeichen.</summary>
/// <param name="Schluessel">Den der Meldende vergeben hat; daran erkennt ein Modul seine eigene Buchung (<see cref="IFertigungshalt"/>).</param>
/// <param name="Storniert">Nur beim Storno: die zurückgenommene Meldung.</param>
[Ereignis("fertigung.ausschuss.gemeldet", 1)]
public sealed record AusschussGemeldet(Guid Meldung, string Fertigungsauftrag, Guid Arbeitsgang, string Arbeitsgangnummer, string? Arbeitsplatz, string? Artikel, string? Index, IReadOnlyList<Ausschusszeile> Zeilen, string? Fertigungslos, Guid? Sammelgang, Guid? Schluessel = null, Guid? Storniert = null) : IEreignis;

public enum Materialbuchung
{
    /// <summary>Material ist dem Auftrag zugeordnet.</summary>
    Einsatz,

    /// <summary>Ein Stück oder eine Menge kam zurück.</summary>
    Rest,

    /// <summary>Eine der beiden ist zurückgenommen.</summary>
    Storno,
}

/// <summary>Material ist zugeordnet, zurückgelegt oder die Zuordnung zurückgenommen. Eine Bestandsbuchung ist das nicht; ein Lager kann daraus eine machen.</summary>
/// <param name="Buchung">Schlüssel der Buchung; bleibt gleich.</param>
/// <param name="Storniert">Nur beim Storno: die zurückgenommene Buchung. Mengen und Gewicht haben dann umgekehrte Vorzeichen.</param>
/// <param name="Material">Artikelnummer; ohne Artikel die Bezeichnung.</param>
/// <param name="Charge">Charge, aus der das Material kommt; null bei Material ohne Charge.</param>
/// <param name="Restcharge">Nur beim Rest: Nummer des Reststücks.</param>
[Ereignis("fertigung.material.zugeordnet", 1)]
public sealed record MaterialZugeordnet(Guid Buchung, Materialbuchung Art, Guid? Storniert, string Fertigungsauftrag, string Material, string? Charge, decimal Menge, string Einheit, decimal MasseKg, string? Restcharge) : IEreignis;
