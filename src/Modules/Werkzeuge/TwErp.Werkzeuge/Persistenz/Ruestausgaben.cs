using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

// ---- Halter ----

/// <param name="LagerortId">Woher; null = war schon entnommen, der Bestand ändert sich nicht.</param>
internal sealed record Teileingabe(string? Komponente, Guid? LagerortId, Bestandszustand? Zustand);

/// <param name="Kennzeichen">Null: Das System vergibt das nächste.</param>
/// <param name="LagerortId">Wo das fertige Werkzeug liegt, z. B. der Werkzeugwagen.</param>
/// <param name="Bestaetigt">Der Messwert weicht vom Soll ab und stimmt trotzdem.</param>
internal sealed record Montageeingabe(Guid? Schluessel, int? Version, string? Kennzeichen, string? Komplettwerkzeug, IReadOnlyList<Teileingabe>? Teile, Guid? LagerortId, decimal? LaengeMm, decimal? RadiusMm, Messquelle? Messquelle, decimal? Rest, bool Bestaetigt, Bezugseingabe? Bezug);

internal sealed record Messeingabe(Guid? Schluessel, int? Version, decimal? LaengeMm, decimal? RadiusMm, Messquelle? Messquelle, decimal? Rest, bool Bestaetigt);

/// <param name="Statt">Komplettwerkzeug der Liste, an dessen Stelle dieses eingesetzt wird.</param>
/// <param name="StattFuer">Schlüssel der Rüstliste (<see cref="Ruestliste.Schluessel"/>).</param>
internal sealed record Ladeeingabe(Guid? Schluessel, int? Version, string? Arbeitsplatz, int? Platz, bool Eingetragen, string? Statt, string? StattFuer, Bezugseingabe? Bezug);

internal sealed record Bestaetigung(Guid? Schluessel, int? Version);

/// <param name="LagerortId">Für alles, was in <paramref name="Teile"/> keinen eigenen Platz hat.</param>
internal sealed record Entladeeingabe(Guid? Schluessel, int? Version, Entladeziel? Ziel, Guid? LagerortId, IReadOnlyList<Teileingabe>? Teile, Bezugseingabe? Bezug);

/// <param name="Grund">Bruch, Verschlissen, SchneideGedreht oder PlatteGewechselt.</param>
/// <param name="Teile">Platte gewechselt: woher die neuen kommen.</param>
internal sealed record Meldeeingabe(Guid? Schluessel, int? Version, Exemplarbewegungsart? Grund, IReadOnlyList<Teileingabe>? Teile, Bezugseingabe? Bezug);

/// <param name="Bewegung">Die letzte, wie der Benutzer sie sieht.</param>
internal sealed record Halterruecknahme(Guid? Schluessel, Guid? Bewegung);

internal sealed record Festeingabe(bool Fest);

/// <param name="Ort">Lagerort, sonst null.</param>
/// <param name="Brauchbar">Montiert, nicht verschlissen und nicht gesperrt.</param>
internal sealed record Halterzeile(string Kennzeichen, int Version, Exemplarzustand Zustand, string? Komplettwerkzeug, string? Bezeichnung, string? Ort, string? Arbeitsplatz, int? Platz, decimal? LaengeMm, decimal? RadiusMm, decimal? Rest, DateTimeOffset? RestAm, Standgroessenart? Standgroessenart,
    bool Eingetragen, bool Fest, bool Gesperrt, bool Brauchbar);

/// <param name="Rueckort">Vorschlag für die Rückgabe: woher es kam.</param>
internal sealed record Halterteil(string Komponente, string Bezeichnung, string? Kurztext, int Menge, bool Schneidet, Guid? Rueckort, IReadOnlyList<Bestandszeile> Orte);

internal sealed record Bezugsanzeige(string Text, string? Transaktion);

/// <param name="Person">Nur für eigene Bewegungen und für den, der korrigieren darf.</param>
internal sealed record Halterbewegung(Guid Id, Exemplarbewegungsart Art, string ArtText, string? Komplettwerkzeug, string? Ort, Bezugsanzeige? Bezug, DateTimeOffset Zeit, string? Person, bool Zurueckgenommen, bool Zuruecknehmbar);

/// <param name="Platten">Lassen sich drehen und wechseln, ohne neu zusammenzubauen; leer, wenn nichts zu wechseln ist.</param>
/// <param name="Vorschlag">Vorbelegtes Ziel beim Entladen.</param>
/// <param name="Naechstes">Gleiches Werkzeug, das jetzt genommen werden kann; nur wenn dieses verbraucht ist.</param>
internal sealed record Halterausgabe(string Kennzeichen, int Version, Exemplarzustand Zustand, string ZustandText, string? Komplettwerkzeug, string? Bezeichnung, bool Gesperrt, Guid? LagerortId, string? Ort, string? Arbeitsplatz, int? Platz, decimal? LaengeMm, decimal? RadiusMm,
    DateTimeOffset? GemessenAm, Messquelle? Messquelle, decimal? SollLaengeMm, decimal? LaengeToleranzMm, decimal? SollRadiusMm, decimal? RadiusToleranzMm, decimal? Rest, DateTimeOffset? RestAm, decimal? Standgroesse, Standgroessenart? Standgroessenart, bool Eingetragen, bool Fest,
    string? Statt, IReadOnlyList<Halterteil> Platten, Entladeziel Vorschlag, IReadOnlyList<Halterteil> Teile, IReadOnlyList<Halterbewegung> Verlauf, Halterzeile? Naechstes);

/// <summary>Zustand eines Halters zu einem Zeitpunkt; liegt als JSON an der Bewegung danach.</summary>
internal sealed record Halterstand(Exemplarzustand Zustand, Guid? KomplettwerkzeugId, string? Komplettwerkzeug, Guid? LagerortId, string? Arbeitsplatz, int? Platz, decimal? LaengeMm, decimal? RadiusMm, DateTimeOffset? GemessenAm, Messquelle? Messquelle, decimal? Rest, DateTimeOffset? RestAm,
    bool Eingetragen, bool Fest, string? Statt, string? StattFuer, bool StattGeklaert, IReadOnlyList<Standteil> Teile);

internal sealed record Standteil(Guid KomponenteId, int Menge, int Reihenfolge);

// ---- Magazin ----

/// <param name="Version">0, solange keines eingerichtet ist.</param>
internal sealed record Magazineingabe(int Version, int? Plaetze);

internal sealed record Magazinzeile(string Arbeitsplatz, string? Bezeichnung, int Plaetze, int Belegt, int Verschlissen);

/// <param name="Plaetze">Null, solange keines eingerichtet ist.</param>
/// <param name="Belegt">Nur belegte Plätze, nach Platz.</param>
internal sealed record Magazinausgabe(string Arbeitsplatz, string? Bezeichnung, int Version, int? Plaetze, IReadOnlyList<Halterzeile> Belegt);

// ---- Rüstliste ----

/// <param name="Bezug">Geht mit jeder Buchung zurück.</param>
internal sealed record Ruestkopf(Bezugseingabe Bezug, string Beleg, string Auftrag, string Arbeitsgang, string Teil, string? Artikel, string? Index, DateOnly? Endtermin, bool Laeuft, string? Halt, string? Meldecode);

/// <param name="Fehlen">So viele sind noch einzusetzen.</param>
/// <param name="Platztext">Wie es in der Liste steht.</param>
/// <param name="PlatzVorschlag">Der nächste freie: zuerst aus der Liste, sonst irgendeiner.</param>
/// <param name="Steckt">Im Magazin dieser Maschine, auch Verschlissene.</param>
/// <param name="Bereit">Fertig montiert außerhalb der Maschine.</param>
/// <param name="Montierbar">So viele lassen sich aus dem Schrank zusammenbauen.</param>
/// <param name="Knapp">Teile, die dafür fehlen.</param>
internal sealed record Ruestzeile(string Komplettwerkzeug, string Bezeichnung, Ruestlage Lage, int Fehlen, decimal? Bedarf, decimal? Rest, decimal? Offen, Standgroessenart? Standgroessenart, decimal? Standgroesse, bool Gesperrt, string? Platztext, int? PlatzVorschlag, string? Bemerkung,
    IReadOnlyList<Halterzeile> Steckt, IReadOnlyList<Halterzeile> Bereit, int Montierbar, IReadOnlyList<string> Knapp);

internal sealed record Vorrichtungszeile(string Nummer, string? Bezeichnung, string? Bemerkung);

internal sealed record Abweichung(string Kennzeichen, string Statt, string Genommen, int Platz);

/// <param name="Schluessel">Wofür gerüstet wird; hält fest, welches Werkzeug hier statt eines anderen steckt.</param>
/// <param name="Hinweise">Was der Werker wissen muss, bevor er anfängt.</param>
/// <param name="Vorschlag">Zum Entladen, das beste zuerst.</param>
/// <param name="Abweichungen">Noch nicht beantwortet: nur dieses Mal oder Vorschlag an die AV.</param>
internal sealed record Ruestliste(string Schluessel, Ruestkopf? Auftrag, string Arbeitsplatz, string? ArbeitsplatzText, string? Liste, int? Versionsnummer, string? Programm, int Stueck, IReadOnlyList<string> Hinweise, int? Plaetze, int? Frei, int Fehlen, int Entladen, IReadOnlyList<Ruestzeile> Zeilen,
    IReadOnlyList<Halterzeile> Vorschlag, IReadOnlyList<Vorrichtungszeile> Vorrichtungen, IReadOnlyList<Abweichung> Abweichungen);

/// <summary>Arbeitsgang im Vorrat einer Maschine.</summary>
internal sealed record Ruestvorrat(string Code, string Beleg, string Auftrag, string Arbeitsgang, string Teil, string? Artikel, string? Index, int Stueck, DateOnly? Endtermin, string? Programm, bool Laeuft, bool Halt);

/// <param name="Vorschlagen">Aufgabe für die Arbeitsvorbereitung; sonst gilt die Abweichung nur dieses Mal.</param>
internal sealed record Abweichungsantwort(string? Schluessel, string? Arbeitsplatz, string? Liste, bool Vorschlagen);
