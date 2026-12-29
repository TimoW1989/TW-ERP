using TwErp.Kernel.Data;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Optimistic Concurrency: steigt mit jeder Änderung um 1.</summary>
internal interface IVersioniert
{
    int Version { get; set; }
}

internal enum Pruefmitteleigentum
{
    Eigen,
    Kunde,
    Mitarbeiter,
}

/// <summary>Tabelle <c>pruefmittel.pruefmittel</c> mit dem Kalibrierplan. Status, Sperrtext und Fälligkeit folgen aus dem Verlauf (<see cref="Lebenslauf"/>).</summary>
[Protokolliert(Objektart, Schluessel = nameof(Nummer))]
internal sealed class PruefmittelEintrag : IMandantEigen, IVersioniert, IPartnertraeger
{
    /// <summary>Objektart im Änderungsprotokoll, bei Dokumenten und Aufgaben.</summary>
    public const string Objektart = "Pruefmittel";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [AuchBeimAnlegen]
    public string Bezeichnung { get; set; } = "";

    /// <summary>Schlüssel aus dem Typkatalog; null nur nach dem Umzug.</summary>
    [AuchBeimAnlegen]
    public string? Typ { get; set; }

    [AuchBeimAnlegen]
    public Pruefmittelklasse Klasse { get; set; }

    [AuchBeimAnlegen]
    public Pruefmittelstatus Status { get; set; }

    public string? Sperrtext { get; set; }

    public string? Hersteller { get; set; }

    public string? Modell { get; set; }

    [AuchBeimAnlegen]
    public string? Seriennummer { get; set; }

    public decimal? MessbereichVon { get; set; }

    public decimal? MessbereichBis { get; set; }

    public string? Einheit { get; set; }

    public decimal? Aufloesung { get; set; }

    public decimal? FehlergrenzeFest { get; set; }

    public decimal? FehlergrenzeJeLaenge { get; set; }

    public string? Einschraenkung { get; set; }

    public string? Arbeitsplatz { get; set; }

    public string? Standort { get; set; }

    [AuchBeimAnlegen]
    public Pruefmitteleigentum Eigentum { get; set; }

    /// <summary>Nur bei Eigentum eines Kunden; Text, wie er beim Erfassen hieß.</summary>
    public string? Kunde { get; set; }

    /// <summary>Nur bei privatem Eigentum: wem es gehört.</summary>
    public string? Mitarbeiter { get; set; }

    /// <summary>Partnernummer des Kunden; null = nur Text.</summary>
    public string? Partner { get; set; }

    [NichtProtokolliert]
    public Guid? PartnerLauf { get; set; }

    /// <summary>Nummer des Eigentümers für sein Prüfmittel.</summary>
    public string? Fremdkennzeichnung { get; set; }

    public DateOnly? AngeschafftAm { get; set; }

    [Feldberechtigung(PruefmittelFeldrechte.KostenSehen)]
    public decimal? AnschaffungswertEuro { get; set; }

    public string? Bemerkung { get; set; }

    // ---- Kalibrierplan ----

    [AuchBeimAnlegen]
    public Kalibrierweg Weg { get; set; }

    [AuchBeimAnlegen]
    public int? IntervallMonate { get; set; }

    /// <summary>Labor oder Hersteller, zu dem es zum Kalibrieren geht.</summary>
    public string? Labor { get; set; }

    [AuchBeimAnlegen]
    public DateOnly? FaelligAm { get; set; }

    /// <summary>Frist aus den Betriebsmitteln; gilt bis zur ersten Kalibrierung.</summary>
    [NichtProtokolliert]
    public DateOnly? UebernommeneFrist { get; set; }

    /// <summary>Kommt aus den Betriebsmitteln und behält deren Nummer.</summary>
    [NichtProtokolliert]
    public bool Umgezogen { get; set; }

    // ---- Abgelaufene Frist übersteuert ----

    public DateOnly? UebersteuertBis { get; set; }

    /// <summary>Beginn der ersten Übersteuerung dieser Frist: Von hier zählen die 14 Tage, auch beim Verlängern.</summary>
    [NichtProtokolliert]
    public DateOnly? UebersteuertSeit { get; set; }

    public string? UebersteuertGrund { get; set; }

    [NichtProtokolliert]
    public string? UebersteuertVon { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset ErstelltAm { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    /// <summary>Generierte Spalte für die Suche.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    /// <summary>
    /// Beginn der Übersteuerung, die zur geltenden Frist gehört: Die war an diesem Tag schon abgelaufen. Für eine spätere Frist zählt sie nicht, nach einem Storno wieder;
    /// deshalb bleiben die Felder stehen, statt mit der Frist geleert zu werden.
    /// </summary>
    [NichtProtokolliert]
    public DateOnly? GeltendesSeit => UebersteuertSeit > FaelligAm ? UebersteuertSeit : null;

    [NichtProtokolliert]
    public DateOnly? GeltendBis => GeltendesSeit is null ? null : UebersteuertBis;

    [NichtProtokolliert]
    public Pruefmittelstand Stand => new(Klasse, Status, Sperrtext, FaelligAm, GeltendBis);

    [NichtProtokolliert]
    public Fehlergrenze? Fehlergrenze => FehlergrenzeFest is { } a ? new(a, FehlergrenzeJeLaenge ?? 0m) : null;
}

internal enum Vorgangsstatus
{
    /// <summary>Eingetragen, noch nicht bewertet; ändert nichts am Prüfmittel.</summary>
    Erfasst,
    Abgeschlossen,
    Storniert,
}

/// <summary>Tabelle <c>pruefmittel.kalibriervorgang</c>, vorerst nur der Kopf. Abgeschlossen unveränderlich; Messpunkte, Normale und Umgebung hängen später als eigene Tabellen daran.</summary>
[Protokolliert(Objektart, Schluessel = nameof(Nummer))]
internal sealed class KalibriervorgangEintrag : IMandantEigen, IVersioniert
{
    public const string Objektart = "Kalibriervorgang";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid PruefmittelId { get; set; }

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [AuchBeimAnlegen]
    public Vorgangsstatus Status { get; set; }

    [AuchBeimAnlegen]
    public Kalibrierart Art { get; set; }

    [AuchBeimAnlegen]
    public Kalibrierweg Weg { get; set; }

    [AuchBeimAnlegen]
    public DateOnly Datum { get; set; }

    /// <summary>Prüfer im Haus oder Labor.</summary>
    [AuchBeimAnlegen]
    public string? Pruefer { get; set; }

    [AuchBeimAnlegen]
    public string? Zeugnisnummer { get; set; }

    [AuchBeimAnlegen]
    public Kalibrierurteil? Vorgefunden { get; set; }

    [AuchBeimAnlegen]
    public Kalibrierurteil? Hinterlassen { get; set; }

    /// <summary>Größte Abweichung, wie vorgefunden, mit Vorzeichen in <see cref="Einheit"/>.</summary>
    [AuchBeimAnlegen]
    public decimal? GroessteAbweichung { get; set; }

    /// <summary>Einheit und Fehlergrenze des Prüfmittels als Stand von damals.</summary>
    public string? Einheit { get; set; }

    public decimal? Fehlergrenze { get; set; }

    /// <summary>Was mit den Teilen ist, die seit der letzten guten Kalibrierung geprüft worden sind. Pflicht bei „vorgefunden nicht bestanden“.</summary>
    public string? Rueckwirkung { get; set; }

    [Feldberechtigung(PruefmittelFeldrechte.KostenSehen)]
    public decimal? KostenEuro { get; set; }

    public string? Bemerkung { get; set; }

    [AuchBeimAnlegen]
    public DateOnly? NaechsteFaelligkeit { get; set; }

    [NichtProtokolliert]
    public string ErfasstVon { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset ErfasstAm { get; set; }

    [NichtProtokolliert]
    public string? AbgeschlossenVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? AbgeschlossenAm { get; set; }

    public string? Stornogrund { get; set; }

    [NichtProtokolliert]
    public string? StorniertVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? StorniertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>pruefmittel.meldung</c>: Sturz, Beschädigung, Verdacht oder Verlust; sperrt, bis sie erledigt ist.</summary>
internal sealed class MeldungEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid PruefmittelId { get; set; }

    public Sperrgrund Grund { get; set; }

    public string? Text { get; set; }

    /// <summary>Woran es aufgefallen ist, als <c>modul/objektart/schlüssel</c>; derselbe Bezug sperrt nur einmal.</summary>
    public string? Bezug { get; set; }

    public DateOnly Tag { get; set; }

    public DateTimeOffset Zeit { get; set; }

    public string Von { get; set; } = "";

    /// <summary>Nummer des Vorgangs, der sie erledigt; er kann mit einem Storno wieder wegfallen.</summary>
    public string? ErledigtDurch { get; set; }

    /// <summary>Von Hand erledigt, nur bei Hilfsmitteln.</summary>
    public DateTimeOffset? FreigegebenAm { get; set; }
}

/// <summary>Tabelle <c>pruefmittel.pruefmitteltyp</c>: eigene und geänderte Typen; die übrigen stehen im <see cref="Typkatalog"/>.</summary>
[Protokolliert("Pruefmitteltyp", Schluessel = nameof(Schluessel))]
internal sealed class PruefmitteltypEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Schluessel { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public string Messgroesse { get; set; } = "";

    public Pruefmittelklasse Klasse { get; set; }

    public Kalibrierweg Weg { get; set; }

    public int? IntervallMonate { get; set; }

    public string? Einheit { get; set; }

    public decimal? MessbereichVon { get; set; }

    public decimal? MessbereichBis { get; set; }

    public decimal? Aufloesung { get; set; }

    public decimal? FehlergrenzeFest { get; set; }

    public decimal? FehlergrenzeJeLaenge { get; set; }

    public string? VorEinsatz { get; set; }

    public string? Richtlinie { get; set; }

    public bool Gesperrt { get; set; }

    public int Version { get; set; }

    [NichtProtokolliert]
    public Pruefmitteltyp Typ => new(Schluessel, Bezeichnung, Messgroesse, Klasse, Weg, IntervallMonate, Einheit, MessbereichVon, MessbereichBis, Aufloesung, FehlergrenzeFest is { } a ? new(a, FehlergrenzeJeLaenge ?? 0m) : null, VorEinsatz, Richtlinie, Gesperrt);
}

/// <summary>Tabelle <c>pruefmittel.einstellung</c>: eine Zeile je Mandant; ohne sie gelten die Vorgaben.</summary>
[Protokolliert("Pruefmitteleinstellung")]
internal sealed class EinstellungEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>So viele Tage vor der Frist entsteht die Aufgabe.</summary>
    public int VorlaufTage { get; set; } = Pruefmittelregeln.VorlaufTage;

    /// <summary>So viele Tage lässt sich eine abgelaufene Frist höchstens übersteuern; 0 = gar nicht.</summary>
    public int UebersteuernTage { get; set; } = Pruefmittelregeln.UebersteuernMaxTage;

    public int Version { get; set; }
}
