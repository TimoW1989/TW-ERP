using TwErp.Kernel.Modules;

namespace TwErp.Vorgang.Domain;

public enum Rueckfragestatus
{
    /// <summary>Der Empfänger ist dran.</summary>
    Offen,

    /// <summary>Der Empfänger braucht noch etwas vom Fragenden.</summary>
    Nachgefragt,
    Beantwortet,
    Zurueckgezogen,

    /// <summary>Am Objekt ist nichts mehr zu klären.</summary>
    Hinfaellig,
}

public enum Rueckfrageaktion
{
    Uebernehmen,
    Nachfragen,

    /// <summary>Der Fragende beantwortet eine Nachfrage.</summary>
    Ergaenzen,
    Antworten,
    Zurueckziehen,
}

/// <summary>Auf welcher Seite der Benutzer steht; wer beide Rollen hat, steht auf beiden.</summary>
public sealed record Rueckfrageseite(bool Absender, bool Empfaenger);

/// <summary>Regeln einer Rückfrage, ohne Persistenz.</summary>
public static class Rueckfragenregeln
{
    public const string Nummernkreis = "vorgang.rueckfrage";
    public const string Nummernformat = "RF-{JJJJ}-{N:4}";
    public const int TextMaxLaenge = 2000;
    public const int BelegeHoechstens = 10;

    public static bool IstOffen(Rueckfragestatus status) => status is Rueckfragestatus.Offen or Rueckfragestatus.Nachgefragt;

    /// <summary>Darf der Benutzer das gerade tun?</summary>
    /// <param name="entschieden">Die Antwort war eine Entscheidung: Dann stellt man eine neue Rückfrage, statt sie wieder zu öffnen.</param>
    public static bool Geht(Rueckfrageaktion aktion, Rueckfragestatus status, Rueckfrageseite seite, bool entschieden)
    {
        ArgumentNullException.ThrowIfNull(seite);
        return aktion switch
        {
            Rueckfrageaktion.Uebernehmen => seite.Empfaenger && status == Rueckfragestatus.Offen,
            Rueckfrageaktion.Antworten => seite.Empfaenger && IstOffen(status),
            Rueckfrageaktion.Nachfragen => (seite.Empfaenger && status == Rueckfragestatus.Offen) || (seite.Absender && status == Rueckfragestatus.Beantwortet && !entschieden),
            Rueckfrageaktion.Ergaenzen => seite.Absender && status == Rueckfragestatus.Nachgefragt,
            Rueckfrageaktion.Zurueckziehen => seite.Absender && IstOffen(status),
            _ => false,
        };
    }

    /// <summary>Warum es nicht mehr geht, wenn die Rückfrage inzwischen abgeschlossen ist; null, wenn sie offen ist.</summary>
    public static string? Abgeschlossen(Rueckfragestatus status) => status switch
    {
        Rueckfragestatus.Beantwortet => "Die Rückfrage ist inzwischen beantwortet.",
        Rueckfragestatus.Zurueckgezogen => "Die Rückfrage wurde inzwischen zurückgezogen.",
        Rueckfragestatus.Hinfaellig => "Die Rückfrage hat sich inzwischen erledigt.",
        _ => null,
    };

    public static string? Textfehler(string? text, bool pflicht, string fehlt) =>
        string.IsNullOrWhiteSpace(text) ? pflicht ? fehlt : null : text.Trim().Length > TextMaxLaenge ? $"Höchstens {TextMaxLaenge} Zeichen."
            // Die Datenbank nimmt es nicht an; am Bildschirm lässt es sich nicht tippen, in kopiertem Text kommt es vor.
            : text.Contains('\0', StringComparison.Ordinal) ? "Der Text enthält ein unsichtbares Zeichen, das sich nicht sichern lässt. Bitte neu schreiben." : null;

    /// <summary>Prüft eine Antwort gegen die Optionen des Typs; leer = in Ordnung. <paramref name="gefragt"/> ist der Tag aus der Frage.</summary>
    public static IReadOnlyDictionary<string, string> Antwortfehler(Rueckfrageart art, string? option, DateOnly? datum, string? text, DateOnly heute, DateOnly? gefragt = null)
    {
        ArgumentNullException.ThrowIfNull(art);
        var fehler = new Dictionary<string, string>();
        var gewaehlt = art.Optionen.FirstOrDefault(o => o.Kennung == option);
        if (art.Optionen.Count > 0 && gewaehlt is null)
        {
            fehler["option"] = "Bitte eine Entscheidung wählen.";
        }
        else if (art.Optionen.Count == 0 && option is not null)
        {
            fehler["option"] = "Diese Rückfrage hat keine Entscheidungen zur Wahl.";
        }
        if (gewaehlt?.MitDatum == true && Tagfehler(datum, heute) is { } tag)
        {
            fehler["datum"] = tag;
        }
        else if (gewaehlt?.AndererTag == true && datum == gefragt)
        {
            // Das Feld ist mit dem gefragten Tag vorbelegt; ein Klick daneben ließe sich nicht zurücknehmen.
            fehler["datum"] = "Das ist der gefragte Tag. Bitte einen anderen eintragen oder zusagen.";
        }
        if (Textfehler(text, gewaehlt?.BrauchtText ?? true, gewaehlt is null ? "Bitte eine Antwort schreiben." : "Bitte einen Grund angeben.") is { } meldung && (gewaehlt is not null || art.Optionen.Count == 0))
        {
            fehler["text"] = meldung;
        }
        return fehler;
    }

    public static string? Tagfehler(DateOnly? tag, DateOnly heute) =>
        tag is not { } t ? "Bitte einen Tag angeben." : t < heute ? "Der Tag liegt in der Vergangenheit." : t > heute.AddYears(3) ? "Der Tag liegt zu weit in der Zukunft." : null;

    /// <summary>Erste Zeile für die Aufgabenliste, gekürzt an einer Wortgrenze.</summary>
    public static string Kurz(string text, int hoechstens)
    {
        ArgumentNullException.ThrowIfNull(text);
        var zeile = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (zeile.Length <= hoechstens)
        {
            return zeile;
        }
        var ende = zeile.LastIndexOf(' ', hoechstens - 2);
        return string.Concat(zeile.AsSpan(0, ende > hoechstens / 2 ? ende : hoechstens - 2), " …");
    }
}
