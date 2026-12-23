using System.Globalization;
using TwErp.Partner.Contracts;

namespace TwErp.Partner.Domain;

internal enum Vorgabeeingabe
{
    /// <summary>Genau ein Wert aus der Liste.</summary>
    Wahl,

    /// <summary>Mindestens ein Wert aus der Liste, gespeichert in Listenreihenfolge mit Komma.</summary>
    Mehrfach,

    /// <summary>0 bis 100 % mit höchstens einer Nachkommastelle.</summary>
    Prozent,
}

internal sealed record Vorgabewert(string Wert, string Text);

/// <param name="Automatisch">Prüft das System die Vorgabe heute schon selbst? Sonst zeigt die Oberfläche „wirkt noch nicht automatisch“.</param>
/// <param name="Pruefpunkt">Wo sie wirkt bzw. wirken wird.</param>
internal sealed record Vorgabedefinition(Vorgabeart Art, string Bezeichnung, Vorgabeeingabe Eingabe, IReadOnlyList<Vorgabewert> Werte, bool Automatisch, string Pruefpunkt);

/// <summary>Eine Zeile, wie die Regel sie sieht.</summary>
internal sealed record Vorgabezeile(Vorgabeart Art, string Wert, string? Zusatz, int? Lieferadresse, string? Artikel, DateOnly GueltigAb, string? Quelle);

/// <summary>Katalog der Kundenvorgaben und die Auswahl der wirksamen Zeile.</summary>
internal static class Vorgaben
{
    public const string RezyklatGesperrt = "Gesperrt";
    public const string RezyklatErlaubt = "Erlaubt";
    public const int ZusatzMaxLaenge = 200;
    public const int QuelleMaxLaenge = 200;

    public static IReadOnlyList<Vorgabedefinition> Katalog { get; } =
    [
        new(Vorgabeart.Rezyklat, "Regenerat", Vorgabeeingabe.Wahl, [new(RezyklatGesperrt, "kein Regenerat"), new(RezyklatErlaubt, "Regenerat erlaubt")],
            true, "Regeneratprüfung der Charge; später auch Reservierung, Zuschnitt, Kommissionierung und Lieferschein"),
        new(Vorgabeart.Zeugnis, "Werkstoffzeugnis", Vorgabeeingabe.Wahl,
            [
                new("Keins", "kein Zeugnis"), new("W21Lieferung", "2.1 je Lieferung"), new("W22Lieferung", "2.2 je Lieferung"), new("A31Lieferung", "3.1 je Lieferung"),
                new("A31Charge", "3.1 je Charge"), new("A32Lieferung", "3.2 je Lieferung"), new("A32Charge", "3.2 je Charge"),
            ], false, "Bestellung und Lieferschein; heute Vorschlag „chargenpflichtig“ am genannten Artikel"),
        new(Vorgabeart.Verpackung, "Verpackung und Kennzeichnung", Vorgabeeingabe.Wahl,
            [new("Europalette", "Europalette"), new("Einwegpalette", "Einwegpalette"), new("Gitterbox", "Gitterbox"), new("Karton", "Karton"), new("Kundenbehaelter", "Behälter des Kunden"), new("Sonstige", "nach Text")],
            false, "Kalkulation (Hinweis) und Kommissionierung"),
        new(Vorgabeart.Ueberlieferung, "Überlieferung bis", Vorgabeeingabe.Prozent, [], false, "Auftragsposition und Lieferung"),
        new(Vorgabeart.Unterlieferung, "Unterlieferung bis", Vorgabeeingabe.Prozent, [], false, "Auftragsposition und Lieferung"),
        new(Vorgabeart.Teillieferung, "Teillieferung", Vorgabeeingabe.Wahl, [new("Erlaubt", "erlaubt"), new("Gesperrt", "nicht erlaubt")], false, "Lieferung bilden"),
        new(Vorgabeart.Erstmuster, "Erstmuster vor Serie", Vorgabeeingabe.Wahl, [new("Verlangt", "verlangt"), new("Nicht", "nicht verlangt")], false, "Erster Auftrag je Artikel und Index"),
        new(Vorgabeart.Begleitpapiere, "Begleitpapiere", Vorgabeeingabe.Mehrfach,
            [new("Pruefprotokoll", "Prüfprotokoll"), new("Messbericht", "Messbericht"), new("Konformitaet", "Konformitätserklärung")], false, "Lieferschein"),
    ];

    private static readonly Dictionary<Vorgabeart, Vorgabedefinition> NachArt = Katalog.ToDictionary(d => d.Art);

    public static Vorgabedefinition Definition(Vorgabeart art) => NachArt[art];

    /// <summary>Wert in gespeicherter Form oder Meldung. Prozent nimmt „5“, „2,5“ und „2.5“.</summary>
    public static (string? Wert, string? Fehler) Lies(Vorgabeart art, string? eingabe)
    {
        var d = Definition(art);
        var text = eingabe?.Trim() ?? "";
        if (text.Length == 0)
        {
            return (null, $"{d.Bezeichnung}: Der Wert fehlt.");
        }
        switch (d.Eingabe)
        {
            case Vorgabeeingabe.Prozent:
                return decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var p) && p is >= 0m and <= 100m && decimal.Round(p, 1) == p
                    ? (p.ToString("0.#", CultureInfo.InvariantCulture), null)
                    : (null, $"{d.Bezeichnung}: 0 bis 100 % mit höchstens einer Nachkommastelle.");
            case Vorgabeeingabe.Mehrfach:
                var gewaehlt = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
                return gewaehlt.Count > 0 && gewaehlt.All(w => d.Werte.Any(x => x.Wert == w))
                    ? (string.Join(',', d.Werte.Where(x => gewaehlt.Contains(x.Wert)).Select(x => x.Wert)), null)
                    : (null, $"{d.Bezeichnung}: Bitte aus der Liste wählen.");
            default:
                return d.Werte.Any(x => x.Wert == text) ? (text, null) : (null, $"{d.Bezeichnung}: Bitte aus der Liste wählen.");
        }
    }

    public static string Werttext(Vorgabeart art, string wert)
    {
        var d = Definition(art);
        return d.Eingabe == Vorgabeeingabe.Prozent
            ? wert.Replace('.', ',') + " %"
            : string.Join(", ", wert.Split(',').Select(w => d.Werte.FirstOrDefault(x => x.Wert == w)?.Text ?? w));
    }

    public static Vorgabegeltung Geltung(Vorgabezeile z) =>
        z.Artikel is not null ? Vorgabegeltung.Artikel : z.Lieferadresse is not null ? Vorgabegeltung.Lieferadresse : Vorgabegeltung.Kunde;

    /// <summary>
    /// Die wirksame Zeile je Art: erst passt sie zu Adresse, Artikel und Tag, dann gewinnt die engere Geltung, zuletzt das jüngere
    /// „gültig ab“. Eine Zeile gilt für den Kunden, für eine Lieferadresse oder für einen Artikel, nie für zwei davon.
    /// </summary>
    public static IReadOnlyList<Vorgabezeile> Wirksam(IEnumerable<Vorgabezeile> zeilen, int? lieferadresse, string? artikel, DateOnly stichtag) =>
    [
        .. zeilen
            .Where(z => z.GueltigAb <= stichtag && (z.Artikel is null || z.Artikel == artikel) && (z.Lieferadresse is null || z.Lieferadresse == lieferadresse))
            .GroupBy(z => z.Art)
            .OrderBy(g => g.Key)
            .Select(g => g.OrderByDescending(Geltung).ThenByDescending(z => z.GueltigAb).First()),
    ];

    /// <summary>
    /// Lieferadressen, für die beim Rezyklat etwas Strengeres gilt als gefunden, wenn der Aufrufer keine Adresse genannt hat: sonst ginge
    /// die Sperre einer Adresse unbemerkt verloren.
    /// </summary>
    public static IReadOnlyList<int> StrengereAdressen(IReadOnlyCollection<Vorgabezeile> zeilen, string? artikel, DateOnly stichtag)
    {
        bool Gesperrt(int? adresse) => Wirksam(zeilen, adresse, artikel, stichtag).Any(z => z is { Art: Vorgabeart.Rezyklat, Wert: RezyklatGesperrt });
        return Gesperrt(null) ? [] : [.. zeilen.Select(z => z.Lieferadresse).OfType<int>().Distinct().Order().Where(a => Gesperrt(a))];
    }

    /// <summary>Verlangt die Zeugnisvorgabe, dass Chargen des Artikels geführt werden (Leitplanke F12)?</summary>
    public static bool VerlangtChargen(string zeugniswert) => zeugniswert is not ("Keins" or "W21Lieferung" or "W22Lieferung");
}
