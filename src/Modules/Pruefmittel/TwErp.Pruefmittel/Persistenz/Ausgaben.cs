using TwErp.Kernel.Listen;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <param name="Klasse">Ohne Typ und Klasse geht kein Prüfmittel; alles andere darf fehlen und steht dann als „Stamm unvollständig“ in PM05.</param>
/// <param name="Partner">Partnernummer des Kunden; null = nicht angegeben, leer = nur Text.</param>
/// <param name="Plan">Vorgabe für das Messprotokoll; null = unverändert.</param>
internal sealed record Stammeingabe(int Version, string? Bezeichnung, string? Typ, Pruefmittelklasse? Klasse, string? Hersteller, string? Modell, string? Seriennummer, decimal? MessbereichVon, decimal? MessbereichBis, string? Einheit, decimal? Aufloesung,
    decimal? FehlergrenzeFest, decimal? FehlergrenzeJeLaenge, string? Einschraenkung, string? Arbeitsplatz, string? Standort, Pruefmitteleigentum? Eigentum, string? Kunde, string? Partner, string? Mitarbeiter, string? Fremdkennzeichnung, DateOnly? AngeschafftAm,
    decimal? AnschaffungswertEuro, string? Bemerkung, Kalibrierweg? Weg, int? IntervallMonate, string? Labor, Kalibrierplan? Plan = null);

internal sealed record Grundeingabe(int Version, string? Grund);

internal sealed record Uebersteuereingabe(int Version, DateOnly? Bis, string? Grund);

/// <summary>Ohne Version: Sperren geht immer, auch wenn sich nebenher etwas geändert hat.</summary>
/// <param name="Ausgabe">Ausgabe, bei deren Rückgabe es aufgefallen ist (PM21); sie heißt danach „auffällig“.</param>
internal sealed record Meldeeingabe(Sperrgrund? Grund, string? Text, Guid? Ausgabe = null);

/// <param name="Abschliessen">Gleich bewerten; sonst bleibt der Vorgang erfasst und ändert nichts am Prüfmittel.</param>
/// <param name="Sendung">Nummer der Sendung, mit der das Prüfmittel beim Labor war; zählt nur beim Anlegen und nur bei einer Kalibrierung außer Haus.</param>
internal sealed record Vorgangseingabe(int Version, Kalibrierart? Art, Kalibrierweg? Weg, DateOnly? Datum, string? Pruefer, string? Zeugnisnummer, Kalibrierurteil? Vorgefunden, Kalibrierurteil? Hinterlassen, decimal? GroessteAbweichung, string? Rueckwirkung,
    decimal? KostenEuro, string? Bemerkung, bool Abschliessen, string? Sendung = null);

internal sealed record Pruefmittelzeile(string Nummer, int Version, string Bezeichnung, string? Typ, Pruefmittelklasse Klasse, Pruefmittelstatus Status, string? Seriennummer, string? Ort, DateOnly? FaelligAm, Kalibrierfrist Frist, bool Einsetzbar, string? Hindernis,
    DateOnly? UebersteuertBis, IReadOnlyList<string> Fehlt, string? Erfasst);

/// <summary>Treffer der Liste; <c>Aehnlich</c>: nichts passte genau, gezeigt sind ähnliche.</summary>
internal sealed record Pruefmittelseite(IReadOnlyList<Pruefmittelzeile> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse, bool Aehnlich, IReadOnlyDictionary<string, int> Zahlen) : Listenseite<Pruefmittelzeile>(Zeilen, Treffer, Gesamt, Seite, Groesse);

/// <param name="KostenEuro">Bei einer Kalibrierung aus einer Sendung ihr Anteil an der Rechnung.</param>
/// <param name="MitProtokoll">Urteile und größte Abweichung kommen aus den Messwerten (PM11).</param>
internal sealed record Vorgangszeile(string Nummer, int Version, Vorgangsstatus Status, Kalibrierart Art, Kalibrierweg Weg, DateOnly Datum, string? Pruefer, string? Zeugnisnummer, Kalibrierurteil? Vorgefunden, Kalibrierurteil? Hinterlassen, decimal? GroessteAbweichung,
    string? Einheit, decimal? Fehlergrenze, string? Rueckwirkung, decimal? KostenEuro, string? Bemerkung, DateOnly? NaechsteFaelligkeit, string ErfasstVon, DateTimeOffset ErfasstAm, string? AbgeschlossenVon, DateTimeOffset? AbgeschlossenAm, string? Stornogrund, string? StorniertVon,
    DateTimeOffset? StorniertAm, bool MitProtokoll, string? Sendung)
{
    public static Vorgangszeile Aus(KalibriervorgangEintrag v, decimal? kosten) => new(v.Nummer, v.Version, v.Status, v.Art, v.Weg, v.Datum, v.Pruefer, v.Zeugnisnummer, v.Vorgefunden, v.Hinterlassen, v.GroessteAbweichung, v.Einheit, v.Fehlergrenze, v.Rueckwirkung, kosten, v.Bemerkung,
        v.NaechsteFaelligkeit, v.ErfasstVon, v.ErfasstAm, v.AbgeschlossenVon, v.AbgeschlossenAm, v.Stornogrund, v.StorniertVon, v.StorniertAm, v.MitProtokoll, v.Sendung);
}

/// <summary>Vorgang mit dem Prüfmittel, zu dem er gehört (PM11, PM13).</summary>
/// <param name="Gesperrt">Das Prüfmittel ist es jetzt, gleich aus welchem Grund; PM11 sagt damit, dass Messen allein es nicht frei macht.</param>
/// <param name="Protokoll">null, wenn nur der Kopf eingetragen ist.</param>
internal sealed record Vorgangsausgabe(string Pruefmittel, string Bezeichnung, string? Seriennummer, bool Gesperrt, Vorgangszeile Vorgang, Protokollausgabe? Protokoll);

/// <param name="Sperren">Pflicht, wenn ein Messpunkt nicht bestanden ist und das Prüfmittel noch benutzt werden darf.</param>
/// <param name="Grund">Pflicht, wenn es dann nicht gesperrt wird; steht am Vorgang.</param>
internal sealed record Verwerfeneingabe(int Version, bool? Sperren, string? Grund);

/// <param name="Normal">Nummer des ersten Normals; der Scan beginnt das Protokoll.</param>
internal sealed record Protokollbeginn(string? Normal);

internal sealed record Normaleingabe(string? Nummer);

internal enum Protokollschritt
{
    /// <summary>Zwischenstand sichern; ein schon eingereichtes Protokoll geht damit zurück in Arbeit.</summary>
    Messen,

    /// <summary>Fertig gemessen: Der Prüfmittelbeauftragte bewertet.</summary>
    Einreichen,
    Abschliessen,
}

/// <param name="Werte">Nur die geänderten Messpunkte; was fehlt, bleibt.</param>
/// <param name="Entscheidungsgrund">Warum nicht eindeutige Punkte als bestanden gelten; wirkt nur beim Abschließen.</param>
internal sealed record Protokolleingabe(int Version, Protokollschritt Schritt, Kalibrierart? Art, string? Pruefer, decimal? Temperatur, decimal? Feuchte, decimal? Messunsicherheit, bool Justiert, string? Entscheidungsgrund, string? Rueckwirkung, string? Bemerkung,
    IReadOnlyList<Messeingabe>? Werte);

internal sealed record Messeingabe(int Nr, decimal? Vorgefunden, decimal? Hinterlassen);

/// <param name="Vorgefunden">Schlechtestes Urteil der bisher gemessenen Punkte, null ohne Messwert.</param>
/// <param name="Hinterlassen">Nur nach dem Justieren.</param>
/// <param name="Hinweise">Warnungen, die das Abschließen nicht aufhalten.</param>
/// <param name="Fehlt">Was vor dem Abschließen noch fehlt.</param>
internal sealed record Protokollausgabe(Entscheidungsregel Regel, decimal? Messunsicherheit, decimal? Temperatur, decimal? TemperaturVon, decimal? TemperaturBis, decimal? Feuchte, decimal? FeuchteBis, bool Justiert, string? Entscheidungsgrund,
    IReadOnlyList<Normalzeile> Normale, IReadOnlyList<Normaltypzeile> Gefordert, IReadOnlyList<Messzeile> Punkte, Punkturteil? Vorgefunden, Punkturteil? Hinterlassen, IReadOnlyList<string> Hinweise, IReadOnlyList<string> Fehlt);

/// <param name="Kalibrierung">Vorgang, mit dem das Normal selbst zuletzt bestanden hat.</param>
/// <param name="Hindernis">Warum es inzwischen nicht mehr brauchbar ist; nur solange das Protokoll offen ist.</param>
internal sealed record Normalzeile(string Nummer, string Bezeichnung, string? Seriennummer, string Kalibrierung, string? Zeugnisnummer, string? Labor, DateOnly KalibriertAm, DateOnly? GueltigBis, string? Hindernis);

internal sealed record Normaltypzeile(string Schluessel, string Bezeichnung, bool Vorhanden);

internal sealed record Messzeile(int Nr, string? Text, decimal Soll, decimal Grenze, Wertzeile? Vorgefunden, Wertzeile? Hinterlassen);

/// <param name="Pruefen">Der Wert liegt so weit daneben, dass ein Tippfehler wahrscheinlich ist.</param>
internal sealed record Wertzeile(decimal Ist, decimal Abweichung, int Auslastung, Punkturteil Urteil, bool Pruefen);

/// <summary>Angefangenes Messprotokoll (Einstieg von PM11).</summary>
internal sealed record Protokollzeile(string Vorgang, string Pruefmittel, string Bezeichnung, string Von, DateTimeOffset Am, int Gemessen, int Punkte);

/// <param name="ErledigtDurch">Kalibriervorgang oder „Freigabe“; null = offen.</param>
internal sealed record Meldungszeile(Sperrgrund Grund, string GrundText, string? Text, DateTimeOffset Zeit, string Von, string? ErledigtDurch);

/// <param name="Hindernis">Klartext, warum es heute nicht benutzt werden darf.</param>
/// <param name="UebersteuerbarBis">Spätester Tag für das Übersteuern; null = es gibt nichts zu übersteuern oder die Tage sind aufgebraucht.</param>
/// <param name="ArtVorschlag">Vorbelegung der nächsten Kalibrierung.</param>
/// <param name="Umgezogen">Kommt aus den Betriebsmitteln.</param>
/// <param name="InArbeit">Nummer des angefangenen Messprotokolls.</param>
/// <param name="Ausgegeben">Wer es gerade hat; null = niemand, oder der Betrieb führt keine Ausgabe.</param>
/// <param name="Sendung">Offene Sendung oder die letzte, deren Kalibrierung noch nicht bewertet ist.</param>
/// <param name="KostenEuro">Was die Kalibrierungen bisher gekostet haben.</param>
internal sealed record Pruefmittelausgabe(string Nummer, int Version, string Bezeichnung, string? Typ, string? TypText, string? VorEinsatz, string? Richtlinie, Pruefmittelklasse Klasse, Pruefmittelstatus Status, string? Sperrtext, string? Hersteller, string? Modell, string? Seriennummer,
    decimal? MessbereichVon, decimal? MessbereichBis, string? Einheit, decimal? Aufloesung, decimal? FehlergrenzeFest, decimal? FehlergrenzeJeLaenge, string? Einschraenkung, string? Arbeitsplatz, string? Standort, Pruefmitteleigentum Eigentum, string? Kunde, string? Partner,
    string? Mitarbeiter, string? Fremdkennzeichnung, DateOnly? AngeschafftAm, decimal? AnschaffungswertEuro, string? Bemerkung, Kalibrierweg Weg, int? IntervallMonate, string? Labor, DateOnly? FaelligAm, Kalibrierfrist Frist, bool Einsetzbar, string? Hindernis,
    DateOnly? UebersteuertBis, string? UebersteuertGrund, string? UebersteuertVon, DateOnly? UebersteuerbarBis, IReadOnlyList<string> Fehlt, Kalibrierart ArtVorschlag, string? Pruefer, bool Umgezogen, IReadOnlyList<Vorgangszeile> Vorgaenge, IReadOnlyList<Meldungszeile> Meldungen,
    Kalibrierplan Plan, string? InArbeit, Ausleihzeile? Ausgegeben, Sendungsbezug? Sendung, decimal? KostenEuro);

/// <param name="Stand">Vorgesehen, unterwegs oder zurück.</param>
/// <param name="Kalibrierung">Eingetragener Vorgang zu dieser Sendung; null = das Zeugnis fehlt noch.</param>
internal sealed record Sendungsbezug(string Nummer, Positionsstand Stand, string? Labor, DateOnly? Versandtag, DateOnly Ruecktermin, string? Kalibrierung);
