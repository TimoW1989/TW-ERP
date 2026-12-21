using TwErp.Kernel.Mengen;

namespace TwErp.Material.Contracts;

/// <summary>Charge aus Sicht anderer Module (später Lager, Fertigung, Versand).</summary>
/// <param name="Nummer">Fachlicher Schlüssel je Mandant, z. B. „26-000003“.</param>
/// <param name="Artikel">Artikelnummer.</param>
/// <param name="ArtikelIndex">Zeichnungsindex bei Zeichnungsteilen, sonst null.</param>
/// <param name="Stufe">Zukauf, Mischung, Mahlgut, Pressung, Platte, Zuschnitt, Reststueck, Fertigungslos.</param>
/// <param name="Herkunft">Zugang (Zukauf), Mahlgut oder Produktion (alle übrigen Stufen).</param>
/// <param name="Menge">Ursprungsmenge bei Entstehung (keine Bestandsführung).</param>
/// <param name="MasseKg">Masse bei Entstehung, Grundlage der Rezyklatrechnung.</param>
/// <param name="RezyklatAnteilProzent">Massengewichteter Anteil 0–100 %, ungerundet.</param>
/// <param name="Status">Frei oder Gesperrt.</param>
/// <param name="Schmelze">Schmelzennummer des Zeugnisses (Zukauf Metall), sonst null.</param>
public sealed record ChargeInfo(string Nummer, string Artikel, string? ArtikelIndex, string Stufe, string Herkunft, Menge Menge, decimal MasseKg,
    decimal RezyklatAnteilProzent, string Status, string? Schmelze);

/// <summary>Knoten der Genealogie: Charge in <paramref name="Ebene"/> (1 = direkte Eltern bzw. Kinder), erreicht über <paramref name="UeberCharge"/>.</summary>
/// <param name="Bezugsmenge">Menge des Bezugs zwischen <paramref name="UeberCharge"/> und dieser Charge (in Einheit der Eltern-Charge).</param>
/// <param name="BezugsmasseKg">Dieselbe Teilmenge in kg.</param>
public sealed record Chargenknoten(ChargeInfo Charge, int Ebene, string UeberCharge, Menge Bezugsmenge, decimal BezugsmasseKg);

/// <summary>Zeugnis einer Charge oder eines Vorfahren (<paramref name="Charge"/> = Charge, an der es hängt).</summary>
/// <param name="Art">W21, W22, A31, A32 (EN 10204) oder Konformitaet.</param>
/// <param name="Dokument">Ablageschlüssel; die Datei verwaltet später das DMS.</param>
public sealed record ZeugnisInfo(string Art, string Nummer, string Aussteller, DateOnly? Datum, string Charge, bool VonVorfahre, string? Dokument);

/// <summary>Chargen des aktiven Mandanten mit Genealogie (Kette wird bei Bedarf aufgelöst, nicht kopiert).</summary>
public interface IChargenAuskunft
{
    Task<IReadOnlyList<ChargeInfo>> LesenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default);

    /// <summary>Rückwärts: woraus besteht die Charge? Unbekannte Nummer → leer.</summary>
    Task<IReadOnlyList<Chargenknoten>> VorfahrenAsync(string nummer, CancellationToken ct = default);

    /// <summary>Vorwärts: wohin ging die Charge (Reklamation, Rückruf)?</summary>
    Task<IReadOnlyList<Chargenknoten>> NachfahrenAsync(string nummer, CancellationToken ct = default);

    /// <summary>Zeugnisse der Charge und ihrer Vorfahren (z. B. 3.1 der Zukauf-Charge für das Fertigungslos).</summary>
    Task<IReadOnlyList<ZeugnisInfo>> ZeugnisseAsync(string nummer, CancellationToken ct = default);
}

/// <summary>Vorgabe eines Abnehmers zum Rezyklat: keine Einschränkung oder „kein Rezyklat“ (Sperrkennzeichen).</summary>
public enum Rezyklatvorgabe
{
    Keine,
    KeinRezyklat,
}

/// <summary>
/// Abnehmer (später Kunde, Lieferadresse oder Kundenartikel) mit seinem Sperrkennzeichen. Das Kundenmodul liefert ihn
/// beim Aufruf; Material speichert keine Kunden.
/// </summary>
/// <param name="Schluessel">Fachlicher Schlüssel des Abnehmers, z. B. Kundennummer.</param>
public sealed record Abnehmer(string Schluessel, string Bezeichnung, Rezyklatvorgabe Vorgabe);

/// <summary>Ergebnis der Rezyklatprüfung mit Begründung im Klartext.</summary>
/// <param name="Zulaessig">true = darf an den Abnehmer gehen.</param>
/// <param name="AnteilProzent">Rezyklatanteil der Charge (bei Artikelprüfung: 0 für Neuware, sonst 100 als Kennzeichen).</param>
/// <param name="Ursachen">Chargennummern (bzw. Artikelnummer), aus denen das Rezyklat stammt.</param>
public sealed record Rezyklatbefund(bool Zulaessig, decimal AnteilProzent, string Begruendung, IReadOnlyList<string> Ursachen);

/// <summary>
/// Rezyklatsperre: Darf eine Charge bzw. ein Artikel an einen Abnehmer gehen? Aufruf später bei Reservierung,
/// Zuschnitt, Kommissionierung und Lieferschein. Grenze exakt 0 % (keine Bagatellgrenze).
/// </summary>
public interface IRezyklatPruefung
{
    Task<Rezyklatbefund> PruefeChargeAsync(string chargennummer, Abnehmer abnehmer, CancellationToken ct = default);

    Task<Rezyklatbefund> PruefeArtikelAsync(string artikelnummer, Abnehmer abnehmer, CancellationToken ct = default);
}
