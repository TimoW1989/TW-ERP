using TwErp.Angebot.Domain;

namespace TwErp.Angebot.Demo;

/// <param name="Preis">Preis je Preiseinheit.</param>
internal sealed record Demomenge(decimal Menge, int Preiseinheit, decimal Preis);

internal sealed record Demoposition(string Bezeichnung, string? Zeichnung, string? Index, string? Sachnummer, string? Text, int? LieferzeitAt, IReadOnlyList<Demomenge> Mengen,
    string? Werkstoff = null, string? Oberflaeche = null, decimal? GewichtKg = null)
{
    /// <summary>Einmalkosten: laufende Nummer der Position, für die sie anfallen.</summary>
    public int? Zu { get; init; }
}

internal sealed record Demoangebot(string Nummer, string Referenz, IReadOnlyList<Demoposition> Positionen);

/// <summary>Zwei erfundene Entwürfe für den Demokunden 100001: einer mit Summe, einer mit Staffeln. Preise von Hand, weil Demokalkulationen keine Freigabe haben.</summary>
internal static class Demostamm
{
    public const string Kunde = "100001";
    public const string Kundenname = "Demokunde 10001";
    public const string Anschrift = "Demokunde 10001 GmbH\nMusterstraße 1\n00001 Musterstadt";
    public const string Preisgrund = "Demodaten, frei erfunden";

    public static IReadOnlyList<Demoangebot> Angebote { get; } =
    [
        new("2000001", "Demo-Anfrage 4711",
        [
            new("Distanzbuchse", "DEMO-1001", "B", "K-10-1001", null, 15, [new(50, 1, 18.32m)], "C45 (1.0503)", "brüniert", 0.15m),
            new("Halteplatte", "DEMO-1002", "A", "K-10-1002", "Freimaßtoleranzen nach Zeichnung.", 15, [new(500, 100, 313.27m)], "EN AW-6082 (3.2315)", "natur, entgratet", 0.064m),
            new("Vorrichtung zum Bohren", null, null, null, null, null, [new(1, 1, 450.00m)]) { Zu = 20 },
        ]),
        new("2000002", "Demo-Anfrage 4712",
        [
            new("Welle", "DEMO-2001", "C", null, null, 20, [new(50, 1, 18.32m), new(200, 1, 15.50m), new(500, 1, 13.80m)], "42CrMo4+QT (1.7225)", "geschliffen", 0.777m),
            new("Konsole", "DEMO-2002", "A", null, "Pulverbeschichtung ist nicht enthalten.", 25, [new(50, 1, 42.10m), new(200, 1, 37.90m)], "S235JR (1.0038)", null, 1.25m),
        ]),
    ];

    /// <summary>Damit die Demodaten nach Monaten nicht abgelaufen sind.</summary>
    public static DateOnly GueltigBis(DateOnly heute) => Angebotsregeln.GueltigBis(heute, Angebotsregeln.GueltigkeitTage);
}
