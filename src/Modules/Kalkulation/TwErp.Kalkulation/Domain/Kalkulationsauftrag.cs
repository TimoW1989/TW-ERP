using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Domain;

/// <summary>Ein Arbeitsgang mit Zeiten nach REFA und dem Maschinenstundensatz.</summary>
/// <param name="Nummer">Arbeitsgangnummer, z. B. "0010".</param>
/// <param name="Bezeichnung">z. B. "Laser TruLaser 3030".</param>
/// <param name="RuestzeitMin">Rüstzeit tr je Los in Minuten.</param>
/// <param name="StueckzeitMin">Stückzeit te je Stück in Minuten.</param>
/// <param name="StundensatzEuro">Maschinen- oder Platzstundensatz in €/h (VDI 3258, inkl. Lohn).</param>
/// <param name="Arbeitsplatz">Optional: Arbeitsplatznummer aus dem Stamm des Moduls Ressourcen, z. B. "3101".</param>
/// <param name="SatzUebersteuert">Der Satz wurde bewusst abweichend vom Stammsatz des Arbeitsplatzes eingegeben.</param>
/// <param name="Detail">Optional: Detailkalkulation (Bearbeitungselemente), aus der tr und te stammen.</param>
/// <param name="ZeitenUebersteuert">Mit Detail: tr/te wurden danach von Hand geändert (Detail bleibt erhalten).</param>
public sealed record Arbeitsgang(
    string Nummer,
    string Bezeichnung,
    decimal RuestzeitMin,
    decimal StueckzeitMin,
    decimal StundensatzEuro,
    string? Arbeitsplatz = null,
    bool SatzUebersteuert = false,
    Detailauftrag? Detail = null,
    bool ZeitenUebersteuert = false);

/// <summary>Fremdleistung je Stück, z. B. Pulverbeschichten oder Verzinken.</summary>
public sealed record Fremdleistung(string Bezeichnung, decimal PreisJeStueck);

/// <summary>Zuschlagssätze in Prozent.</summary>
/// <param name="MaterialgemeinkostenProzent">MGK auf die Materialeinzelkosten.</param>
/// <param name="FremdleistungszuschlagProzent">Zuschlag auf Fremdleistungen (Handling, Risiko).</param>
/// <param name="VerwaltungsgemeinkostenProzent">VwGK auf die Herstellkosten.</param>
/// <param name="VertriebsgemeinkostenProzent">VtGK auf die Herstellkosten.</param>
/// <param name="GewinnProzent">Gewinnzuschlag auf die Selbstkosten.</param>
/// <param name="SkontoProzent">Skonto, im Hundert aufgeschlagen.</param>
public sealed record Zuschlagssaetze(
    decimal MaterialgemeinkostenProzent,
    decimal FremdleistungszuschlagProzent,
    decimal VerwaltungsgemeinkostenProzent,
    decimal VertriebsgemeinkostenProzent,
    decimal GewinnProzent,
    decimal SkontoProzent);

/// <summary>Alles, was für eine Zuschlagskalkulation eines Teils nötig ist.</summary>
/// <param name="Bezeichnung">Teil, z. B. "Konsole 3 mm".</param>
/// <param name="Losgroesse">Losgröße n in Stück, größer 0.</param>
/// <param name="MaterialeinzelkostenJeStueck">MEK je Stück inklusive Verschnitt.</param>
/// <param name="MaterialHinweis">Rechenweg zum Material, z. B. "S235JR 3 mm, 0,59 kg inkl. Verschnitt".</param>
/// <param name="Arbeitsgaenge">Eigene Arbeitsgänge.</param>
/// <param name="SondereinzelkostenFertigungJeLos">SEKF je Los, z. B. Vorrichtung oder Programmierung.</param>
/// <param name="Fremdleistungen">Fremdleistungen je Stück.</param>
/// <param name="Zuschlaege">Zuschlagssätze.</param>
public sealed record Kalkulationsauftrag(
    string Bezeichnung,
    int Losgroesse,
    decimal MaterialeinzelkostenJeStueck,
    string? MaterialHinweis,
    IReadOnlyList<Arbeitsgang> Arbeitsgaenge,
    decimal SondereinzelkostenFertigungJeLos,
    IReadOnlyList<Fremdleistung> Fremdleistungen,
    Zuschlagssaetze Zuschlaege);
