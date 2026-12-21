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
        new("100001", "Rundstahl Ø 40 C45", Artikelart.Halbzeug, "1.0503", Halbzeugform.StangeRund, Mass1: 40m, Laenge: 6000m,
            Basiseinheit: "KG", Lagereinheit: "M", Einkaufseinheit: "KG"),
        new("100002", "Flachstahl 50 × 10 S235JR", Artikelart.Halbzeug, "1.0038", Halbzeugform.Flach, Mass1: 50m, Mass2: 10m, Laenge: 6000m,
            Basiseinheit: "KG", Lagereinheit: "M", Einkaufseinheit: "KG"),
        new("100003", "Rohr Ø 60,3 × 5 1.4301", Artikelart.Halbzeug, "1.4301", Halbzeugform.Rohr, Mass1: 60.3m, Mass2: 5m, Laenge: 6000m,
            Basiseinheit: "KG", Lagereinheit: "M", Einkaufseinheit: "KG"),
        new("100004", "Blech S235JR 3 mm, Tafel 3000 × 1500", Artikelart.Halbzeug, "1.0038", Halbzeugform.Blech, Mass1: 3m, Laenge: 3000m, Breite: 1500m,
            Basiseinheit: "KG", Lagereinheit: "STK", Einkaufseinheit: "KG"),
        new("100005", "Platte PE 1000 natur REIN 20 mm, 3050 × 1250", Artikelart.Eigenhalbzeug, "PE1000", Halbzeugform.Platte, Mass1: 20m, Laenge: 3050m, Breite: 1250m,
            Farbe: "natur", Sorte: "REIN", Basiseinheit: "KG", Lagereinheit: "STK", Verkaufseinheit: "M2"),
        new("100006", "Platte PE 500 RC Schwarz 20 mm", Artikelart.Eigenhalbzeug, "PE500", Halbzeugform.Platte, Mass1: 20m,
            Farbe: "schwarz", Sorte: "RC Schwarz", Rezyklat: Rezyklatart.Rezyklat, Basiseinheit: "KG", Lagereinheit: "M2", Verkaufseinheit: "M2"),
        new("100007", "Granulat PE 1000 natur", Artikelart.Rohstoff, "PE1000", Halbzeugform.Granulat, Farbe: "natur", Sorte: "REIN",
            Basiseinheit: "KG", Lagereinheit: "KG", Einkaufseinheit: "SACK", Einheiten: [new("SACK", 1m, 25m)]),
        new("100008", "Masterbatch schwarz", Artikelart.Hilfsstoff, null, Halbzeugform.Granulat, Farbe: "schwarz",
            Basiseinheit: "KG", Lagereinheit: "KG", Einkaufseinheit: "SACK", Einheiten: [new("SACK", 1m, 25m)]),
        new("100009", "Mahlgut PE 500 bunt", Artikelart.Rohstoff, "PE500", Halbzeugform.Granulat, Farbe: "bunt", Sorte: "RC Bunt", Rezyklat: Rezyklatart.Mahlgut,
            Basiseinheit: "KG", Lagereinheit: "GBOX", Einheiten: [new("GBOX", 1m, 350m)]),
        new("100010", "Pulverlack RAL 7016", Artikelart.Hilfsstoff, null, Halbzeugform.Pulver, Farbe: "RAL 7016",
            Basiseinheit: "KG", Lagereinheit: "KARTON", Einkaufseinheit: "KARTON", Einheiten: [new("KARTON", 1m, 20m)]),
        // Zeichnungsteil: Stückgewicht 0,0324 kg (π/4 · (40² − 25²) · 30 mm³ · 1,41 g/cm³), Index A beim Anlegen.
        new("100011", "Lagerbuchse POM-C Ø 40/25 × 30", Artikelart.Teil, "POM-C", Halbzeugform.Teil,
            Basiseinheit: "STK", Lagereinheit: "STK", Einheiten: [new("KG", 0.0324m, 1m)],
            Zeichnungsteil: true, Zeichnungsnummer: "Z-100011", Zeichnungsindex: "A"),
    ];

    /// <summary>Weitere Indizes der Demo-Zeichnungsteile: B freigegeben und aktuell (A bleibt bestellbar), C in Arbeit.</summary>
    public static IReadOnlyList<(string Artikel, string Index, Indexstatus Status, string Grund, string? Notiz)> Indizes { get; } =
    [
        ("100011", "B", Indexstatus.Freigegeben, "Fase 1 × 45° an der Bohrung", "Kundenwunsch, Zeichnung vom Kunden"),
        ("100011", "C", Indexstatus.InArbeit, "Toleranz Außendurchmesser auf h7", null),
    ];
}
