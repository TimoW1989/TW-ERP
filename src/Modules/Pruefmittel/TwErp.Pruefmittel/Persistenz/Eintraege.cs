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

    // ---- Vorgabe für das Messprotokoll ----

    public Entscheidungsregel Regel { get; set; }

    /// <summary>Messunsicherheit der Kalibrierung im Haus in <see cref="Einheit"/>; eingetragen, nicht berechnet.</summary>
    public decimal? Messunsicherheit { get; set; }

    public decimal? TemperaturVon { get; set; }

    public decimal? TemperaturBis { get; set; }

    public decimal? FeuchteBis { get; set; }

    /// <summary>Schlüssel der Typen, von denen je ein Normal verlangt ist, siehe <see cref="Normalliste"/>.</summary>
    public string? GeforderteNormale { get; set; }

    public List<MesspunktEintrag> Messpunkte { get; } = [];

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

    /// <summary>Nur mit geladenen <see cref="Messpunkte"/>.</summary>
    [NichtProtokolliert]
    public Kalibrierplan Plan
    {
        get => new(Regel, Messunsicherheit, TemperaturVon, TemperaturBis, FeuchteBis, Normalliste.Lies(GeforderteNormale), [.. Messpunkte.OrderBy(m => m.Nr).Select(m => new Planpunkt(m.Soll, m.Grenze, m.Text))]);
        set
        {
            (Regel, Messunsicherheit, TemperaturVon, TemperaturBis, FeuchteBis, GeforderteNormale) = (value.Regel, value.Unsicherheit, value.TemperaturVon, value.TemperaturBis, value.FeuchteBis, Normalliste.Schreib(value.Normale));
            Planpunkte.Setzen(Messpunkte, value.Punkte);
        }
    }
}

/// <summary>Messpunkt einer Vorgabe, am Prüfmittel oder am Typ.</summary>
internal interface IPlanpunkt
{
    int Nr { get; set; }

    decimal Soll { get; set; }

    decimal? Grenze { get; set; }

    string? Text { get; set; }
}

internal static class Planpunkte
{
    /// <summary>Ändert vorhandene Zeilen, statt sie zu ersetzen: Das Protokoll nennt so nur, was anders ist.</summary>
    public static void Setzen<T>(List<T> zeilen, IReadOnlyList<Planpunkt> punkte)
        where T : IPlanpunkt, new()
    {
        zeilen.RemoveAll(z => z.Nr > punkte.Count);
        foreach (var (punkt, nr) in punkte.Select((p, i) => (p, i + 1)))
        {
            var zeile = zeilen.Find(z => z.Nr == nr);
            if (zeile is null)
            {
                zeilen.Add(zeile = new() { Nr = nr });
            }
            (zeile.Soll, zeile.Grenze, zeile.Text) = (punkt.Soll, punkt.Grenze, punkt.Text);
        }
    }
}

/// <summary>Typschlüssel in einer Textspalte; im Änderungsprotokoll steht so eine lesbare Zeile.</summary>
internal static class Normalliste
{
    private const string Trenner = ", ";

    public const int MaxLaenge = Kalibrierplan.NormaleMax * (Pruefmittelregeln.TypMaxLaenge + 2);

    public static IReadOnlyList<string> Lies(string? text) => text?.Split(Trenner, StringSplitOptions.RemoveEmptyEntries) ?? [];

    public static string? Schreib(IReadOnlyList<string> schluessel) => schluessel.Count == 0 ? null : string.Join(Trenner, schluessel);
}

/// <summary>Tabelle <c>pruefmittel.messpunkt</c>: Messpunkte im Kalibrierplan eines Prüfmittels.</summary>
[ProtokollTeil("Messpunkt", Bezeichner = nameof(Nr))]
internal sealed class MesspunktEintrag : IMandantEigen, IPlanpunkt
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string MandantNummer { get; set; } = "";

    public Guid PruefmittelId { get; set; }

    [NichtProtokolliert]
    public int Nr { get; set; }

    public decimal Soll { get; set; }

    /// <summary>null = Fehlergrenze des Prüfmittels.</summary>
    public decimal? Grenze { get; set; }

    public string? Text { get; set; }
}

internal enum Vorgangsstatus
{
    /// <summary>Messprotokoll begonnen, noch nicht fertig gemessen; höchstens eines je Prüfmittel.</summary>
    InArbeit,

    /// <summary>Eingetragen, noch nicht bewertet; ändert nichts am Prüfmittel.</summary>
    Erfasst,
    Abgeschlossen,
    Storniert,
}

/// <summary>
/// Tabelle <c>pruefmittel.kalibriervorgang</c>. Abgeschlossen unveränderlich. Mit Messprotokoll (PM11) hängen Messwerte und Normale daran, und alle Vorgaben des Plans stehen als Stand vom Beginn im Vorgang.
/// </summary>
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
    public Vorgangsstatus Status { get; set; } = Vorgangsstatus.Erfasst;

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

    /// <summary>Leer bei Kalibrierungen aus einer Sendung: Dort stehen die Kosten an der Position, siehe <see cref="PositionEintrag.KostenEuro"/>.</summary>
    [Feldberechtigung(PruefmittelFeldrechte.KostenSehen)]
    public decimal? KostenEuro { get; set; }

    /// <summary>Nummer der Sendung, mit der das Prüfmittel zu dieser Kalibrierung beim Labor war.</summary>
    [NichtProtokolliert]
    public string? Sendung { get; set; }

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

    // ---- Messprotokoll ----

    /// <summary>Die Urteile folgen aus den Messwerten und lassen sich nicht von Hand eintragen.</summary>
    [NichtProtokolliert]
    public bool MitProtokoll { get; set; }

    [NichtProtokolliert]
    public Entscheidungsregel? Regel { get; set; }

    public decimal? Messunsicherheit { get; set; }

    public decimal? Temperatur { get; set; }

    [NichtProtokolliert]
    public decimal? TemperaturVon { get; set; }

    [NichtProtokolliert]
    public decimal? TemperaturBis { get; set; }

    public decimal? Feuchte { get; set; }

    [NichtProtokolliert]
    public decimal? FeuchteBis { get; set; }

    [NichtProtokolliert]
    public string? GeforderteNormale { get; set; }

    /// <summary>Nach dem ersten Messen eingestellt; dann zählt die zweite Spalte für „hinterlassen“.</summary>
    public bool Justiert { get; set; }

    /// <summary>Warum nicht eindeutige Messpunkte als bestanden gelten (nur Schutzband).</summary>
    public string? Entscheidungsgrund { get; set; }

    public List<MesswertEintrag> Messwerte { get; } = [];

    public List<VerwendetesNormalEintrag> Normale { get; } = [];

    public int Version { get; set; }
}

/// <summary>Tabelle <c>pruefmittel.messwert</c>: ein Messpunkt des Protokolls mit Soll und Grenze als Stand vom Beginn.</summary>
[ProtokollTeil("Messpunkt", Bezeichner = nameof(Nr))]
internal sealed class MesswertEintrag : IMandantEigen
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string MandantNummer { get; set; } = "";

    public Guid VorgangId { get; set; }

    [NichtProtokolliert]
    public int Nr { get; set; }

    [NichtProtokolliert]
    public string? Text { get; set; }

    [NichtProtokolliert]
    public decimal Soll { get; set; }

    [NichtProtokolliert]
    public decimal Grenze { get; set; }

    public decimal? Vorgefunden { get; set; }

    public decimal? Hinterlassen { get; set; }
}

/// <summary>Tabelle <c>pruefmittel.verwendetes_normal</c>: Rückführung als Stand vom Messen. Kein Fremdschlüssel: Der Nachweis bleibt, auch wenn sich am Normal etwas ändert.</summary>
[ProtokollTeil("Normal", Bezeichner = nameof(Nummer))]
internal sealed class VerwendetesNormalEintrag : IMandantEigen
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string MandantNummer { get; set; } = "";

    public Guid VorgangId { get; set; }

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public string? Typ { get; set; }

    public string? Seriennummer { get; set; }

    /// <summary>Vorgang, mit dem das Normal selbst zuletzt bestanden hat.</summary>
    public string Kalibrierung { get; set; } = "";

    public string? Zeugnisnummer { get; set; }

    /// <summary>Labor oder Prüfer dieser Kalibrierung.</summary>
    public string? Labor { get; set; }

    public DateOnly KalibriertAm { get; set; }

    public DateOnly? GueltigBis { get; set; }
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

    // ---- Vorgabe für das Messprotokoll ----

    /// <summary>false = noch nie gepflegt: Dann gilt bei mitgelieferten Typen die Vorgabe ab Werk.</summary>
    [NichtProtokolliert]
    public bool MitPlan { get; set; }

    public Entscheidungsregel Regel { get; set; }

    /// <summary>Messunsicherheit der Kalibrierung im Haus in <see cref="Einheit"/>; eingetragen, nicht berechnet.</summary>
    public decimal? Messunsicherheit { get; set; }

    public decimal? TemperaturVon { get; set; }

    public decimal? TemperaturBis { get; set; }

    public decimal? FeuchteBis { get; set; }

    /// <summary>Schlüssel der Typen, von denen je ein Normal verlangt ist, siehe <see cref="Normalliste"/>.</summary>
    public string? GeforderteNormale { get; set; }

    public List<TypmesspunktEintrag> Messpunkte { get; } = [];

    public int Version { get; set; }

    /// <summary>Nur mit geladenen <see cref="Messpunkte"/>.</summary>
    [NichtProtokolliert]
    public Kalibrierplan Plan
    {
        get => new(Regel, Messunsicherheit, TemperaturVon, TemperaturBis, FeuchteBis, Normalliste.Lies(GeforderteNormale), [.. Messpunkte.OrderBy(m => m.Nr).Select(m => new Planpunkt(m.Soll, m.Grenze, m.Text))]);
        set
        {
            (Regel, Messunsicherheit, TemperaturVon, TemperaturBis, FeuchteBis, GeforderteNormale) = (value.Regel, value.Unsicherheit, value.TemperaturVon, value.TemperaturBis, value.FeuchteBis, Normalliste.Schreib(value.Normale));
            Planpunkte.Setzen(Messpunkte, value.Punkte);
        }
    }

    [NichtProtokolliert]
    public Pruefmitteltyp Typ => new(Schluessel, Bezeichnung, Messgroesse, Klasse, Weg, IntervallMonate, Einheit, MessbereichVon, MessbereichBis, Aufloesung, FehlergrenzeFest is { } a ? new(a, FehlergrenzeJeLaenge ?? 0m) : null, VorEinsatz, Richtlinie, Gesperrt,
        MitPlan ? Plan : null);
}

/// <summary>Tabelle <c>pruefmittel.typmesspunkt</c>: Messpunkte in der Vorlage eines Typs.</summary>
[ProtokollTeil("Messpunkt", Bezeichner = nameof(Nr))]
internal sealed class TypmesspunktEintrag : IMandantEigen, IPlanpunkt
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string MandantNummer { get; set; } = "";

    public Guid TypId { get; set; }

    [NichtProtokolliert]
    public int Nr { get; set; }

    public decimal Soll { get; set; }

    public decimal? Grenze { get; set; }

    public string? Text { get; set; }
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
