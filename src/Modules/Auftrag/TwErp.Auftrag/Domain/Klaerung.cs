namespace TwErp.Auftrag.Domain;

/// <summary>
/// Klärungspunkte, die ein Mensch bestätigt (Konzept Auftrag, 7). Artikel, Index, Pflichtangaben, Termin, Preis und Abweichungen ermittelt das System bei jedem Laden selbst; sie stehen hier nicht.
/// </summary>
public enum Klaerungsart
{
    /// <summary>Wie viel Material der Kunde schickt und wann es kommen soll.</summary>
    Beistellung,

    /// <summary>Verlangte Zeugnisart; „Bestätigen“ hält sie fest.</summary>
    Zeugnis,

    /// <summary>Tage für einen Arbeitsgang außer Haus; sie kommen zur Lieferzeit dazu.</summary>
    Fremdleistung,

    /// <summary>Der Kunde verlangt es, und es ist der erste Auftrag über Artikel und Index.</summary>
    Erstmuster,

    /// <summary>Frage der Arbeitsvorbereitung an den Vertrieb.</summary>
    Rueckfrage,

    /// <summary>Der Artikel enthält Regenerat, das der Kunde ausschließt; bestätigen geht nur mit Grund.</summary>
    Regenerat,
}

public static class Klaerungsregel
{
    public const int VermerkMaxLaenge = 500;

    /// <summary>Wer den Punkt erledigt. Eine Rückfrage beantwortet der Vertrieb.</summary>
    public static Wartestelle Bei(Klaerungsart art) => art is Klaerungsart.Fremdleistung or Klaerungsart.Erstmuster ? Wartestelle.Arbeitsvorbereitung : Wartestelle.Vertrieb;

    /// <summary>Bei wem ein erfasster Auftrag liegt.</summary>
    /// <param name="avOffen">Es gibt Punkte der Arbeitsvorbereitung an Positionen ohne offene Rückfrage.</param>
    public static Wartestelle Wartet(bool avOffen, bool rueckfrageOffen, bool freigabepflichtig) =>
        avOffen ? Wartestelle.Arbeitsvorbereitung : rueckfrageOffen || !freigabepflichtig ? Wartestelle.Vertrieb : Wartestelle.Freigabe;
}
