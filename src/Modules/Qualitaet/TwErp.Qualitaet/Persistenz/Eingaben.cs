using TwErp.Fertigung.Contracts;
using TwErp.Kernel.Listen;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Persistenz;

/// <param name="Schluessel">Vom Gerät; dieselbe Eingabe legt nur einmal an.</param>
/// <param name="Richtung">Leer = Fund im Haus; sonst entsteht die Reklamation gleich mit.</param>
/// <param name="Arbeitsgang">Mit einer Menge gehen die gutgemeldeten Stück dieses Arbeitsgangs in die Klärung.</param>
internal sealed record Meldeeingabe(Guid Schluessel, string? Fehlerart, int? Menge, string? Beschreibung, string? Fertigungsauftrag, Guid? Arbeitsgang, string? Artikel, string? Index, string? Charge,
    Reklamationsrichtung? Richtung, string? Partner, string? Partnername, string? Auftrag, string? Fremdreferenz, DateOnly? Frist);

internal sealed record Befundeingabe(int Version, string? Fehlerart, string? Beschreibung, Verursacher? Verursacher, string? Artikel, string? Index, string? Charge);

/// <param name="Menge">Leer, wenn die Menge des Befunds nicht bekannt ist.</param>
internal sealed record Entscheideingabe(Guid Schluessel, int Version, Entscheidart? Art, int? Menge, string? Grund, string? Auflage);

/// <param name="Erteilt">false = abgelehnt, dann mit Begründung.</param>
internal sealed record Freigabeeingabe(int Version, bool? Erteilt, string? Bemerkung);

internal sealed record Sperreingabe(int Version, bool Auftrag, bool Charge);

internal sealed record Sperrmengeneingabe(Guid Schluessel, int Version, Guid? Arbeitsgang, int? Menge);

/// <param name="Nummer">Vorhandene Reklamation; leer = eine neue.</param>
internal sealed record Zuordnung(Guid Schluessel, int Version, string? Nummer, Reklamationsrichtung? Richtung, string? Partner, string? Partnername);

/// <param name="KostenEuro">Zählt nur für den, der Kosten sehen darf.</param>
internal sealed record Reklamationseingabe(int Version, string? Auftrag, string? Fremdreferenz, DateOnly? Frist, string? Team, string? Ursache, string? Abschluss, decimal? KostenEuro);

internal sealed record Abschlusseingabe(int Version, bool? Berechtigt, string? Abschluss);

internal sealed record Versionseingabe(int Version);

/// <param name="PruefenAm">Leer = ohne Prüfung der Wirksamkeit.</param>
internal sealed record Massnahmeneingabe(int Version, Massnahmenart? Art, string? Text, Guid? Person, DateOnly? Frist, DateOnly? PruefenAm);

internal sealed record Wirksamkeitseingabe(int Version, bool? Wirksam, string? Ergebnis);

internal sealed record Fehlerartpflege(int Version, Grundart? Art, string? Bezeichnung, bool Gesperrt, bool MitBefund);

internal sealed record Einstellungseingabe(int Version, bool AlleinFreigeben, int? FristTage, int? WirksamkeitTage);

// ---- Ausgaben ----

/// <param name="Offen">Stück, über die noch niemand entschieden hat.</param>
internal sealed record Befundzeile(string Nummer, int Version, Befundherkunft Herkunft, Befundstatus Status, string Fehler, int? Menge, int Offen, string? Fertigungsauftrag, string? Arbeitsgang, string? Arbeitsplatz, string? Artikel, string? Index, string? Charge, bool Gesperrt, string? Reklamation, DateTimeOffset GemeldetAm);

internal sealed record Befundseite(IReadOnlyList<Befundzeile> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse, bool Aehnlich, IReadOnlyDictionary<string, int> Zahlen) : Listenseite<Befundzeile>(Zeilen, Treffer, Gesamt, Seite, Groesse);

internal sealed record Entscheidausgabe(Guid Id, int Nr, Entscheidart Art, Entscheidstand Stand, int? Menge, string? Grund, string? Auflage, bool OhneBuchung, string? BeantragtVon, DateTimeOffset? BeantragtAm, string? EntschiedenVon, DateTimeOffset? EntschiedenAm, bool Allein, string? Bemerkung, bool DarfErteilen);

internal sealed record Grundwahl(string Schluessel, Grundart Art, string Bezeichnung);

/// <param name="Gut">So viele gutgemeldete Stück lassen sich dort noch sperren.</param>
internal sealed record Gangwahl(Guid Id, string Nummer, string Bezeichnung, int Gut);

/// <param name="Bezeichnung">Name des Teils.</param>
/// <param name="Arbeitsgaenge">Wo sich gute Stück sperren lassen; nur wenn die Menge noch nicht bekannt ist.</param>
internal sealed record Befundausgabe(string Nummer, int Version, Befundherkunft Herkunft, Befundstatus Status, string Fehlerart, string Fehler, int? Menge, int Offen, Verursacher Verursacher, string? Beschreibung,
    string? Fertigungsauftrag, string? Arbeitsgang, string? Arbeitsplatz, string? Artikel, string? Index, string? Bezeichnung, string? Charge, string? Reklamation, bool AuftragGesperrt, bool ChargeGesperrt, DateTimeOffset GemeldetAm, string? GemeldetVon,
    IReadOnlyList<Entscheidausgabe> Entscheide, IReadOnlyList<Grundwahl> Gruende, IReadOnlyList<Gangwahl> Arbeitsgaenge, bool AlleinFreigeben)
{
    /// <summary>Was mit dem Anlegen nicht geklappt hat, obwohl der Befund steht.</summary>
    public string? Hinweis { get; init; }
}

internal sealed record Reklamationszeile(string Nummer, int Version, Reklamationsrichtung Richtung, Reklamationsstatus Status, string? Partnername, string? Artikel, string? Index, string? Fehler, DateOnly Eingang, DateOnly Frist, bool Ueberfaellig, int OffeneMassnahmen, bool? Berechtigt,
    decimal? KostenEuro);

internal sealed record Reklamationsseite(IReadOnlyList<Reklamationszeile> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse, IReadOnlyDictionary<string, int> Zahlen) : Listenseite<Reklamationszeile>(Zeilen, Treffer, Gesamt, Seite, Groesse);

/// <param name="Mir">Der angemeldete Benutzer ist verantwortlich.</param>
internal sealed record Massnahmenausgabe(int Nr, Massnahmenart Art, Massnahmenstatus Status, string Text, Guid? PersonId, string? Person, DateOnly Frist, bool Ueberfaellig, DateTimeOffset? ErledigtAm, string? ErledigtVon, DateOnly? PruefenAm, bool? Wirksam, string? Pruefergebnis, DateTimeOffset? GeprueftAm, string? GeprueftVon, bool Mir);

internal sealed record Befundkurz(string Nummer, Befundstatus Status, string Fehler, int? Menge, string? Artikel, string? Index, string? Bezeichnung, string? Charge, string? Fertigungsauftrag, string? Beschreibung);

/// <param name="Hindernisse">Was dem Abschluss als „berechtigt“ noch fehlt.</param>
internal sealed record Reklamationsausgabe(string Nummer, int Version, Reklamationsrichtung Richtung, Reklamationsstatus Status, string? Partner, string? Partnername,
    string? Auftrag, string? Fremdreferenz, DateOnly Eingang, DateOnly Frist, bool Ueberfaellig, string? Team, string? Ursache, string? Abschluss, bool? Berechtigt,
    decimal? KostenEuro, string ErstelltVon, DateTimeOffset? AbgeschlossenAm, string? AbgeschlossenVon, Guid? Dokument, int? Dokumentversion, int Berichtversion, DateTimeOffset? BerichtAm,
    IReadOnlyList<Befundkurz> Befunde, IReadOnlyList<Massnahmenausgabe> Massnahmen, IReadOnlyList<string> Hindernisse, int WirksamkeitTage);

internal sealed record Massnahmenzeile(string Reklamation, int Nr, Massnahmenart Art, Massnahmenstatus Status, string Text, string? Person, DateOnly Frist, DateOnly? PruefenAm, bool Ueberfaellig);

/// <param name="AbWerk">Kommt aus der Fertigung oder ist mitgeliefert; der Schlüssel bleibt.</param>
internal sealed record Fehlerartzeile(string Schluessel, Grundart Art, string Bezeichnung, bool Gesperrt, bool MitBefund, bool AbWerk, int Version);

internal sealed record Einstellungsausgabe(int Version, bool AlleinFreigeben, int FristTage, int WirksamkeitTage);

internal sealed record Personenwahl(Guid Id, string Name);

/// <summary>Was die Erfassung aus einem Fertigungsauftrag vorbelegt.</summary>
internal sealed record Auftragsvorschlag(string Nummer, string? Artikel, string? Index, string Bezeichnung, IReadOnlyList<Gangwahl> Arbeitsgaenge);
