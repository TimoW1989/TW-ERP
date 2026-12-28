using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Contracts;

/// <summary>Feldberechtigungen der Kalkulation für sensible Felder in Verträgen (<see cref="FeldrechtAttribute"/>).</summary>
public static class KalkulationFeldrechte
{
    /// <summary>Sätze, Zuschläge und Kosten.</summary>
    public const string Details = "kalkulation.details.sehen";

    /// <summary>Selbstkosten je Preiseinheit als Untergrenze der Verhandlung, ohne Sätze und Zuschläge.</summary>
    public const string Preisgrenze = "kalkulation.preisgrenze.sehen";
}

/// <summary>Berechtigungen der Kalkulation, die ein Belegmodul prüft, bevor es Mappe oder Preise für einen Benutzer liest.</summary>
public static class KalkulationRechte
{
    public const string AnfrageSehen = "kalkulation.anfrage.sehen";

    public const string KalkulationSehen = "kalkulation.kalkulation.sehen";
}

/// <summary>Preis einer Staffelmenge aus dem Stand der Freigabe.</summary>
/// <param name="PreisJePreiseinheit">Belegwert auf Cent.</param>
/// <param name="Positionswert">Preis × Menge / Preiseinheit auf Cent.</param>
/// <param name="Herstellkosten">Herstellkosten der Staffelmenge, ungerundet.</param>
/// <param name="Preisgrenze">Selbstkosten je Preiseinheit.</param>
public sealed record KalkulierteStaffel(
    int Menge,
    decimal PreisJePreiseinheit,
    decimal Positionswert,
    [property: Feldrecht(KalkulationFeldrechte.Details)] decimal Herstellkosten,
    [property: Feldrecht(KalkulationFeldrechte.Preisgrenze)] decimal? Preisgrenze)
{
    /// <summary>Verkaufspreis der ganzen Staffelmenge, ungerundet: Grundlage für einen Beleg mit anderer Preiseinheit, ohne einen gerundeten Preis noch einmal zu runden.</summary>
    [Feldrecht(KalkulationFeldrechte.Details)]
    public decimal VerkaufspreisUngerundet { get; init; }
}

/// <summary>Einmalkosten, die nicht im Stückpreis stecken und im Angebot als eigene Zeile stehen.</summary>
/// <param name="Art">Programmierung, Vorrichtung, Werkzeug, Erstmuster oder Sonstiges.</param>
/// <param name="Eigentum">Eigen oder Kunde.</param>
/// <param name="Angebotswert">Kosten mit Zuschlag auf Cent.</param>
public sealed record KalkulierteEinmalkosten(string Art, string Bezeichnung, string Eigentum, decimal Angebotswert);

/// <summary>Freigegebene Version einer Kalkulation; ihr Inhalt ändert sich nie.</summary>
/// <param name="Version">Laufende Versionsnummer („12/2“); Belege speichern Nummer und Version.</param>
/// <param name="Abgeloest">Eine neuere Version ist freigegeben; bestehende Belege behalten diese.</param>
/// <param name="Artikel">Artikelnummer (Leitplanke F5), zusammen mit <paramref name="Index"/>.</param>
/// <param name="Kunde">Kunde als Text; die Partnernummer dazu steht in <see cref="Partner"/>.</param>
/// <param name="Hauptmenge">Menge, für die der Kopf rechnet; sie steht auch in <paramref name="Staffel"/>.</param>
public sealed record KalkulationInfo(
    int Nummer,
    int Version,
    bool Abgeloest,
    string Bezeichnung,
    string Artikel,
    string Index,
    string? Kunde,
    int Preiseinheit,
    int Hauptmenge,
    IReadOnlyList<KalkulierteStaffel> Staffel,
    IReadOnlyList<KalkulierteEinmalkosten> Einmalkosten,
    DateTimeOffset FreigegebenAm,
    string FreigegebenVon)
{
    /// <summary>Partnernummer zum <see cref="Kunde"/>; null, solange er nur als Name dasteht.</summary>
    public string? Partner { get; init; }

    /// <summary>Zeichnungsnummer des Teils, wie sie in der Kalkulation steht.</summary>
    public string? Zeichnungsnummer { get; init; }

    /// <summary>Lieferzeit in Arbeitstagen aus der jüngsten Anfrage mit dieser Kalkulation; null, wenn dort keine steht.</summary>
    public int? LieferzeitAt { get; init; }

    /// <summary>Ältester Stand der Materialpreise, mit denen gerechnet ist; null ohne Material mit Preisstand.</summary>
    public DateOnly? Preisstand { get; init; }

    /// <summary>Einsatzgewicht je Stück bei der Hauptmenge einschließlich Verschnitt, ungerundet; null, wenn es für ein Material fehlt.</summary>
    public decimal? MaterialgewichtKg { get; init; }

    /// <summary>
    /// „Neuere Mengen angefragt“: Mengen offener Anfragen zu dieser Kalkulation, für die diese Version keinen Preis hat, aufsteigend. Leer bei abgelösten Versionen; dort sagt
    /// <see cref="NeueFassung"/>, wo es weitergeht.
    /// </summary>
    public IReadOnlyList<int> NeuereMengen { get; init; } = [];

    /// <summary>„Neue Fassung liegt vor“: geltende freigegebene Version, wenn diese abgelöst ist; sonst null.</summary>
    public int? NeueFassung { get; init; }
}

/// <summary>Wo eine Kalkulation steht, ohne Preise und Inhalt.</summary>
/// <param name="Version">Neueste Version.</param>
/// <param name="Verworfen">Die neueste Version ist verworfen; ohne geltende geht es nur mit einer neuen weiter.</param>
/// <param name="OhneArtikel">Noch keinem Artikel zugeordnet und deshalb nicht freizugeben.</param>
/// <param name="OffeneAnfragen">Offene Anfragen mit dieser Kalkulation, neueste zuerst.</param>
public sealed record Kalkulationsstand(int Nummer, int Version, bool Verworfen, bool OhneArtikel, IReadOnlyList<int> OffeneAnfragen);

/// <summary>
/// Freigegebene Kalkulationen des aktiven Mandanten, z. B. für das Angebot. Versionen in Arbeit und verworfene kommen nie heraus. Alle
/// Werte stammen aus dem Stand der Freigabe; gerechnet wird nichts.
/// </summary>
public interface IKalkulationAuskunft
{
    /// <summary>Die geltende freigegebene Version oder null.</summary>
    Task<KalkulationInfo?> FreigegebeneAsync(int nummer, CancellationToken ct = default);

    /// <summary>Eine bestimmte freigegebene Version, auch wenn sie inzwischen abgelöst ist (Beleg verweist auf Nummer und Version).</summary>
    Task<KalkulationInfo?> LesenAsync(int nummer, int version, CancellationToken ct = default);

    /// <summary>Stand der neuesten Version, auch einer nicht freigegebenen: nur um zu sagen, was zum Anbieten fehlt. Null, wenn es die Nummer nicht gibt.</summary>
    Task<Kalkulationsstand?> StandAsync(int nummer, CancellationToken ct = default);

    /// <summary>Geltende freigegebene Versionen zu einem Artikel, neueste Freigabe zuerst; mit <paramref name="index"/> nur für diesen Index.</summary>
    Task<IReadOnlyList<KalkulationInfo>> ZuArtikelAsync(string artikel, string? index = null, CancellationToken ct = default);
}

/// <summary>Status einer Anfragemappe.</summary>
public enum Mappenstatus
{
    Offen,
    Angeboten,
    Verloren,
    Abgelehnt,
}

/// <summary>Stand einer Position der Mappe; anbieten lässt sich nur <see cref="Freigegeben"/>.</summary>
public enum Mappenpositionsstatus
{
    Offen,
    InArbeit,
    Kalkuliert,
    Freigegeben,
    Rueckfrage,
    NichtMachbar,
}

/// <summary>Stand der Nachkalkulation einer Position, deren Angaben sich nach der Kalkulation geändert haben.</summary>
public enum Mappennachkalkulation
{
    /// <summary>Angefragt ist, was kalkuliert ist.</summary>
    Keine,

    /// <summary>Angaben sind geändert, eine Nachkalkulation hat noch niemand verlangt.</summary>
    Noetig,

    /// <summary>Der Kalkulator hat die Aufgabe, aber noch nicht begonnen.</summary>
    Angefragt,
    Begonnen,

    /// <summary>Die neue Fassung ist frei: <see cref="Mappenposition.FreigegebeneVersion"/>.</summary>
    Freigegeben,
}

/// <summary>Position einer Anfragemappe ohne Preise und Kosten.</summary>
/// <param name="Mengen">Angefragte Mengen aufsteigend, die Hauptmenge eingeschlossen.</param>
/// <param name="LieferzeitAt">Unsere Lieferzeit in Arbeitstagen.</param>
/// <param name="FreigegebeneVersion">Geltende freigegebene Version der Kalkulation; null, solange es keine gibt.</param>
/// <param name="Ablehnung">Warum die Position nicht machbar ist (Klartext), sonst null.</param>
public sealed record Mappenposition(int Position, string Artikel, string Index, bool IndexOffen, string Zeichnungsnummer, string Bezeichnung, string? KundenSachnummer, string? Werkstoff,
    IReadOnlyList<int> Mengen, int Hauptmenge, DateOnly? Wunschtermin, int? LieferzeitAt, Mappenpositionsstatus Status, int? Kalkulation, int? FreigegebeneVersion, string? Ablehnung)
{
    /// <summary>Oberfläche oder Behandlung, wie sie auf der Zeichnung steht; null, wenn sie niemand angegeben hat.</summary>
    public string? Oberflaeche { get; init; }

    /// <summary>Gewicht je Stück laut Zeichnung.</summary>
    public decimal? GewichtKg { get; init; }

    /// <summary>Der Kunde stellt das Material bei.</summary>
    public bool Beigestellt { get; init; }

    /// <summary>„Neuere Mengen angefragt“ bzw. „neue Fassung liegt vor“. Bis zur Freigabe bleibt <see cref="FreigegebeneVersion"/> die bisherige und weiter lesbar.</summary>
    public Mappennachkalkulation Nachkalkulation { get; init; }

    /// <summary>Was sich geändert hat, als Satzteile ohne Preise („Mengen 10 / 50 Stk → 80 / 200 Stk“); leer, wenn nichts offen ist.</summary>
    public IReadOnlyList<string> GeaenderteAngaben { get; init; } = [];

    /// <summary>Frist der laufenden Nachkalkulation.</summary>
    public DateOnly? NachkalkulationBis { get; init; }
}

/// <summary>Anfrage eines Kunden mit ihren Teilen. Sie ist die einzige Anfrage im System; das Angebot verweist auf ihre Nummer.</summary>
/// <param name="Partner">Partnernummer; null, solange der Kunde nur als Name dasteht.</param>
public sealed record Mappeninfo(int Nummer, Mappenstatus Status, string Kunde, string? Partner, string? Kundenreferenz, DateOnly Eingang, DateOnly? Angebotsfrist, DateOnly? Wunschtermin,
    Guid? VertriebId, string? Vertrieb, IReadOnlyList<Mappenposition> Positionen);

/// <summary>Anfragemappen des aktiven Mandanten für das Angebot. Preise liefert <see cref="IKalkulationAuskunft"/> zu Nummer und Version der Kalkulation.</summary>
public interface IAnfragemappe
{
    /// <summary>Mappe zur Nummer in jedem Status; null, wenn es sie nicht gibt.</summary>
    Task<Mappeninfo?> LesenAsync(int nummer, CancellationToken ct = default);
}

/// <summary>
/// Meldet den Ausgang des Angebots an die Anfrage (Kommando von <c>kalkulation</c>): Das Angebot steht in der Schichtfolge darüber, die Anfrage kann es nicht selbst abonnieren. Eigene Transaktion, nach
/// dem Sichern des Angebots aufrufen; das Recht prüft der Aufrufer an seiner eigenen Aktion.
/// </summary>
public interface IAnfrageabschluss
{
    /// <summary>Setzt die Anfrage auf Angeboten oder Verloren. false = nichts geändert, weil es sie nicht gibt, sie schon so steht oder jemand anders sie anders abgeschlossen hat.</summary>
    /// <param name="grund">Bei Verloren Pflicht: Schlüssel der Abschlussgründe, bei <c>Sonstiges</c> mit <paramref name="text"/>.</param>
    Task<bool> MeldenAsync(int anfrage, Mappenstatus status, string? grund = null, string? text = null, CancellationToken ct = default);
}

/// <summary>Eine Version einer Kalkulation wurde freigegeben. Preise holt sich der Empfänger über <see cref="IKalkulationAuskunft"/>.</summary>
/// <param name="Nummer">Kalkulationsnummer.</param>
/// <param name="Version">Freigegebene Version; eine bisher freigegebene ist damit abgelöst.</param>
[Ereignis("kalkulation.kalkulation.freigegeben", 1)]
public sealed record KalkulationFreigegeben(int Nummer, int Version, string Artikel, string Index, string? Kunde) : IEreignis;
