using TwErp.Kernel.Mengen;
using TwErp.Ressourcen.Domain;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Ressourcen.Demo;

/// <summary>Maschinenpark des Demomandanten 900 „Demo Lohnfertigung GmbH“.</summary>
public static class Demostamm
{
    public const string ZweiSchicht = "2-Schicht Mo–Fr";
    public const string EinSchicht = "1-Schicht";

    /// <summary>Bundesweite Feiertage für das laufende Planungsjahr und das Folgejahr.</summary>
    public static IReadOnlyList<int> Feiertagsjahre { get; } = [2026, 2027];

    /// <summary>Technologie nur, wo sie für die ganze Gruppe gilt; Blech und Zerspanung haben je Arbeitsplatz eine andere.</summary>
    public static IReadOnlyList<(string Nummer, string Bezeichnung, string? Technologie)> Gruppen { get; } =
    [
        ("BLE", "Blech", null),
        ("ZER", "Zerspanung", null),
        ("SWE", "Schweißen", "schweissen"),
        ("NAC", "Nacharbeit", Technologie.Sonstige),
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

    /// <summary>Arbeitsraum der Demo-Fräsmaschine 2201: Vorschub bis 20.000 mm/min, Wege 800 × 600 × 500 mm, Vakuumplatte 600 × 400 mm.</summary>
    public static Arbeitsraumdaten FraesenArbeitsraum { get; } = new(20_000, 800, 600, 500, 600, 400);

    public sealed record Platz(string Nummer, string Bezeichnung, string Gruppe, string Kostenstelle, decimal Maschine, decimal Lohn, int Plaetze, decimal Nutzungsgrad, string Schichtmodell,
        int? DrehzahlMax = null, decimal? LeistungKw = null, decimal? WerkzeugwechselS = null, Zeitvorgaben? Vorgaben = null, string? Technologien = null, Arbeitsraumdaten? Arbeitsraum = null);

    /// <summary>
    /// Stundensätze (Maschine + Lohn): Laser 145, Kantpresse 95, Schweißen 72, Entgraten 58, Drehen 88, Fräsen 110 €/h.
    /// Maschinenparameter für die Detailkalkulation: Drehen 4.000 1/min, 15 kW, 3 s Span zu Span; Fräsen 12.000 1/min, 22 kW, 4 s.
    /// Technologie: eigene bei Drehen, Fräsen (dazu Bohren), Laser und Kantpresse; Schweißplatz und Entgraten erben von der Gruppe.
    /// Vorgaben Drehen: zv 12 %, Grundrüsten 40 min, 5 min je Werkzeug, Werkstückwechsel 25 s, 2 s je Schnitt, Kalibrierfaktor 1,0.
    /// </summary>
    public static IReadOnlyList<Platz> Arbeitsplaetze { get; } =
    [
        new("2101", "Drehen CNC", "ZER", "2100", 50m, 38m, 1, 85m, ZweiSchicht, 4000, 15m, 3m, DrehenVorgaben, "drehen"),
        new("2201", "Fräsen 5-Achs", "ZER", "2200", 72m, 38m, 1, 85m, ZweiSchicht, 12000, 22m, 4m, null, "fraesen,bohren", FraesenArbeitsraum),
        new("3101", "Laser TruLaser 3030", "BLE", "3100", 110m, 35m, 1, 85m, ZweiSchicht, Technologien: "lasern"),
        new("3201", "Kantpresse TruBend 5130", "BLE", "3200", 58m, 37m, 1, 80m, ZweiSchicht, Technologien: "kanten"),
        new("3301", "Entgraten", "NAC", "3300", 18m, 40m, 1, 90m, EinSchicht),
        new("4101", "Schweißplatz MAG", "SWE", "4100", 30m, 42m, 2, 75m, EinSchicht),
    ];

    /// <summary>Energiebedarf (Anschluss / Betrieb / Bereitschaft) der Demo-Arbeitsplätze; 4101 in W, sonst kW.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<Energiebedarf>> Energie { get; } = new Dictionary<string, IReadOnlyList<Energiebedarf>>
    {
        ["2101"] = [Kw(Energieart.Strom, 28m, 9m, 2.5m), Kw(Energieart.Druckluft, 1.5m, 0.8m, 0.2m)],
        ["2201"] = [Kw(Energieart.Strom, 40m, 14m, 3m), Kw(Energieart.Druckluft, 2m, 1.2m, 0.3m)],
        ["3101"] = [Kw(Energieart.Strom, 40m, 24m, 6m)],
        ["3201"] = [Kw(Energieart.Strom, 22m, 8m, 1.5m)],
        ["3301"] = [Kw(Energieart.Strom, 7.5m, 4m, 0.5m), Kw(Energieart.Druckluft, 3m, 2m, null)],
        ["4101"] = [new(Energieart.Strom, new Menge(18_000m, "W"), new Menge(6_000m, "W"), new Menge(300m, "W"))],
    };

    /// <summary>Energiepreise je kWh: Strom 0,24 € ab 2026 und 0,26 € ab 2027, Gas 0,085 €, Druckluft 0,31 € (Erzeugung samt Verlusten).</summary>
    public static IReadOnlyList<Energiepreisstand> Energiepreise { get; } =
    [
        new(Energieart.Strom, new DateOnly(2026, 1, 1), new Preis(0.24m, 1m, "KWH")),
        new(Energieart.Strom, new DateOnly(2027, 1, 1), new Preis(0.26m, 1m, "KWH")),
        new(Energieart.Gas, new DateOnly(2026, 1, 1), new Preis(0.085m, 1m, "KWH")),
        new(Energieart.Druckluft, new DateOnly(2026, 1, 1), new Preis(0.31m, 1m, "KWH")),
    ];

    /// <summary>Betriebsmittel der Demo; <c>FristTage</c> relativ zum Tag des Anlegens (Kundenform bald fällig, Messschieber überfällig).</summary>
    public sealed record Mittel(string Bezeichnung, Betriebsmittelart Art, string? Arbeitsplatz, string? Standort, int? FristTage = null, Menge? Standmenge = null,
        decimal? Anschaffungswert = null, string? Kunde = null, string? Kundenkennzeichnung = null, string? Bemerkung = null);

    public static IReadOnlyList<Mittel> Betriebsmittel { get; } =
    [
        new("Oberwerkzeug 88° R0,8 L=835", Betriebsmittelart.Werkzeug, "3201", "Werkzeugschrank Kantpresse", Anschaffungswert: 1_450m),
        new("Matrize V12 88° L=835", Betriebsmittelart.Werkzeug, "3201", "Werkzeugschrank Kantpresse", Anschaffungswert: 980m),
        new("Schneiddüse 1,5 mm", Betriebsmittelart.Werkzeug, "3101", "Düsenwechsler", Standmenge: new Menge(120m, "H"), Anschaffungswert: 85m),
        new("Schweißvorrichtung Rahmen 600 × 400", Betriebsmittelart.Vorrichtung, "4101", "Halle 2, Platz 4", FristTage: 150, Anschaffungswert: 3_200m, Bemerkung: "Jährliche Sichtprüfung der Spanner."),
        new("Spannvorrichtung Flansch Ø 120", Betriebsmittelart.Vorrichtung, "2201", "Vorrichtungslager", Anschaffungswert: 1_800m),
        new("Spritzgießform Deckel 2-fach", Betriebsmittelart.Form, null, "Formenlager Regal 3", FristTage: 20, Standmenge: new Menge(250_000m, "STK"),
            Kunde: "Demokunde 10001", Kundenkennzeichnung: "WZ-4711", Bemerkung: "Beistellung des Kunden; Wartung nach Vorgabe des Kunden."),
        new("Messschieber 0–150 mm digital", Betriebsmittelart.Pruefmittel, null, "Messraum", FristTage: -10, Anschaffungswert: 120m),
        new("Bügelmessschraube 25–50 mm", Betriebsmittelart.Pruefmittel, null, "Messraum", FristTage: 200, Anschaffungswert: 160m),
        new("Transportgestell Zuschnitte", Betriebsmittelart.Sonstiges, null, "Halle 1"),
    ];

    private static Energiebedarf Kw(Energieart art, decimal anschluss, decimal betrieb, decimal? bereitschaft) =>
        new(art, new Menge(anschluss, "KW"), new Menge(betrieb, "KW"), bereitschaft is { } r ? new Menge(r, "KW") : null);

    private static IEnumerable<DayOfWeek> Werktage() =>
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
}
