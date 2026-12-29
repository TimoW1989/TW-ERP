using System.Globalization;
using TwErp.Fertigung.Contracts;

namespace TwErp.Fertigung.Domain;

/// <summary>Grenzen und Klartexte des Fertigungsauftrags.</summary>
public static class Fertigungsregeln
{
    public const string Nummernkreis = "fertigung.auftrag";
    public const string Nummernformat = "{N:7}";
    public const long NummerVon = 4_000_001;
    public const long NummerBis = 4_999_999;
    public const int NummerMaxLaenge = 20;
    public const int SchluesselMaxLaenge = 40;
    public const int NameMaxLaenge = 200;
    public const int GrundMaxLaenge = 500;
    public const int ReferenzMaxLaenge = 100;
    public const int BemerkungMaxLaenge = 1000;
    public const int GangnummerMaxLaenge = 8;
    public const int MengeMax = 1_000_000;
    public const int GaengeMax = 60;
    public const int MaterialMax = 60;
    public const decimal ZeitMaxMin = 100_000m;
    public const int KartenMax = 50;

    /// <summary>So viele Aufträge gibt die Arbeitsvorbereitung höchstens auf einmal frei.</summary>
    public const int FreigabeMax = 100;

    public static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static bool Offen(Fertigungsstatus s) => s is not (Fertigungsstatus.Abgeschlossen or Fertigungsstatus.Abgebrochen);

    /// <summary>Rückmelden geht ab der Freigabe bis zum Abschluss.</summary>
    public static bool Meldbar(Fertigungsstatus s) => s is Fertigungsstatus.Freigegeben or Fertigungsstatus.InArbeit or Fertigungsstatus.Fertig;

    public static string Text(Fertigungsstatus s) => s == Fertigungsstatus.InArbeit ? "in Arbeit" : s.ToString().ToLowerInvariant();

    public static string Text(Mengentopf t) => t switch
    {
        Mengentopf.Gut => "gut",
        Mengentopf.Ausschuss => "Ausschuss",
        Mengentopf.Nacharbeit => "Nacharbeit",
        _ => "in Klärung",
    };

    /// <summary>Grundart, aus der eine Menge ihren Grund nimmt.</summary>
    public static Grundart? Grundart(Mengentopf t) => t switch
    {
        Mengentopf.Ausschuss => Contracts.Grundart.Ausschuss,
        Mengentopf.Nacharbeit => Contracts.Grundart.Nacharbeit,
        Mengentopf.Klaerung => Contracts.Grundart.Klaerung,
        _ => null,
    };

    /// <summary>
    /// Status aus den Arbeitsgängen; er wird nie für sich gesetzt. Fertig ist der Auftrag mit dem letzten Arbeitsgang, der nicht entfällt.
    /// </summary>
    public static Fertigungsstatus Status(Fertigungsstatus bisher, IEnumerable<Gangstatus> gaenge)
    {
        if (!Meldbar(bisher))
        {
            return bisher;
        }
        var zaehlen = gaenge.Where(g => g != Gangstatus.Entfallen).ToList();
        return zaehlen.Count == 0 || zaehlen.TrueForAll(g => g == Gangstatus.Offen) ? Fertigungsstatus.Freigegeben
            : zaehlen[^1] == Gangstatus.Fertig ? Fertigungsstatus.Fertig : Fertigungsstatus.InArbeit;
    }

    /// <summary>Nächste freie Nummer hinter <paramref name="nach"/>: die Mitte bis zur folgenden, sonst null. Vergebene Nummern ändern sich nie.</summary>
    public static string? Gangnummer(string? nach, string? vor)
    {
        var unten = int.TryParse(nach, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
        if (!int.TryParse(vor, NumberStyles.None, CultureInfo.InvariantCulture, out var oben))
        {
            return ((unten / 10 * 10) + 10).ToString("0000", CultureInfo.InvariantCulture);
        }
        return oben - unten < 2 ? null : (unten + ((oben - unten) / 2)).ToString("0000", CultureInfo.InvariantCulture);
    }
}
