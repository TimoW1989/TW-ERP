using TwErp.Material.Contracts;

namespace TwErp.Material.Domain;

/// <summary>
/// Stand eines Zeichnungsindex: in Arbeit → freigegeben (fertigbar, bestellbar); gesperrt setzt nur ein Benutzer bewusst
/// (mit Grund). Mehrere Indizes dürfen zugleich freigegeben sein, denn Kunden bestellen auch ältere Stände.
/// </summary>
public enum Indexstatus
{
    InArbeit,
    Freigegeben,
    Gesperrt,
}

/// <summary>Index-Zeile, wie die Regeln sie sehen (die Persistenz implementiert sie).</summary>
public interface IIndexzeile
{
    string Index { get; }

    Indexstatus Status { get; set; }

    /// <summary>Genau ein freigegebener Index ist aktuell: Vorschlag für neue Vorgänge (Kalkulation, Auftrag).</summary>
    bool Aktuell { get; set; }

    string? Sperrgrund { get; set; }
}

/// <summary>Regeln für Zeichnungsindizes am Artikel. Fehler als Klartext, sonst null; ändert nur die übergebenen Zeilen.</summary>
public static class Indexregeln
{
    public const int IndexMaxLaenge = 10;
    public const int GrundMaxLaenge = 200;
    public const int NotizMaxLaenge = 2000;

    /// <summary>Warum sich „Index offen“ nicht freigeben lässt.</summary>
    public const string OffenMeldung = "Der Index ist offen: Er fehlt auf der Zeichnung. Erst nachreichen, dann freigeben.";

    /// <summary>Neuer Index „in Arbeit“: Kennung frei je Artikel (Groß-/Kleinschreibung egal), Änderungsgrund Pflicht.</summary>
    public static Dictionary<string, string> PruefeNeu(string? index, string? grund, string? notiz, IEnumerable<string> vorhandene)
    {
        ArgumentNullException.ThrowIfNull(vorhandene);
        var fehler = new Dictionary<string, string>();
        var i = index?.Trim();
        if (string.IsNullOrEmpty(i))
        {
            fehler["index"] = "Der Index fehlt (z. B. B oder 02).";
        }
        else if (i.Length > IndexMaxLaenge)
        {
            fehler["index"] = $"Der Index darf höchstens {IndexMaxLaenge} Zeichen haben.";
        }
        else if (vorhandene.Any(v => string.Equals(v, i, StringComparison.OrdinalIgnoreCase)))
        {
            fehler["index"] = $"Den Index {i} gibt es an diesem Artikel schon.";
        }
        if (string.IsNullOrWhiteSpace(grund))
        {
            fehler["aenderungsgrund"] = "Der Änderungsgrund fehlt.";
        }
        else if (grund.Trim().Length > GrundMaxLaenge)
        {
            fehler["aenderungsgrund"] = $"Der Änderungsgrund darf höchstens {GrundMaxLaenge} Zeichen haben.";
        }
        if (notiz is { Length: > NotizMaxLaenge })
        {
            fehler["aenderungsnotiz"] = $"Die Änderungsnotiz darf höchstens {NotizMaxLaenge} Zeichen haben.";
        }
        return fehler;
    }

    /// <summary>
    /// Freigeben: aus „in Arbeit“ wird der Index freigegeben und aktuell (der bisher aktuelle bleibt freigegeben);
    /// ein gesperrter wird wieder freigegeben, ohne aktuell zu werden.
    /// </summary>
    public static string? Freigeben(IReadOnlyCollection<IIndexzeile> alle, IIndexzeile ziel)
    {
        ArgumentNullException.ThrowIfNull(alle);
        ArgumentNullException.ThrowIfNull(ziel);
        if (Zeichnungsindex.IstOffen(ziel.Index))
        {
            return OffenMeldung;
        }
        switch (ziel.Status)
        {
            case Indexstatus.Freigegeben:
                return $"Index {ziel.Index} ist schon freigegeben.";
            case Indexstatus.Gesperrt:
                ziel.Status = Indexstatus.Freigegeben;
                ziel.Sperrgrund = null;
                if (!alle.Any(z => z.Aktuell))
                {
                    ziel.Aktuell = true;
                }
                return null;
            default:
                ziel.Status = Indexstatus.Freigegeben;
                AlsAktuellSetzen(alle, ziel);
                return null;
        }
    }

    /// <summary>Einen anderen freigegebenen Index zum aktuellen machen.</summary>
    public static string? Aktuell(IReadOnlyCollection<IIndexzeile> alle, IIndexzeile ziel)
    {
        ArgumentNullException.ThrowIfNull(alle);
        ArgumentNullException.ThrowIfNull(ziel);
        if (ziel.Status != Indexstatus.Freigegeben)
        {
            return $"Nur ein freigegebener Index kann aktuell sein; Index {ziel.Index} ist {Text(ziel.Status)}.";
        }
        AlsAktuellSetzen(alle, ziel);
        return null;
    }

    /// <summary>Sperren (nicht mehr fertigbar/bestellbar): nur freigegebene, nicht den aktuellen, Grund Pflicht.</summary>
    public static string? Sperren(IIndexzeile ziel, string? grund)
    {
        ArgumentNullException.ThrowIfNull(ziel);
        if (ziel.Status != Indexstatus.Freigegeben)
        {
            return $"Nur ein freigegebener Index kann gesperrt werden; Index {ziel.Index} ist {Text(ziel.Status)}.";
        }
        if (ziel.Aktuell)
        {
            return $"Index {ziel.Index} ist aktuell. Erst einen anderen Index freigeben oder als aktuell setzen.";
        }
        if (string.IsNullOrWhiteSpace(grund))
        {
            return "Der Sperrgrund fehlt.";
        }
        if (grund.Trim().Length > GrundMaxLaenge)
        {
            return $"Der Sperrgrund darf höchstens {GrundMaxLaenge} Zeichen haben.";
        }
        ziel.Status = Indexstatus.Gesperrt;
        ziel.Sperrgrund = grund.Trim();
        return null;
    }

    /// <summary>Löschen nur „in Arbeit“: freigegebene und gesperrte bleiben als Nachweis.</summary>
    public static string? Loeschen(IIndexzeile ziel)
    {
        ArgumentNullException.ThrowIfNull(ziel);
        return ziel.Status == Indexstatus.InArbeit ? null : $"Index {ziel.Index} ist {Text(ziel.Status)} und bleibt als Nachweis; sperren statt löschen.";
    }

    public static string Text(Indexstatus s) => s switch
    {
        Indexstatus.InArbeit => "in Arbeit",
        Indexstatus.Freigegeben => "freigegeben",
        _ => "gesperrt",
    };

    private static void AlsAktuellSetzen(IReadOnlyCollection<IIndexzeile> alle, IIndexzeile ziel)
    {
        foreach (var z in alle)
        {
            z.Aktuell = ReferenceEquals(z, ziel);
        }
        ziel.Aktuell = true;
    }
}
