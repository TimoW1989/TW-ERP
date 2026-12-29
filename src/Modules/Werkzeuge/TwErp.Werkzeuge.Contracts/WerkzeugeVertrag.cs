using TwErp.Kernel.Modules;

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
