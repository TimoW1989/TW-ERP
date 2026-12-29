namespace TwErp.Druck.Contracts;

/// <summary>Aufkleber am Material (100 × 50 mm): Charge, Zuschnitt oder Reststück. Nur Angaben aus dem System (Leitplanke F1).</summary>
/// <param name="Titel">Was es ist, z. B. „Reststück“.</param>
/// <param name="Nummer">Chargennummer; ohne Charge die Artikelnummer.</param>
/// <param name="Code">Inhalt des 2D-Codes; null ohne Charge oder wenn sich die Nummer nicht als Code schreiben lässt.</param>
/// <param name="Artikel">Artikelnummer, sonst der Werkstoff.</param>
/// <param name="Masse">Abmessung in Klartext, z. B. „1200 × 800 × 19,6 mm“; die Dicke ist die tatsächliche.</param>
/// <param name="Schmelze">„Schmelze 48213“ oder „Lieferantencharge …“; null = keine.</param>
/// <param name="Material">„Neuware“ oder „Regenerat 30 %“; null = nicht genannt.</param>
/// <param name="Herkunft">Zeile am unteren Rand, z. B. „aus Fertigungsauftrag 4000123“.</param>
/// <param name="Gesperrt">Die Charge ist gesperrt.</param>
public sealed record Materialaufkleber(string Titel, string Nummer, string? Code, string? Artikel, string? Bezeichnung, string? Masse, string? Menge, string? Schmelze, string? Material,
    string? Herkunft, DateOnly Gedruckt, bool Gesperrt = false);

/// <summary>Sperrkarte (100 × 150 mm). Gedruckt wird schwarz: Etikettendrucker kennen keine Farbe, das Rot kommt vom Etikettenmaterial.</summary>
/// <param name="Was">Was gesperrt ist, z. B. „Fertigungsauftrag 4000123“ oder „Charge 26-000417“.</param>
public sealed record Sperrkarte(string Was, string? Code, string? Artikel, string? Index, string? Bezeichnung, string Grund, DateOnly? Seit, DateOnly Gedruckt);

/// <summary>Druckt Aufkleber und Sperrkarten als PDF, je Stück eine Seite. Gleicher Inhalt ergibt dieselbe Datei.</summary>
public interface IAufkleberdruck
{
    Task<Kartendatei> ErzeugenAsync(IReadOnlyList<Materialaufkleber> aufkleber, CancellationToken ct = default);

    Task<Kartendatei> SperrkarteAsync(Sperrkarte karte, CancellationToken ct = default);
}
