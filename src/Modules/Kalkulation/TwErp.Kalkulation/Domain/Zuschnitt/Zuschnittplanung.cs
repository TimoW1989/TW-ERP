using System.Globalization;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Domain.Zuschnitt;

/// <summary>
/// Vergleicht die Wege für einen Bedarf an Zuschnitten (Konzept Verschnittplan): bestimmt Plattendicke, Fuge und bei Fertigteilen das Rohmaß, lässt je Format den
/// Rechenkern des Moduls Material rechnen und empfiehlt nach fester Rangfolge. Kennt keine Preise.
/// </summary>
public static class Zuschnittplanung
{
    public const int ZeilenHoechstens = 30;
    public const int FormateHoechstens = 10;
    public const int TeileJeZuschnittHoechstens = 100;

    /// <summary>So viele Anordnungen je Zeile werden verglichen, die gedrungensten zuerst; lange schmale Streifen lohnen selten.</summary>
    private const int AnordnungenHoechstens = 6;

    /// <summary>Geschätzter größter Span, solange die Hobelmaschine keinen nennt.</summary>
    public const decimal SpanRichtwertMm = 1.0m;

    /// <summary>Weniger Luft als das ist beim Sägen Glückssache: In dieser Größe schwankt schon das Plattenmaß.</summary>
    private const decimal KnappMm = 2m;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <returns>Den Plan oder Feldfehler (<c>zeilen[0].laengeMm</c>, <c>dickeMm</c> …).</returns>
    public static (Zuschnittplan? Plan, IReadOnlyDictionary<string, string> Fehler) Planen(Zuschnittanforderung a, Zuschnittstamm stamm, IVerschnittrechner rechner, IHalbzeugrechner? gewichte = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(stamm);
        ArgumentNullException.ThrowIfNull(rechner);
        var fehler = new Dictionary<string, string>();
        var zeilen = a.Zeilen ?? [];
        PruefeZeilen(a, zeilen, stamm.Vorgaben, fehler);
        var formate = a.Formate ?? [];
        if (formate.Count > FormateHoechstens)
        {
            fehler["formate"] = $"Höchstens {FormateHoechstens} Formate von Hand.";
        }
        for (var i = 0; i < formate.Count; i++)
        {
            Pflicht(fehler, $"formate[{i}].laengeMm", formate[i].LaengeMm);
            Pflicht(fehler, $"formate[{i}].breiteMm", formate[i].BreiteMm);
        }
        var wahl = Dicke(a, stamm, fehler);
        if (fehler.Count > 0 || wahl is null)
        {
            return (null, fehler);
        }

        var (dicke, dickentext) = wahl.Value;
        var (fuge, herkunft) = Fuge(a.FugeMm, dicke, stamm.Vorgaben);
        var kandidaten = Kandidaten(stamm, dicke, a, formate);
        if (kandidaten.Count == 0)
        {
            fehler["formate"] = a.Werkstoff is null
                ? "Einen Werkstoff wählen oder ein Format von Hand eingeben."
                : $"Zu dieser Auswahl gibt es keine Lagerplatte in {Zahl(dicke)} mm. Ein Format von Hand eingeben oder eine andere Plattendicke wählen.";
            return (null, fehler);
        }

        Verschnittauftrag Auftrag(IReadOnlyList<Rohzuschnitt> teile, Kandidat k, decimal f) => new(
            [.. teile.Select(t => new Verschnittteil(t.Zeile.ToString(CultureInfo.InvariantCulture), t.LaengeMm, t.BreiteMm, t.Stueck, t.Drehen))],
            new Verschnittplatte(k.Laenge, k.Breite, k.Rand, k.Anzahl), f, stamm.Vorgaben.RestKurzMm, stamm.Vorgaben.RestLangMm, stamm.Saege?.Grenzen);

        // Fehler des Rechenkerns gehören ans Feld der Eingabe, bevor irgendetwas gerechnet wird.
        var probe = Rohmasse(a, zeilen, stamm.Vorgaben, _ => 0);
        foreach (var (k, i) in kandidaten.Select((k, i) => (k, i)))
        {
            foreach (var (feld, meldung) in rechner.Pruefen(Auftrag(probe, k, fuge)))
            {
                var ziel = feld.StartsWith("teile[", StringComparison.Ordinal) ? "zeilen[" + feld[6..]
                    : feld.StartsWith("platte.", StringComparison.Ordinal) ? k.VonHand ? $"formate[{k.Handzeile}].{feld[7..]}" : "werkstoff"
                    : feld == "teile" ? "zeilen" : feld;
                fehler.TryAdd(ziel, meldung);
            }
        }
        if (fehler.Count > 0)
        {
            return (null, fehler);
        }

        var teile = Rohmasse(a, zeilen, stamm.Vorgaben, varianten => BesteAnordnung(varianten, kandidaten, k => t => rechner.Rechnen(Auftrag([t], k, fuge), ct)));
        var andere = AndereFuge(fuge, stamm.Vorgaben);
        var wege = kandidaten.AsParallel().AsOrdered().WithDegreeOfParallelism(4).WithCancellation(ct).Select(k =>
        {
            var masse = Masse(gewichte, stamm.DichteGcm3, dicke, k);
            var e = Maschinengrenze(stamm.Saege, dicke, masse) is { } grund
                ? new Verschnittergebnis(grund, [], 0, 0, false, teile.Sum(t => t.Stueck), 0, new(0m, 0m, 0m, 0m, 0m), null)
                : rechner.Rechnen(Auftrag(teile, k, fuge), ct);
            var mitAnderer = e.Hindernis is null && andere is { } f ? rechner.Rechnen(Auftrag(teile, k, f), ct) : null;
            return new Zuschnittweg($"{Zahl(k.Laenge)} × {Zahl(k.Breite)}", k.VonHand, k.Laenge, k.Breite, k.Rand, k.Anzahl, k.Artikel, false, e,
                Prozent(e.Flaechen.Teile, e.Flaechen.Einsatz), Prozent(e.Flaechen.Abfall, e.Flaechen.Teile), Prozent(e.Flaechen.Abfall, e.Flaechen.Teile, 2), masse,
                e.Hindernis is null ? [.. Meldungen(e, mitAnderer, fuge, andere, k, kandidaten)] : []);
        }).ToList();
        var geordnet = wege.Select((w, i) => (w, i)).OrderBy(x => Rang(x.w, x.i)).Select(x => x.w).ToList();
        if (geordnet[0].Ergebnis is { Hindernis: null, Fehlmenge: 0 })
        {
            geordnet[0] = geordnet[0] with { Empfohlen = true };
        }
        return (new Zuschnittplan(dicke, dickentext, Hobeln(a.DickeMm!.Value, dicke, stamm.HobelSpanMm), fuge, herkunft, teile, geordnet, Hinweise(a, stamm)), fehler);
    }

    private sealed record Kandidat(decimal Laenge, decimal Breite, decimal Rand, int? Anzahl, bool VonHand, int Handzeile, IReadOnlyList<Plattenangebot> Artikel);

    private static void PruefeZeilen(Zuschnittanforderung a, IReadOnlyList<Zuschnittzeile> zeilen, Zuschnittvorgaben vorgaben, Dictionary<string, string> fehler)
    {
        if (zeilen.Count is 0 or > ZeilenHoechstens)
        {
            fehler["zeilen"] = zeilen.Count == 0 ? "Mindestens ein Maß mit Menge eingeben." : $"Höchstens {ZeilenHoechstens} Zeilen.";
        }
        var fertigteil = a.Nutzung == Zuschnittnutzung.Fertigteil;
        for (var i = 0; i < zeilen.Count; i++)
        {
            var z = zeilen[i];
            Pflicht(fehler, $"zeilen[{i}].laengeMm", z.LaengeMm);
            Pflicht(fehler, $"zeilen[{i}].breiteMm", z.BreiteMm);
            if (z.Menge is null or < 1 or > 100_000)
            {
                fehler[$"zeilen[{i}].menge"] = z.Menge is null ? "Bitte ausfüllen." : "Menge: 1 bis 100.000 Stück.";
            }
            if (fertigteil && z.TeileJeZuschnitt is < 1 or > TeileJeZuschnittHoechstens)
            {
                fehler[$"zeilen[{i}].teileJeZuschnitt"] = $"1 bis {TeileJeZuschnittHoechstens} Teile je Zuschnitt.";
            }
        }
        if (!fertigteil)
        {
            return;
        }
        Mass(fehler, "aufmassMm", a.AufmassMm ?? vorgaben.AufmassMm, "Das Aufmaß je Seite fehlt; eine Vorgabe lässt sich in OMB2 hinterlegen.", 0m, 100m);
        if (zeilen.Any(z => z.TeileJeZuschnitt > 1))
        {
            Mass(fehler, "teileabstandMm", a.TeileabstandMm ?? vorgaben.TeileabstandMm, "Der Abstand zwischen den Teilen fehlt (Fräser oder Sägeblatt).", 0m, 200m);
        }
    }

    private static void Pflicht(Dictionary<string, string> fehler, string feld, decimal? wert)
    {
        if (wert is null or <= 0m)
        {
            fehler[feld] = wert is null ? "Bitte ausfüllen." : "Größer als 0 mm.";
        }
    }

    private static void Mass(Dictionary<string, string> fehler, string feld, decimal? wert, string fehlt, decimal min, decimal max)
    {
        if (wert is null)
        {
            fehler[feld] = fehlt;
        }
        else if (wert < min || wert > max || decimal.Round(wert.Value, 1) != wert)
        {
            fehler[feld] = $"{Zahl(min)} bis {Zahl(max)} mm, höchstens eine Nachkommastelle.";
        }
    }

    /// <summary>
    /// Plattendicke: Gibt es eine gehobelte Platte in der Endstärke, wird nicht gehobelt. Sonst die dünnste Platte ab Endstärke + Mindestzugabe, denn gehobelt
    /// werden immer beide Seiten. Eine pressblanke Platte erreicht ihre Nenndicke nur gehobelt und zählt deshalb nicht als fertige Dicke.
    /// </summary>
    private static (decimal Dicke, string Text)? Dicke(Zuschnittanforderung a, Zuschnittstamm stamm, Dictionary<string, string> fehler)
    {
        if (a.DickeMm is null or <= 0m or > 1000m)
        {
            fehler["dickeMm"] = a.DickeMm is null ? "Bitte ausfüllen." : "Dicke: über 0 bis 1.000 mm.";
            return null;
        }
        var d = a.DickeMm.Value;
        var zugabe = stamm.Vorgaben.HobelzugabeMm;
        if (a.PlattendickeMm is { } hand)
        {
            if (hand > 1000m || hand < d)
            {
                fehler["plattendickeMm"] = hand < d ? $"Die Platte ist dünner als die Endstärke ({Zahl(d)} mm)." : "Höchstens 1.000 mm.";
                return null;
            }
            if ((a.Hobeln || hand > d) && hand < d + zugabe)
            {
                fehler["plattendickeMm"] = $"Beide Seiten hobeln braucht mindestens {Zahl(d + zugabe)} mm ({Zahl(d)} + {Zahl(zugabe)} mm Zugabe).";
                return null;
            }
            return (hand, "von Hand gewählt");
        }
        var platten = Passende(stamm.Platten, a).ToList();
        if (!a.Hobeln && platten.Any(p => p.DickeMm == d && p.Oberflaeche != "Pressblank"))
        {
            return (d, "Platte in Endstärke, ohne Hobeln");
        }
        var dicker = platten.Where(p => p.DickeMm >= d + zugabe).Select(p => (decimal?)p.DickeMm).Min();
        if (dicker is { } x)
        {
            return (x, a.Hobeln
                ? $"dünnste Lagerplatte ab {Zahl(d + zugabe)} mm ({Zahl(d)} + {Zahl(zugabe)} mm Hobelzugabe)"
                : $"keine Platte in {Zahl(d)} mm; dünnste ab {Zahl(d + zugabe)} mm wird gehobelt");
        }
        return a.Hobeln ? (d + zugabe, $"{Zahl(d)} + {Zahl(zugabe)} mm Hobelzugabe") : (d, "Endstärke, ohne Hobeln");
    }

    private static IEnumerable<Plattenangebot> Passende(IReadOnlyList<Plattenangebot> platten, Zuschnittanforderung a) => platten.Where(p =>
        (string.IsNullOrWhiteSpace(a.Sorte) || string.Equals(p.Sorte, a.Sorte, StringComparison.OrdinalIgnoreCase))
        && (string.IsNullOrWhiteSpace(a.Farbe) || string.Equals(p.Farbe, a.Farbe, StringComparison.OrdinalIgnoreCase)));

    private static List<Kandidat> Kandidaten(Zuschnittstamm stamm, decimal dicke, Zuschnittanforderung a, IReadOnlyList<Handformat> formate)
    {
        var lager = Passende(stamm.Platten, a).Where(p => p.DickeMm == dicke)
            .GroupBy(p => (Math.Max(p.LaengeMm, p.BreiteMm), Math.Min(p.LaengeMm, p.BreiteMm)))
            .OrderBy(g => g.Key.Item1 * g.Key.Item2).ThenBy(g => g.Key.Item1)
            .Select(g => new Kandidat(g.Key.Item1, g.Key.Item2, stamm.Vorgaben.BesaeumrandMm, null, false, 0, [.. g.OrderBy(p => p.Artikel, StringComparer.Ordinal)]));
        // Reststücke (begrenzte Zahl) vor beliebig vielen Formaten; das Lager wächst sonst mit Resten zu.
        var hand = formate.Select((f, i) => new Kandidat(f.LaengeMm!.Value, f.BreiteMm!.Value, f.BesaeumrandMm ?? stamm.Vorgaben.BesaeumrandMm, f.Anzahl, true, i, []));
        return [.. hand.Where(h => h.Anzahl is not null), .. lager, .. hand.Where(h => h.Anzahl is null)];
    }

    /// <summary>Fuge nach Dicke beim Sägen; feste Fuge vor Staffel, Eingabe von Hand vor beidem.</summary>
    public static (decimal FugeMm, Fugenherkunft Herkunft) Fuge(decimal? vonHand, decimal dickeMm, Zuschnittvorgaben v)
    {
        ArgumentNullException.ThrowIfNull(v);
        return vonHand is { } h ? (h, Fugenherkunft.VonHand)
            : v.FesteFugeMm is { } fest ? (fest, Fugenherkunft.FesteFuge)
            : (dickeMm <= v.FugeGrenzdickeMm ? v.FugeMm : v.FugeDickMm, Fugenherkunft.Staffel);
    }

    /// <summary>Die Fuge der Staffel, mit der gerade nicht gerechnet wird; die breitere zuerst, weil sie Plätze kostet.</summary>
    private static decimal? AndereFuge(decimal fuge, Zuschnittvorgaben v) =>
        new[] { Math.Max(v.FugeMm, v.FugeDickMm), Math.Min(v.FugeMm, v.FugeDickMm) }.Where(f => f != fuge).Select(f => (decimal?)f).FirstOrDefault();

    /// <summary>
    /// Rohmaße: beim Zuschnitt das Maß selbst; beim Fertigteil <c>Teile × Maß + (Teile − 1) × Abstand + 2 × Aufmaß</c> je Richtung. Mehrere Teile je Zuschnitt
    /// lassen sich verschieden anordnen; <paramref name="wahl"/> bekommt alle Anordnungen und nennt die beste.
    /// </summary>
    private static List<Rohzuschnitt> Rohmasse(Zuschnittanforderung a, IReadOnlyList<Zuschnittzeile> zeilen, Zuschnittvorgaben v, Func<IReadOnlyList<Rohzuschnitt>, int> wahl)
    {
        var ergebnis = new List<Rohzuschnitt>();
        for (var i = 0; i < zeilen.Count; i++)
        {
            var (l, b, menge) = (zeilen[i].LaengeMm!.Value, zeilen[i].BreiteMm!.Value, zeilen[i].Menge!.Value);
            if (a.Nutzung == Zuschnittnutzung.Zuschnitt)
            {
                ergebnis.Add(new(i + 1, l, b, menge, zeilen[i].Drehen, null, 0));
                continue;
            }
            var n = zeilen[i].TeileJeZuschnitt ?? 1;
            var aufmass = (a.AufmassMm ?? v.AufmassMm)!.Value;
            var abstand = n > 1 ? (a.TeileabstandMm ?? v.TeileabstandMm)!.Value : 0m;
            var stueck = ((menge - 1) / n) + 1;
            var varianten = Enumerable.Range(1, n).Where(x => n % x == 0).Select(x => (X: x, Y: n / x))
                .Select(x => new Rohzuschnitt(i + 1, (x.X * l) + ((x.X - 1) * abstand) + (2 * aufmass), (x.Y * b) + ((x.Y - 1) * abstand) + (2 * aufmass), stueck, zeilen[i].Drehen,
                    n == 1 ? null : $"{x.X} × {x.Y}", (stueck * n) - menge))
                .OrderBy(x => Math.Max(x.LaengeMm, x.BreiteMm)).ThenBy(x => x.LaengeMm).Take(AnordnungenHoechstens).ToList();
            ergebnis.Add(varianten.Count == 1 ? varianten[0] : varianten[wahl(varianten)]);
        }
        return ergebnis;
    }

    /// <summary>Die Anordnung, die auf ihrem besten Format am wenigsten Platte verbraucht (Einsatz ohne verwertbaren Rest); bei Gleichstand die gedrungenste.</summary>
    private static int BesteAnordnung(IReadOnlyList<Rohzuschnitt> varianten, List<Kandidat> kandidaten, Func<Kandidat, Func<Rohzuschnitt, Verschnittergebnis>> rechnen)
    {
        var beste = 0;
        (bool Unvollstaendig, decimal Verbrauch) besterWert = (true, decimal.MaxValue);
        for (var i = 0; i < varianten.Count; i++)
        {
            foreach (var k in kandidaten)
            {
                var e = rechnen(k)(varianten[i]);
                var wert = (e.Hindernis is not null || e.Fehlmenge > 0, e.Hindernis is not null ? decimal.MaxValue : e.Flaechen.Einsatz - e.Flaechen.Reste);
                if (wert.CompareTo(besterWert) < 0)
                {
                    (beste, besterWert) = (i, wert);
                }
            }
        }
        return beste;
    }

    private static Hobelangabe? Hobeln(decimal endstaerke, decimal platte, decimal? span)
    {
        var zugabe = platte - endstaerke;
        if (zugabe <= 0m)
        {
            return null;
        }
        var s = span ?? SpanRichtwertMm;
        return new(zugabe, zugabe / 2m, (int)decimal.Ceiling(zugabe / 2m / s), s, span is null);
    }

    private static decimal? Masse(IHalbzeugrechner? rechner, decimal dichte, decimal dicke, Kandidat k) =>
        rechner is not null && dichte > 0m && rechner.Zuschnitt("Platte", new Artikelmasse(Mass1: dicke, Laenge: k.Laenge, Breite: k.Breite), dichte) is { Fehler.Count: 0 } m ? m.Kg : null;

    private static string? Maschinengrenze(Saegeangabe? saege, decimal dicke, decimal? masse) =>
        saege?.SchnitthoeheMm is { } h && dicke > h ? $"{Zahl(dicke)} mm dick, die Säge {saege.Nummer} schneidet höchstens {Zahl(h)} mm."
        : saege?.PlattenmasseKg is { } kg && masse > kg ? $"Die Platte wiegt {Zahl(decimal.Round(masse.Value, 1))} kg, die Säge {saege.Nummer} trägt höchstens {Zahl(kg)} kg."
        : null;

    private static IEnumerable<string> Meldungen(Verschnittergebnis e, Verschnittergebnis? andere, decimal fuge, decimal? andereFuge, Kandidat k, List<Kandidat> kandidaten)
    {
        if (andere is not null)
        {
            var stueck = (Hier: e.JePlatte?.Hoechstens, Dort: andere.Hindernis is null ? andere.JePlatte?.Hoechstens : 0);
            var dort = $"Mit {Zahl(andereFuge!.Value)} mm statt {Zahl(fuge)} mm Fuge";
            if (andere.Hindernis is not null)
            {
                yield return $"{dort} geht es aus dieser Platte nicht.";
            }
            else if (stueck.Hier != stueck.Dort || andere.Platten != e.Platten || andere.Fehlmenge != e.Fehlmenge)
            {
                List<string> teile = [];
                if (stueck.Hier != stueck.Dort)
                {
                    teile.Add($"{Zahl(stueck.Dort ?? 0)} statt {Zahl(stueck.Hier ?? 0)} Stück je Platte");
                }
                if (andere.Platten != e.Platten)
                {
                    teile.Add($"{Zahl(andere.Platten)} statt {Zahl(e.Platten)} Platten");
                }
                if (andere.Fehlmenge != e.Fehlmenge)
                {
                    teile.Add($"{Zahl(andere.Fehlmenge)} statt {Zahl(e.Fehlmenge)} Stück fehlen");
                }
                yield return $"{dort}: {string.Join(", ", teile)}.";
            }
        }
        var laenge = e.Plaene.Min(p => p.LuftLaengeMm);
        var breite = e.Plaene.Min(p => p.LuftBreiteMm);
        foreach (var (name, luft) in new[] { ("Länge", laenge), ("Breite", breite) })
        {
            if (luft < KnappMm)
            {
                yield return $"Passt nur ganz genau: In der {name} bleiben {Zahl(luft)} mm Luft. Ist die Platte kleiner oder die Fuge breiter, geht der Plan nicht auf.";
            }
        }
        var lager = kandidaten.Where(x => !x.VonHand).Where(x => k.VonHand).Select(x => (x.Laenge, x.Breite)).ToList();
        foreach (var (l, b) in lager)
        {
            var mal = e.Plaene.Sum(p => p.Anzahl * p.Reste.Count(r => Math.Max(r.Laenge, r.Breite) >= l && Math.Min(r.Laenge, r.Breite) >= b));
            if (mal > 0)
            {
                yield return $"Im Rest steckt {(mal == 1 ? "eine Lagerplatte" : $"{mal}-mal eine Lagerplatte")} {Zahl(l)} × {Zahl(b)}.";
            }
        }
    }

    /// <summary>
    /// Rangfolge: alles gedeckt; kleinster Abfall in ganzen Prozent der Zuschnittfläche (so entscheidet nicht die Größe der Platte); kleinste eingesetzte Fläche;
    /// wenigste Schnitte; dann die Reihenfolge der Kandidaten.
    /// </summary>
    private static (bool, int, decimal, decimal, int, int) Rang(Zuschnittweg w, int stelle)
    {
        var e = w.Ergebnis;
        return e.Hindernis is not null ? (true, int.MaxValue, 0m, 0m, 0, stelle)
            : (false, e.Fehlmenge, decimal.Round(w.AbfallProzent, 0, MidpointRounding.AwayFromZero), e.Flaechen.Einsatz, e.Schnitte, stelle);
    }

    private static List<string> Hinweise(Zuschnittanforderung a, Zuschnittstamm stamm)
    {
        var liste = new List<string>();
        if (stamm.Saege is null)
        {
            liste.Add("Ohne Säge gerechnet: Ihre Grenzen sind nicht geprüft, geplant wird mit höchstens drei Schnittstufen.");
        }
        else if (!stamm.Saege.Gepflegt)
        {
            liste.Add($"Die Grenzen der Säge {stamm.Saege.Nummer} sind nicht gepflegt (CR02); geplant wird mit höchstens drei Schnittstufen.");
        }
        if (Passende(stamm.Platten, a).Select(p => (p.Sorte, p.Farbe)).Distinct().Count() > 1)
        {
            liste.Add("Sorte und Farbe sind offen: Verglichen werden die Formate aller Platten dieses Werkstoffs.");
        }
        return liste;
    }

    private static decimal Prozent(decimal teil, decimal ganzes, int stellen = 1) => ganzes == 0m ? 0m : decimal.Round(teil / ganzes * 100m, stellen, MidpointRounding.AwayFromZero);

    private static string Zahl(decimal wert) => wert.ToString("#,##0.##", Deutsch);
}
