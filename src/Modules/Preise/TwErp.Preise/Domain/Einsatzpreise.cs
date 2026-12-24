using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;

namespace TwErp.Preise.Domain;

/// <summary>Material ohne eigenen Artikelpreis. Was null ist, gilt für alle: anders als bei <see cref="Preisgruppe"/> auch Sorte und Form, damit ein Preis je Werkstoff genügt.</summary>
/// <param name="DickeVon">Einschließlich; nur bei Platte und Blech.</param>
/// <param name="DickeBis">Einschließlich.</param>
public sealed record Einsatzgruppe(string Werkstoff, string? Sorte = null, string? Form = null, decimal? DickeVon = null, decimal? DickeBis = null);

/// <summary>Preis eines Einsatzmaterials ab einem Tag: entweder <paramref name="Artikel"/> oder <paramref name="Gruppe"/>.</summary>
/// <param name="Preis">Je <paramref name="Preismenge"/> <paramref name="Einheit"/>.</param>
public sealed record Einsatzpreiszeile(string? Artikel, Einsatzgruppe? Gruppe, string Einheit, decimal Preismenge, decimal Preis, DateOnly GueltigAb, DateOnly? GueltigBis = null)
{
    /// <summary>„Artikel 30000001“ oder „PE1000 REIN, Platte, 20 bis 30 mm“.</summary>
    public string Material => Artikel is not null ? $"Artikel {Artikel}" : Gruppe is not { } g ? ""
        : string.Join(", ", new[]
        {
            g.Sorte is null ? g.Werkstoff : $"{g.Werkstoff} {g.Sorte}",
            g.Form,
            (g.DickeVon, g.DickeBis) switch
            {
                (null, null) => null,
                ({ } von, null) => $"ab {Preistext.Zahl(von)} mm",
                (null, { } bis) => $"bis {Preistext.Zahl(bis)} mm",
                ({ } von, { } bis) => von == bis ? $"{Preistext.Zahl(von)} mm" : $"{Preistext.Zahl(von)} bis {Preistext.Zahl(bis)} mm",
            },
        }.OfType<string>());
}

/// <summary>
/// Findet zu einem Material und einem Stichtag den einen Preis. Artikel geht vor Werkstoff, sonst gewinnt die genauere Angabe (Sorte, dann Form, dann der engere Dickenbereich). Je Material löst der
/// spätere Beginn den früheren ganz ab, auch wenn der spätere schon wieder abgelaufen ist: Ein alter Preis lebt nie von selbst wieder auf.
/// </summary>
public static class Einsatzpreisfindung
{
    /// <summary>Nachkommastellen, mit denen Preise gespeichert und weitergegeben werden. Kein Runden von Geld, das macht der Beleg.</summary>
    public const int Stellen = 6;

    /// <summary>Einheiten, die für die Platte und den Zuschnitt daraus dasselbe bedeuten.</summary>
    private static readonly string[] Eindeutig = ["KG", "M2"];

    public static Einsatzauskunft Finde(Einsatzanfrage anfrage, DateOnly stichtag, IEnumerable<Einsatzpreiszeile> zeilen)
    {
        ArgumentNullException.ThrowIfNull(anfrage);
        ArgumentNullException.ThrowIfNull(zeilen);
        var gemeint = Listenregeln.Leer(anfrage.Artikel) is { } a ? Listenregeln.Leer(anfrage.Werkstoff) is { } w ? $"Artikel {a} ({w})" : $"Artikel {a}" : Listenregeln.Leer(anfrage.Werkstoff);
        if (gemeint is null)
        {
            return new(stichtag, null, "Ohne Artikel und Werkstoff gibt es keinen Materialpreis.");
        }
        var passend = zeilen.Where(z => Passt(z, anfrage)).GroupBy(Einsatzregeln.Schluessel, StringComparer.Ordinal).ToList();
        var geltend = passend.Select(g => g.Where(z => z.GueltigAb <= stichtag).MaxBy(z => z.GueltigAb)).OfType<Einsatzpreiszeile>().Order(Genauer).ToList();
        List<string> uebergangen = [];
        var abgelaufen = false;
        foreach (var z in geltend)
        {
            if (z.GueltigBis < stichtag)
            {
                abgelaufen = true;
                uebergangen.Add($"Der Materialpreis {z.Material} ist am {Preistext.Tag(z.GueltigBis.Value)} abgelaufen.");
                continue;
            }
            var einheit = Listenregeln.Leer(anfrage.Einheit)?.ToUpperInvariant() ?? JeGanzesStueck(z, anfrage)?.Einheit ?? z.Einheit;
            if (Betrag(z, einheit, anfrage) is not { Ok: true } betrag)
            {
                uebergangen.Add($"Der Materialpreis {z.Material} gilt je {Einheiten.Anzeige(z.Einheit)} und lässt sich hier nicht auf {Einheiten.Anzeige(einheit)} umrechnen.");
                continue;
            }
            var herkunft = $"Materialpreis {z.Material} ab {Preistext.Tag(z.GueltigAb)}{(z.GueltigBis is { } bis ? $", gültig bis {Preistext.Tag(bis)}" : "")}{(einheit == z.Einheit && !GanzesStueck(z, anfrage) ? "" : $", umgerechnet aus dem Preis je {Einheiten.Anzeige(z.Einheit)}")}";
            return new(stichtag, new(betrag.Wert, einheit, z.GueltigAb, z.GueltigBis, herkunft, uebergangen.Count == 0 ? null : $"{string.Join(" ", uebergangen)} Es gilt der allgemeinere Preis {z.Material}."), null);
        }
        if (uebergangen.Count > 0)
        {
            return new(stichtag, null, string.Join(" ", uebergangen), abgelaufen);
        }
        var kuenftig = passend.SelectMany(g => g).MinBy(z => z.GueltigAb);
        return new(stichtag, null, kuenftig is null ? $"Für {gemeint} gibt es keinen Materialpreis." : $"Für {gemeint} gibt es erst ab {Preistext.Tag(kuenftig.GueltigAb)} einen Materialpreis.");
    }

    /// <summary>Gilt die Zeile für dieses Material? Datum und Einheit bleiben außen vor.</summary>
    internal static bool Passt(Einsatzpreiszeile z, Einsatzanfrage a) => z.Artikel is not null ? z.Artikel == Listenregeln.Leer(a.Artikel)
        : z.Gruppe is { } g && Listenregeln.Leer(a.Werkstoff) is not null && Listenregeln.Gleich(g.Werkstoff, a.Werkstoff)
            && (g.Sorte is null || Listenregeln.Gleich(g.Sorte, a.Sorte))
            && (g.Form is null || g.Form == a.Form)
            && ((g.DickeVon ?? g.DickeBis) is null || (a.DickeMm is { } d && !(d < g.DickeVon) && !(d > g.DickeBis)));

    private static Ergebnis<decimal> Betrag(Einsatzpreiszeile z, string einheit, Einsatzanfrage a)
    {
        var preis = new Preis(z.Preis, z.Preismenge, z.Einheit);
        if (GanzesStueck(z, a))
        {
            if (JeGanzesStueck(z, a) is not { } umgerechnet)
            {
                return Ergebnis.Schlecht<decimal>("Gilt nicht für Zuschnitte.");
            }
            preis = umgerechnet;
        }
        var e = preis.Je(new Menge(1m, einheit), a.Umrechnung);
        if (!e.Ok)
        {
            return e;
        }
        var betrag = Math.Round(e.Wert, Stellen, MidpointRounding.AwayFromZero);
        return betrag > 0m ? Ergebnis.Gut(Listenregeln.Kurz(betrag)) : Ergebnis.Schlecht<decimal>("Zu klein.");
    }

    /// <summary>Ein Stück des Artikels ist die ganze Platte oder Stange, ein Stück der Kalkulation ein Zuschnitt daraus; der laufende Meter einer Platte hat deren volle Breite.</summary>
    private static bool GanzesStueck(Einsatzpreiszeile z, Einsatzanfrage a) => a.Zuschnitt && (z.Einheit == "STK" || (z.Einheit == "M" && a.Form is "Platte" or "Blech"));

    /// <summary>
    /// Preis der ganzen Platte oder Stange in einer Einheit, die auch für den Zuschnitt dasselbe bedeutet: 217,80 € je Stk sind bei 38,8926 kg je Stk 5,60 € je kg. Dafür zählen die Einheiten des Artikels,
    /// nie die des Zuschnitts. null, wenn der Artikel weder kg noch m² kennt.
    /// </summary>
    private static Preis? JeGanzesStueck(Einsatzpreiszeile z, Einsatzanfrage a) => !GanzesStueck(z, a) || a.Artikeleinheiten is not { } eigene ? null
        : Eindeutig.Select(einheit => Umrechner.Umrechnen(new Menge(z.Preismenge, z.Einheit), einheit, eigene) is { Ok: true, Wert: { Wert: > 0m } menge } ? (Preis?)new Preis(z.Preis, menge.Wert, einheit) : null)
            .FirstOrDefault(p => p is not null);

    /// <summary>Genauere zuerst; der Schlüssel zum Schluss macht die Reihenfolge eindeutig.</summary>
    private static readonly Comparer<Einsatzpreiszeile> Genauer = Comparer<Einsatzpreiszeile>.Create((x, y) =>
    {
        static (int, int, int, decimal) Rang(Einsatzpreiszeile z) => (z.Artikel is null ? 1 : 0, z.Gruppe?.Sorte is null ? 1 : 0, z.Gruppe?.Form is null ? 1 : 0, Breite(z.Gruppe));
        var c = Rang(x).CompareTo(Rang(y));
        c = c != 0 ? c : y.GueltigAb.CompareTo(x.GueltigAb);
        return c != 0 ? c : string.CompareOrdinal(Einsatzregeln.Schluessel(x), Einsatzregeln.Schluessel(y));
    });

    private static decimal Breite(Einsatzgruppe? g) => g is null || (g.DickeVon ?? g.DickeBis) is null ? decimal.MaxValue : (g.DickeBis ?? Listenregeln.DickeMax) - (g.DickeVon ?? 0m);
}

/// <summary>Prüfregeln der Pflege (VK16).</summary>
public static class Einsatzregeln
{
    public const int BemerkungMaxLaenge = 200;

    /// <summary>Gleich für alle Zeilen, die dasselbe Material meinen; je Schlüssel und Beginn gibt es eine Zeile.</summary>
    public static string Schluessel(Einsatzpreiszeile z)
    {
        ArgumentNullException.ThrowIfNull(z);
        return z.Artikel is not null ? $"A|{z.Artikel}" : z.Gruppe is not { } g ? ""
            : string.Join('|', "W", Listenregeln.Schluessel(g.Werkstoff), Listenregeln.Schluessel(g.Sorte), g.Form, Zahl(g.DickeVon), Zahl(g.DickeBis));

        static string Zahl(decimal? wert) => wert?.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>Fehler je Feld; leer = in Ordnung.</summary>
    /// <param name="andere">Zeilen anderer Materialien, gegen die der Dickenbereich eindeutig sein muss.</param>
    public static Dictionary<string, string> Pruefe(Einsatzpreiszeile z, string? bemerkung, IEnumerable<Einsatzpreiszeile> andere)
    {
        ArgumentNullException.ThrowIfNull(z);
        ArgumentNullException.ThrowIfNull(andere);
        var fehler = new Dictionary<string, string>();
        if (z.Artikel is null == z.Gruppe is null)
        {
            fehler["werkstoff"] = "Entweder einen Artikel oder einen Werkstoff angeben.";
        }
        foreach (var (feld, wert) in new[] { ("artikel", z.Artikel), ("werkstoff", z.Gruppe?.Werkstoff), ("sorte", z.Gruppe?.Sorte), ("form", z.Gruppe?.Form) })
        {
            if (wert?.Length > Listenregeln.SchluesselMaxLaenge)
            {
                fehler[feld] = $"Höchstens {Listenregeln.SchluesselMaxLaenge} Zeichen.";
            }
        }
        if (z.Gruppe is { } g && (g.DickeVon ?? g.DickeBis) is not null)
        {
            if (g.Form is not ("Platte" or "Blech"))
            {
                fehler["dickeVon"] = "Eine Dicke gibt es nur bei Platte und Blech.";
            }
            else if (g.DickeVon is <= 0 or > Listenregeln.DickeMax || g.DickeBis is <= 0 or > Listenregeln.DickeMax || Krumm(g.DickeVon, 3) || Krumm(g.DickeBis, 3))
            {
                fehler["dickeVon"] = "Die Dicke in mm muss größer als 0 sein und höchstens drei Nachkommastellen haben.";
            }
            else if (g.DickeBis < g.DickeVon)
            {
                fehler["dickeBis"] = "„Dicke bis“ ist kleiner als „Dicke von“.";
            }
            else if (andere.FirstOrDefault(x => Schluessel(x) != Schluessel(z) && Unklar(x.Gruppe, g)) is { } unklar)
            {
                fehler["dickeVon"] = $"Der Dickenbereich überschneidet sich mit {unklar.Material}. Beide Grenzen zählen mit.";
            }
        }
        if (!Listenregeln.Basen.Contains(z.Einheit))
        {
            fehler["einheit"] = "Der Preis gilt je kg, m², m oder Stück.";
        }
        else if (z.Einheit == "STK" && z.Gruppe is not null)
        {
            fehler["einheit"] = "Einen Preis je Stück gibt es nur für einen Artikel.";
        }
        if (z.Preismenge is <= 0 or > Listenregeln.PreismengeMax || Krumm(z.Preismenge, 6))
        {
            fehler["preismenge"] = "Die Preismenge muss größer als 0 und höchstens 1.000.000 sein.";
        }
        if (z.Preis is <= 0 or > Listenregeln.PreisMax || Krumm(z.Preis, Einsatzpreisfindung.Stellen))
        {
            fehler["preis"] = "Der Preis muss größer als 0 sein und höchstens sechs Nachkommastellen haben.";
        }
        if (z.GueltigAb == default)
        {
            fehler["gueltigAb"] = "„Gültig ab“ fehlt.";
        }
        else if (z.GueltigBis < z.GueltigAb)
        {
            fehler["gueltigBis"] = "„Gültig bis“ liegt vor „Gültig ab“.";
        }
        if (bemerkung?.Length > BemerkungMaxLaenge)
        {
            fehler["bemerkung"] = $"Höchstens {BemerkungMaxLaenge} Zeichen.";
        }
        return fehler;
    }

    private static bool Krumm(decimal? wert, int stellen) => wert is { } w && decimal.Round(w, stellen) != w;

    /// <summary>Gleiches Material, und die Bereiche überschneiden sich, ohne dass einer im anderen liegt: Dann gäbe es keinen engeren.</summary>
    private static bool Unklar(Einsatzgruppe? a, Einsatzgruppe b)
    {
        if (a is null || (a.DickeVon ?? a.DickeBis) is null || !Listenregeln.Gleich(a.Werkstoff, b.Werkstoff) || !Listenregeln.Gleich(a.Sorte, b.Sorte) || a.Form != b.Form)
        {
            return false;
        }
        var (av, ab) = (a.DickeVon ?? 0m, a.DickeBis ?? decimal.MaxValue);
        var (bv, bb) = (b.DickeVon ?? 0m, b.DickeBis ?? decimal.MaxValue);
        return ab >= bv && bb >= av && !(av <= bv && bb <= ab) && !(bv <= av && ab <= bb);
    }
}
