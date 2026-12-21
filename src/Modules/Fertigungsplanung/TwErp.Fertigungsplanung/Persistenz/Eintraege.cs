using TwErp.Kernel.Data;

namespace TwErp.Fertigungsplanung.Persistenz;

/// <summary>Gemeinsame Felder der Stammdaten: Mandant und Optimistic Concurrency.</summary>
internal interface IVersioniert
{
    Guid Id { get; }

    /// <summary>Steigt mit jeder Änderung um 1.</summary>
    int Version { get; set; }
}

/// <summary>Tabelle <c>fertigungsplanung.arbeitsplatzgruppe</c>.</summary>
[Protokolliert("Arbeitsplatzgruppe", Schluessel = nameof(Nummer))]
internal sealed class ArbeitsplatzgruppeEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public int Version { get; set; }
}

/// <summary>Tabelle <c>fertigungsplanung.schichtmodell</c>; Schichten als jsonb.</summary>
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

/// <summary>Tabelle <c>fertigungsplanung.arbeitsplatz</c>.</summary>
[Protokolliert("Arbeitsplatz", Schluessel = nameof(Nummer))]
internal sealed class ArbeitsplatzEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public Guid GruppeId { get; set; }

    [Feldberechtigung(FertigungsplanungBerechtigungen.SaetzeSehen)]
    public string Kostenstelle { get; set; } = "";

    [Feldberechtigung(FertigungsplanungBerechtigungen.SaetzeSehen)]
    public decimal MaschinenstundensatzEuro { get; set; }

    [Feldberechtigung(FertigungsplanungBerechtigungen.SaetzeSehen)]
    public decimal LohnstundensatzEuro { get; set; }

    public int Plaetze { get; set; }

    public decimal NutzungsgradProzent { get; set; }

    public Guid SchichtmodellId { get; set; }

    public bool Gesperrt { get; set; }

    /// <summary>Maschinenparameter für die Detailkalkulation: Höchstdrehzahl in 1/min.</summary>
    public int? DrehzahlMax { get; set; }

    /// <summary>Antriebsleistung in kW.</summary>
    public decimal? AntriebsleistungKw { get; set; }

    /// <summary>Span-zu-Span-Zeit je Werkzeugwechsel in s.</summary>
    public decimal? WerkzeugwechselS { get; set; }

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

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>fertigungsplanung.kalendertag</c>: Tag ohne Kapazität im Betriebskalender des Mandanten.</summary>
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
