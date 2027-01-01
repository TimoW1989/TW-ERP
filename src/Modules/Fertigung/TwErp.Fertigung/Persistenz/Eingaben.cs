using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;

namespace TwErp.Fertigung.Persistenz;

/// <param name="Auftrag">Kundenauftrag; Teil, Kunde und Forderungen kommen dann aus der Position.</param>
/// <param name="Bezeichnung">Nur ohne Artikel und Kundenauftrag nötig.</param>
/// <param name="Bekannt">Fertigungsaufträge der Position, die der Anleger vor sich hatte. Gibt es inzwischen einen weiteren, entsteht nichts; null = nicht prüfen.</param>
/// <param name="Bestellt">Menge der Position, die der Anleger vor sich hatte. Hat der Kunde sie inzwischen geändert, entsteht nichts; null = nicht prüfen.</param>
internal sealed record Neueingabe(Fertigungsart? Art, string? Auftrag, int? Position, string? Artikel, string? Index, string? Bezeichnung, int? Menge, DateOnly? Endtermin, string? Bemerkung, IReadOnlyList<string>? Bekannt = null, decimal? Bestellt = null);

internal sealed record Auftragsnummer(string? Auftrag);

internal sealed record Positionswunsch(string? Auftrag, int Auftragsposition);

/// <summary>In CO05 gewählte Positionen von Kundenaufträgen, höchstens eine Seite.</summary>
internal sealed record Positionsauswahl(IReadOnlyList<Positionswunsch?>? Positionen);

/// <param name="Angelegt">Nummern; mehrere, wenn die Position in Teillieferungen kommt.</param>
/// <param name="Grund">Warum nichts entstanden ist.</param>
/// <param name="Angerechnet">Von Hand angelegte, die einen Teil schon decken.</param>
internal sealed record Anlegeergebnis(string Auftrag, int Auftragsposition, IReadOnlyList<string> Angelegt, string? Grund, IReadOnlyList<Anrechnung>? Angerechnet = null);

/// <summary>Kopf, Arbeitsgänge und Material, wie sie danach sein sollen.</summary>
/// <param name="Grund">Nach der Freigabe Pflicht; steht im Änderungsprotokoll.</param>
internal sealed record Aenderungseingabe(int Version, int? Menge, int? Einstellteile, decimal? AusschussProzent, DateOnly? Endtermin, string? Bemerkung, string? Grund, IReadOnlyList<Gangeingabe>? Arbeitsgaenge, IReadOnlyList<Materialeingabe>? Material);

/// <param name="Id">null = neu; die Reihenfolge der Liste ist die der Fertigung.</param>
/// <param name="RuestzeitMin">null = unverändert, ebenso die Stückzeit: Wer die Vorgabezeiten nicht sieht, darf sie nicht löschen.</param>
internal sealed record Gangeingabe(Guid? Id, string? Bezeichnung, string? Arbeitsplatz, decimal? RuestzeitMin, decimal? StueckzeitMin, int? TeileJeEinheit, decimal? Bedienanteil, bool Fremd, int? LieferzeitAt,
    string? Programm, string? Werkzeugliste, int? Werkzeuglistenversion, string? Pruefmitteltyp, bool PersonErfassen, bool Entfaellt);

internal sealed record Materialeingabe(Guid? Id, string? Bezeichnung, string? Artikel, string? Werkstoff, string? Masse, int? TeileJeZuschnitt, decimal? KgJeZuschnitt, decimal? MengeJeTeil, string? Einheit, decimal? VerschnittProzent, bool Beigestellt);

internal sealed record Freigabewunsch(string? Nummer, int Version);

internal sealed record Freigabeeingabe(IReadOnlyList<Freigabewunsch>? Auftraege);

/// <summary>Auftrag, der nicht freigegeben ist, mit dem Grund.</summary>
internal sealed record Freigabeablehnung(string Nummer, string Text);

internal sealed record Freigabeantwort(IReadOnlyList<string> Freigegeben, IReadOnlyList<Freigabeablehnung> Abgelehnt);

internal sealed record Grundeingabe(int Version, string? Grund);

internal sealed record Karteneingabe(int Version, int? Behaelter);

/// <param name="NachAltemIndex">Nur bei einem anderen Teil oder Index: wie viele der gemeldeten Stück noch nach dem bisherigen gefertigt sind.</param>
internal sealed record Entscheidung(int Version, bool? Uebernehmen, int? NachAltemIndex = null);

/// <param name="Umstellen">true = auf den neuen Index umstellen, false = beim bisherigen bleiben.</param>
/// <param name="NachAltemIndex">Wie viele der gemeldeten Stück nach dem bisherigen Index bleiben; Pflicht beim Umstellen, sobald Stück gemeldet sind.</param>
internal sealed record Indexentscheidung(int Version, bool? Umstellen, int? NachAltemIndex = null);

/// <param name="Von">Fertigungsauftrag, dessen Arbeitsgänge übernommen werden.</param>
/// <param name="Ersetzen">Vorhandene Arbeitsgänge fallen weg; ohne das lehnt der Server ab, sobald es welche gibt.</param>
internal sealed record Planuebernahme(int Version, string? Von, bool Ersetzen = false);

internal sealed record Klaerungseingabe(Guid Schluessel, int? Stand, Mengentopf? Topf, int? Menge, string? Grund, string? Bemerkung);

internal sealed record Einstellungseingabe(int Version, string[]? NurFertig, string[]? MitPerson, DateOnly? OhneChargeBis = null);

internal sealed record Grundpflege(int Version, Grundart? Art, string? Bezeichnung, bool Gesperrt);
