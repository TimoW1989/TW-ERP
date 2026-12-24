using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

// Ein- und Ausgaben der API unter /api/partner. Eingaben sind nullable, damit fehlende Felder eine Meldung am Feld bekommen.
// Version: beim Ändern die zuletzt gelesene (sonst 409).

/// <summary>
/// Neuer Partner. Pflicht ist nur der Name; „12345 Musterstadt“ im Ort wird getrennt. Mit <paramref name="Ansprechpartner"/> gehören Telefon
/// und E-Mail der Person, sonst der Firma.
/// </summary>
/// <param name="Rollen">Ohne Angabe Kunde (Interessent).</param>
/// <param name="Dublettengrund">Pflicht, wenn es die USt-IdNr. schon gibt.</param>
internal sealed record PartnerAnlage(string? Name, IReadOnlyList<Partnerrolle>? Rollen = null, string? Name2 = null, string? Land = null, string? Strasse = null, string? Plz = null, string? Ort = null,
    string? Telefon = null, string? EMail = null, string? Ansprechpartner = null, string? UstIdNr = null, string? Dublettengrund = null);

/// <param name="MindestauftragswertEuro">Nur Kunde; null = Standard des Mandanten, 0 = keiner.</param>
internal sealed record RolleEingabe(Partnerrolle Rolle, string? Zahlungsbedingung = null, string? Lieferbedingung = null, string? Versandart = null, string? Regelspediteur = null,
    string? UnsereKundennummer = null, decimal? MindestbestellwertEuro = null, int? RegelLieferzeitTage = null, IReadOnlyList<string>? Verfahren = null,
    decimal? MindestauftragswertEuro = null);

/// <param name="Sprache">null = Sprache des Landes.</param>
/// <param name="Steuerfall">null = Vorschlag aus Land und USt-IdNr.</param>
/// <param name="Rollen">Alle Rollen des Partners; eine fehlende entfällt.</param>
internal sealed record PartnerEingabe(string? Name, string? Name2, string? Kurzname, string? Land, string? Sprache, string? Waehrung, Guid? BetreuerId, string? Telefon, string? EMail,
    string? UstIdNr, string? Steuernummer, Steuerfall? Steuerfall, string? Debitorennummer, string? Kreditorennummer, string? Bemerkung, string? Dublettengrund,
    IReadOnlyList<RolleEingabe>? Rollen, int Version = 0);

internal sealed record RolleKurz(Partnerrolle Rolle, Rollenstatus Status);

/// <summary>Zeile der Partnerliste.</summary>
/// <param name="Telefon">Zentrale, sonst der erste aktive Ansprechpartner.</param>
internal sealed record PartnerZeile(Guid Id, string Nummer, string Name, string? Name2, string Kurzname, string? Plz, string? Ort, string Land, string? Telefon,
    IReadOnlyList<RolleKurz> Rollen, IReadOnlyList<Sperrart> Sperren, string? Betreuer, DateTimeOffset GeaendertAm)
{
    /// <summary>Warum der Stammsatz gesperrt ist; null ohne Stammsatzsperre, ohne Feldrecht Konditionen fehlt das Feld.</summary>
    public string? Sperrgrund { get; init; }

    /// <summary>Die getippte Zahl steht nur in Telefon oder Buchungsnummer: anzeigen, aber nicht ungesehen übernehmen.</summary>
    public bool NurVorschlag { get; init; }
}

/// <param name="MindestauftragswertEuro">Eigener Wert des Kunden; null = es gilt der Standard (<see cref="PartnerAusgabe"/>).</param>
/// <param name="Fehlt">Was für den Status „aktiv“ noch fehlt; leer, wenn die Rolle aktiv ist oder werden kann.</param>
internal sealed record RolleAusgabe(Partnerrolle Rolle, Rollenstatus Status, string? Zahlungsbedingung, string? Lieferbedingung, string? Versandart, string? Regelspediteur,
    string? UnsereKundennummer, decimal? MindestbestellwertEuro, int? RegelLieferzeitTage, IReadOnlyList<string> Verfahren, decimal? MindestauftragswertEuro, IReadOnlyList<string> Fehlt);

internal sealed record AdresseEingabe(Adressart? Art, string? Bezeichnung, string? Empfaenger, string? Strasse, string? Zusatz, string? Plz, string? Ort, string? Land,
    string? Anlieferzeiten = null, string? Fahrerhinweis = null, string? RechnungsEMail = null, string? ERechnungKennung = null, bool Vorgabe = false, bool NichtMehrVerwenden = false, int Version = 0);

internal sealed record AdresseAusgabe(Guid Id, int Nummer, Adressart Art, string? Bezeichnung, string? Empfaenger, string? Strasse, string? Zusatz, string? Plz, string? Ort, string Land,
    string? Anlieferzeiten, string? Fahrerhinweis, string? RechnungsEMail, string? ERechnungKennung, bool Vorgabe, bool NichtMehrVerwenden, int Version);

internal sealed record AnsprechpartnerEingabe(string? Name, IReadOnlyList<Kontaktaufgabe>? Aufgaben, string? Telefon, string? Mobil, string? EMail, string? Sprache = null, int? Adresse = null,
    IReadOnlyList<Empfangsbeleg>? VorgabeFuer = null, string? Bemerkung = null, bool Inaktiv = false, int Version = 0);

internal sealed record AnsprechpartnerAusgabe(Guid Id, int Nummer, string Name, IReadOnlyList<Kontaktaufgabe> Aufgaben, string? Telefon, string? Mobil, string? EMail, string? Sprache, int? Adresse,
    IReadOnlyList<Empfangsbeleg> VorgabeFuer, string? Bemerkung, bool Inaktiv, DateTimeOffset? AnonymisiertAm, int Version);

/// <param name="Bis">Letzter Tag; null = unbefristet.</param>
/// <param name="ErsetztDurch">Nur bei der Stammsatzsperre: Nummer des Nachfolgers.</param>
internal sealed record SperreEingabe(Sperrart? Art, Sperrgrundart? Sperrgrund, string? Sperrtext = null, DateOnly? Bis = null, string? ErsetztDurch = null);

internal sealed record SperreAusgabe(Guid Id, Sperrart Art, string ArtText, string Sperrgrund, string? Sperrtext, DateOnly? Bis, bool Wirksam, DateTimeOffset GesetztAm, string GesetztVon, int Version);

/// <summary>Begründete Aktion auf eine gelesene Version (aufheben, entfernen).</summary>
internal sealed record Grundeingabe(string? Grund, int Version = 0);

internal sealed record Versionseingabe(int Version = 0);

/// <param name="Lieferadresse">Nur für diese Adresse; höchstens eines von Adresse und Artikel.</param>
/// <param name="GueltigAb">null = heute.</param>
internal sealed record VorgabeEingabe(Vorgabeart? Art, string? Wert, string? Zusatz = null, int? Lieferadresse = null, string? Artikel = null, DateOnly? GueltigAb = null, string? Quelle = null, int Version = 0);

/// <param name="Herkunft">Geltung in Klartext.</param>
/// <param name="Vorschlag">Folgerung aus der Vorgabe, die ein Mensch umsetzt (z. B. Artikel chargenpflichtig machen), sonst null.</param>
internal sealed record VorgabeAusgabe(Guid Id, Vorgabeart Art, string ArtText, string Wert, string WertText, string? Zusatz, int? Lieferadresse, string? Artikel, Vorgabegeltung Geltung, string Herkunft,
    DateOnly GueltigAb, string? Quelle, bool Automatisch, string Pruefpunkt, string? Vorschlag, string GeaendertVon, DateTimeOffset GeaendertAm, int Version);

/// <param name="MindestauftragswertStandardEuro">Gilt für Kunden ohne eigenen Wert.</param>
internal sealed record PartnerAusgabe(Guid Id, string Nummer, string Name, string? Name2, string Kurzname, string Land, string? Sprache, string SpracheWirksam, string Waehrung, Guid? BetreuerId,
    string? Betreuer, string? Telefon, string? EMail, string? UstIdNr, string? Steuernummer, Steuerfall? Steuerfall, Steuerfall? SteuerfallWirksam, string? Debitorennummer, string? Kreditorennummer,
    string? Bemerkung, string? Dublettengrund, string? ErsetztDurch, IReadOnlyList<RolleAusgabe> Rollen, IReadOnlyList<AdresseAusgabe> Adressen, IReadOnlyList<AnsprechpartnerAusgabe> Ansprechpartner,
    IReadOnlyList<SperreAusgabe> Sperren, IReadOnlyList<Vorhabenbefund> Wirkungen, IReadOnlyList<VorgabeAusgabe> Vorgaben, decimal MindestauftragswertStandardEuro, DateTimeOffset ErstelltAm, DateTimeOffset GeaendertAm, int Version);

/// <summary>Angaben für den Dublettenhinweis während der Eingabe.</summary>
/// <param name="Ohne">Eigener Satz beim Ändern.</param>
internal sealed record Dublettenanfrage(string? Name, string? Plz = null, string? Ort = null, string? Land = null, string? UstIdNr = null, string? EMail = null, string? Telefon = null, Guid? Ohne = null);

internal sealed record Dublettentreffer(string Nummer, string Name, string? Plz, string? Ort, IReadOnlyList<RolleKurz> Rollen, bool Gesperrt, Dublettenstufe Stufe, IReadOnlyList<string> Gruende);

internal sealed record EinstellungEingabe(decimal? MindestauftragswertEuro, int Version = 0);

internal sealed record EinstellungAusgabe(decimal MindestauftragswertEuro, int Version);

internal sealed record BedingungEingabe(string? Art, string? Schluessel, string? Bezeichnung, int? TageNetto = null, decimal? SkontoProzent = null, int? SkontoTage = null, string? Ort = null,
    string? Belegtext = null, string? BelegtextEn = null, bool Vorgabe = false, bool Gesperrt = false, int Version = 0);

internal sealed record BedingungAusgabe(Guid Id, string Art, string Schluessel, string Bezeichnung, int? TageNetto, decimal? SkontoProzent, int? SkontoTage, string? Ort, string? Belegtext,
    string? BelegtextEn, bool Vorgabe, bool Gesperrt, int Verwendet, int Version);

/// <param name="Art">Ersetzt, Sperre oder Rezyklat.</param>
/// <param name="Warnung">Etwas ist gesperrt oder unzulässig; sonst nur zur Kenntnis.</param>
internal sealed record Partnerhinweis(string Art, bool Warnung, string Text);

/// <summary>Was an einem Beleg des Kunden zu beachten ist.</summary>
internal sealed record Partnerhinweise(string Nummer, string Name, string Kurzname, IReadOnlyList<Partnerhinweis> Meldungen);

internal sealed record Auswahl(string Wert, string Text);
