using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Demo;

/// <summary>
/// Beispielteil des Demomandanten: Konsole 3 mm, gelasert, entgratet, gekantet,
/// geschweißt und fremd gepulvert. Dieselben Werte zeigen die GUI-Entwürfe und das
/// Designsystem; sie dienen zugleich als Referenztest.
/// </summary>
public static class Beispielkalkulation
{
    public static Kalkulationsauftrag Konsole(int losgroesse = 50) => new(
        Bezeichnung: "Konsole 3 mm, gelasert und gekantet",
        Losgroesse: losgroesse,
        MaterialeinzelkostenJeStueck: 4.64m,
        MaterialHinweis: "S235JR 3 mm, 0,59 kg inkl. Verschnitt",
        Arbeitsgaenge:
        [
            new("0010", "Laser TruLaser 3030", RuestzeitMin: 15m, StueckzeitMin: 0.62m, StundensatzEuro: 145m),
            new("0020", "Entgraten", 5m, 0.8m, 58m),
            new("0030", "Kanten", 25m, 1.1m, 95m),
            new("0040", "Schweißen MAG", 10m, 2.4m, 72m),
        ],
        SondereinzelkostenFertigungJeLos: 45m,
        Fremdleistungen: [new("Pulverbeschichten RAL 7016", 3.99m)],
        Zuschlaege: new(
            MaterialgemeinkostenProzent: 8m,
            FremdleistungszuschlagProzent: 10m,
            VerwaltungsgemeinkostenProzent: 9m,
            VertriebsgemeinkostenProzent: 6m,
            GewinnProzent: 12m,
            SkontoProzent: 2m));
}
