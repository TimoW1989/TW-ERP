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

    public static IReadOnlyList<ArtikelEingabe> Artikel { get; } =
    [
        // Chargenpflichtig, weil der Kunde ein 3.1-Zeugnis verlangt (Metall sonst chargenfrei).
        new("100001", "Rundstahl Ø 40 C45", Artikelart.Halbzeug, "1.0503", Halbzeugform.StangeRund, Mass1: 40m, Laenge: 6000m, Chargenpflichtig: true,
            Basiseinheit: "KG", Lagereinheit: "M", Einkaufseinheit: "KG"),
        new("100002", "Flachstahl 50 × 10 S235JR", Artikelart.Halbzeug, "1.0038", Halbzeugform.Flach, Mass1: 50m, Mass2: 10m, Laenge: 6000m,
            Basiseinheit: "KG", Lagereinheit: "M", Einkaufseinheit: "KG"),
        new("100003", "Rohr Ø 60,3 × 5 1.4301", Artikelart.Halbzeug, "1.4301", Halbzeugform.Rohr, Mass1: 60.3m, Mass2: 5m, Laenge: 6000m,
            Basiseinheit: "KG", Lagereinheit: "M", Einkaufseinheit: "KG"),
        new("100004", "Blech S235JR 3 mm, Tafel 3000 × 1500", Artikelart.Halbzeug, "1.0038", Halbzeugform.Blech, Mass1: 3m, Laenge: 3000m, Breite: 1500m,
            Basiseinheit: "KG", Lagereinheit: "STK", Einkaufseinheit: "KG"),
        new("100005", "Platte PE 1000 natur REIN 20 mm, 3050 × 1250", Artikelart.Eigenhalbzeug, "PE1000", Halbzeugform.Platte, Mass1: 20m, Laenge: 3050m, Breite: 1250m,
            Farbe: "natur", Sorte: "REIN", Basiseinheit: "KG", Lagereinheit: "STK", Verkaufseinheit: "M2"),
        new("100006", "Platte PE 500 schwarz-bunt (Rezyklat) 20 mm", Artikelart.Eigenhalbzeug, "PE500", Halbzeugform.Platte, Mass1: 20m,
            Farbe: "schwarz", Sorte: "Schwarz-Bunt", Rezyklat: Rezyklatart.Rezyklat, Basiseinheit: "KG", Lagereinheit: "M2", Verkaufseinheit: "M2"),
        new("100007", "Granulat PE 1000 natur", Artikelart.Rohstoff, "PE1000", Halbzeugform.Granulat, Farbe: "natur", Sorte: "REIN",
            Basiseinheit: "KG", Lagereinheit: "KG", Einkaufseinheit: "SACK", Einheiten: [new("SACK", 1m, 25m)]),
        new("100008", "Masterbatch schwarz", Artikelart.Hilfsstoff, null, Halbzeugform.Granulat, Farbe: "schwarz",
            Basiseinheit: "KG", Lagereinheit: "KG", Einkaufseinheit: "SACK", Einheiten: [new("SACK", 1m, 25m)]),
        new("100009", "Mahlgut PE 500 Confetti-Bunt", Artikelart.Rohstoff, "PE500", Halbzeugform.Granulat, Farbe: "bunt", Sorte: "Confetti-Bunt", Rezyklat: Rezyklatart.Mahlgut,
            Basiseinheit: "KG", Lagereinheit: "GBOX", Einheiten: [new("GBOX", 1m, 350m)]),
        new("100010", "Pulverlack RAL 7016", Artikelart.Hilfsstoff, null, Halbzeugform.Pulver, Farbe: "RAL 7016",
            Basiseinheit: "KG", Lagereinheit: "KARTON", Einkaufseinheit: "KARTON", Einheiten: [new("KARTON", 1m, 20m)]),
        // Zeichnungsteil: Stückgewicht 0,0324 kg (π/4 · (40² − 25²) · 30 mm³ · 1,41 g/cm³), Index A beim Anlegen.
        new("100011", "Lagerbuchse POM-C Ø 40/25 × 30", Artikelart.Teil, "POM-C", Halbzeugform.Teil,
            Basiseinheit: "STK", Lagereinheit: "STK", Einheiten: [new("KG", 0.0324m, 1m)],
            Zeichnungsteil: true, Zeichnungsnummer: "Z-100011", Zeichnungsindex: "A"),
        // Rezyklatkette (Paket B1): Sorte REIN ist Neuware, Schwarz und Bunt sind Rezyklat; Mahlgut zählt immer 100 %.
        new("100012", "Mahlgut PE 1000 schwarz", Artikelart.Rohstoff, "PE1000", Halbzeugform.Granulat, Farbe: "schwarz", Sorte: "Schwarz", Rezyklat: Rezyklatart.Mahlgut,
            Basiseinheit: "KG", Lagereinheit: "KG"),
        new("100013", "Platte PE 1000 schwarz (Rezyklat) 20 mm, 3050 × 1250", Artikelart.Eigenhalbzeug, "PE1000", Halbzeugform.Platte, Mass1: 20m, Laenge: 3050m, Breite: 1250m,
            Farbe: "schwarz", Sorte: "Schwarz", Rezyklat: Rezyklatart.Rezyklat, Basiseinheit: "KG", Lagereinheit: "STK", Verkaufseinheit: "M2"),
        // Zuschnitte ohne festes Format: das Stückgewicht folgt aus den Maßen an der Charge.
        new("100014", "Zuschnitt PE 1000 schwarz (Rezyklat) 20 mm", Artikelart.Eigenhalbzeug, "PE1000", Halbzeugform.Platte, Mass1: 20m,
            Farbe: "schwarz", Sorte: "Schwarz", Rezyklat: Rezyklatart.Rezyklat, Basiseinheit: "KG", Lagereinheit: "M2", Verkaufseinheit: "M2"),
        new("100015", "Zuschnitt PE 1000 REIN natur 20 mm", Artikelart.Eigenhalbzeug, "PE1000", Halbzeugform.Platte, Mass1: 20m,
            Farbe: "natur", Sorte: "REIN", Basiseinheit: "KG", Lagereinheit: "M2", Verkaufseinheit: "M2"),
        // Drehteil aus 100001: 1,05 kg je Stück (fertig gedreht, von Hand).
        new("100016", "Achse C45 Ø 38 × 120", Artikelart.Teil, "1.0503", Halbzeugform.Teil, Chargenpflichtig: true,
            Basiseinheit: "STK", Lagereinheit: "STK", Einheiten: [new("KG", 1.05m, 1m)]),
    ];

    private static readonly DateOnly Tag = new(2026, 11, 2);

    private static BezugEingabe E(string charge, decimal menge, string einheit, Bezugsart art = Bezugsart.Einsatz) => new(charge, art, menge, einheit);

    /// <summary>
    /// Demokette Mandant 900 (Konzept 8, Abnahme Paket B): Neuware-Granulat + Mahlgut → Pressung (20 %) → zwei Platten →
    /// Zuschnitte (20 %) und Reststück → Mahlgut (100 %) → zweite Pressung (30 %); daneben eine reine Kette (0 %) und
    /// Rundstahl C45 mit 3.1-Zeugnis → Fertigungslos. Reihenfolge = Eltern vor Kindern.
    /// </summary>
    public static IReadOnlyList<ChargeEingabe> Chargen { get; } =
    [
        new("26-000001", "100007", Chargenstufe.Zukauf, 500m, "KG", EntstandenAm: Tag, Lieferant: "Kunststoffhandel (Demo)", LieferantenCharge: "G-4711",
            Herkunftsbeleg: "Wareneingang WE-26-0187"),
        new("26-000002", "100012", Chargenstufe.Mahlgut, 60m, "KG", EntstandenAm: Tag, Herkunftsbeleg: "Altbestand Mahlgut schwarz"),
        // 113,46 kg Neuware + 28,365 kg Mahlgut = 141,825 kg (2 Platten à 70,9125 kg) ⇒ 28,365 ÷ 141,825 = 20 %.
        new("26-000003", "100013", Chargenstufe.Pressung, 2m, "STK", EntstandenAm: Tag.AddDays(1), Herkunftsbeleg: "Pressauftrag PA-26-0042",
            Eltern: [E("26-000001", 113.46m, "KG"), E("26-000002", 28.365m, "KG")]),
        new("26-000004", "100013", Chargenstufe.Platte, 1m, "STK", EntstandenAm: Tag.AddDays(1), Eltern: [E("26-000003", 1m, "STK", Bezugsart.Teilung)]),
        new("26-000005", "100013", Chargenstufe.Platte, 1m, "STK", EntstandenAm: Tag.AddDays(1), Status: Chargenstatus.Gesperrt,
            Sperrgrund: "Einschlüsse an der Oberfläche, Prüfung QS", Eltern: [E("26-000003", 1m, "STK", Bezugsart.Teilung)]),
        // 10 × 500 × 300 × 20 mm × 0,93 = 27,9 kg; Reststück 1850 × 1250 = 43,0125 kg (zusammen eine Platte).
        new("26-000006", "100014", Chargenstufe.Zuschnitt, 10m, "STK", LaengeMm: 500m, BreiteMm: 300m, EntstandenAm: Tag.AddDays(3),
            Herkunftsbeleg: "Zuschnittauftrag ZA-26-0311", Eltern: [E("26-000004", 27.9m, "KG", Bezugsart.Teilung)]),
        new("26-000007", "100014", Chargenstufe.Reststueck, 1m, "STK", LaengeMm: 1850m, BreiteMm: 1250m, EntstandenAm: Tag.AddDays(3),
            Eltern: [E("26-000004", 43.0125m, "KG", Bezugsart.Teilung)]),
        new("26-000008", "100014", Chargenstufe.Zuschnitt, 4m, "STK", LaengeMm: 1000m, BreiteMm: 600m, EntstandenAm: Tag.AddDays(4),
            Eltern: [E("26-000005", 44.64m, "KG", Bezugsart.Teilung)]),
        new("26-000009", "100012", Chargenstufe.Mahlgut, 43.0125m, "KG", EntstandenAm: Tag.AddDays(5), Herkunftsbeleg: "Mühle, Reststück 26-000007",
            Eltern: [E("26-000007", 1m, "STK")]),
        // 49,63875 kg Neuware + 21,27375 kg Mahlgut = 70,9125 kg ⇒ 30 %.
        new("26-000010", "100013", Chargenstufe.Pressung, 1m, "STK", EntstandenAm: Tag.AddDays(8), Herkunftsbeleg: "Pressauftrag PA-26-0049",
            Eltern: [E("26-000001", 49.63875m, "KG"), E("26-000009", 21.27375m, "KG")]),
        // Reine Kette: Sorte REIN, 0 % – zulässig auch für Abnehmer ohne Rezyklat.
        new("26-000011", "100005", Chargenstufe.Pressung, 1m, "STK", EntstandenAm: Tag.AddDays(2), Herkunftsbeleg: "Pressauftrag PA-26-0043",
            Eltern: [E("26-000001", 70.9125m, "KG")]),
        new("26-000012", "100015", Chargenstufe.Zuschnitt, 6m, "STK", LaengeMm: 400m, BreiteMm: 400m, EntstandenAm: Tag.AddDays(4),
            Eltern: [E("26-000011", 17.856m, "KG", Bezugsart.Teilung)]),
        // Metall: Zukauf mit Schmelze und 3.1-Zeugnis, 6 Stangen à 6 m ⇒ 36 m × 9,8646 kg/m.
        new("26-000013", "100001", Chargenstufe.Zukauf, 36m, "M", EntstandenAm: Tag, Lieferant: "Stahlhandel (Demo)", LieferantenCharge: "L-88213",
            Schmelze: "S-26-04417", Herkunftsbeleg: "Wareneingang WE-26-0190"),
        new("26-000014", "100016", Chargenstufe.Fertigungslos, 50m, "STK", EntstandenAm: Tag.AddDays(6), Herkunftsbeleg: "Fertigungsauftrag FA-26-0107",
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
        ("100011", "B", Indexstatus.Freigegeben, "Fase 1 × 45° an der Bohrung", "Kundenwunsch, Zeichnung vom Kunden"),
        ("100011", "C", Indexstatus.InArbeit, "Toleranz Außendurchmesser auf h7", null),
    ];
}
