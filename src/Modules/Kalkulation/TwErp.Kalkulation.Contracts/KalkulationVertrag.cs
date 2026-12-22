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
    [property: Feldrecht(KalkulationFeldrechte.Preisgrenze)] decimal? Preisgrenze);

/// <summary>Einmalkosten, die nicht im Stückpreis stecken und im Angebot als eigene Zeile stehen.</summary>
/// <param name="Art">Programmierung, Vorrichtung, Werkzeug, Erstmuster oder Sonstiges.</param>
/// <param name="Eigentum">Eigen oder Kunde.</param>
/// <param name="Angebotswert">Kosten mit Zuschlag auf Cent.</param>
public sealed record KalkulierteEinmalkosten(string Art, string Bezeichnung, string Eigentum, decimal Angebotswert);

/// <summary>Freigegebene Version einer Kalkulation; ihr Inhalt ändert sich nie.</summary>
/// <param name="Version">Laufende Versionsnummer („12/2“); Belege speichern Nummer und Version.</param>
/// <param name="Abgeloest">Eine neuere Version ist freigegeben; bestehende Belege behalten diese.</param>
/// <param name="Artikel">Artikelnummer (Leitplanke F5), zusammen mit <paramref name="Index"/>.</param>
/// <param name="Kunde">Kunde als Text, bis es das Modul Partner gibt.</param>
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
    string FreigegebenVon);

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

    /// <summary>Geltende freigegebene Versionen zu einem Artikel, neueste Freigabe zuerst; mit <paramref name="index"/> nur für diesen Index.</summary>
    Task<IReadOnlyList<KalkulationInfo>> ZuArtikelAsync(string artikel, string? index = null, CancellationToken ct = default);
}

/// <summary>Eine Version einer Kalkulation wurde freigegeben. Preise holt sich der Empfänger über <see cref="IKalkulationAuskunft"/>.</summary>
/// <param name="Nummer">Kalkulationsnummer.</param>
/// <param name="Version">Freigegebene Version; eine bisher freigegebene ist damit abgelöst.</param>
[Ereignis("kalkulation.kalkulation.freigegeben", 1)]
public sealed record KalkulationFreigegeben(int Nummer, int Version, string Artikel, string Index, string? Kunde) : IEreignis;
