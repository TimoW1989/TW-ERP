namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>
/// Kopfangaben der Zerspanung (Drehen, später Fräsen und Bohren): Werkstoffgruppe und Schneidstoff bestimmen die Schnittwerte.
/// Beide sind Pflicht und nie vorbelegt; die Namen sind stabile Schlüssel im gespeicherten Detail.
/// </summary>
public static class Zerspanungskopf
{
    public const string Werkstoffgruppe = "werkstoffgruppe";
    public const string Schneidstoff = "schneidstoff";
    public const string Ausgangsdurchmesser = "ausgangsdurchmesserMm";

    /// <summary>Länge des gespannten Rohteils beim Drehen; nur zum Prüfen der Maße.</summary>
    public const string Rohteillaenge = "rohteillaengeMm";

    public static Parameterdefinition Werkstoffgruppenfeld { get; } =
        new(Werkstoffgruppe, "Werkstoffgruppe", null, Parametertyp.Auswahl, Hinweis: "bestimmt Schnittwerte und Schnittkraft", Gruppe: "Werkstoff",
            Auswahlwerte: [.. Schnittwerte.Werkstoffgruppen.Select(g => new Auswahlwert(g.Kennung, g.Bezeichnung, g.Beispiele))]);

    public static Parameterdefinition Schneidstofffeld { get; } =
        new(Schneidstoff, "Schneidstoff", null, Parametertyp.Auswahl, Gruppe: "Werkstoff",
            Auswahlwerte: [new("HM", "Hartmetall"), new("HSS", "Schnellarbeitsstahl")]);

    /// <summary>Kopf aus Werkstoffgruppe, Schneidstoff und Ausgangs-Ø; Zeiten leer = Vorgabe des Arbeitsplatzes.</summary>
    public static Detailkopf Neu(string? werkstoffgruppe, string? schneidstoff, decimal? ausgangsdurchmesserMm = null, decimal? verteilzeitProzent = null,
        decimal? grundruestzeitMin = null, decimal? ruestzeitJeWerkzeugMin = null, decimal? nebenzeitJeSchnittS = null) => new(
            new Dictionary<string, decimal?> { [Ausgangsdurchmesser] = ausgangsdurchmesserMm },
            new Dictionary<string, string?> { [Werkstoffgruppe] = werkstoffgruppe, [Schneidstoff] = schneidstoff },
            verteilzeitProzent, grundruestzeitMin, ruestzeitJeWerkzeugMin, nebenzeitJeSchnittS);

    /// <summary>Werkstoffgruppe und Schneidstoff: Pflicht, aus der Tabelle; abgelöste Sammelgruppen mit Nachfolgern.</summary>
    public static IEnumerable<Meldung> Pruefe(Detailkopf kopf)
    {
        ArgumentNullException.ThrowIfNull(kopf);
        var m = new List<Meldung>();
        var gruppe = kopf.Gewaehlt(Werkstoffgruppe);
        if (gruppe.Length == 0)
        {
            m.Add(new Meldung(Schwere.Fehler, "Werkstoffgruppe fehlt.", null, Werkstoffgruppe));
        }
        else if (Schnittwerte.Gruppe(gruppe) is null)
        {
            var text = Schnittwerte.Abgeloest.TryGetValue(gruppe, out var nachfolger)
                ? $"Werkstoffgruppe {gruppe.ToUpperInvariant()} ist aufgeteilt: {string.Join(", ", Schnittwerte.Werkstoffgruppen.Where(g => g.Kennung.StartsWith(gruppe.ToUpperInvariant(), StringComparison.Ordinal)).Select(g => $"{g.Kennung} {g.Bezeichnung}"))} wählen (bisher entsprach {gruppe.ToUpperInvariant()} der Gruppe {nachfolger})."
                : $"Werkstoffgruppe unbekannt: {string.Join(", ", Schnittwerte.Werkstoffgruppen.Select(g => g.Kennung))} wählen.";
            m.Add(new Meldung(Schwere.Fehler, text, null, Werkstoffgruppe));
        }
        var schneidstoff = kopf.Gewaehlt(Schneidstoff);
        if (schneidstoff.Length == 0)
        {
            m.Add(new Meldung(Schwere.Fehler, "Schneidstoff fehlt.", null, Schneidstoff));
        }
        else if (!Schnittwerte.Schneidstoffe.Contains(schneidstoff))
        {
            m.Add(new Meldung(Schwere.Fehler, "Schneidstoff unbekannt: HM oder HSS wählen.", null, Schneidstoff));
        }
        return m;
    }
}
