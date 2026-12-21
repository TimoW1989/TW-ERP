using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Demo;

/// <summary>
/// Beispielteil des Demomandanten: Konsole 3 mm, gelasert, entgratet, gekantet,
/// geschweißt und fremd gepulvert. Die Arbeitsgänge verweisen auf die Demo-Arbeitsplätze
/// 3101, 3301, 3201 und 4101; die Sätze entsprechen deren Stammsätzen. Dieselben Werte zeigen die GUI-Entwürfe und das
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
            new("0010", "Laser TruLaser 3030", RuestzeitMin: 15m, StueckzeitMin: 0.62m, StundensatzEuro: 145m, Arbeitsplatz: "3101"),
            new("0020", "Entgraten", 5m, 0.8m, 58m, "3301"),
            new("0030", "Kanten", 25m, 1.1m, 95m, "3201"),
            new("0040", "Schweißen MAG", 10m, 2.4m, 72m, "4101"),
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

    /// <summary>Maschinenparameter des Demo-Arbeitsplatzes 2101 „Drehen CNC“ (wie im Demostamm des Moduls Ressourcen).</summary>
    public static Maschinendaten DrehenCnc { get; } = new(4000, 15m, 3m, "Arbeitsplatz 2101");

    private static Elementeingabe E(string typ, string bezeichnung, params (string Name, decimal Wert)[] werte) =>
        new(typ, bezeichnung, null, werte.ToDictionary(w => w.Name, w => (decimal?)w.Wert));

    /// <summary>Detail des Dreh-AG der Welle: Rohteil Ø40 × 120, C45 (P2), Hartmetall.</summary>
    public static Detailauftrag WelleDetail() => new(
        new Detailkopf("P2", "HM", 40m, 10m, 30m, 5m, 2m),
        [new Aufspannung("Stange im Dreibackenfutter", 20m, 0m,
        [
            E("plandrehen", "Stirnseite plan", ("aufmass", 1m)),
            E("laengsdrehen", "Absatz Ø35", ("dBis", 35m), ("laenge", 70m)),
            E("laengsdrehen", "Gewindezapfen Ø24", ("dVon", 35m), ("dBis", 24m), ("laenge", 25m)),
            E("einstich", "Gewindefreistich", ("d", 24m), ("tiefe", 1m), ("breite", 4m)),
            E("gewindedrehen", "Gewinde M24×1,5", ("d", 24m), ("steigung", 1.5m), ("laenge", 20m)),
            E("fase", "Fase 1×45° am Gewinde", ("d", 24m), ("breite", 1m)),
            E("abstechen", "Abstechen auf Länge", ("d", 40m)),
        ])]);

    /// <summary>
    /// Zweites Demoteil: Welle Ø40 × 120 aus C45, 50 Stk, gedreht auf 2101 mit Detailkalkulation; tr/te stammen aus dem Detail.
    /// </summary>
    public static Kalkulationsauftrag Welle(int losgroesse = 50)
    {
        var detail = WelleDetail();
        var ergebnis = Detailrechner.Berechne(detail, DrehenCnc);
        return new(
            Bezeichnung: "Welle Ø40×120 C45",
            Losgroesse: losgroesse,
            MaterialeinzelkostenJeStueck: 2.35m,
            MaterialHinweis: "C45 Rund 40 Stange, 125 mm je Teil mit Abstich, 1,23 kg",
            Arbeitsgaenge:
            [
                new("0010", "Drehen CNC", ergebnis.TrMin, ergebnis.TeMin, 88m, "2101", Detail: detail),
            ],
            SondereinzelkostenFertigungJeLos: 0m,
            Fremdleistungen: [],
            Zuschlaege: Konsole().Zuschlaege);
    }

    /// <summary>Bausteinbibliothek des Demomandanten.</summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<Elementeingabe> Elemente)> Bausteine() =>
    [
        ("M8 Gewindebohrung 15 tief", [
            E("bohren", "Kernloch Ø6,8", ("d", 6.8m), ("tiefe", 18m)),
            E("senken", "Senkung 90°", ("d", 9m), ("tiefe", 1m)),
            E("gewindebohren", "Gewinde M8", ("d", 8m), ("tiefe", 15m)),
        ]),
        ("M12 Gewindebohrung 20 tief", [
            E("bohren", "Kernloch Ø10,2", ("d", 10.2m), ("tiefe", 24m)),
            E("senken", "Senkung 90°", ("d", 13m), ("tiefe", 1m)),
            E("gewindebohren", "Gewinde M12", ("d", 12m), ("tiefe", 20m)),
        ]),
        ("Spannen Dreibackenfutter", [E("planzeit", "Spannen und Entnehmen", ("zeitJeStueck", 0.3m))]),
        ("Messen je Merkmal, jedes 5. Teil", [E("planzeit", "Messen Bügelmessschraube", ("zeitJeStueck", 0.2m), ("haeufigkeit", 5m))]),
        ("Entgraten von Hand", [E("planzeit", "Entgraten von Hand", ("zeitJeStueck", 0.25m))]),
        ("Erstteilprüfung", [E("planzeit", "Erstteilprüfung mit Protokoll", ("zeitJeLos", 10m))]),
    ];
}
