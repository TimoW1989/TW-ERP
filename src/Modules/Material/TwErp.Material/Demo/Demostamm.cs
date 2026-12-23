using TwErp.Material.Domain;
using TwErp.Material.Persistenz;

namespace TwErp.Material.Demo;

/// <summary>Demodaten Material im Mandanten 900: übliche Werkstoffe der Lohnfertigung und Halbzeuge je Form.</summary>
internal static class Demostamm
{
    public static IReadOnlyList<WerkstoffEingabe> Werkstoffe { get; } =
    [
        new("1.0038", "S235JR", "Baustahl", Werkstoffart.Stahl, 7.85m, "P1", "EN 10025-2", "1.0038"),
        new("1.0503", "C45", "Vergütungsstahl", Werkstoffart.Stahl, 7.85m, "P2", "EN ISO 683-1", "1.0503"),
        new("1.7225", "42CrMo4", "Vergütungsstahl legiert", Werkstoffart.Stahl, 7.85m, "P3", "EN ISO 683-2", "1.7225"),
        new("1.4301", "X5CrNi18-10", "V2A", Werkstoffart.Edelstahl, 7.9m, "M", "EN 10088-3", "1.4301"),
        new("1.4404", "X2CrNiMo17-12-2", "V4A", Werkstoffart.Edelstahl, 8.0m, "M", "EN 10088-3", "1.4404"),
        new("EN AW-6082", "EN AW-AlSi1MgMn", "AlMgSi1", Werkstoffart.Aluminium, 2.7m, "N1", "EN 573-3", "3.2315"),
        new("EN AW-5754", "EN AW-AlMg3", "AlMg3", Werkstoffart.Aluminium, 2.66m, "N1", "EN 573-3", "3.3535"),
        new("CW614N", "CuZn39Pb3", "Messing Ms58", Werkstoffart.Buntmetall, 8.47m, "N3", "EN 12164", "CW614N"),
        new("PE1000", "PE-UHMW (PE 1000)", "PE 1000", Werkstoffart.Kunststoff, 0.93m, "KW", null, null),
        new("PE500", "PE-HMW (PE 500)", "PE 500", Werkstoffart.Kunststoff, 0.95m, "KW", null, null),
        new("PP-H", "PP-H (Polypropylen Homopolymer)", "PP-H", Werkstoffart.Kunststoff, 0.91m, "KW", null, null),
        new("PA6", "PA 6 (Polyamid 6)", "PA 6", Werkstoffart.Kunststoff, 1.14m, "KT", null, null),
        new("POM-C", "POM-C (Polyoxymethylen Copolymer)", "POM-C", Werkstoffart.Kunststoff, 1.41m, "KT", null, null),
        new("PET", "PET (Polyethylenterephthalat)", "PET", Werkstoffart.Kunststoff, 1.39m, "KT", null, null),
    ];

    /// <summary>
    /// Sorten der Demo-Kunststoffe: nur REIN ist als Neuware gekennzeichnet, Schwarz, Grün, Schwarz-Bunt und Confetti-Bunt sind
    /// Rezyklat (regeneriert).
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<SorteEingabe>> Sorten { get; } = new Dictionary<string, IReadOnlyList<SorteEingabe>>
    {
        ["PE1000"] = Pe,
        ["PE500"] = Pe,
        ["PP-H"] = [new("REIN", Neuware: true, ["natur", "grau"]), new("Schwarz", Farben: ["schwarz"])],
        ["PA6"] = [new("REIN", Neuware: true, ["natur", "schwarz"])],
        ["POM-C"] = [new("REIN", Neuware: true, ["natur", "schwarz"])],
        ["PET"] = [new("REIN", Neuware: true, ["natur", "schwarz"])],
    };

    private static IReadOnlyList<SorteEingabe> Pe =>
    [
        new("REIN", Neuware: true, ["natur"]),
        new("Schwarz", Farben: ["schwarz"]),
        new("Grün", Farben: ["grün"]),
        new("Schwarz-Bunt", Farben: ["schwarz"]),
        new("Confetti-Bunt", Farben: ["bunt"]),
    ];

    /// <summary>Kunde der Demo-Zeichnungsteile (erfunden).</summary>
    private const string Kunde = "Demokunde 10001";

    /// <summary>
    /// Artikel je Art mit Nummern aus ihrem Kreis (fest, damit Demochargen und Anleitungen darauf zeigen können). Reihenfolge:
    /// Platten vor den Zuschnitten, die aus ihnen gesägt werden.
    /// </summary>
    public static IReadOnlyList<ArtikelEingabe> Artikel { get; } =
    [
        new("10000001", "Granulat PE 1000 natur", null, "PE1000", null, Farbe: "natur", Sorte: "REIN", Vorlage: "granulat",
            Basiseinheit: "KG", Lagereinheit: "KG", Einkaufseinheit: "SACK", Einheiten: [new("SACK", 1m, 25m)]),
        new("10000002", "Masterbatch schwarz", null, null, null, Farbe: "schwarz", Vorlage: "masterbatch",
            Basiseinheit: "KG", Lagereinheit: "KG", Einkaufseinheit: "SACK", Einheiten: [new("SACK", 1m, 25m)]),
        // Rezyklatkette: Sorte REIN ist Neuware, Schwarz und Bunt sind Rezyklat; Mahlgut zählt immer 100 %.
        new("10000003", "Mahlgut PE 500 Confetti-Bunt", null, "PE500", null, Farbe: "bunt", Sorte: "Confetti-Bunt", Vorlage: "mahlgut",
            Basiseinheit: "KG", Lagereinheit: "GBOX", Einheiten: [new("GBOX", 1m, 350m)]),
        new("10000004", "Pulverlack RAL 7016", null, null, null, Farbe: "RAL 7016", Vorlage: "pulverlack",
            Basiseinheit: "KG", Lagereinheit: "KARTON", Einkaufseinheit: "KARTON", Einheiten: [new("KARTON", 1m, 20m)], Glanzgrad: Glanzgrad.Seidenglaenzend),
        new("10000005", "Mahlgut PE 1000 schwarz", null, "PE1000", null, Farbe: "schwarz", Sorte: "Schwarz", Vorlage: "mahlgut",
            Basiseinheit: "KG", Lagereinheit: "KG"),
        // Chargenpflichtig, weil der Kunde ein 3.1-Zeugnis verlangt (Metall sonst chargenfrei).
        new("20000001", "Rundstahl Ø 40 C45", null, "1.0503", Halbzeugform.StangeRund, Mass1: 40m, Laenge: 6000m, Chargenpflichtig: true, Vorlage: "stange",
            Basiseinheit: "KG", Lagereinheit: "M", Einkaufseinheit: "KG", Zustand: "+C", Ausfuehrung: "gezogen h9", Norm: "EN 10278"),
        new("20000002", "Flachstahl 50 × 10 S235JR", null, "1.0038", Halbzeugform.Flach, Mass1: 50m, Mass2: 10m, Laenge: 6000m, Vorlage: "stange",
            Basiseinheit: "KG", Lagereinheit: "M", Einkaufseinheit: "KG"),
        new("20000003", "Rohr Ø 60,3 × 5 1.4301", null, "1.4301", Halbzeugform.Rohr, Mass1: 60.3m, Mass2: 5m, Laenge: 6000m, Vorlage: "rohr",
            Basiseinheit: "KG", Lagereinheit: "M", Einkaufseinheit: "KG"),
        new("20000004", "Blech S235JR 3 mm, Tafel 3000 × 1500", null, "1.0038", Halbzeugform.Blech, Mass1: 3m, Laenge: 3000m, Breite: 1500m, Vorlage: "blech",
            Basiseinheit: "KG", Lagereinheit: "STK", Einkaufseinheit: "KG", Ausfuehrung: "warmgewalzt, gebeizt"),
        new("30000001", "Platte PE 1000 natur REIN 20 mm, 3050 × 1250", null, "PE1000", Halbzeugform.Platte, Mass1: 20m, Laenge: 3050m, Breite: 1250m, Vorlage: "pressplatte",
            Farbe: "natur", Sorte: "REIN", Basiseinheit: "KG", Lagereinheit: "STK", Verkaufseinheit: "M2"),
        new("30000002", "Platte PE 500 schwarz-bunt (Regenerat) 20 mm", null, "PE500", Halbzeugform.Platte, Mass1: 20m, Laenge: 2000m, Breite: 1000m, Vorlage: "pressplatte",
            Farbe: "schwarz", Sorte: "Schwarz-Bunt", Basiseinheit: "KG", Lagereinheit: "M2", Verkaufseinheit: "M2"),
        new("30000003", "Platte PE 1000 schwarz (Regenerat) 20 mm, 3050 × 1250", null, "PE1000", Halbzeugform.Platte, Mass1: 20m, Laenge: 3050m, Breite: 1250m, Vorlage: "pressplatte",
            Farbe: "schwarz", Sorte: "Schwarz", Basiseinheit: "KG", Lagereinheit: "STK", Verkaufseinheit: "M2"),
        new("30000004", "Gleitprofil PE 1000 schwarz (Regenerat), 3 m", null, "PE1000", Halbzeugform.Profil, Laenge: 3000m, Vorlage: "extrusionsprofil",
            Farbe: "schwarz", Sorte: "Schwarz", Basiseinheit: "KG", Lagereinheit: "M", Verkaufseinheit: "M", Einheiten: [new("M", 1m, 0.42m)]),
        // Pressblank: ungehobelt, glattere Oberfläche; eigener Artikel neben 30000001.
        new("30000005", "Platte PE 1000 natur REIN 20 mm pressblank, 3050 × 1250", null, "PE1000", Halbzeugform.Platte, Mass1: 20m, Laenge: 3050m, Breite: 1250m, Vorlage: "pressplatte",
            Oberflaeche: Oberflaeche.Pressblank, Farbe: "natur", Sorte: "REIN", Basiseinheit: "KG", Lagereinheit: "STK", Verkaufseinheit: "M2"),
        new("40000001", "Zuschnitt PE 1000 schwarz (Regenerat) 500 × 300 × 20", null, null, null, Laenge: 500m, Breite: 300m, Vorlage: "zuschnitt", Ausgangsartikel: "30000003",
            Basiseinheit: "STK", Lagereinheit: "STK"),
        // Zwischenstärke: aus der 20-mm-Platte gehobelt; das Gewicht folgt der Endstärke, der Materialpreis später der Platte.
        new("40000002", "Zuschnitt PE 1000 natur REIN 400 × 400 × 18", null, null, null, Laenge: 400m, Breite: 400m, Vorlage: "zuschnitt", Ausgangsartikel: "30000001", Endstaerke: 18m,
            Basiseinheit: "STK", Lagereinheit: "STK"),
        // Stückgewicht 0,0324 kg (π/4 · (40² − 25²) · 30 mm³ · 1,41 g/cm³), Index A beim Anlegen.
        new("50000001", "Lagerbuchse POM-C Ø 40/25 × 30", null, "POM-C", null, StueckgewichtKg: 0.0324m, Vorlage: "drehteil",
            Basiseinheit: "STK", Lagereinheit: "STK", Zeichnungsnummer: "Z-2041-07", Zeichnungsindex: "A", Kunde: Kunde, KundenSachnummer: "77-4410"),
        // Drehteil aus 20000001: 1,05 kg je Stück (fertig gedreht, von Hand).
        new("50000002", "Achse C45 Ø 38 × 120", null, "1.0503", null, Chargenpflichtig: true, StueckgewichtKg: 1.05m, Vorlage: "drehteil",
            Basiseinheit: "STK", Lagereinheit: "STK", Zeichnungsnummer: "Z-2041-12", Zeichnungsindex: "A", Kunde: Kunde, Beschichtung: "brüniert"),
        new("50000003", "Abdeckkappe PP-H Ø 32", null, "PP-H", null, Farbe: "schwarz", StueckgewichtKg: 0.0061m, Vorlage: "spritzgussteil",
            Basiseinheit: "STK", Lagereinheit: "STK", Zeichnungsnummer: "SG-118", Zeichnungsindex: "02", Kunde: "Demokunde 10002"),
        new("60000001", "Lagereinheit mit Achse, montiert", null, null, null, StueckgewichtKg: 1.0824m, Vorlage: "montagebaugruppe",
            Basiseinheit: "STK", Lagereinheit: "STK", Zeichnungsnummer: "Z-2041-00", Zeichnungsindex: "A", Kunde: Kunde),
        new("70000001", "Sicherungsring DIN 471 – 38 × 1,75", null, null, null, Vorlage: "handelsware", Basiseinheit: "STK", Lagereinheit: "STK",
            Ausfuehrung: "phosphatiert", Norm: "DIN 471"),
        new("80000001", "Kühlschmierstoff, wassermischbar", null, null, null, Vorlage: "betriebsstoff", Basiseinheit: "L", Lagereinheit: "L"),
        new("90000001", "Fremdleistung Verzinken", null, null, null, Vorlage: "fremdleistung", Basiseinheit: "KG"),
    ];

    /// <summary>Vorartikel, deren Werkstoff erst als Text der Zeichnung bekannt ist.</summary>
    public static IReadOnlyDictionary<string, string> Werkstofftexte { get; } = new Dictionary<string, string> { ["50000004"] = "42CrMo4+QT" };

    /// <summary>
    /// Vorartikel aus Anfragen: einer ohne Werkstoff, einer fertig zur Freigabe, einer so alt, dass er zum Archivieren
    /// vorgeschlagen wird. <c>Monate</c> = vor so vielen Monaten zuletzt angefragt.
    /// </summary>
    public static IReadOnlyList<(ArtikelEingabe Eingabe, bool IndexFrei, int Monate)> Vorartikel { get; } =
    [
        (new("50000004", "Flansch Ø 120, 6 × M8", null, null, null, Vorlage: "drehteil", Basiseinheit: "STK",
            Zeichnungsnummer: "FL-3300-1", Zeichnungsindex: "A", Kunde: "Demokunde 10002"), false, 0),
        (new("50000005", "Halteplatte AlMgSi1 120 × 80 × 15", null, "EN AW-6082", null, StueckgewichtKg: 0.36m, Vorlage: "fraesteil", Basiseinheit: "STK",
            Zeichnungsnummer: "HP-0815", Zeichnungsindex: "B", Kunde: "Demokunde 10002", KundenSachnummer: "4500-22"), true, 0),
        (new("50000006", "Abdeckblech 2 mm, gekantet", null, "1.0038", null, Vorlage: "blechteil", Basiseinheit: "STK",
            Zeichnungsnummer: "AB-77", Zeichnungsindex: "0", Kunde: "Demokunde 10003"), false, 30),
    ];

    /// <summary>Alte Nummer (bis v2026.12.10, alle Artikel in einem Kreis) → Nummer im Kreis der Artikelart.</summary>
    public static IReadOnlyDictionary<string, string> Umnummerierung { get; } = new Dictionary<string, string>
    {
        ["100001"] = "20000001",
        ["100002"] = "20000002",
        ["100003"] = "20000003",
        ["100004"] = "20000004",
        ["100005"] = "30000001",
        ["100006"] = "30000002",
        ["100007"] = "10000001",
        ["100008"] = "10000002",
        ["100009"] = "10000003",
        ["100010"] = "10000004",
        ["100011"] = "50000001",
        ["100012"] = "10000005",
        ["100013"] = "30000003",
        ["100016"] = "50000002",
    };

    /// <summary>
    /// Formatlose Trägerartikel „Zuschnitt …“ entfallen: Zuschnitte und Reststücke sind Chargen des Plattenartikels mit eigenen
    /// Maßen. Alte Nummer des Trägers → alte Nummer der Platte.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Traeger { get; } = new Dictionary<string, string>
    {
        ["100014"] = "100013",
        ["100015"] = "100005",
    };

    private static readonly DateOnly Tag = new(2026, 11, 2);

    private static BezugEingabe E(string charge, decimal menge, string einheit, Bezugsart art = Bezugsart.Einsatz) => new(charge, art, menge, einheit);

    /// <summary>
    /// Demokette Mandant 900 (Konzept 8, Abnahme Paket B): Neuware-Granulat + Mahlgut → Pressung (20 %) → zwei Platten →
    /// Zuschnitte (20 %) und Reststück → Mahlgut (100 %) → zweite Pressung (30 %); daneben eine reine Kette (0 %) und
    /// Rundstahl C45 mit 3.1-Zeugnis → Fertigungslos. Reihenfolge = Eltern vor Kindern.
    /// </summary>
    public static IReadOnlyList<ChargeEingabe> Chargen { get; } =
    [
        new("26-000001", "10000001", Chargenstufe.Zukauf, 500m, "KG", EntstandenAm: Tag, Lieferant: "Kunststoffhandel (Demo)", LieferantenCharge: "G-4711",
            Herkunftsbeleg: "Wareneingang WE-26-0187"),
        new("26-000002", "10000005", Chargenstufe.Mahlgut, 60m, "KG", EntstandenAm: Tag, Herkunftsbeleg: "Altbestand Mahlgut schwarz"),
        // 113,46 kg Neuware + 28,365 kg Mahlgut = 141,825 kg (2 Platten à 70,9125 kg) ⇒ 28,365 ÷ 141,825 = 20 %.
        new("26-000003", "30000003", Chargenstufe.Pressung, 2m, "STK", EntstandenAm: Tag.AddDays(1), Herkunftsbeleg: "Pressauftrag PA-26-0042",
            Eltern: [E("26-000001", 113.46m, "KG"), E("26-000002", 28.365m, "KG")]),
        new("26-000004", "30000003", Chargenstufe.Platte, 1m, "STK", EntstandenAm: Tag.AddDays(1), Eltern: [E("26-000003", 1m, "STK", Bezugsart.Teilung)]),
        new("26-000005", "30000003", Chargenstufe.Platte, 1m, "STK", EntstandenAm: Tag.AddDays(1), Status: Chargenstatus.Gesperrt,
            Sperrgrund: "Einschlüsse an der Oberfläche, Prüfung QS", Eltern: [E("26-000003", 1m, "STK", Bezugsart.Teilung)]),
        // 10 × 500 × 300 × 20 mm × 0,93 = 27,9 kg; Reststück 1850 × 1250 = 43,0125 kg (zusammen eine Platte).
        new("26-000006", "30000003", Chargenstufe.Zuschnitt, 10m, "STK", LaengeMm: 500m, BreiteMm: 300m, EntstandenAm: Tag.AddDays(3),
            Herkunftsbeleg: "Zuschnittauftrag ZA-26-0311", Eltern: [E("26-000004", 27.9m, "KG", Bezugsart.Teilung)]),
        new("26-000007", "30000003", Chargenstufe.Reststueck, 1m, "STK", LaengeMm: 1850m, BreiteMm: 1250m, EntstandenAm: Tag.AddDays(3),
            Eltern: [E("26-000004", 43.0125m, "KG", Bezugsart.Teilung)]),
        new("26-000008", "30000003", Chargenstufe.Zuschnitt, 4m, "STK", LaengeMm: 1000m, BreiteMm: 600m, EntstandenAm: Tag.AddDays(4),
            Eltern: [E("26-000005", 44.64m, "KG", Bezugsart.Teilung)]),
        new("26-000009", "10000005", Chargenstufe.Mahlgut, 43.0125m, "KG", EntstandenAm: Tag.AddDays(5), Herkunftsbeleg: "Mühle, Reststück 26-000007",
            Eltern: [E("26-000007", 1m, "STK")]),
        // 49,63875 kg Neuware + 21,27375 kg Mahlgut = 70,9125 kg ⇒ 30 %.
        new("26-000010", "30000003", Chargenstufe.Pressung, 1m, "STK", EntstandenAm: Tag.AddDays(8), Herkunftsbeleg: "Pressauftrag PA-26-0049",
            Eltern: [E("26-000001", 49.63875m, "KG"), E("26-000009", 21.27375m, "KG")]),
        // Reine Kette: Sorte REIN, 0 % – zulässig auch für Abnehmer ohne Rezyklat.
        new("26-000011", "30000001", Chargenstufe.Pressung, 1m, "STK", EntstandenAm: Tag.AddDays(2), Herkunftsbeleg: "Pressauftrag PA-26-0043",
            Eltern: [E("26-000001", 70.9125m, "KG")]),
        new("26-000012", "30000001", Chargenstufe.Zuschnitt, 6m, "STK", LaengeMm: 400m, BreiteMm: 400m, EntstandenAm: Tag.AddDays(4),
            Eltern: [E("26-000011", 17.856m, "KG", Bezugsart.Teilung)]),
        // Metall: Zukauf mit Schmelze und 3.1-Zeugnis, 6 Stangen à 6 m ⇒ 36 m × 9,8646 kg/m.
        new("26-000013", "20000001", Chargenstufe.Zukauf, 36m, "M", EntstandenAm: Tag, Lieferant: "Stahlhandel (Demo)", LieferantenCharge: "L-88213",
            Schmelze: "S-26-04417", Herkunftsbeleg: "Wareneingang WE-26-0190"),
        new("26-000014", "50000002", Chargenstufe.Fertigungslos, 50m, "STK", EntstandenAm: Tag.AddDays(6), Herkunftsbeleg: "Fertigungsauftrag FA-26-0107",
            Eltern: [E("26-000013", 6.5m, "M")]),
    ];

    public static IReadOnlyList<ZeugnisEingabe> Zeugnisse { get; } =
    [
        new(Zeugnisart.A31, "3.1-26-04417", "Stahlhandel (Demo)", Tag, "zeugnisse/3.1-26-04417.pdf", ["26-000013"]),
        new(Zeugnisart.W22, "WZ-G-4711", "Kunststoffhandel (Demo)", Tag, null, ["26-000001"]),
        new(Zeugnisart.Konformitaet, "KE-PE1000-2026", "Kunststoffhandel (Demo)", Tag, null, ["26-000001"]),
    ];

    /// <summary>Weitere Indizes der Demo-Zeichnungsteile: B freigegeben und aktuell (A bleibt bestellbar), C in Arbeit.</summary>
    public static IReadOnlyList<(string Artikel, string Index, Indexstatus Status, string Grund, string? Notiz)> Indizes { get; } =
    [
        ("50000001", "B", Indexstatus.Freigegeben, "Fase 1 × 45° an der Bohrung", "Kundenwunsch, Zeichnung vom Kunden"),
        ("50000001", "C", Indexstatus.InArbeit, "Toleranz Außendurchmesser auf h7", null),
    ];
}
