using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Demo;

internal sealed record Demoliste(string Nummer, string Bezeichnung, string? Kunde, string? Kundenname, DateOnly GueltigAb, DateOnly? GueltigBis, IReadOnlyList<Blattzeile> Zeilen);

/// <summary>Preislisten und Zuschläge des Demomandanten. Alle Werte sind frei erfunden und an der Bemerkung als Demowerte erkennbar.</summary>
internal static class Demostamm
{
    public const string Bemerkung = "Demowerte, frei erfunden";

    public static IReadOnlyList<Demoliste> Listen { get; } =
    [
        new("500000", "Standardpreise Platten und Zuschnitte (Demo)", null, null, new(2026, 1, 1), null,
        [
            Gruppe(1, "PE1000", "REIN", 1, 19.9m, (0, 7.40m), (100, 6.90m)),
            Gruppe(2, "PE1000", "REIN", 20, 30, (0, 6.80m), (100, 6.20m)),
            Gruppe(3, "PE1000", "REIN", 30.1m, 80, (0, 7.10m), (100, 6.60m), (500, 6.30m)),
            Gruppe(4, "PE1000", "Schwarz", 10, 80, (0, 4.90m), (100, 4.50m)),
            Gruppe(5, "PE500", "Schwarz-Bunt", 10, 80, (0, 3.60m), (250, 3.30m)),
            // Standardzuschnitt mit eigenem Stückpreis: die Artikelzeile geht der Preisgruppe vor.
            new(6, "40000001", null, null, "STK", 1m, [new(0, 15.90m), new(10, 14.50m)]),
            new(7, "70000001", null, null, "STK", 100m, [new(0, 12.50m)]),
        ]),
        new("500001", "Kundenpreise Platten (Demo)", "100001", "Demokunde 10001", new(2026, 1, 1), new(2030, 12, 31), [Gruppe(1, "PE1000", "REIN", 20, 30, (0, 6.50m))]),
        // Abgelaufen: zeigt die Warnung in der Preisauskunft.
        new("500002", "Kundenpreise Vorjahr (Demo)", "100002", "Demokunde 10002", new(2025, 7, 1), new(2026, 6, 30), [Gruppe(1, "PE1000", "REIN", 20, 30, (0, 6.30m))]),
    ];

    /// <summary>Ein vereinbarter Preis mit Staffel für einen Artikel, für den der Kunde sonst den Standardpreis zahlt.</summary>
    public static (string Nummer, string Kundenname, Vereinbarung Vereinbarung) Vereinbart { get; } = ("V-000001", "Demokunde 10002",
        new("100002", "70000001", null, "EUR", "STK", 100m, [new(500, 11.80m), new(1000, 11.20m)], new(2026, 7, 1), new(2030, 12, 31), "Rahmenvertrag", "D-1", Bemerkung));

    /// <summary>Ein Materialteuerungszuschlag für eine Sorte und seine Ausnahme für einen Kunden.</summary>
    public static IReadOnlyList<(Zuschlagsregel Regel, string? Kundenname)> Regeln { get; } =
    [
        (new(Zuschlagsart.Materialteuerung, Zuschlagsbezug.JeKg, 0.15m, null, new("PE500", "Schwarz-Bunt"), new(2026, 1, 1)), null),
        (new(Zuschlagsart.Materialteuerung, Zuschlagsbezug.JeKg, 0m, "100001", new("PE500", "Schwarz-Bunt"), new(2026, 1, 1)), "Demokunde 10001"),
    ];

    /// <summary>Einkaufspreise in €/kg je Werkstoff, mit denen die Kalkulation rechnet; dieselben Werte wie die früheren Richtpreise.</summary>
    public static IReadOnlyList<Einsatzpreiszeile> Einsatzpreise(DateOnly ab) =>
        [.. new[] { ("1.0038", 1.10m), ("1.0503", 1.35m), ("1.4301", 4.20m), ("EN AW-6082", 4.60m), ("PE1000", 5.00m), ("PE500", 4.10m), ("PP-H", 3.90m) }
            .Select(p => new Einsatzpreiszeile(null, new(p.Item1), "KG", 1m, p.Item2, ab))];

    private static Blattzeile Gruppe(int nr, string werkstoff, string sorte, decimal von, decimal bis, params (decimal Ab, decimal Preis)[] staffel) =>
        new(nr, null, null, new(werkstoff, sorte, "Platte", null, null, von, bis), "KG", 1m, [.. staffel.Select(s => new Staffelstufe(s.Ab, s.Preis))]);
}
