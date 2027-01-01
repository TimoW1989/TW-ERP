using TwErp.Pruefmittel.Contracts;

namespace TwErp.Pruefmittel.Domain;

/// <summary>Vorlage für Prüfmittel. Alle Werte sind Vorschläge und am Prüfmittel änderbar.</summary>
/// <param name="Schluessel">Unveränderlich; steht an jedem Prüfmittel und an Arbeitsgängen.</param>
/// <param name="Messgroesse">Was gemessen wird.</param>
/// <param name="IntervallMonate">null nur bei Hilfsmitteln.</param>
/// <param name="VorEinsatz">Was vor jedem Benutzen zu prüfen ist.</param>
/// <param name="Richtlinie">Regelwerk, auf das sich die Vorgaben beziehen.</param>
/// <param name="Gesperrt">Nicht mehr wählbar.</param>
/// <param name="Plan">Vorgabe für das Messprotokoll; null = nie gepflegt, dann gilt bei mitgelieferten Typen die ab Werk.</param>
public sealed record Pruefmitteltyp(string Schluessel, string Bezeichnung, string Messgroesse, Pruefmittelklasse Klasse, Kalibrierweg Weg, int? IntervallMonate, string? Einheit = null, decimal? Von = null, decimal? Bis = null, decimal? Aufloesung = null,
    Fehlergrenze? Fehlergrenze = null, string? VorEinsatz = null, string? Richtlinie = null, bool Gesperrt = false, Kalibrierplan? Plan = null);

/// <summary>Mitgelieferte Typen. Intervalle und Fehlergrenzen sind übliche Richtwerte (Leitplanke B6); der Betrieb legt seine in OPM1 fest.</summary>
public static class Typkatalog
{
    private const string Reinigen = "Reinigen, Nullstellung und leichten Lauf prüfen.";

    /// <summary>Längenmaße gegen Endmaße bei 20 ± 2 °C; die Messunsicherheit kennt nur der Betrieb.</summary>
    private static Kalibrierplan Endmasse(params decimal[] soll) => new(Entscheidungsregel.Einfach, null, 18m, 22m, null, ["ENDMASS"], [.. soll.Select(s => new Planpunkt(s))]);

    public static IReadOnlyList<Pruefmitteltyp> AbWerk { get; } =
    [
        new("MESSSCHIEBER", "Messschieber", "Länge", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Intern, 12, "mm", 0m, 150m, 0.01m, new(0.03m), "Messflächen reinigen, schließen: Anzeige 0,00, kein Lichtspalt.", "VDI/VDE/DGQ 2618", Plan: Endmasse(0m, 30m, 41.3m, 131.4m)),
        new("TIEFENMASS", "Tiefenmessschieber", "Tiefe", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Intern, 12, "mm", 0m, 200m, 0.01m, new(0.03m), "Auf ebener Fläche nullen.", "VDI/VDE/DGQ 2618", Plan: Endmasse(0m, 50m, 100m, 200m)),
        new("BUEGELMESSSCHRAUBE", "Bügelmessschraube", "Länge", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Intern, 12, "mm", 0m, 25m, 0.001m, new(0.004m), "Messflächen reinigen, Null oder Einstellmaß mit der Ratsche prüfen.", "VDI/VDE/DGQ 2618", Plan: Endmasse(0m, 5.1m, 10.3m, 15m, 20.2m, 25m)),
        new("INNENMESSGERAET", "Innenmessschraube, Innenmessgerät", "Bohrung", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Intern, 12, "mm", null, null, 0.001m, new(0.005m), "Im Einstellring einstellen.", "VDI/VDE/DGQ 2618", Plan: Endmasse() with { Normale = ["EINSTELLRING"] }),
        new("MESSUHR", "Messuhr, Fühlhebelmessgerät", "Weg", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 12, "mm", 0m, 10m, 0.01m, new(0.015m), "Taster und Einspannung auf festen Sitz prüfen.", "VDI/VDE/DGQ 2618"),
        new("GRENZLEHRE", "Grenzlehrdorn, Grenzrachenlehre", "Maß gut/schlecht", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 24, VorEinsatz: "Auf Grat und Verschleiß der Gutseite sehen.", Richtlinie: "VDI/VDE/DGQ 2618"),
        new("GEWINDELEHRE", "Gewindelehrdorn, Gewindelehrring", "Gewinde gut/schlecht", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 12, VorEinsatz: "Gewinde reinigen, nie mit Kraft drehen.", Richtlinie: "VDI/VDE/DGQ 2618"),
        new("HOEHENMESSGERAET", "Höhenmessgerät", "Höhe", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 12, "mm", 0m, 600m, 0.01m, new(0.02m), "Auf der Messplatte nullen.", "VDI/VDE/DGQ 2618"),
        new("KOORDINATENMESSGERAET", "Koordinatenmessgerät", "Form und Lage", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 12, "mm", VorEinsatz: "Taster an der Kugel einmessen.", Richtlinie: "DIN EN ISO 10360"),
        new("RAUHEIT", "Rauheitsmessgerät", "Rauheit", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 12, "µm", VorEinsatz: "Am Raunormal prüfen."),
        new("HAERTE", "Härteprüfgerät", "Härte", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 12, VorEinsatz: "An der Härtevergleichsplatte prüfen."),
        new("SCHICHTDICKE", "Schichtdickenmessgerät", "Schichtdicke", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 12, "µm", VorEinsatz: "Auf blankem Grundwerkstoff nullen, Folie prüfen."),
        new("GLANZ", "Glanzmessgerät", "Glanz", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 12, "GE", VorEinsatz: "An der Kontrollplatte prüfen."),
        new("DICKE_KUNSTSTOFF", "Dickenmessgerät Kunststoff", "Dicke", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Intern, 12, "mm", 0m, 25m, 0.01m, new(0.02m), "Nullen, Messkraft beachten.", Plan: Endmasse(0m, 1m, 5m, 10m, 20m)),
        new("WAAGE", "Waage", "Masse", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Intern, 12, "kg", VorEinsatz: "Waagerecht stellen, nullen.", Plan: Kalibrierplan.Leer with { Normale = ["PRUEFGEWICHT"] }),
        new("TEMPERATUR", "Temperaturmessgerät", "Temperatur", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 12, "°C"),
        new("DRUCK", "Druckmessgerät, Manometer", "Druck", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 12, "bar", VorEinsatz: "Drucklos: Zeiger auf null."),
        new("DREHMOMENT", "Drehmomentschlüssel", "Drehmoment", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Extern, 12, "Nm", VorEinsatz: "Nach Gebrauch entspannen.", Richtlinie: "DIN EN ISO 6789"),
        new("WINKEL", "Winkel, Winkelmesser", "Winkel", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Intern, 24, "°", VorEinsatz: Reinigen),
        new("SCHWEISSNAHTLEHRE", "Schweißnahtlehre", "Nahtmaß", Pruefmittelklasse.Ueberwacht, Kalibrierweg.Intern, 24, "mm", VorEinsatz: Reinigen),
        new("RADIENLEHRE", "Radienlehre, Fühlerlehre", "Radius, Spalt", Pruefmittelklasse.Hilfsmittel, Kalibrierweg.Keiner, null, "mm"),
        new("MASSBAND", "Maßband, Stahlmaßstab", "Länge", Pruefmittelklasse.Hilfsmittel, Kalibrierweg.Keiner, null, "mm"),
        new("ENDMASS", "Endmaßsatz", "Länge", Pruefmittelklasse.Normal, Kalibrierweg.ExternAkkreditiert, 24, "mm", VorEinsatz: "Handschuhe, reinigen, temperieren.", Richtlinie: "DIN EN ISO 3650"),
        new("EINSTELLRING", "Einstellring", "Durchmesser", Pruefmittelklasse.Normal, Kalibrierweg.ExternAkkreditiert, 24, "mm", VorEinsatz: "Reinigen, temperieren."),
        new("PRUEFGEWICHT", "Prüfgewicht", "Masse", Pruefmittelklasse.Normal, Kalibrierweg.ExternAkkreditiert, 24, "kg", VorEinsatz: "Nur mit Handschuhen anfassen."),
    ];

    /// <summary>Katalog ab Werk mit den eigenen Zeilen darüber, nach Bezeichnung.</summary>
    public static IReadOnlyList<Pruefmitteltyp> Mit(IEnumerable<Pruefmitteltyp> eigene)
    {
        var gepflegt = eigene.ToDictionary(t => t.Schluessel, StringComparer.Ordinal);
        var bekannt = AbWerk.Select(t => t.Schluessel).ToHashSet(StringComparer.Ordinal);
        return [.. AbWerk.Select(t => gepflegt.TryGetValue(t.Schluessel, out var g) ? g with { Plan = g.Plan ?? t.Plan } : t).Concat(gepflegt.Values.Where(t => !bekannt.Contains(t.Schluessel))).OrderBy(t => t.Bezeichnung, StringComparer.Create(new("de-DE"), true))];
    }
}
