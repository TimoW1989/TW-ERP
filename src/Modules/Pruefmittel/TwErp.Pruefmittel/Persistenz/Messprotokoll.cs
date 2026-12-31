using System.Globalization;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Messprotokoll eines Vorgangs: Beginn aus dem Plan, Urteile aus den Messwerten, Hinweise und was noch fehlt.</summary>
internal static class Messprotokoll
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Warum sich mit diesem Prüfmittel kein Protokoll beginnen lässt; lieber jetzt als nach dem Messen.</summary>
    public static string? Einwand(PruefmittelEintrag p) =>
        p.Status == Pruefmittelstatus.Ausgemustert ? "Das Prüfmittel ist ausgemustert."
        : p.Klasse == Pruefmittelklasse.Hilfsmittel ? "Ein Hilfsmittel wird nicht kalibriert."
        : p.Messpunkte.Count == 0 ? "Für dieses Prüfmittel sind noch keine Messpunkte eingetragen. Das geht in PM02 beim Kalibrierplan."
        : p.IntervallMonate is null ? "Am Prüfmittel fehlt das Intervall, sonst gibt es keine nächste Fälligkeit. Das geht in PM02."
        // Umgezogenes und Geändertes kann Punkte ohne Grenze haben, wenn die Fehlergrenze nachträglich leer geworden ist.
        : p.Messpunkte.Any(m => Kalibrierplan.Grenze(new(m.Soll, m.Grenze), p.Fehlergrenze) is not > 0m) ? "Nicht jeder Messpunkt hat eine Grenze. Das geht in PM02 beim Kalibrierplan."
        : null;

    /// <summary>Muss es zum Labor, geht im Haus nur eine Zwischenprüfung: Sie verschiebt die Frist nicht und hebt keine Sperre auf.</summary>
    public static bool NurZwischenpruefung(PruefmittelEintrag p) => p.Weg is Kalibrierweg.Extern or Kalibrierweg.ExternAkkreditiert;

    /// <summary>Nur wo der Plan nichts anderes verlangt, ersetzt die Zwischenprüfung die Kalibrierung.</summary>
    public static Kalibrierweg Weg(PruefmittelEintrag p) => p.Weg == Kalibrierweg.NurZwischenpruefung ? p.Weg : Kalibrierweg.Intern;

    /// <summary>Kopiert den Plan in den Vorgang. Spätere Änderungen am Prüfmittel berühren das Protokoll nicht mehr.</summary>
    public static KalibriervorgangEintrag Beginnen(PruefmittelEintrag p, Kalibrierart art, string nummer, string wer, DateTimeOffset jetzt, DateOnly heute)
    {
        var v = new KalibriervorgangEintrag
        {
            Id = Guid.CreateVersion7(),
            PruefmittelId = p.Id,
            Nummer = nummer,
            Status = Vorgangsstatus.InArbeit,
            Art = NurZwischenpruefung(p) ? Kalibrierart.Zwischenpruefung : art,
            Weg = Weg(p),
            Datum = heute,
            Pruefer = wer[..Math.Min(wer.Length, Pruefmittelregeln.TextMaxLaenge)],
            Einheit = p.Einheit,
            MitProtokoll = true,
            Regel = p.Regel,
            Messunsicherheit = p.Messunsicherheit,
            TemperaturVon = p.TemperaturVon,
            TemperaturBis = p.TemperaturBis,
            FeuchteBis = p.FeuchteBis,
            GeforderteNormale = p.GeforderteNormale,
            ErfasstVon = wer,
            ErfasstAm = jetzt,
            Version = 1,
        };
        v.Messwerte.AddRange(p.Messpunkte.OrderBy(m => m.Nr).Select(m => new MesswertEintrag { Nr = m.Nr, Text = m.Text, Soll = m.Soll, Grenze = Kalibrierplan.Grenze(new(m.Soll, m.Grenze), p.Fehlergrenze)!.Value }));
        return v;
    }

    private static Punktbewertung? Punkt(KalibriervorgangEintrag v, MesswertEintrag m, decimal? ist) => ist is { } i ? Bewertung.Punkt(m.Soll, i, m.Grenze, v.Messunsicherheit, v.Regel ?? Entscheidungsregel.Einfach) : null;

    private static List<(MesswertEintrag Messwert, Punktbewertung Bewertung)> Gemessen(KalibriervorgangEintrag v, Func<MesswertEintrag, decimal?> spalte) =>
        [.. v.Messwerte.OrderBy(m => m.Nr).Select(m => (m, Punkt(v, m, spalte(m)))).Where(x => x.Item2 is not null).Select(x => (x.m, x.Item2!))];

    public static Punkturteil? Vorgefunden(KalibriervorgangEintrag v) => Bewertung.Gesamt(Gemessen(v, m => m.Vorgefunden).Select(x => x.Bewertung.Urteil));

    public static Punkturteil? Hinterlassen(KalibriervorgangEintrag v) => v.Justiert ? Bewertung.Gesamt(Gemessen(v, m => m.Hinterlassen).Select(x => x.Bewertung.Urteil)) : null;

    /// <summary>Schreibt Urteile und größte Abweichung in den Kopf; nur mit vollständigen Messwerten.</summary>
    public static void Bewerten(KalibriervorgangEintrag v)
    {
        var vorgefunden = Vorgefunden(v)!.Value;
        v.Vorgefunden = Urteil(vorgefunden, v.Entscheidungsgrund);
        v.Hinterlassen = v.Justiert ? Urteil(Hinterlassen(v)!.Value, v.Entscheidungsgrund) : v.Vorgefunden;
        // Bei gleicher Abweichung die mit der engeren Grenze: Sie sagt mehr über das Prüfmittel.
        var (messwert, groesste) = Gemessen(v, m => m.Vorgefunden).OrderByDescending(x => Math.Abs(x.Bewertung.Abweichung)).ThenBy(x => x.Messwert.Grenze).First();
        (v.GroessteAbweichung, v.Fehlergrenze) = (groesste.Abweichung, messwert.Grenze);
    }

    private static Kalibrierurteil Urteil(Punkturteil u, string? entscheidungsgrund) =>
        u == Punkturteil.Bestanden || (u == Punkturteil.NichtEindeutig && entscheidungsgrund is not null) ? Kalibrierurteil.Bestanden : Kalibrierurteil.NichtBestanden;

    /// <summary>Gibt es etwas zu entscheiden? Sonst wäre eine Begründung gegenstandslos.</summary>
    public static bool NichtEindeutig(KalibriervorgangEintrag v) => Vorgefunden(v) == Punkturteil.NichtEindeutig || Hinterlassen(v) == Punkturteil.NichtEindeutig;

    /// <summary>Mindestens ein Messwert ist nicht bestanden. Nicht eindeutig zählt dazu: Das gilt bis zu einer Begründung als nicht bestanden.</summary>
    public static bool Durchgefallen(KalibriervorgangEintrag v) => Vorgefunden(v) > Punkturteil.Bestanden || Hinterlassen(v) > Punkturteil.Bestanden;

    /// <summary>Was vor dem Einreichen und Abschließen fehlt, je Feld der Schnittstelle.</summary>
    public static Dictionary<string, string> Fehlt(KalibriervorgangEintrag v, IReadOnlyList<Pruefmitteltyp> typen)
    {
        var f = new Dictionary<string, string>();
        var gefordert = Gefordert(v, typen).Where(n => !n.Vorhanden).Select(n => n.Bezeichnung).ToList();
        if (gefordert.Count > 0)
        {
            f["normale"] = $"Es fehlt ein Normal: {string.Join(", ", gefordert)}.";
        }
        else if (v.Normale.Count == 0)
        {
            f["normale"] = "Es fehlt das Normal, gegen das gemessen worden ist.";
        }
        if (v.Temperatur is null && (v.TemperaturVon ?? v.TemperaturBis) is not null)
        {
            f["temperatur"] = "Es fehlt die Temperatur.";
        }
        if (v is { Regel: Entscheidungsregel.Schutzband, Messunsicherheit: null })
        {
            f["messunsicherheit"] = "Es fehlt die Messunsicherheit; das Schutzband rechnet mit ihr.";
        }
        if (v.Pruefer is null)
        {
            f["pruefer"] = "Es fehlt, wer gemessen hat.";
        }
        if (Offen(v, m => m.Vorgefunden) is { } vorgefunden)
        {
            f["werte"] = $"Noch zu messen: {vorgefunden}.";
        }
        else if (v.Justiert && Offen(v, m => m.Hinterlassen) is { } hinterlassen)
        {
            f["werte"] = $"Nach dem Justieren noch zu messen: {hinterlassen}.";
        }
        return f;
    }

    private static string? Offen(KalibriervorgangEintrag v, Func<MesswertEintrag, decimal?> spalte)
    {
        const int Genannt = 5;
        var offen = v.Messwerte.OrderBy(m => m.Nr).Where(m => spalte(m) is null).Select(m => m.Nr).ToList();
        return offen.Count == 0 ? null : $"Messpunkt {string.Join(", ", offen.Take(Genannt))}{(offen.Count > Genannt ? $" und {offen.Count - Genannt} weitere" : "")}";
    }

    private static List<Normaltypzeile> Gefordert(KalibriervorgangEintrag v, IReadOnlyList<Pruefmitteltyp> typen) =>
        [.. Normalliste.Lies(v.GeforderteNormale).Select(s => new Normaltypzeile(s, typen.FirstOrDefault(t => t.Schluessel == s)?.Bezeichnung ?? s, v.Normale.Exists(n => n.Typ == s)))];

    private static List<string> Hinweise(KalibriervorgangEintrag v)
    {
        List<string> h = [];
        if (v.Temperatur < v.TemperaturVon || v.Temperatur > v.TemperaturBis)
        {
            h.Add($"Die Temperatur {Zahl(v.Temperatur)} °C liegt außerhalb der Vorgabe ({Spanne(v.TemperaturVon, v.TemperaturBis)} °C). Besser erst temperieren.");
        }
        if (v.Feuchte > v.FeuchteBis)
        {
            h.Add($"Die Luftfeuchte {Zahl(v.Feuchte)} % liegt über der Vorgabe von {Zahl(v.FeuchteBis)} %.");
        }
        if (v.Regel != Entscheidungsregel.Schutzband)
        {
            var engste = v.Messwerte.Min(m => (decimal?)m.Grenze);
            if (v.Messunsicherheit is not { } u)
            {
                h.Add("Ohne Messunsicherheit ist nicht geprüft, ob das Normal genau genug ist.");
            }
            else if (engste is { } g && Bewertung.NormalZuUngenau(u, g))
            {
                h.Add($"Normal zu ungenau: Die Messunsicherheit {Zahl(u)} {v.Einheit} ist größer als ein Drittel der Grenze {Zahl(g)} {v.Einheit}.");
            }
        }
        var genau = Gemessen(v, m => v.Justiert ? m.Hinterlassen : m.Vorgefunden).Where(x => x.Bewertung.GrenzeErreicht).Select(x => x.Messwert.Nr).ToList();
        if (genau.Count > 0)
        {
            h.Add($"Grenze genau erreicht bei Messpunkt {string.Join(", ", genau)}.");
        }
        return h;
    }

    private static string Zahl(decimal? wert) => wert?.ToString("0.###############", De) ?? "";

    private static string Spanne(decimal? von, decimal? bis) => von is null ? $"bis {Zahl(bis)}" : bis is null ? $"ab {Zahl(von)}" : $"{Zahl(von)} bis {Zahl(bis)}";

    /// <param name="hindernisse">Normale, die inzwischen nicht mehr brauchbar sind.</param>
    public static Protokollausgabe Ausgabe(KalibriervorgangEintrag v, IReadOnlyList<Pruefmitteltyp> typen, IReadOnlyDictionary<string, string> hindernisse)
    {
        Wertzeile? Wert(MesswertEintrag m, decimal? ist) => Punkt(v, m, ist) is { } b ? new(ist!.Value, b.Abweichung, b.Auslastung, b.Urteil, Bewertung.WohlVertippt(b)) : null;
        return new(v.Regel ?? Entscheidungsregel.Einfach, v.Messunsicherheit, v.Temperatur, v.TemperaturVon, v.TemperaturBis, v.Feuchte, v.FeuchteBis, v.Justiert, v.Entscheidungsgrund,
            [.. v.Normale.OrderBy(n => n.Nummer, StringComparer.Ordinal).Select(n => new Normalzeile(n.Nummer, n.Bezeichnung, n.Seriennummer, n.Kalibrierung, n.Zeugnisnummer, n.Labor, n.KalibriertAm, n.GueltigBis, hindernisse.GetValueOrDefault(n.Nummer)))],
            Gefordert(v, typen), [.. v.Messwerte.OrderBy(m => m.Nr).Select(m => new Messzeile(m.Nr, m.Text, m.Soll, m.Grenze, Wert(m, m.Vorgefunden), v.Justiert ? Wert(m, m.Hinterlassen) : null))],
            Vorgefunden(v), Hinterlassen(v), Hinweise(v), v.Status is Vorgangsstatus.InArbeit or Vorgangsstatus.Erfasst ? [.. Fehlt(v, typen).Values] : []);
    }
}
