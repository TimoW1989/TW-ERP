using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Data;
using TwErp.Material.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Optimistic Concurrency: steigt mit jeder Änderung um 1.</summary>
internal interface IVersioniert
{
    int Version { get; set; }
}

/// <summary>Werte in jsonb-Spalten.</summary>
internal static class Fertigungsjson
{
    private static readonly JsonSerializerOptions Optionen = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() }, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static string Schreibe<T>(T wert) => JsonSerializer.Serialize(wert, Optionen);

    public static T? Lies<T>(string? text)
        where T : class => text is null ? null : JsonSerializer.Deserialize<T>(text, Optionen);
}

/// <summary>Was der Kundenauftrag inzwischen anders verlangt; die Arbeitsvorbereitung entscheidet.</summary>
/// <param name="Menge">Neue Menge; null = unverändert, ebenso die übrigen. 0 = dieser Auftrag wird nicht mehr gebraucht.</param>
/// <param name="Bestellt">Zur Menge: was der Kunde zur ganzen Position bestellt hat.</param>
internal sealed record Kundenwunsch(int? Menge = null, string? Artikel = null, string? Index = null, int? Kalkulation = null, int? Kalkulationsversion = null, bool Storno = false, decimal? Bestellt = null)
{
    [JsonIgnore]
    public bool Leer => this == new Kundenwunsch();
}

/// <summary>Was der Kundenauftrag zuletzt verlangte und hier berücksichtigt ist. Nur was davon abweicht, ist eine Änderung des Kunden; eigene Mengen und Termine der Arbeitsvorbereitung sind keine.</summary>
/// <param name="Menge">Was der Kunde von diesem Auftrag braucht; weicht die Menge des Auftrags ab, hat das ein Mensch entschieden.</param>
/// <param name="Geliefert">Nur an älteren ohne <paramref name="Versandt"/>: beim Anlegen schon geliefert.</param>
/// <param name="Angerechnet">Stück, die von Hand angelegte Fertigungsaufträge derselben Position beitragen; <paramref name="Menge"/> ist nur der Rest.</param>
/// <param name="Entbehrlich">Abgebrochen, weil die Menge schon gedeckt war. Braucht der Kunde wieder mehr, darf ein neuer entstehen.</param>
/// <param name="Versandt">Je Teillieferung, was beim letzten Abgleich versandt war.</param>
/// <param name="Ausgeliefert">Davon aus diesem Auftrag; es bleibt geliefert, auch wenn er abgebrochen wird.</param>
internal sealed record Kundenstand(int Menge, DateOnly? Termin, string? Artikel, string? Index, int Geliefert = 0, bool Storno = false, IReadOnlyList<Anrechnung>? Angerechnet = null, bool Entbehrlich = false,
    IReadOnlyList<Versandstand>? Versandt = null, decimal Ausgeliefert = 0m);

/// <summary>
/// Tabelle <c>fertigung.fertigungsauftrag</c>. Teil, Menge und Forderungen des Kunden sind ein Abbild und folgen den Stammdaten nicht. Kosten gibt es im ganzen Schema nicht.
/// </summary>
[Protokolliert(Objektart, Schluessel = nameof(Nummer))]
internal sealed class FertigungsauftragEintrag : IMandantEigen, IVersioniert
{
    /// <summary>Objektart im Änderungsprotokoll und bei den Aufgaben.</summary>
    public const string Objektart = "Fertigungsauftrag";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    /// <summary>Folgt aus den Arbeitsgängen. Nicht im Protokoll: Dort stünde sonst, wer wann gemeldet hat; das zeigen die Rückmeldungen unter Feldrecht.</summary>
    [NichtProtokolliert]
    public Fertigungsstatus Status { get; set; }

    [AuchBeimAnlegen]
    public Fertigungsart Art { get; set; }

    [AuchBeimAnlegen]
    public string? Artikel { get; set; }

    /// <summary>Immer zusammen mit dem Artikel (F5).</summary>
    [AuchBeimAnlegen]
    public string? ArtikelIndex { get; set; }

    public string? Zeichnungsnummer { get; set; }

    public string Bezeichnung { get; set; } = "";

    public string? Werkstoff { get; set; }

    public string? Masse { get; set; }

    public string? Oberflaeche { get; set; }

    /// <summary>Losmenge: was gut herauskommen soll.</summary>
    [AuchBeimAnlegen]
    public int Menge { get; set; }

    public int Einstellteile { get; set; }

    public decimal AusschussProzent { get; set; }

    /// <summary>Menge am ersten Arbeitsgang.</summary>
    public int Fertigungsmenge { get; set; }

    public DateOnly? Endtermin { get; set; }

    [Feldberechtigung(FertigungFeldrechte.KundeSehen)]
    public string? Partner { get; set; }

    [Feldberechtigung(FertigungFeldrechte.KundeSehen)]
    public string? Kunde { get; set; }

    [Feldberechtigung(FertigungFeldrechte.KundeSehen)]
    public string? Bestellnummer { get; set; }

    [AuchBeimAnlegen]
    [Feldberechtigung(FertigungFeldrechte.KundeSehen)]
    public string? Auftrag { get; set; }

    [AuchBeimAnlegen]
    [Feldberechtigung(FertigungFeldrechte.KundeSehen)]
    public int? Auftragsposition { get; set; }

    [AuchBeimAnlegen]
    [Feldberechtigung(FertigungFeldrechte.KundeSehen)]
    public int? Einteilung { get; set; }

    /// <summary>Aus dem Kundenauftrag angelegt; je Teillieferung gibt es davon höchstens einen, auch wenn er abgebrochen ist.</summary>
    [NichtProtokolliert]
    public bool Selbsttaetig { get; set; }

    [AuchBeimAnlegen]
    public int? Kalkulation { get; set; }

    [AuchBeimAnlegen]
    public int? Kalkulationsversion { get; set; }

    public bool Beistellung { get; set; }

    public bool Erstmuster { get; set; }

    /// <summary>Verlangte Zeugnisart in Klartext.</summary>
    public string? Zeugnis { get; set; }

    /// <summary>jsonb: Forderungen des Kunden, wie sie beim Anlegen galten.</summary>
    [OhneWert]
    public string Forderungen { get; set; } = "[]";

    /// <summary>jsonb: <see cref="Kundenwunsch"/>, solange er nicht entschieden ist.</summary>
    [NichtProtokolliert]
    public string? Wunsch { get; set; }

    /// <summary>jsonb: <see cref="Persistenz.Kundenstand"/>; null, solange er dem Auftrag selbst gleicht.</summary>
    [NichtProtokolliert]
    public string? Kundenstand { get; set; }

    [AuchBeimAnlegen]
    public string? Bemerkung { get; set; }

    /// <summary>Charge der gefertigten Teile; entsteht mit der ersten Rückmeldung eines chargenpflichtigen Artikels und bleibt. Nicht im Protokoll, sonst stünde dort, wer sie gemeldet hat.</summary>
    [NichtProtokolliert]
    public string? Fertigungslos { get; set; }

    /// <summary>Zeichnungsindex, der inzwischen der aktuelle ist und über den die Arbeitsvorbereitung noch nicht entschieden hat.</summary>
    public string? NeuerIndex { get; set; }

    /// <summary>Fertigungslos und Reststücke sind im Modul Material noch nicht auf diesem Stand; der nächste Lauf holt es nach.</summary>
    [NichtProtokolliert]
    public bool AbgleichOffen { get; set; }

    /// <summary>Was dem Abgleich im Modul Material im Weg steht; null = nichts. Solange es dasteht, versucht es der Lauf weiter.</summary>
    [NichtProtokolliert]
    public string? Abgleichhindernis { get; set; }

    /// <summary>Steigt, wenn sich ändert, was auf der Karte steht; ältere Karten gelten dann nicht mehr.</summary>
    [NichtProtokolliert]
    public int Kartenstand { get; set; } = 1;

    public string? FreigegebenVon { get; set; }

    public DateTimeOffset? FreigegebenAm { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? BeendetAm { get; set; }

    public string? Abbruchgrund { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; } = 1;

    /// <summary>Gerechnete Spalte der Datenbank.</summary>
    [NichtProtokolliert]
    public string Suche { get; set; } = "";

    /// <summary>Kunde und Bestellnummer; durchsucht nur, wer sie sehen darf.</summary>
    [NichtProtokolliert]
    public string Kundensuche { get; set; } = "";

    public List<ArbeitsgangEintrag> Arbeitsgaenge { get; } = [];

    public List<MaterialEintrag> Material { get; } = [];

    public List<HaltEintrag> Halte { get; } = [];

    public List<KarteEintrag> Karten { get; } = [];

    /// <summary>Alle Buchungen, auch zurückgenommene und die Gegenbuchungen dazu. Nicht im Protokoll: Dort stünde, wer wann gescannt hat. Die Buchungen selbst bleiben stehen und zeigen es unter Feldrecht.</summary>
    [NichtProtokolliert]
    public List<MaterialeinsatzEintrag> Einsaetze { get; } = [];

    /// <summary>Geltende Zuordnungen und Reste.</summary>
    public IReadOnlyList<MaterialeinsatzEintrag> Gebucht => [.. Einsaetze.Where(e => e.Art != Materialbuchung.Storno && !Einsaetze.Exists(s => s.Storniert == e.Id)).OrderBy(e => e.Zeit).ThenBy(e => e.Id)];

    /// <summary>Chargen, aus denen der Auftrag gefertigt wird; eine ganz zurückgelegte zählt nicht mehr.</summary>
    public IReadOnlyList<string> Chargen => [.. Gebucht.Select(e => e.Charge).OfType<string>().Distinct(StringComparer.Ordinal).Where(c => NettoKg(c) > Materialregel.RundungKg).Order(StringComparer.Ordinal)];

    /// <summary>Zugeordnet aus dieser Charge, ohne was davon zurückgelegt ist.</summary>
    public decimal NettoKg(string charge) => Gebucht.Where(e => e.Charge == charge).Sum(e => e.Art == Materialbuchung.Einsatz ? e.MasseKg : -e.AbzugKg);

    /// <summary>Kunde oder Teil schließen Regenerat aus.</summary>
    public bool NurNeuware(IReadOnlyDictionary<string, ArtikelInfo> artikel) => (Fertigungsjson.Lies<List<Kundenforderung>>(Forderungen) ?? []).Exists(f => f is { Art: "Rezyklat", Wert: "Gesperrt" })
        || (Artikel is { } teil && artikel.GetValueOrDefault(teil)?.Rezyklat == "Neuware");

    /// <summary>Reststücke, die noch ohne Aufkleber daliegen.</summary>
    public IReadOnlyList<string> OhneAufkleber => [.. Gebucht.Where(e => e is { Restcharge: not null, GedrucktAm: null }).Select(e => e.Restcharge!)];

    /// <summary>In der Reihenfolge der Fertigung.</summary>
    public IReadOnlyList<ArbeitsgangEintrag> Folge => [.. Arbeitsgaenge.OrderBy(g => g.Folge).ThenBy(g => g.Nummer, StringComparer.Ordinal)];

    public ArbeitsgangEintrag? Letzter => Folge.LastOrDefault(g => g.Status != Gangstatus.Entfallen);

    /// <summary>Stück, die in der Fertigung sind oder waren: so viele, wie der Arbeitsgang mit den meisten gemeldet hat.</summary>
    public int Gemeldet => Arbeitsgaenge.Select(g => g.Mengen.Summe).DefaultIfEmpty().Max();

    public bool Begonnen => Arbeitsgaenge.Exists(g => g.Status != Gangstatus.Offen && g.Status != Gangstatus.Entfallen);

    public Kundenstand Stand
    {
        get => Fertigungsjson.Lies<Kundenstand>(Kundenstand) ?? new(Menge, Endtermin, Artikel, ArtikelIndex);
        set => Kundenstand = Fertigungsjson.Schreibe(value);
    }

    public Kundenwunsch? Offen => Fertigungsjson.Lies<Kundenwunsch>(Wunsch);

    /// <summary>
    /// Gute Stück, die nach den fertig gemeldeten Arbeitsgängen zur Auftragsmenge fehlen. Was ein Arbeitsgang nicht gut weitergibt, kann keiner danach ersetzen, deshalb zählt der mit den wenigsten guten.
    /// Über eine offene Kundenänderung wird zuerst entschieden, danach stimmt die Menge vielleicht.
    /// </summary>
    public int Fehlmenge => !Fertigungsregeln.Meldbar(Status) || Wunsch is not null || Arbeitsgaenge.Where(g => g.Status == Gangstatus.Fertig).Min(g => (int?)g.Gut) is not { } gut ? 0 : Mengenregeln.Fehlmenge(Menge, gut, Unterlieferung);

    /// <summary>So viel Prozent weniger nimmt der Kunde an; ohne Vorgabe zählt die Menge genau.</summary>
    private decimal Unterlieferung => (Fertigungsjson.Lies<List<Kundenforderung>>(Forderungen) ?? []).Find(f => f.Art == "Unterlieferung") is { } f && decimal.TryParse(f.Wert, NumberStyles.Number, CultureInfo.InvariantCulture, out var prozent) ? prozent : 0m;

    /// <summary>Der vorige Arbeitsgang, der nicht entfällt.</summary>
    public ArbeitsgangEintrag? Vorher(ArbeitsgangEintrag g) => Folge.TakeWhile(x => x.Id != g.Id).LastOrDefault(x => x.Status != Gangstatus.Entfallen);

    public ArbeitsgangEintrag? Nachher(ArbeitsgangEintrag g) => Folge.SkipWhile(x => x.Id != g.Id).Skip(1).FirstOrDefault(x => x.Status != Gangstatus.Entfallen);

    /// <summary>Stück, die der Arbeitsgang höchstens bekommt.</summary>
    public int Eingang(ArbeitsgangEintrag g) => Vorher(g)?.Gut ?? Fertigungsmenge;

    /// <summary>Nach einer größeren Menge: Ist der erste Arbeitsgang schon fertig gemeldet, fehlen dort Stück. Fertige Arbeitsgänge gehen dann weiter, sonst ließe sich die Mehrmenge nirgends melden.</summary>
    public void Weiterfertigen()
    {
        if (Folge.FirstOrDefault(g => g.Status != Gangstatus.Entfallen) is not { Status: Gangstatus.Fertig } erster || erster.Mengen.Summe >= Fertigungsmenge)
        {
            return;
        }
        foreach (var g in Arbeitsgaenge.Where(g => g.Status == Gangstatus.Fertig))
        {
            g.Status = Gangstatus.Unterbrochen;
            g.Version++;
        }
        Status = Fertigungsregeln.Status(Status, Folge.Select(g => g.Status));
    }

    public void Mengen(int menge, int einstellteile, decimal ausschuss)
    {
        (Menge, Einstellteile, AusschussProzent) = (menge, einstellteile, ausschuss);
        Fertigungsmenge = Kernel.Mengen.Losrechnung.Fertigungsmenge(menge, einstellteile, ausschuss);
    }

    /// <summary>Was auf der Karte steht, hat sich geändert: Die gedruckten gelten nicht mehr.</summary>
    public void KartenUngueltig(DateTimeOffset jetzt)
    {
        if (Karten.Exists(k => k.ErsetztAm is null))
        {
            Kartenstand++;
            Karten.Where(k => k.ErsetztAm is null).ToList().ForEach(k => k.ErsetztAm = jetzt);
        }
    }
}

/// <summary>Tabelle <c>fertigung.arbeitsgang</c>. Schlüssel und Nummer bleiben, auch wenn davor einer eingefügt wird.</summary>
[ProtokollTeil("Arbeitsgang", Bezeichner = nameof(Nummer))]
internal sealed class ArbeitsgangEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid FertigungsauftragId { get; set; }

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [NichtProtokolliert]
    public int Folge { get; set; }

    public string Bezeichnung { get; set; } = "";

    public string? Arbeitsplatz { get; set; }

    /// <summary>Gruppe des Arbeitsplatzes beim Anlegen, für Filter und Betriebsart.</summary>
    [NichtProtokolliert]
    public string? Gruppe { get; set; }

    [Feldberechtigung(FertigungFeldrechte.VorgabezeitSehen)]
    public decimal RuestzeitMin { get; set; }

    [Feldberechtigung(FertigungFeldrechte.VorgabezeitSehen)]
    public decimal StueckzeitMin { get; set; }

    /// <summary>Teile je Zuschnitt oder Aufspannung, auf die sich die Stückzeit bezieht; 1 = je Teil.</summary>
    public int TeileJeEinheit { get; set; } = 1;

    /// <summary>1 = ein Bediener je Maschine, 0 = läuft mannlos.</summary>
    public decimal Bedienanteil { get; set; } = 1m;

    /// <summary>Macht ein Fremdbearbeiter.</summary>
    public bool Fremd { get; set; }

    public int? LieferzeitAt { get; set; }

    /// <summary>Zeile der Kalkulation; zusammen mit deren Nummer und Version am Auftrag die Herkunft.</summary>
    [NichtProtokolliert]
    public int? Kalkulationszeile { get; set; }

    /// <summary>Name des Maschinenprogramms.</summary>
    public string? Programm { get; set; }

    /// <summary>Schlüssel der Werkzeugliste, mit der Version als Stand von damals.</summary>
    public string? Werkzeugliste { get; set; }

    public int? Werkzeuglistenversion { get; set; }

    /// <summary>Werkzeuge aus der Detailkalkulation in Klartext, bis es eine Werkzeugliste gibt.</summary>
    [NichtProtokolliert]
    public string? Werkzeuge { get; set; }

    public string? Pruefmitteltyp { get; set; }

    /// <summary>Die Rückmeldung verlangt eine Person, z. B. für den Nachweis beim Schweißen.</summary>
    public bool PersonErfassen { get; set; }

    [NichtProtokolliert]
    public Gangstatus Status { get; set; }

    [NichtProtokolliert]
    public Zeitphase? Phase { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? LaeuftSeit { get; set; }

    [NichtProtokolliert]
    public bool Geruestet { get; set; }

    [NichtProtokolliert]
    public int Gut { get; set; }

    [NichtProtokolliert]
    public int Ausschuss { get; set; }

    [NichtProtokolliert]
    public int Nacharbeit { get; set; }

    [NichtProtokolliert]
    public int Klaerung { get; set; }

    [NichtProtokolliert]
    public decimal IstRuestenMin { get; set; }

    [NichtProtokolliert]
    public decimal IstFertigenMin { get; set; }

    [NichtProtokolliert]
    public decimal IstUngetrenntMin { get; set; }

    /// <summary>Steigt mit jeder Meldung; das Gerät nennt den Stand, den es gezeigt hat.</summary>
    public int Version { get; set; } = 1;

    public List<PruefpflichtEintrag> Pruefpflichten { get; } = [];

    public Mengenstand Mengen
    {
        get => new(Gut, Ausschuss, Nacharbeit, Klaerung);
        set => (Gut, Ausschuss, Nacharbeit, Klaerung) = (value.Gut, value.Ausschuss, value.Nacharbeit, value.Klaerung);
    }

    public decimal IstMin => IstRuestenMin + IstFertigenMin + IstUngetrenntMin;

    public void Zeit(Zeitphase? phase, decimal minuten)
    {
        switch (phase)
        {
            case Zeitphase.Ruesten:
                IstRuestenMin += minuten;
                break;
            case Zeitphase.Fertigen:
                IstFertigenMin += minuten;
                break;
            case Zeitphase.Ungetrennt:
                IstUngetrenntMin += minuten;
                break;
        }
    }
}

/// <summary>Tabelle <c>fertigung.pruefpflicht</c>: was am Arbeitsgang zu prüfen ist. Eine Liste, damit jede Prüfart Platz hat; ausgewertet wird sie erst mit der Qualität.</summary>
[ProtokollTeil("Prüfpflicht", Bezeichner = nameof(Art))]
internal sealed class PruefpflichtEintrag : IMandantEigen
{
    public const string Erstteil = "Erstteil";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid ArbeitsgangId { get; set; }

    /// <summary>Kennung der Prüfart, z. B. <see cref="Erstteil"/>.</summary>
    public string Art { get; set; } = "";

    public bool Pflicht { get; set; } = true;

    /// <summary>Woher die Pflicht kommt, in Klartext.</summary>
    public string Herkunft { get; set; } = "";
}

/// <summary>Tabelle <c>fertigung.materialposition</c>: Bedarf je Werkstoff oder eigengefertigtem Unterteil.</summary>
[ProtokollTeil("Material", Bezeichner = nameof(Zeile))]
internal sealed class MaterialEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid FertigungsauftragId { get; set; }

    [NichtProtokolliert]
    public int Zeile { get; set; }

    public string Bezeichnung { get; set; } = "";

    public string? Artikel { get; set; }

    public string? ArtikelIndex { get; set; }

    public string? Werkstoff { get; set; }

    public string? Masse { get; set; }

    /// <summary>Null bei fester Menge je Teil.</summary>
    public int? TeileJeZuschnitt { get; set; }

    public decimal? KgJeZuschnitt { get; set; }

    public decimal MengeJeTeil { get; set; }

    public string Einheit { get; set; } = "STK";

    public decimal VerschnittProzent { get; set; }

    public bool Beigestellt { get; set; }

    /// <summary>Kalkulation des eigengefertigten Unterteils; null bei zugekauftem Material.</summary>
    [NichtProtokolliert]
    public int? Unterteil { get; set; }

    public Materialbedarf Bedarf(int fertigungsmenge) => TeileJeZuschnitt is { } je
        ? Mengenregeln.Zuschnitte(fertigungsmenge, je, KgJeZuschnitt, VerschnittProzent) : Mengenregeln.JeTeil(fertigungsmenge, MengeJeTeil, VerschnittProzent);
}

/// <summary>Tabelle <c>fertigung.halt</c>: je Auslöser höchstens eine Zeile, die beim Aufheben verschwindet; das Protokoll behält sie.</summary>
[ProtokollTeil("Halt", Bezeichner = nameof(Grund))]
internal sealed class HaltEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid FertigungsauftragId { get; set; }

    /// <summary>Objekt, wegen dem der Auftrag ruht.</summary>
    [NichtProtokolliert]
    public string Modul { get; set; } = "";

    [NichtProtokolliert]
    public string Objektart { get; set; } = "";

    [NichtProtokolliert]
    public string Schluessel { get; set; } = "";

    [AuchBeimAnlegen]
    public string Grund { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset Seit { get; set; }
}

/// <summary>Tabelle <c>fertigung.karte</c>: gedruckte Karten; ihre Nummer steht im Code und wird je Auftrag nie wieder vergeben.</summary>
[ProtokollTeil("Karte", Bezeichner = nameof(Nummer))]
internal sealed class KarteEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid FertigungsauftragId { get; set; }

    [NichtProtokolliert]
    public int Nummer { get; set; }

    [NichtProtokolliert]
    public int Stand { get; set; }

    /// <summary>Behälter <c>Behaelter</c> von <see cref="Von"/>.</summary>
    [NichtProtokolliert]
    public int Behaelter { get; set; } = 1;

    [NichtProtokolliert]
    public int Von { get; set; } = 1;

    [NichtProtokolliert]
    public DateTimeOffset GedrucktAm { get; set; }

    /// <summary>Chargen, die auf der Karte stehen; null = keine genannt.</summary>
    [NichtProtokolliert]
    public string? Chargen { get; set; }

    public DateTimeOffset? ErsetztAm { get; set; }
}

/// <summary>
/// Tabelle <c>fertigung.materialeinsatz</c>: welche Charge in welchen Auftrag ging und was davon zurückkam. Hier wird nur angefügt; Zurücknehmen ist eine Gegenbuchung. Ein Bestand ist das nicht.
/// </summary>
internal sealed class MaterialeinsatzEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Vom Gerät erzeugt; derselbe Scan bucht nie zweimal.</summary>
    public Guid Schluessel { get; set; }

    public Guid FertigungsauftragId { get; set; }

    /// <summary>Materialposition; ohne Fremdschlüssel, weil sich der Plan später ändern darf.</summary>
    public Guid? MaterialId { get; set; }

    public Materialbuchung Art { get; set; }

    /// <summary>Abbild: Artikel oder, ohne ihn, die Bezeichnung des Materials.</summary>
    public string Material { get; set; } = "";

    /// <summary>null bei Material ohne Charge.</summary>
    public string? Charge { get; set; }

    public decimal Menge { get; set; }

    public string Einheit { get; set; } = "";

    /// <summary>Beim Rest dessen eigenes Gewicht.</summary>
    public decimal MasseKg { get; set; }

    /// <summary>Nur beim Rest: was davon den Einsatz mindert; siehe <see cref="Materialregel.Restabzug"/>.</summary>
    public decimal AbzugKg { get; set; }

    /// <summary>Nur beim Rest: Nummer der neuen Charge.</summary>
    public string? Restcharge { get; set; }

    public decimal? LaengeMm { get; set; }

    public decimal? BreiteMm { get; set; }

    /// <summary>Tatsächliche Dicke, nicht die Nenndicke.</summary>
    public decimal? DickeMm { get; set; }

    /// <summary>Maß des Rests in Klartext.</summary>
    public string? Masse { get; set; }

    /// <summary>Einzige Spalte, die sich nachträglich füllt: Der Aufkleber ist gedruckt.</summary>
    public DateTimeOffset? GedrucktAm { get; set; }

    public DateTimeOffset Zeit { get; set; }

    /// <summary>Anmeldename; sichtbar nur mit <c>fertigung.melder.sehen</c>.</summary>
    public string Melder { get; set; } = "";

    public int? Karte { get; set; }

    /// <summary>Nur beim Storno: die zurückgenommene Buchung.</summary>
    public Guid? Storniert { get; set; }

    /// <summary>Warum mehr zugeordnet ist, als da war, oder warum zurückgenommen wurde.</summary>
    public string? Grund { get; set; }
}

/// <summary>
/// Tabelle <c>fertigung.rueckmeldung</c>: Hier wird nur angefügt. Eine Korrektur ist eine Gegenbuchung, die auf die alte Meldung zeigt.
/// </summary>
internal sealed class RueckmeldungEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Vom Gerät erzeugt; dieselbe Meldung bucht nie zweimal.</summary>
    public Guid Schluessel { get; set; }

    public Guid FertigungsauftragId { get; set; }

    public Guid ArbeitsgangId { get; set; }

    /// <summary>Reihenfolge am Arbeitsgang: seine Version nach der Meldung.</summary>
    public int Stand { get; set; }

    public Meldungsart Art { get; set; }

    public DateTimeOffset Zeit { get; set; }

    public Meldequelle Quelle { get; set; }

    /// <summary>Anmeldename; sichtbar nur mit <c>fertigung.melder.sehen</c>.</summary>
    public string Melder { get; set; } = "";

    /// <summary>Nur wenn der Arbeitsgang sie verlangt.</summary>
    public string? Person { get; set; }

    public Zeitphase? Phase { get; set; }

    public DateTimeOffset? ZeitVon { get; set; }

    /// <summary>Ohne Pausen; beim Storno negativ.</summary>
    public decimal DauerMin { get; set; }

    /// <summary>Grund einer Unterbrechung oder Störung, Schlüssel aus dem Katalog.</summary>
    public string? Grund { get; set; }

    /// <summary>Warum mehr gemeldet ist, als da war, oder warum storniert wurde.</summary>
    public string? Begruendung { get; set; }

    /// <summary>Warum mehr Stück gemeldet sind, als Material zugeordnet war.</summary>
    public string? Materialgrund { get; set; }

    public string? Bemerkung { get; set; }

    /// <summary>Gemeinsamer Vorgang mehrerer Aufträge: Nest, Ofencharge, Pressung.</summary>
    public Guid? Sammelgang { get; set; }

    public int? Karte { get; set; }

    /// <summary>Nur beim Storno: die zurückgenommene Meldung.</summary>
    public Guid? Storniert { get; set; }

    /// <summary>jsonb: Stand des Arbeitsgangs davor; das Storno stellt ihn wieder her.</summary>
    public string Vorstand { get; set; } = "{}";

    public List<RueckmeldezeileEintrag> Zeilen { get; } = [];
}

/// <summary>Zustand eines Arbeitsgangs ohne Mengen und Zeiten.</summary>
internal sealed record Gangzustand(Gangstatus Status, Zeitphase? Phase, DateTimeOffset? LaeuftSeit, bool Geruestet);

/// <summary>Tabelle <c>fertigung.rueckmeldung_zeile</c>: Menge je Topf und Grund, beim Storno mit umgekehrten Vorzeichen.</summary>
internal sealed class RueckmeldezeileEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid RueckmeldungId { get; set; }

    public Mengentopf Topf { get; set; }

    public int Menge { get; set; }

    public string? Grund { get; set; }
}

/// <summary>Tabelle <c>fertigung.grund</c>: eigene und geänderte Gründe; die ab Werk stehen in <see cref="Grundregeln.AbWerk"/>. Gelöscht wird keiner, denn an alten Meldungen steht sein Schlüssel.</summary>
[Protokolliert("Grund", Schluessel = nameof(Schluessel))]
internal sealed class GrundEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Schluessel { get; set; } = "";

    [AuchBeimAnlegen]
    public Grundart Art { get; set; }

    [AuchBeimAnlegen]
    public string Bezeichnung { get; set; } = "";

    public bool Gesperrt { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>Tabelle <c>fertigung.ohne_auftrag</c>: Position eines Kundenauftrags, die ohne Fertigungsauftrag gefertigt wird, etwa mit Papier von vor der Einführung. Zurücknehmen löscht die Zeile; das Protokoll behält beides.</summary>
[Protokolliert("Position ohne Fertigungsauftrag", Schluessel = nameof(Bezug))]
internal sealed class OhneAuftragEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Auftrag { get; set; } = "";

    [NichtProtokolliert]
    public int Auftragsposition { get; set; }

    public string Bezug => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Auftrag}/{Auftragsposition}");

    [NichtProtokolliert]
    public string Von { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset Am { get; set; }
}

/// <summary>Tabelle <c>fertigung.einstellung</c>: höchstens eine Zeile je Mandant; ohne sie gelten die Werte ab Werk.</summary>
[Protokolliert("Einstellung")]
internal sealed class EinstellungEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Arbeitsplatzgruppen, die nur „Fertig“ melden; sonst Start und Ende.</summary>
    public string[] NurFertig { get; set; } = [];

    /// <summary>Arbeitsplatzgruppen, deren Rückmeldung eine Person verlangt.</summary>
    public string[] MitPerson { get; set; } = [];

    /// <summary>Übergang nach der Einführung: Bis zu diesem Tag (einschließlich) lassen sich Stück auch ohne Charge melden. null = Chargenpflicht gilt.</summary>
    public DateOnly? OhneChargeBis { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}
