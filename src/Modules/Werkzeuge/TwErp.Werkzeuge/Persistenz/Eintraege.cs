using TwErp.Kernel.Data;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Optimistic Concurrency: steigt mit jeder Änderung um 1.</summary>
internal interface IVersioniert
{
    int Version { get; set; }
}

/// <summary>Tabelle <c>werkzeuge.komponente</c>: ein kaufbares Teil. Buchungen ändern den Stamm und seine Version nicht.</summary>
[Protokolliert(Objektart, Schluessel = nameof(Nummer))]
internal sealed class KomponenteEintrag : IMandantEigen, IVersioniert
{
    /// <summary>Objektart im Änderungsprotokoll, bei Dokumenten und Aufgaben.</summary>
    public const string Objektart = "Komponente";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [AuchBeimAnlegen]
    public string Bezeichnung { get; set; } = "";

    [AuchBeimAnlegen]
    public string Klasse { get; set; } = "";

    public string? Schneidstoff { get; set; }

    /// <summary>Schneidenzahl, bei Wendeschneidplatten die nutzbaren Kanten je Platte.</summary>
    public int? Schneiden { get; set; }

    [AuchBeimAnlegen]
    public string? Hersteller { get; set; }

    [AuchBeimAnlegen]
    public string? Bestellnummer { get; set; }

    [Feldberechtigung(WerkzeugeFeldrechte.PreisSehen)]
    public string? Lieferant { get; set; }

    /// <summary>Partnernummer des Lieferanten; null = nur Text.</summary>
    [Feldberechtigung(WerkzeugeFeldrechte.PreisSehen)]
    public string? Partner { get; set; }

    /// <summary>Je Stück.</summary>
    [Feldberechtigung(WerkzeugeFeldrechte.PreisSehen)]
    public decimal? PreisEuro { get; set; }

    /// <summary>Stück je Packung.</summary>
    public int Packung { get; set; } = 1;

    /// <summary>Eigene Standgröße; null = die der Klasse.</summary>
    public decimal? Standgroesse { get; set; }

    public decimal? StandgroesseNachSchliff { get; set; }

    public int? HoechsteNachschliffe { get; set; }

    public int? Meldebestand { get; set; }

    public int? Hoechstbestand { get; set; }

    public int? Bestellmenge { get; set; }

    /// <summary>Arbeitstage; null = die Vorgabe aus OWZ1.</summary>
    public int? LieferzeitTage { get; set; }

    public string? Bemerkung { get; set; }

    public bool Gesperrt { get; set; }

    /// <summary>Als bestellt gemerkt und noch nicht zugegangen.</summary>
    [NichtProtokolliert]
    public int Bestellt { get; set; }

    [NichtProtokolliert]
    public DateOnly? BestelltAm { get; set; }

    [NichtProtokolliert]
    public string? BestelltVon { get; set; }

    /// <summary>Summe der neuen Stücke; jede Buchung führt sie unter der Zeilensperre mit.</summary>
    [NichtProtokolliert]
    public int BestandNeu { get; set; }

    /// <summary>Merkmale in einer Zeile, für Liste, Etikett und Suche.</summary>
    [NichtProtokolliert]
    public string? Kurztext { get; set; }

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

    /// <summary>Bestellnummer und Hersteller klein geschrieben, von der Datenbank berechnet und je Mandant eindeutig; null ohne Bestellnummer.</summary>
    [NichtProtokolliert]
    public string? Bestellkennung { get; private set; }

    /// <summary>Wie <see cref="Suche"/>, dazu der Lieferant.</summary>
    [NichtProtokolliert]
    public string SucheEinkauf { get; private set; } = "";

    public List<MerkmalEintrag> Merkmale { get; } = [];
}

/// <summary>Tabelle <c>werkzeuge.merkmal</c>: ein Wert je Kürzel, als Zahl oder Text.</summary>
[ProtokollTeil("Merkmal", Bezeichner = nameof(Kuerzel))]
internal sealed class MerkmalEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid KomponenteId { get; set; }

    [NichtProtokolliert]
    public string Kuerzel { get; set; } = "";

    public decimal? Zahl { get; set; }

    public string? Text { get; set; }
}

internal enum Lagerortart
{
    Schrank,
    Schublade,
    Fach,
    Wagen,
    Maschine,
}

/// <summary>Tabelle <c>werkzeuge.lagerort</c>: Baum mit höchstens drei Ebenen.</summary>
[Protokolliert(Objektart, Schluessel = nameof(Pfad))]
internal sealed class LagerortEintrag : IMandantEigen, IVersioniert
{
    public const string Objektart = "Lagerort";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public Guid? ElternId { get; set; }

    public Lagerortart Art { get; set; }

    public string Bezeichnung { get; set; } = "";

    /// <summary>Alle Ebenen, z. B. „Schrank 1 / Schublade 3“; eindeutig je Mandant.</summary>
    [AuchBeimAnlegen]
    public string Pfad { get; set; } = "";

    /// <summary>Nur bei Maschinen.</summary>
    public string? Arbeitsplatz { get; set; }

    public bool Gesperrt { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>werkzeuge.bestand</c>: Menge je Komponente, Lagerort und Zustand; 0 bleibt nicht stehen. Der Verlauf steht in den Buchungen.</summary>
internal sealed class BestandEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid KomponenteId { get; set; }

    public Guid LagerortId { get; set; }

    public Bestandszustand Zustand { get; set; }

    public int Menge { get; set; }
}

/// <summary>Tabelle <c>werkzeuge.buchung</c>: Verlauf, wird nie geändert oder gelöscht. Wer gebucht hat, steht nur hier; ausgewertet wird das nirgends.</summary>
internal sealed class BuchungEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid KomponenteId { get; set; }

    /// <summary>Vom Gerät vergeben: Dieselbe Buchung zweimal gesendet zählt einmal.</summary>
    public Guid Schluessel { get; set; }

    public Buchungsart Art { get; set; }

    public int Menge { get; set; }

    public Guid? VonLagerortId { get; set; }

    public Bestandszustand? VonZustand { get; set; }

    public Guid? NachLagerortId { get; set; }

    public Bestandszustand? NachZustand { get; set; }

    /// <summary>Verbrauch neuer Stücke; Grundlage für den vorgeschlagenen Meldebestand.</summary>
    public int Verbrauch { get; set; }

    /// <summary>Um so viel hat ein Zugang das Bestellte verringert; eine Rücknahme gibt es zurück.</summary>
    public int VonBestellung { get; set; }

    public string? Bemerkung { get; set; }

    /// <summary>Wofür, als Objektbezug (Modul, Objektart, Schlüssel); hier ohne Bedeutung.</summary>
    public string? BezugModul { get; set; }

    public string? BezugObjektart { get; set; }

    public string? BezugSchluessel { get; set; }

    /// <summary>Gegenbuchung zu dieser Buchung.</summary>
    public Guid? StornoZuId { get; set; }

    /// <summary>Entstanden beim Zusammenbauen, Zerlegen oder Melden an einem Halter; zurückgenommen wird sie nur dort.</summary>
    public Guid? ExemplarbewegungId { get; set; }

    public DateTimeOffset Zeit { get; set; }

    public DateOnly Tag { get; set; }

    public string Von { get; set; } = "";
}

/// <summary>Tabelle <c>werkzeuge.komplettwerkzeug</c>: Typ mit Stückliste und Sollmaßen. Was montiert ist, steht am <see cref="ExemplarEintrag"/>.</summary>
[Protokolliert(Objektart, Schluessel = nameof(Nummer))]
internal sealed class KomplettwerkzeugEintrag : IMandantEigen, IVersioniert
{
    public const string Objektart = "Komplettwerkzeug";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [AuchBeimAnlegen]
    public string Bezeichnung { get; set; } = "";

    /// <summary>Klasse des schneidenden Teils.</summary>
    [AuchBeimAnlegen]
    public string Klasse { get; set; } = "";

    public decimal? LaengeMm { get; set; }

    /// <summary>Erlaubte Abweichung nach oben und unten.</summary>
    public decimal? LaengeToleranzMm { get; set; }

    public decimal? DurchmesserMm { get; set; }

    public decimal? DurchmesserToleranzMm { get; set; }

    public decimal? AuskraglaengeMm { get; set; }

    public decimal? AuskraglaengeToleranzMm { get; set; }

    public int? Schneiden { get; set; }

    /// <summary>Eigene Standgröße; null = die der Klasse.</summary>
    public decimal? Standgroesse { get; set; }

    /// <summary>Spindelaufnahme, z. B. SK40 oder HSK-A63; sagt, in welche Maschinen es passt.</summary>
    public string? Aufnahme { get; set; }

    public string? Bemerkung { get; set; }

    public bool Gesperrt { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset ErstelltAm { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    public List<StuecklistenEintrag> Stueckliste { get; } = [];

    public List<MaschineEintrag> Maschinen { get; } = [];

    public List<SchnittwertEintrag> Schnittwerte { get; } = [];
}

/// <summary>Tabelle <c>werkzeuge.stuecklistenzeile</c>.</summary>
[ProtokollTeil("Stückliste", Bezeichner = nameof(Komponente))]
internal sealed class StuecklistenEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid KomplettwerkzeugId { get; set; }

    [NichtProtokolliert]
    public Guid KomponenteId { get; set; }

    /// <summary>Nummer der Komponente; sie ist unveränderlich.</summary>
    [NichtProtokolliert]
    public string Komponente { get; set; } = "";

    public int Menge { get; set; }

    /// <summary>Von der Spindel zur Schneide.</summary>
    public int Reihenfolge { get; set; }
}

/// <summary>Tabelle <c>werkzeuge.passende_maschine</c>.</summary>
[ProtokollTeil("Maschine", Bezeichner = nameof(Arbeitsplatz))]
internal sealed class MaschineEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid KomplettwerkzeugId { get; set; }

    [NichtProtokolliert]
    public string Arbeitsplatz { get; set; } = "";
}

/// <summary>Tabelle <c>werkzeuge.schnittwert</c>: eigene Werte je Zerspanungsgruppe; die Kalkulation rechnet noch nicht damit.</summary>
[ProtokollTeil("Schnittwert", Bezeichner = nameof(Gruppe))]
internal sealed class SchnittwertEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid KomplettwerkzeugId { get; set; }

    [NichtProtokolliert]
    public string Gruppe { get; set; } = "";

    /// <summary>Schnittgeschwindigkeit in m/min.</summary>
    public decimal? Vc { get; set; }

    /// <summary>Vorschub je Zahn in mm, beim Drehen und Bohren je Umdrehung.</summary>
    public decimal? Vorschub { get; set; }
}

internal enum Listenstatus
{
    InArbeit,

    /// <summary>Unveränderlich.</summary>
    Freigegeben,
}

/// <summary>Tabelle <c>werkzeuge.werkzeugliste</c>: Schlüssel aus Maschine und Programm. Der Inhalt steht in den Versionen.</summary>
[Protokolliert(Objektart, Schluessel = nameof(Nummer))]
internal sealed class WerkzeuglisteEintrag : IMandantEigen, IVersioniert
{
    public const string Objektart = "Werkzeugliste";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [AuchBeimAnlegen]
    public string Arbeitsplatz { get; set; } = "";

    [AuchBeimAnlegen]
    public string Programm { get; set; } = "";

    /// <summary>Vergleichsform: Groß- und Kleinschreibung zählt nicht.</summary>
    [NichtProtokolliert]
    public string Programmschluessel { get; set; } = "";

    public bool Gesperrt { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset ErstelltAm { get; set; }

    public int Version { get; set; }

    [NichtProtokolliert]
    public string Suche { get; private set; } = "";
}

/// <summary>Tabelle <c>werkzeuge.werkzeuglistenversion</c>. Höchstens eine Version je Liste ist in Arbeit.</summary>
[Protokolliert(Objektart, Schluessel = nameof(Bezeichner))]
internal sealed class ListenversionEintrag : IMandantEigen, IVersioniert
{
    public const string Objektart = "Werkzeuglistenversion";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid WerkzeuglisteId { get; set; }

    /// <summary>Nummer der Liste.</summary>
    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [NichtProtokolliert]
    public int Versionsnummer { get; set; }

    [AuchBeimAnlegen]
    public Listenstatus Status { get; set; }

    public string? Bezeichnung { get; set; }

    public string? Artikel { get; set; }

    public string? ArtikelIndex { get; set; }

    public string? Arbeitsgang { get; set; }

    [NichtProtokolliert]
    public string? FreigegebenVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? FreigegebenAm { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset ErstelltAm { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    [NichtProtokolliert]
    public string Bezeichner => $"{Nummer}/{Versionsnummer}";

    public List<ListenzeileEintrag> Zeilen { get; } = [];
}

/// <summary>Tabelle <c>werkzeuge.werkzeuglistenzeile</c>: ein Komplettwerkzeug oder ein Betriebsmittel (Vorrichtung, Spannmittel).</summary>
[ProtokollTeil("Zeile", Bezeichner = nameof(Zeile))]
internal sealed class ListenzeileEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid ListenversionId { get; set; }

    [NichtProtokolliert]
    public int Zeile { get; set; }

    public string? Platz { get; set; }

    [NichtProtokolliert]
    public Guid? KomplettwerkzeugId { get; set; }

    public string? Komplettwerkzeug { get; set; }

    public string? Betriebsmittel { get; set; }

    /// <summary>Minuten, Meter oder Stück je Teil, je nach Klasse des Werkzeugs.</summary>
    public decimal? EingriffJeTeil { get; set; }

    public string? Bemerkung { get; set; }
}

/// <summary>Tabelle <c>werkzeuge.werkzeugklasse</c>: eigene und geänderte Klassen; die übrigen stehen im <see cref="Klassenkatalog"/>.</summary>
[Protokolliert("Werkzeugklasse", Schluessel = nameof(Schluessel))]
internal sealed class KlasseEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Schluessel { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public Werkzeugart Art { get; set; }

    public Standgroessenart? Standgroessenart { get; set; }

    public decimal? Standgroesse { get; set; }

    /// <summary>Liste von <see cref="Merkmal"/>.</summary>
    [OhneWert]
    public string Merkmale { get; set; } = "[]";

    public bool Gesperrt { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>werkzeuge.einstellung</c>: eine Zeile je Mandant; ohne sie gelten die Vorgaben.</summary>
[Protokolliert("Werkzeugeinstellung")]
internal sealed class EinstellungEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Arbeitstage, über die der Verbrauch für den vorgeschlagenen Meldebestand zählt.</summary>
    public int VerbrauchTage { get; set; } = 60;

    /// <summary>Arbeitstage von der Bestellung bis zum Zugang, wenn an der Komponente nichts steht.</summary>
    public int LieferzeitTage { get; set; } = 3;

    public int SicherheitTage { get; set; } = 4;

    public int Version { get; set; }
}

/// <summary>
/// Tabelle <c>werkzeuge.exemplar</c>: ein gekennzeichneter Halter und was darin montiert ist. Das Kennzeichen bleibt, der Inhalt wechselt. Ort ist entweder ein Lagerort oder ein Magazinplatz, nie beides; den Verlauf führt
/// <see cref="ExemplarbewegungEintrag"/>.
/// </summary>
internal sealed class ExemplarEintrag : IMandantEigen, IVersioniert
{
    public const string Objektart = "Werkzeughalter";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Kennzeichen { get; set; } = "";

    public Exemplarzustand Zustand { get; set; }

    /// <summary>Null = zerlegt.</summary>
    public Guid? KomplettwerkzeugId { get; set; }

    public string? Komplettwerkzeug { get; set; }

    public Guid? LagerortId { get; set; }

    public string? Arbeitsplatz { get; set; }

    /// <summary>Magazinplatz am <see cref="Arbeitsplatz"/>.</summary>
    public int? Platz { get; set; }

    public decimal? LaengeMm { get; set; }

    public decimal? RadiusMm { get; set; }

    public DateTimeOffset? GemessenAm { get; set; }

    public Messquelle? Messquelle { get; set; }

    /// <summary>Reststand in der Einheit der Klasse; null = unbekannt. Ein Mensch trägt ihn ein, gerechnet wird er noch nicht.</summary>
    public decimal? Rest { get; set; }

    public DateTimeOffset? RestAm { get; set; }

    /// <summary>Der Werker hat Länge und Radius in die Steuerung eingetragen; neu gemessen oder umgesetzt gilt das nicht mehr.</summary>
    public bool Eingetragen { get; set; }

    /// <summary>Standardwerkzeug dieser Maschine: wird nie zum Entladen vorgeschlagen.</summary>
    public bool Fest { get; set; }

    /// <summary>Beim Rüsten statt dieses Komplettwerkzeugs der Liste eingesetzt.</summary>
    public string? Statt { get; set; }

    /// <summary>Für diesen Arbeitsgang, als Schlüssel des Bezugs.</summary>
    public string? StattFuer { get; set; }

    /// <summary>„Nur dieses Mal“ oder „Vorschlag an die AV“ ist beantwortet.</summary>
    public bool StattGeklaert { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public string Suche { get; private set; } = "";

    public List<ExemplarteilEintrag> Teile { get; } = [];
}

/// <summary>Tabelle <c>werkzeuge.exemplarteil</c>: was wirklich montiert ist; die Stückliste des Typs kann sich danach ändern.</summary>
internal sealed class ExemplarteilEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid ExemplarId { get; set; }

    public Guid KomponenteId { get; set; }

    public int Menge { get; set; }

    public int Reihenfolge { get; set; }
}

/// <summary>Tabelle <c>werkzeuge.exemplarbewegung</c>: Verlauf eines Halters, wird nie geändert oder gelöscht.</summary>
internal sealed class ExemplarbewegungEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid ExemplarId { get; set; }

    /// <summary>Laufende Nummer am Halter; zurücknehmen lässt sich nur die letzte.</summary>
    public int Stand { get; set; }

    /// <summary>Vom Gerät vergeben: Zweimal gesendet zählt einmal.</summary>
    public Guid Schluessel { get; set; }

    public Exemplarbewegungsart Art { get; set; }

    public string? Komplettwerkzeug { get; set; }

    /// <summary>Wo es danach ist: Lagerort oder Magazinplatz.</summary>
    public Guid? LagerortId { get; set; }

    public string? Arbeitsplatz { get; set; }

    public int? Platz { get; set; }

    /// <summary>Zustand davor (<see cref="Halterstand"/>), für das Zurücknehmen.</summary>
    public string Vorher { get; set; } = "{}";

    public string? BezugModul { get; set; }

    public string? BezugObjektart { get; set; }

    public string? BezugSchluessel { get; set; }

    public Guid? StornoZuId { get; set; }

    public DateTimeOffset Zeit { get; set; }

    public DateOnly Tag { get; set; }

    public string Von { get; set; } = "";
}

/// <summary>Tabelle <c>werkzeuge.magazin</c>: Platzzahl je Arbeitsplatz. Was auf den Plätzen steckt, steht am <see cref="ExemplarEintrag"/>.</summary>
[Protokolliert("Werkzeugmagazin", Schluessel = nameof(Arbeitsplatz))]
internal sealed class MagazinEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Arbeitsplatz { get; set; } = "";

    [AuchBeimAnlegen]
    public int Plaetze { get; set; }

    public int Version { get; set; }
}
