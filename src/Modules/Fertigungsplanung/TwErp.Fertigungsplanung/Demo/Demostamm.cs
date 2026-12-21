using TwErp.Fertigungsplanung.Domain;
using TwErp.Fertigungsplanung.Contracts;

namespace TwErp.Fertigungsplanung.Demo;

/// <summary>Maschinenpark des Demomandanten 900 „Demo Lohnfertigung GmbH“.</summary>
public static class Demostamm
{
    public const string ZweiSchicht = "2-Schicht Mo–Fr";
    public const string EinSchicht = "1-Schicht";

    /// <summary>Bundesweite Feiertage für das laufende Planungsjahr und das Folgejahr.</summary>
    public static IReadOnlyList<int> Feiertagsjahre { get; } = [2026, 2027];

    public static IReadOnlyList<(string Nummer, string Bezeichnung)> Gruppen { get; } =
    [
        ("BLE", "Blech"),
        ("ZER", "Zerspanung"),
        ("SWE", "Schweißen"),
        ("NAC", "Nacharbeit"),
    ];

    /// <summary>2-Schicht: 06:00–14:00 und 14:00–22:00 je 30 min Pause (15 h/Tag); 1-Schicht: 07:00–15:30 mit 30 min (8 h/Tag).</summary>
    public static IReadOnlyList<Schichtmodell> Schichtmodelle { get; } =
    [
        new(ZweiSchicht, [.. Werktage().SelectMany(t => new[]
        {
            new Schicht(t, new TimeOnly(6, 0), new TimeOnly(14, 0), 30),
            new Schicht(t, new TimeOnly(14, 0), new TimeOnly(22, 0), 30),
        })]),
        new(EinSchicht, [.. Werktage().Select(t => new Schicht(t, new TimeOnly(7, 0), new TimeOnly(15, 30), 30))]),
    ];

    /// <summary>Vorgaben der Demo-Drehmaschine 2101 (Handbeladung im Dreibackenfutter); vor <see cref="Arbeitsplaetze"/>, weil statisch initialisiert.</summary>
    public static Zeitvorgaben DrehenVorgaben { get; } = new(12m, 40m, 5m, 25m, 2m, 1.0m);

    public sealed record Platz(string Nummer, string Bezeichnung, string Gruppe, string Kostenstelle, decimal Maschine, decimal Lohn, int Plaetze, decimal Nutzungsgrad, string Schichtmodell,
        int? DrehzahlMax = null, decimal? LeistungKw = null, decimal? WerkzeugwechselS = null, Zeitvorgaben? Vorgaben = null);

    /// <summary>
    /// Stundensätze (Maschine + Lohn): Laser 145, Kantpresse 95, Schweißen 72, Entgraten 58, Drehen 88, Fräsen 110 €/h.
    /// Maschinenparameter für die Detailkalkulation: Drehen 4.000 1/min, 15 kW, 3 s Span zu Span; Fräsen 12.000 1/min, 22 kW, 4 s.
    /// Vorgaben Drehen: zv 12 %, Grundrüsten 40 min, 5 min je Werkzeug, Werkstückwechsel 25 s, 2 s je Schnitt, Kalibrierfaktor 1,0.
    /// </summary>
    public static IReadOnlyList<Platz> Arbeitsplaetze { get; } =
    [
        new("2101", "Drehen CNC", "ZER", "2100", 50m, 38m, 1, 85m, ZweiSchicht, 4000, 15m, 3m, DrehenVorgaben),
        new("2201", "Fräsen 5-Achs", "ZER", "2200", 72m, 38m, 1, 85m, ZweiSchicht, 12000, 22m, 4m),
        new("3101", "Laser TruLaser 3030", "BLE", "3100", 110m, 35m, 1, 85m, ZweiSchicht),
        new("3201", "Kantpresse TruBend 5130", "BLE", "3200", 58m, 37m, 1, 80m, ZweiSchicht),
        new("3301", "Entgraten", "NAC", "3300", 18m, 40m, 1, 90m, EinSchicht),
        new("4101", "Schweißplatz MAG", "SWE", "4100", 30m, 42m, 2, 75m, EinSchicht),
    ];

    private static IEnumerable<DayOfWeek> Werktage() =>
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
}
