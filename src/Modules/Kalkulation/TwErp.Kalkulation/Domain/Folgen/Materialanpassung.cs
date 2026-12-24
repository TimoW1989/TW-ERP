using System.Globalization;

namespace TwErp.Kalkulation.Domain.Folgen;

/// <summary>Werkstoff des Zielteils mit Dichte und heutigem Materialpreis je kg; <paramref name="Nummer"/> null = die Angabe passt zu keinem Werkstoff im Stamm.</summary>
/// <param name="Angabe">Wie an der Position oder am Artikel, z. B. „42CrMo4+QT“.</param>
/// <param name="Preisherkunft">Quelle von <paramref name="PreisEuro"/>.</param>
/// <param name="Preismeldung">Warum es keinen Preis gibt.</param>
public sealed record Zielwerkstoff(string Angabe, string? Nummer, string? Bezeichnung = null, decimal? DichteGcm3 = null, decimal? PreisEuro = null, DateOnly? Preisstand = null,
    Preisherkunft Preisherkunft = Preisherkunft.Materialpreis, string? Preisnachweis = null, DateOnly? Preisstichtag = null, string? Preismeldung = null)
{
    /// <summary>Meldung mit Leerzeichen davor oder nichts.</summary>
    internal string Preisgrund => Preismeldung is null ? "" : $" {Preismeldung}";

    public string Klartext => Nummer is null ? Angabe : $"{Bezeichnung} ({Nummer})";
}

/// <summary>
/// Material einer kopierten Kalkulation auf das Zielteil bringen: Werkstoff und Maße des Teils haben Vorrang, der Preis gehört danach immer zum Werkstoff.
/// Was sich nicht sicher übertragen lässt, bleibt leer und steht als Satz in der Liste „prüfen“; still übernommen wird nichts Fremdes.
/// </summary>
public static class Materialanpassung
{
    /// <summary>Steht in „prüfen“, wenn der Preis nicht je kg galt; gilt nicht mehr, sobald ein Materialpreis die Lücke füllt.</summary>
    public const string PreisOffen = "Der Preis des Zuschnitts galt für die Maße des anderen Teils: neu eintragen.";

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <param name="ziel">Werkstoff des Zielteils; null = es nennt keinen.</param>
    /// <param name="bezeichnung">Bezeichnung des Zielteils; aus ihr kommen die Maße („Welle Ø50 × 140“).</param>
    public static (IReadOnlyList<Materialposition> Positionen, IReadOnlyList<string> Pruefen) Anpassen(IReadOnlyList<Materialposition> kopie, Zielwerkstoff? ziel, string? bezeichnung)
    {
        ArgumentNullException.ThrowIfNull(kopie);
        // Das Rohteil ist der erste Zuschnitt; weitere Positionen (Kaufteile, Bleche einer Schweißgruppe) kann die Angabe eines Teils nicht bestimmen.
        var haupt = kopie.ToList().FindIndex(p => p.Art == Materialart.Zuschnitt);
        List<string> pruefen = [];
        List<Materialposition> ergebnis = [];
        foreach (var (p, i) in kopie.Select((p, i) => (p, i)))
        {
            if (i == haupt)
            {
                ergebnis.Add(MitMassen(MitWerkstoff(p, ziel, pruefen), bezeichnung, pruefen));
            }
            else
            {
                ergebnis.Add(p);
                pruefen.Add($"Material „{p.Bezeichnung}“ stammt vom anderen Teil.");
            }
        }
        return (ergebnis, pruefen);
    }

    internal static Materialposition MitWerkstoff(Materialposition p, Zielwerkstoff? ziel, List<string> pruefen)
    {
        if (ziel is null)
        {
            pruefen.Add($"Das Teil nennt keinen Werkstoff; {p.Bezeichnung}{(p.Werkstoff is null ? "" : $" ({p.Werkstoff})")} stammt vom anderen Teil.");
            return p;
        }
        if (ziel.Nummer is not null && ziel.Nummer == p.Werkstoff)
        {
            return p;
        }
        var statt = p.Werkstoff ?? p.Bezeichnung;
        if (ziel.Nummer is null)
        {
            pruefen.Add($"Werkstoff laut Teil ist {ziel.Angabe}, im Stamm nicht gefunden: Werkstoff und Preis eintragen (das andere Teil hatte {statt}).");
        }
        else
        {
            pruefen.Add($"Werkstoff ist {ziel.Klartext} wie beim Teil, nicht {statt}{(p.Beigestellt ? "." : ziel.PreisEuro is { } preis ? $"; Materialpreis {preis.ToString("#,##0.00##", De)}\u00a0€/kg." : $"; ohne Materialpreis, Preis eintragen.{ziel.Preisgrund}")}");
        }
        return p.OhneVerschnittplan() with
        {
            Bezeichnung = ziel.Bezeichnung ?? ziel.Angabe,
            Artikel = null,
            Werkstoff = ziel.Nummer,
            DichteGcm3 = ziel.DichteGcm3,
            Einheit = "KG",
            PreisEuro = p.Beigestellt ? null : ziel.PreisEuro,
            Preisherkunft = !p.Beigestellt && ziel.PreisEuro is not null ? ziel.Preisherkunft : Preisherkunft.Manuell,
            Preisstand = p.Beigestellt ? null : ziel.Preisstand,
            Preisnachweis = p.Beigestellt ? null : ziel.Preisnachweis,
            Preisstichtag = p.Beigestellt ? null : ziel.Preisstichtag,
            KgJeZuschnitt = null,
            Gewichtsweg = null,
        };
    }

    private static Materialposition MitMassen(Materialposition p, string? bezeichnung, List<string> pruefen)
    {
        var masse = Aehnlichkeit.MasseAus(bezeichnung);
        if (masse.Count == 0)
        {
            pruefen.Add("Die Maße des Zuschnitts stammen vom anderen Teil.");
            return p.OhneVerschnittplan();
        }
        var laut = string.Join(" × ", masse.Select(m => m.ToString("0.###", De)));
        var neu = Zugeordnet(p, masse, bezeichnung!.IndexOfAny(['Ø', 'ø', '⌀']) >= 0);
        if (neu is { } n && (n.Form, n.Mass1, n.Mass2, n.Mass3, n.Laenge, n.Breite) == (p.Form, p.Mass1, p.Mass2, p.Mass3, p.Laenge, p.Breite))
        {
            return p;
        }
        pruefen.Add(neu is null
            ? $"Die Maße {laut} des Teils lassen sich dem Zuschnitt nicht sicher zuordnen: Rohmaße eintragen."
            : $"Zuschnitt {laut} ist das Maß des Teils ohne Aufmaß: Rohmaße ergänzen.");
        // Ein Preis je Stück, Meter oder m² und der Artikel gehörten zu den alten Maßen.
        var jeKg = p.Einheit == "KG";
        if (!jeKg && !p.Beigestellt)
        {
            pruefen.Add(PreisOffen);
        }
        else if (p.Artikel is not null)
        {
            pruefen.Add($"Einsatzmaterial {p.Artikel} gehört zu den Maßen des anderen Teils: Artikel und Preis prüfen.");
        }
        return (neu ?? p with { Mass1 = null, Mass2 = null, Mass3 = null, Laenge = null, Breite = null }).OhneVerschnittplan() with
        {
            Artikel = null,
            Endstaerke = null,
            TeileJeZuschnitt = 1,
            PreisEuro = jeKg ? p.PreisEuro : null,
            Preisstand = jeKg ? p.Preisstand : null,
            Preisherkunft = jeKg ? p.Preisherkunft : Preisherkunft.Manuell,
            Preisnachweis = jeKg ? p.Preisnachweis : null,
            Preisstichtag = jeKg ? p.Preisstichtag : null,
            KgJeZuschnitt = null,
            Gewichtsweg = null,
        };
    }

    /// <summary>Maße auf die Felder der Form; null, wenn die Zuordnung geraten wäre.</summary>
    private static Materialposition? Zugeordnet(Materialposition p, IReadOnlyList<decimal> masse, bool rund)
    {
        var leer = p with { Mass1 = null, Mass2 = null, Mass3 = null, Laenge = null, Breite = null };
        if (rund)
        {
            // Ø60 × 40 × 20 kann Bohrung oder Absatz meinen; das Rohr braucht die Wanddicke, die nirgends steht.
            return masse.Count == 2 && p.Form is not "Rohr" ? leer with { Form = "StangeRund", Mass1 = masse[0], Laenge = masse[1] } : null;
        }
        if (masse.Count != 3)
        {
            return null;
        }
        var nachGroesse = masse.OrderDescending().ToList();
        return p.Form switch
        {
            "Platte" or "Blech" => leer with { Mass1 = nachGroesse[2], Laenge = nachGroesse[0], Breite = nachGroesse[1] },
            "Flach" or "StangeVierkant" => leer with { Mass1 = nachGroesse[1], Mass2 = nachGroesse[2], Laenge = nachGroesse[0] },
            _ => null,
        };
    }
}
