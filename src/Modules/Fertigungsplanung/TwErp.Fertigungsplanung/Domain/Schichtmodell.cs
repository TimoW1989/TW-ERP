using System.Globalization;

namespace TwErp.Fertigungsplanung.Domain;

/// <summary>
/// Eine Schicht an einem Wochentag. Liegt das Ende nicht nach dem Beginn (z. B. 22:00–06:00), läuft
/// die Schicht über Mitternacht; ihre Stunden zählen zum Tag, an dem sie beginnt. Beginn = Ende
/// bedeutet 24 Stunden.
/// </summary>
public sealed record Schicht(DayOfWeek Wochentag, TimeOnly Beginn, TimeOnly Ende, int PauseMinuten)
{
    public const int MinutenJeTag = 24 * 60;

    /// <summary>Dauer von Beginn bis Ende in Minuten (1 bis 1440), über Mitternacht gerechnet.</summary>
    public int BruttoMinuten
    {
        get
        {
            var dauer = (Minuten(Ende) - Minuten(Beginn) + MinutenJeTag) % MinutenJeTag;
            return dauer == 0 ? MinutenJeTag : dauer;
        }
    }

    /// <summary>Arbeitszeit ohne Pausen in Minuten.</summary>
    public int NettoMinuten => BruttoMinuten - PauseMinuten;

    /// <summary>Beginn in Minuten seit Mitternacht.</summary>
    public int BeginnMinute => Minuten(Beginn);

    private static int Minuten(TimeOnly t) => (t.Hour * 60) + t.Minute;

    /// <summary>„06:00–14:00“.</summary>
    public string Zeitraum => $"{Beginn.ToString("HH:mm", CultureInfo.InvariantCulture)}–{Ende.ToString("HH:mm", CultureInfo.InvariantCulture)}";
}

/// <summary>Schichtmodell: welche Schichten an welchen Wochentagen gearbeitet werden.</summary>
public sealed record Schichtmodell(string Name, IReadOnlyList<Schicht> Schichten)
{
    public const int NameMaxLaenge = 100;

    /// <summary>Arbeitsstunden ohne Pausen an einem Wochentag (ein Platz, Nutzungsgrad 100 %), ungerundet.</summary>
    public decimal NettoStunden(DayOfWeek tag) =>
        Schichten.Where(s => s.Wochentag == tag).Sum(s => s.NettoMinuten) / 60m;

    /// <summary>Arbeitsstunden einer Woche ohne Pausen (ein Platz, 100 %), auf 2 Nachkommastellen gerundet.</summary>
    public decimal StundenJeWoche =>
        Math.Round(Enum.GetValues<DayOfWeek>().Sum(NettoStunden), 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Prüft das Modell. Regeln: Name gesetzt; je Schicht Pause ≥ 0 und kürzer als die Schicht;
    /// Schichten desselben Tages überschneiden sich nicht und dauern zusammen höchstens 24 Stunden.
    /// </summary>
    /// <returns>Die erste Regelverletzung als deutscher Satz oder null.</returns>
    public string? Pruefe()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            return "Der Name des Schichtmodells fehlt.";
        }
        if (Name.Length > NameMaxLaenge)
        {
            return $"Der Name des Schichtmodells ist länger als {NameMaxLaenge} Zeichen.";
        }

        foreach (var s in Schichten)
        {
            if (s.PauseMinuten < 0)
            {
                return $"Die Pause der Schicht {Wochentage.Kurz(s.Wochentag)} {s.Zeitraum} darf nicht negativ sein.";
            }
            if (s.PauseMinuten >= s.BruttoMinuten)
            {
                return $"Die Pause der Schicht {Wochentage.Kurz(s.Wochentag)} {s.Zeitraum} ({s.PauseMinuten} min) muss kürzer sein als die Schicht.";
            }
        }

        foreach (var tag in Schichten.GroupBy(s => s.Wochentag))
        {
            var sortiert = tag.OrderBy(s => s.BeginnMinute).ToList();
            if (sortiert.Sum(s => s.BruttoMinuten) > Schicht.MinutenJeTag)
            {
                return $"Die Schichten am {Wochentage.Lang(tag.Key)} dauern zusammen mehr als 24 Stunden.";
            }
            for (var i = 1; i < sortiert.Count; i++)
            {
                if (sortiert[i - 1].BeginnMinute + sortiert[i - 1].BruttoMinuten > sortiert[i].BeginnMinute)
                {
                    return $"Die Schichten {sortiert[i - 1].Zeitraum} und {sortiert[i].Zeitraum} am {Wochentage.Lang(tag.Key)} überschneiden sich.";
                }
            }
        }

        return null;
    }
}

/// <summary>Wochentage nach ISO 8601 (1 = Montag … 7 = Sonntag) und ihre deutschen Namen.</summary>
public static class Wochentage
{
    private static readonly string[] KurzNamen = ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"];
    private static readonly string[] LangNamen = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"];

    public static int Iso(DayOfWeek tag) => tag == DayOfWeek.Sunday ? 7 : (int)tag;

    public static DayOfWeek AusIso(int iso) =>
        iso is >= 1 and <= 7 ? (DayOfWeek)(iso % 7) : throw new ArgumentOutOfRangeException(nameof(iso), iso, "Wochentag muss zwischen 1 (Montag) und 7 (Sonntag) liegen.");

    public static string Kurz(DayOfWeek tag) => KurzNamen[(int)tag];

    public static string Lang(DayOfWeek tag) => LangNamen[(int)tag];
}
