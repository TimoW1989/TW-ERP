using System.Globalization;

namespace TwErp.Kernel.Nummern;

/// <summary>
/// Stand eines Nummernkreises im Mandanten. Ohne Bereich (<paramref name="Bis"/> null) gibt es weder freie Nummern noch
/// Füllgrad und Warnung.
/// </summary>
/// <param name="Jahr">Jahr bei Kreisen, die je Jahr zählen, sonst null.</param>
/// <param name="LetzterWert">Letzte vergebene Laufnummer; null, solange der Kreis unbenutzt ist.</param>
/// <param name="Uebersteuert">Der Mandant hat den Bereich gegenüber der Vorgabe des Moduls geändert.</param>
/// <param name="Version">Zähler der Pflege (SNRO) für die Konflikterkennung; das Ziehen von Nummern ändert ihn nicht.</param>
public sealed record Nummernkreisstand(string Kreis, string Bezeichnung, string Format, int? Jahr, long? Von, long? Bis,
    long? LetzterWert, long? Frei, decimal? FuellgradProzent, int WarnschwelleProzent, bool Warnung, bool Erschoepft, bool Uebersteuert, int Version);

/// <summary>Der Bereich eines Nummernkreises ist verbraucht; der Host antwortet mit 409 und dieser Meldung.</summary>
public sealed class NummernkreisErschoepftException : InvalidOperationException
{
    public NummernkreisErschoepftException(string kreis, string bezeichnung, string letzteNummer)
        : base($"Nummernkreis {bezeichnung} ist voll ({letzteNummer}). Den Bereich in SNRO erweitern (Administrator).") => Kreis = kreis;

    public NummernkreisErschoepftException()
    {
    }

    public NummernkreisErschoepftException(string message)
        : base(message)
    {
    }

    public NummernkreisErschoepftException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Kennung des Kreises.</summary>
    public string Kreis { get; } = "";
}

/// <summary>Änderung eines Bereichs (SNRO). <paramref name="Von"/>/<paramref name="Bis"/> null = kein Bereich.</summary>
public sealed record Bereichsaenderung(long? Von, long? Bis, int WarnschwelleProzent);

/// <summary>Bereichsregeln der Nummernkreise (rein, ohne Datenbank).</summary>
public static class Nummernbereiche
{
    public const int WarnschwelleVorgabe = 90;
    public const int WarnschwelleMin = 50;
    public const int WarnschwelleMax = 99;

    /// <summary>Größte zulässige Nummer (12 Stellen, wie <see cref="Nummernformat.MaxStellen"/>).</summary>
    public const long GroessteNummer = 999_999_999_999;

    /// <summary>
    /// Nächste Laufnummer nach <paramref name="letzter"/> oder null, wenn der Bereich verbraucht ist. Dieselbe Rechnung wie die
    /// Anweisung des Kern-Dienstes: nie unter <paramref name="von"/>, nie über <paramref name="bis"/>.
    /// </summary>
    public static long? Naechste(long letzter, long? von, long? bis)
    {
        var n = Math.Max(letzter, (von ?? 1) - 1) + 1;
        return bis is { } b && n > b ? null : n;
    }

    /// <summary>Stand aus Definition, übersteuertem Bereich und letztem Wert.</summary>
    public static Nummernkreisstand Stand(NummernkreisDefinition definition, int? jahr, long? von, long? bis, long letzter, int warnschwelle, int version)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var v = von ?? definition.Von;
        var b = bis ?? definition.Bis;
        var anfang = (v ?? 1) - 1;
        long? benutzt = letzter > anfang ? letzter : null;
        long? frei = b is { } ende ? Math.Max(0, ende - Math.Max(letzter, anfang)) : null;
        decimal? fuellgrad = b is { } e && e > anfang ? Math.Min(100m, (Math.Max(letzter, anfang) - anfang) * 100m / (e - anfang)) : null;
        return new(definition.Kennung, definition.Bezeichnung, definition.Format, jahr, v, b, benutzt, frei, fuellgrad, warnschwelle,
            fuellgrad >= warnschwelle || frei == 0, frei == 0, von is not null || bis is not null, version);
    }

    /// <summary>Überschneiden sich zwei Bereiche? Ohne Ende reicht ein Bereich beliebig weit.</summary>
    public static bool Ueberschneiden(long? von1, long? bis1, long? von2, long? bis2) =>
        (von1 ?? 1) <= (bis2 ?? long.MaxValue) && (von2 ?? 1) <= (bis1 ?? long.MaxValue);

    /// <summary>
    /// Feldfehler einer Pflege in SNRO: Bis nie unter den letzten Wert, Von nur solange der Kreis unbenutzt ist, keine
    /// Überschneidung mit <paramref name="andere"/> Kreisen desselben Nummernraums, Schwelle 50–99 %.
    /// </summary>
    public static Dictionary<string, string> Pruefe(Nummernkreisstand stand, Bereichsaenderung neu, IEnumerable<Nummernkreisstand> andere)
    {
        ArgumentNullException.ThrowIfNull(stand);
        ArgumentNullException.ThrowIfNull(neu);
        ArgumentNullException.ThrowIfNull(andere);
        var fehler = new Dictionary<string, string>();
        if (neu.WarnschwelleProzent is < WarnschwelleMin or > WarnschwelleMax)
        {
            fehler["warnschwelleProzent"] = $"Die Warnschwelle liegt zwischen {WarnschwelleMin} und {WarnschwelleMax} %.";
        }
        if (neu.Von is < 1 or > GroessteNummer)
        {
            fehler["von"] = "Von ist eine Zahl ab 1 mit höchstens 12 Stellen.";
        }
        if (neu.Bis is < 1 or > GroessteNummer)
        {
            fehler["bis"] = "Bis ist eine Zahl ab 1 mit höchstens 12 Stellen.";
        }
        if (neu.Von is not null && neu.Bis is null)
        {
            fehler["bis"] = "Zu Von gehört ein Bis.";
        }
        else if (neu.Bis is null && stand.Bis is not null)
        {
            fehler["bis"] = "Bis fehlt.";
        }
        if (fehler.Count > 0)
        {
            return fehler;
        }
        if (neu.Von > neu.Bis)
        {
            fehler["bis"] = $"Bis ({neu.Bis}) liegt unter Von ({neu.Von}).";
            return fehler;
        }
        if (stand.LetzterWert is { } letzter)
        {
            if ((neu.Von ?? 1) != (stand.Von ?? 1))
            {
                fehler["von"] = $"Der Kreis ist in Benutzung (letzte Nummer {letzter}); Von lässt sich nicht mehr ändern.";
            }
            if (neu.Bis < letzter)
            {
                fehler["bis"] = $"Bis darf nicht unter der letzten vergebenen Nummer {letzter} liegen.";
            }
        }
        if (fehler.Count == 0 && neu.Bis is not null
            && andere.FirstOrDefault(a => a.Bis is not null && Ueberschneiden(neu.Von, neu.Bis, a.Von, a.Bis)) is { } fremd)
        {
            var feld = (neu.Von ?? 1) >= (fremd.Von ?? 1) && (neu.Von ?? 1) != (stand.Von ?? 1) ? "von" : "bis";
            fehler[feld] = $"Der Bereich überschneidet sich mit {fremd.Bezeichnung} ({Text(fremd.Von ?? 1)} – {Text(fremd.Bis!.Value)}).";
        }
        return fehler;
    }

    private static string Text(long n) => n.ToString(CultureInfo.InvariantCulture);
}
