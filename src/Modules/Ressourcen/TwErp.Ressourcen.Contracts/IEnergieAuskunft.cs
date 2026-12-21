using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Ressourcen.Contracts;

/// <summary>Energieart mit eigenem Preis; Druckluft als bezogene Leistung des Erzeugers in kW bzw. kWh.</summary>
public enum Energieart
{
    Strom,
    Gas,
    Druckluft,
}

/// <summary>Am Stichtag gültiger Energiepreis: <c>EnergiepreisEuro</c> je <c>Preismenge</c> <c>Preiseinheit</c> (Kernel <see cref="Preis"/>).</summary>
/// <param name="EnergiepreisEuro">Betrag in €; sensibel: nur mit <c>ressourcen.saetze.sehen</c>.</param>
/// <param name="Preiseinheit">Einheit der Dimension Energie, z. B. <c>KWH</c>.</param>
public sealed record EnergiepreisInfo(
    Energieart Energieart,
    DateOnly GueltigAb,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal EnergiepreisEuro,
    decimal Preismenge,
    string Preiseinheit);

/// <summary>Energiebedarf eines Arbeitsplatzes je Energieart als Kernel-Mengen der Dimension Leistung.</summary>
/// <param name="Anschlussleistung">Installierte Leistung (Obergrenze), z. B. 40 kW.</param>
/// <param name="LeistungBetrieb">Mittlere Leistung in Betrieb; fehlt sie, gilt die Anschlussleistung.</param>
/// <param name="LeistungBereitschaft">Mittlere Leistung in Bereitschaft; fehlt sie, gilt 0.</param>
public sealed record EnergiebedarfInfo(Energieart Energieart, Menge Anschlussleistung, Menge LeistungBetrieb, Menge LeistungBereitschaft);

/// <summary>
/// Energie eines Arbeitsplatzes am Stichtag: Bedarf und Kosten je Stunde in Betrieb bzw. Bereitschaft
/// (Σ Leistung × 1 h × Preis je Energieart). Energiearten ohne gültigen Preis zählen 0 und stehen in <c>Hinweise</c>.
/// </summary>
/// <param name="BetriebEuroJeStunde">Sensibel: nur mit <c>ressourcen.saetze.sehen</c>.</param>
/// <param name="BereitschaftEuroJeStunde">Sensibel: nur mit <c>ressourcen.saetze.sehen</c>.</param>
public sealed record EnergieInfo(
    string Arbeitsplatz,
    DateOnly Stichtag,
    IReadOnlyList<EnergiebedarfInfo> Bedarf,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal BetriebEuroJeStunde,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal BereitschaftEuroJeStunde,
    IReadOnlyList<string> Hinweise);

/// <summary>
/// Energiepreise und Energiebedarf für die Kalkulation (Kostenart Energie). Implementiert das Modul Ressourcen; die
/// Kalkulation übernimmt Betrieb und Bereitschaft je Stunde in neue Arbeitsgänge, wenn am Arbeitsplatz
/// <see cref="ArbeitsplatzInfo.EnergieGetrennt"/> gesetzt ist (Stichtag = Anlagedatum der Kalkulation).
/// </summary>
public interface IEnergieAuskunft
{
    /// <summary>Jüngster Preis mit <c>GueltigAb ≤ stichtag</c> oder null, wenn es noch keinen gibt.</summary>
    Task<EnergiepreisInfo?> PreisAsync(Energieart energieart, DateOnly stichtag, CancellationToken ct = default);

    /// <summary>Energie der Arbeitsplätze mit den angegebenen Nummern am Stichtag; unbekannte fehlen im Ergebnis.</summary>
    Task<IReadOnlyDictionary<string, EnergieInfo>> FuerArbeitsplaetzeAsync(IEnumerable<string> nummern, DateOnly stichtag, CancellationToken ct = default);
}
