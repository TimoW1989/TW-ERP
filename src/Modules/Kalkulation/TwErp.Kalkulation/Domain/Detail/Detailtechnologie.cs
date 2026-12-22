using TwErp.Kernel.Modules;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>
/// Erweiterungspunkt Detailkalkulation: ein Baustein je Technologie (Drehen, später Fräsen, Sägen, Plattenpressen …). Er
/// beschreibt Kopffelder, Gliederung, Elemente und Richtwerttabellen und rechnet; die Oberfläche zeichnet sich allein aus der
/// Beschreibung. Summen, Verteilzeit, Kalibrierfaktor und Meldungen kommen aus dem gemeinsamen Rahmen
/// (<see cref="Detailrechner.Rahmen"/>).
/// </summary>
[Erweiterungspunkt]
public interface IDetailtechnologie
{
    /// <summary>Kennung aus <see cref="Technologie.Alle"/>, z. B. „drehen“; wird mit dem Detail gespeichert.</summary>
    string Kennung { get; }

    string Bezeichnung { get; }

    /// <summary>Version der Formeln; steigt nur, wenn sich eine Rechenregel ändert (gespeichert mit dem Detail).</summary>
    int Regelwerk { get; }

    /// <summary>Ebene zwischen Kopf und Element, beim Zerspanen die Aufspannung.</summary>
    Gliederung Gliederung { get; }

    /// <summary>Eigene Angaben im Kopf (Rohteil, Werkstoff, Verfahren); die Namen sind stabile Schlüssel im gespeicherten Detail.</summary>
    IReadOnlyList<Parameterdefinition> Kopffelder { get; }

    /// <summary>Zeitvorgaben, die diese Technologie verwendet (Auswahl aus <see cref="Zeitvorgabefeld.Alle"/>).</summary>
    IReadOnlyList<Zeitvorgabefeld> Zeitvorgaben { get; }

    /// <summary>Elementkatalog dieser Technologie; ein Element darf in mehreren Technologien stehen (Bohren, Planzeit).</summary>
    Elementkatalog Elemente { get; }

    /// <summary>Eigene Richtwerttabellen (KA11); die Schnittwerttabelle der Zerspanung ist davon getrennt.</summary>
    IReadOnlyList<Richtwerttabelle> Tabellen { get; }

    /// <summary>
    /// Die Technologie unterscheidet Zeiten mit und ohne Person: dann setzt das Übernehmen den Bedienanteil des Arbeitsgangs.
    /// Sonst (Drehen) bleibt der Bedienanteil des Arbeitsgangs, wie er ist.
    /// </summary>
    bool TrenntPersonenzeit { get; }

    /// <summary>Fehler und Hinweise zu den Kopfangaben; <see cref="Meldung.Parameter"/> nennt das Feld.</summary>
    IReadOnlyList<Meldung> PruefeKopf(Detailkopf kopf);

    /// <summary>Wie viele Werkstücke und Teile sich Werkstück- und Werkzeugwechsel teilen; ohne Angabe ein Teil je Aufspannung.</summary>
    Teilung Teilung(Detailkopf kopf) => Detail.Teilung.Einzeln;

    /// <summary>
    /// Richtwert der Technologie für eine Zeitvorgabe (Feldname wie in <see cref="Zeitvorgabefeld"/>, dazu „werkstueckwechselS“ je
    /// Werkstück und „werkzeugwechselS“). Er gilt nach Eingabe und Arbeitsplatz; null = es bleibt beim Standard bzw. beim Pflichtfeld.
    /// </summary>
    Zeitvorschlag? Vorschlag(string feld, Detailkopf kopf, IRichtwertquelle werte) => null;

    Detailergebnis Berechne(Detailauftrag auftrag, Maschinendaten maschine, IRichtwertquelle werte);
}

/// <summary>Vorgeschlagene Zeit mit Herkunft, z. B. 30 s aus „Richtwert Schraubstock“.</summary>
public sealed record Zeitvorschlag(decimal Wert, string Herkunft);

/// <summary>Belegung einer Aufspannung: Zuschnitte (gespannte Werkstücke) und Teile, die aus einem Zuschnitt entstehen.</summary>
public sealed record Teilung(int Zuschnitte, int TeileJeZuschnitt)
{
    public static Teilung Einzeln { get; } = new(1, 1);

    /// <summary>Teile je Aufspannung = Zuschnitte je Aufspannung · Teile je Zuschnitt.</summary>
    public int Teile => Zuschnitte * TeileJeZuschnitt;
}

/// <summary>Beschriftung der Ebene über den Elementen: erste und weitere Gruppe heißen verschieden (Spannen, Umspannen).</summary>
/// <param name="Bezeichnung">z. B. „Aufspannung“.</param>
/// <param name="Mehrzahl">z. B. „Aufspannungen“.</param>
/// <param name="Weitere">Zusatz ab der zweiten, z. B. „umspannen“.</param>
/// <param name="Wechsel">Feld für den Wechsel je Stück in der ersten, z. B. „Werkstückwechsel je Stück“.</param>
/// <param name="Wechselhinweis">Hinweis dazu.</param>
/// <param name="WeitererWechsel">Feld ab der zweiten, z. B. „Umspannen je Stück“.</param>
/// <param name="WeitererWechselhinweis">Hinweis dazu.</param>
/// <param name="Ruesthinweis">Hinweis zum Rüstanteil je Los.</param>
public sealed record Gliederung(
    string Bezeichnung,
    string Mehrzahl,
    string Weitere,
    string Wechsel,
    string Wechselhinweis,
    string WeitererWechsel,
    string WeitererWechselhinweis,
    string Ruesthinweis);

/// <summary>Zeitvorgabe im Kopf: Eingabe vor Arbeitsplatz vor <paramref name="Standard"/>; gleich benannt in Kopf, Arbeitsplatz und Ergebnis.</summary>
public sealed record Zeitvorgabefeld(string Name, string Bezeichnung, string Einheit, decimal Standard)
{
    public static Zeitvorgabefeld Verteilzeit { get; } = new("verteilzeitProzent", "Verteilzeit zv", "%", Detailrechner.StandardVerteilzeitProzent);

    public static Zeitvorgabefeld Grundruesten { get; } = new("grundruestzeitMin", "Grundrüsten", "min", Detailrechner.StandardGrundruestzeitMin);

    public static Zeitvorgabefeld JeWerkzeug { get; } = new("ruestzeitJeWerkzeugMin", "Rüsten je Werkzeug", "min", Detailrechner.StandardRuestzeitJeWerkzeugMin);

    public static Zeitvorgabefeld JeSchnitt { get; } = new("nebenzeitJeSchnittS", "Nebenzeit je Schnitt", "s", Detailrechner.StandardNebenzeitJeSchnittS);

    public static IReadOnlyList<Zeitvorgabefeld> Alle { get; } = [Verteilzeit, Grundruesten, JeWerkzeug, JeSchnitt];
}

/// <summary>
/// Technologie für die Oberfläche: aus dem Katalog des Moduls Ressourcen, mit Baustein alles, was die Maske braucht; ohne
/// Baustein (<paramref name="Baustein"/> = false) nur der Name – die Zeiten kommen dann von Hand.
/// </summary>
public sealed record Technologiebeschreibung(
    string Kennung,
    string Bezeichnung,
    bool Baustein,
    int Regelwerk,
    bool TrenntPersonenzeit,
    Gliederung? Gliederung,
    IReadOnlyList<Parameterdefinition> Kopffelder,
    IReadOnlyList<Zeitvorgabefeld> Zeitvorgaben,
    IReadOnlyList<Elementtypinfo> Elementtypen,
    IReadOnlyList<Richtwerttabelle> Tabellen);

/// <summary>Die installierten Technologie-Bausteine nach Kennung.</summary>
public sealed class Detailtechnologien
{
    /// <summary>Gespeicherte Details ohne Angabe stammen aus der Zeit, als es nur Drehen gab.</summary>
    public const string Altbestand = Drehtechnologie.Schluessel;

    private readonly Dictionary<string, IDetailtechnologie> _nachKennung;

    public Detailtechnologien(IEnumerable<IDetailtechnologie> technologien)
    {
        ArgumentNullException.ThrowIfNull(technologien);
        Alle = [.. technologien];
        _nachKennung = Alle.ToDictionary(t => t.Kennung, StringComparer.Ordinal);
    }

    /// <summary>Mitgelieferte Bausteine.</summary>
    public static Detailtechnologien Standard { get; } = new([new Drehtechnologie(), new Fraestechnologie(), new Bohrtechnologie()]);

    public IReadOnlyList<IDetailtechnologie> Alle { get; }

    public IDetailtechnologie? Finde(string? kennung) => kennung is not null && _nachKennung.TryGetValue(kennung, out var t) ? t : null;

    /// <summary>Klartext, warum es zu einer Kennung keine Detailkalkulation gibt.</summary>
    public static string OhneBaustein(string? kennung) => string.IsNullOrWhiteSpace(kennung)
        ? "Die Technologie der Detailkalkulation fehlt."
        : Technologie.Finde(kennung) is { } t
            ? $"Für {t.Bezeichnung} gibt es noch keine Detailkalkulation – Zeiten direkt im Arbeitsgang eintragen."
            : $"Technologie „{kennung}“ ist unbekannt.";

    /// <summary>Alle Technologien des Katalogs außer „Sonstige“, mit Beschreibung, wo es einen Baustein gibt.</summary>
    public IReadOnlyList<Technologiebeschreibung> Beschreibungen() =>
        [.. Technologie.Alle.Where(t => t.Kennung != Technologie.Sonstige).Select(t => Finde(t.Kennung) is { } b
            ? new Technologiebeschreibung(b.Kennung, b.Bezeichnung, true, b.Regelwerk, b.TrenntPersonenzeit, b.Gliederung, b.Kopffelder, b.Zeitvorgaben, b.Elemente.Beschreibungen(), b.Tabellen)
            : new Technologiebeschreibung(t.Kennung, t.Bezeichnung, false, 0, false, null, [], [], [], []))];

    /// <summary>Elementtyp aus irgendeiner Technologie (Bausteinbibliothek: Elemente ohne Kopf).</summary>
    public IBearbeitungselement? FindeElement(string? typ) => Alle.Select(t => t.Elemente.Finde(typ)).FirstOrDefault(e => e is not null);
}
