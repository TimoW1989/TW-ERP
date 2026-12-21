using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Data;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Kopf einer gespeicherten Kalkulation (Tabelle <c>kalkulation.kalkulation</c>).</summary>
[Protokolliert("Kalkulation", Schluessel = nameof(Nummer))]
internal sealed class KalkulationEintrag : IMandantEigen
{
    public const int BezeichnungMaxLaenge = 200;

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Laufende Kalkulationsnummer je Mandant, ab 1; nach dem Anlegen unveränderlich.</summary>
    public int Nummer { get; set; }

    public string Bezeichnung { get; set; } = "";

    public int Losgroesse { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal SondereinzelkostenFertigungJeLos { get; set; }

    /// <summary>Spalte <c>material</c> (jsonb).</summary>
    public MaterialDaten Material { get; set; } = new();

    /// <summary>Spalte <c>zuschlaege</c> (jsonb).</summary>
    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public ZuschlagsDaten Zuschlaege { get; set; } = new();

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    /// <summary>Optimistic Concurrency: steigt mit jeder Änderung um 1.</summary>
    public int Version { get; set; }

    public ICollection<ArbeitsgangEintrag> Arbeitsgaenge { get; } = [];

    public ICollection<FremdleistungEintrag> Fremdleistungen { get; } = [];

    /// <summary>Übernimmt die Werte des Auftrags; Kindzeilen werden vollständig ersetzt.</summary>
    public void Uebernehmen(Kalkulationsauftrag auftrag)
    {
        Bezeichnung = auftrag.Bezeichnung;
        Losgroesse = auftrag.Losgroesse;
        SondereinzelkostenFertigungJeLos = auftrag.SondereinzelkostenFertigungJeLos;
        Material = new MaterialDaten { EinzelkostenJeStueck = auftrag.MaterialeinzelkostenJeStueck, Hinweis = auftrag.MaterialHinweis };
        var z = auftrag.Zuschlaege;
        Zuschlaege = new ZuschlagsDaten
        {
            MaterialgemeinkostenProzent = z.MaterialgemeinkostenProzent,
            FremdleistungszuschlagProzent = z.FremdleistungszuschlagProzent,
            VerwaltungsgemeinkostenProzent = z.VerwaltungsgemeinkostenProzent,
            VertriebsgemeinkostenProzent = z.VertriebsgemeinkostenProzent,
            GewinnProzent = z.GewinnProzent,
            SkontoProzent = z.SkontoProzent,
        };

        Arbeitsgaenge.Clear();
        foreach (var (ag, i) in auftrag.Arbeitsgaenge.Select((ag, i) => (ag, i)))
        {
            Arbeitsgaenge.Add(new ArbeitsgangEintrag
            {
                Position = i + 1,
                Nummer = ag.Nummer,
                Bezeichnung = ag.Bezeichnung,
                RuestzeitMin = ag.RuestzeitMin,
                StueckzeitMin = ag.StueckzeitMin,
                StundensatzEuro = ag.StundensatzEuro,
                Arbeitsplatz = ag.Arbeitsplatz,
                SatzUebersteuert = ag.SatzUebersteuert,
                Detail = DetailJson.Schreiben(ag.Detail),
                ZeitenUebersteuert = ag.Detail is not null && ag.ZeitenUebersteuert,
            });
        }

        Fremdleistungen.Clear();
        foreach (var (fl, i) in auftrag.Fremdleistungen.Select((fl, i) => (fl, i)))
        {
            Fremdleistungen.Add(new FremdleistungEintrag { Position = i + 1, Bezeichnung = fl.Bezeichnung, PreisJeStueck = fl.PreisJeStueck });
        }
    }

    /// <summary>Zurück in den persistenzfreien Domain-Typ.</summary>
    public Kalkulationsauftrag ZuAuftrag() => new(
        Bezeichnung,
        Losgroesse,
        Material.EinzelkostenJeStueck,
        Material.Hinweis,
        [.. Arbeitsgaenge.OrderBy(a => a.Position).Select(a => new Arbeitsgang(a.Nummer, a.Bezeichnung, a.RuestzeitMin, a.StueckzeitMin, a.StundensatzEuro, a.Arbeitsplatz, a.SatzUebersteuert, DetailJson.Lesen(a.Detail), a.ZeitenUebersteuert))],
        SondereinzelkostenFertigungJeLos,
        [.. Fremdleistungen.OrderBy(f => f.Position).Select(f => new Fremdleistung(f.Bezeichnung, f.PreisJeStueck))],
        new Zuschlagssaetze(
            Zuschlaege.MaterialgemeinkostenProzent,
            Zuschlaege.FremdleistungszuschlagProzent,
            Zuschlaege.VerwaltungsgemeinkostenProzent,
            Zuschlaege.VertriebsgemeinkostenProzent,
            Zuschlaege.GewinnProzent,
            Zuschlaege.SkontoProzent));
}

internal sealed class MaterialDaten
{
    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal EinzelkostenJeStueck { get; set; }

    public string? Hinweis { get; set; }
}

internal sealed class ZuschlagsDaten
{
    public decimal MaterialgemeinkostenProzent { get; set; }

    public decimal FremdleistungszuschlagProzent { get; set; }

    public decimal VerwaltungsgemeinkostenProzent { get; set; }

    public decimal VertriebsgemeinkostenProzent { get; set; }

    public decimal GewinnProzent { get; set; }

    public decimal SkontoProzent { get; set; }
}

/// <summary>Arbeitsgang einer gespeicherten Kalkulation (Tabelle <c>kalkulation.arbeitsgang</c>).</summary>
[ProtokollTeil("Arbeitsgang", Bezeichner = nameof(Nummer))]
internal sealed class ArbeitsgangEintrag
{
    public long Id { get; set; }

    public Guid KalkulationId { get; set; }

    /// <summary>Reihenfolge, ab 1.</summary>
    public int Position { get; set; }

    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public decimal RuestzeitMin { get; set; }

    public decimal StueckzeitMin { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal StundensatzEuro { get; set; }

    /// <summary>Arbeitsplatznummer aus dem Stamm der Fertigungsplanung (nur die Nummer, keine Fremdschlüssel über Modulgrenzen).</summary>
    public string? Arbeitsplatz { get; set; }

    /// <summary>Satz bewusst abweichend vom Stammsatz.</summary>
    public bool SatzUebersteuert { get; set; }

    /// <summary>Detailkalkulation (Kopf und Elemente) als jsonb, Spalte <c>detail</c>; versioniert mit der Kalkulation.</summary>
    [OhneWert]
    public string? Detail { get; set; }

    /// <summary>tr/te nach der Übernahme aus dem Detail von Hand geändert.</summary>
    public bool ZeitenUebersteuert { get; set; }
}

/// <summary>Fremdleistung einer gespeicherten Kalkulation (Tabelle <c>kalkulation.fremdleistung</c>).</summary>
[ProtokollTeil("Fremdleistung", Bezeichner = nameof(Bezeichnung))]
internal sealed class FremdleistungEintrag
{
    public long Id { get; set; }

    public Guid KalkulationId { get; set; }

    public int Position { get; set; }

    public string Bezeichnung { get; set; } = "";

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal PreisJeStueck { get; set; }
}
