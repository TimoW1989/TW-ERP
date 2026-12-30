using System.Globalization;
using System.Text.RegularExpressions;
using TwErp.Fertigung.Contracts;

namespace TwErp.Fertigung.Domain;

/// <summary>Wie eine Materialposition gerechnet wird.</summary>
/// <param name="Soll">Bedarf in der Einheit der Position; bei Zuschnitten ihre Zahl.</param>
/// <param name="SollKg">null = das Gewicht ist nicht bekannt.</param>
/// <param name="Zuschnitte">Die Menge zählt ganze Zuschnitte.</param>
public sealed record Materialsoll(decimal Soll, decimal? SollKg, string Einheit, bool Zuschnitte)
{
    /// <summary>Gewicht je Einheit der Position, mit Verschnitt.</summary>
    public decimal? KgJe => SollKg is { } kg && Soll > 0m ? kg / Soll : string.Equals(Einheit, "KG", StringComparison.OrdinalIgnoreCase) && !Zuschnitte ? 1m : null;
}

/// <summary>Charge, wie sie für die Zuordnung zählt.</summary>
/// <param name="FreiKg">Was von ihr noch keinem Auftrag zugeordnet ist.</param>
public sealed record Chargenmenge(decimal Menge, string Einheit, decimal MasseKg, decimal FreiKg);

/// <summary>Was zu buchen ist.</summary>
/// <param name="Ueber">Mehr, als von der Charge noch frei war.</param>
public sealed record Einsatzmenge(decimal Menge, string Einheit, decimal MasseKg, bool Ueber);

/// <summary>Verbrauch gegen Bedarf.</summary>
public sealed record Materialabweichung(decimal Kg, decimal Prozent);

/// <summary>
/// Zuordnung von Chargen zum Fertigungsauftrag: Menge, Abmessung, Zeugnis und Verrechnung eines Rests. Reine Rechnung; es gibt keinen Bestand, nur „Masse der Charge minus zugeordnet“.
/// </summary>
public static partial class Materialregel
{
    /// <summary>Unter einem Gramm gilt als nichts: So viel macht das Runden.</summary>
    public const decimal RundungKg = 0.001m;

    public const int Stellen = 6;

    /// <summary>Vorschlag beim Scannen: der offene Bedarf, höchstens was von der Charge frei ist, bei Zuschnitten nur ganze. null = nichts zu tun oder die Charge reicht für nichts.</summary>
    /// <param name="zugeordnet">Schon zugeordnete Menge der Position in ihrer Einheit.</param>
    /// <param name="zugeordnetKg">Dieselbe in kg.</param>
    public static Einsatzmenge? Vorschlag(Materialsoll soll, decimal zugeordnet, decimal zugeordnetKg, Chargenmenge charge)
    {
        ArgumentNullException.ThrowIfNull(soll);
        ArgumentNullException.ThrowIfNull(charge);
        if (charge.FreiKg <= RundungKg)
        {
            return null;
        }
        if (soll.KgJe is { } je && je > 0m)
        {
            var offenKg = (soll.Soll * je) - zugeordnetKg;
            if (offenKg <= RundungKg)
            {
                return null;
            }
            var menge = Math.Min(offenKg, charge.FreiKg) / je;
            // Der Zuschlag von einem Tausendstel Zuschnitt fängt Rundungen ab, z. B. 26,99999 statt 27.
            menge = soll.Zuschnitte ? Math.Floor(menge + 0.001m) : Gerundet(menge);
            return menge <= 0m ? null : new(menge, soll.Einheit, Gerundet(menge * je), false);
        }
        var offen = soll.Soll - zugeordnet;
        if (offen <= 0m && soll.Soll > 0m)
        {
            return null;
        }
        // Ohne Gewicht hilft nur dieselbe Einheit; sonst gehört die ganze Charge zum Auftrag.
        return Umgerechnet(offen, soll.Einheit, charge) is { } kg && kg > 0m && kg <= charge.FreiKg + RundungKg
            ? new(offen, soll.Einheit, kg, false)
            : new(Gerundet(charge.Menge * charge.FreiKg / charge.MasseKg), charge.Einheit, charge.FreiKg, false);
    }

    /// <summary>Von Hand genannte Menge. null = sie lässt sich nicht in kg rechnen.</summary>
    public static Einsatzmenge? VonHand(Materialsoll soll, decimal menge, Chargenmenge charge)
    {
        ArgumentNullException.ThrowIfNull(soll);
        ArgumentNullException.ThrowIfNull(charge);
        var kg = soll.KgJe is { } je ? menge * je : Umgerechnet(menge, soll.Einheit, charge);
        return kg is { } g ? new(menge, soll.Einheit, Gerundet(g), g > charge.FreiKg + RundungKg) : null;
    }

    private static decimal? Umgerechnet(decimal menge, string einheit, Chargenmenge charge) =>
        string.Equals(einheit, charge.Einheit, StringComparison.OrdinalIgnoreCase) && charge.Menge > 0m ? Gerundet(menge * charge.MasseKg / charge.Menge) : null;

    /// <summary>
    /// Was ein zurückgelegter Rest vom Einsatz abzieht. Ist nur der Bedarf zugeordnet, war der Rest nie eingesetzt und nichts ist abzuziehen; erst was sonst über die Charge hinausginge, kommt vom Einsatz weg.
    /// </summary>
    /// <param name="freiKg">Von der Charge noch frei, vor dem Rest.</param>
    /// <param name="einsatzKg">Dem Auftrag aus dieser Charge zugeordnet, nach früheren Abzügen.</param>
    /// <returns>null = so viel war nicht da.</returns>
    public static decimal? Restabzug(decimal restKg, decimal freiKg, decimal einsatzKg)
    {
        var abzug = Math.Max(0m, restKg - Math.Max(0m, freiKg));
        return abzug > einsatzKg + RundungKg ? null : Gerundet(Math.Min(abzug, einsatzKg));
    }

    /// <summary>
    /// Für wie viele Stück das Zugeordnete reicht, höchstens <paramref name="stueck"/>. Vor den Resten muss der Einsatz den ganzen Bedarf decken; danach darf er bis zu einem Sechstel darunter liegen, denn wer sparsam sägt, legt mehr zurück als gerechnet.
    /// </summary>
    /// <param name="soll">Bedarf für eine Stückzahl.</param>
    /// <param name="menge">Eingesetzte Menge in der Einheit der Position; null = in einer anderen, dann zählt nur das Gewicht.</param>
    /// <param name="kg">Eingesetztes Gewicht vor den Resten.</param>
    /// <param name="restKg">Was davon als Rest zurückliegt.</param>
    public static int Gedeckt(Func<int, Materialsoll> soll, int stueck, decimal? menge, decimal kg, decimal restKg)
    {
        ArgumentNullException.ThrowIfNull(soll);
        var (genug, zuviel) = (0, stueck + 1);
        while (zuviel - genug > 1)
        {
            var mitte = genug + ((zuviel - genug) / 2);
            (genug, zuviel) = Reicht(soll(mitte)) ? (mitte, zuviel) : (genug, mitte);
        }
        return genug;

        bool Reicht(Materialsoll s) => s.Soll <= 0m
            || (s.KgJe is { } je && je > 0m ? s.Soll * je is var noetig && kg + RundungKg >= noetig && ((kg - restKg) * RestToleranz) + RundungKg >= noetig : menge is not { } da || da + RundungKg >= s.Soll);
    }

    private const decimal RestToleranz = 1.2m;

    /// <summary>Ist gegen Soll; null ohne Soll.</summary>
    public static Materialabweichung? Abweichung(decimal? sollKg, decimal istKg) =>
        sollKg is { } soll && soll > 0m ? new(Gerundet(istKg - soll), Math.Round((istKg - soll) * 100m / soll, 2, MidpointRounding.AwayFromZero)) : null;

    /// <summary>
    /// Warum ein Zuschnitt oder Reststück zu klein ist; null = es passt oder ein Maß fehlt. Drehen ist erlaubt, eine geringere Dicke nicht.
    /// </summary>
    /// <param name="noetig">Maß des Zuschnitts in Klartext, z. B. „500 × 300 × 20 mm“ oder „Ø 40 × 32“; das letzte Maß einer Stange ist ihre Länge.</param>
    public static string? ZuKlein(string? noetig, bool platte, decimal? laenge, decimal? breite, decimal? dicke)
    {
        var masse = Masse(noetig);
        if (!platte)
        {
            return laenge is { } da && masse.Count > 1 && da < masse[^1] ? $"{Zahl(da)} mm lang, gebraucht werden {Zahl(masse[^1])} mm." : null;
        }
        if (masse.Count is < 2 or > 3)
        {
            return null;
        }
        // Das kleinste von drei Maßen ist die Dicke, gleich in welcher Reihenfolge sie stehen.
        decimal? d = masse.Count == 3 ? masse.Min() : null;
        var flaeche = masse.ToList();
        if (d is { } weg)
        {
            flaeche.RemoveAt(flaeche.LastIndexOf(weg));
        }
        if (dicke is { } ist && d is { } soll && ist < soll)
        {
            return $"{Zahl(ist)} mm dick, gebraucht werden {Zahl(soll)} mm.";
        }
        if (laenge is { } l && breite is { } b && (Math.Max(l, b) < flaeche.Max() || Math.Min(l, b) < flaeche.Min()))
        {
            return $"{Zahl(l)} × {Zahl(b)} mm groß, gebraucht werden {Zahl(flaeche[0])} × {Zahl(flaeche[1])} mm.";
        }
        return null;
    }

    private static List<decimal> Masse(string? text) =>
        [.. Zahlen().Matches(text ?? "").Select(m => decimal.Parse(m.Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)).Where(z => z > 0m)];

    /// <summary>
    /// Verlangt der Auftrag ein Zeugnis, das am Material hängen muss? 3.1 und 3.2 weisen die Schmelze oder Charge nach; 2.1 und 2.2 stellt der Betrieb selbst aus.
    /// </summary>
    /// <returns>„3.1“, „3.2“ oder null.</returns>
    public static string? VerlangtesZeugnis(IEnumerable<Kundenforderung> forderungen, string? klartext)
    {
        ArgumentNullException.ThrowIfNull(forderungen);
        string[] werte = [.. forderungen.Where(f => f.Art == "Zeugnis").Select(f => f.Wert), klartext ?? ""];
        return werte.Any(w => w.StartsWith("A32", StringComparison.Ordinal) || Hat(w, "3.2")) ? "3.2"
            : werte.Any(w => w.StartsWith("A31", StringComparison.Ordinal) || Hat(w, "3.1")) ? "3.1" : null;

        static bool Hat(string text, string art) => Zeugnisart().Matches(text).Any(m => m.Value == art);
    }

    /// <summary>Genügt eines der Zeugnisse? 3.2 ersetzt 3.1.</summary>
    public static bool ZeugnisGenuegt(string verlangt, IEnumerable<string> vorhanden) => vorhanden.Any(a => a == "A32" || (verlangt == "3.1" && a == "A31"));

    /// <summary>Gleicher Werkstoff, auch wenn einer Kurzname und Nummer nennt („C45 (1.0503)“ und „1.0503“).</summary>
    public static bool GleicherWerkstoff(string? position, string? charge)
    {
        if (position is null || charge is null)
        {
            return false;
        }
        static HashSet<string> Teile(string text) => [.. text.ToUpperInvariant().Split([' ', '(', ')', ',', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        return string.Equals(position.Trim(), charge.Trim(), StringComparison.OrdinalIgnoreCase) || (!charge.Trim().Contains(' ') && Teile(position).Contains(charge.Trim().ToUpperInvariant()));
    }

    public static decimal Gerundet(decimal wert) => Math.Round(wert, Stellen, MidpointRounding.AwayFromZero);

    private static string Zahl(decimal wert) => wert.ToString("#,0.###", CultureInfo.GetCultureInfo("de-DE"));

    [GeneratedRegex(@"\d+(?:[.,]\d+)?")]
    private static partial Regex Zahlen();

    [GeneratedRegex(@"(?<![\d.])\d\.\d(?![\d.])")]
    private static partial Regex Zeugnisart();
}
