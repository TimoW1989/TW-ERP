using System.Globalization;
using TwErp.Kernel.Mengen;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Ressourcen.Domain;

/// <summary>Energiepreis ab einem Stichtag: Kernel-<see cref="Preis"/> (Betrag je Preismenge in einer Energieeinheit).</summary>
public sealed record Energiepreisstand(Energieart Art, DateOnly GueltigAb, Preis Preis);

/// <summary>Energiebedarf einer Energieart am Arbeitsplatz; alle Leistungen in derselben Einheit der Dimension Leistung.</summary>
public sealed record Energiebedarf(Energieart Art, Menge Anschlussleistung, Menge? LeistungBetrieb, Menge? LeistungBereitschaft)
{
    /// <summary>Mittlere Leistung in Betrieb; ohne Angabe die Anschlussleistung (Obergrenze, vorsichtig).</summary>
    public Menge Betrieb => LeistungBetrieb ?? Anschlussleistung;

    /// <summary>Mittlere Leistung in Bereitschaft; ohne Angabe 0.</summary>
    public Menge Bereitschaft => LeistungBereitschaft ?? new Menge(0m, Anschlussleistung.Einheit);
}

/// <summary>Kosten einer Energieart je Stunde mit Rechenweg (Leitplanke B5); ohne Preis 0 mit Hinweis.</summary>
public sealed record Energiekostenzeile(Energieart Art, Energiepreisstand? Preis, decimal BetriebEuroJeStunde, decimal BereitschaftEuroJeStunde, string Rechenweg, string? Hinweis);

/// <summary>Summe über alle Energiearten eines Arbeitsplatzes; die Zerlegung (Zeilen) ergibt genau die Summe.</summary>
public sealed record Energiekostenergebnis(DateOnly Stichtag, IReadOnlyList<Energiekostenzeile> Zeilen, decimal BetriebEuroJeStunde, decimal BereitschaftEuroJeStunde)
{
    public IReadOnlyList<string> Hinweise => [.. Zeilen.Where(z => z.Hinweis is not null).Select(z => z.Hinweis!)];
}

/// <summary>
/// Kostenart Energie (Kern-Datenmodell Paket B2): Preisfindung am Stichtag und <c>Kosten = Leistung × Zeit × Preis</c> mit
/// Kernel-Mengen (W/kW × s/min/h → Wh, Preis je kWh über <see cref="Preis.Je"/>). Intern ungerundet (Leitplanke F8).
/// </summary>
public static class Energiekosten
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    private static readonly Menge EineStunde = new(1m, "H");

    /// <summary>Jüngster Preis der Energieart mit <c>GueltigAb ≤ stichtag</c>; vor dem ersten Eintrag null.</summary>
    public static Energiepreisstand? Gueltig(IEnumerable<Energiepreisstand> preise, Energieart art, DateOnly stichtag)
    {
        ArgumentNullException.ThrowIfNull(preise);
        return preise.Where(p => p.Art == art && p.GueltigAb <= stichtag).MaxBy(p => p.GueltigAb);
    }

    /// <summary>Energie (Wh) und Kosten (€) für eine Leistung über eine Dauer zum Preis; Fehler als Klartext.</summary>
    public static Ergebnis<(Menge Energie, decimal Euro)> Kosten(Menge leistung, Menge dauer, Preis preis)
    {
        var energie = Leistungsrechnung.Energie(leistung, dauer);
        if (!energie.Ok)
        {
            return Ergebnis.Schlecht<(Menge, decimal)>(energie.Fehler!);
        }
        if (Einheiten.Finde(preis.Einheit)?.Dimension != Dimension.Energie)
        {
            return Ergebnis.Schlecht<(Menge, decimal)>($"Der Energiepreis braucht eine Einheit der Energie (Wh, kWh), nicht „{preis.Einheit}“.");
        }
        var euro = preis.Je(energie.Wert);
        return euro.Ok ? Ergebnis.Gut((energie.Wert, euro.Wert)) : Ergebnis.Schlecht<(Menge, decimal)>(euro.Fehler!);
    }

    /// <summary>Kosten je Stunde in Betrieb und Bereitschaft je Energieart und gesamt, mit Rechenweg und „Preisstand vom …“.</summary>
    public static Energiekostenergebnis JeStunde(IEnumerable<Energiebedarf> bedarf, IEnumerable<Energiepreisstand> preise, DateOnly stichtag)
    {
        ArgumentNullException.ThrowIfNull(bedarf);
        var alle = preise.ToList();
        var zeilen = new List<Energiekostenzeile>();
        foreach (var b in bedarf.OrderBy(b => b.Art))
        {
            if (Gueltig(alle, b.Art, stichtag) is not { } stand)
            {
                zeilen.Add(new(b.Art, null, 0m, 0m, $"{b.Art}: kein Preis am {Datum(stichtag)} → 0 €/h",
                    $"Für {b.Art} gibt es am {Datum(stichtag)} noch keinen Energiepreis (OP4E); die Energie zählt 0 €/h."));
                continue;
            }
            var betrieb = Kosten(b.Betrieb, EineStunde, stand.Preis);
            var bereitschaft = Kosten(b.Bereitschaft, EineStunde, stand.Preis);
            if (!betrieb.Ok || !bereitschaft.Ok)
            {
                var fehler = betrieb.Fehler ?? bereitschaft.Fehler;
                zeilen.Add(new(b.Art, stand, 0m, 0m, $"{b.Art}: {fehler}", $"{b.Art}: {fehler}"));
                continue;
            }
            var preistext = $"{Z(stand.Preis.Betrag, 6)} € je {Z(stand.Preis.Preismenge, 3)} {Einheiten.Anzeige(stand.Preis.Einheit)}";
            var weg = $"{b.Art} (Preisstand vom {Datum(stand.GueltigAb)}, {preistext}): "
                + $"Betrieb {Teil(b.Betrieb, betrieb.Wert)}; Bereitschaft {Teil(b.Bereitschaft, bereitschaft.Wert)}"
                + (b.LeistungBetrieb is null ? " (Betrieb ohne Angabe: Anschlussleistung)" : "");
            zeilen.Add(new(b.Art, stand, betrieb.Wert.Euro, bereitschaft.Wert.Euro, weg, null));
        }
        return new(stichtag, zeilen, zeilen.Sum(z => z.BetriebEuroJeStunde), zeilen.Sum(z => z.BereitschaftEuroJeStunde));
    }

    private static string Teil(Menge leistung, (Menge Energie, decimal Euro) k)
    {
        var kwh = Einheiten.Umrechnen(k.Energie, "KWH").Wert.Wert;
        return $"{Z(leistung.Wert, 3)} {Einheiten.Anzeige(leistung.Einheit)} × 1 h = {Z(kwh, 3)} kWh → {Z(k.Euro, 4)} €/h";
    }

    private static string Datum(DateOnly d) => d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    /// <summary>Zahl deutsch mit höchstens <paramref name="stellen"/> Nachkommastellen, ohne Nullen am Ende.</summary>
    public static string Z(decimal wert, int stellen) =>
        Math.Round(wert, stellen, MidpointRounding.AwayFromZero).ToString("#,##0." + new string('#', Math.Max(stellen, 1)), De).TrimEnd(',');
}

/// <summary>Formale Regeln für Energiepreis und Energiebedarf (deutsche Meldungen am Feld).</summary>
public static class Energieregeln
{
    public const decimal MaxPreisEuro = 1_000_000m;
    public const decimal MaxLeistungKw = 100_000m;

    /// <summary>Feldfehler eines Energiepreises; Schlüssel sind die JSON-Felder der API.</summary>
    public static Dictionary<string, string> PruefePreis(string? energieart, DateOnly? gueltigAb, decimal? betrag, decimal? preismenge, string? einheit)
    {
        var fehler = new Dictionary<string, string>();
        if (!Enum.TryParse<Energieart>(energieart, ignoreCase: false, out _) || int.TryParse(energieart, out _))
        {
            fehler["energieart"] = $"Die Energieart fehlt oder ist unbekannt. Erlaubt: {string.Join(", ", Enum.GetNames<Energieart>())}.";
        }
        if (gueltigAb is null)
        {
            fehler["gueltigAb"] = "Das Datum „gültig ab“ fehlt.";
        }
        if (betrag is not ({ } b and >= 0m and <= MaxPreisEuro))
        {
            fehler["energiepreisEuro"] = $"Der Preis fehlt oder liegt nicht zwischen 0 und {Energiekosten.Z(MaxPreisEuro, 0)} €.";
        }
        if (preismenge is not ({ } m and > 0m and <= 1_000_000m))
        {
            fehler["preismenge"] = "Die Preismenge muss größer als 0 sein, z. B. 1 (je 1 kWh) oder 1.000.";
        }
        if (Einheiten.Finde(einheit)?.Dimension != Dimension.Energie)
        {
            fehler["preiseinheit"] = "Die Preiseinheit muss eine Einheit der Energie sein (kWh oder Wh).";
        }
        return fehler;
    }

    /// <summary>Feldfehler des Energiebedarfs eines Arbeitsplatzes; Schlüssel <c>energiebedarf[i].feld</c>.</summary>
    public static Dictionary<string, string> PruefeBedarf(IReadOnlyList<(string? Energieart, string? Einheit, decimal? Anschluss, decimal? Betrieb, decimal? Bereitschaft)> zeilen)
    {
        ArgumentNullException.ThrowIfNull(zeilen);
        var fehler = new Dictionary<string, string>();
        var gesehen = new HashSet<Energieart>();
        for (var i = 0; i < zeilen.Count; i++)
        {
            var (art, einheit, anschluss, betrieb, bereitschaft) = zeilen[i];
            var f = $"energiebedarf[{i}]";
            if (!Enum.TryParse<Energieart>(art, ignoreCase: false, out var a) || int.TryParse(art, out _))
            {
                fehler[$"{f}.energieart"] = $"Zeile {i + 1}: Energieart wählen ({string.Join(", ", Enum.GetNames<Energieart>())}).";
            }
            else if (!gesehen.Add(a))
            {
                fehler[$"{f}.energieart"] = $"Zeile {i + 1}: {a} steht schon in einer anderen Zeile.";
            }
            var e = Einheiten.Finde(einheit);
            if (e?.Dimension != Dimension.Leistung)
            {
                fehler[$"{f}.einheit"] = $"Zeile {i + 1}: Einheit der Leistung wählen (W oder kW).";
                continue;
            }
            var max = Einheiten.Umrechnen(new Menge(MaxLeistungKw, "KW"), e.Kennung).Wert.Wert;
            if (anschluss is not ({ } p and > 0m) || p > max)
            {
                fehler[$"{f}.anschlussleistung"] = $"Zeile {i + 1}: Die Anschlussleistung muss größer als 0 und höchstens {Energiekosten.Z(max, 0)} {e.Anzeige} sein.";
                continue;
            }
            if (betrieb is { } pb && (pb < 0m || pb > p))
            {
                fehler[$"{f}.leistungBetrieb"] = $"Zeile {i + 1}: Die mittlere Leistung in Betrieb liegt zwischen 0 und der Anschlussleistung ({Energiekosten.Z(p, 3)} {e.Anzeige}).";
            }
            if (bereitschaft is { } pr && (pr < 0m || pr > (betrieb ?? p)))
            {
                fehler[$"{f}.leistungBereitschaft"] = $"Zeile {i + 1}: Die Leistung in Bereitschaft liegt zwischen 0 und der Leistung in Betrieb.";
            }
        }
        return fehler;
    }
}
