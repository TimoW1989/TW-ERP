using TwErp.Kernel.Objekte;

namespace TwErp.Pruefmittel.Contracts;

/// <summary>Schlüssel der Feldberechtigungen des Moduls.</summary>
public static class PruefmittelFeldrechte
{
    /// <summary>Anschaffungswert und Kosten der Kalibrierung.</summary>
    public const string KostenSehen = "pruefmittel.kosten.sehen";
}

/// <summary>Wofür ein Prüfmittel da ist.</summary>
public enum Pruefmittelklasse
{
    /// <summary>Für die Abnahme; mit Frist und Sperre.</summary>
    Ueberwacht,

    /// <summary>Ohne Frist und nicht für die Abnahme, z. B. Maßband.</summary>
    Hilfsmittel,

    /// <summary>Nur zum Kalibrieren anderer Prüfmittel, z. B. Endmaßsatz; mit Frist.</summary>
    Normal,
}

public enum Pruefmittelstatus
{
    /// <summary>Noch keine Erstprüfung abgeschlossen.</summary>
    Ungeprueft,
    Frei,
    Gesperrt,

    /// <summary>Beim Labor oder in Reparatur.</summary>
    AusserHaus,
    Verloren,
    Ausgemustert,
}

/// <summary>Stand der Frist am Stichtag.</summary>
public enum Kalibrierfrist
{
    /// <summary>Keine Frist: Hilfsmittel oder noch nie kalibriert.</summary>
    Keine,
    InOrdnung,

    /// <summary>Im Vorlauf vor dem Fristtag, diesen eingeschlossen.</summary>
    BaldFaellig,
    Ueberfaellig,
}

/// <summary>Wie kalibriert wird.</summary>
public enum Kalibrierweg
{
    Intern,

    /// <summary>Hersteller oder Labor mit Werkszeugnis.</summary>
    Extern,
    ExternAkkreditiert,

    /// <summary>Statt einer Kalibrierung genügt die Zwischenprüfung.</summary>
    NurZwischenpruefung,
    Keiner,
}

public enum Kalibrierart
{
    Erstpruefung,
    Regel,

    /// <summary>Nach einem Sturz, einer Reparatur oder einem Verdacht.</summary>
    Ausserplanmaessig,

    /// <summary>Kurzer Vergleich zwischendurch; verschiebt die Frist nicht.</summary>
    Zwischenpruefung,
}

public enum Kalibrierurteil
{
    Bestanden,
    NichtBestanden,
}

/// <summary>Grenze der erlaubten Abweichung: fester Teil plus Anteil je Einheit der Länge (<c>a + b · L</c>), in der Einheit des Messbereichs.</summary>
public sealed record Fehlergrenze(decimal Fest, decimal JeLaenge = 0m)
{
    public decimal Bei(decimal laenge) => Fest + (JeLaenge * Math.Abs(laenge));
}

/// <summary>Prüfmittel aus Sicht anderer Module, am gefragten Tag.</summary>
/// <param name="Typ">Schlüssel des Prüfmitteltyps; null nach dem Umzug aus den Betriebsmitteln.</param>
/// <param name="MessbereichVon">Mit <paramref name="MessbereichBis"/>, <paramref name="Aufloesung"/> und <paramref name="Fehlergrenze"/> in <paramref name="Einheit"/>.</param>
/// <param name="Einschraenkung">z. B. „nur 0–100 mm“.</param>
/// <param name="Einsetzbar">Geprüft, nicht gesperrt und in der Frist.</param>
/// <param name="Grund">Klartext, warum nicht; null, wenn einsetzbar.</param>
public sealed record PruefmittelInfo(string Nummer, string Bezeichnung, string? Typ, Pruefmittelklasse Klasse, Pruefmittelstatus Status, string? Seriennummer, decimal? MessbereichVon, decimal? MessbereichBis, string? Einheit,
    decimal? Aufloesung, Fehlergrenze? Fehlergrenze, string? Einschraenkung, string? Arbeitsplatz, DateOnly? FaelligAm, Kalibrierfrist Frist, bool Einsetzbar, string? Grund)
{
    /// <summary>Darf eine Abnahme belegen. Hilfsmittel und Normale dürfen das nie.</summary>
    public bool FuerAbnahme => Einsetzbar && Klasse == Pruefmittelklasse.Ueberwacht;
}

/// <summary>Lesender Zugriff auf die Prüfmittel des aktuellen Mandanten.</summary>
public interface IPruefmittelAuskunft
{
    /// <param name="stichtag">Tag, an dem es benutzt werden soll; null = heute.</param>
    Task<PruefmittelInfo?> LesenAsync(string nummer, DateOnly? stichtag = null, CancellationToken ct = default);

    /// <summary>Fest zugeordnete Prüfmittel eines Arbeitsplatzes, ohne ausgemusterte.</summary>
    Task<IReadOnlyList<PruefmittelInfo>> FuerArbeitsplatzAsync(string arbeitsplatz, DateOnly? stichtag = null, CancellationToken ct = default);
}

public enum Sperrgrund
{
    Heruntergefallen,
    Beschaedigt,

    /// <summary>Die Anzeige passt nicht zum Teil.</summary>
    Unplausibel,
    Verloren,
    Sonstiges,
}

/// <param name="Bezug">Woran es aufgefallen ist, z. B. ein Prüfauftrag. Derselbe Bezug sperrt nur einmal.</param>
public sealed record Sperrauftrag(string Nummer, Sperrgrund Grund, string? Text, Objektbezug Bezug);

/// <summary>Kommando: Prüfmittel sperren, z. B. aus einer Störmeldung. Rechte prüft der Aufrufer. Idempotent je Bezug.</summary>
public interface IPruefmittelsperre
{
    /// <summary>false, wenn es das Prüfmittel nicht gibt oder es ausgemustert ist.</summary>
    Task<bool> SperrenAsync(Sperrauftrag auftrag, CancellationToken ct = default);
}
