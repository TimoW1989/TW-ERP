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

    /// <summary>Preise je Material oder Artikel ab einer Menge (<see cref="Belegposition.Preisstufen"/>); ohne Beträge und ohne Summe.</summary>
    Preisliste,

    /// <summary>Liegt Prüfmitteln auf dem Weg zum Labor bei; ohne Mengen, Preise und Beträge.</summary>
    Begleitschein,

    /// <summary>8D-Bericht zu einer Reklamation: je Schritt eine Position, ohne Mengen, Preise und Beträge.</summary>
    Reklamationsbericht,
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

    /// <summary>Partnernummer des Empfängers; wählt seine Textbausteine und wird nicht gedruckt.</summary>
    public string? Partner { get; init; }

    /// <summary>Unsere Person zum Beleg; Nummer und Adresse sind im PDF anklickbar.</summary>
    public Belegkontakt? Kontakt { get; init; }

    /// <summary>Angaben neben der Anschrift (Kundenreferenz, gültig bis …) in der Sprache des Belegs; Nummer, Datum und Kontakt stehen von selbst da.</summary>
    public IReadOnlyList<Belegangabe> Bezug { get; init; } = [];

    /// <summary>Text vor den Positionen; Zeilenumbrüche bleiben.</summary>
    public string? Kopftext { get; init; }

    /// <summary>
    /// Worin die Auftragsbestätigung von der Bestellung des Empfängers abweicht. Steht als Tabelle über den Positionen; die betroffene Position trägt eine Marke. Leer: kein Block.
    /// </summary>
    public IReadOnlyList<Belegabweichung> Abweichungen { get; init; } = [];

    /// <summary>Die Version, die dieser Beleg ablöst; der Beleg nennt sie über den <see cref="Aenderungen"/>.</summary>
    public Belegvorgaenger? Ersetzt { get; init; }

    /// <summary>Was gegenüber <see cref="Ersetzt"/> anders ist, alt und neu nebeneinander über den Positionen. Leer: kein Block.</summary>
    public IReadOnlyList<Belegaenderung> Aenderungen { get; init; } = [];

    public IReadOnlyList<Belegposition> Positionen { get; init; } = [];

    /// <summary>Summenblock; leer beim Staffelangebot. Nur mit Summe gibt es Überträge.</summary>
    public IReadOnlyList<Summenzeile> Summe { get; init; } = [];

    /// <summary>
    /// Bedingungen unter der Summe. Angebot, Auftragsbestätigung und Bestellung nennen immer Zahlung, Lieferung und Verpackung, die Rechnung die Zahlung; ohne sie
    /// gibt es keinen endgültigen Beleg.
    /// </summary>
    public Konditionen Konditionen { get; init; } = new();

    /// <summary>Was der Aufrufer am Beleg als Ganzem vermisst, z. B. die Übersetzung einer Bedingung; bis dahin gibt es keinen endgültigen Beleg.</summary>
    public IReadOnlyList<FehlendeAngabe> Fehlend { get; init; } = [];

    /// <summary>Text nach den Konditionen (Schlussformel); Zeilenumbrüche bleiben.</summary>
    public string? Fusstext { get; init; }

    /// <summary>
    /// Angaben, die der Gesetzgeber von dieser Belegart verlangt und die nur der Aufrufer kennt. Der Belegdienst druckt sie mit fester
    /// Bezeichnung und lehnt den endgültigen Beleg ab, wenn eine nötige fehlt.
    /// </summary>
    public IReadOnlyList<Pflichtangabe> Pflichtangaben { get; init; } = [];
}

public sealed record Belegangabe(string Bezeichnung, string Wert);

/// <summary>Eine Abweichung von der Bestellung des Empfängers.</summary>
/// <param name="Position">Nummer der Position; null = der ganze Beleg.</param>
/// <param name="Merkmal">Was abweicht, in der Sprache des Belegs.</param>
public sealed record Belegabweichung(string? Position, string Merkmal, Abweichungswert Bestellt, Abweichungswert Bestaetigt);

public sealed record Belegvorgaenger(int Version, DateOnly Datum);

/// <summary>Eine Änderung gegenüber der vorigen Version des Belegs.</summary>
/// <param name="Position">Nummer der Position; null = der ganze Beleg.</param>
/// <param name="Merkmal">Was sich ändert, in der Sprache des Belegs.</param>
public sealed record Belegaenderung(string? Position, string Merkmal, Abweichungswert Alt, Abweichungswert Neu);

/// <summary>Genau eine Angabe ist gesetzt; der Belegdienst schreibt sie wie in den Positionen.</summary>
public sealed record Abweichungswert(string? Text = null, Preis? Preis = null, Menge? Menge = null, DateOnly? Tag = null, decimal? Betrag = null);

/// <summary>Ob eine Position in die Summe zählt; Alternativen und optionale Positionen sind im Beleg gekennzeichnet.</summary>
public enum Positionsart
{
    Normal,
    Alternative,
    Optional,
}

/// <summary>Position; ohne Mengenzeilen eine Textposition. Mehrere Mengenzeilen sind Wahlmengen: Der Beleg sagt es dazu und nennt die Regel für Zwischenmengen.</summary>
/// <param name="Unterzeilen">Was der Artikel nennt, fertig in der Sprache des Belegs: Werkstoff, Maße, Zeichnung … je Zeile eine Angabe oder mehrere mit „ · “.</param>
public sealed record Belegposition(string Nummer, string Bezeichnung, IReadOnlyList<string> Unterzeilen, IReadOnlyList<Mengenzeile> Mengen)
{
    public Positionsart Art { get; init; }

    /// <summary>Zeile einer Preisliste: Preis ab einer Menge, statt <see cref="Mengen"/>.</summary>
    public IReadOnlyList<Preisstufe> Preisstufen { get; init; } = [];

    /// <summary>Nummer der Position, zu der diese die Alternative ist; bei optionalen Positionen freiwillig.</summary>
    public string? AlternativeZu { get; init; }

    /// <summary>null = nicht angegeben. Haben alle Positionen dieselbe, steht sie einmal bei den Konditionen.</summary>
    public Lieferzeit? Lieferzeit { get; init; }

    /// <summary>Gesetzt bei einmaligen Kosten (Werkzeug, Vorrichtung): Der Beleg zeigt sie nicht wie ein Lieferteil.</summary>
    public Einmalkosten? Einmalig { get; init; }

    /// <summary>
    /// Angaben, ohne die der Empfänger nicht weiß, was er bekommt (Werkstoff, Zeichnung mit Index, Stückzahl eines Zuschnitts …), mit der Positionsnummer im Text.
    /// Welche nötig sind, weiß der Aufrufer; solange eine fehlt, gibt es keinen endgültigen Beleg.
    /// </summary>
    public IReadOnlyList<FehlendeAngabe> Fehlend { get; init; } = [];
}

/// <summary>Menge mit Preis je Preiseinheit und Positionswert (auf zwei Stellen gerundet vom Aufrufer); mehrere Zeilen sind Staffeln.</summary>
public sealed record Mengenzeile(Menge Menge, Preis Preis, decimal Wert)
{
    /// <summary>
    /// Stückzahl, wenn die Menge nicht in Stück zählt (Zuschnitt mit Preis je m²). Der Beleg zeigt dann Stückzahl und Stückpreis groß, Menge und Preis je
    /// Preiseinheit klein darunter.
    /// </summary>
    public decimal? Stueck { get; init; }

    /// <summary>Menge je Stück in der Einheit der Menge; mit der Stückzahl ergibt sie die Menge.</summary>
    public decimal? JeStueck { get; init; }
}

/// <summary>Preis, der ab dieser Menge gilt; bei 0 gilt er für jede Menge, bis die nächste Stufe beginnt.</summary>
public sealed record Preisstufe(Menge Ab, Preis Preis);

/// <summary>Unsere Person zum Beleg.</summary>
/// <param name="Telefon">Durchwahl.</param>
public sealed record Belegkontakt(string Name, string? Telefon = null, string? EMail = null);

/// <summary>Texte fertig in der Sprache des Belegs; was fehlt, meldet der Belegdienst.</summary>
public sealed record Konditionen
{
    /// <summary>Zahlungsbedingung mit Skonto. Nennt sie Tage, aber nicht deren Beginn, ergänzt der Beleg „ab Rechnungsdatum“.</summary>
    public string? Zahlung { get; init; }

    public string? Lieferung { get; init; }

    /// <summary>Zuschläge, deren Betrag erst mit der bestellten Menge feststeht, je ein Satz; stehen die Beträge fest, gehören sie in den Summenblock.</summary>
    public IReadOnlyList<string> Zuschlaege { get; init; } = [];

    /// <summary>Leer: der Textbaustein „Verpackung“, wenn die Lieferbedingung nichts dazu sagt.</summary>
    public string? Verpackung { get; init; }

    /// <summary>Der Beleg weist keine Umsatzsteuer aus und sagt, dass sie dazukommt.</summary>
    public bool Nettopreise { get; init; } = true;
}

public enum Lieferbeginn
{
    /// <summary>Entschieden 23.12.2026: Die Lieferzeit zählt ab der Auftragsbestätigung …</summary>
    Auftragsbestaetigung,

    /// <summary>… bei beigestelltem Material ab dessen Eingang.</summary>
    Materialeingang,
}

/// <param name="Arbeitstage">0 = ab Lager.</param>
public sealed record Lieferzeit(int Arbeitstage, Lieferbeginn Ab = Lieferbeginn.Auftragsbestaetigung);

/// <summary>Wem ein bezahltes Werkzeug gehört.</summary>
public enum Eigentum
{
    Kunde,
    Lieferant,
}

/// <param name="ZuPosition">Nummer der Position, für die sie anfallen.</param>
/// <param name="Eigentum">null = der Beleg sagt nichts dazu.</param>
public sealed record Einmalkosten(string? ZuPosition = null, Eigentum? Eigentum = null);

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

    /// <summary>
    /// Was dem endgültigen Beleg im Weg steht, ohne ein PDF zu schreiben: <see cref="Druckergebnis.Fehler"/>, <see cref="Druckergebnis.Fehlend"/> und Hinweise, gleich in
    /// welchem Zustand der Beleg ist. So erfährt es der Bearbeiter vor dem Ausgeben.
    /// </summary>
    Task<Druckergebnis> PruefeAsync(Beleg beleg, CancellationToken ct = default);
}
