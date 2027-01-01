using System.Globalization;
using TwErp.Pruefmittel.Contracts;

namespace TwErp.Pruefmittel.Domain;

/// <summary>Wo ein Prüfmittel einer Sendung gerade ist.</summary>
public enum Positionsstand
{
    /// <summary>In der Sendung, aber noch im Haus.</summary>
    Vorgesehen,

    /// <summary>Mit der Sendung aus dem Haus; daraus folgt der Status „außer Haus“.</summary>
    Unterwegs,
    Zurueck,

    /// <summary>Verloren oder beim Labor verschrottet; darauf wartet niemand mehr.</summary>
    NichtZurueck,
    Storniert,
}

/// <summary>Stand der ganzen Sendung, immer aus den Positionen abgeleitet: Zwei Geräte können gleichzeitig Rückläufer scannen.</summary>
public enum Sendungsstatus
{
    Entwurf,
    Unterwegs,

    /// <summary>Nichts ist mehr unterwegs.</summary>
    Erledigt,
    Storniert,
}

/// <summary>Regeln für Ausgabe und Versand (Konzept Prüfmittel, Abschnitte 5.3 und 5.4).</summary>
public static class Versandregeln
{
    public const string Sendungskreis = "pruefmittel.sendung";
    public const string Sendungsformat = "PS-{JJJJ}-{N:5}";

    /// <summary>Vorschlag für den Rücktermin: Kalendertage ab heute.</summary>
    public const int RuecklaufTage = 21;
    public const int RuecklaufMaxTage = 365;
    public const int PositionenMax = 100;
    public const int AnschriftMaxLaenge = 400;
    public const int AnschriftMaxZeilen = 6;
    public const int AngabenMaxLaenge = 2000;

    public static Sendungsstatus Status(bool versendet, bool storniert, IEnumerable<Positionsstand> positionen)
    {
        ArgumentNullException.ThrowIfNull(positionen);
        return storniert ? Sendungsstatus.Storniert
            : !versendet ? Sendungsstatus.Entwurf
            : positionen.Contains(Positionsstand.Unterwegs) ? Sendungsstatus.Unterwegs
            : Sendungsstatus.Erledigt;
    }

    /// <summary>
    /// Klartext, warum es heute nicht ausgegeben wird; null = darf. Zusätzlich zu <see cref="Pruefmittelregeln.Hindernis"/> bleibt ein Normal im Messraum: Damit wird nur kalibriert.
    /// </summary>
    public static string? Ausgabehindernis(Pruefmittelstand s, DateOnly heute)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Pruefmittelregeln.Hindernis(s, heute) ?? (s.Klasse == Pruefmittelklasse.Normal ? "Das ist ein Normal. Damit wird nur kalibriert, nicht gemessen." : null);
    }

    /// <summary>Klartext, warum es nicht in eine Sendung ans Labor kann. Gesperrt, überfällig und ungeprüft sind gerade die Gründe, es hinzuschicken.</summary>
    public static string? Versandhindernis(Pruefmittelstand s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return s.Status switch
        {
            Pruefmittelstatus.AusserHaus => "Es ist schon außer Haus.",
            Pruefmittelstatus.Verloren => "Es ist als verloren gemeldet.",
            Pruefmittelstatus.Ausgemustert => "Es ist ausgemustert.",
            _ when s.Klasse == Pruefmittelklasse.Hilfsmittel => "Ein Hilfsmittel wird nicht kalibriert.",
            _ => null,
        };
    }

    /// <summary>Sperrt nach dem Rücklauf, bis eine Kalibrierung ab dem Versandtag bestanden ist.</summary>
    public static string Ruecklaufsperre(string sendung) => $"Zurück aus {sendung}, Kalibrierung noch nicht bewertet";

    /// <summary>Teilt den Rechnungsbetrag gleichmäßig auf; was sich nicht teilen lässt, geht centweise an die ersten Positionen. Die Summe stimmt immer.</summary>
    public static IReadOnlyList<decimal> Verteilen(decimal gesamt, int anzahl)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(gesamt);
        ArgumentOutOfRangeException.ThrowIfLessThan(anzahl, 1);
        var cent = (long)decimal.Round(gesamt * 100m, 0, MidpointRounding.AwayFromZero);
        var (je, rest) = Math.DivRem(cent, anzahl);
        return [.. Enumerable.Range(0, anzahl).Select(i => (je + (i < rest ? 1 : 0)) / 100m)];
    }

    /// <summary>Was das Labor tun soll, für den Begleitschein.</summary>
    public static string Leistung(Kalibrierweg weg, bool justieren) =>
        (weg == Kalibrierweg.ExternAkkreditiert ? "Akkreditierte Kalibrierung mit Zeugnis" : "Kalibrierung mit Werkszeugnis")
        + (justieren ? ". Bei Bedarf justieren; dann bitte die Werte davor und danach angeben." : ". Bitte nicht justieren.");

    public static string Tag(DateOnly tag) => tag.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
