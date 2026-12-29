using TwErp.Kernel.Suche;
using TwErp.Preise.Contracts;

namespace TwErp.Preise.Domain;

/// <summary>Platte des Artikelstamms, aus der ein Zuschnitt entstehen kann.</summary>
/// <param name="LaengeMm">Format der Platte; null = nicht festgelegt.</param>
public sealed record Platte(string Nummer, decimal DickeMm, string? Farbe, bool Pressblank, bool Neuware, decimal? LaengeMm, decimal? BreiteMm, string? Sorte = null);

/// <summary>Zuschnitt nach Maß (Konzept Platten, Abschnitte 2, 3 und 7): Eingaben prüfen, die Ausgangsplatte wählen, ganze Zuschnitte zählen.</summary>
public static class Zuschnittregeln
{
    public const decimal MassMax = 100_000m;
    public const int TeileMax = 100_000;
    public const int StueckMax = 1_000_000;

    /// <summary>Über diesem Abtrag lohnt meist Pressen statt Hobeln; derselbe Wert wie in der Kalkulation, pflegbar erst mit der Technologie Hobeln.</summary>
    public const decimal HinweisAbtragMm = 10m;

    public const string Pressblank = "Pressblank";
    public const string Gehobelt = "Gehobelt";

    public const string Neuware = "Neuware";
    public const string Rezyklat = "Rezyklat";

    private static readonly Dictionary<string, string> Kanten = new() { ["Saegerau"] = "sägerau", ["Gefast"] = "gefast", ["Gehobelt"] = "gehobelt" };

    /// <summary>Kleinste Zahl von Teilen, für die es so viele Zuschnitte braucht: 14 Zuschnitte zu 4 Teilen sind ab 53 Teilen nötig.</summary>
    public static decimal KleinsteTeile(decimal zuschnitte, int teileJeZuschnitt) => ((zuschnitte - 1) * teileJeZuschnitt) + 1;

    /// <summary>Fehler je Feld der Eingabe; leer = in Ordnung.</summary>
    /// <param name="mitPlatte">Die Platte ist als Artikel angegeben.</param>
    public static Dictionary<string, string> Pruefe(Zuschnittanfrage z, bool mitPlatte)
    {
        ArgumentNullException.ThrowIfNull(z);
        var fehler = new Dictionary<string, string>();
        void Mass(string feld, decimal? wert, string name)
        {
            if (wert is <= 0 or > MassMax)
            {
                fehler[feld] = $"{name} in mm muss größer als 0 und höchstens 100.000 sein.";
            }
        }
        Mass("laengeMm", z.LaengeMm, "Die Länge");
        Mass("breiteMm", z.BreiteMm, "Die Breite");
        Mass("staerkeMm", z.StaerkeMm, "Die Stärke");
        Mass("ausgangsdickeMm", z.AusgangsdickeMm, "Die Dicke der Platte");
        if (z.TeileJeZuschnitt is < 1 or > TeileMax)
        {
            fehler["teileJeZuschnitt"] = "Mindestens 1 Teil je Zuschnitt, als ganze Zahl.";
        }
        if (Listenregeln.Leer(z.Oberflaeche) is not (null or Gehobelt or Pressblank))
        {
            fehler["oberflaeche"] = "Gehobelt oder pressblank wählen.";
        }
        if (Listenregeln.Leer(z.Kante) is { } kante && !Kanten.ContainsKey(kante))
        {
            fehler["kante"] = "Bitte aus der Liste wählen.";
        }
        if (Listenregeln.Leer(z.Rezyklat) is not (null or Neuware or Rezyklat))
        {
            fehler["rezyklat"] = "Neuware oder Regenerat wählen.";
        }
        var (plus, minus) = (z.DickentoleranzMm, z.DickentoleranzMinusMm);
        if ((plus ?? minus) is not null && (plus < 0 || minus < 0 || (plus ?? 0m) + (minus ?? 0m) == 0 || Math.Max(plus ?? 0m, minus ?? 0m) >= (z.StaerkeMm ?? z.AusgangsdickeMm ?? MassMax)))
        {
            fehler["dickentoleranzMm"] = "Die Dickentoleranz muss größer als 0 mm und kleiner als die Dicke sein.";
        }
        if (mitPlatte)
        {
            if (z.AusgangsdickeMm is not null)
            {
                fehler["ausgangsdickeMm"] = "Die Dicke steht schon an der Platte.";
            }
            return fehler;
        }
        if (Listenregeln.Leer(z.Werkstoff) is null)
        {
            fehler["werkstoff"] = "Die Platte oder den Werkstoff angeben.";
        }
        if (z.StaerkeMm is null && z.AusgangsdickeMm is null)
        {
            fehler["staerkeMm"] = "Die Stärke fehlt.";
        }
        if (Verhaeltnis(z.StaerkeMm, z.AusgangsdickeMm, Listenregeln.Leer(z.Oberflaeche) == Pressblank) is { } meldung)
        {
            fehler.TryAdd("staerkeMm", meldung);
        }
        return fehler;
    }

    /// <summary>Nächste vorhandene Dicke über dieser, aus der sich hobeln lässt; null = keine im Artikelstamm.</summary>
    public static decimal? NaechsteDicke(IEnumerable<Platte> platten, decimal ueberMm, string? farbe) =>
        platten.Where(p => !p.Pressblank && p.DickeMm > ueberMm && (farbe is null || Listenregeln.Gleich(p.Farbe, farbe))).Select(p => (decimal?)p.DickeMm).Min();

    /// <summary>Lässt sich die Stärke aus dieser Dicke hobeln? Meldung oder null.</summary>
    public static string? Verhaeltnis(decimal? staerke, decimal? ausgangsdicke, bool pressblank) => (staerke, ausgangsdicke) switch
    {
        ({ } s, { } d) when s > d => $"{Preistext.Menge(s, "MM")} lassen sich nicht aus {Preistext.Menge(d, "MM")} hobeln.",
        ({ } s, { } d) when s < d && pressblank => $"Eine pressblanke Platte wird nicht gehobelt; {Preistext.Menge(s, "MM")} gibt es nur aus einer gehobelten.",
        _ => null,
    };

    /// <summary>
    /// Ausgangsplatte zur gewünschten Stärke: die dünnste, die reicht. Pressblanke nur, wenn sie verlangt sind, und dann nur in genau dieser Dicke. Bei gleicher Dicke zuerst
    /// eine, auf die der Zuschnitt passt, dann Neuware, dann die niedrigste Nummer. null, wenn keine passt.
    /// </summary>
    /// <param name="platten">Platten des Werkstoffs und der Sorte, in beliebiger Reihenfolge.</param>
    public static Platte? Waehle(IEnumerable<Platte> platten, Zuschnittanfrage z)
    {
        ArgumentNullException.ThrowIfNull(platten);
        ArgumentNullException.ThrowIfNull(z);
        return platten.Where(p => Geeignet(p, z))
            .OrderBy(p => p.DickeMm).ThenByDescending(p => Passt(p, z)).ThenByDescending(p => p.Neuware).ThenBy(p => p.Nummer, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>Erfüllt die Platte, was jemand ausdrücklich verlangt hat? Ohne Vorgabe jede.</summary>
    public static bool Erfuellt(Platte p, string? rezyklat)
    {
        ArgumentNullException.ThrowIfNull(p);
        return Listenregeln.Leer(rezyklat) is not { } verlangt || p.Neuware == (verlangt == Neuware);
    }

    private static bool Geeignet(Platte p, Zuschnittanfrage z)
    {
        var pressblank = Listenregeln.Leer(z.Oberflaeche) == Pressblank;
        return p.Pressblank == pressblank && Erfuellt(p, z.Rezyklat) && (Listenregeln.Leer(z.Farbe) is not { } farbe || Listenregeln.Gleich(p.Farbe, farbe))
            && (z.AusgangsdickeMm is { } fest ? p.DickeMm == fest : pressblank ? p.DickeMm == z.StaerkeMm : p.DickeMm >= z.StaerkeMm);
    }

    /// <summary>
    /// Vorschlag, wenn Sorte oder Platte der Vorgabe „Neuware“ oder „Regenerat“ widersprechen: die dünnste Platte jeder Sorte, die alles Übrige erfüllt und auf die der Zuschnitt passt; bei gleicher
    /// Dicke zuerst die bisherige Farbe, dann die schlichteste Sorte (kürzester Name: REIN vor REIN mit Zusatz), dann die niedrigste Nummer.
    /// </summary>
    /// <param name="platten">Alle Platten des Werkstoffs.</param>
    /// <param name="bisherigeFarbe">Farbe der Platte, die ohne die Vorgabe gälte.</param>
    public static Platte? Alternative(IEnumerable<Platte> platten, Zuschnittanfrage z, string? bisherigeFarbe) =>
        platten.Where(p => Geeignet(p, z) && Passt(p, z)).OrderBy(p => p.DickeMm).ThenByDescending(p => Listenregeln.Gleich(p.Farbe, bisherigeFarbe)).ThenBy(p => p.Sorte?.Length ?? int.MaxValue)
            .ThenBy(p => p.Nummer, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>Widerspricht eine vorgegebene Platte dem, was sonst ausdrücklich verlangt ist? Meldung oder null.</summary>
    public static string? Widerspruch(Platte p, string? werkstoff, Zuschnittanfrage z)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(z);
        (string Ist, string? Soll)[] vergleich =
        [
            (werkstoff ?? "ohne Werkstoff", Listenregeln.Gleich(werkstoff, z.Werkstoff) ? null : Listenregeln.Leer(z.Werkstoff)),
            (p.Sorte ?? "ohne Sorte", Listenregeln.Gleich(p.Sorte, z.Sorte) ? null : Listenregeln.Leer(z.Sorte)),
            (p.Farbe ?? "ohne Farbe", Listenregeln.Gleich(p.Farbe, z.Farbe) ? null : Listenregeln.Leer(z.Farbe)),
            (Einordnung(p.Neuware), Erfuellt(p, z.Rezyklat) ? null : Fachbegriffe.Anzeige(Listenregeln.Leer(z.Rezyklat))),
        ];
        return vergleich.FirstOrDefault(v => v.Soll is not null) is { Soll: { } soll, Ist: var ist } ? $"Die Platte {p.Nummer} ist {ist}, verlangt ist {soll}." : null;
    }

    public static string Einordnung(bool neuware) => Fachbegriffe.Anzeige(neuware ? Neuware : Rezyklat)!;

    /// <summary>
    /// Neuware statt Rezyklat: dieselbe Dicke, sonst die nächstdickere, die sich hobeln lässt; bei gleicher Dicke zuerst dieselbe Oberfläche, dann dieselbe Farbe. null, wenn es keine gibt.
    /// </summary>
    /// <param name="zuschnitt">Dann muss er auf die Platte passen.</param>
    public static Platte? Ersatz(IEnumerable<Platte> platten, decimal dickeMm, bool pressblank, string? farbe, Zuschnittanfrage? zuschnitt = null) =>
        platten.Where(p => p.Neuware && (zuschnitt is null || Passt(p, zuschnitt)) && (p.DickeMm == dickeMm || (p.DickeMm > dickeMm && !p.Pressblank)))
            .OrderBy(p => p.DickeMm).ThenByDescending(p => p.Pressblank == pressblank).ThenByDescending(p => Listenregeln.Gleich(p.Farbe, farbe)).ThenBy(p => p.Sorte?.Length ?? int.MaxValue).ThenBy(p => p.Nummer, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>
    /// Muss nach der Oberfläche gefragt werden? Ja, sobald eine pressblanke Platte genau in der gewünschten Dicke infrage kommt: Sie ist ein eigener Artikel mit eigenem Preis, und nur der Kunde
    /// weiß, ob er sie oder eine gehobelte will. Eine Zwischenstärke ist immer gehobelt.
    /// </summary>
    public static bool OberflaecheOffen(IEnumerable<Platte> platten, Zuschnittanfrage z)
    {
        ArgumentNullException.ThrowIfNull(platten);
        ArgumentNullException.ThrowIfNull(z);
        return Listenregeln.Leer(z.Oberflaeche) is null && Waehle(platten, z with { Oberflaeche = Pressblank, StaerkeMm = z.StaerkeMm ?? z.AusgangsdickeMm }) is { } p && p.DickeMm == (z.StaerkeMm ?? z.AusgangsdickeMm);
    }

    /// <summary>Oberfläche des fertigen Zuschnitts oder der Grund, warum sie nicht feststeht. Beides null nur bei Blech.</summary>
    /// <param name="platte">Oberfläche des Plattenartikels; null = dort nicht angegeben oder keine Platte im Stamm.</param>
    /// <param name="wunsch">Oberfläche der Anfrage.</param>
    public static (string? Oberflaeche, string? Grund) Oberflaeche(string form, string? platte, string? wunsch, bool gehobelt)
    {
        if (platte is not null && wunsch is not null && platte != wunsch)
        {
            return (null, $"Die Platte ist {Wort(platte)}, gewünscht ist {Wort(wunsch)}; dafür gibt es einen eigenen Artikel.");
        }
        if (gehobelt)
        {
            return wunsch == Pressblank || platte == Pressblank ? (null, "Eine Zwischenstärke entsteht durch Hobeln und ist nie pressblank.") : (Gehobelt, null);
        }
        return (platte ?? wunsch) is { } o ? (o, null) : form == "Platte" ? (null, OberflaecheFrage) : default;
    }

    public const string OberflaecheFrage = "Die Oberfläche angeben: gehobelt oder pressblank.";

    private static string Wort(string oberflaeche) => oberflaeche == Pressblank ? "pressblank" : "gehobelt";

    /// <summary>Angaben der Ware mit ihrem Text; was nicht feststeht, fehlt darin.</summary>
    public static Zuschnittware Ware(Zuschnittware w)
    {
        ArgumentNullException.ThrowIfNull(w);
        var toleranz = w.DickentoleranzMinusMm is { } minus ? $" −{Preistext.Zahl(minus)}/+{Preistext.Zahl(w.DickentoleranzMm ?? 0m)}" : w.DickentoleranzMm is { } t ? $" ± {Preistext.Zahl(t)}" : "";
        var norm = w.LaengeBreiteNorm is { } n ? $" ({n})" : "";
        string?[] teile =
        [
            string.Join(' ', new[] { w.Werkstoff, w.Sorte, w.Farbe }.OfType<string>()),
            Fachbegriffe.Anzeige(w.Rezyklat),
            $"{Preistext.Zahl(w.LaengeMm)} × {Preistext.Zahl(w.BreiteMm)}{norm} × {Preistext.Zahl(w.StaerkeMm)}{toleranz} mm",
            w.Oberflaeche is { } o ? Wort(o) : null,
            w.Kante is { } k ? $"Kanten {Kanten.GetValueOrDefault(k, k)}" : null,
        ];
        return w with { FlaecheJeStueckM2 = w.LaengeMm * w.BreiteMm / 1_000_000m, Text = string.Join(", ", teile.OfType<string>()) };
    }

    /// <summary>Liegt der Zuschnitt längs oder quer auf der Platte? Ohne Format ja.</summary>
    public static bool Passt(Platte p, Zuschnittanfrage z)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(z);
        return p is not { LaengeMm: { } l, BreiteMm: { } b } || Math.Max(z.LaengeMm, z.BreiteMm) <= Math.Max(l, b) && Math.Min(z.LaengeMm, z.BreiteMm) <= Math.Min(l, b);
    }

    /// <summary>Ganze Zuschnitte für die gewünschten Teile: 50 Teile, 4 je Zuschnitt → 13, 2 Plätze bleiben frei.</summary>
    public static (int Zuschnitte, int Frei) Anzahl(int teile, int jeZuschnitt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(teile);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(jeZuschnitt);
        var zuschnitte = (int)(((long)teile + jeZuschnitt - 1) / jeZuschnitt);
        return (zuschnitte, (int)((long)zuschnitte * jeZuschnitt - teile));
    }

    /// <summary>Was beim Hobeln und beim Format zu beachten ist.</summary>
    public static IReadOnlyList<Preishinweis> Hinweise(Zuschnittangabe a, Platte? platte, Zuschnittanfrage z)
    {
        ArgumentNullException.ThrowIfNull(a);
        var hinweise = new List<Preishinweis>();
        if (a.AbtragMm > 0)
        {
            hinweise.Add(new(Preishinweisart.Zwischenstaerke,
                $"{Preistext.Menge(a.StaerkeMm, "MM")} entstehen aus {Preistext.Menge(a.AusgangsdickeMm, "MM")}: {Preistext.Menge(a.AbtragMm, "MM")} Abtrag, zusammen auf beiden Seiten, an {Preistext.Zahl(a.Zuschnitte)} {(a.Zuschnitte == 1 ? "Zuschnitt" : "Zuschnitten")}. Bezahlt werden {Preistext.Menge(a.AusgangsdickeMm, "MM")}.",
                false));
        }
        if (a.AbtragMm > HinweisAbtragMm)
        {
            hinweise.Add(new(Preishinweisart.AbtragGross, $"{Preistext.Menge(a.AbtragMm, "MM")} Abtrag sind viel; Pressen statt Hobeln prüfen.", true));
        }
        if (platte is { LaengeMm: { } l, BreiteMm: { } b } && !Passt(platte, z))
        {
            hinweise.Add(new(Preishinweisart.Plattenformat, $"Der Zuschnitt passt nicht auf die Platte {platte.Nummer} ({Preistext.Zahl(l)} × {Preistext.Menge(b, "MM")}).", true));
        }
        return hinweise;
    }
}
