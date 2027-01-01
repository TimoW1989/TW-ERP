using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Modules;

namespace TwErp.Vorgang.Contracts;

/// <summary>
/// Eine Rückfrage mit Optionen ist entschieden. Das Modul des Objekts macht daraus höchstens einen Vorschlag; gültig wird er erst durch einen Menschen mit Recht.
/// Der Text der Antwort fehlt: Er steht an der Rückfrage und nur für ihre Beteiligten.
/// </summary>
/// <param name="Nummer">Nummer der Rückfrage, z. B. <c>RF-2027-0001</c>; gehört in das Protokoll der Folge.</param>
/// <param name="Typ">Vorgangstyp, z. B. <c>auftrag.termin.vorziehen</c>.</param>
/// <param name="Schluessel">Objekt, z. B. die Auftragsnummer.</param>
/// <param name="Option">Kennung der <see cref="Rueckfrageoption"/>.</param>
/// <param name="Datum">Genannter Tag, wenn die Option einen verlangt.</param>
/// <param name="Von">Wer entschieden hat.</param>
[Ereignis("vorgang.rueckfrage.entschieden", 1)]
public sealed record RueckfrageEntschieden(string Nummer, string Typ, string Schluessel, string Option, DateOnly? Datum, string Von) : IEreignis;

/// <summary>Dokument in genau dieser Version, das zu einer Rückfrage gehören kann (Leitplanke F2: Verweis, keine Kopie).</summary>
public sealed record Rueckfragebeleg(Guid Dokument, int Version, string Bezeichnung);

/// <summary>Was das Modul eines Objekts über Rückfragen daran weiß. Ohne Anmeldung gilt das Objekt als offen und ohne Dokumente.</summary>
[Erweiterungspunkt]
public interface IRueckfragenobjekt
{
    /// <summary>Kennung des Moduls, dessen Objekte er kennt.</summary>
    string Modul { get; }

    /// <summary>
    /// Objekte, an denen nichts mehr zu klären ist, mit dem Grund als Satz („Der Auftrag ist storniert.“); auch gelöschte. Ohne Rechteprüfung, denn der Fristenwächter fragt.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> AbgeschlosseneAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default);

    /// <summary>Kennungen der Vorgangstypen, die an diesem Objekt keinen Sinn ergeben, z. B. „Termin vorziehen“ an einem Rahmen ohne Termine. Ohne Rechteprüfung.</summary>
    Task<IReadOnlyList<string>> UnpassendeAsync(string objektart, string schluessel, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>Dokumente am Objekt, die der angemeldete Benutzer sehen darf; das wichtigste zuerst.</summary>
    Task<IReadOnlyList<Rueckfragebeleg>> BelegeAsync(string objektart, string schluessel, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Rueckfragebeleg>>([]);
}

/// <summary>Kommando an Rückfragen.</summary>
public interface IRueckfragen
{
    /// <summary>
    /// Der Vorschlag aus einer Entscheidung ist übernommen oder verworfen: Die Aufgabe des Fragenden endet, sobald er die Antwort gelesen hat. Unbekannte Nummern und Wiederholungen ändern nichts.
    /// </summary>
    Task FolgeErledigtAsync(string nummer, string wie, CancellationToken ct = default);
}

/// <summary>
/// Erfundene Rückfragen für den Demomandanten. Das Modul des Objekts legt sie an, nachdem seine Demodaten stehen: Vorher hielte der Fristenwächter das Objekt für gelöscht.
/// </summary>
public interface IDemofragen
{
    /// <summary>Idempotent: Gibt es am Objekt schon eine Rückfrage dieses Typs oder ist ihre Nummer vergeben, geschieht nichts.</summary>
    Task AnlegenAsync(Demofrage frage, CancellationToken ct = default);
}

/// <param name="Laufend">Laufende Nummer im Jahr; fest, damit sie nach jedem Zurücksetzen gleich heißt.</param>
/// <param name="Absenderrolle">Gefragt hat die erste Person mit dieser Rolle.</param>
public sealed record Demofrage(int Laufend, string Typ, string Schluessel, string Text, string Absenderrolle, DateOnly? Datum = null);
