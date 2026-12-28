using TwErp.Vorgang.Contracts;

namespace TwErp.Vorgang.Domain;

/// <summary>Was ein Benutzer mit einer Aufgabe tun kann.</summary>
public enum Aufgabenaktion
{
    Annehmen,
    Weitergeben,
    Zurueckstellen,
    Erledigen,

    /// <summary>Eine von Hand erledigte Aufgabe wieder öffnen.</summary>
    Oeffnen,
}

/// <summary>Regeln einer Aufgabe, ohne Persistenz.</summary>
public static class Aufgabenregeln
{
    public const int SchluesselMaxLaenge = 100;
    public const int AnlassMaxLaenge = 100;
    public const int TextMaxLaenge = 500;

    public const int TitelMaxLaenge = 60;
    public const int KommentarMaxLaenge = 1000;

    public static bool IstOffen(Aufgabenstatus status) => status is Aufgabenstatus.Offen or Aufgabenstatus.InArbeit or Aufgabenstatus.Zurueckgestellt;

    /// <summary>Warum die Aktion jetzt nicht geht; null = erlaubt.</summary>
    /// <param name="vomSystem">Das System hat die Aufgabe abgeschlossen.</param>
    public static string? Hindernis(Aufgabenaktion aktion, Aufgabenstatus status, bool vomSystem) => aktion switch
    {
        Aufgabenaktion.Oeffnen when IstOffen(status) => "Die Aufgabe ist noch offen.",
        Aufgabenaktion.Oeffnen when vomSystem => "Das System hat die Aufgabe abgeschlossen; besteht der Anlass wieder, öffnet es sie selbst.",
        Aufgabenaktion.Oeffnen => null,
        _ when !IstOffen(status) => "Die Aufgabe ist schon abgeschlossen.",
        _ => null,
    };

    /// <summary>
    /// Kommentar zur Aktion prüfen. Pflicht ist er beim Zurückstellen und beim Erledigen von Hand, wenn sich die Aufgabe sonst selbst
    /// erledigt: dann weicht der Benutzer von der Regel ab.
    /// </summary>
    public static string? Kommentarfehler(string? kommentar, bool pflicht, string wofuer) =>
        string.IsNullOrWhiteSpace(kommentar) ? pflicht ? $"{wofuer} fehlt." : null
        : kommentar.Trim().Length > KommentarMaxLaenge ? $"Höchstens {KommentarMaxLaenge} Zeichen." : null;
}

/// <summary>Vorhandene Aufgabe, wie der Abgleich sie sieht.</summary>
public sealed record Aufgabenist(Guid Id, string Schluessel, string Anlass, string Text, Aufgabenstatus Status, bool VomSystemAbgeschlossen, string? Titel = null, DateOnly? Bedarf = null);

/// <summary>Was zu tun ist, damit der Bestand dem Soll entspricht.</summary>
public sealed record Abgleichsplan(IReadOnlyList<Aufgabensoll> Anlegen, IReadOnlyList<(Guid Id, Aufgabensoll Soll)> Oeffnen, IReadOnlyList<(Guid Id, Aufgabensoll Soll)> Texte, IReadOnlyList<Guid> Abschliessen)
{
    public bool Leer => Anlegen.Count + Oeffnen.Count + Texte.Count + Abschliessen.Count == 0;
}

/// <summary>
/// Abgleich einer Automatik (rein): fehlende Aufgaben anlegen, überholte abschließen, vom System abgeschlossene wieder öffnen, wenn der
/// Anlass zurück ist. Was ein Mensch erledigt hat, bleibt erledigt. Zweimal abgleichen ändert nichts mehr.
/// </summary>
public static class Abgleich
{
    public static Abgleichsplan Planen(IEnumerable<Aufgabensoll> soll, IEnumerable<Aufgabenist> ist)
    {
        ArgumentNullException.ThrowIfNull(soll);
        ArgumentNullException.ThrowIfNull(ist);
        var bestand = ist.ToDictionary(a => (a.Schluessel, a.Anlass));
        var gewollt = soll.DistinctBy(s => (s.Schluessel, s.Anlass)).ToDictionary(s => (s.Schluessel, s.Anlass));
        List<Aufgabensoll> anlegen = [];
        List<(Guid, Aufgabensoll)> oeffnen = [];
        List<(Guid, Aufgabensoll)> texte = [];
        foreach (var (schluessel, s) in gewollt)
        {
            if (!bestand.TryGetValue(schluessel, out var a))
            {
                anlegen.Add(s);
            }
            else if (Aufgabenregeln.IstOffen(a.Status))
            {
                if ((a.Text, a.Titel, a.Bedarf) != (s.Text, s.Titel, s.Bedarf))
                {
                    texte.Add((a.Id, s));
                }
            }
            else if (a.VomSystemAbgeschlossen)
            {
                oeffnen.Add((a.Id, s));
            }
        }
        return new(anlegen, oeffnen, texte, [.. bestand.Values.Where(a => Aufgabenregeln.IstOffen(a.Status) && !gewollt.ContainsKey((a.Schluessel, a.Anlass))).Select(a => a.Id)]);
    }
}

/// <summary>Eskalationskette je Rolle (Nutzerentscheidung 21.12.2026), pflegbar je Mandant.</summary>
public static class Eskalation
{
    /// <summary>
    /// Nächste Rolle ab <paramref name="rolle"/>; null am Ende der Kette. Führt die Kette im Kreis zu einer Rolle, die schon dran war,
    /// endet sie dort.
    /// </summary>
    public static string? Naechste(string rolle, string? zuletzt, IReadOnlyDictionary<string, string?> kette)
    {
        ArgumentNullException.ThrowIfNull(kette);
        var gesehen = new HashSet<string>(StringComparer.Ordinal) { rolle };
        var aktuell = rolle;
        while (zuletzt is not null && aktuell != zuletzt)
        {
            if (kette.GetValueOrDefault(aktuell) is not { } weiter || !gesehen.Add(weiter))
            {
                return null;
            }
            aktuell = weiter;
        }
        return kette.GetValueOrDefault(aktuell) is { } naechste && !gesehen.Contains(naechste) ? naechste : null;
    }
}
