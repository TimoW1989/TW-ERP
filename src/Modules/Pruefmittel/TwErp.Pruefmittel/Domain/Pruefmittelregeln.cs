using System.Globalization;
using TwErp.Pruefmittel.Contracts;

namespace TwErp.Pruefmittel.Domain;

/// <summary>Was über die Einsetzbarkeit entscheidet.</summary>
/// <param name="Sperrtext">Klartext der Sperre.</param>
/// <param name="UebersteuertBis">Bis zu diesem Tag darf es trotz abgelaufener Frist benutzt werden.</param>
public sealed record Pruefmittelstand(Pruefmittelklasse Klasse, Pruefmittelstatus Status, string? Sperrtext, DateOnly? FaelligAm, DateOnly? UebersteuertBis);

/// <summary>Fristen, Einsetzbarkeit und Grenzen der Felder (Konzept Prüfmittel, Abschnitte 4 bis 6).</summary>
public static class Pruefmittelregeln
{
    public const string Nummernkreis = "pruefmittel.pruefmittel";
    public const string Nummernformat = "PM-{N:5}";
    public const string Vorgangskreis = "pruefmittel.kalibriervorgang";
    public const string Vorgangsformat = "KV-{JJJJ}-{N:5}";

    public const int NummerMaxLaenge = 20;
    public const int TypMaxLaenge = 40;
    public const int BezeichnungMaxLaenge = 120;
    public const int TextMaxLaenge = 80;
    public const int GrundMaxLaenge = 300;
    public const int BemerkungMaxLaenge = 500;
    public const int IntervallMax = 120;
    public const int VorlaufMax = 180;
    public const decimal WertMax = 99_999_999.99m;
    public const decimal MassMax = 1_000_000m;

    /// <summary>Länger lässt sich eine abgelaufene Frist nicht übersteuern (Frage 4 des Konzepts).</summary>
    public const int UebersteuernMaxTage = 14;

    public const int VorlaufTage = 30;

    /// <summary>Maßeinheiten der Messbereiche; weiter als die Mengeneinheiten, weil hier nie umgerechnet wird.</summary>
    public static IReadOnlyList<string> Einheiten { get; } = ["mm", "µm", "°", "°C", "g", "kg", "N", "Nm", "bar", "HRC", "HBW", "HV", "Shore D", "GE", "% r. F."];

    /// <summary>Kalibrierdatum plus Intervall, auf das Monatsende gelegt: Der Aufdruck „MM/JJ“ stimmt so genau.</summary>
    public static DateOnly Faelligkeit(DateOnly kalibriert, int intervallMonate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(intervallMonate, 1);
        var ziel = new DateOnly(kalibriert.Year, kalibriert.Month, 1).AddMonths(intervallMonate);
        return ziel.AddMonths(1).AddDays(-1);
    }

    public static Kalibrierfrist Frist(DateOnly? faelligAm, DateOnly stichtag, int vorlaufTage) => faelligAm switch
    {
        null => Kalibrierfrist.Keine,
        { } f when f < stichtag => Kalibrierfrist.Ueberfaellig,
        { } f when f.DayNumber - stichtag.DayNumber <= vorlaufTage => Kalibrierfrist.BaldFaellig,
        _ => Kalibrierfrist.InOrdnung,
    };

    /// <summary>Klartext, warum das Prüfmittel am Stichtag nicht benutzt werden darf; null = einsetzbar.</summary>
    public static string? Hindernis(Pruefmittelstand s, DateOnly stichtag)
    {
        ArgumentNullException.ThrowIfNull(s);
        return s.Status switch
        {
            Pruefmittelstatus.Ungeprueft => "Noch nicht geprüft: Die Erstprüfung fehlt.",
            Pruefmittelstatus.Gesperrt => $"Gesperrt: {s.Sperrtext ?? "ohne Angabe"}",
            Pruefmittelstatus.AusserHaus => s.Sperrtext is { } sperre ? $"Außer Haus und gesperrt: {sperre}" : "Außer Haus.",
            Pruefmittelstatus.Verloren => "Als verloren gemeldet.",
            Pruefmittelstatus.Ausgemustert => "Ausgemustert.",
            _ when s.Klasse != Pruefmittelklasse.Hilfsmittel && s.FaelligAm is { } f && f < stichtag && !(s.UebersteuertBis >= stichtag) =>
                string.Create(CultureInfo.InvariantCulture, $"Die Kalibrierung ist seit dem {f.AddDays(1):dd.MM.yyyy} überfällig."),
            _ => null,
        };
    }

    /// <summary>
    /// Klartext, warum sich damit am Stichtag nicht kalibrieren lässt; null = brauchbar. Strenger als <see cref="Hindernis"/>: Eine übersteuerte Frist gilt hier nicht, denn von einem Normal hängen alle Prüfmittel ab, die damit kalibriert werden.
    /// </summary>
    public static string? NormalHindernis(Pruefmittelstand s, DateOnly stichtag)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (s.Klasse != Pruefmittelklasse.Normal)
        {
            return "Das ist kein Normal. Kalibriert wird nur mit Prüfmitteln der Klasse „Normal“.";
        }
        // Dahinter steht noch, was zu tun ist; der Grund einer Sperre endet selten mit einem Punkt.
        return Hindernis(s with { UebersteuertBis = null }, stichtag) is { } h ? h[^1] is '.' or '!' or '?' ? h : h + "." : null;
    }

    /// <summary>
    /// Letzter Tag, bis zu dem sich die abgelaufene Frist übersteuern lässt. Die Tage zählen ab der ersten Übersteuerung derselben Frist: Verlängern verschafft keine weiteren.
    /// </summary>
    /// <param name="seit">Beginn der ersten Übersteuerung dieser Frist; null = noch keine.</param>
    public static DateOnly UebersteuernBisHoechstens(DateOnly heute, DateOnly? seit, int tage) => (seit ?? heute).AddDays(Math.Clamp(tage, 0, UebersteuernMaxTage));

    /// <summary>Die Abweichung liegt über der Fehlergrenze am Ende des Messbereichs. Die Grenze selbst zählt als eingehalten.</summary>
    public static bool UeberGrenze(decimal abweichung, Fehlergrenze grenze, decimal? messbereichBis)
    {
        ArgumentNullException.ThrowIfNull(grenze);
        return Math.Abs(abweichung) > grenze.Bei(messbereichBis ?? 0m);
    }

    /// <summary>Getrimmt; leer wird null.</summary>
    public static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static string Text(Pruefmittelstatus s) => s switch
    {
        Pruefmittelstatus.Ungeprueft => "ungeprüft",
        Pruefmittelstatus.Frei => "frei",
        Pruefmittelstatus.Gesperrt => "gesperrt",
        Pruefmittelstatus.AusserHaus => "außer Haus",
        Pruefmittelstatus.Verloren => "verloren",
        _ => "ausgemustert",
    };

    public static string Text(Sperrgrund g) => g switch
    {
        Sperrgrund.Heruntergefallen => "Heruntergefallen",
        Sperrgrund.Beschaedigt => "Beschädigt",
        Sperrgrund.Unplausibel => "Anzeige unplausibel",
        Sperrgrund.Verloren => "Verloren",
        _ => "Sonstiges",
    };
}
