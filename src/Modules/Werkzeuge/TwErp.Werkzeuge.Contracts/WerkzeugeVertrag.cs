using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;

namespace TwErp.Werkzeuge.Contracts;

/// <summary>Schlüssel der Feldberechtigungen des Moduls.</summary>
public static class WerkzeugeFeldrechte
{
    /// <summary>Preise der Komponenten und Wert der Bestellvorschläge.</summary>
    public const string PreisSehen = "werkzeuge.preis.sehen";
}

/// <summary>Was ein Werkzeug ist. Bestimmt den Nummernbereich des Komplettwerkzeugs; die Merkmale stehen an der Klasse.</summary>
public enum Werkzeugart
{
    Schaftfraeser,
    Planfraeser,
    Bohrer,
    Gewindewerkzeug,
    Reibahle,
    Wendeschneidplatte,

    /// <summary>Plattenträger.</summary>
    Traeger,

    /// <summary>Aufnahme zwischen Werkzeug und Spindel.</summary>
    Halter,
    Drehhalter,

    /// <summary>Spannzange, Verlängerung, Reduzierung.</summary>
    Zwischenstueck,
    Saegeblatt,
    Messer,

    /// <summary>Düse, Schutzglas, Filter: nur Bestand und Meldebestand.</summary>
    Verschleissteil,
    Sonstiges,
}

/// <summary>Woran gemessen wird, wie lange eine Schneide hält.</summary>
public enum Standgroessenart
{
    /// <summary>Minuten im Eingriff.</summary>
    Zeit,

    /// <summary>Meter Bohr- oder Fräsweg.</summary>
    Weg,

    /// <summary>Teile, Gewinde oder Schnitte.</summary>
    Stueck,
}

public enum Bestandszustand
{
    Neu,
    Gebraucht,
    ZumSchleifen,
    BeimSchleifer,
    Schrott,
}

/// <param name="Lagerort">Ganzer Weg, z. B. „Schrank 1 / Schublade 3 / Fach 5“.</param>
public sealed record BestandInfo(string Lagerort, Bestandszustand Zustand, int Menge);

/// <param name="Klasse">Schlüssel der Werkzeugklasse.</param>
/// <param name="Schneiden">Schneidenzahl, bei Wendeschneidplatten die nutzbaren Kanten.</param>
/// <param name="Standgroesse">Einer neuen Schneide, in der Einheit der <paramref name="Standgroessenart"/>.</param>
/// <param name="PreisEuro">Je Stück.</param>
public sealed record KomponenteInfo(string Nummer, string Bezeichnung, string Klasse, Werkzeugart Art, string? Schneidstoff, int? Schneiden, string? Hersteller, string? Bestellnummer, [property: TwErp.Kernel.Sicherheit.Feldrecht(WerkzeugeFeldrechte.PreisSehen)] string? Lieferant, Standgroessenart? Standgroessenart, decimal? Standgroesse,
    decimal? StandgroesseNachSchliff, int? HoechsteNachschliffe, int? Meldebestand, bool Gesperrt, IReadOnlyList<BestandInfo> Bestand, [property: TwErp.Kernel.Sicherheit.Feldrecht(WerkzeugeFeldrechte.PreisSehen)] decimal? PreisEuro);

public sealed record StuecklistenInfo(string Komponente, string Bezeichnung, int Menge);

/// <summary>Typ eines montierten Werkzeugs. Die Nummer ist der Name in CAM, NC-Programm und Steuerung.</summary>
public sealed record KomplettwerkzeugInfo(string Nummer, string Bezeichnung, string Klasse, Werkzeugart Art, decimal? LaengeMm, decimal? DurchmesserMm, decimal? AuskraglaengeMm, int? Schneiden, Standgroessenart? Standgroessenart, decimal? Standgroesse, string? Aufnahme,
    bool Gesperrt, IReadOnlyList<StuecklistenInfo> Stueckliste);

/// <param name="Komplettwerkzeug">Entweder dies oder <paramref name="Betriebsmittel"/>.</param>
/// <param name="EingriffJeTeil">Minuten, Meter oder Stück je Teil, je nach <paramref name="Standgroessenart"/>.</param>
public sealed record WerkzeuglistenzeileInfo(string? Platz, string? Komplettwerkzeug, string? Betriebsmittel, string? Bezeichnung, decimal? EingriffJeTeil, Standgroessenart? Standgroessenart, string? Bemerkung);

public sealed record WerkzeuglisteInfo(string Nummer, int Versionsnummer, string Arbeitsplatz, string Programm, string? Artikel, string? Index, string? Arbeitsgang, IReadOnlyList<WerkzeuglistenzeileInfo> Zeilen);

/// <summary>Was die Werkzeugliste für eine Stückzahl verlangt, ohne Blick ins Magazin (Bruttobedarf).</summary>
/// <param name="Bedarf">Stück × Eingriff je Teil; null ohne Eingriff.</param>
/// <param name="Anzahl">So viele gleiche Werkzeuge braucht es, wenn jedes neu anfängt; mindestens 1.</param>
public sealed record RuestbedarfInfo(string Komplettwerkzeug, string Bezeichnung, decimal? Bedarf, Standgroessenart? Standgroessenart, decimal? Standgroesse, int Anzahl);

/// <summary>Was gegenüber dem Magazin der Maschine fehlt (Nettobedarf). Der Reststand ist der zuletzt eingetragene, nicht gerechnet.</summary>
/// <param name="Fehlen">So viele sind noch einzusetzen; 0 = es stecken genug. Ob sie reichen, ist bei unbekanntem <paramref name="Rest"/> offen.</param>
/// <param name="Steckt">Brauchbare im Magazin.</param>
/// <param name="Rest">Summe ihrer Reststände; null = unbekannt oder keines.</param>
public sealed record NettobedarfInfo(string Komplettwerkzeug, string Bezeichnung, int Fehlen, int Steckt, decimal? Bedarf, decimal? Rest, Standgroessenart? Standgroessenart);

/// <param name="Plaetze">Platzzahl des Magazins; null, solange keines eingerichtet ist.</param>
/// <param name="Entladen">So viele Plätze müssen vorher frei werden.</param>
public sealed record RuestbedarfNettoInfo(int Fehlen, int? Plaetze, int? Frei, int Entladen, IReadOnlyList<NettobedarfInfo> Zeilen);

/// <summary>Lesender Zugriff auf Werkzeuge und Werkzeuglisten des aktuellen Mandanten.</summary>
public interface IWerkzeugAuskunft
{
    Task<KomponenteInfo?> KomponenteAsync(string nummer, CancellationToken ct = default);

    Task<KomplettwerkzeugInfo?> KomplettwerkzeugAsync(string nummer, CancellationToken ct = default);

    /// <summary>Zuletzt freigegebene Version zu Arbeitsplatz und Programmname (Groß- und Kleinschreibung zählt nicht); null ohne freigegebene oder bei gesperrter Liste.</summary>
    Task<WerkzeuglisteInfo?> WerkzeuglisteAsync(string arbeitsplatz, string programm, CancellationToken ct = default);

    /// <summary>Zuletzt freigegebene Versionen zu einem Arbeitsgang des Artikels, je Maschine und Programm eine.</summary>
    Task<IReadOnlyList<WerkzeuglisteInfo>> WerkzeuglistenZuArbeitsgangAsync(string artikel, string? index, string arbeitsgang, CancellationToken ct = default);

    /// <summary>Bruttobedarf einer Werkzeugliste für <paramref name="stueck"/> Teile; leer, wenn es die Version nicht gibt.</summary>
    Task<IReadOnlyList<RuestbedarfInfo>> RuestbedarfAsync(string werkzeugliste, int versionsnummer, int stueck, CancellationToken ct = default);

    /// <summary>Nettobedarf an einem Arbeitsplatz; null, wenn es die Version nicht gibt.</summary>
    Task<RuestbedarfNettoInfo?> NettobedarfAsync(string arbeitsplatz, string werkzeugliste, int versionsnummer, int stueck, CancellationToken ct = default);
}

/// <summary>Offener Beleg, der eine Werkzeugliste nennt.</summary>
/// <param name="Beleg">Klartext, z. B. „Fertigungsauftrag 4000123, Arbeitsgang 20“.</param>
/// <param name="Transaktion">Transaktion zum Öffnen, z. B. <c>CO03 4000123</c>.</param>
public sealed record Werkzeuglistenverwendung(string Beleg, string? Transaktion);

/// <summary>
/// Erweiterungspunkt „Wird die Werkzeugliste noch gebraucht?“ (Regel R4): Belegmodule melden offene Vorgänge, die sie nennen. Das Modul Werkzeuge fragt vor dem Sperren und Löschen und kennt die Belege nicht.
/// </summary>
[Erweiterungspunkt]
public interface IWerkzeuglistenverwendung
{
    /// <summary>Offene Vorgänge zur Nummer, höchstens 20.</summary>
    Task<IReadOnlyList<Werkzeuglistenverwendung>> OffeneAsync(string werkzeugliste, CancellationToken ct = default);
}

/// <summary>Arbeitsgang, für den gerüstet wird, ohne Kunde und Preis.</summary>
/// <param name="Bezug">So merken sich Buchungen, wofür ein Werkzeug verbraucht ist.</param>
/// <param name="Beleg">Klartext, z. B. „Fertigungsauftrag 4000123, Arbeitsgang 0020 Fräsen“.</param>
/// <param name="Teil">Bezeichnung des Teils.</param>
/// <param name="Stueck">So viele sind an diesem Arbeitsgang noch zu fertigen.</param>
/// <param name="Werkzeugliste">Am Arbeitsgang eingetragen; der Text muss keine Nummer sein.</param>
/// <param name="Laeuft">Der Arbeitsgang ist gestartet und nicht unterbrochen.</param>
/// <param name="Halt">Warum nicht gefertigt werden darf, für Benutzer ohne Einsicht in den Beleg nur, dass es so ist; null = frei.</param>
/// <param name="Hinweis">Was beim Scannen aufgefallen ist, z. B. ein anderer Arbeitsplatz.</param>
/// <param name="Meldecode">Damit öffnet die Rückmeldung denselben Auftrag.</param>
public sealed record Ruestauftrag(Objektbezug Bezug, string Beleg, string Auftrag, string Arbeitsgang, string Teil, string? Artikel, string? Index, string? Arbeitsplatz, int Stueck, DateOnly? Endtermin, string? Programm, string? Werkzeugliste, int? Werkzeuglistenversion,
    bool Laeuft, string? Halt, string? Hinweis, string? Meldecode)
{
    /// <summary>Fertig gemeldet, entfallen oder mit dem Beleg beendet: Hier wird nichts mehr verbraucht.</summary>
    public bool Beendet { get; init; }
}

/// <summary>
/// Erweiterungspunkt „Wofür wird gerüstet?“ (Regel R4): Das Belegmodul kennt Arbeitsgänge, Karten und den Vorrat je Maschine. Das Modul Werkzeuge fragt beim Rüsten und Melden und kennt die Belege nicht. Es prüft vorher das Recht zum Rüsten; die Antwort enthält deshalb weder Kunde noch Preis noch Vorgabezeit.
/// </summary>
[Erweiterungspunkt]
public interface IRuestauftraege
{
    /// <summary>Arbeitsgang zu einer gescannten Karte, einer Auftragsnummer oder dem Schlüssel eines <see cref="Ruestauftrag.Bezug"/>.</summary>
    /// <param name="arbeitsplatz">An dem gerüstet wird: Bei mehreren offenen Arbeitsgängen zählt der dort.</param>
    Task<Ruestauftrag?> FindeAsync(string code, string? arbeitsplatz, CancellationToken ct = default);

    /// <summary>Offene Arbeitsgänge einer Maschine: laufende, dann unterbrochene, dann wartende, je nach Endtermin; höchstens <paramref name="hoechstens"/>.</summary>
    Task<IReadOnlyList<Ruestauftrag>> WartendeAsync(string arbeitsplatz, int hoechstens, CancellationToken ct = default);
}
