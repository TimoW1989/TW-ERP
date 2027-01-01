using System.Text.Json.Serialization;
using TwErp.Kernel.Listen;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

// ---- Komponente ----

/// <param name="Zahl">Bei Zahlenmerkmalen; sonst <paramref name="Text"/>.</param>
internal sealed record Merkmalwert(string Kuerzel, decimal? Zahl, string? Text);

/// <param name="Partner">Partnernummer des Lieferanten; null = nicht angegeben, leer = nur Text.</param>
/// <param name="Bestand">Nur beim Anlegen: gleich als neu eingebucht an <paramref name="LagerortId"/>.</param>
internal sealed record Komponenteneingabe(int Version, string? Bezeichnung, string? Klasse, IReadOnlyList<Merkmalwert>? Merkmale, string? Schneidstoff, int? Schneiden, string? Hersteller, string? Bestellnummer, string? Lieferant, string? Partner, decimal? PreisEuro,
    int? Packung, decimal? Standgroesse, decimal? StandgroesseNachSchliff, int? HoechsteNachschliffe, int? Meldebestand, int? Hoechstbestand, int? Bestellmenge, int? LieferzeitTage, string? Bemerkung, bool Gesperrt, int? Bestand = null, Guid? LagerortId = null);

internal sealed record Bestandszeile(Guid LagerortId, string Lagerort, Bestandszustand Zustand, int Menge);

/// <param name="Nachbestellen">Bestand samt Bestelltem hat den Meldebestand erreicht.</param>
internal sealed record Komponentenzeile(string Nummer, int Version, string Bezeichnung, string Klasse, string? Kurztext, string? Hersteller, string? Bestellnummer, int BestandNeu, int? Meldebestand, int Bestellt, bool Nachbestellen, bool Gesperrt, IReadOnlyList<Bestandszeile> Bestand);

/// <summary>Treffer der Liste; <c>Aehnlich</c>: nichts passte genau, gezeigt sind ähnliche.</summary>
internal sealed record Komponentenseite(IReadOnlyList<Komponentenzeile> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse, bool Aehnlich, IReadOnlyDictionary<string, int> Zahlen) : Listenseite<Komponentenzeile>(Zeilen, Treffer, Gesamt, Seite, Groesse);

/// <summary>Rechnung hinter dem vorgeschlagenen Meldebestand, damit sie nachvollziehbar ist.</summary>
internal sealed record Meldebestandvorschlag(int Meldebestand, int Verbrauch, int Arbeitstage, int LieferzeitTage, int SicherheitTage);

/// <param name="StandgroesseKlasse">Gilt, solange an der Komponente keine eigene steht.</param>
/// <param name="KlasseAbWerk">Die Standgröße der Klasse ist ein mitgelieferter Richtwert.</param>
/// <param name="Verwendung">Komplettwerkzeuge, in denen sie steckt.</param>
internal sealed record Komponentenausgabe(string Nummer, int Version, string Bezeichnung, string Klasse, string KlasseText, Werkzeugart Art, string? Kurztext, IReadOnlyList<Merkmalwert> Merkmale, string? Schneidstoff, int? Schneiden, string? Hersteller, string? Bestellnummer,
    string? Lieferant, string? Partner, decimal? PreisEuro, int Packung, Standgroessenart? Standgroessenart, decimal? Standgroesse, decimal? StandgroesseKlasse, bool KlasseAbWerk, decimal? StandgroesseNachSchliff, int? HoechsteNachschliffe, int? Meldebestand,
    int? Hoechstbestand, int? Bestellmenge, int? LieferzeitTage, string? Bemerkung, bool Gesperrt, int BestandNeu, int Bestellt, DateOnly? BestelltAm, int Bestellvorschlag, Meldebestandvorschlag? MeldebestandVorschlag, IReadOnlyList<Bestandszeile> Bestand,
    IReadOnlyList<Typverweis> Verwendung);

internal sealed record Typverweis(string Nummer, string Bezeichnung);

/// <param name="Schluessel">Vom Gerät vergeben, damit ein zweites Senden nicht doppelt bucht.</param>
/// <param name="Bezug">Wofür; das Modul kennt den Beleg nicht.</param>
internal sealed record Buchungseingabe(Guid? Schluessel, Buchungsart? Art, int? Menge, Guid? VonLagerortId, Bestandszustand? VonZustand, Guid? NachLagerortId, Bestandszustand? NachZustand, string? Bemerkung, Bezugseingabe? Bezug = null);

/// <param name="TrotzEnde">Der Arbeitsgang ist beendet und die Buchung gehört trotzdem dazu.</param>
internal sealed record Bezugseingabe(string? Modul, string? Objektart, string? Schluessel, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool TrotzEnde = false);

internal sealed record Ruecknahme(Guid? Schluessel);

/// <param name="Person">Nur für eigene Buchungen und für den, der korrigieren darf.</param>
/// <param name="Zuruecknehmbar">Der Benutzer darf sie zurücknehmen und es ist noch nicht geschehen.</param>
internal sealed record Buchungszeile(Guid Id, Buchungsart Art, string ArtText, int Menge, string? Von, Bestandszustand? VonZustand, string? Nach, Bestandszustand? NachZustand, string? Bemerkung, DateTimeOffset Zeit, string? Person, bool Zurueckgenommen, bool IstRuecknahme,
    bool Zuruecknehmbar, Bezugsanzeige? Bezug);

// ---- Einlesen ----

/// <param name="Spalten">Feld je Spalte, wenn der Benutzer umgeordnet hat.</param>
/// <param name="Klasse">Gilt für Zeilen ohne eigene Klasse.</param>
/// <param name="Klassen">Antworten auf die <see cref="Klassenfrage"/>n: Schlüssel der Klasse je Text.</param>
internal sealed record Einleseeingabe(string? Text, IReadOnlyList<string>? Spalten, bool? MitKopf, string? Klasse, bool FehlerAuslassen, IReadOnlyDictionary<string, string>? Klassen = null);

/// <summary>Ein Text der Spalte „Klasse“, der nicht eindeutig ist oder unbekannt.</summary>
/// <param name="Vorschlaege">Schlüssel der Klassen, die gemeint sein können.</param>
internal sealed record Klassenfrage(string Text, IReadOnlyList<string> Vorschlaege);

/// <param name="Vorhanden">Diese Komponente gibt es schon; die Zeile wird übersprungen.</param>
internal sealed record Vorschauzeile(int Zeile, string? Bezeichnung, string? Klasse, string? Kurztext, string? Hersteller, string? Bestellnummer, string? Lieferant, decimal? PreisEuro, int? Bestand, string? Lagerort, string? Vorhanden, IReadOnlyList<string> Fehler);

internal sealed record Einlesefeld(string Feld, string Text);

internal sealed record Einlesevorschau(string Trennung, bool MitKopf, IReadOnlyList<Einlesespalte> Spalten, IReadOnlyList<Einlesefeld> Felder, IReadOnlyList<string> Hinweise, IReadOnlyList<Klassenfrage> Klassenfragen, IReadOnlyList<Vorschauzeile> Zeilen);

internal sealed record Einleseergebnis(IReadOnlyList<string> Nummern, int Uebersprungen, int Ausgelassen);

// ---- Komplettwerkzeug ----

internal sealed record Stuecklisteneingabe(string? Komponente, int? Menge);

internal sealed record Schnittwerteingabe(string? Gruppe, decimal? Vc, decimal? Vorschub);

internal sealed record Komplettwerkzeugeingabe(int Version, string? Bezeichnung, string? Klasse, decimal? LaengeMm, decimal? LaengeToleranzMm, decimal? DurchmesserMm, decimal? DurchmesserToleranzMm, decimal? AuskraglaengeMm, decimal? AuskraglaengeToleranzMm,
    int? Schneiden, decimal? Standgroesse, string? Aufnahme, string? Bemerkung, bool Gesperrt, IReadOnlyList<Stuecklisteneingabe>? Stueckliste, IReadOnlyList<string>? Maschinen, IReadOnlyList<Schnittwerteingabe>? Schnittwerte);

internal sealed record Komplettwerkzeugzeile(string Nummer, int Version, string Bezeichnung, string Klasse, decimal? DurchmesserMm, decimal? LaengeMm, string? Aufnahme, int Teile, bool Gesperrt);

/// <param name="Orte">Wo die Komponente neu oder gebraucht liegt.</param>
internal sealed record Stuecklistenzeile(string Komponente, string Bezeichnung, string? Kurztext, int Menge, bool Schneidet, bool Gesperrt, int BestandNeu, IReadOnlyList<Bestandszeile> Orte);

internal sealed record Schnittwertzeile(string Gruppe, string GruppeText, decimal? Vc, decimal? Vorschub);

internal sealed record Maschinenzeile(string Arbeitsplatz, string? Bezeichnung);

internal sealed record Komplettwerkzeugausgabe(string Nummer, int Version, string Bezeichnung, string Klasse, string KlasseText, Werkzeugart Art, decimal? LaengeMm, decimal? LaengeToleranzMm, decimal? DurchmesserMm, decimal? DurchmesserToleranzMm, decimal? AuskraglaengeMm,
    decimal? AuskraglaengeToleranzMm, int? Schneiden, Standgroessenart? Standgroessenart, decimal? Standgroesse, decimal? StandgroesseKlasse, bool KlasseAbWerk, string? Aufnahme, string? Bemerkung, bool Gesperrt, IReadOnlyList<Stuecklistenzeile> Stueckliste,
    IReadOnlyList<Maschinenzeile> Maschinen, IReadOnlyList<Schnittwertzeile> Schnittwerte, IReadOnlyList<string> Verwendung);

// ---- Werkzeugliste ----

internal sealed record Listenzeileneingabe(string? Platz, string? Komplettwerkzeug, string? Betriebsmittel, decimal? EingriffJeTeil, string? Bemerkung);

/// <param name="Version">Stand der Listenversion.</param>
internal sealed record Listeneingabe(int Version, string? Arbeitsplatz, string? Programm, string? Bezeichnung, string? Artikel, string? Index, string? Arbeitsgang, IReadOnlyList<Listenzeileneingabe>? Zeilen);

internal sealed record Standeingabe(int Version);

internal sealed record Sperreingabe(int Version, bool Gesperrt);

/// <param name="Versionsnummer">Neueste Version.</param>
/// <param name="FreigegebeneVersion">Zuletzt freigegebene; null = noch keine.</param>
internal sealed record Listenkopfzeile(string Nummer, string Arbeitsplatz, string Programm, string? Bezeichnung, string? Artikel, string? Index, string? Arbeitsgang, int Versionsnummer, Listenstatus Status, int? FreigegebeneVersion, int Werkzeuge, bool Gesperrt);

/// <param name="Bedarf">Eingriff je Teil × gefragte Stückzahl; null ohne Stückzahl oder Eingriff.</param>
/// <param name="Anzahl">Gleiche Werkzeuge für diese Stückzahl, wenn jedes neu anfängt.</param>
internal sealed record Listenzeile(int Zeile, string? Platz, string? Komplettwerkzeug, string? Betriebsmittel, string? Bezeichnung, decimal? EingriffJeTeil, Standgroessenart? Standgroessenart, decimal? Standgroesse, string? Bemerkung, bool Gesperrt, decimal? Bedarf, int? Anzahl);

internal sealed record Versionsverweis(int Versionsnummer, Listenstatus Status, string? FreigegebenVon, DateTimeOffset? FreigegebenAm);

/// <param name="Kopfversion">Stand der Liste selbst, für das Sperren.</param>
internal sealed record Listenausgabe(string Nummer, int Kopfversion, string Arbeitsplatz, string? ArbeitsplatzText, string Programm, bool Gesperrt, int Versionsnummer, int Version, Listenstatus Status, string? Bezeichnung, string? Artikel, string? Index, string? Arbeitsgang,
    string? FreigegebenVon, DateTimeOffset? FreigegebenAm, bool SchonFreigegeben, IReadOnlyList<Listenzeile> Zeilen, IReadOnlyList<Versionsverweis> Versionen, IReadOnlyList<Werkzeuglistenverwendung> Verwendung);

// ---- Nachbestellen ----

/// <param name="Bestellt">Schon als bestellt gemerkt; dann ist <paramref name="Vorschlag"/> 0.</param>
/// <param name="WertEuro">Preis je Stück × Vorschlag.</param>
internal sealed record Vorschlagszeile(string Nummer, int Version, string Bezeichnung, string? Kurztext, string? Hersteller, string? Bestellnummer, string? Lieferant, string? Partner, int BestandNeu, int Meldebestand, int Packung, int Vorschlag, int Bestellt, DateOnly? BestelltAm,
    decimal? PreisEuro, decimal? WertEuro);

/// <param name="Menge">Insgesamt bestellt und noch nicht da; 0 nimmt es zurück.</param>
/// <param name="Bisher">Was der Benutzer als schon bestellt gesehen hat.</param>
internal sealed record Bestellposition(string? Nummer, int? Menge, int? Bisher);

internal sealed record Bestelleingabe(IReadOnlyList<Bestellposition>? Positionen);

// ---- Klassen, Lagerorte, Einstellung ----

/// <param name="Version">0, solange die Klasse dem Katalog ab Werk entspricht oder neu ist.</param>
internal sealed record Klasseneingabe(int Version, string? Bezeichnung, Werkzeugart? Art, Standgroessenart? Standgroessenart, decimal? Standgroesse, IReadOnlyList<Merkmal>? Merkmale, bool Gesperrt);

internal sealed record Klassenzeile(string Schluessel, int Version, bool AbWerk, string Bezeichnung, Werkzeugart Art, Standgroessenart? Standgroessenart, decimal? Standgroesse, bool StandgroesseAbWerk, IReadOnlyList<Merkmal> Merkmale, bool Gesperrt);

/// <param name="Anzahl">Beim Anlegen: so viele mit laufender Nummer, z. B. Fach 1 bis Fach 12.</param>
internal sealed record Lagerorteingabe(int Version, Guid? ElternId, Lagerortart? Art, string? Bezeichnung, string? Arbeitsplatz, bool Gesperrt, int? Anzahl = null);

/// <param name="Stueck">Was gerade dort liegt, ohne die Ebenen darunter.</param>
internal sealed record Lagerortzeile(Guid Id, int Version, Guid? ElternId, Lagerortart Art, string Bezeichnung, string Pfad, string? Arbeitsplatz, bool Gesperrt, int Stueck);

internal sealed record Einstellungseingabe(int Version, int? VerbrauchTage, int? LieferzeitTage, int? SicherheitTage);

internal sealed record Einstellungsausgabe(int Version, int VerbrauchTage, int LieferzeitTage, int SicherheitTage);
