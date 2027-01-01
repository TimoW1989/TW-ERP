using TwErp.Kernel.Listen;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <param name="An">Wer es bekommt; leer = der angemeldete Benutzer.</param>
internal sealed record Ausleiheingabe(string? Pruefmittel, string? An, string? Arbeitsplatz);

/// <param name="Ausgabe">Die Ausgabe, die der Benutzer gesehen hat: So nimmt niemand zurück, was inzwischen ein anderer bekommen hat.</param>
internal sealed record Rueckgabeeingabe(Guid? Ausgabe);

/// <param name="Hindernis">Warum es heute nicht mehr benutzt werden darf, z. B. inzwischen überfällig; nur bei offenen Ausgaben.</param>
internal sealed record Ausleihzeile(Guid Id, string Pruefmittel, string Bezeichnung, string? Seriennummer, string An, string? Arbeitsplatz, DateTimeOffset Seit, string AusgegebenVon, DateTimeOffset? ZurueckAm, string? ZurueckVon, Rueckgabeart? Rueckgabe, string? Hindernis)
{
    public static Ausleihzeile Aus(AusleiheEintrag a, PruefmittelEintrag p, DateOnly heute) => new(a.Id, p.Nummer, p.Bezeichnung, p.Seriennummer, a.An, a.Arbeitsplatz, a.Seit, a.AusgegebenVon, a.ZurueckAm, a.ZurueckVon, a.Rueckgabe,
        a.ZurueckAm is null ? Pruefmittelregeln.Hindernis(p.Stand, heute) : null);
}

/// <param name="Ich">Name des angemeldeten Benutzers.</param>
internal sealed record Ausgabeziele(string Ich, IReadOnlyList<string> Personen, IReadOnlyList<Platzwahl> Arbeitsplaetze);

internal sealed record Platzwahl(string Nummer, string Bezeichnung);

/// <param name="Nummern">Leer = Vorschlag zum Labor.</param>
internal sealed record Sendungsanlage(string? Labor, IReadOnlyList<string>? Nummern);

/// <param name="Positionen">Ganzer Inhalt der Sendung, solange sie im Haus ist; null = unverändert.</param>
internal sealed record Sendungseingabe(int Version, string? Labor, string? Anschrift, DateOnly? Ruecktermin, string? Bemerkung, IReadOnlyList<Positionseingabe>? Positionen);

internal sealed record Positionseingabe(string? Pruefmittel, Kalibrierweg? Weg, bool Justieren = true);

/// <param name="Versandtag">Leer = heute; ein früherer Tag, wenn das Paket schon weg ist.</param>
internal sealed record Versandeingabe(int Version, DateOnly? Versandtag);

/// <param name="Pruefmittel">Nur dieses; leer = alles, was noch nicht zurück ist.</param>
internal sealed record Sendungsstorno(int Version, string? Grund, string? Pruefmittel);

internal sealed record Ruecklaufeingabe(string? Pruefmittel);

/// <param name="KostenEuro">Rechnungsbetrag, gleichmäßig zu verteilen; er geht den einzelnen Beträgen vor.</param>
internal sealed record Kosteneingabe(int Version, decimal? KostenEuro, IReadOnlyList<Positionskosten>? Positionen);

internal sealed record Positionskosten(string? Pruefmittel, decimal? KostenEuro);

/// <param name="Offen">Noch unterwegs.</param>
/// <param name="OhneKalibrierung">Zurück, aber noch nicht bewertet.</param>
internal sealed record Sendungszeile(string Nummer, string? Labor, Sendungsstatus Status, DateOnly? Versandtag, DateOnly Ruecktermin, bool Ueberfaellig, int Anzahl, int Offen, int OhneKalibrierung, decimal? KostenEuro);

internal sealed record Sendungsausgabe(string Nummer, int Version, Sendungsstatus Status, string? Labor, string? Anschrift, DateOnly Ruecktermin, bool Ueberfaellig, string? Bemerkung, DateOnly? Versandtag, string? VersendetVon, string? Stornogrund, string? StorniertVon,
    string ErstelltVon, decimal? KostenEuro, IReadOnlyList<Positionszeile> Positionen);

/// <param name="Hinweis">Was vor dem Versand zu wissen ist: noch ausgegeben oder das letzte seiner Art am Arbeitsplatz.</param>
/// <param name="Kalibrierung">Eingetragener Vorgang zu dieser Sendung; ein stornierter zählt nicht.</param>
/// <param name="Urteil">So kam es zurück; erst mit dem Abschluss.</param>
internal sealed record Positionszeile(string Pruefmittel, string Bezeichnung, string? Seriennummer, Kalibrierweg Weg, bool Justieren, Positionsstand Stand, DateOnly? FaelligAm, Pruefmittelstatus Status, string? Hindernis, string? Hinweis, DateTimeOffset? ZurueckAm, string? ZurueckVon,
    string? Kalibrierung, Vorgangsstatus? Kalibrierstatus, Kalibrierurteil? Urteil, decimal? KostenEuro);

/// <summary>Ein Labor und was dort fällig ist.</summary>
internal sealed record Laborvorschlag(string Labor, IReadOnlyList<string> Nummern);

/// <param name="SchonZurueck">Jemand anderes war schneller; gebucht ist es trotzdem richtig.</param>
internal sealed record Ruecklaufausgabe(string Sendung, bool SchonZurueck, Pruefmittelausgabe Pruefmittel);

/// <param name="Kosten12MonateEuro">Nach dem Tag der Kalibrierung oder des Versands.</param>
internal sealed record Kostenzeile(string Nummer, string Bezeichnung, string? Labor, decimal? AnschaffungswertEuro, int Kalibrierungen, decimal KostenEuro, decimal Kosten12MonateEuro);

internal sealed record Kostenseite(IReadOnlyList<Kostenzeile> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse, decimal KostenEuro, decimal Kosten12MonateEuro) : Listenseite<Kostenzeile>(Zeilen, Treffer, Gesamt, Seite, Groesse);
