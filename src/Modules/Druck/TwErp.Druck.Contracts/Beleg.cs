using TwErp.Kernel.Mengen;

namespace TwErp.Druck.Contracts;

/// <summary>Belegart; bestimmt die Überschrift und welche Textbausteine passen. Weitere Belege nutzen denselben Dienst.</summary>
public enum Belegart
{
    Angebot,
    Auftragsbestaetigung,
    Lieferschein,
    Rechnung,
    Gutschrift,
    Bestellung,

    /// <summary>Anfrage an einen Lieferanten.</summary>
    Lieferantenanfrage,
    Mahnung,
}

public enum Belegsprache
{
    De,
    En,
}

/// <summary>Nur ein endgültiger Beleg geht nach außen und wird abgelegt; die anderen tragen einen Aufdruck auf jeder Seite.</summary>
public enum Belegzustand
{
    Endgueltig,
    Entwurf,
    Muster,
}

/// <summary>
/// Neutrales Belegmodell: fertige Texte und Werte, wie sie auf dem Papier stehen sollen. Der Belegdienst ordnet an, bricht um und prüft die
/// Rechnung, er berechnet keinen Preis. Absender, Logo und Seitenfuß kommen aus den Firmendaten des Mandanten.
/// </summary>
/// <param name="Nummer">Belegnummer, z. B. die Angebotsnummer.</param>
public sealed record Beleg(Belegart Art, string Nummer, DateOnly Datum)
{
    /// <summary>Version des Belegs; ab 2 steht sie in der Überschrift.</summary>
    public int Version { get; init; } = 1;

    public Belegzustand Zustand { get; init; }

    public Belegsprache Sprache { get; init; }

    /// <summary>ISO-Kennung, z. B. <c>EUR</c>.</summary>
    public string Waehrung { get; init; } = "EUR";

    /// <summary>Empfänger, eine Angabe je Zeile, höchstens acht.</summary>
    public IReadOnlyList<string> Anschrift { get; init; } = [];

    /// <summary>Angaben neben der Anschrift (Kundenreferenz, Ansprechpartner, gültig bis …) in der Sprache des Belegs; Nummer und Datum stehen von selbst da.</summary>
    public IReadOnlyList<Belegangabe> Bezug { get; init; } = [];

    /// <summary>Text vor den Positionen; Zeilenumbrüche bleiben.</summary>
    public string? Kopftext { get; init; }

    public IReadOnlyList<Belegposition> Positionen { get; init; } = [];

    /// <summary>Summenblock; leer beim Staffelangebot. Nur mit Summe gibt es Überträge.</summary>
    public IReadOnlyList<Summenzeile> Summe { get; init; } = [];

    /// <summary>Text nach den Positionen (Bedingungen, Schlussformel); Zeilenumbrüche bleiben.</summary>
    public string? Fusstext { get; init; }

    /// <summary>
    /// Angaben, die der Gesetzgeber von dieser Belegart verlangt und die nur der Aufrufer kennt. Der Belegdienst druckt sie mit fester
    /// Bezeichnung und lehnt den endgültigen Beleg ab, wenn eine nötige fehlt.
    /// </summary>
    public IReadOnlyList<Pflichtangabe> Pflichtangaben { get; init; } = [];
}

public sealed record Belegangabe(string Bezeichnung, string Wert);

/// <summary>Ob eine Position in die Summe zählt; Alternativen und optionale Positionen sind im Beleg gekennzeichnet.</summary>
public enum Positionsart
{
    Normal,
    Alternative,
    Optional,
}

/// <summary>Position; ohne Mengenzeilen eine Textposition.</summary>
/// <param name="Unterzeilen">Artikel, Zeichnungsnummer und Index, Maße, Gewicht … je Zeile eine Angabe.</param>
public sealed record Belegposition(string Nummer, string Bezeichnung, IReadOnlyList<string> Unterzeilen, IReadOnlyList<Mengenzeile> Mengen)
{
    public Positionsart Art { get; init; }

    /// <summary>Nummer der Position, zu der diese die Alternative ist.</summary>
    public string? AlternativeZu { get; init; }
}

/// <summary>Menge mit Preis je Preiseinheit und Positionswert (auf zwei Stellen gerundet vom Aufrufer); mehrere Zeilen sind Staffeln.</summary>
public sealed record Mengenzeile(Menge Menge, Preis Preis, decimal Wert, string? Lieferzeit = null);

public enum Summenart
{
    /// <summary>Summe der zählenden Positionen; immer die erste Zeile.</summary>
    Positionen,

    /// <summary>Zuschlag, Abzug oder Steuer: ändert die laufende Summe.</summary>
    Betrag,

    /// <summary>Zwischen- oder Endsumme: muss der laufenden Summe gleich sein.</summary>
    Ergebnis,
}

public sealed record Summenzeile(string Bezeichnung, decimal Betrag, Summenart Art = Summenart.Betrag);

/// <summary>Fertiger Beleg oder die Gründe, warum es keinen gibt.</summary>
/// <param name="Pruefsumme">SHA-256 des PDF (hexadezimal, klein), dieselbe wie im Modul Dokumente.</param>
/// <param name="Hinweise">Nichts davon hält den Beleg auf: nicht darstellbare Zeichen, fehlender Briefkopf im Entwurf.</param>
/// <param name="Fehler">Gefüllt, wenn <paramref name="Pdf"/> fehlt.</param>
public sealed record Druckergebnis(byte[]? Pdf, string? Pruefsumme, int Seiten, IReadOnlyList<string> Hinweise, IReadOnlyList<string> Fehler)
{
    /// <summary>
    /// Ein Demobeleg gilt nicht: Demomandant oder Installation, die nicht eindeutig produktiv ist. Das entscheidet nur der Server. Wer aus
    /// demselben Vorgang weitere Daten erzeugt (E-Rechnung, Versand), übernimmt das Kennzeichen.
    /// </summary>
    public bool Demobeleg { get; init; }

    /// <summary>Name, unter dem der Beleg abgelegt und versendet wird; ein Demobeleg ist auch daran zu erkennen.</summary>
    public string? Dateiname { get; init; }

    /// <summary>Fehlende Pflichtangaben mit Sprungziel; jede steht als Text auch in <see cref="Fehler"/>.</summary>
    public IReadOnlyList<FehlendeAngabe> Fehlend { get; init; } = [];
}

/// <summary>
/// Belegdienst (docs/konzepte/angebot.md, Abschnitt 8). Gleicher Beleg und gleiche Firmendaten ergeben Byte für Byte dasselbe PDF. Rechte prüft
/// hier niemand: Wer den Beleg zusammenstellt, darf seine Werte schon sehen. Ablegen ist Sache des Aufrufers, unter
/// <see cref="Druckergebnis.Dateiname"/>; der abgelegte Beleg behält die Firmendaten von damals.
/// </summary>
public interface IBelegdruck
{
    Task<Druckergebnis> ErzeugenAsync(Beleg beleg, CancellationToken ct = default);
}
