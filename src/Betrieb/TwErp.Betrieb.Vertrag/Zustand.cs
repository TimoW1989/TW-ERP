using System.Text.Encodings.Web;
using System.Text.Json;

namespace TwErp.Betrieb.Vertrag;

/// <summary>Schritte eines Updates in der Reihenfolge der Anzeige.</summary>
public static class Updateschritt
{
    public const string Holen = "holen";
    public const string Sichern = "sichern";
    public const string Stoppen = "stoppen";
    public const string Migrieren = "migrieren";
    public const string Starten = "starten";
    public const string Pruefen = "pruefen";

    /// <summary>Kein regulärer Schritt: der alte Stand wird wiederhergestellt.</summary>
    public const string Rueckfall = "rueckfall";

    public static IReadOnlyList<string> Alle { get; } = [Holen, Sichern, Stoppen, Migrieren, Starten, Pruefen];
}

/// <summary>Ausgang eines Laufs.</summary>
public static class Laufergebnis
{
    public const string Erfolgreich = "erfolgreich";

    /// <summary>Gescheitert, der vorige Stand läuft wieder.</summary>
    public const string Rueckfall = "rueckfall";

    /// <summary>Vom Betriebsdienst abgelehnt, nichts geändert.</summary>
    public const string Abgelehnt = "abgelehnt";

    /// <summary>Vor der ersten Änderung gescheitert (z. B. Paket nicht ladbar, Prüfsumme falsch), nichts geändert.</summary>
    public const string Unveraendert = "unveraendert";
}

/// <summary>Laufendes oder letztes Update einer Umgebung; ohne <paramref name="Ende"/> läuft es noch.</summary>
public sealed record Laufstand(
    string Kennung, string Umgebung, string? Von, string Auf, string Benutzer, DateTimeOffset Beginn, string Schritt,
    DateTimeOffset? Ende = null, string? Ergebnis = null, string? Grund = null);

/// <summary>Veröffentlichte Version aus der Bezugsquelle.</summary>
/// <param name="Kandidat">Noch nicht allgemein freigegeben (Vorabversion).</param>
/// <param name="Aenderungen">Einzelne Zeilen, reiner Text.</param>
public sealed record Veroeffentlichung(string Version, DateTimeOffset? Datum, bool Kandidat, IReadOnlyList<string> Aenderungen);

/// <summary>Letzte Abfrage der Bezugsquelle. Bei einem Fehler bleibt die zuletzt geladene Liste stehen.</summary>
public sealed record Versionspruefung(DateTimeOffset? Versuch, DateTimeOffset? Erfolg, string? Fehler, IReadOnlyList<Veroeffentlichung> Versionen)
{
    public static Versionspruefung Leer { get; } = new(null, null, null, []);
}

public sealed record Umgebungsstand(string Kennung, string? Aktiv, string? Vorher);

/// <summary>
/// Nächtliche Sicherung einer Umgebung auf einem Linux-Server: nur Zeitpunkte, keine Pfade und keine Fehlertexte. Der Dienst nennt, was war;
/// ob das eine Warnung wert ist, entscheidet der Leser mit <see cref="Warnung"/> zu seiner eigenen Zeit.
/// </summary>
/// <param name="Seit">Seitdem beobachtet der Betriebsdienst die Umgebung; davor konnte keine Nacht ausfallen, von der er wüsste.</param>
/// <param name="Gut">Letzte fertige und geprüfte nächtliche Sicherung.</param>
/// <param name="Gescheitert">Letzter gescheiterter Versuch, solange keiner danach gelang.</param>
public sealed record Nachtsicherung(DateTimeOffset? Seit, DateTimeOffset? Gut, DateTimeOffset? Gescheitert)
{
    public const string Fehlt = "fehlt";
    public const string Fehlgeschlagen = "gescheitert";
    public const string ZuAlt = "zuAlt";

    /// <summary>
    /// Eine Nacht ist ausgefallen: 24 Stunden bis zur nächsten und ein halber Tag dazu, für Wiederholungen, Zeitumstellung und einen Rechner, der
    /// nachts aus war und morgens nachholt.
    /// </summary>
    public static readonly TimeSpan Hoechstalter = TimeSpan.FromHours(36);

    /// <summary><see cref="Fehlt"/>, <see cref="Fehlgeschlagen"/>, <see cref="ZuAlt"/> oder null, wenn alles in Ordnung oder nichts bekannt ist.</summary>
    public string? Warnung(DateTimeOffset jetzt) =>
        Gescheitert is { } gescheitert && !(Gut >= gescheitert) ? Fehlgeschlagen
        : !(jetzt - (Gut ?? Seit) > Hoechstalter) ? null
        : Gut is null ? Fehlt : ZuAlt;
}

/// <summary>
/// Laufzeit des öffentlichen Zertifikats. Alle Fristen sind Anteile davon, denn die Laufzeiten werden kürzer (90, 45, 6 Tage).
/// </summary>
public sealed record Zertifikatstand(DateTimeOffset Ab, DateTimeOffset Bis)
{
    public const string Ueberfaellig = "ueberfaellig";
    public const string Abgelaufen = "abgelaufen";

    /// <summary>Verlängert wird im letzten Drittel, bei sehr kurzen Laufzeiten schon ab der Hälfte: So bleiben mehrere tägliche Versuche.</summary>
    public DateTimeOffset VerlaengernAb => Bis - (Bis - Ab) / (Bis - Ab < TimeSpan.FromDays(10) ? 2 : 3);

    /// <summary>
    /// Im letzten Viertel hätte die Verlängerung längst gelingen müssen: <see cref="Ueberfaellig"/>, danach <see cref="Abgelaufen"/>, sonst null.
    /// </summary>
    public string? Warnung(DateTimeOffset jetzt) => jetzt >= Bis ? Abgelaufen : jetzt >= Bis - (Bis - Ab) / 4 ? Ueberfaellig : null;
}

/// <summary>Zustandsdatei, die der Betriebsdienst je Umgebung schreibt und der Host nur lesen darf.</summary>
/// <param name="Zeit">Lebenszeichen: ist es alt, läuft der Betriebsdienst nicht.</param>
/// <param name="InDevGelaufen">Versionen, die Prod nehmen darf.</param>
/// <param name="Stoerung">Klartext, warum der Dienst gerade keine Updates ausführt (z. B. unsichere Rechte); sonst null.</param>
/// <param name="Lauf">Laufendes oder letztes Update dieser Umgebung.</param>
/// <param name="Sicherung">Null: keine nächtliche Sicherung auf diesem System (Windows), oder ein älterer Betriebsdienst, der sie nicht meldet.</param>
/// <param name="Zertifikat">Null: kein öffentliches Zertifikat, also eigene Zertifizierungsstelle oder Windows.</param>
public sealed record Betriebszustand(
    int Format, DateTimeOffset Zeit, string Dienstversion, IReadOnlyList<Umgebungsstand> Umgebungen, IReadOnlyList<string> InDevGelaufen,
    Versionspruefung Pruefung, string? Stoerung, Laufstand? Lauf, Nachtsicherung? Sicherung = null, Zertifikatstand? Zertifikat = null)
{
    public const string Dateiname = "zustand.json";
}

/// <summary>Lesen und Schreiben der Zustandsdatei.</summary>
public static class Zustandsformat
{
    public const int Nummer = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static byte[] Schreiben(Betriebszustand zustand) => JsonSerializer.SerializeToUtf8Bytes(zustand, Json);

    /// <summary>Null, wenn die Datei fehlt, gerade ersetzt wird oder ein unbekanntes Format hat.</summary>
    public static Betriebszustand? Lesen(string datei)
    {
        try
        {
            using var strom = new FileStream(datei, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var zustand = JsonSerializer.Deserialize<Betriebszustand>(strom, Json);
            return zustand is { Format: Nummer, Umgebungen: not null, InDevGelaufen: not null, Pruefung.Versionen: not null } ? zustand : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}

/// <summary>Ordner unter <c>&lt;Wurzel&gt;/betrieb</c>, die Host und Betriebsdienst gemeinsam kennen.</summary>
public static class Betriebsordner
{
    public const string Name = "betrieb";

    /// <summary>Hier legt nur der Host dieser Umgebung Aufträge an; lesen und löschen darf nur der Betriebsdienst.</summary>
    public static string Auftraege(string betrieb, string umgebung) => Path.Combine(betrieb, "auftraege", umgebung);

    /// <summary>Hier schreibt nur der Betriebsdienst; der Host dieser Umgebung liest.</summary>
    public static string Zustand(string betrieb, string umgebung) => Path.Combine(betrieb, "zustand", umgebung);

    public static string Zustandsdatei(string betrieb, string umgebung) => Path.Combine(Zustand(betrieb, umgebung), Betriebszustand.Dateiname);
}
