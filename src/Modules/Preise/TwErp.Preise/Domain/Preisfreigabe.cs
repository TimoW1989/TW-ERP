using TwErp.Kernel.Mengen;

namespace TwErp.Preise.Domain;

/// <summary>Wie es um die Freigabe einer Vereinbarung steht.</summary>
public enum Vereinbarungsfreigabe
{
    /// <summary>Aus der Zeit vor der Freigaberegel; zählt als freigegeben.</summary>
    Bestand,

    /// <summary>Innerhalb der Grenze: gilt sofort, niemand muss entscheiden.</summary>
    Frei,

    /// <summary>Es gab keinen Standardpreis zum Vergleichen: gilt sofort, der Beleg behandelt den Preis aber wie einen ohne Vergleich.</summary>
    OhneStandardpreis,

    /// <summary>Unverändert aus einem Beleg, den eine zweite Person freigegeben hat.</summary>
    ImBeleg,

    /// <summary>Über der Grenze; bis zur Entscheidung gilt der bisherige Preis.</summary>
    Wartet,
    Erteilt,

    /// <summary>Mit einem Grund zurück; gilt nicht, bis sie geändert und freigegeben ist.</summary>
    Zurueckgegeben,
}

/// <summary>Eine Staffelstufe neben dem, was ohne die Vereinbarung gälte; alle Preise je Preismenge der Vereinbarung.</summary>
/// <param name="Standard">Standardpreis derselben Menge; null = es gibt keinen oder er lässt sich nicht vergleichen (<paramref name="Unklar"/>).</param>
/// <param name="StandardAm">Tag, an dem er gilt.</param>
/// <param name="AbweichungProzent">Nach unten positiv, ungerundet.</param>
/// <param name="Unklar">Warum sich nicht vergleichen lässt; dann entscheidet im Zweifel eine zweite Person.</param>
/// <param name="Bisher">Was der Kunde bis zur Freigabe zahlt.</param>
public sealed record Preisvergleich(decimal AbMenge, decimal Preis, decimal? Standard = null, DateOnly? StandardAm = null, string? StandardAus = null, decimal? AbweichungProzent = null, bool UeberGrenze = false,
    string? Unklar = null, decimal? Bisher = null, string? BisherWaehrung = null, string? BisherAus = null)
{
    /// <summary>Diese Stufe braucht eine zweite Person.</summary>
    public bool BrauchtFreigabe => UeberGrenze || Unklar is not null;
}

/// <summary>Wann ein Verkaufspreis eine zweite Person braucht (Konzept Preise, 12a).</summary>
public static class Preisfreigabe
{
    public const decimal ProzentAbWerk = 5m;

    /// <summary>Genau an der Grenze ist frei: 6,80 € und 5 % ergeben 6,46 €. Ohne Division, damit nichts daneben rundet.</summary>
    public static bool UeberGrenze(decimal standard, decimal preis, decimal prozent) => (standard - preis) * 100m > standard * prozent;

    /// <summary>Vergleicht eine Stufe mit dem höchsten der genannten Standardpreise.</summary>
    /// <param name="standards">Je Vergleichstag einer; ohne Eintrag oder nur mit leeren gibt es keinen Standardpreis.</param>
    internal static Preisvergleich Vergleiche(Staffelstufe stufe, string waehrung, IEnumerable<(DateOnly Tag, Standardpreis Preis)> standards, decimal prozent)
    {
        ArgumentNullException.ThrowIfNull(stufe);
        var gefunden = standards.Where(s => s.Preis != Standardpreis.Keiner).ToList();
        if (gefunden.Count == 0)
        {
            return new(stufe.AbMenge, stufe.Preis);
        }
        foreach (var (tag, s) in gefunden)
        {
            if (s.Waehrung != waehrung)
            {
                return new(stufe.AbMenge, stufe.Preis, null, tag, s.Stelle, Unklar: $"Der Standardpreis steht in {s.Waehrung}, vereinbart ist {waehrung}. Ohne Kurs lässt sich das nicht vergleichen.");
            }
            if (s.Betrag is null)
            {
                return new(stufe.AbMenge, stufe.Preis, null, tag, s.Stelle, Unklar: $"Der Standardpreis lässt sich nicht umrechnen: {s.Fehler}");
            }
        }
        var (am, hoechster) = gefunden.MaxBy(s => s.Preis.Betrag);
        var standard = hoechster.Betrag!.Value;
        return new(stufe.AbMenge, stufe.Preis, standard, am, hoechster.Stelle, (standard - stufe.Preis) / standard * 100m, UeberGrenze(standard, stufe.Preis, prozent));
    }

    public static Vereinbarungsfreigabe Stand(IReadOnlyList<Preisvergleich> stufen)
    {
        ArgumentNullException.ThrowIfNull(stufen);
        return stufen.Any(s => s.BrauchtFreigabe) ? Vereinbarungsfreigabe.Wartet : stufen.All(s => s.Standard is null) ? Vereinbarungsfreigabe.OhneStandardpreis : Vereinbarungsfreigabe.Frei;
    }

    /// <summary>Hinweis vor dem Anlegen und danach; null, wenn es nichts zu sagen gibt.</summary>
    public static string? Hinweis(IReadOnlyList<Preisvergleich> stufen, string waehrung, string einheit)
    {
        ArgumentNullException.ThrowIfNull(stufen);
        const string warten = "Er gilt erst, wenn eine zweite Person ihn freigibt; bis dahin bleibt der bisherige Preis.";
        return Stand(stufen) switch
        {
            Vereinbarungsfreigabe.Wartet when stufen.FirstOrDefault(s => s.Unklar is not null) is { Unklar: { } grund } => $"{grund} {warten}",
            Vereinbarungsfreigabe.Wartet when stufen.Where(s => s.UeberGrenze).MaxBy(s => s.AbweichungProzent) is { } s =>
                $"Der Preis ab {Preistext.Menge(s.AbMenge, einheit)} liegt {Prozent(s.AbweichungProzent!.Value)} unter dem Standardpreis ({Preistext.Geld(s.Preis, waehrung)} statt {Preistext.Geld(s.Standard!.Value, waehrung)}). {warten}",
            Vereinbarungsfreigabe.OhneStandardpreis => "Zu diesem Artikel gibt es keinen Standardpreis, der Preis lässt sich also nicht vergleichen.",
            _ => null,
        };
    }

    /// <summary>Auf eine Stelle aufgerundet: 5,04 % über der Grenze von 5 % heißt nicht „5 %“.</summary>
    public static string Prozent(decimal prozent) => $"{Preistext.Zahl(Math.Ceiling(prozent * 10m) / 10m)}\u00a0%";

    /// <summary>Tage, deren Standardpreis zählt. Beginnt der Preis in der Vergangenheit, auch der von heute: Sonst wählte man einen Tag, an dem es noch keinen oder einen niedrigeren gab.</summary>
    public static IReadOnlyList<DateOnly> Vergleichstage(DateOnly gueltigAb, DateOnly heute) => gueltigAb < heute ? [gueltigAb, heute] : [gueltigAb];

    /// <summary>So lange zählt ein höherer Standardpreis noch, wenn jemand den Standard senkt.</summary>
    private const int RueckblickTage = 365;

    /// <summary>
    /// Warum eine Liste, die jemand selbst bearbeitet hat, eine zweite Person braucht: Eine Zeile liegt über der Grenze unter dem Standardpreis. Ein Kundenblatt misst sich am Standard seines ersten Tages,
    /// eine Standardliste am höchsten Standard der zwölf Monate davor, damit mehrere kleine Senkungen zusammenzählen. null = niemand muss dazu.
    /// </summary>
    /// <param name="standards">Freigegebene Standardlisten ohne diese Version.</param>
    /// <param name="artikel">Artikel der Zeilen; fehlt einer, gibt es für ihn keinen Vergleich.</param>
    internal static string? Unterschreitung(Preisblatt liste, IReadOnlyList<Preisblatt> standards, IReadOnlyDictionary<string, Preisartikel> artikel, decimal prozent, DateOnly heute)
    {
        ArgumentNullException.ThrowIfNull(liste);
        var ab = liste.GueltigAb;
        IReadOnlyList<DateOnly> tage = liste.Kunde is not null ? Vergleichstage(ab, heute)
            : [.. Vergleichstage(ab, heute), ab.AddDays(-RueckblickTage), .. standards.Select(s => s.GueltigAb).Where(t => t > ab.AddDays(-RueckblickTage)).Distinct()];
        // Einmal vorsortiert: Jede Zeile sieht nur, was zu ihrem Artikel oder Werkstoff gehört.
        var jeArtikel = new Dictionary<string, IReadOnlyList<Preisblatt>>(StringComparer.Ordinal);
        IReadOnlyList<Preisblatt> Nur(string schluessel, Func<Blattzeile, bool> passt) =>
            jeArtikel.TryGetValue(schluessel, out var da) ? da : jeArtikel[schluessel] = [.. standards.Select(b => b with { Zeilen = [.. b.Zeilen.Where(passt)] })];
        string? unklar = null;
        var zeilen = new HashSet<int>();
        var hoechste = (Zeile: 0, Prozent: 0m);
        foreach (var z in liste.Zeilen)
        {
            IReadOnlyList<Preisblatt> blaetter;
            IReadOnlyList<Preisartikel> faelle;
            if (z.Artikel is { } nummer)
            {
                if (!artikel.TryGetValue(nummer, out var a))
                {
                    continue;
                }
                blaetter = Nur($"a:{nummer}", s => s.Artikel == nummer || Listenregeln.Gleich(s.Gruppe?.Werkstoff, a.Werkstoff));
                faelle = [a with { Index = z.Index }];
            }
            else if (z.Gruppe is { } g)
            {
                blaetter = Nur($"w:{Listenregeln.Schluessel(g.Werkstoff)}", s => s.Gruppe is { } sg && Listenregeln.Gleich(sg.Werkstoff, g.Werkstoff));
                faelle = [.. Dicken(g, blaetter).Select(d => new Preisartikel("", null, g.Werkstoff, g.Sorte, g.Form, g.Farbe, g.Oberflaeche, d, Artikelumrechnung.Nur(z.Basis)))];
            }
            else
            {
                continue;
            }
            foreach (var s in z.Staffel)
            {
                foreach (var a in faelle)
                {
                    // Genau statt gerundet: Listenpreise dürfen mehr als zwei Nachkommastellen haben.
                    var v = Vergleiche(s, liste.Waehrung, tage.Select(t => (t, Preisfindung.Standard(a, t, new(s.AbMenge, z.Basis), z.Preismenge, blaetter, Rundungsstufe.Cent, null) is var p && p.Betrag is null ? p : p with { Betrag = p.Genau })), prozent);
                    if (v.Unklar is { } text)
                    {
                        unklar ??= $"Zeile {z.Nr}: {text}";
                    }
                    else if (v.UeberGrenze)
                    {
                        zeilen.Add(z.Nr);
                        if (v.AbweichungProzent!.Value > hoechste.Prozent)
                        {
                            hoechste = (z.Nr, v.AbweichungProzent.Value);
                        }
                    }
                }
            }
        }
        // Wer freigibt, soll die größte Abweichung sehen, nicht die erste.
        var weitere = zeilen.Count switch { <= 1 => "", 2 => " (und eine weitere Zeile)", var n => $" (und {n - 1} weitere Zeilen)" };
        return zeilen.Count == 0 ? unklar
            : $"Zeile {hoechste.Zeile} liegt {Prozent(hoechste.Prozent)} unter dem {(liste.Kunde is null ? "höchsten Standardpreis der letzten zwölf Monate" : "Standardpreis")}{weitere}; ohne zweite Person sind {Preistext.Zahl(prozent)}\u00a0% erlaubt.";
    }

    /// <summary>Dicken, an denen sich im Bereich der Zeile der Standardpreis ändern kann.</summary>
    private static List<decimal?> Dicken(Preisgruppe g, IReadOnlyList<Preisblatt> standards)
    {
        var (von, bis) = (g.DickeVon ?? 0m, g.DickeBis ?? decimal.MaxValue);
        var grenzen = standards.SelectMany(b => b.Zeilen).Select(z => z.Gruppe).OfType<Preisgruppe>().SelectMany(s => new[] { s.DickeVon, s.DickeBis }).Concat([g.DickeVon, g.DickeBis]).OfType<decimal>()
            .Where(d => d >= von && d <= bis).Distinct().Select(d => (decimal?)d).ToList();
        return grenzen.Count == 0 ? [null] : grenzen;
    }
}
