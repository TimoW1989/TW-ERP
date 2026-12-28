using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

// Ein- und Ausgaben der API unter /api/preise. Eingaben sind nullable, damit fehlende Felder eine Meldung am Feld bekommen.
// Version: beim Ändern die zuletzt gelesene (sonst 409).

/// <summary>Zeile einer Liste. Entweder <paramref name="Artikel"/> (mit <paramref name="Index"/>) oder <paramref name="Werkstoff"/> und <paramref name="Form"/>.</summary>
/// <param name="Id">Vorhandene Zeile; fehlt bei neuen. Die Reihenfolge der Eingabe ist die der Liste.</param>
internal sealed record PreiszeileEingabe(Guid? Id = null, string? Artikel = null, string? Index = null, string? Werkstoff = null, string? Sorte = null, string? Form = null, string? Farbe = null,
    string? Oberflaeche = null, decimal? DickeVon = null, decimal? DickeBis = null, string? Basis = null, decimal? Preismenge = null, IReadOnlyList<Staffelstufe>? Staffel = null, string? Bemerkung = null,
    decimal? Mindestpreis = null);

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
    decimal? DickeVon, decimal? DickeBis, string Basis, decimal Preismenge, IReadOnlyList<Staffelstufe> Staffel, string? Bemerkung, decimal? Mindestpreis);

/// <summary>Version in der Übersicht am Beleg.</summary>
internal sealed record VersionKurz(int Versionsnummer, Listenstand Stand, DateOnly GueltigAb, DateOnly? GueltigBis, string? FreigegebenVon, DateTimeOffset? FreigegebenAm, string? Rueckzugsgrund);

/// <param name="Ueberschneidungen">Andere freigegebene Listen gleicher Geltung im selben Zeitraum, z. B. „500004/1 ab 01.03.2027“; die mit dem späteren Beginn gewinnt.</param>
/// <param name="FreigabeDurchAndere">Der angemeldete Benutzer hat diese Version bearbeitet und darf sie deshalb nicht freigeben: wegen der Einstellung des Mandanten oder weil eine Zeile zu weit unter dem Standardpreis liegt.</param>
/// <param name="Freigabegrund">Warum er nicht darf; null, wenn er darf.</param>
internal sealed record PreislisteAusgabe(Guid Id, string Nummer, int Versionsnummer, string Bezeichnung, string? Kunde, string? Kundenname, string Waehrung, DateOnly GueltigAb, DateOnly? GueltigBis,
    Listenstand Stand, string? Bemerkung, string ErstelltVon, string? FreigegebenVon, DateTimeOffset? FreigegebenAm, string? Rueckzugsgrund, IReadOnlyList<PreiszeileAusgabe> Zeilen,
    IReadOnlyList<VersionKurz> Versionen, IReadOnlyList<string> Ueberschneidungen, bool FreigabeDurchAndere, string? Freigabegrund, DateTimeOffset GeaendertAm, int Version);

/// <summary>Zuschnitt nach Maß; <see cref="Zuschnittanfrage"/> mit fehlbaren Feldern.</summary>
internal sealed record Zuschnitteingabe(decimal? LaengeMm = null, decimal? BreiteMm = null, decimal? StaerkeMm = null, decimal? AusgangsdickeMm = null, int? TeileJeZuschnitt = null, string? Werkstoff = null,
    string? Sorte = null, string? Farbe = null, string? Oberflaeche = null, decimal? DickentoleranzMm = null, string? Kante = null, decimal? DickentoleranzMinusMm = null, string? Rezyklat = null);

/// <param name="Stichtag">Ohne Angabe heute.</param>
/// <param name="Zuschnitt">Dann ist <paramref name="Artikel"/> die Platte oder leer.</param>
internal sealed record Auskunftseingabe(string? Artikel = null, string? Index = null, string? Kunde = null, decimal? Menge = null, string? Einheit = null, DateOnly? Stichtag = null, decimal? Preismenge = null,
    Zuschnitteingabe? Zuschnitt = null);

/// <summary>Preis und, was dazukäme, wenn diese Position ein Auftrag für sich wäre.</summary>
/// <param name="Beleg">null ohne Preis.</param>
/// <param name="Vorschlag">Platte, die eine unerfüllte Vorgabe „Neuware“ oder „Regenerat“ erfüllt.</param>
internal sealed record Auskunftsausgabe(Preisangabe? Preis, string? KeinPreis, IReadOnlyList<Preishinweis> Hinweise, IReadOnlyList<Preisschritt> Rechenweg, Zuschnittangabe? Zuschnitt, Belegregeln? Beleg,
    Zuschnittware? Ware, Plattenvorschlag? Vorschlag);

/// <summary>Zuschlagsregel. Ohne <paramref name="Werkstoff"/> gilt sie für jedes Material, ohne <paramref name="Kunde"/> für alle Kunden.</summary>
internal sealed record RegelEingabe(Zuschlagsart? Art = null, Zuschlagsbezug? Bezug = null, decimal? Wert = null, string? Kunde = null, string? Werkstoff = null, string? Sorte = null, string? Form = null,
    string? Farbe = null, string? Oberflaeche = null, decimal? DickeVon = null, decimal? DickeBis = null, DateOnly? GueltigAb = null, DateOnly? GueltigBis = null, bool? ImBeleg = null, string? Belegtext = null,
    string? Bemerkung = null, int Version = 0);

internal sealed record RegelAusgabe(Guid Id, Zuschlagsart Art, Zuschlagsbezug Bezug, decimal Wert, string? Kunde, string? Kundenname, string? Werkstoff, string? Sorte, string? Form, string? Farbe,
    string? Oberflaeche, decimal? DickeVon, decimal? DickeBis, DateOnly GueltigAb, DateOnly? GueltigBis, bool ImBeleg, string? Belegtext, string? Bemerkung, DateTimeOffset GeaendertAm, int Version);

internal sealed record EinstellungEingabe(Ablaufverhalten? AbgelaufenesKundenblatt = null, bool? FreigabeDurchAndere = null, string? Basisvorgabe = null, Rundungsstufe? Rundung = null,
    Mindermengenart? Mindermenge = null, decimal? Mindermengenpauschale = null, int? VorwarnzeitTage = null, decimal? FreigabeProzent = null, int Version = 0);

/// <param name="VorwarnzeitTage">So viele Tage vor dem Ende eines Preisblatts entsteht die Aufgabe.</param>
/// <param name="FreigabeProzent">So weit darf ein vereinbarter Preis oder ein selbst freigegebenes Blatt unter dem Standardpreis liegen; 100 schaltet die Prüfung ab.</param>
/// <param name="Version">0, solange die Vorgaben ab Werk gelten.</param>
internal sealed record EinstellungAusgabe(Ablaufverhalten AbgelaufenesKundenblatt, bool FreigabeDurchAndere, string Basisvorgabe, Rundungsstufe Rundung, Mindermengenart Mindermenge,
    decimal? Mindermengenpauschale, int VorwarnzeitTage, decimal FreigabeProzent, int Version);
