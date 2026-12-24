using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Domain.Zuschnitt;

/// <summary>Zuschnitt: Maße sind die des Verkaufsteils. Fertigteil: Aus Fertigmaß und Aufmaß wird erst das Rohmaß.</summary>
public enum Zuschnittnutzung
{
    Zuschnitt,
    Fertigteil,
}

/// <param name="Menge">Verkaufte Zuschnitte bzw. Fertigteile.</param>
/// <param name="TeileJeZuschnitt">Nur Fertigteil: so viele Teile werden aus einem gemeinsamen Zuschnitt gefertigt.</param>
public sealed record Zuschnittzeile(decimal? LaengeMm, decimal? BreiteMm, int? Menge, bool Drehen = true, int? TeileJeZuschnitt = null);

/// <summary>Format von Hand: Pressplatte oder Reststück, in der Plattendicke des Plans.</summary>
/// <param name="BesaeumrandMm">Je Seite; leer = Vorgabe für Lager- bzw. Pressplatten.</param>
/// <param name="Anzahl">So viele gibt es; leer = beliebig viele.</param>
/// <param name="Pressplatte">Frisch gepresst: Der Pressrand fällt weg, und freier Platz lässt sich mit Lagerplatten füllen. Das Maß gilt vor dem Besäumen.</param>
public sealed record Handformat(decimal? LaengeMm, decimal? BreiteMm, decimal? BesaeumrandMm = null, int? Anzahl = null, bool Pressplatte = false);

/// <summary>Grenze je Lagerplatte beim Auffüllen.</summary>
/// <param name="Hoechstens">Höchstzahl über den ganzen Plan; 0 = nicht mitschneiden, leer = so viele wie passen.</param>
public sealed record Lagergrenze(string Artikel, int? Hoechstens);

/// <param name="Werkstoff">Werkstoffnummer; ohne sie rechnet der Plan nur mit Formaten von Hand.</param>
/// <param name="Sorte">Schränkt die Lagerplatten ein, ebenso <paramref name="Farbe"/>.</param>
/// <param name="DickeMm">Endstärke.</param>
/// <param name="Hobeln">Beide Seiten hobeln, auch wenn es die Endstärke als Platte gibt.</param>
/// <param name="PlattendickeMm">Von Hand gewählte Plattendicke; leer = die dünnste passende.</param>
/// <param name="FugeMm">Von Hand gewählte Fuge; leer = Vorgabe.</param>
/// <param name="Saege">Arbeitsplatznummer der Säge; leer = ohne Grenzen, höchstens drei Schnittstufen.</param>
/// <param name="Einordnung">Neuware, Rezyklat oder Mahlgut; schränkt die Lagerplatten ein wie <paramref name="Sorte"/>.</param>
/// <param name="KlemmrandMm">Von Hand gewählter Platz für den Spanner; leer = der der Säge, sonst die Vorgabe.</param>
/// <param name="Auffuellen">Freien Platz auf Pressplatten mit Lagerplatten füllen.</param>
/// <param name="Lagergrenzen">Nur Abweichungen; nicht genannte Lagerplatten sind ohne Grenze dabei.</param>
public sealed record Zuschnittanforderung(
    Zuschnittnutzung Nutzung,
    string? Werkstoff,
    string? Sorte,
    string? Farbe,
    decimal? DickeMm,
    IReadOnlyList<Zuschnittzeile>? Zeilen,
    bool Hobeln = false,
    decimal? PlattendickeMm = null,
    decimal? FugeMm = null,
    string? Saege = null,
    IReadOnlyList<Handformat>? Formate = null,
    decimal? AufmassMm = null,
    decimal? TeileabstandMm = null,
    string? Einordnung = null,
    decimal? KlemmrandMm = null,
    bool Auffuellen = false,
    IReadOnlyList<Lagergrenze>? Lagergrenzen = null);

/// <summary>Lagerplatte des Werkstoffs als Kandidat.</summary>
public sealed record Plattenangebot(string Artikel, string Bezeichnung, string? Sorte, string? Farbe, string? Oberflaeche, decimal DickeMm, decimal LaengeMm, decimal BreiteMm, string? Einordnung = null);

/// <summary>Säge mit ihren Grenzen, wie sie am Arbeitsplatz gepflegt sind.</summary>
public sealed record Saegeangabe(string Nummer, string Bezeichnung, decimal? SchnitthoeheMm, decimal? PlattenmasseKg, Verschnittgrenzen Grenzen, bool Gepflegt);

/// <summary>Was die Planung außer der Anforderung braucht; der Aufrufer liest es aus den Stammdaten.</summary>
/// <param name="DichteGcm3">0 = keine Masse.</param>
/// <param name="HobelSpanMm">Größter Span je Durchgang an der Hobelmaschine; null = nicht gepflegt.</param>
public sealed record Zuschnittstamm(Zuschnittvorgaben Vorgaben, IReadOnlyList<Plattenangebot> Platten, Saegeangabe? Saege, decimal DichteGcm3 = 0m, decimal? HobelSpanMm = null);

/// <summary>Woher die Schnittfuge kommt.</summary>
public enum Fugenherkunft
{
    Staffel,
    FesteFuge,
    VonHand,
}

/// <summary>Zuschnitt, der gesägt wird.</summary>
/// <param name="Zeile">Nummer der Eingabezeile ab 1.</param>
/// <param name="Stueck">Zu sägende Zuschnitte.</param>
/// <param name="Anordnung">„2 × 1“ Fertigteile in Länge × Breite; null bei einem Teil je Zuschnitt.</param>
/// <param name="Ueberzaehlig">Fertigteile, die über die Menge hinaus entstehen.</param>
public sealed record Rohzuschnitt(int Zeile, decimal LaengeMm, decimal BreiteMm, int Stueck, bool Drehen, string? Anordnung, int Ueberzaehlig);

/// <summary>Hobeln beider Seiten von der Plattendicke auf die Endstärke.</summary>
/// <param name="SpanRichtwert">Die Maschine nennt keinen größten Span; es gilt die Schätzung von 1,0 mm.</param>
public sealed record Hobelangabe(decimal ZugabeMm, decimal JeSeiteMm, int DurchgaengeJeSeite, decimal SpanMm, bool SpanRichtwert);

/// <summary>Woher der Klemmrand kommt.</summary>
public enum Klemmherkunft
{
    Saege,
    Vorgabe,
    VonHand,
}

/// <param name="Mm">Damit ist gerechnet.</param>
/// <param name="VorgabeMm">Ohne Eingabe von Hand gälte dieser Wert.</param>
public sealed record Klemmangabe(decimal Mm, Klemmherkunft Herkunft, decimal VorgabeMm);

/// <summary>Lagerplatten, die aus dem freien Platz der Pressplatten entstehen.</summary>
/// <param name="Kg">In fertiger Dicke, alle zusammen; null ohne Dichte.</param>
public sealed record Lagerzugang(string Artikel, string Bezeichnung, decimal LaengeMm, decimal BreiteMm, decimal DickeMm, int Anzahl, decimal? Kg);

/// <summary>Ein Weg: ein Plattenformat mit seinem Plan.</summary>
/// <param name="VonHand">Format von Hand, sonst Lagerplatte.</param>
/// <param name="Artikel">Lagerplatten in diesem Format.</param>
/// <param name="AusbeuteProzent">Nur die Zuschnitte; Lagerplatten stehen in <paramref name="LagerProzent"/>.</param>
/// <param name="AbfallProzent">Abfall im Verhältnis zur Fläche der Zuschnitte und Lagerplatten, auf eine Stelle.</param>
/// <param name="VerschnittProzent">
/// Dasselbe Verhältnis auf zwei Stellen, für die Kalkulation: Zuschnitte × (1 + dieser Satz) = Zuschnitte plus ihr Abfallanteil.
/// Der Abfall verteilt sich nach Fläche auf Zuschnitte und Lagerplatten, deshalb ist es für beide derselbe Satz. Verwertbare Reste zählen nicht dazu.
/// </param>
/// <param name="Meldungen">Andere Fuge, passt nur ganz genau, Lagerplatte im Rest, Spanner, kleinerer Besäumrand.</param>
/// <param name="Lager">Fürs Lager mitgefertigt; leer ohne Auffüllen.</param>
public sealed record Zuschnittweg(string Name, bool VonHand, decimal LaengeMm, decimal BreiteMm, decimal BesaeumrandMm, int? Anzahl, IReadOnlyList<Plattenangebot> Artikel, bool Empfohlen,
    Verschnittergebnis Ergebnis, decimal AusbeuteProzent, decimal AbfallProzent, decimal VerschnittProzent, decimal? PlattenmasseKg, IReadOnlyList<string> Meldungen,
    bool Pressplatte, decimal LagerProzent, IReadOnlyList<Lagerzugang> Lager);

/// <param name="Lagerformate">Lagerplatten, mit denen sich Pressplatten füllen lassen, auch die abgewählten.</param>
public sealed record Zuschnittplan(decimal PlattendickeMm, string Dickenwahl, Hobelangabe? Hobeln, decimal FugeMm, Fugenherkunft Fugenherkunft, IReadOnlyList<Rohzuschnitt> Zuschnitte,
    IReadOnlyList<Zuschnittweg> Wege, IReadOnlyList<string> Hinweise,
    Klemmangabe Klemmrand, IReadOnlyList<Plattenangebot> Lagerformate);
