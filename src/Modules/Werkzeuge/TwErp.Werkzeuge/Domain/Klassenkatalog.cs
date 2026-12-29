using TwErp.Werkzeuge.Contracts;

namespace TwErp.Werkzeuge.Domain;

/// <summary>Merkmal einer Klasse. Das Kürzel ist, wo es eines gibt, der Feldname aus ISO 13399; so passen Tabellen von Händlern und CAM-Systemen ohne Übersetzung.</summary>
/// <param name="Einheit">„mm“ oder „°“; null bei Zahlen ohne Einheit und bei Text.</param>
/// <param name="IstText">Freier Text statt einer Zahl, z. B. „SK40“.</param>
public sealed record Merkmal(string Kuerzel, string Bezeichnung, string? Einheit = null, bool IstText = false);

/// <summary>Vorlage für Komponenten und Komplettwerkzeuge: welche Merkmale erfasst werden und woran die Standzeit gemessen wird.</summary>
/// <param name="Schluessel">Unveränderlich; steht an jeder Komponente.</param>
/// <param name="Standgroesse">Übliche Standgröße einer neuen Schneide in der Einheit der <paramref name="Standgroessenart"/>.</param>
/// <param name="Gesperrt">Nicht mehr wählbar.</param>
public sealed record Werkzeugklasse(string Schluessel, string Bezeichnung, Werkzeugart Art, IReadOnlyList<Merkmal> Merkmale, Standgroessenart? Standgroessenart = null, decimal? Standgroesse = null, bool Gesperrt = false);

/// <summary>Mitgelieferte Klassen. Standgrößen sind Richtwerte (Leitplanke B6), sie fehlen, wo keiner taugt; der Betrieb legt seine in OWZ1 fest.</summary>
public static class Klassenkatalog
{
    private const string Mm = "mm";
    private const string Grad = "°";

    private static readonly Merkmal Durchmesser = new("DC", "Schneidendurchmesser", Mm);
    private static readonly Merkmal Schneidenlaenge = new("APMX", "Schnitttiefe höchstens", Mm);
    private static readonly Merkmal Nutzlaenge = new("LU", "Nutzbare Länge", Mm);
    private static readonly Merkmal Gesamtlaenge = new("OAL", "Gesamtlänge", Mm);
    private static readonly Merkmal Schaft = new("DMM", "Schaftdurchmesser", Mm);
    private static readonly Merkmal Eckenradius = new("RE", "Eckenradius", Mm);
    private static readonly Merkmal Einstellwinkel = new("KAPR", "Einstellwinkel", Grad);
    private static readonly Merkmal Kuehlung = new("CNSC", "Kühlmittelzufuhr", IstText: true);
    private static readonly Merkmal Plattenform = new("MIID", "Passende Platte", IstText: true);
    private static readonly Merkmal Maschinenseite = new("DCONMS", "Aufnahmedurchmesser zur Maschine", Mm);
    private static readonly Merkmal Aufnahme = new("CCMS", "Aufnahme zur Maschine", IstText: true);

    public static IReadOnlyList<Werkzeugklasse> AbWerk { get; } =
    [
        new("SCHAFTFRAESER", "Schaftfräser", Werkzeugart.Schaftfraeser, [Durchmesser, Schneidenlaenge, Nutzlaenge, Gesamtlaenge, Schaft, Eckenradius, new("FHA", "Drallwinkel", Grad), Kuehlung], Standgroessenart.Zeit, 60m),
        new("PLANFRAESER", "Planfräser", Werkzeugart.Planfraeser, [Durchmesser, Schneidenlaenge, Einstellwinkel, Maschinenseite, new("OAH", "Bauhöhe", Mm), Plattenform], Standgroessenart.Zeit),
        new("BOHRER", "Bohrer", Werkzeugart.Bohrer, [Durchmesser, Nutzlaenge, Gesamtlaenge, Schaft, new("SIG", "Spitzenwinkel", Grad), new("TCHA", "Erreichbare Toleranz", IstText: true), Kuehlung], Standgroessenart.Weg, 20m),
        new("GEWINDEWERKZEUG", "Gewindewerkzeug", Werkzeugart.Gewindewerkzeug, [new("TDZ", "Gewinde", IstText: true), new("TP", "Steigung", Mm), Nutzlaenge, Gesamtlaenge, Schaft, new("TCTR", "Gewindetoleranz", IstText: true), new("PHD", "Kernloch", Mm)], Standgroessenart.Stueck),
        new("REIBAHLE", "Reibahle", Werkzeugart.Reibahle, [Durchmesser, new("TCHA", "Erreichbare Toleranz", IstText: true), Nutzlaenge, Gesamtlaenge, Schaft, Kuehlung], Standgroessenart.Weg),
        new("WENDESCHNEIDPLATTE", "Wendeschneidplatte", Werkzeugart.Wendeschneidplatte, [new("SSC", "Form und Größe", IstText: true), new("IC", "Eingeschriebener Kreis", Mm), new("S", "Dicke", Mm), new("LE", "Nutzbare Kantenlänge", Mm), Eckenradius, new("CBMD", "Spanformer", IstText: true), new("GRADE", "Sorte", IstText: true)], Standgroessenart.Zeit, 45m),
        new("TRAEGER", "Plattenträger", Werkzeugart.Traeger, [Durchmesser, new("CICT", "Plattensitze"), Einstellwinkel, Gesamtlaenge, Maschinenseite, Plattenform]),
        new("HALTER", "Halter", Werkzeugart.Halter, [Aufnahme, new("DCONWS", "Aufnahmedurchmesser zum Werkzeug", Mm), new("LPR", "Auskraglänge", Mm), new("BD", "Außendurchmesser", Mm), new("RPMX", "Drehzahl höchstens"), Kuehlung]),
        new("DREHHALTER", "Drehhalter", Werkzeugart.Drehhalter, [new("H", "Schafthöhe", Mm), new("B", "Schaftbreite", Mm), new("LF", "Funktionslänge", Mm), new("WF", "Funktionsbreite", Mm), Einstellwinkel, new("HAND", "Ausführung links oder rechts", IstText: true), Plattenform]),
        new("ZWISCHENSTUECK", "Spannzange, Verlängerung", Werkzeugart.Zwischenstueck, [Aufnahme, new("DCONWS", "Aufnahmedurchmesser zum Werkzeug", Mm), Gesamtlaenge, new("BD", "Außendurchmesser", Mm)]),
        new("SAEGEBLATT", "Sägeblatt, Sägeband", Werkzeugart.Saegeblatt, [Durchmesser, Gesamtlaenge, new("CW", "Schnittbreite", Mm), new("DCB", "Bohrung", Mm), new("ZPZ", "Zähne je Zoll"), new("ZAHNFORM", "Zahnform", IstText: true)], Standgroessenart.Stueck),
        new("MESSER", "Hobelmesser, Schneidmesser", Werkzeugart.Messer, [new("LE", "Nutzbare Kantenlänge", Mm), new("W1", "Breite", Mm), new("S", "Dicke", Mm)], Standgroessenart.Weg),
        new("VERSCHLEISSTEIL", "Düse, Schutzglas, Verschleißteil", Werkzeugart.Verschleissteil, [new("BD", "Außendurchmesser", Mm), new("DCB", "Bohrung", Mm), new("S", "Dicke", Mm), new("TDZ", "Gewinde", IstText: true)]),
    ];

    /// <summary>Mitgelieferte Klassen, ersetzt und ergänzt um die eigenen, nach Bezeichnung.</summary>
    public static IReadOnlyList<Werkzeugklasse> Mit(IEnumerable<Werkzeugklasse> eigene)
    {
        ArgumentNullException.ThrowIfNull(eigene);
        var alle = AbWerk.ToDictionary(k => k.Schluessel, StringComparer.Ordinal);
        foreach (var k in eigene)
        {
            alle[k.Schluessel] = k;
        }
        return [.. alle.Values.OrderBy(k => k.Bezeichnung, StringComparer.CurrentCulture)];
    }
}
