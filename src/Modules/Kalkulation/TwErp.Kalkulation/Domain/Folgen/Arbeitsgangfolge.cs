using TwErp.Kalkulation.Domain.Anfragen;

namespace TwErp.Kalkulation.Domain.Folgen;

/// <summary>
/// Zeile einer Arbeitsgangfolge: Arbeitsplatz und Richtzeiten, aber keine Sätze. Beim Übernehmen gelten die heutigen Stammsätze, bei einer Fremdleistung der
/// heutige Preis; so rechnet die Folge wie von Hand eingegeben.
/// </summary>
/// <param name="FremdArt">Fremdleistungsart (KA12); dann ist es ein Fremdarbeitsgang ohne Arbeitsplatz und Zeiten.</param>
public sealed record Folgenzeile(
    string? Nummer, string? Bezeichnung, string? Arbeitsplatz = null, decimal RuestzeitMin = 0m, decimal? StueckzeitMin = null, decimal Bedienanteil = 1m,
    Zeitbezug Zeitbezug = Zeitbezug.JeTeil, int? TeileJeAufspannung = null, string? FremdArt = null);

/// <summary>Benannte Folge von Arbeitsgängen, z. B. „Drehteil von der Stange“.</summary>
/// <param name="Verfahren">Vorlage des Artikels, zu der sie vorgeschlagen wird; null = nur zur Auswahl.</param>
public sealed record Folgenangabe(string? Bezeichnung, string? Verfahren, IReadOnlyList<Folgenzeile>? Zeilen);

public static class Folgenregeln
{
    public const int BezeichnungMaxLaenge = 80;
    public const int ZeilenMax = 50;

    /// <summary>Formale Prüfung; Meldungen je Feld (<c>bezeichnung</c>, <c>zeilen[2].arbeitsplatz</c>). Ob Arbeitsplatz und Fremdleistungsart im Stamm stehen, prüft der Aufrufer.</summary>
    public static Dictionary<string, string> Pruefe(Folgenangabe? f)
    {
        var fehler = new Dictionary<string, string>();
        var name = f?.Bezeichnung?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            fehler["bezeichnung"] = "Die Bezeichnung fehlt.";
        }
        else if (name.Length > BezeichnungMaxLaenge)
        {
            fehler["bezeichnung"] = $"Höchstens {BezeichnungMaxLaenge} Zeichen.";
        }
        if (!string.IsNullOrEmpty(f?.Verfahren) && !Verfahrensvorschlag.Alle.Contains(f.Verfahren))
        {
            fehler["verfahren"] = "Dieses Verfahren gibt es nicht.";
        }
        if (f?.Zeilen is not { Count: > 0 } zeilen)
        {
            fehler["zeilen"] = "Mindestens ein Arbeitsgang.";
            return fehler;
        }
        if (zeilen.Count > ZeilenMax)
        {
            fehler["zeilen"] = $"Höchstens {ZeilenMax} Arbeitsgänge.";
            return fehler;
        }
        for (var i = 0; i < zeilen.Count; i++)
        {
            Zeile(zeilen[i], $"zeilen[{i}]", fehler);
        }
        return fehler;
    }

    private static void Zeile(Folgenzeile? z, string feld, Dictionary<string, string> fehler)
    {
        if (z is null)
        {
            fehler[feld] = "Eine Zeile ist leer.";
            return;
        }
        if (string.IsNullOrWhiteSpace(z.Nummer) || z.Nummer.Trim().Length > 20)
        {
            fehler[$"{feld}.nummer"] = "Die Nummer fehlt oder ist länger als 20 Zeichen.";
        }
        if (string.IsNullOrWhiteSpace(z.Bezeichnung) || z.Bezeichnung.Trim().Length > 200)
        {
            fehler[$"{feld}.bezeichnung"] = "Die Bezeichnung fehlt oder ist länger als 200 Zeichen.";
        }
        if (!string.IsNullOrWhiteSpace(z.FremdArt))
        {
            return;
        }
        if (z.RuestzeitMin is < 0 or > Rechenkern.Grenzen.ZeitMin)
        {
            fehler[$"{feld}.ruestzeitMin"] = "Die Rüstzeit ist negativ oder zu groß.";
        }
        if (z.StueckzeitMin is < 0 or > Rechenkern.Grenzen.ZeitMin)
        {
            fehler[$"{feld}.stueckzeitMin"] = "Die Stückzeit ist negativ oder zu groß.";
        }
        if (z.Bedienanteil is < 0 or > Rechenkern.Grenzen.Bedienanteil)
        {
            fehler[$"{feld}.bedienanteil"] = "Der Bedienanteil liegt zwischen 0 und 10.";
        }
        if (z.Zeitbezug == Zeitbezug.JeAufspannung && z.TeileJeAufspannung is not > 0)
        {
            fehler[$"{feld}.teileJeAufspannung"] = "Die Teile je Aufspannung fehlen.";
        }
    }
}

/// <summary>Woher die Zeiten einer Kalkulation stammen (Leitplanke B6): eingetippt ist geschätzt, aus der Detailkalkulation gerechnet.</summary>
/// <param name="Eigene">Eigene Arbeitsgänge; Fremdarbeitsgänge haben keine Zeit.</param>
public sealed record Zeitherkunft(int Eigene, int Geschaetzt)
{
    public int Gerechnet => Eigene - Geschaetzt;

    public static bool IstGerechnet(Arbeitsgang ag)
    {
        ArgumentNullException.ThrowIfNull(ag);
        return ag is { Fremd: null, Detail: not null, ZeitenUebersteuert: false };
    }

    public static Zeitherkunft Aus(IEnumerable<Arbeitsgang> arbeitsgaenge)
    {
        var eigene = (arbeitsgaenge ?? []).Where(a => a.Fremd is null).ToList();
        return new(eigene.Count, eigene.Count(a => !IstGerechnet(a)));
    }
}
