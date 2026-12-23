using TwErp.Kernel.Mengen;

namespace TwErp.Material.Domain;

/// <summary>Regel eines Feldes in einer Vorlage (Konzept Artikelanlage 3.2).</summary>
public enum Feldregel
{
    /// <summary>Das Feld gibt es bei dieser Vorlage nicht; ein Wert wird abgelehnt.</summary>
    Entfaellt,

    Kann,

    Pflicht,

    /// <summary>Vom System vorbelegt oder berechnet, änderbar.</summary>
    Vorbelegt,

    /// <summary>Vom System gesetzt und nicht änderbar (Standardzuschnitt: von der Platte).</summary>
    Fest,
}

/// <summary>
/// Vorlage = Ausprägung innerhalb der Artikelart (Platte und Profil sind beide Eigenhalbzeug). Feste Liste im Code; die Kennung
/// steht am Artikel. <paramref name="Formen"/>: erlaubte Formen, die erste ist die Vorgabe.
/// </summary>
/// <param name="Felder">JSON-Feldname → Regel; nicht genannte Felder sind Kann.</param>
public sealed record Artikelvorlage(string Kennung, Artikelart Art, string Bezeichnung, IReadOnlyList<Halbzeugform> Formen,
    string Basiseinheit, string Lagereinheit, IReadOnlyDictionary<string, Feldregel> Felder)
{
    /// <summary>Vorschlag der geführten Anlage, null = keine eigene Einkaufseinheit.</summary>
    public string? Einkaufseinheit { get; init; }

    /// <summary>Vorschlag der geführten Anlage, null = wie Lagereinheit.</summary>
    public string? Verkaufseinheit { get; init; }

    /// <summary>Die geführte Anlage bietet nur Kunststoffe an (Pressplatte, Granulat …); geprüft wird das nicht.</summary>
    public bool NurKunststoff { get; init; }

    public Feldregel Regel(string feld) => Felder.GetValueOrDefault(feld, Feldregel.Kann);
}

/// <summary>Werte, die eine Vorlage prüft; Name = JSON-Feld der Eingabe.</summary>
public sealed record Vorlagenwerte(
    Halbzeugform? Form, Masse Masse, bool HatWerkstoff, bool Kunststoff, string? Sorte, string? Farbe, bool HatDichte,
    string? Ausgangsartikel, decimal? Endstaerke, Oberflaeche? Oberflaeche, string? Zeichnungsnummer, string? Kunde, string? KundenSachnummer,
    decimal? StueckgewichtKg, Rezyklatart? Rezyklat, bool? Chargenpflichtig, bool HatLaengeneinheit, string? Einkaufseinheit,
    decimal? DickentoleranzMm = null, Kantenausfuehrung? Kantenausfuehrung = null, string? HerstellerTeilenummer = null, string? Hersteller = null,
    string? Zustand = null, string? Ausfuehrung = null, string? Beschichtung = null, string? Farbton = null, Glanzgrad? Glanzgrad = null, string? Norm = null);

/// <summary>Die Vorlagen je Artikelart und ihre Feldregeln (Konzept Artikelanlage 2.1 und 3.2).</summary>
public static class Artikelvorlagen
{
    /// <summary>Felder, die eine Vorlage regelt (für Oberfläche und Tests vollständig).</summary>
    public static IReadOnlyList<string> Feldnamen { get; } =
    [
        "werkstoff", "sorte", "farbe", "rezyklat", "form", "laenge", "breite", "dichteGcm3", "ausgangsartikel", "endstaerke", "oberflaeche",
        "zeichnungsnummer", "kunde", "kundenSachnummer", "stueckgewichtKg", "einkaufseinheit", "chargenpflichtig",
        "dickentoleranzMm", "kantenausfuehrung", "herstellerTeilenummer", "hersteller",
        "zustand", "ausfuehrung", "beschichtung", "farbton", "glanzgrad", "norm",
    ];

    /// <summary>Kennung der Vorlage, deren Artikel immer 100 % Rezyklat sind.</summary>
    public const string Mahlgut = "mahlgut";

    private const Feldregel P = Feldregel.Pflicht, K = Feldregel.Kann, V = Feldregel.Vorbelegt, F = Feldregel.Fest, X = Feldregel.Entfaellt;

    private static readonly Halbzeugform[] Stangen = [Halbzeugform.StangeRund, Halbzeugform.StangeSechskant, Halbzeugform.StangeVierkant, Halbzeugform.Flach];

    /// <summary>Spalten der Tabelle 3.2 in der Reihenfolge von <see cref="Feldnamen"/>.</summary>
    private static Dictionary<string, Feldregel> R(params Feldregel[] regeln) =>
        Feldnamen.Zip(regeln).ToDictionary(x => x.First, x => x.Second, StringComparer.Ordinal);

    private static Artikelvorlage Teil(string kennung, Artikelart art, string bezeichnung, string basis, Dictionary<string, Feldregel> felder) =>
        new(kennung, art, bezeichnung, [Halbzeugform.Teil], basis, basis, felder);

    // Sorte und Farbe sind bei Rohstoff und Eigenhalbzeug Pflicht, sobald der Werkstoff ein Kunststoff ist (Prüfung unten).
    //                                                            Werkst Sorte Farbe Rezy Form Länge Breite Dichte Platte Endst Oberfl Zeichn Kunde Sachnr Stkgew Eink Charge Tol Kante HerstNr Herst Zust Ausf Besch Farbt Glanz Norm
    private static Dictionary<string, Feldregel> Rohstoff(Feldregel werkstoff, Feldregel glanzgrad = X) => R(werkstoff, P, P, V, V, X, X, K, X, X, X, X, X, X, X, K, V, X, X, K, K, X, X, X, X, glanzgrad, X);
    private static Dictionary<string, Feldregel> Halbzeug(Feldregel laenge, Feldregel breite, Feldregel oberflaeche, Feldregel metall = K) => R(P, K, K, V, P, laenge, breite, K, X, X, oberflaeche, X, X, X, X, K, V, X, X, K, K, metall, metall, X, X, X, metall);
    private static Dictionary<string, Feldregel> Fertigteil(Feldregel zeichnung) => R(P, K, K, V, X, X, X, X, X, X, X, zeichnung, K, K, K, K, V, X, X, X, X, K, X, K, K, K, X);

    private static readonly Dictionary<string, Feldregel> Pressplatte = R(P, P, P, V, V, P, P, K, X, X, V, X, X, X, X, K, V, X, X, X, X, X, X, X, X, X, X);
    private static readonly Dictionary<string, Feldregel> Extrusionsprofil = R(P, P, P, V, V, P, X, K, X, X, X, K, K, X, X, K, V, X, X, X, X, X, X, X, X, X, X);
    private static readonly Dictionary<string, Feldregel> Zuschnitt = R(F, F, F, F, F, P, P, F, P, K, F, X, K, K, X, K, V, K, K, X, X, X, X, X, X, X, X);
    private static readonly Dictionary<string, Feldregel> Baugruppe = R(K, X, X, X, X, X, X, X, X, X, X, P, K, K, K, K, K, X, X, X, X, X, X, K, K, K, X);
    private static readonly Dictionary<string, Feldregel> Handelsware = R(K, K, K, X, X, X, X, X, X, X, X, X, X, X, K, K, K, X, X, K, K, X, K, X, X, X, K);
    private static readonly Dictionary<string, Feldregel> Hilfsstoff = R(K, X, X, X, X, X, X, X, X, X, X, X, X, X, X, K, K, X, X, K, K, X, X, X, X, X, X);
    private static readonly Dictionary<string, Feldregel> Dienstleistung = R(X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X);

    public static IReadOnlyList<Artikelvorlage> Alle { get; } =
    [
        new("granulat", Artikelart.Rohstoff, "Granulat, Pulver", [Halbzeugform.Granulat, Halbzeugform.Pulver], "KG", "KG", Rohstoff(P)) { NurKunststoff = true },
        new("masterbatch", Artikelart.Rohstoff, "Masterbatch", [Halbzeugform.Granulat, Halbzeugform.Pulver], "KG", "KG", Rohstoff(K)),
        new("eigenmischung", Artikelart.Rohstoff, "Eigenmischung", [Halbzeugform.Granulat, Halbzeugform.Pulver], "KG", "KG", Rohstoff(P)) { NurKunststoff = true },
        new("pulverlack", Artikelart.Rohstoff, "Pulverlack", [Halbzeugform.Pulver], "KG", "KG", Rohstoff(K, K)),
        new(Mahlgut, Artikelart.Rohstoff, "Mahlgut", [Halbzeugform.Granulat, Halbzeugform.Pulver], "KG", "KG", Rohstoff(P)) { NurKunststoff = true },
        new("stange", Artikelart.Halbzeug, "Stange", Stangen, "KG", "M", Halbzeug(K, X, X)) { Einkaufseinheit = "KG" },
        new("rohr", Artikelart.Halbzeug, "Rohr", [Halbzeugform.Rohr, Halbzeugform.RohrRechteck], "KG", "M", Halbzeug(K, X, X)) { Einkaufseinheit = "KG" },
        new("profil", Artikelart.Halbzeug, "Profil", [Halbzeugform.Profil], "KG", "KG", Halbzeug(K, X, X)),
        new("blech", Artikelart.Halbzeug, "Blech", [Halbzeugform.Blech], "KG", "STK", Halbzeug(P, P, X)) { Einkaufseinheit = "KG" },
        new("platte-zukauf", Artikelart.Halbzeug, "Platte (Zukauf)", [Halbzeugform.Platte], "KG", "STK", Halbzeug(P, P, V, X)) { Einkaufseinheit = "KG", Verkaufseinheit = "M2" },
        new("pressplatte", Artikelart.Eigenhalbzeug, "Pressplatte", [Halbzeugform.Platte], "KG", "STK", Pressplatte) { Verkaufseinheit = "M2", NurKunststoff = true },
        new("extrusionsprofil", Artikelart.Eigenhalbzeug, "Extrusionsprofil", [Halbzeugform.Profil, .. Stangen, Halbzeugform.Rohr, Halbzeugform.RohrRechteck], "KG", "KG", Extrusionsprofil) { NurKunststoff = true },
        new("zuschnitt", Artikelart.Standardzuschnitt, "Standardzuschnitt", [Halbzeugform.Platte, Halbzeugform.Blech], "STK", "STK", Zuschnitt),
        Teil("drehteil", Artikelart.Fertigteil, "Drehteil", "STK", Fertigteil(P)),
        Teil("fraesteil", Artikelart.Fertigteil, "Frästeil", "STK", Fertigteil(P)),
        Teil("blechteil", Artikelart.Fertigteil, "Blechteil", "STK", Fertigteil(P)),
        Teil("spritzgussteil", Artikelart.Fertigteil, "Spritzgussteil", "STK", Fertigteil(P)) with { NurKunststoff = true },
        Teil("fertigteil-sonstig", Artikelart.Fertigteil, "Fertigteil, sonstig", "STK", Fertigteil(K)),
        Teil("montagebaugruppe", Artikelart.Baugruppe, "Montagebaugruppe", "STK", Baugruppe),
        Teil("schweissbaugruppe", Artikelart.Baugruppe, "Schweißbaugruppe", "STK", Baugruppe),
        Teil("handelsware", Artikelart.Handelsware, "Handelsware", "STK", Handelsware),
        Teil("betriebsstoff", Artikelart.Hilfsstoff, "Betriebsstoff", "KG", Hilfsstoff),
        Teil("verpackung", Artikelart.Hilfsstoff, "Verpackung", "STK", Hilfsstoff),
        Teil("fremdleistung", Artikelart.Dienstleistung, "Fremdleistung", "STK", Dienstleistung),
        Teil("nebenleistung", Artikelart.Dienstleistung, "Nebenleistung", "STK", Dienstleistung),
    ];

    public static Artikelvorlage? Finde(string? kennung) => Alle.FirstOrDefault(v => v.Kennung == kennung?.Trim());

    public static IReadOnlyList<Artikelvorlage> FuerArt(Artikelart art) => [.. Alle.Where(v => v.Art == art)];

    /// <summary>Zeichnungsteile, für die ein Vorartikel angelegt werden kann (Fertigteile und Baugruppen).</summary>
    public static bool Vorartikelfaehig(Artikelvorlage vorlage)
    {
        ArgumentNullException.ThrowIfNull(vorlage);
        return vorlage.Art is Artikelart.Fertigteil or Artikelart.Baugruppe;
    }

    /// <summary>
    /// Feldfehler nach den Regeln der Vorlage, zusätzlich zu <see cref="Artikelregeln"/>. Am Vorartikel fehlen Werkstoff und
    /// Stückgewicht noch zu Recht (<paramref name="vorartikel"/>).
    /// </summary>
    public static Dictionary<string, string> Pruefe(Artikelvorlage vorlage, Vorlagenwerte w, bool vorartikel = false)
    {
        ArgumentNullException.ThrowIfNull(vorlage);
        ArgumentNullException.ThrowIfNull(w);
        var fehler = new Dictionary<string, string>();
        if (w.Form is { } form && !vorlage.Formen.Contains(form))
        {
            fehler["form"] = $"{vorlage.Bezeichnung} hat die Form {string.Join(", ", vorlage.Formen.Select(f => Halbzeuggeometrie.Beschreibung(f).Bezeichnung))}.";
        }

        void Feld(string feld, string was, bool vorhanden, bool pflichtGilt = true)
        {
            var regel = vorlage.Regel(feld);
            if (regel == Feldregel.Pflicht && pflichtGilt && !vorhanden)
            {
                fehler.TryAdd(feld, $"{was} fehlt ({vorlage.Bezeichnung}).");
            }
            else if (regel == Feldregel.Entfaellt && vorhanden)
            {
                fehler.TryAdd(feld, $"{was} gibt es bei {vorlage.Bezeichnung} nicht; das Feld leer lassen.");
            }
        }

        Feld("werkstoff", "Der Werkstoff", w.HatWerkstoff, !vorartikel);
        var sortePflicht = vorlage.Art is not (Artikelart.Rohstoff or Artikelart.Eigenhalbzeug) || w.Kunststoff;
        Feld("sorte", "Die Sorte", w.Sorte is not null, sortePflicht);
        Feld("farbe", "Die Farbe", w.Farbe is not null, sortePflicht);
        Feld("dichteGcm3", "Eine eigene Dichte", w.HatDichte);
        Feld("laenge", "Die Länge", w.Masse.Laenge is not null);
        Feld("breite", "Die Breite", w.Masse.Breite is not null);
        Feld("ausgangsartikel", "Der Plattenartikel, aus dem gesägt wird,", w.Ausgangsartikel is not null);
        Feld("endstaerke", "Eine Endstärke", w.Endstaerke is not null);
        Feld("oberflaeche", "Eine Oberfläche", w.Oberflaeche is not null);
        Feld("zeichnungsnummer", "Die Zeichnungsnummer", w.Zeichnungsnummer is not null);
        Feld("kunde", "Ein Kunde", w.Kunde is not null);
        Feld("kundenSachnummer", "Eine Kunden-Sachnummer", w.KundenSachnummer is not null);
        Feld("stueckgewichtKg", "Ein Stückgewicht von Hand", w.StueckgewichtKg is not null);
        Feld("einkaufseinheit", "Eine Einkaufseinheit", w.Einkaufseinheit is not null);
        Feld("chargenpflichtig", "Eine Chargenpflicht", w.Chargenpflichtig == true);
        Feld("dickentoleranzMm", "Eine Dickentoleranz", w.DickentoleranzMm is not null);
        Feld("kantenausfuehrung", "Eine Kantenausführung", w.Kantenausfuehrung is not null);
        Feld("herstellerTeilenummer", "Eine Hersteller-Teilenummer", w.HerstellerTeilenummer is not null);
        Feld("hersteller", "Ein Hersteller", w.Hersteller is not null);
        Feld("zustand", "Ein Werkstoffzustand", w.Zustand is not null);
        Feld("ausfuehrung", "Eine Ausführung", w.Ausfuehrung is not null);
        Feld("beschichtung", "Eine Beschichtung", w.Beschichtung is not null);
        Feld("farbton", "Ein Farbton", w.Farbton is not null);
        Feld("glanzgrad", "Ein Glanzgrad", w.Glanzgrad is not null);
        Feld("norm", "Eine Norm", w.Norm is not null);
        Feld("rezyklat", "Ein Regenerat-Kennzeichen", w.Rezyklat is not null and not Rezyklatart.Neuware);
        if (vorlage.Kennung == Mahlgut && w.Rezyklat is not null and not Rezyklatart.Mahlgut)
        {
            fehler["rezyklat"] = "Mahlgut trägt immer das Kennzeichen Mahlgut (100 % Regenerat).";
        }
        if (vorlage.Kennung == "extrusionsprofil" && w.Form == Halbzeugform.Profil && !w.HatLaengeneinheit)
        {
            fehler["einheiten"] = "Das Metergewicht fehlt: Umrechnung m eintragen (z. B. 1 m = 0,42 kg).";
        }
        return fehler;
    }

    /// <summary>Vorlage eines Artikels aus der Zeit vor den Vorlagen; null, wenn Art und Form sie nicht eindeutig ergeben.</summary>
    /// <remarks>Dieselbe Zuordnung steht als SQL in der Migration <c>ArtikelartenVorartikel</c>.</remarks>
    public static string? AusBestand(Artikelart art, Halbzeugform form, Rezyklatart rezyklat) => (art, form) switch
    {
        (Artikelart.Rohstoff, Halbzeugform.Granulat or Halbzeugform.Pulver) => rezyklat == Rezyklatart.Mahlgut ? "mahlgut" : "granulat",
        (Artikelart.Halbzeug, Halbzeugform.StangeRund or Halbzeugform.StangeSechskant or Halbzeugform.StangeVierkant or Halbzeugform.Flach) => "stange",
        (Artikelart.Halbzeug, Halbzeugform.Rohr or Halbzeugform.RohrRechteck) => "rohr",
        (Artikelart.Halbzeug, Halbzeugform.Profil) => "profil",
        (Artikelart.Halbzeug, Halbzeugform.Blech) => "blech",
        (Artikelart.Halbzeug, Halbzeugform.Platte) => "platte-zukauf",
        (Artikelart.Eigenhalbzeug, Halbzeugform.Platte) => "pressplatte",
        (Artikelart.Eigenhalbzeug, Halbzeugform.Blech or Halbzeugform.Granulat or Halbzeugform.Pulver or Halbzeugform.Teil) => null,
        (Artikelart.Eigenhalbzeug, _) => "extrusionsprofil",
        (Artikelart.Hilfsstoff, Halbzeugform.Teil) => "betriebsstoff",
        _ => null,
    };

    /// <summary>Basiseinheiten, zu denen ein Stückgewicht passt.</summary>
    internal static bool StueckgewichtMoeglich(string? basiseinheit) => Einheiten.Finde(basiseinheit)?.Kennung is "STK" or "KG";
}
