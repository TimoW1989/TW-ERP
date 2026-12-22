using TwErp.Kernel.Sicherheit;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Kalkulation.Domain;

/// <summary>Abgleich eines Arbeitsgangs mit dem aktuellen Arbeitsplatzstamm (für Hinweise in der Oberfläche).</summary>
/// <param name="Index">Position des Arbeitsgangs in der Liste, ab 0.</param>
/// <param name="Arbeitsgang">Arbeitsgangnummer, z. B. "0010".</param>
/// <param name="Arbeitsplatz">Arbeitsplatznummer.</param>
/// <param name="Bekannt">Der Arbeitsplatz steht (noch) im Stamm.</param>
/// <param name="Bezeichnung">Bezeichnung im Stamm.</param>
/// <param name="StammsatzEuro">Aktueller Stundensatz gesamt (Maschine + Lohn) im Stamm (Feldrecht des Moduls Ressourcen, Regel R8).</param>
/// <param name="Gesperrt">Arbeitsplatz ist gesperrt.</param>
/// <param name="Abweichung">Nicht übersteuerte Sätze weichen vom aktuellen Stamm ab (Stamm geändert oder Altbestand ungeteilt).</param>
/// <param name="StammMaschinensatzEuro">Maschinensatz im Stamm.</param>
/// <param name="StammLohnsatzEuro">Lohnsatz im Stamm.</param>
/// <param name="EnergieGetrennt">Schalter „Energie getrennt rechnen“ am Arbeitsplatz.</param>
/// <param name="StammEnergieBetriebEuro">Energie Betrieb €/h am Stichtag der Kalkulation (0 ohne Schalter).</param>
/// <param name="StammEnergieBereitschaftEuro">Energie Bereitschaft €/h am Stichtag der Kalkulation (0 ohne Schalter).</param>
/// <param name="Ungeteilt">Altbestand: Satz steht ungeteilt im Maschinensatz; „übernehmen“ teilt ihn nach dem Stamm auf.</param>
public sealed record ArbeitsgangAbgleich(
    int Index,
    string Arbeitsgang,
    string Arbeitsplatz,
    bool Bekannt,
    string? Bezeichnung,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal? StammsatzEuro,
    bool Gesperrt,
    bool Abweichung,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal? StammMaschinensatzEuro = null,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal? StammLohnsatzEuro = null,
    bool EnergieGetrennt = false,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal? StammEnergieBetriebEuro = null,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal? StammEnergieBereitschaftEuro = null,
    bool Ungeteilt = false);

/// <summary>Sätze eines Arbeitsplatzes für neue Arbeitsgänge: Maschine, Lohn und (nur mit Schalter) Energie.</summary>
public sealed record Stammsaetze(decimal MaschinensatzEuro, decimal LohnsatzEuro, bool EnergieGetrennt, decimal EnergieBetriebEuro, decimal EnergieBereitschaftEuro)
{
    /// <summary>Ohne Schalter „Energie getrennt“ steckt die Energie im Maschinensatz: EB = ES = 0 (Annahme A1).</summary>
    public static Stammsaetze Aus(ArbeitsplatzInfo platz, EnergieInfo? energie)
    {
        ArgumentNullException.ThrowIfNull(platz);
        return platz.EnergieGetrennt
            ? new(platz.MaschinenstundensatzEuro, platz.LohnstundensatzEuro, true, energie?.BetriebEuroJeStunde ?? 0m, energie?.BereitschaftEuroJeStunde ?? 0m)
            : new(platz.MaschinenstundensatzEuro, platz.LohnstundensatzEuro, false, 0m, 0m);
    }

    /// <summary>Arbeitsgang mit diesen Sätzen (Rüstlohn = Lohn, Herkunft Stamm).</summary>
    public Arbeitsgang Auf(Arbeitsgang ag)
    {
        ArgumentNullException.ThrowIfNull(ag);
        return ag with
        {
            MaschinensatzEuro = MaschinensatzEuro,
            LohnsatzEuro = LohnsatzEuro,
            RuestlohnsatzEuro = null,
            EnergieBetriebEuro = EnergieBetriebEuro,
            EnergieBereitschaftEuro = EnergieBereitschaftEuro,
            SatzUngeteilt = false,
        };
    }

    /// <summary>Weichen die Sätze des Arbeitsgangs von diesen ab (ohne Rüstlohn, der nur übersteuert vom Lohn abweicht)?</summary>
    public bool WeichtAb(Arbeitsgang ag)
    {
        ArgumentNullException.ThrowIfNull(ag);
        return ag.SatzUngeteilt || ag.MaschinensatzEuro != MaschinensatzEuro || ag.LohnsatzEuro != LohnsatzEuro
            || ag.EnergieBetriebEuro != EnergieBetriebEuro || ag.EnergieBereitschaftEuro != EnergieBereitschaftEuro;
    }
}

/// <summary>
/// Regeln zwischen Arbeitsgang und Arbeitsplatzstamm: Satzübernahme beim Anlegen (Maschine, Lohn, Energie einzeln, „Stand
/// von damals“), Übersteuern, Abweichung bei späterer Stammänderung, gesperrte Arbeitsplätze. Persistenzfrei.
/// </summary>
public static class Arbeitsplatzzuordnung
{
    public const int NummerMaxLaenge = 20;

    /// <summary>Die im Auftrag verwendeten Arbeitsplatznummern (nur eigene Arbeitsgänge).</summary>
    public static IReadOnlyList<string> Nummern(params Kalkulationsauftrag?[] auftraege) =>
        [.. auftraege.Where(a => a is not null).SelectMany(a => a!.Arbeitsgaenge).Where(a => a.Fremd is null)
            .Select(a => Normalisiert(a.Arbeitsplatz)).OfType<string>().Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Bereitet einen Auftrag zum Sichern vor. Ein eigener Arbeitsgang mit Arbeitsplatz, der nicht übersteuert ist, bekommt
    /// die Stammsätze, wenn er neu ist (kein bisheriger Arbeitsgang mit gleicher Nummer und gleichem Arbeitsplatz);
    /// bestehende behalten ihre Sätze, auch wenn der Stamm sich inzwischen geändert hat. Gesperrte Arbeitsplätze sind nur
    /// zulässig, wenn die bisherige Fassung sie schon verwendet. Fremdarbeitsgänge haben keinen Arbeitsplatz und keine Sätze.
    /// </summary>
    /// <returns>Den vorbereiteten Auftrag oder eine Fehlermeldung.</returns>
    public static (Kalkulationsauftrag? Auftrag, string? Fehler) FuerSichern(
        Kalkulationsauftrag auftrag,
        Kalkulationsauftrag? bisher,
        IReadOnlyDictionary<string, ArbeitsplatzInfo> stamm,
        IReadOnlyDictionary<string, EnergieInfo>? energie = null)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(stamm);

        var bisherige = bisher?.Arbeitsgaenge.Where(b => b.Fremd is null).ToList() ?? [];
        var ergebnis = new List<Arbeitsgang>(auftrag.Arbeitsgaenge.Count);
        foreach (var ag in auftrag.Arbeitsgaenge)
        {
            if (ag.Fremd is not null)
            {
                ergebnis.Add(ag with
                {
                    Arbeitsplatz = null,
                    SatzUebersteuert = false,
                    SatzUngeteilt = false,
                    RuestzeitMin = 0m,
                    StueckzeitMin = 0m,
                    MaschinensatzEuro = 0m,
                    LohnsatzEuro = 0m,
                    RuestlohnsatzEuro = null,
                    Bedienanteil = 1m,
                    EnergieBetriebEuro = 0m,
                    EnergieBereitschaftEuro = 0m,
                    VerbrauchJeStueckEuro = 0m,
                    Detail = null,
                    ZeitenUebersteuert = false,
                });
                continue;
            }
            var nummer = Normalisiert(ag.Arbeitsplatz);
            if (nummer is null)
            {
                ergebnis.Add(ag with { Arbeitsplatz = null, SatzUebersteuert = false });
                continue;
            }
            if (nummer.Length > NummerMaxLaenge)
            {
                return (null, $"Die Arbeitsplatznummer in Arbeitsgang {ag.Nummer} ist länger als {NummerMaxLaenge} Zeichen.");
            }
            if (!stamm.TryGetValue(nummer, out var platz))
            {
                return (null, $"Arbeitsplatz {nummer} (Arbeitsgang {ag.Nummer}) ist im Arbeitsplatzstamm nicht vorhanden.");
            }

            // Verschoben und neu nummeriert zählt als bestehend, wenn eine bisherige Zeile am selben Arbeitsplatz dieselben Sätze trägt.
            var bestehend = bisherige.Any(b => Normalisiert(b.Arbeitsplatz) == nummer && (b.Nummer == ag.Nummer || GleicheSaetze(b, ag)));
            if (platz.Gesperrt && !bisherige.Any(b => Normalisiert(b.Arbeitsplatz) == nummer))
            {
                return (null, $"Arbeitsplatz {nummer} ist gesperrt und für neue Arbeitsgänge nicht wählbar (Arbeitsgang {ag.Nummer}).");
            }

            var mitPlatz = ag with { Arbeitsplatz = nummer };
            ergebnis.Add(ag.SatzUebersteuert || bestehend
                ? mitPlatz
                : Stammsaetze.Aus(platz, energie?.GetValueOrDefault(nummer)).Auf(mitPlatz));
        }

        return (auftrag with { Arbeitsgaenge = ergebnis }, null);
    }

    /// <summary>Hinweise je eigenem Arbeitsgang mit Arbeitsplatz: gesperrt, nicht mehr im Stamm, Stammsätze geändert, ungeteilt.</summary>
    public static IReadOnlyList<ArbeitsgangAbgleich> Abgleichen(
        Kalkulationsauftrag auftrag,
        IReadOnlyDictionary<string, ArbeitsplatzInfo> stamm,
        IReadOnlyDictionary<string, EnergieInfo>? energie = null)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(stamm);

        var liste = new List<ArbeitsgangAbgleich>();
        foreach (var (ag, i) in auftrag.Arbeitsgaenge.Select((ag, i) => (ag, i)))
        {
            if (ag.Fremd is not null || Normalisiert(ag.Arbeitsplatz) is not { } nummer)
            {
                continue;
            }
            if (!stamm.TryGetValue(nummer, out var p))
            {
                liste.Add(new(i, ag.Nummer, nummer, false, null, null, false, false, Ungeteilt: ag.SatzUngeteilt));
                continue;
            }
            var s = Stammsaetze.Aus(p, energie?.GetValueOrDefault(nummer));
            liste.Add(new(i, ag.Nummer, nummer, true, p.Bezeichnung, p.StundensatzEuro, p.Gesperrt, !ag.SatzUebersteuert && s.WeichtAb(ag),
                s.MaschinensatzEuro, s.LohnsatzEuro, s.EnergieGetrennt, s.EnergieBetriebEuro, s.EnergieBereitschaftEuro, ag.SatzUngeteilt));
        }
        return liste;
    }

    private static bool GleicheSaetze(Arbeitsgang a, Arbeitsgang b) =>
        (a.MaschinensatzEuro, a.LohnsatzEuro, a.RuestlohnsatzEuro, a.EnergieBetriebEuro, a.EnergieBereitschaftEuro) == (b.MaschinensatzEuro, b.LohnsatzEuro, b.RuestlohnsatzEuro, b.EnergieBetriebEuro, b.EnergieBereitschaftEuro);

    private static string? Normalisiert(string? nummer) => string.IsNullOrWhiteSpace(nummer) ? null : nummer.Trim();
}
