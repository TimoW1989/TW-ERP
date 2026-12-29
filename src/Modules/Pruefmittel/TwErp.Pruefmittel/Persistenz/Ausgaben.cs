using TwErp.Kernel.Listen;
using TwErp.Pruefmittel.Contracts;

namespace TwErp.Pruefmittel.Persistenz;

/// <param name="Klasse">Ohne Typ und Klasse geht kein Prüfmittel; alles andere darf fehlen und steht dann als „Stamm unvollständig“ in PM05.</param>
/// <param name="Partner">Partnernummer des Kunden; null = nicht angegeben, leer = nur Text.</param>
internal sealed record Stammeingabe(int Version, string? Bezeichnung, string? Typ, Pruefmittelklasse? Klasse, string? Hersteller, string? Modell, string? Seriennummer, decimal? MessbereichVon, decimal? MessbereichBis, string? Einheit, decimal? Aufloesung,
    decimal? FehlergrenzeFest, decimal? FehlergrenzeJeLaenge, string? Einschraenkung, string? Arbeitsplatz, string? Standort, Pruefmitteleigentum? Eigentum, string? Kunde, string? Partner, string? Mitarbeiter, string? Fremdkennzeichnung, DateOnly? AngeschafftAm,
    decimal? AnschaffungswertEuro, string? Bemerkung, Kalibrierweg? Weg, int? IntervallMonate, string? Labor);

internal sealed record Grundeingabe(int Version, string? Grund);

internal sealed record Uebersteuereingabe(int Version, DateOnly? Bis, string? Grund);

/// <summary>Ohne Version: Sperren geht immer, auch wenn sich nebenher etwas geändert hat.</summary>
internal sealed record Meldeeingabe(Sperrgrund? Grund, string? Text);

/// <param name="Abschliessen">Gleich bewerten; sonst bleibt der Vorgang erfasst und ändert nichts am Prüfmittel.</param>
internal sealed record Vorgangseingabe(int Version, Kalibrierart? Art, Kalibrierweg? Weg, DateOnly? Datum, string? Pruefer, string? Zeugnisnummer, Kalibrierurteil? Vorgefunden, Kalibrierurteil? Hinterlassen, decimal? GroessteAbweichung, string? Rueckwirkung,
    decimal? KostenEuro, string? Bemerkung, bool Abschliessen);

internal sealed record Pruefmittelzeile(string Nummer, int Version, string Bezeichnung, string? Typ, Pruefmittelklasse Klasse, Pruefmittelstatus Status, string? Seriennummer, string? Ort, DateOnly? FaelligAm, Kalibrierfrist Frist, bool Einsetzbar, string? Hindernis,
    DateOnly? UebersteuertBis, IReadOnlyList<string> Fehlt, string? Erfasst);

/// <summary>Treffer der Liste; <c>Aehnlich</c>: nichts passte genau, gezeigt sind ähnliche.</summary>
internal sealed record Pruefmittelseite(IReadOnlyList<Pruefmittelzeile> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse, bool Aehnlich, IReadOnlyDictionary<string, int> Zahlen) : Listenseite<Pruefmittelzeile>(Zeilen, Treffer, Gesamt, Seite, Groesse);

internal sealed record Vorgangszeile(string Nummer, int Version, Vorgangsstatus Status, Kalibrierart Art, Kalibrierweg Weg, DateOnly Datum, string? Pruefer, string? Zeugnisnummer, Kalibrierurteil? Vorgefunden, Kalibrierurteil? Hinterlassen, decimal? GroessteAbweichung,
    string? Einheit, decimal? Fehlergrenze, string? Rueckwirkung, decimal? KostenEuro, string? Bemerkung, DateOnly? NaechsteFaelligkeit, string ErfasstVon, DateTimeOffset ErfasstAm, string? AbgeschlossenVon, DateTimeOffset? AbgeschlossenAm, string? Stornogrund, string? StorniertVon,
    DateTimeOffset? StorniertAm)
{
    public static Vorgangszeile Aus(KalibriervorgangEintrag v) => new(v.Nummer, v.Version, v.Status, v.Art, v.Weg, v.Datum, v.Pruefer, v.Zeugnisnummer, v.Vorgefunden, v.Hinterlassen, v.GroessteAbweichung, v.Einheit, v.Fehlergrenze, v.Rueckwirkung, v.KostenEuro, v.Bemerkung,
        v.NaechsteFaelligkeit, v.ErfasstVon, v.ErfasstAm, v.AbgeschlossenVon, v.AbgeschlossenAm, v.Stornogrund, v.StorniertVon, v.StorniertAm);
}

/// <summary>Vorgang mit dem Prüfmittel, zu dem er gehört (PM13).</summary>
internal sealed record Vorgangsausgabe(string Pruefmittel, string Bezeichnung, string? Seriennummer, Vorgangszeile Vorgang);

/// <param name="ErledigtDurch">Kalibriervorgang oder „Freigabe“; null = offen.</param>
internal sealed record Meldungszeile(Sperrgrund Grund, string GrundText, string? Text, DateTimeOffset Zeit, string Von, string? ErledigtDurch);

/// <param name="Hindernis">Klartext, warum es heute nicht benutzt werden darf.</param>
/// <param name="UebersteuerbarBis">Spätester Tag für das Übersteuern; null = es gibt nichts zu übersteuern oder die Tage sind aufgebraucht.</param>
/// <param name="ArtVorschlag">Vorbelegung der nächsten Kalibrierung.</param>
/// <param name="Umgezogen">Kommt aus den Betriebsmitteln.</param>
internal sealed record Pruefmittelausgabe(string Nummer, int Version, string Bezeichnung, string? Typ, string? TypText, string? VorEinsatz, string? Richtlinie, Pruefmittelklasse Klasse, Pruefmittelstatus Status, string? Sperrtext, string? Hersteller, string? Modell, string? Seriennummer,
    decimal? MessbereichVon, decimal? MessbereichBis, string? Einheit, decimal? Aufloesung, decimal? FehlergrenzeFest, decimal? FehlergrenzeJeLaenge, string? Einschraenkung, string? Arbeitsplatz, string? Standort, Pruefmitteleigentum Eigentum, string? Kunde, string? Partner,
    string? Mitarbeiter, string? Fremdkennzeichnung, DateOnly? AngeschafftAm, decimal? AnschaffungswertEuro, string? Bemerkung, Kalibrierweg Weg, int? IntervallMonate, string? Labor, DateOnly? FaelligAm, Kalibrierfrist Frist, bool Einsetzbar, string? Hindernis,
    DateOnly? UebersteuertBis, string? UebersteuertGrund, string? UebersteuertVon, DateOnly? UebersteuerbarBis, IReadOnlyList<string> Fehlt, Kalibrierart ArtVorschlag, string? Pruefer, bool Umgezogen, IReadOnlyList<Vorgangszeile> Vorgaenge, IReadOnlyList<Meldungszeile> Meldungen);
