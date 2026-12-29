namespace TwErp.Dms.Contracts;

/// <summary>Angabe, die im Schriftfeld einer Zeichnung gesucht wird.</summary>
public enum Zeichnungsfeld
{
    Zeichnungsnummer,
    Index,
    Benennung,

    /// <summary>Werkstoff genau so, wie er auf der Zeichnung steht.</summary>
    Werkstoff,
    Gewicht,
    Oberflaeche,

    /// <summary>Nur ein Hinweis für den Kalkulator, geht in keine Rechnung ein.</summary>
    Allgemeintoleranz,
    Massstab,
}

/// <summary>Wie weit der Vorschlag trägt. Bestätigt wird immer; die Stufe sagt, wo man genau hinsehen muss.</summary>
public enum Verlaesslichkeit
{
    /// <summary>Text der Datei, eindeutig einer Beschriftung zugeordnet, kein Widerspruch; bei Scans nur, wenn der Dateiname dasselbe sagt.</summary>
    Sicher,

    /// <summary>Plausibel, aber mit einer Unsicherheit: Texterkennung, Lage ohne Rahmen, ungewöhnlicher Wert.</summary>
    Wahrscheinlich,

    /// <summary>Widerspruch, schlecht lesbar oder nur aus dem Dateinamen. Nicht vorbelegen, nur anbieten.</summary>
    Unsicher,
}

/// <summary>Woher ein Wert stammt.</summary>
public enum Angabenherkunft
{
    /// <summary>Text in der PDF-Datei.</summary>
    Text,

    /// <summary>Aus einem Bild gelesen (Scan).</summary>
    Texterkennung,
    Dateiname,

    /// <summary>Kopf oder Produktsatz einer STEP-Datei.</summary>
    Step,
}

/// <summary>
/// Stelle auf der Seite, so wie ein Betrachter sie anzeigt. Alle Maße sind Anteile (0 bis 1) von Breite und Höhe der Seite, Ursprung oben links;
/// damit passt die Markierung in jeder Vergrößerung.
/// </summary>
/// <param name="Seite">Ab 1.</param>
public sealed record Fundstelle(int Seite, double X, double Y, double Breite, double Hoehe);

/// <summary>Ein gelesener Wert.</summary>
/// <param name="Fundstelle">Null bei Dateiname und STEP.</param>
/// <param name="Hinweis">Klartext, warum der Wert nicht als sicher gilt.</param>
public sealed record Feldwert(string Wert, Verlaesslichkeit Verlaesslichkeit, Angabenherkunft Herkunft, Fundstelle? Fundstelle, string? Hinweis = null);

public enum Feldstand
{
    Gelesen,

    /// <summary>Das Feld gibt es im Schriftfeld, es ist aber leer oder durchgestrichen (z. B. Zeichnung ohne Index).</summary>
    LeerAufZeichnung,
    NichtGefunden,
}

/// <param name="Vorschlag">Nur bei <see cref="Feldstand.Gelesen"/>.</param>
/// <param name="Weitere">Andere Werte, die für das Feld infrage kommen, z. B. der abweichende aus dem Dateinamen.</param>
public sealed record Feldergebnis(Zeichnungsfeld Feld, Feldstand Stand, Feldwert? Vorschlag, IReadOnlyList<Feldwert> Weitere);

/// <summary>Angaben aus einer STEP-Datei. Außenmaße und Volumen sind nicht enthalten.</summary>
/// <param name="Einheit">Längeneinheit des Modells: mm, cm, m oder inch; null, wenn nicht eindeutig.</param>
/// <param name="Produkte">Kennungen und Namen der Teile in der Reihenfolge der Datei.</param>
public sealed record Stepangaben(string? Einheit, string? Dateiname, string? Schema, IReadOnlyList<string> Produkte);

public enum Auslesestand
{
    Gelesen,

    /// <summary>Gelesen, aber keine Angabe gefunden (kein Schriftfeld erkannt).</summary>
    OhneAngaben,

    /// <summary>Dokument oder Version gibt es nicht, oder der Benutzer darf es nicht sehen.</summary>
    NichtGefunden,
    NichtUnterstuetzt,
    Geschuetzt,
    Beschaedigt,

    /// <summary>Nicht rechtzeitig fertig oder abgebrochen; die Datei bleibt abgelegt und ist von Hand zu erfassen.</summary>
    Fehlgeschlagen,

    /// <summary>Auf diesem System nicht möglich oder im Mandanten ausgeschaltet.</summary>
    NichtVerfuegbar,
}

/// <param name="Meldung">Klartext, wenn nichts gelesen wurde.</param>
/// <param name="Felder">Alle Felder in fester Reihenfolge, auch nicht gefundene; leer, wenn nichts gelesen wurde.</param>
/// <param name="GewichtKg">Gewicht als Zahl, nur wenn Einheit und Dezimaltrennung eindeutig sind.</param>
/// <param name="Hinweise">Zum ganzen Dokument, z. B. „enthält mehrere Zeichnungen“.</param>
/// <param name="Anschreiben">Das Blatt ist ein Brief und keine Zeichnung; <see cref="IMailauslesung"/> liest ihn.</param>
public sealed record Ausleseergebnis(Auslesestand Stand, string? Meldung, int Seiten, IReadOnlyList<Feldergebnis> Felder, decimal? GewichtKg, Stepangaben? Step, IReadOnlyList<string> Hinweise, bool Anschreiben = false);

/// <summary>
/// Kommando: Angaben aus einer abgelegten Zeichnung oder STEP-Datei lesen. Das Ergebnis sind Vorschläge; dieser Dienst speichert und
/// übernimmt nichts. Rechte wie beim Ansehen des Dokuments. Dauer: unter einer Sekunde bei PDF mit Text, einige Sekunden bei Scans.
/// </summary>
public interface IZeichnungsauslesung
{
    /// <param name="kunde">Kundennummer oder -name wie am Vorgang; damit werden bestätigte Lagen des Schriftfelds dieses Kunden bevorzugt.</param>
    Task<Ausleseergebnis> AuslesenAsync(Dokumentverweis dokument, string? kunde = null, CancellationToken ct = default);

    /// <summary>
    /// Nach dem Bestätigen durch den Benutzer: Wo die bestätigten Werte auf der Zeichnung stehen, wird für den Kunden gemerkt. Werte, die
    /// nicht auf der Zeichnung vorkommen, lernt niemand. Mehrfaches Melden desselben Dokuments zählt einmal.
    /// </summary>
    Task BestaetigtAsync(Dokumentverweis dokument, string kunde, IReadOnlyDictionary<Zeichnungsfeld, string> werte, CancellationToken ct = default);

    /// <summary>Gelerntes zu einem Kunden verwerfen (Rücknahme).</summary>
    Task VergessenAsync(string kunde, CancellationToken ct = default);
}
