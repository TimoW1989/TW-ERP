namespace TwErp.Druck.Contracts;

/// <summary>Was groß auf dem Etikett eines Prüfmittels steht.</summary>
public enum Etikettart
{
    /// <summary>Monat der nächsten Kalibrierung.</summary>
    Termin,

    /// <summary>Nur zum Kalibrieren anderer Prüfmittel, mit Monat.</summary>
    NurZumKalibrieren,
    NichtFuerAbnahme,
    Gesperrt,
    Ungeprueft,
}

/// <summary>Etikett am Prüfmittel (60 × 30 mm), nur Angaben aus dem System (Leitplanke F1).</summary>
/// <param name="Code">Inhalt des 2D-Codes; null, wenn sich die Nummer nicht als Code schreiben lässt.</param>
/// <param name="Naechste">Fällig am; gedruckt wird der Monat.</param>
/// <param name="Einschraenkung">z. B. „nur 0–100 mm“.</param>
public sealed record Pruefetikett(string Nummer, string? Code, string Bezeichnung, Etikettart Art, DateOnly? Naechste, string? Einschraenkung);

/// <summary>Druckt Etiketten als PDF, je Etikett eine Seite. Gleicher Inhalt ergibt dieselbe Datei.</summary>
public interface IEtikettdruck
{
    Task<Kartendatei> ErzeugenAsync(IReadOnlyList<Pruefetikett> etiketten, CancellationToken ct = default);
}
