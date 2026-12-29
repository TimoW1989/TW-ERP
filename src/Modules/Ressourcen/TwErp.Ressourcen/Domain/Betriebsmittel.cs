using System.Text.RegularExpressions;
using TwErp.Kernel.Mengen;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Ressourcen.Domain;

/// <summary>Stammdaten eines Betriebsmittels, wie der Anwender sie eingibt (Arbeitsplatz als Nummer, ohne Prüfung des Bezugs).</summary>
public sealed record Betriebsmittelwerte(
    string? Nummer,
    string? Bezeichnung,
    string? Art,
    string? Status,
    string? Eigentum,
    string? Kunde,
    string? Kundenkennzeichnung,
    string? Standort,
    DateOnly? FaelligAm,
    decimal? StandmengeWert,
    string? StandmengeEinheit,
    decimal? AnschaffungswertEuro,
    string? Bemerkung,
    int? FormatLaengeMm = null,
    int? FormatBreiteMm = null,
    decimal? BesaeumrandMm = null);

/// <summary>
/// Regeln für Betriebsmittel (Kern-Datenmodell Paket B2): Feldprüfung, Fristzustand und Einsetzbarkeit. Prüf- und
/// Wartungspläne, Zählerjournal und Sperrfenster kommen mit <c>instandhaltung</c> bzw. <c>plantafel</c>.
/// </summary>
public static partial class Betriebsmittelregeln
{
    /// <summary>Nummernkreis im Manifest, Format <c>BM-NNNNN</c> (nicht je Jahr: Betriebsmittel leben viele Jahre).</summary>
    public const string Nummernkreis = "ressourcen.betriebsmittel";

    public const string Nummernformat = "BM-{N:5}";

    public const int NummerMaxLaenge = 20;
    public const int BezeichnungMaxLaenge = 120;
    public const int KundeMaxLaenge = 80;
    public const int KennzeichnungMaxLaenge = 40;
    public const int StandortMaxLaenge = 80;
    public const int BemerkungMaxLaenge = 500;
    public const int MinFormatMm = 100;
    public const int MaxFormatMm = 50_000;
    public const decimal MaxBesaeumrandMm = 500m;
    public const decimal MaxAnschaffungswertEuro = 99_999_999.99m;

    /// <summary>„Bald fällig“ ab so vielen Tagen vor der Frist (einschließlich des Fristtags).</summary>
    public const int VorlaufTage = 30;

    /// <summary>Wählbare Arten. Prüfmittel führt ein eigenes Modul.</summary>
    public static IReadOnlyList<Betriebsmittelart> Arten { get; } = [.. Enum.GetValues<Betriebsmittelart>().Where(a => a != Betriebsmittelart.Pruefmittel)];

    /// <summary>Erlaubte Dimensionen der Standmenge: Stück (Schuss, Hübe, Teile), Zeit (Betriebsstunden), Länge (Schnittlänge).</summary>
    public static IReadOnlyList<Dimension> StandmengeDimensionen { get; } = [Dimension.Anzahl, Dimension.Zeit, Dimension.Laenge];

    /// <summary>Feste Einheiten, die als Standmenge wählbar sind.</summary>
    public static IReadOnlyList<Einheit> Standmengeneinheiten { get; } = [.. Einheiten.Alle.Where(e => StandmengeDimensionen.Contains(e.Dimension))];

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]*$")]
    private static partial Regex NummerMuster();

    /// <summary>Fristzustand am Stichtag: überfällig nach dem Fristtag, bald fällig ab <see cref="VorlaufTage"/> Tage davor.</summary>
    public static Fristzustand Frist(DateOnly? faelligAm, DateOnly heute) => faelligAm switch
    {
        null => Fristzustand.Keine,
        { } f when f < heute => Fristzustand.Ueberfaellig,
        { } f when f.DayNumber - heute.DayNumber <= VorlaufTage => Fristzustand.BaldFaellig,
        _ => Fristzustand.InOrdnung,
    };

    /// <summary>Einsetzbar: Status verfügbar; ein Prüfmittel mit überfälliger Frist nicht (Status bleibt unverändert).</summary>
    public static bool Einsetzbar(Betriebsmittelart art, Betriebsmittelstatus status, Fristzustand frist) =>
        status == Betriebsmittelstatus.Verfuegbar && !(art == Betriebsmittelart.Pruefmittel && frist == Fristzustand.Ueberfaellig);

    /// <summary>Lesbarer Text der Art, z. B. „Prüfmittel“.</summary>
    public static string Text(Betriebsmittelart art) => art switch
    {
        Betriebsmittelart.Pruefmittel => "Prüfmittel",
        _ => art.ToString(),
    };

    /// <summary>Lesbarer Text des Status, z. B. „Verfügbar“.</summary>
    public static string Text(Betriebsmittelstatus status) => status switch
    {
        Betriebsmittelstatus.Verfuegbar => "Verfügbar",
        Betriebsmittelstatus.Wartung => "In Wartung",
        Betriebsmittelstatus.Extern => "Extern",
        Betriebsmittelstatus.Gesperrt => "Gesperrt",
        _ => "Ausgemustert",
    };

    /// <summary>Lesbarer Text des Eigentums.</summary>
    public static string Text(Eigentum eigentum) => eigentum == Eigentum.Kunde ? "Kundeneigentum" : "Eigen";

    /// <summary>Feldfehler; Schlüssel sind die JSON-Felder der API. Eine leere Nummer ist erlaubt (Vorschlag aus dem Nummernkreis).</summary>
    public static Dictionary<string, string> Pruefe(Betriebsmittelwerte w)
    {
        ArgumentNullException.ThrowIfNull(w);
        var fehler = new Dictionary<string, string>();
        if (w.Nummer is { } n && (n.Length > NummerMaxLaenge || !NummerMuster().IsMatch(n)))
        {
            fehler["nummer"] = $"Die Nummer hat höchstens {NummerMaxLaenge} Zeichen: Buchstaben, Ziffern, Punkt, Bindestrich, Unterstrich (leer = nächste Nummer, z. B. BM-00012).";
        }
        if (string.IsNullOrWhiteSpace(w.Bezeichnung) || w.Bezeichnung.Trim().Length > BezeichnungMaxLaenge)
        {
            fehler["bezeichnung"] = $"Die Bezeichnung fehlt oder ist länger als {BezeichnungMaxLaenge} Zeichen.";
        }
        if (!Gueltig<Betriebsmittelart>(w.Art))
        {
            fehler["art"] = "Die Art wählen: Werkzeug, Vorrichtung, Form, Pressform oder Sonstiges.";
        }
        else if (w.Art == nameof(Betriebsmittelart.Pruefmittel))
        {
            fehler["art"] = "Prüfmittel haben eine eigene Seite: bitte in PM01 anlegen.";
        }
        else if (w.Art == nameof(Betriebsmittelart.Pressform))
        {
            foreach (var (feld, mass, name) in new[] { ("formatLaengeMm", w.FormatLaengeMm, "Länge"), ("formatBreiteMm", w.FormatBreiteMm, "Breite") })
            {
                if (mass is not (>= MinFormatMm and <= MaxFormatMm))
                {
                    fehler[feld] = $"Die {name} des Pressformats fehlt oder liegt nicht zwischen 100 und 50.000 mm.";
                }
            }
            if (w.BesaeumrandMm is { } rand)
            {
                if (rand < 0m || rand > MaxBesaeumrandMm || decimal.Round(rand, 1) != rand)
                {
                    fehler["besaeumrandMm"] = "Der Besäumrand muss zwischen 0 und 500 mm je Seite liegen (eine Nachkommastelle) oder leer bleiben (= Vorgabe aus OMB2).";
                }
                else if (2 * rand >= Math.Min(w.FormatLaengeMm ?? MaxFormatMm, w.FormatBreiteMm ?? MaxFormatMm))
                {
                    fehler["besaeumrandMm"] = "Der Besäumrand ist breiter als die Platte.";
                }
            }
        }
        if (!Gueltig<Betriebsmittelstatus>(w.Status))
        {
            fehler["status"] = "Den Status wählen: verfügbar, in Wartung, extern, gesperrt oder ausgemustert.";
        }
        if (!Gueltig<Eigentum>(w.Eigentum))
        {
            fehler["eigentum"] = "Das Eigentum wählen: eigen oder Kundeneigentum.";
        }
        else if (w.Eigentum == nameof(Contracts.Eigentum.Kunde))
        {
            if (string.IsNullOrWhiteSpace(w.Kunde))
            {
                fehler["kunde"] = "Bei Kundeneigentum den Kunden angeben (Kundennummer oder Name).";
            }
            else if (w.Kunde.Trim().Length > KundeMaxLaenge)
            {
                fehler["kunde"] = $"Der Kunde hat höchstens {KundeMaxLaenge} Zeichen.";
            }
            if (w.Kundenkennzeichnung?.Trim().Length > KennzeichnungMaxLaenge)
            {
                fehler["kundenkennzeichnung"] = $"Die Kennzeichnung des Kunden hat höchstens {KennzeichnungMaxLaenge} Zeichen.";
            }
        }
        if (w.Standort?.Trim().Length > StandortMaxLaenge)
        {
            fehler["standort"] = $"Der Standort hat höchstens {StandortMaxLaenge} Zeichen.";
        }
        if (w.Bemerkung?.Trim().Length > BemerkungMaxLaenge)
        {
            fehler["bemerkung"] = $"Die Bemerkung hat höchstens {BemerkungMaxLaenge} Zeichen.";
        }
        if (w.StandmengeWert is { } wert)
        {
            if (wert <= 0m || wert > 1_000_000_000m)
            {
                fehler["standmengeWert"] = "Die Standmenge muss größer als 0 sein (leer = ohne Angabe).";
            }
            if (Einheiten.Finde(w.StandmengeEinheit) is not { } e || !StandmengeDimensionen.Contains(e.Dimension))
            {
                fehler["standmengeEinheit"] = "Die Einheit der Standmenge wählen: Stück, Zeit (z. B. h) oder Länge (z. B. m).";
            }
        }
        if (w.AnschaffungswertEuro is { } a && (a < 0m || a > MaxAnschaffungswertEuro))
        {
            fehler["anschaffungswertEuro"] = "Der Anschaffungswert liegt zwischen 0 und 99.999.999,99 €.";
        }
        return fehler;
    }

    private static bool Gueltig<T>(string? wert)
        where T : struct, Enum =>
        wert is not null && !int.TryParse(wert, out _) && Enum.TryParse<T>(wert, ignoreCase: false, out _);

    /// <summary>Höchste Laufnummer im Format <c>BM-NNNNN</c> (Startwert des Nummernkreises).</summary>
    public static long HoechsteLaufnummer(IEnumerable<string> vorhandene)
    {
        ArgumentNullException.ThrowIfNull(vorhandene);
        return vorhandene.Select(n => Kernel.Nummern.Nummernformat.Laufnummer(Nummernformat, 0, n) ?? 0).DefaultIfEmpty(0).Max();
    }
}
