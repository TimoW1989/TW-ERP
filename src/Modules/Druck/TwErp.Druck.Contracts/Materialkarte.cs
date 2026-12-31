namespace TwErp.Druck.Contracts;

/// <summary>
/// Karte am Material (100 × 150 mm). Sie kennzeichnet nur, was in der Tasche liegt; Arbeitsgänge, Termine und Mengen gelten allein am Bildschirm (Leitplanke F1).
/// </summary>
/// <param name="Nummer">Nummer des Fertigungsauftrags.</param>
/// <param name="Karte">Laufender Behälter, zusammen mit <paramref name="Von"/> „2 / 3“.</param>
/// <param name="Code">Inhalt des 2D-Codes, zugleich als Klartext darunter: Großbuchstaben, Ziffern und Bindestrich, höchstens 50 Zeichen.</param>
/// <param name="Index">Zeichnungsindex; steht groß auf der Karte.</param>
/// <param name="Charge">Zugeordnete Materialcharge, mehrere mit Komma; null = keine genannt.</param>
/// <param name="Kennzeichen">Je Zeile eines, z. B. „ZEUGNIS 3.1“ oder „EIGENTUM KUNDE: MUSTER“.</param>
public sealed record Materialkarte(string Nummer, int Karte, int Von, string Code, string? Artikel, string? Index, string Bezeichnung, string? Werkstoff, string? Masse, int Losmenge, IReadOnlyList<string> Kennzeichen, DateOnly Gedruckt, int Stand, string? Charge = null);

/// <summary>Druckt Karten als PDF, je Karte eine Seite. Gleicher Inhalt ergibt dieselbe Datei.</summary>
public interface IKartendruck
{
    Task<Kartendatei> ErzeugenAsync(IReadOnlyList<Materialkarte> karten, CancellationToken ct = default);
}

/// <param name="Demobeleg">Die Karten tragen den Hinweis, dass sie nicht für die Fertigung gelten.</param>
public sealed record Kartendatei(byte[] Pdf, string Dateiname, bool Demobeleg);
