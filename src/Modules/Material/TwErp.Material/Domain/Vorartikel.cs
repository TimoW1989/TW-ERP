using System.Text;
using TwErp.Material.Contracts;

namespace TwErp.Material.Domain;

/// <summary>
/// Status eines Artikels (Konzept Anfragebearbeitung 3.3): Vorartikel → Freigegeben → Archiviert; zurück zum Vorartikel nur aus
/// dem Archiv. Sperren bleibt ein eigener Schalter. Verwendet (Charge, Lager, Einkauf, Fertigung) wird nur Freigegebenes.
/// </summary>
public enum Artikelstatus
{
    Vorartikel,
    Freigegeben,
    Archiviert,
}

/// <summary>Statusübergänge und Schlüssel der Dublettenprüfung (Kunde + normalisierte Zeichnungsnummer).</summary>
public static class Vorartikelregeln
{
    public const int KundeMaxLaenge = 80;
    public const int SachnummerMaxLaenge = 40;
    public const int OberflaecheMaxLaenge = 100;

    /// <summary>Größtes Gewicht laut Zeichnung in kg; darüber ist es ein Tippfehler oder eine falsche Einheit.</summary>
    public const decimal GewichtMaxKg = 100_000m;

    /// <summary>Vorgabe der Frist für den Archivvorschlag, je Mandant änderbar.</summary>
    public const int ArchivfristMonate = 24;

    public const int ArchivfristMin = 1;
    public const int ArchivfristMax = 120;

    /// <summary>Schreibzeichen, die in Zeichnungsnummern mal stehen und mal fehlen: Punkte und alle Arten von Bindestrichen.</summary>
    private const string Unbeachtet = ".-\u00AD\u2010\u2011\u2012\u2013\u2014\u2212";

    public static bool DarfWechseln(Artikelstatus von, Artikelstatus nach) => (von, nach) switch
    {
        (Artikelstatus.Vorartikel, Artikelstatus.Freigegeben or Artikelstatus.Archiviert) => true,
        (Artikelstatus.Freigegeben, Artikelstatus.Archiviert) => true,
        (Artikelstatus.Archiviert, Artikelstatus.Vorartikel) => true,
        _ => false,
    };

    /// <summary>
    /// Vergleichsform der Zeichnungsnummer: Großschrift, ohne Leerzeichen, Punkte und Bindestriche („z-20.41 07“ = „Z204107“);
    /// null, wenn nichts übrig bleibt.
    /// </summary>
    public static string? Zeichnungsschluessel(string? zeichnungsnummer)
    {
        if (zeichnungsnummer is null)
        {
            return null;
        }
        var s = new StringBuilder(zeichnungsnummer.Length);
        foreach (var c in zeichnungsnummer.Where(c => !char.IsWhiteSpace(c) && !Unbeachtet.Contains(c, StringComparison.Ordinal)))
        {
            s.Append(char.ToUpperInvariant(c));
        }
        return s.Length == 0 ? null : s.ToString();
    }

    /// <summary>Vergleichsform des Kunden (Text bis zur Zuordnung zu Partnernummern): Großschrift, mehrfache Leerzeichen zählen einmal.</summary>
    public static string? Kundenschluessel(string? kunde) =>
        string.IsNullOrWhiteSpace(kunde) ? null : string.Join(' ', kunde.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    /// <summary>
    /// Was zur Freigabe fehlt (Feld → Klartext); leer = freigebbar. Dazu gehören die Pflichtfelder der Vorlage wie bei einer
    /// Neuanlage, das Stückgewicht und ein freigegebener Zeichnungsindex.
    /// </summary>
    public static Dictionary<string, string> Freigabehindernisse(Artikelstatus status, bool gesperrt, IReadOnlyDictionary<string, string> feldfehler, bool hatStueckgewicht,
        IReadOnlyCollection<IIndexzeile> indizes, string? bestellterIndex)
    {
        ArgumentNullException.ThrowIfNull(feldfehler);
        ArgumentNullException.ThrowIfNull(indizes);
        var fehlt = new Dictionary<string, string>(feldfehler);
        if (status != Artikelstatus.Vorartikel)
        {
            fehlt["status"] = status == Artikelstatus.Freigegeben ? "Der Artikel ist schon freigegeben." : "Der Artikel ist archiviert; erst wieder aufnehmen.";
        }
        if (gesperrt)
        {
            fehlt["gesperrt"] = "Der Artikel ist gesperrt; erst die Sperre aufheben.";
        }
        if (!hatStueckgewicht)
        {
            fehlt.TryAdd("stueckgewichtKg", "Das Stückgewicht fehlt (kg je Stück).");
        }
        if (string.IsNullOrWhiteSpace(bestellterIndex))
        {
            if (!indizes.Any(i => i.Status == Indexstatus.Freigegeben))
            {
                fehlt["index"] = indizes.Count == 0 ? "Der Zeichnungsindex fehlt."
                    : indizes.All(i => Zeichnungsindex.IstOffen(i.Index)) ? Indexregeln.OffenMeldung
                    : "Kein Zeichnungsindex ist freigegeben.";
            }
        }
        else if (Zeichnungsindex.IstOffen(bestellterIndex))
        {
            fehlt["index"] = Indexregeln.OffenMeldung;
        }
        else if (indizes.FirstOrDefault(i => string.Equals(i.Index, bestellterIndex.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } zeile)
        {
            fehlt["index"] = $"Den bestellten Index {bestellterIndex.Trim()} gibt es am Artikel nicht.";
        }
        else if (zeile.Status != Indexstatus.Freigegeben)
        {
            fehlt["index"] = $"Der bestellte Index {zeile.Index} ist {Indexregeln.Text(zeile.Status)}, nicht freigegeben.";
        }
        return fehlt;
    }

    public static string? Gewichtsfehler(decimal? kg) =>
        kg is <= 0 or > GewichtMaxKg ? $"Das Gewicht laut Zeichnung liegt zwischen 0 und {GewichtMaxKg:#,##0} kg." : null;

    /// <summary>
    /// Wer den Vorartikel erfasst hat, darf ihn berichtigen, solange er weder freigegeben noch gesperrt ist; wer Artikel ändern
    /// darf (Kalkulation, Arbeitsvorbereitung), jeden.
    /// </summary>
    /// <param name="selbstErfasst">Selbst erfasst und noch in keinem Beleg (z. B. einer Kalkulation).</param>
    public static bool DarfBerichtigen(Artikelstatus status, bool gesperrt, bool selbstErfasst, bool darfAendern) =>
        status == Artikelstatus.Vorartikel && !gesperrt && (selbstErfasst || darfAendern);

    /// <summary>So lange gilt ein Artikel als frisch angelegt und lässt sich bei einem Irrtum noch löschen.</summary>
    public const int FrischStunden = 24;

    /// <summary>
    /// Warum sich ein Artikel nicht löschen lässt (F13, Konzept 3.5); null = frisch angelegt und nie zum Auftrag freigegeben. Ob er
    /// verwendet wird (Chargen, Zuschnitte, Belege), prüft der Aufrufer zusätzlich.
    /// </summary>
    /// <param name="indexFreigaben">Zeitpunkte der Indexfreigaben; eine nach dem Anlegen gehört zu jeder Freigabe zum Auftrag.</param>
    public static string? Loeschhindernis(Artikelstatus status, DateTimeOffset erstelltAm, DateTimeOffset? angefragtAm, IEnumerable<DateTimeOffset?> indexFreigaben, DateTimeOffset jetzt)
    {
        ArgumentNullException.ThrowIfNull(indexFreigaben);
        return status == Artikelstatus.Archiviert ? "ist archiviert und bleibt als Nachweis"
            : indexFreigaben.Any(f => f > erstelltAm) ? "ist nach einer Freigabe Nachweis und bleibt"
            : angefragtAm > erstelltAm ? "wurde schon wieder angefragt"
            : jetzt - erstelltAm > TimeSpan.FromHours(FrischStunden) ? $"ist länger als {FrischStunden} Stunden im Stamm"
            : null;
    }

    /// <summary>
    /// Warum ein Vorartikel seine Anfrageposition überlebt, auch wenn er in keinem Beleg steht; null = er entfällt mit ihr (Konzept 11.3). Anders als beim
    /// <see cref="Loeschhindernis"/> zählt sein Alter nicht: Dass er nur durch diese Position entstand, weiß der Aufrufer.
    /// </summary>
    public static string? Verbleib(Artikelstatus status, bool gesperrt, IReadOnlyCollection<IIndexzeile> indizes) =>
        status == Artikelstatus.Freigegeben ? "Er ist freigegeben."
        : status == Artikelstatus.Archiviert ? "Er ist archiviert."
        : gesperrt ? "Er ist gesperrt."
        : indizes.FirstOrDefault(i => i.Status != Indexstatus.InArbeit) is { } i ? $"Index {i.Index} ist {Indexregeln.Text(i.Status)}."
        : null;

    /// <summary>Dasselbe für eine einzelne Indexzeile an einem älteren Artikel. Der letzte Index bleibt immer: Ohne ihn wäre es kein Zeichnungsteil mehr.</summary>
    public static string? IndexVerbleib(IIndexzeile zeile, int anzahl)
    {
        ArgumentNullException.ThrowIfNull(zeile);
        return zeile.Status != Indexstatus.InArbeit ? $"Er ist {Indexregeln.Text(zeile.Status)}." : anzahl < 2 ? "Er ist der einzige am Artikel." : null;
    }

    /// <summary>Sperren braucht einen Grund; eine Sperre ohne Grund aus der Zeit davor (<paramref name="schonGesperrt"/>) bleibt gültig.</summary>
    public static string? Sperrgrundfehler(bool gesperrt, bool schonGesperrt, string? grund) =>
        !gesperrt ? null
        : string.IsNullOrWhiteSpace(grund) ? (schonGesperrt ? null : "Der Sperrgrund fehlt.")
        : grund.Trim().Length > Artikelregeln.SperrgrundMaxLaenge ? $"Der Sperrgrund darf höchstens {Artikelregeln.SperrgrundMaxLaenge} Zeichen haben."
        : null;

    /// <summary>Stichtag der Archivvorschläge: seit diesem Zeitpunkt wurde der Vorartikel weder angefragt noch geändert.</summary>
    public static DateTimeOffset Archivgrenze(DateTimeOffset jetzt, int monate) => jetzt.AddMonths(-monate);
}
