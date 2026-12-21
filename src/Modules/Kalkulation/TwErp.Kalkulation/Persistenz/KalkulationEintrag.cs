using System.Text.Json;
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

    /// <summary>Preiseinheit in Stück (1, 10, 100, 1000), Regel R3.</summary>
    public int Preiseinheit { get; set; } = 1;

    public decimal? FertiggewichtKg { get; set; }

    public decimal? OberflaecheM2 { get; set; }

    public int Einstellteile { get; set; }

    public decimal AusschussProzent { get; set; }

    /// <summary>Rechenregeln, mit denen der gezeigte Stand gilt: 1 = Altbestand mit <see cref="Schnappschuss"/>, 2 = Rechenkern.</summary>
    public int Regelwerk { get; set; } = Rechenkern.Regelwerk;

    /// <summary>Ergebnis „Stand von damals“ (jsonb, Spalte <c>schnappschuss</c>); nur Altbestand mit Regelwerk 1 in Paket 1.</summary>
    [OhneWert]
    public string? Schnappschuss { get; set; }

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

    public ICollection<EinmalkostenEintrag> Einmalkosten { get; } = [];

    /// <summary>Übernimmt die Werte des Auftrags; Kindzeilen werden vollständig ersetzt. Sichern rechnet mit Regelwerk 2.</summary>
    public void Uebernehmen(Kalkulationsauftrag auftrag)
    {
        Bezeichnung = auftrag.Bezeichnung;
        Losgroesse = auftrag.Losgroesse;
        Preiseinheit = auftrag.Preiseinheit;
        FertiggewichtKg = auftrag.FertiggewichtKg;
        OberflaecheM2 = auftrag.OberflaecheM2;
        Einstellteile = auftrag.Einstellteile;
        AusschussProzent = auftrag.AusschussProzent;
        Regelwerk = Rechenkern.Regelwerk;
        Schnappschuss = null;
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
            EinmalkostenSeparatProzent = z.EinmalkostenSeparatProzent,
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
                MaschinensatzEuro = ag.MaschinensatzEuro,
                LohnsatzEuro = ag.LohnsatzEuro,
                RuestlohnsatzEuro = ag.RuestlohnsatzEuro,
                Bedienanteil = ag.Bedienanteil,
                EnergieBetriebEuro = ag.EnergieBetriebEuro,
                EnergieBereitschaftEuro = ag.EnergieBereitschaftEuro,
                VerbrauchJeStueckEuro = ag.VerbrauchJeStueckEuro,
                Arbeitsplatz = ag.Arbeitsplatz,
                SatzUebersteuert = ag.SatzUebersteuert,
                SatzUngeteilt = ag.SatzUngeteilt,
                Detail = DetailJson.Schreiben(ag.Detail),
                ZeitenUebersteuert = ag.Detail is not null && ag.ZeitenUebersteuert,
                FremdBasis = ag.Fremd?.Basis,
                FremdPreisEuro = ag.Fremd?.PreisEuro ?? 0m,
                FremdMindestpreisEuro = ag.Fremd?.MindestpreisEuro ?? 0m,
                FremdTransportEuro = ag.Fremd?.TransportEuro ?? 0m,
                FremdLieferzeitAt = ag.Fremd?.LieferzeitAt,
                FremdLieferant = ag.Fremd?.Lieferant,
            });
        }

        Einmalkosten.Clear();
        foreach (var (e, i) in auftrag.Einmalkosten.Select((e, i) => (e, i)))
        {
            Einmalkosten.Add(new EinmalkostenEintrag
            {
                Position = i + 1,
                Art = e.Art,
                Bezeichnung = e.Bezeichnung,
                BetragEuro = e.BetragEuro,
                Verrechnung = e.Verrechnung,
                Amortisationsmenge = e.Amortisationsmenge,
                JeLos = e.JeLos,
                Eigentum = e.Eigentum,
                Betriebsmittel = e.Betriebsmittel,
            });
        }
    }

    /// <summary>Zurück in den persistenzfreien Domain-Typ.</summary>
    public Kalkulationsauftrag ZuAuftrag() => new(
        Bezeichnung,
        Losgroesse,
        Material.EinzelkostenJeStueck,
        Material.Hinweis,
        [.. Arbeitsgaenge.OrderBy(a => a.Position).Select(a => a.ZuArbeitsgang())],
        [.. Einmalkosten.OrderBy(e => e.Position).Select(e => new Domain.Einmalkosten(e.Art, e.Bezeichnung, e.BetragEuro, e.Verrechnung, e.Amortisationsmenge, e.JeLos, e.Eigentum, e.Betriebsmittel))],
        new Zuschlagssaetze(
            Zuschlaege.MaterialgemeinkostenProzent,
            Zuschlaege.FremdleistungszuschlagProzent,
            Zuschlaege.VerwaltungsgemeinkostenProzent,
            Zuschlaege.VertriebsgemeinkostenProzent,
            Zuschlaege.GewinnProzent,
            Zuschlaege.SkontoProzent,
            Zuschlaege.EinmalkostenSeparatProzent),
        Preiseinheit,
        FertiggewichtKg,
        OberflaecheM2,
        Einstellteile,
        AusschussProzent);

    /// <summary>Gespeicherter Schnappschuss oder null.</summary>
    public Schnappschuss? LeseSchnappschuss() =>
        string.IsNullOrEmpty(Schnappschuss) ? null : JsonSerializer.Deserialize<Domain.Schnappschuss>(Schnappschuss, DetailJson.Optionen);

    /// <summary>Schreibt den Schnappschuss als jsonb.</summary>
    public void SchreibeSchnappschuss(Schnappschuss? schnappschuss) =>
        Schnappschuss = schnappschuss is null ? null : JsonSerializer.Serialize(schnappschuss, DetailJson.Optionen);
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

    /// <summary>Zuschlag auf separat ausgewiesene Einmalkosten (Zeile 150); fehlt im Altbestand → 0.</summary>
    public decimal EinmalkostenSeparatProzent { get; set; }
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
    public decimal MaschinensatzEuro { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal LohnsatzEuro { get; set; }

    /// <summary>Rüstlohn, wenn abweichend vom Lohnsatz; sonst null.</summary>
    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal? RuestlohnsatzEuro { get; set; }

    /// <summary>Anteil der Bedienperson an der Laufzeit (0 = mannlos, 0,5 = Mehrmaschinenbedienung, 1 = voll).</summary>
    public decimal Bedienanteil { get; set; } = 1m;

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal EnergieBetriebEuro { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal EnergieBereitschaftEuro { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal VerbrauchJeStueckEuro { get; set; }

    /// <summary>Altbestand: der frühere Gesamtsatz steht ungeteilt im Maschinensatz (Migration M1).</summary>
    public bool SatzUngeteilt { get; set; }

    /// <summary>Fremdarbeitsgang: Abrechnungsbasis; null = eigener Arbeitsgang.</summary>
    public Abrechnungsbasis? FremdBasis { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal FremdPreisEuro { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal FremdMindestpreisEuro { get; set; }

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal FremdTransportEuro { get; set; }

    public int? FremdLieferzeitAt { get; set; }

    public string? FremdLieferant { get; set; }

    /// <summary>Arbeitsplatznummer aus dem Stamm des Moduls Ressourcen (nur die Nummer, keine Fremdschlüssel über Modulgrenzen).</summary>
    public string? Arbeitsplatz { get; set; }

    /// <summary>Satz bewusst abweichend vom Stammsatz.</summary>
    public bool SatzUebersteuert { get; set; }

    /// <summary>Detailkalkulation (Kopf und Elemente) als jsonb, Spalte <c>detail</c>; versioniert mit der Kalkulation.</summary>
    [OhneWert]
    public string? Detail { get; set; }

    /// <summary>tr/te nach der Übernahme aus dem Detail von Hand geändert.</summary>
    public bool ZeitenUebersteuert { get; set; }

    public Arbeitsgang ZuArbeitsgang() => new(
        Nummer, Bezeichnung, RuestzeitMin, StueckzeitMin, MaschinensatzEuro, LohnsatzEuro, RuestlohnsatzEuro, Bedienanteil,
        EnergieBetriebEuro, EnergieBereitschaftEuro, VerbrauchJeStueckEuro, Arbeitsplatz, SatzUebersteuert, SatzUngeteilt,
        DetailJson.Lesen(Detail), ZeitenUebersteuert,
        FremdBasis is { } basis ? new Fremdbezug(basis, FremdPreisEuro, FremdMindestpreisEuro, FremdTransportEuro, FremdLieferzeitAt, FremdLieferant) : null);
}

/// <summary>Einmalkosten einer gespeicherten Kalkulation (Tabelle <c>kalkulation.einmalkosten</c>).</summary>
[ProtokollTeil("Einmalkosten", Bezeichner = nameof(Bezeichnung))]
internal sealed class EinmalkostenEintrag
{
    public long Id { get; set; }

    public Guid KalkulationId { get; set; }

    public int Position { get; set; }

    public Einmalkostenart Art { get; set; }

    public string Bezeichnung { get; set; } = "";

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal BetragEuro { get; set; }

    public Verrechnung Verrechnung { get; set; }

    public int? Amortisationsmenge { get; set; }

    /// <summary>Fällt je Fertigungslos an (Altbestand: frühere Sondereinzelkosten je Los).</summary>
    public bool JeLos { get; set; }

    public Eigentum Eigentum { get; set; }

    /// <summary>Freitext; Verweis auf das Betriebsmittel folgt mit der Werkzeugverwaltung.</summary>
    public string? Betriebsmittel { get; set; }
}
