using TwErp.Material.Contracts;

namespace TwErp.Material.Domain;

/// <summary>Woher eine Angabe kommt; danach richtet sich, wohin die Meldung springt.</summary>
public enum Angabenquelle
{
    Artikel,

    /// <summary>Hängt am Einzelfall und fehlt an der Position.</summary>
    Position,

    Charge,

    /// <summary>Aus Maß, Dichte und Umrechnung.</summary>
    Gerechnet,

    /// <summary>Ohne Wert im Vertrag; steht nur im Katalog, damit sichtbar ist, dass es nie gedruckt wird.</summary>
    Betriebsintern,
}

/// <summary>Eine Angabe des festen Katalogs. Neue entstehen nur hier, mit Test.</summary>
/// <param name="Zeile">1 Was, 2 Stand und Maß, 3 Lieferung; 0 = steht im Mengenfeld des Belegs.</param>
/// <param name="Feld">Feld am Artikel für den Sprung.</param>
/// <param name="Bedingung">Was „Pflicht mit Bedingung“ hier heißt.</param>
public sealed record Belegangabe(string Kennung, string Beschriftung, string BeschriftungEn, int Zeile, Angabenquelle Quelle, string? Feld = null, string Bedingung = "wenn gepflegt")
{
    /// <summary>Schließt mit Leerzeichen an die vorige Angabe an.</summary>
    public bool Anschluss { get; init; }

    /// <summary>Fehlt „Pflicht mit Bedingung“ und die Bedingung trifft zu, hält das an. Bei „wenn gepflegt“ kann nichts fehlen.</summary>
    public bool Pruefbar => Kennung is "charge" or "flaeche" or "gewicht" or "bezugsteil" or "umfang";
}

/// <summary>Regel einer Angabe in einer Vorlage: Stufen in der Reihenfolge von <see cref="Belegkatalog.Spalten"/>.</summary>
public sealed record Belegregel(string Angabe, IReadOnlyList<Angabenstufe> Stufen)
{
    public Angabenstufe Stufe(Belegzweck zweck) => Stufen[Belegkatalog.Spalte(zweck)];

    /// <summary>Gleichheit nach Inhalt; Listen vergleicht ein Record sonst nach Verweis.</summary>
    public bool Gleich(Belegregel andere) => andere is not null && Angabe == andere.Angabe && Stufen.SequenceEqual(andere.Stufen);
}

/// <summary>Welche Angabe je Vorlage auf welchen Beleg gehört (Konzept Belegangaben, Abschnitt 3). Vorgabe im Code, je Mandant übersteuerbar.</summary>
public static class Belegkatalog
{
    /// <summary>Stand der Vorgabe; steigt, wenn sich eine Regel im Code ändert.</summary>
    public const int Stand = 3;

    /// <summary>Spalten der Matrix. Die Gutschrift folgt der Rechnung.</summary>
    public static IReadOnlyList<Belegzweck> Spalten { get; } =
        [Belegzweck.Lieferantenanfrage, Belegzweck.Bestellung, Belegzweck.Angebot, Belegzweck.Auftragsbestaetigung, Belegzweck.Lieferschein, Belegzweck.Rechnung];

    public static int Spalte(Belegzweck zweck) => zweck == Belegzweck.Gutschrift ? 5 : (int)zweck;

    public static bool AnLieferanten(Belegzweck zweck) => zweck is Belegzweck.Lieferantenanfrage or Belegzweck.Bestellung;

    /// <summary>Reihenfolge = Druckreihenfolge der Vorgabe.</summary>
    public static IReadOnlyList<Belegangabe> Angaben { get; } =
    [
        new("bezugsteil", "Bezugsteil", "Reference part", 1, Angabenquelle.Position, Bedingung: "wenn die Leistung eine eigene Position ist"),
        new("umfang", "Umfang", "Scope", 2, Angabenquelle.Position, Bedingung: "wenn die Leistung eine eigene Position ist"),
        new("werkstoff", "Werkstoff", "Material", 1, Angabenquelle.Artikel, "werkstoff"),
        new("farbton", "Farbton", "Colour shade", 1, Angabenquelle.Artikel, "farbe"),
        new("zustand", "Zustand", "Condition", 1, Angabenquelle.Artikel, "zustand") { Anschluss = true },
        new("farbe", "Farbe und Sorte", "Colour and grade", 1, Angabenquelle.Artikel, "farbe") { Anschluss = true },
        new("rezyklat", "Neuware oder Regenerat", "Virgin or recycled", 1, Angabenquelle.Artikel, "rezyklat"),
        new("glanzgrad", "Glanzgrad", "Gloss", 1, Angabenquelle.Artikel, "glanzgrad"),
        new("plattenoberflaeche", "Oberfläche", "Surface", 1, Angabenquelle.Artikel, "oberflaeche"),
        new("norm", "Norm", "Standard", 1, Angabenquelle.Artikel, "norm"),
        new("ausfuehrung", "Ausführung", "Finish", 1, Angabenquelle.Artikel, "ausfuehrung"),
        new("beschichtung", "Oberfläche oder Beschichtung", "Surface or coating", 1, Angabenquelle.Artikel, "beschichtung", "wenn Zeichnung oder Artikel eine nennt"),
        new("herstellertyp", "Hersteller und Teilenummer", "Manufacturer and type", 1, Angabenquelle.Artikel, "herstellerTeilenummer"),
        new("zeichnung", "Zeichnung mit Index", "Drawing with revision", 2, Angabenquelle.Artikel, "zeichnungsnummer"),
        new("form", "Form und Querschnitt", "Shape and section", 2, Angabenquelle.Artikel, "mass1"),
        new("masse", "Maße L × B × D", "Dimensions L × W × T", 2, Angabenquelle.Artikel, "laenge"),
        new("dickentoleranz", "Dickentoleranz", "Thickness tolerance", 2, Angabenquelle.Artikel, "dickentoleranzMm") { Anschluss = true },
        new("laenge", "Länge", "Length", 2, Angabenquelle.Artikel, "laenge"),
        new("kanten", "Kanten", "Edges", 2, Angabenquelle.Artikel, "kantenausfuehrung"),
        new("stueckzahl", "Stückzahl", "Number of pieces", 0, Angabenquelle.Position),
        new("kundenSachnummer", "Kunden-Sachnummer", "Customer part number", 2, Angabenquelle.Artikel, "kundenSachnummer"),
        new("kundenbestellung", "Bestellung des Kunden", "Customer order", 2, Angabenquelle.Position, Bedingung: "wenn der Kunde eine nennt"),
        new("flaeche", "Fläche", "Area", 3, Angabenquelle.Gerechnet, "laenge", "wenn der Preis je m² gilt"),
        new("gewicht", "Gewicht", "Weight", 3, Angabenquelle.Gerechnet, "stueckgewichtKg", "wenn der Preis je kg gilt"),
        new("gebinde", "Gebinde", "Packaging unit", 3, Angabenquelle.Gerechnet, "einheiten"),
        new("charge", "Charge", "Batch", 3, Angabenquelle.Charge, Bedingung: "wenn chargenpflichtig"),
        new("zeugnis", "Zeugnis", "Certificate", 3, Angabenquelle.Position, Bedingung: "wenn gefordert"),
        new("artikelnummer", "Unsere Artikelnummer", "Our article number", 3, Angabenquelle.Artikel, "nummer"),
        new(Plattennummer, "Nummer unserer Platte (Zuschnitt nach Maß)", "Our sheet number (cut to size)", 3, Angabenquelle.Artikel),
        new("ausgangsdicke", "Ausgangsdicke, Abtrag, Pressprogramm", "Raw thickness", 3, Angabenquelle.Betriebsintern),
        new("kunde", "Kunde des Teils, andere Kunden", "Customer of the part", 3, Angabenquelle.Betriebsintern),
        new("betriebsintern", "Kosten, Einkaufspreis, Nachlass, Zeiten, Lieferant", "Internal data", 3, Angabenquelle.Betriebsintern),
    ];

    private static readonly Dictionary<string, Belegangabe> NachKennung = Angaben.ToDictionary(a => a.Kennung, StringComparer.Ordinal);

    public static Belegangabe? Finde(string? kennung) => kennung is null ? null : NachKennung.GetValueOrDefault(kennung);

    /// <summary>Entschieden am 23.12.2026: Diese Angaben des Zuschnitts lassen sich nicht abschwächen.</summary>
    public static IReadOnlyList<string> FestAmZuschnitt { get; } = ["werkstoff", "farbe", "rezyklat", "plattenoberflaeche", "stueckzahl", "masse", "kanten"];

    // Spalten: Lieferantenanfrage, Bestellung, Angebot, Auftragsbestätigung, Lieferschein, Rechnung. B = Pflicht mit Bedingung.
    private static readonly (string, string)[] Allgemein =
    [
        ("kundenSachnummer", "I I S B B B"),
        ("kundenbestellung", "- - - B B B"),
        ("charge", "- - - - B -"),
        ("zeugnis", "S B S B B -"),
        ("artikelnummer", "S P S P P P"),
        ("kunde", "I I I I I I"),
        ("betriebsintern", "I I I I I I"),
    ];

    private static readonly (string, string)[] Granulat =
        [("werkstoff", "P P P P P P"), ("farbe", "P P P P P S"), ("rezyklat", "P P P P P P"), ("herstellertyp", "S B I I I I"), ("gebinde", "S P S S P -")];

    private static readonly (string, string)[] Mahlgut =
        [("werkstoff", "P P P P P P"), ("farbe", "P P P P P P"), ("rezyklat", "P P P P P P"), ("gebinde", "S P S S P -")];

    private static readonly (string, string)[] Pulverlack =
        [("farbton", "P P P P P P"), ("glanzgrad", "P P S S S -"), ("herstellertyp", "S B I I I I"), ("gebinde", "S P - - P -")];

    private static readonly (string, string)[] Stange =
    [
        ("werkstoff", "P P P P P P"), ("zustand", "S B S B B S"), ("ausfuehrung", "S B S S S -"), ("norm", "S S - - - -"), ("form", "P P P P P P"), ("laenge", "S P S P P S"),
        ("gewicht", "S S S S P B"),
    ];

    private static readonly (string, string)[] Blech =
    [
        ("werkstoff", "P P P P P P"), ("zustand", "S B S B B S"), ("ausfuehrung", "P P P P P S"), ("norm", "S S - - - -"), ("masse", "P P P P P P"), ("gewicht", "S S S S P B"),
    ];

    private static readonly (string, string)[] Platte =
    [
        ("werkstoff", "P P P P P P"), ("farbe", "P P P P P P"), ("rezyklat", "P P P P P P"), ("plattenoberflaeche", "P P P P P P"), ("masse", "P P P P P P"), ("dickentoleranz", "S S S S S -"),
        ("flaeche", "- S S S P B"), ("gewicht", "- S S S P B"), ("ausgangsdicke", "I I I I I I"),
    ];

    private static readonly (string, string)[] Extrusionsprofil =
    [
        ("werkstoff", "- - P P P P"), ("farbe", "- - P P P P"), ("rezyklat", "- - P P P P"), ("zeichnung", "- - B B B B"), ("laenge", "- - P P P S"), ("gewicht", "- - S S P B"),
    ];

    // Die Nummer unserer Platte sagt dem Kunden nichts und ist ab Werk aus; wer sie drucken will, stellt das in OMB1 ein. Die eigene Nummer steht allgemein.
    private static readonly (string, string)[] Zuschnitt =
    [
        ("werkstoff", "P P P P P P"), ("zustand", "S S S S S S"), ("farbe", "P P P P P P"), ("rezyklat", "P P P P P P"), ("plattenoberflaeche", "P P P P P P"), ("stueckzahl", "P P P P P P"),
        ("masse", "P P P P P P"), ("dickentoleranz", "S S S B B -"), ("kanten", "P P P P P S"), ("flaeche", "- S B B S B"), ("gewicht", "- S S S P B"), (Plattennummer, "- - - - - -"),
        ("ausgangsdicke", "I I I I I I"),
    ];

    private static readonly (string, string)[] Fertigteil =
        [("werkstoff", "P P P P S S"), ("zustand", "S B S B S -"), ("beschichtung", "B B B B S S"), ("zeichnung", "P P P P P P"), ("gewicht", "S S - - S -")];

    private static readonly (string, string)[] Spritzgussteil = [.. Fertigteil, ("farbe", "P P P P P S"), ("rezyklat", "P P P P P S")];

    // Der Werkstoff einer Baugruppe steht an ihren Einzelteilen; am Kopf ist er eine Zugabe.
    private static readonly (string, string)[] Baugruppe =
        [("werkstoff", "S S S S S S"), ("beschichtung", "B B B B S S"), ("zeichnung", "P P P P P P"), ("gewicht", "S S - - S -")];

    private static readonly (string, string)[] Schweissbaugruppe =
        [("werkstoff", "S S S S S S"), ("beschichtung", "B B B B S S"), ("zeichnung", "P P P P P P"), ("gewicht", "S S S S P -")];

    private static readonly (string, string)[] Handelsware =
        [("werkstoff", "S S S S S S"), ("norm", "P P P P P P"), ("ausfuehrung", "S S S S S S"), ("herstellertyp", "S B S S S -"), ("gebinde", "S B S S S -")];

    private static readonly (string, string)[] Betriebsstoff = [("herstellertyp", "S B - - - -"), ("gebinde", "S P - - - -")];

    private static readonly (string, string)[] Fremdleistung = [("bezugsteil", "P P B B - B"), ("umfang", "P P B B - B")];

    private static readonly (string, string)[] Nebenleistung = [("bezugsteil", "- - P P - P"), ("umfang", "- - P P - P")];

    private static readonly (string Vorlage, (string, string)[] Eigene)[] Zuordnung =
    [
        ("granulat", Granulat), ("masterbatch", Granulat), ("eigenmischung", Granulat), ("pulverlack", Pulverlack), ("mahlgut", Mahlgut),
        ("stange", Stange), ("rohr", Stange), ("profil", Stange), ("blech", Blech), ("platte-zukauf", Platte), ("pressplatte", Platte), ("extrusionsprofil", Extrusionsprofil),
        (Zuschnittvorlage, Zuschnitt), ("drehteil", Fertigteil), ("fraesteil", Fertigteil), ("blechteil", Fertigteil), ("spritzgussteil", Spritzgussteil), ("fertigteil-sonstig", Fertigteil),
        ("montagebaugruppe", Baugruppe), ("schweissbaugruppe", Schweissbaugruppe), ("handelsware", Handelsware), ("betriebsstoff", Betriebsstoff), ("verpackung", []),
        ("fremdleistung", Fremdleistung), ("nebenleistung", Nebenleistung),
    ];

    private static readonly Dictionary<string, IReadOnlyList<Belegregel>> Vorgaben = Zuordnung.ToDictionary(v => v.Vorlage, v => Zusammen(v.Eigene), StringComparer.Ordinal);

    public const string Zuschnittvorlage = "zuschnitt";

    /// <summary>Nur beim Zuschnitt nach Maß; der Standardzuschnitt hat eine eigene Artikelnummer.</summary>
    public const string Plattennummer = "plattennummer";

    private const string Artikelnummer = "artikelnummer";

    // Bis Stand 2 galt „Unsere Artikelnummer“ beim Zuschnitt auch für die Nummer der Platte.
    private const string ArtikelnummerBisStand2 = "S S - P P P";

    /// <summary>Vorgabe im Code, in Druckreihenfolge.</summary>
    public static IReadOnlyList<Belegregel> Vorgabe(string vorlage) => Vorgaben.GetValueOrDefault(vorlage) ?? [];

    /// <summary>
    /// Regeln eines Mandanten über der Vorgabe: seine Reihenfolge zuerst, Angaben, die er noch nicht kennt, hinten. Feste Grenzen gelten auch dann, wenn eine
    /// gespeicherte Zeile ihnen widerspricht.
    /// </summary>
    public static IReadOnlyList<Belegregel> Wirksam(string vorlage, IReadOnlyList<Belegregel> eigene)
    {
        ArgumentNullException.ThrowIfNull(eigene);
        var vorgabe = Vorgabe(vorlage);
        eigene = Getrennt(vorlage, eigene);
        var nach = vorgabe.ToDictionary(r => r.Angabe, StringComparer.Ordinal);
        return [.. eigene.Where(e => nach.ContainsKey(e.Angabe) && e.Stufen.Count == Spalten.Count)
            .Select(e => e with { Stufen = [.. e.Stufen.Select((s, i) => Grenze(vorlage, e.Angabe, nach[e.Angabe].Stufen[i], s) is null ? s : nach[e.Angabe].Stufen[i])] }),
            .. vorgabe.Where(v => eigene.All(e => e.Angabe != v.Angabe))];
    }

    /// <summary>
    /// Vor der Trennung gespeicherte Regeln des Zuschnitts: Was der Mandant selbst eingestellt hat, gilt für beide Nummern weiter; wo er bei der alten Vorgabe
    /// geblieben ist, gilt die neue.
    /// </summary>
    private static IReadOnlyList<Belegregel> Getrennt(string vorlage, IReadOnlyList<Belegregel> eigene)
    {
        if (vorlage != Zuschnittvorlage || eigene.Any(e => e.Angabe == Plattennummer)
            || eigene.FirstOrDefault(e => e.Angabe == Artikelnummer) is not { } alt || alt.Stufen.Count != Spalten.Count)
        {
            return eigene;
        }
        IReadOnlyList<Angabenstufe> bisher = [.. ArtikelnummerBisStand2.Split(' ').Select(Stufe)];
        Belegregel Neu(string angabe) => new(angabe, [.. Vorgabe(vorlage).First(r => r.Angabe == angabe).Stufen.Select((s, i) => alt.Stufen[i] == bisher[i] ? s : alt.Stufen[i])]);
        return [.. eigene.SelectMany(e => ReferenceEquals(e, alt) ? [Neu(Artikelnummer), Neu(Plattennummer)] : new[] { e })];
    }

    /// <summary>Feldfehler eines neuen Stands: unbekannte oder doppelte Angaben und verletzte feste Grenzen.</summary>
    public static Dictionary<string, string> Pruefe(string vorlage, IReadOnlyList<Belegregel> neu)
    {
        ArgumentNullException.ThrowIfNull(neu);
        var fehler = new Dictionary<string, string>();
        var vorgabe = Vorgabe(vorlage).ToDictionary(r => r.Angabe, StringComparer.Ordinal);
        var gesehen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < neu.Count; i++)
        {
            var feld = $"regeln[{i}]";
            if (!vorgabe.TryGetValue(neu[i].Angabe, out var bisher))
            {
                fehler[feld] = $"Die Angabe „{neu[i].Angabe}“ gibt es bei dieser Vorlage nicht.";
            }
            else if (!gesehen.Add(neu[i].Angabe))
            {
                fehler[feld] = $"{Finde(neu[i].Angabe)!.Beschriftung} steht doppelt.";
            }
            else if (neu[i].Stufen.Count != Spalten.Count || neu[i].Stufen.Any(s => !Enum.IsDefined(s)))
            {
                fehler[feld] = $"{Finde(neu[i].Angabe)!.Beschriftung} braucht für jede Belegart eine Stufe.";
            }
            else if (neu[i].Stufen.Select((s, j) => Grenze(vorlage, bisher.Angabe, bisher.Stufen[j], s)).FirstOrDefault(g => g is not null) is { } grenze)
            {
                fehler[feld] = grenze;
            }
        }
        return fehler;
    }

    /// <summary>Warum sich diese Stufe nicht so ändern lässt; null = erlaubt.</summary>
    public static string? Grenze(string vorlage, string angabe, Angabenstufe vorgabe, Angabenstufe neu)
    {
        var name = Finde(angabe)?.Beschriftung ?? angabe;
        return vorgabe == neu ? null
            : vorgabe == Angabenstufe.Intern ? $"{name} ist nur intern und lässt sich auf diesem Beleg nicht drucken."
            : vorlage == Zuschnittvorlage && vorgabe == Angabenstufe.Pflicht && FestAmZuschnitt.Contains(angabe) ? $"{name} ist beim Zuschnitt auf diesem Beleg fest vorgeschrieben."
            : null;
    }

    /// <summary>Eigene Zeilen gehen den allgemeinen vor; gedruckt wird in der Reihenfolge des Katalogs.</summary>
    private static IReadOnlyList<Belegregel> Zusammen((string Angabe, string Stufen)[] eigene)
    {
        var zeilen = eigene.Concat(Allgemein.Where(a => eigene.All(e => e.Item1 != a.Item1))).ToDictionary(z => z.Item1, z => z.Item2, StringComparer.Ordinal);
        return [.. Angaben.Where(a => zeilen.ContainsKey(a.Kennung)).Select(a => new Belegregel(a.Kennung, [.. zeilen[a.Kennung].Split(' ').Select(Stufe)]))];
    }

    private static Angabenstufe Stufe(string zeichen) => zeichen switch
    {
        "P" => Angabenstufe.Pflicht,
        "B" => Angabenstufe.Bedingt,
        "S" => Angabenstufe.Sinnvoll,
        "I" => Angabenstufe.Intern,
        "-" => Angabenstufe.Entfaellt,
        _ => throw new ArgumentOutOfRangeException(nameof(zeichen), zeichen, "Unbekannte Stufe."),
    };
}
