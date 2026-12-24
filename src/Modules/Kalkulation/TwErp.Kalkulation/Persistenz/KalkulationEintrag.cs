using System.Text.Json;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Kalkulation.Domain.Kostenbausteine;
using TwErp.Kalkulation.Persistenz.Baugruppen;
using TwErp.Kernel.Data;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Version einer Kalkulation (Tabelle <c>kalkulation.kalkulation</c>): je <see cref="Nummer"/> eine Zeile je <see cref="Versionsnummer"/>
/// mit Kopf, Arbeitsgängen, Material und Schnappschuss. Regeln: <see cref="Versionsregeln"/>.
/// </summary>
[Protokolliert("Kalkulation", Schluessel = nameof(Nummer))]
internal sealed class KalkulationEintrag : IMandantEigen
{
    public const int BezeichnungMaxLaenge = 200;

    public const int ArtikelMaxLaenge = 40;

    public const int IndexMaxLaenge = 20;

    public const int TextMaxLaenge = 100;

    public const int MaterialpositionenMax = 50;

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Laufende Kalkulationsnummer je Mandant, ab 1; nach dem Anlegen unveränderlich und für alle Versionen gleich.</summary>
    public int Nummer { get; set; }

    /// <summary>Laufende Version je Nummer, ab 1; Anzeige „12/2“. Nicht zu verwechseln mit <see cref="Version"/> (gleichzeitige Änderung).</summary>
    [AuchBeimAnlegen]
    public int Versionsnummer { get; set; } = 1;

    public Versionsstatus Status { get; set; } = Versionsstatus.InArbeit;

    /// <summary>Warum es diese Version gibt; bei einer verworfenen steht dahinter, warum sie verworfen ist. Leer nur bei Version 1.</summary>
    [AuchBeimAnlegen]
    public string? Aenderungsgrund { get; set; }

    public string? Verwerfungsgrund { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? FreigegebenAm { get; set; }

    /// <summary>Name wie im Protokoll.</summary>
    [NichtProtokolliert]
    public string? FreigegebenVon { get; set; }

    /// <summary>Artikelnummer des kalkulierten Teils (fachlicher Schlüssel, T5); leer nur mit <see cref="OhneArtikel"/>.</summary>
    public string? Artikel { get; set; }

    /// <summary>Zeichnungsindex, für den gerechnet ist (F5).</summary>
    public string? Zeichnungsindex { get; set; }

    public string? Zeichnungsnummer { get; set; }

    public string? Kunde { get; set; }

    /// <summary>Bewusst ohne Artikel: Altbestand oder Überschlag; nicht freigebbar.</summary>
    public bool OhneArtikel { get; set; }

    /// <summary>Weitere Staffelmengen neben der <see cref="Losgroesse"/>, aufsteigend und mit Leerzeichen getrennt (so lesbar im Protokoll).</summary>
    public string Staffelmengen { get; set; } = "";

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

    /// <summary>Ergebnis „Stand von damals“ (jsonb, Spalte <c>schnappschuss</c>): Regelwerk 1 für den Altbestand, sonst beim Sichern geschrieben.</summary>
    [OhneWert]
    public string? Schnappschuss { get; set; }

    // Kennzahlen der Liste: die Datenbank berechnet sie aus dem Schnappschuss (GENERATED ALWAYS … STORED), sie können also nie von ihm
    // abweichen. Null nur, solange der Schnappschuss des Altbestands fehlt (AltbestandSchnappschuesse).

    [NichtProtokolliert]
    public decimal? HerstellkostenJeStueck { get; private set; }

    [NichtProtokolliert]
    public decimal? VerkaufspreisJeStueck { get; private set; }

    [NichtProtokolliert]
    public decimal? PreisJePreiseinheit { get; private set; }

    [NichtProtokolliert]
    public decimal? Positionswert { get; private set; }

    /// <summary>Suchspalte aus Nummer, Bezeichnung, Artikel, Zeichnung und Kunde (<see cref="Kernel.Data.Suche.Suchspalte"/>), berechnet die Datenbank.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    /// <summary>Kennung des verwendeten Kalkulationsschemas (fachlicher Schlüssel, T5).</summary>
    public string SchemaKennung { get; set; } = Standardschema.Kennung;

    /// <summary>Version des verwendeten Kalkulationsschemas; bleibt, bis die Kalkulation umgestellt wird.</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>Satzübersteuerungen je Schemazeile (jsonb, Spalte <c>saetze</c>), Migration M5 aus den Zuschlägen.</summary>
    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public string Saetze { get; set; } = "[]";

    /// <summary>Spalte <c>material</c> (jsonb).</summary>
    public MaterialDaten Material { get; set; } = new();

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    /// <summary>Optimistic Concurrency: steigt mit jeder Änderung um 1.</summary>
    public int Version { get; set; }

    public ICollection<ArbeitsgangEintrag> Arbeitsgaenge { get; } = [];

    public ICollection<EinmalkostenEintrag> Einmalkosten { get; } = [];

    public ICollection<MaterialpositionEintrag> Materialpositionen { get; } = [];

    public ICollection<UnterteilEintrag> Unterteile { get; } = [];

    public Versionsstand Stand => new(Versionsnummer, Status);

    /// <summary>„12/2“.</summary>
    public string Kennung => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Nummer}/{Versionsnummer}");

    /// <summary>
    /// Sichern: Werte übernehmen, mit dem Schema rechnen und den Schnappschuss schreiben (Konzept 5: der Server rechnet;
    /// Anzeige, Liste und später das Angebot lesen nur diesen Stand). Der Auftrag muss rechenbar sein.
    /// </summary>
    public void Sichern(Kalkulationsauftrag auftrag, Kalkulationsschema schema, DateTimeOffset zeitpunkt, string? benutzer)
    {
        // Bei Staffelpreisen steht am Fremdarbeitsgang der Preis der Losgröße.
        var mitSchema = Fremdstaffel.Anwenden(auftrag, auftrag.Losgroesse) with { Schema = schema.Bezug };
        Uebernehmen(mitSchema);
        SchreibeSchnappschuss(Domain.Schnappschuss.Aus(Kalkulationsrechnung.Berechne(mitSchema, schema), schema.Bezug, zeitpunkt, benutzer,
            Kalkulationsrechnung.Staffel(mitSchema, Staffelregeln.Mengen(mitSchema.Losgroesse, mitSchema.Staffelmengen), schema)));
    }

    /// <summary>Übernimmt die Werte des Auftrags; Kindzeilen werden vollständig ersetzt (ohne Schnappschuss, siehe <see cref="Sichern"/>).</summary>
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
        Saetze = JsonSerializer.Serialize(auftrag.Saetze, DetailJson.Optionen);
        SchemaKennung = auftrag.Schema?.Kennung ?? Standardschema.Kennung;
        SchemaVersion = auftrag.Schema?.Version ?? 1;
        Artikel = auftrag.Teil?.Artikel;
        Zeichnungsindex = auftrag.Teil?.Index;
        Zeichnungsnummer = auftrag.Teil?.Zeichnungsnummer;
        Kunde = auftrag.Teil?.Kunde;
        OhneArtikel = auftrag.Teil?.Artikel is null;
        Staffelmengen = string.Join(' ', (auftrag.Staffelmengen ?? []).Where(m => m != auftrag.Losgroesse).Distinct().Order());

        Materialpositionen.Clear();
        foreach (var (p, i) in (auftrag.Materialpositionen ?? []).Select((p, i) => (p, i)))
        {
            Materialpositionen.Add(MaterialpositionEintrag.Aus(p, i + 1));
        }

        Unterteile.Clear();
        foreach (var (u, i) in (auftrag.Unterteile ?? []).Select((u, i) => (u, i)))
        {
            Unterteile.Add(UnterteilEintrag.Aus(u, i + 1));
        }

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
                Baustein = ag.Fremd is null && ag.Baustein is { } b ? JsonSerializer.Serialize(b, DetailJson.Optionen) : null,
                ZeitenUebersteuert = ag.Detail is not null && ag.ZeitenUebersteuert,
                FremdBasis = ag.Fremd?.Basis,
                FremdPreisEuro = ag.Fremd?.PreisEuro ?? 0m,
                FremdMindestpreisEuro = ag.Fremd?.MindestpreisEuro ?? 0m,
                FremdTransportEuro = ag.Fremd?.TransportEuro ?? 0m,
                FremdLieferzeitAt = ag.Fremd?.LieferzeitAt,
                FremdLieferant = ag.Fremd?.Lieferant,
                FremdLieferantennummer = ag.Fremd?.Lieferantennummer,
                FremdArt = ag.Fremd?.Art,
                FremdPreisquelle = ag.Fremd?.Preisquelle,
                FremdPreisstand = ag.Fremd?.Preisstand,
                FremdStaffel = ag.Fremd?.Staffel is { Count: > 0 } staffel ? JsonSerializer.Serialize(staffel, DetailJson.Optionen) : null,
                Zeitbezug = ag.Zeitbezug,
                TeileJeAufspannung = ag.Zeitbezug == Zeitbezug.JeAufspannung ? ag.TeileJeAufspannung : null,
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
        JsonSerializer.Deserialize<List<Satzwert>>(Saetze, DetailJson.Optionen) ?? [],
        Preiseinheit,
        FertiggewichtKg,
        OberflaecheM2,
        Einstellteile,
        AusschussProzent,
        new Schemabezug(SchemaKennung, SchemaVersion),
        [.. Materialpositionen.OrderBy(p => p.Position).Select(p => p.ZuDomain())],
        new Teilbezug(Artikel, Zeichnungsindex, Zeichnungsnummer, Kunde, OhneArtikel),
        [.. Staffelmengen.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m => int.Parse(m, System.Globalization.CultureInfo.InvariantCulture))],
        [.. Unterteile.OrderBy(u => u.Position).Select(u => u.ZuDomain())]);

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

    /// <summary>Rechenweg als Freitext; nennt oft Preise und zählt deshalb zu den Kosten.</summary>
    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public string? Hinweis { get; set; }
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

    /// <summary>Partnernummer des Lieferanten (fachlicher Schlüssel, T5); null = Freitext.</summary>
    public string? FremdLieferantennummer { get; set; }

    /// <summary>Kennung der Fremdleistungsart (KA12).</summary>
    public string? FremdArt { get; set; }

    /// <summary>Preis aus KA12, von dem die Werte stammen; null = von Hand.</summary>
    [NichtProtokolliert]
    public Guid? FremdPreisquelle { get; set; }

    public DateOnly? FremdPreisstand { get; set; }

    /// <summary>Übernommene Preisstufen (jsonb), „Stand von damals“.</summary>
    [Feldberechtigung(KalkulationBerechtigungen.Details), OhneWert]
    public string? FremdStaffel { get; set; }

    /// <summary>Arbeitsplatznummer aus dem Stamm des Moduls Ressourcen (nur die Nummer, keine Fremdschlüssel über Modulgrenzen).</summary>
    public string? Arbeitsplatz { get; set; }

    /// <summary>Satz bewusst abweichend vom Stammsatz.</summary>
    public bool SatzUebersteuert { get; set; }

    /// <summary>Detailkalkulation (Kopf und Elemente) als jsonb, Spalte <c>detail</c>; versioniert mit der Kalkulation.</summary>
    [OhneWert]
    public string? Detail { get; set; }

    /// <summary>Eingaben des Kostenbausteins (jsonb), aus dem tr, te und Verbrauch stammen.</summary>
    [Feldberechtigung(KalkulationBerechtigungen.Details), OhneWert]
    public string? Baustein { get; set; }

    /// <summary>tr/te nach der Übernahme aus dem Detail von Hand geändert.</summary>
    public bool ZeitenUebersteuert { get; set; }

    /// <summary>te je Teil, je Zuschnitt oder je Aufspannung.</summary>
    public Zeitbezug Zeitbezug { get; set; }

    public int? TeileJeAufspannung { get; set; }

    public Arbeitsgang ZuArbeitsgang() => new(
        Nummer, Bezeichnung, RuestzeitMin, StueckzeitMin, MaschinensatzEuro, LohnsatzEuro, RuestlohnsatzEuro, Bedienanteil,
        EnergieBetriebEuro, EnergieBereitschaftEuro, VerbrauchJeStueckEuro, Arbeitsplatz, SatzUebersteuert, SatzUngeteilt,
        DetailJson.Lesen(Detail), ZeitenUebersteuert,
        FremdBasis is { } basis ? new Fremdbezug(basis, FremdPreisEuro, FremdMindestpreisEuro, FremdTransportEuro, FremdLieferzeitAt, FremdLieferant, FremdLieferantennummer, FremdArt, FremdPreisquelle, FremdPreisstand,
            FremdStaffel is null ? null : JsonSerializer.Deserialize<List<Preisstufe>>(FremdStaffel, DetailJson.Optionen)) : null,
        Zeitbezug, TeileJeAufspannung, Baustein is null ? null : JsonSerializer.Deserialize<Bausteineingabe>(Baustein, DetailJson.Optionen));
}

/// <summary>Materialposition einer Kalkulation (Tabelle <c>kalkulation.materialposition</c>), Felder wie <see cref="Materialposition"/>.</summary>
[ProtokollTeil("Material", Bezeichner = nameof(Bezeichnung))]
internal sealed class MaterialpositionEintrag
{
    public long Id { get; set; }

    public Guid KalkulationId { get; set; }

    public int Position { get; set; }

    public Materialart Art { get; set; }

    public string Bezeichnung { get; set; } = "";

    /// <summary>Artikelnummer des Einsatzmaterials (nur die Nummer, T5).</summary>
    public string? Artikel { get; set; }

    public string? Werkstoff { get; set; }

    public string? Form { get; set; }

    public decimal? Mass1 { get; set; }

    public decimal? Mass2 { get; set; }

    public decimal? Mass3 { get; set; }

    public decimal? Laenge { get; set; }

    public decimal? Breite { get; set; }

    public decimal? Endstaerke { get; set; }

    public decimal? DichteGcm3 { get; set; }

    public int TeileJeZuschnitt { get; set; } = 1;

    public decimal MengeJeTeil { get; set; } = 1m;

    public decimal VerschnittProzent { get; set; }

    public string Einheit { get; set; } = "KG";

    [Feldberechtigung(KalkulationBerechtigungen.Details)]
    public decimal? PreisEuro { get; set; }

    public Preisherkunft Preisherkunft { get; set; }

    public DateOnly? Preisstand { get; set; }

    public bool Beigestellt { get; set; }

    public decimal? KgJeZuschnitt { get; set; }

    [NichtProtokolliert]
    public string? Gewichtsweg { get; set; }

    [NichtProtokolliert]
    public string? Preisnachweis { get; set; }

    [NichtProtokolliert]
    public DateOnly? Preisstichtag { get; set; }

    /// <summary>Tag und Format des Verschnittplans, aus dem Rohmaß und Verschnitt stammen; null = von Hand.</summary>
    public string? Verschnittnachweis { get; set; }

    [NichtProtokolliert]
    public int? Verschnittmenge { get; set; }

    public static MaterialpositionEintrag Aus(Materialposition p, int position) => new()
    {
        Position = position,
        Art = p.Art,
        Bezeichnung = p.Bezeichnung,
        Artikel = p.Artikel,
        Werkstoff = p.Werkstoff,
        Form = p.Form,
        Mass1 = p.Mass1,
        Mass2 = p.Mass2,
        Mass3 = p.Mass3,
        Laenge = p.Laenge,
        Breite = p.Breite,
        Endstaerke = p.Endstaerke,
        DichteGcm3 = p.DichteGcm3,
        TeileJeZuschnitt = p.TeileJeZuschnitt,
        MengeJeTeil = p.MengeJeTeil,
        VerschnittProzent = p.VerschnittProzent,
        Einheit = p.Einheit,
        PreisEuro = p.PreisEuro,
        Preisherkunft = p.Preisherkunft,
        Preisstand = p.Preisstand,
        Beigestellt = p.Beigestellt,
        KgJeZuschnitt = p.KgJeZuschnitt,
        Gewichtsweg = p.Gewichtsweg,
        Preisnachweis = p.Preisnachweis,
        Preisstichtag = p.Preisstichtag,
        Verschnittnachweis = p.Verschnittnachweis,
        Verschnittmenge = p.Verschnittmenge,
    };

    public Materialposition ZuDomain() => new(Bezeichnung, Art, Artikel, Werkstoff, Form, Mass1, Mass2, Mass3, Laenge, Breite, Endstaerke, DichteGcm3,
        TeileJeZuschnitt, MengeJeTeil, VerschnittProzent, Einheit, PreisEuro, Preisherkunft, Preisstand, Beigestellt, KgJeZuschnitt, Gewichtsweg, Preisnachweis, Preisstichtag,
        Verschnittnachweis, Verschnittmenge);
}

/// <summary>
/// Richtpreis je Werkstoff in €/kg (Tabelle <c>kalkulation.materialrichtpreis</c>): Altwert aus der Zeit vor dem Modul
/// Preise. Er gilt, bis er in VK16 übernommen ist, und bleibt danach nur noch lesbar.
/// </summary>
[Protokolliert("Richtpreis", Schluessel = nameof(Werkstoff))]
internal sealed class RichtpreisEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Werkstoffnummer des Moduls Material (fachlicher Schlüssel, T5).</summary>
    public string Werkstoff { get; set; } = "";

    [Feldberechtigung(KalkulationBerechtigungen.Details), AuchBeimAnlegen]
    public decimal PreisEuro { get; set; }

    /// <summary>Tag, für den der Preis gilt (z. B. Datum der Preisliste).</summary>
    [AuchBeimAnlegen]
    public DateOnly Stand { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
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
