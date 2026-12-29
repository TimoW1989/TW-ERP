using TwErp.Kernel.Data;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>Gemeinsame Felder der Stammdaten: Mandant und Optimistic Concurrency.</summary>
internal interface IVersioniert
{
    Guid Id { get; }

    /// <summary>Steigt mit jeder Änderung um 1.</summary>
    int Version { get; set; }
}

/// <summary>Tabelle <c>ressourcen.arbeitsplatzgruppe</c>.</summary>
[Protokolliert("Arbeitsplatzgruppe", Schluessel = nameof(Nummer))]
internal sealed class ArbeitsplatzgruppeEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    /// <summary>Technologie als Vorgabe für die Arbeitsplätze der Gruppe (Kennung aus dem Katalog); null = keine.</summary>
    public string? Technologie { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>ressourcen.schichtmodell</c>; Schichten als jsonb.</summary>
[Protokolliert("Schichtmodell", Schluessel = nameof(Name))]
internal sealed class SchichtmodellEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Name { get; set; } = "";

    public List<SchichtDaten> Schichten { get; set; } = [];

    public int Version { get; set; }
}

/// <summary>Eine Schicht im jsonb: Wochentag nach ISO (1 = Montag), Uhrzeiten als „HH:mm“.</summary>
[ProtokollTeil("Schicht")]
internal sealed class SchichtDaten
{
    public int Wochentag { get; set; }

    public string Beginn { get; set; } = "";

    public string Ende { get; set; } = "";

    public int PauseMinuten { get; set; }
}

/// <summary>Tabelle <c>ressourcen.arbeitsplatz</c>.</summary>
[Protokolliert("Arbeitsplatz", Schluessel = nameof(Nummer))]
internal sealed class ArbeitsplatzEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public Guid GruppeId { get; set; }

    [Feldberechtigung(RessourcenBerechtigungen.SaetzeSehen)]
    public string Kostenstelle { get; set; } = "";

    [Feldberechtigung(RessourcenBerechtigungen.SaetzeSehen)]
    public decimal MaschinenstundensatzEuro { get; set; }

    [Feldberechtigung(RessourcenBerechtigungen.SaetzeSehen)]
    public decimal LohnstundensatzEuro { get; set; }

    public int Plaetze { get; set; }

    public decimal NutzungsgradProzent { get; set; }

    public Guid SchichtmodellId { get; set; }

    public bool Gesperrt { get; set; }

    /// <summary>Eigene Technologien „drehen,fraesen“ (erste = Haupttechnologie); null = Vorgabe der Gruppe.</summary>
    public string? Technologien { get; set; }

    /// <summary>Maschinenparameter für die Detailkalkulation: Höchstdrehzahl in 1/min.</summary>
    public int? DrehzahlMax { get; set; }

    /// <summary>Antriebsleistung in kW.</summary>
    public decimal? AntriebsleistungKw { get; set; }

    /// <summary>Span-zu-Span-Zeit je Werkzeugwechsel in s.</summary>
    public decimal? WerkzeugwechselS { get; set; }

    /// <summary>Größte Vorschubgeschwindigkeit in mm/min (Fräsen, Bohren).</summary>
    public int? VorschubMaxMmMin { get; set; }

    /// <summary>Verfahrwege in mm; die Detailkalkulation Fräsen prüft das Rohteil dagegen (Hinweis, keine Sperre).</summary>
    public int? VerfahrwegXMm { get; set; }

    public int? VerfahrwegYMm { get; set; }

    public int? VerfahrwegZMm { get; set; }

    /// <summary>Nutzbare Fläche der Vakuumplatte in mm.</summary>
    public int? VakuumLaengeMm { get; set; }

    public int? VakuumBreiteMm { get; set; }

    /// <summary>Grenzen der Plattensäge für den Verschnittplan (leer = nicht geprüft): längster Schnitt in mm.</summary>
    public int? SaegeSchnittlaengeMm { get; set; }

    /// <summary>Dickste Platte in mm.</summary>
    public int? SaegeSchnitthoeheMm { get; set; }

    /// <summary>Größtes Maß am Anschlag in mm.</summary>
    public int? SaegeAnschlagMm { get; set; }

    /// <summary>Schmalstes Teil in mm.</summary>
    public int? SaegeTeilMinMm { get; set; }

    /// <summary>Schnittstufen: wie oft die Schnittrichtung wechselt, plus eins.</summary>
    public int? SaegeSchnittstufen { get; set; }

    /// <summary>Schwerste Platte in kg.</summary>
    public int? SaegePlattenmasseKg { get; set; }

    /// <summary>So viel braucht der Spanner bei jedem Schnitt in mm.</summary>
    public int? SaegeKlemmrandMm { get; set; }

    /// <summary>Hobel: größter Span je Durchgang und Seite in mm.</summary>
    public decimal? HobelSpanMm { get; set; }

    /// <summary>Plattenpresse: Platten je Presszyklus.</summary>
    public int? PressEtagen { get; set; }

    /// <summary>Dünnste und dickste Rohplatte in mm, beide einschließlich.</summary>
    public decimal? PressDickeVonMm { get; set; }

    public decimal? PressDickeBisMm { get; set; }

    /// <summary>Vorgaben für die Detailkalkulation (leer = Standard): Verteilzeitzuschlag zv in %.</summary>
    public decimal? VerteilzeitProzent { get; set; }

    /// <summary>Grundrüsten je Los in min.</summary>
    public decimal? GrundruestzeitMin { get; set; }

    /// <summary>Rüsten je Werkzeug in min.</summary>
    public decimal? RuestzeitJeWerkzeugMin { get; set; }

    /// <summary>Werkstückwechsel je Stück in s.</summary>
    public decimal? WerkstueckwechselS { get; set; }

    /// <summary>Nebenzeit je Schnitt in s.</summary>
    public decimal? NebenzeitJeSchnittS { get; set; }

    /// <summary>Kalibrierfaktor auf die Hauptzeit th (leer = 1,0).</summary>
    public decimal? Kalibrierfaktor { get; set; }

    /// <summary>Energiebedarf je Energieart (jsonb); leer = Energie steckt im Maschinenstundensatz.</summary>
    public List<EnergiebedarfDaten> Energiebedarf { get; set; } = [];

    /// <summary>Schalter „Energie getrennt rechnen“ (Kalkulation, Annahme A1); Vorgabe aus: Energie steckt im Maschinensatz.</summary>
    public bool EnergieGetrennt { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>ressourcen.kalendertag</c>: Tag ohne Kapazität im Betriebskalender des Mandanten.</summary>
[Protokolliert("Kalendertag", Schluessel = nameof(Datum))]
internal sealed class KalendertagEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public DateOnly Datum { get; set; }

    public string Bezeichnung { get; set; } = "";

    /// <summary>„Feiertag“ oder „Betriebsurlaub“.</summary>
    public string Art { get; set; } = "";

    public int Version { get; set; }
}

/// <summary>Energiebedarf einer Energieart am Arbeitsplatz im jsonb; Leistungen in <see cref="Einheit"/> (W oder kW).</summary>
[ProtokollTeil("Energiebedarf", Bezeichner = nameof(Energieart))]
internal sealed class EnergiebedarfDaten
{
    public string Energieart { get; set; } = "";

    public string Einheit { get; set; } = "";

    public decimal Anschlussleistung { get; set; }

    public decimal? LeistungBetrieb { get; set; }

    public decimal? LeistungBereitschaft { get; set; }
}

/// <summary>Tabelle <c>ressourcen.betriebsmittel</c>: Werkzeug, Vorrichtung, Form, Prüfmittel; eigen oder Kundeneigentum.</summary>
[Protokolliert("Betriebsmittel", Schluessel = nameof(Nummer))]
internal sealed class BetriebsmittelEintrag : IMandantEigen, IVersioniert, IPartnertraeger
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public string Art { get; set; } = "";

    public string Status { get; set; } = "";

    public string Eigentum { get; set; } = "";

    /// <summary>Bei Kundeneigentum: Kunde als Text, wie er beim Erfassen hieß.</summary>
    public string? Kunde { get; set; }

    /// <summary>Partnernummer des Kunden; null = nur Text.</summary>
    public string? Partner { get; set; }

    /// <summary>Lauf der Zuordnungsliste, der die Nummer eingetragen hat; null = von Hand gewählt.</summary>
    [NichtProtokolliert]
    public Guid? PartnerLauf { get; set; }

    public string? Kundenkennzeichnung { get; set; }

    /// <summary>Zugeordneter Arbeitsplatz (Nummer im selben Schema, nach dem Anlegen unveränderlich).</summary>
    public string? ArbeitsplatzNummer { get; set; }

    /// <summary>Nur Pressform: Innenmaß in mm.</summary>
    public int? FormatLaengeMm { get; set; }

    public int? FormatBreiteMm { get; set; }

    /// <summary>Nur Pressform: Pressrand je Seite in mm; leer = Vorgabe in OMB2.</summary>
    public decimal? BesaeumrandMm { get; set; }

    public string? Standort { get; set; }

    /// <summary>Nächste Prüfung bzw. Wartung.</summary>
    public DateOnly? FaelligAm { get; set; }

    public decimal? StandmengeWert { get; set; }

    public string? StandmengeEinheit { get; set; }

    [Feldberechtigung(RessourcenBerechtigungen.SaetzeSehen)]
    public decimal? AnschaffungswertEuro { get; set; }

    public string? Bemerkung { get; set; }

    /// <summary>In ein anderes Modul umgezogen; der Satz hält nur noch die Nummer besetzt.</summary>
    [NichtProtokolliert]
    public DateTimeOffset? UebergebenAm { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>ressourcen.energiepreis</c>: Preis einer Energieart ab einem Stichtag (Kernel-Preis je Preismenge).</summary>
[Protokolliert("Energiepreis", Schluessel = nameof(Energieart))]
internal sealed class EnergiepreisEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Energieart { get; set; } = "";

    public DateOnly GueltigAb { get; set; }

    [Feldberechtigung(RessourcenBerechtigungen.SaetzeSehen)]
    public decimal EnergiepreisEuro { get; set; }

    public decimal Preismenge { get; set; } = 1m;

    public string Preiseinheit { get; set; } = "KWH";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>ressourcen.presszeit</c>: feste Zeiten eines Presszyklus je Werkstoff und Rohdicke, für eine oder für alle Pressen.</summary>
[Protokolliert("Presszeit", Schluessel = nameof(Werkstoff))]
internal sealed class PresszeitEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Werkstoffnummer aus dem Modul Material (fachlicher Schlüssel, kein Fremdschlüssel).</summary>
    public string Werkstoff { get; set; } = "";

    /// <summary>Arbeitsplatznummer; null = alle Pressen.</summary>
    public string? Presse { get; set; }

    public decimal DickeVonMm { get; set; }

    public decimal DickeBisMm { get; set; }

    public decimal VorbereitungMin { get; set; }

    public decimal HeizenMin { get; set; }

    public decimal HaltenMin { get; set; }

    public decimal KuehlenMin { get; set; }

    public decimal EntnahmeMin { get; set; }

    public string? Bemerkung { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}
