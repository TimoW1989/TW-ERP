using static TwErp.Kalkulation.Domain.Detail.Elementrechnung;

namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>
/// Kopfangaben für prismatische Teile (Fräsen, Bohren): Rohteil L × B × H (der gespannte Zuschnitt), Maße des Fertigteils, Spannmittel
/// und Belegung der Aufspannung. Die Elemente nehmen daraus, was sie brauchen, damit nichts zweimal einzugeben ist. Alles ist optional; was fehlt, steht als Meldung an dem Element, das es braucht. Die Namen sind stabile Schlüssel.
/// </summary>
public static class Spannkopf
{
    public const string RohteilL = "rohteilLMm";
    public const string RohteilB = "rohteilBMm";
    public const string RohteilH = "rohteilHMm";
    public const string TeilL = "teilLMm";
    public const string TeilB = "teilBMm";
    public const string TeilH = "teilHMm";
    public const string Spannmittel = "spannmittel";
    public const string Zuschnitte = "zuschnitteJeAufspannung";
    public const string TeileJeZuschnitt = "teileJeZuschnitt";

    /// <summary>Kennung des Spannmittels Vakuumplatte (Prüfung gegen die Plattenfläche).</summary>
    public const string Vakuum = "VP";

    /// <summary>Kennung der Tabelle mit Neben- und Wechselzeiten.</summary>
    public const string Nebenzeiten = "nebenzeiten";

    public const string Zeitspalte = "zeitS";

    private static readonly Auswahlwert[] Spannmittelwerte =
    [
        new("SB", "Schraubstock"),
        new(Vakuum, "Vakuumplatte"),
        new("VO", "Vorrichtung"),
        new("NP", "Nullpunktsystem"),
        new("PR", "Spannpratzen"),
    ];

    /// <summary>Richtwerte Spannen und Entnehmen von Hand je Zuschnitt in s (übliche Größenordnung kleiner bis mittlerer Teile).</summary>
    internal static IReadOnlyList<(string Vorgang, decimal Sekunden)> Spannzeiten { get; } =
        [("Schraubstock", 30m), ("Vakuumplatte", 25m), ("Vorrichtung", 45m), ("Nullpunktsystem", 15m), ("Spannpratzen", 90m)];

    public static Gliederung Gliederung { get; } = new("Aufspannung", "Aufspannungen", "umspannen",
        "Werkstückwechsel je Aufspannung", "alle Zuschnitte spannen und entnehmen; verteilt sich auf die Teile je Aufspannung",
        "Umspannen je Aufspannung", "alle Zuschnitte lösen, wenden, neu spannen; verteilt sich auf die Teile",
        "Spannmittel einrichten, zusätzlich zum Grundrüsten");

    /// <summary>Kopffelder nach dem Werkstoff: Rohteil, Spannmittel, Belegung.</summary>
    public static IReadOnlyList<Parameterdefinition> Felder { get; } =
    [
        new(RohteilL, "Rohteil L", "mm", Min: 0.01m, Max: 20_000m, Optional: true, Hinweis: "Zuschnitt, wie er gespannt wird", Gruppe: "Rohteil"),
        new(RohteilB, "Rohteil B", "mm", Min: 0.01m, Max: 20_000m, Optional: true, Gruppe: "Rohteil"),
        new(RohteilH, "Rohteil H", "mm", Min: 0.01m, Max: 5_000m, Optional: true, Gruppe: "Rohteil"),
        new(TeilL, "Fertigteil L", "mm", Min: 0.01m, Max: 20_000m, Optional: true, Hinweis: "schlägt Umfang, Tiefe und Aufmaß vor", Gruppe: "Fertigteil"),
        new(TeilB, "Fertigteil B", "mm", Min: 0.01m, Max: 20_000m, Optional: true, Gruppe: "Fertigteil"),
        new(TeilH, "Fertigteil H", "mm", Min: 0.01m, Max: 5_000m, Optional: true, Gruppe: "Fertigteil"),
        new(Spannmittel, "Spannmittel", null, Parametertyp.Auswahl, Optional: true, Hinweis: "schlägt den Werkstückwechsel vor", Gruppe: "Spannen", Auswahlwerte: Spannmittelwerte),
        new(Zuschnitte, "Zuschnitte je Aufspannung", "Stk", Parametertyp.Ganzzahl, Min: 1m, Max: 500m, Optional: true, Hinweis: "leer = 1", Gruppe: "Spannen"),
        new(TeileJeZuschnitt, "Teile je Zuschnitt", "Stk", Parametertyp.Ganzzahl, Min: 1m, Max: 500m, Optional: true, Hinweis: "leer = 1", Gruppe: "Spannen"),
    ];

    /// <summary>Tabelle der Neben- und Wechselzeiten einer Technologie: Spannzeiten je Zuschnitt und eigene Vorgänge.</summary>
    internal static Richtwerttabelle Nebenzeittabelle(params (string Vorgang, decimal Sekunden)[] weitere) => new(
        Nebenzeiten, "Neben- und Wechselzeiten", ["Vorgang"], [new(Zeitspalte, "Zeit", "s", 0m, 3600m, 1)],
        [.. Spannzeiten.Concat(weitere).Select(z => new Richtwertvorgabe([z.Vorgang], new Dictionary<string, decimal> { [Zeitspalte] = z.Sekunden }))],
        "Spannmittel: Spannen und Entnehmen je Zuschnitt. Vorgaben am Arbeitsplatz (CR02) gehen vor.");

    /// <summary>Belegung aus dem Kopf; leere oder ungültige Angaben zählen als 1 (der Fehler steht am Feld).</summary>
    public static Teilung Teilung(Detailkopf kopf)
    {
        ArgumentNullException.ThrowIfNull(kopf);
        int Ganz(string name) => kopf.Wert(name) is { } w and >= 1m and <= 500m && w == decimal.Truncate(w) ? (int)w : 1;
        return new Teilung(Ganz(Zuschnitte), Ganz(TeileJeZuschnitt));
    }

    /// <summary>Werkstückwechsel je Zuschnitt aus dem Spannmittel.</summary>
    internal static Zeitvorschlag? Werkstueckwechsel(string technologie, Detailkopf kopf, IRichtwertquelle werte) =>
        Spannmittelwerte.FirstOrDefault(s => s.Wert == kopf.Gewaehlt(Spannmittel)) is { } mittel ? Zeit(technologie, mittel.Bezeichnung, werte) : null;

    /// <summary>Zeit eines Vorgangs mit Herkunft „Richtwert Schraubstock“ bzw. „Firma Schraubstock“.</summary>
    internal static Zeitvorschlag? Zeit(string technologie, string vorgang, IRichtwertquelle werte) =>
        werte.Finde(technologie, Nebenzeiten, [vorgang]) is { } zeile && zeile.Werte.TryGetValue(Zeitspalte, out var s) ? new Zeitvorschlag(s, $"{zeile.Herkunft} {vorgang}") : null;

    /// <summary>Grenzen, Ganzzahligkeit und Auswahlwerte aller Kopffelder laut Definition.</summary>
    internal static IEnumerable<Meldung> PruefeFelder(IEnumerable<Parameterdefinition> felder, Detailkopf kopf)
    {
        foreach (var p in felder)
        {
            if (p.Typ == Parametertyp.Auswahl)
            {
                if (kopf.Gewaehlt(p.Name) is { Length: > 0 } wahl && p.Auswahlwerte!.All(a => a.Wert != wahl))
                {
                    yield return new Meldung(Schwere.Fehler, $"{p.Bezeichnung} unbekannt: {string.Join(", ", p.Auswahlwerte!.Select(a => $"{a.Wert} {a.Bezeichnung}"))} wählen.", null, p.Name);
                }
            }
            else if (kopf.Wert(p.Name) is { } w)
            {
                if (w < p.Min || w > p.Max)
                {
                    yield return new Meldung(Schwere.Fehler, $"{p.Bezeichnung} muss zwischen {Z(p.Min!.Value)} und {Z(p.Max!.Value)} {p.Einheit} liegen.", null, p.Name);
                }
                else if (p.Typ == Parametertyp.Ganzzahl && w != decimal.Truncate(w))
                {
                    yield return new Meldung(Schwere.Fehler, $"{p.Bezeichnung} muss eine ganze Zahl sein.", null, p.Name);
                }
            }
        }
    }

    /// <summary>Entsteht das Fertigteil aus dem Rohteil? Nur Hinweise (Tippfehler, vertauschte Felder).</summary>
    internal static IEnumerable<Meldung> PruefeTeil(Detailkopf kopf)
    {
        if (kopf.Wert(TeilH) is { } th && kopf.Wert(RohteilH) is { } rh && th > rh)
        {
            yield return new Meldung(Schwere.Warnung, $"Fertigteil H {Z(th)} mm ist höher als das Rohteil ({Z(rh)} mm).", null, TeilH);
        }
        if (kopf.Wert(TeilL) is not { } tl || kopf.Wert(TeilB) is not { } tb || kopf.Wert(RohteilL) is not { } rl || kopf.Wert(RohteilB) is not { } rb)
        {
            yield break;
        }
        var teile = Teilung(kopf).TeileJeZuschnitt;
        if (Math.Max(tl, tb) > Math.Max(rl, rb) || Math.Min(tl, tb) > Math.Min(rl, rb) || teile * tl * tb > rl * rb)
        {
            yield return new Meldung(Schwere.Warnung, $"{(teile == 1 ? "Das Fertigteil" : $"{teile} Fertigteile")} {Z(tl)} × {Z(tb)} mm {(teile == 1 ? "passt" : "passen")} nicht in das Rohteil {Z(rl)} × {Z(rb)} mm: Maße und Teile je Zuschnitt prüfen.", null, TeilL);
        }
    }

    /// <summary>
    /// Passt das Rohteil in Arbeitsraum und auf die Vakuumplatte? Nur Hinweise, nie eine Sperre: Teile dürfen überstehen oder in
    /// Etappen bearbeitet werden. Gerechnet wird mit Hüllmaß (gedreht erlaubt) und Gesamtfläche; Lücken und Rand bleiben außen vor.
    /// </summary>
    internal static IEnumerable<Meldung> PruefeArbeitsraum(Detailkopf kopf, Maschinendaten maschine)
    {
        if (maschine.Arbeitsraum is not { } raum)
        {
            yield break;
        }
        var platz = maschine.Herkunft ?? "Arbeitsplatz";
        var anzahl = Teilung(kopf).Zuschnitte;
        Meldung? Flaeche(int? a, int? b, string wohin)
        {
            if (a is not { } x || b is not { } y || kopf.Wert(RohteilL) is not { } l || kopf.Wert(RohteilB) is not { } breite)
            {
                return null;
            }
            if (Math.Max(l, breite) > Math.Max(x, y) || Math.Min(l, breite) > Math.Min(x, y))
            {
                return new Meldung(Schwere.Warnung, $"Rohteil {Z(l)} × {Z(breite)} mm ist größer als {wohin} {x} × {y} mm ({platz}): Spannlage oder Arbeitsplatz prüfen.", null, RohteilL);
            }
            return anzahl * l * breite > (decimal)x * y
                ? new Meldung(Schwere.Warnung, $"{anzahl} Zuschnitte {Z(l)} × {Z(breite)} mm brauchen mehr Fläche als {wohin} {x} × {y} mm ({platz}): weniger Zuschnitte je Aufspannung.", null, Zuschnitte)
                : null;
        }
        if (Flaeche(raum.XMm, raum.YMm, "die Verfahrwege") is { } wege)
        {
            yield return wege;
        }
        if (raum.ZMm is { } z && kopf.Wert(RohteilH) is { } h && h > z)
        {
            yield return new Meldung(Schwere.Warnung, $"Rohteil H {Z(h)} mm ist höher als der Verfahrweg Z {z} mm ({platz}): Arbeitsplatz prüfen.", null, RohteilH);
        }
        if (kopf.Gewaehlt(Spannmittel) == Vakuum && Flaeche(raum.VakuumLaengeMm, raum.VakuumBreiteMm, "die Vakuumplatte") is { } platte)
        {
            yield return platte;
        }
    }
}
