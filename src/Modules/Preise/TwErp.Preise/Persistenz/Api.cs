using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

// Ein- und Ausgaben der API unter /api/preise. Eingaben sind nullable, damit fehlende Felder eine Meldung am Feld bekommen.
// Version: beim Ändern die zuletzt gelesene (sonst 409).

/// <summary>Zeile einer Liste. Entweder <paramref name="Artikel"/> (mit <paramref name="Index"/>) oder <paramref name="Werkstoff"/> und <paramref name="Form"/>.</summary>
/// <param name="Id">Vorhandene Zeile; fehlt bei neuen. Die Reihenfolge der Eingabe ist die der Liste.</param>
internal sealed record PreiszeileEingabe(Guid? Id = null, string? Artikel = null, string? Index = null, string? Werkstoff = null, string? Sorte = null, string? Form = null, string? Farbe = null,
    string? Oberflaeche = null, decimal? DickeVon = null, decimal? DickeBis = null, string? Basis = null, decimal? Preismenge = null, IReadOnlyList<Staffelstufe>? Staffel = null, string? Bemerkung = null);

/// <param name="Kunde">Partnernummer; leer = Standardliste. Gilt nur beim Anlegen, danach steht die Geltung fest.</param>
/// <param name="Waehrung">Ohne Angabe die des Kunden, sonst EUR.</param>
internal sealed record PreislisteEingabe(string? Bezeichnung = null, string? Kunde = null, string? Waehrung = null, DateOnly? GueltigAb = null, DateOnly? GueltigBis = null, string? Bemerkung = null,
    IReadOnlyList<PreiszeileEingabe>? Zeilen = null, int Version = 0);

internal sealed record Versionseingabe(int Version, string? Grund = null);

/// <summary>Zeile der Übersicht (VK12, VK13): eine Version.</summary>
internal sealed record PreislisteZeile(Guid Id, string Nummer, int Versionsnummer, string Bezeichnung, string? Kunde, string? Kundenname, string Waehrung, DateOnly GueltigAb, DateOnly? GueltigBis,
    Listenstand Stand, int Zeilen, DateTimeOffset GeaendertAm);

/// <param name="ArtikelBezeichnung">Aus dem Artikelstamm; null ohne Artikel oder wenn es ihn nicht mehr gibt.</param>
internal sealed record PreiszeileAusgabe(Guid Id, int Nr, string? Artikel, string? Index, string? ArtikelBezeichnung, string? Werkstoff, string? Sorte, string? Form, string? Farbe, string? Oberflaeche,
    decimal? DickeVon, decimal? DickeBis, string Basis, decimal Preismenge, IReadOnlyList<Staffelstufe> Staffel, string? Bemerkung);

/// <summary>Version in der Übersicht am Beleg.</summary>
internal sealed record VersionKurz(int Versionsnummer, Listenstand Stand, DateOnly GueltigAb, DateOnly? GueltigBis, string? FreigegebenVon, DateTimeOffset? FreigegebenAm, string? Rueckzugsgrund);

/// <param name="Ueberschneidungen">Andere freigegebene Listen gleicher Geltung im selben Zeitraum, z. B. „500004/1 ab 01.03.2027“; die mit dem späteren Beginn gewinnt.</param>
/// <param name="FreigabeDurchAndere">Einstellung des Mandanten; der angemeldete Benutzer hat diese Version bearbeitet und darf sie deshalb nicht freigeben.</param>
internal sealed record PreislisteAusgabe(Guid Id, string Nummer, int Versionsnummer, string Bezeichnung, string? Kunde, string? Kundenname, string Waehrung, DateOnly GueltigAb, DateOnly? GueltigBis,
    Listenstand Stand, string? Bemerkung, string ErstelltVon, string? FreigegebenVon, DateTimeOffset? FreigegebenAm, string? Rueckzugsgrund, IReadOnlyList<PreiszeileAusgabe> Zeilen,
    IReadOnlyList<VersionKurz> Versionen, IReadOnlyList<string> Ueberschneidungen, bool FreigabeDurchAndere, DateTimeOffset GeaendertAm, int Version);

/// <param name="Stichtag">Ohne Angabe heute.</param>
internal sealed record Auskunftseingabe(string? Artikel = null, string? Index = null, string? Kunde = null, decimal? Menge = null, string? Einheit = null, DateOnly? Stichtag = null, decimal? Preismenge = null);

internal sealed record EinstellungEingabe(Ablaufverhalten? AbgelaufenesKundenblatt = null, bool? FreigabeDurchAndere = null, string? Basisvorgabe = null, int Version = 0);

/// <param name="Version">0, solange die Vorgaben ab Werk gelten.</param>
internal sealed record EinstellungAusgabe(Ablaufverhalten AbgelaufenesKundenblatt, bool FreigabeDurchAndere, string Basisvorgabe, int Version);
