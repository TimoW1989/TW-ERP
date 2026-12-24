using System.Globalization;
using Microsoft.AspNetCore.Http;
using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Persistenz;

// Ein- und Ausgaben der API unter /api/ressourcen. Eingaben sind nullable, damit fehlende
// Felder eine verständliche 400-Meldung bekommen statt eines Bindungsfehlers. Version: bei POST
// ohne Bedeutung, bei PUT die zuletzt gelesene Version (sonst 409).

public sealed record ArbeitsplatzgruppeEingabe(string? Nummer, string? Bezeichnung, int Version = 0, string? Technologie = null);

public sealed record Arbeitsplatzgruppe(Guid Id, string Nummer, string Bezeichnung, int AnzahlArbeitsplaetze, int Version, string? Technologie = null);

/// <summary>Schicht in der API: Wochentag 1 = Montag … 7 = Sonntag, Uhrzeiten „HH:mm“.</summary>
public sealed record SchichtAngabe(int Wochentag, string? Beginn, string? Ende, int PauseMinuten);

public sealed record SchichtmodellEingabe(string? Name, IReadOnlyList<SchichtAngabe>? Schichten, int Version = 0);

/// <param name="StundenJeWoche">Arbeitsstunden einer Woche ohne Pausen (ein Platz, 100 %).</param>
/// <param name="AnzahlArbeitsplaetze">Arbeitsplätze mit diesem Schichtmodell (eine Änderung wirkt auf deren Kapazität).</param>
public sealed record SchichtmodellAusgabe(Guid Id, string Name, IReadOnlyList<SchichtAngabe> Schichten, decimal StundenJeWoche, int Version, int AnzahlArbeitsplaetze = 0);

public sealed record KalendertagEingabe(DateOnly? Datum, string? Bezeichnung, string? Art, int Version = 0);

public sealed record KalendertagAusgabe(Guid Id, DateOnly Datum, string Bezeichnung, string Art, int Version);

/// <summary>Mehrere Tage auf einmal (Betriebsurlaub von–bis).</summary>
public sealed record KalenderzeitraumEingabe(DateOnly? Von, DateOnly? Bis, string? Bezeichnung, string? Art);

/// <summary>Ergebnis von „Feiertage übernehmen“ bzw. „Zeitraum eintragen“: neu angelegte Tage und Anzahl der Tage, die schon einen Eintrag hatten.</summary>
public sealed record KalendertageAngelegt(IReadOnlyList<KalendertagAusgabe> Angelegt, int Vorhanden);

public sealed record ArbeitsplatzEingabe(
    string? Nummer,
    string? Bezeichnung,
    Guid? GruppeId,
    string? Kostenstelle,
    decimal? MaschinenstundensatzEuro,
    decimal? LohnstundensatzEuro,
    int? Plaetze,
    decimal? NutzungsgradProzent,
    Guid? SchichtmodellId,
    bool Gesperrt = false,
    int Version = 0,
    int? DrehzahlMax = null,
    decimal? AntriebsleistungKw = null,
    decimal? WerkzeugwechselS = null,
    decimal? VerteilzeitProzent = null,
    decimal? GrundruestzeitMin = null,
    decimal? RuestzeitJeWerkzeugMin = null,
    decimal? WerkstueckwechselS = null,
    decimal? NebenzeitJeSchnittS = null,
    decimal? Kalibrierfaktor = null,
    IReadOnlyList<EnergiebedarfAngabe>? Energiebedarf = null,
    bool? EnergieGetrennt = null,
    IReadOnlyList<string>? Technologien = null,
    int? VorschubMaxMmMin = null,
    int? VerfahrwegXMm = null,
    int? VerfahrwegYMm = null,
    int? VerfahrwegZMm = null,
    int? VakuumLaengeMm = null,
    int? VakuumBreiteMm = null,
    int? SaegeSchnittlaengeMm = null,
    int? SaegeSchnitthoeheMm = null,
    int? SaegeAnschlagMm = null,
    int? SaegeTeilMinMm = null,
    int? SaegeSchnittstufen = null,
    int? SaegePlattenmasseKg = null,
    decimal? HobelSpanMm = null,
    int? PressEtagen = null,
    decimal? PressDickeVonMm = null,
    decimal? PressDickeBisMm = null,
    int? SaegeKlemmrandMm = null);

/// <summary>Energiebedarf einer Energieart: Leistungen in <c>Einheit</c> (<c>W</c> oder <c>KW</c>); Betrieb leer = Anschlussleistung, Bereitschaft leer = 0.</summary>
public sealed record EnergiebedarfAngabe(string? Energieart, string? Einheit, decimal? Anschlussleistung, decimal? LeistungBetrieb, decimal? LeistungBereitschaft);

/// <param name="StundensatzEuro">Maschinen- plus Lohnstundensatz.</param>
/// <param name="KapazitaetStundenJeWoche">Kapazität einer Woche ohne Feiertage (Standardwoche).</param>
/// <param name="Technologien">Wirksame Technologien (eigene oder Vorgabe der Gruppe), erste = Haupttechnologie; leer = fehlt.</param>
/// <param name="TechnologienAusGruppe">Der Arbeitsplatz hat keine eigenen Technologien; es gilt die Vorgabe der Gruppe.</param>
public sealed record ArbeitsplatzAusgabe(
    Guid Id,
    string Nummer,
    string Bezeichnung,
    Guid GruppeId,
    string GruppeNummer,
    string GruppeBezeichnung,
    string Kostenstelle,
    decimal MaschinenstundensatzEuro,
    decimal LohnstundensatzEuro,
    decimal StundensatzEuro,
    int Plaetze,
    decimal NutzungsgradProzent,
    Guid SchichtmodellId,
    string SchichtmodellName,
    decimal KapazitaetStundenJeWoche,
    bool Gesperrt,
    int Version,
    DateTimeOffset GeaendertAm,
    int? DrehzahlMax,
    decimal? AntriebsleistungKw,
    decimal? WerkzeugwechselS,
    decimal? VerteilzeitProzent,
    decimal? GrundruestzeitMin,
    decimal? RuestzeitJeWerkzeugMin,
    decimal? WerkstueckwechselS,
    decimal? NebenzeitJeSchnittS,
    decimal? Kalibrierfaktor,
    IReadOnlyList<EnergiebedarfAngabe> Energiebedarf,
    bool EnergieGetrennt,
    IReadOnlyList<string> Technologien,
    bool TechnologienAusGruppe,
    int? VorschubMaxMmMin,
    int? VerfahrwegXMm,
    int? VerfahrwegYMm,
    int? VerfahrwegZMm,
    int? VakuumLaengeMm,
    int? VakuumBreiteMm,
    int? SaegeSchnittlaengeMm,
    int? SaegeSchnitthoeheMm,
    int? SaegeAnschlagMm,
    int? SaegeTeilMinMm,
    int? SaegeSchnittstufen,
    int? SaegePlattenmasseKg,
    decimal? HobelSpanMm,
    int? PressEtagen,
    decimal? PressDickeVonMm,
    decimal? PressDickeBisMm,
    int? SaegeKlemmrandMm);

/// <summary>Kosten einer Energieart je Stunde mit Rechenweg und Preisstand (null = kein Preis am Stichtag).</summary>
public sealed record EnergiekostenzeileAusgabe(string Energieart, DateOnly? Preisstand, decimal BetriebEuroJeStunde, decimal BereitschaftEuroJeStunde, string Rechenweg);

/// <summary>Energiekosten je Stunde; als Ganzes Feldrecht <c>ressourcen.saetze.sehen</c> (Rechenwege nennen Preise).</summary>
public sealed record EnergiekostenAusgabe(IReadOnlyList<EnergiekostenzeileAusgabe> Zeilen, decimal BetriebEuroJeStunde, decimal BereitschaftEuroJeStunde);

/// <summary>Energie eines Arbeitsplatzes am Stichtag (gesicherter Stand); <c>Hinweise</c> nennen fehlende Preise.</summary>
public sealed record ArbeitsplatzEnergieAusgabe(string Arbeitsplatz, DateOnly Stichtag, IReadOnlyList<EnergiebedarfAngabe> Bedarf, EnergiekostenAusgabe Energiekosten, IReadOnlyList<string> Hinweise);

/// <param name="Partner">Partnernummer zum Kunden: null = nicht angegeben (bleibt bei gleichem Text), leer = nur Text.</param>
public sealed record BetriebsmittelEingabe(
    string? Nummer,
    string? Bezeichnung,
    string? Art,
    string? Status,
    string? Eigentum,
    string? Kunde = null,
    string? Kundenkennzeichnung = null,
    string? Arbeitsplatz = null,
    string? Standort = null,
    DateOnly? FaelligAm = null,
    decimal? StandmengeWert = null,
    string? StandmengeEinheit = null,
    decimal? AnschaffungswertEuro = null,
    string? Bemerkung = null,
    int Version = 0,
    string? Partner = null,
    int? FormatLaengeMm = null,
    int? FormatBreiteMm = null,
    decimal? BesaeumrandMm = null);

/// <param name="Partner">Partnernummer des Eigentümers; null, solange er nur als Text dasteht.</param>
/// <param name="Frist">Fristzustand heute: Keine, InOrdnung, BaldFaellig, Ueberfaellig.</param>
/// <param name="Einsetzbar">Verfügbar und kein überfälliges Prüfmittel.</param>
public sealed record BetriebsmittelAusgabe(
    Guid Id,
    string Nummer,
    string Bezeichnung,
    string Art,
    string ArtText,
    string Status,
    string StatusText,
    string Eigentum,
    string? Kunde,
    string? Kundenkennzeichnung,
    string? Arbeitsplatz,
    string? ArbeitsplatzBezeichnung,
    string? Standort,
    DateOnly? FaelligAm,
    string Frist,
    bool Einsetzbar,
    decimal? StandmengeWert,
    string? StandmengeEinheit,
    string? StandmengeAnzeige,
    decimal? AnschaffungswertEuro,
    string? Bemerkung,
    int Version,
    DateTimeOffset GeaendertAm,
    string? Partner = null,
    int? FormatLaengeMm = null,
    int? FormatBreiteMm = null,
    decimal? BesaeumrandMm = null);

public sealed record EnergiepreisEingabe(string? Energieart, DateOnly? GueltigAb, decimal? EnergiepreisEuro, decimal? Preismenge = 1m, string? Preiseinheit = "KWH", int Version = 0);

/// <param name="Aktuell">Heute gültiger Preis seiner Energieart.</param>
public sealed record EnergiepreisAusgabe(Guid Id, string Energieart, DateOnly GueltigAb, decimal EnergiepreisEuro, decimal Preismenge, string Preiseinheit, string PreiseinheitAnzeige, bool Aktuell, int Version, DateTimeOffset GeaendertAm);

/// <summary>Umwandlung zwischen gespeicherten Schichten, API und Domain.</summary>
internal static class Schichtumwandlung
{
    public const string Uhrzeitformat = "HH:mm";

    public static SchichtAngabe ZuAngabe(SchichtDaten d) => new(d.Wochentag, d.Beginn, d.Ende, d.PauseMinuten);

    public static Schichtmodell ZuDomain(SchichtmodellEintrag e) => new(
        e.Name,
        [.. e.Schichten.Select(s => new Schicht(Wochentage.AusIso(s.Wochentag), Uhrzeit(s.Beginn)!.Value, Uhrzeit(s.Ende)!.Value, s.PauseMinuten))]);

    public static SchichtmodellAusgabe ZuAusgabe(SchichtmodellEintrag e, int anzahlArbeitsplaetze = 0) =>
        new(e.Id, e.Name, [.. e.Schichten.Select(ZuAngabe)], ZuDomain(e).StundenJeWoche, e.Version, anzahlArbeitsplaetze);

    public static TimeOnly? Uhrzeit(string? text) =>
        TimeOnly.TryParseExact(text, Uhrzeitformat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;

    /// <summary>Prüft die Eingabe und liefert das Domain-Modell oder eine Meldung.</summary>
    public static (Schichtmodell? Modell, string? Fehler) Lesen(SchichtmodellEingabe eingabe)
    {
        if (eingabe.Schichten is null)
        {
            return (null, "Die Liste der Schichten fehlt (sie darf leer sein).");
        }

        var schichten = new List<Schicht>();
        foreach (var s in eingabe.Schichten)
        {
            if (s is null || s.Wochentag is < 1 or > 7)
            {
                return (null, "Jede Schicht braucht einen Wochentag von 1 (Montag) bis 7 (Sonntag).");
            }
            if (Uhrzeit(s.Beginn) is not { } beginn || Uhrzeit(s.Ende) is not { } ende)
            {
                return (null, $"Beginn und Ende der Schicht am {Wochentage.Lang(Wochentage.AusIso(s.Wochentag))} im Format HH:mm angeben, z. B. 06:00.");
            }
            schichten.Add(new Schicht(Wochentage.AusIso(s.Wochentag), beginn, ende, s.PauseMinuten));
        }

        var modell = new Schichtmodell(eingabe.Name?.Trim() ?? "", schichten);
        return modell.Pruefe() is { } fehler ? (null, fehler) : (modell, null);
    }

    public static List<SchichtDaten> ZuDaten(Schichtmodell modell) =>
    [
        .. modell.Schichten
            .OrderBy(s => Wochentage.Iso(s.Wochentag)).ThenBy(s => s.BeginnMinute)
            .Select(s => new SchichtDaten
            {
                Wochentag = Wochentage.Iso(s.Wochentag),
                Beginn = s.Beginn.ToString(Uhrzeitformat, CultureInfo.InvariantCulture),
                Ende = s.Ende.ToString(Uhrzeitformat, CultureInfo.InvariantCulture),
                PauseMinuten = s.PauseMinuten,
            }),
    ];
}

/// <summary>Gemeinsame Prüfung von <c>jahr</c> und <c>bundesland</c> für Feiertagsvorschlag und -übernahme.</summary>
internal static class FeiertagsParameter
{
    /// <summary>Fehler als 400 mit Feld, sonst <c>Fehler</c> null.</summary>
    public static (IResult? Fehler, int Jahr) Lesen(int? jahr, string? bundesland)
    {
        if (jahr is not ({ } j and >= Feiertage.MinJahr and <= Feiertage.MaxJahr))
        {
            return (Antworten.Ungueltig("Kalender", "jahr", $"Das Jahr fehlt oder liegt nicht zwischen {Feiertage.MinJahr} und {Feiertage.MaxJahr}."), 0);
        }
        if (!string.IsNullOrWhiteSpace(bundesland) && !Bundeslaender.TryLesen(bundesland, out _))
        {
            return (Antworten.Ungueltig("Kalender", "bundesland", $"Das Bundesland „{bundesland}“ gibt es nicht. Erlaubt sind die Kürzel {string.Join(", ", Enum.GetNames<Bundesland>())}."), 0);
        }
        return (null, j);
    }

    /// <summary>Bundesland zum (geprüften) Kürzel; leer → null (nur bundesweite Feiertage).</summary>
    public static Bundesland? Land(string? bundesland) => Bundeslaender.TryLesen(bundesland, out var land) ? land : null;
}
