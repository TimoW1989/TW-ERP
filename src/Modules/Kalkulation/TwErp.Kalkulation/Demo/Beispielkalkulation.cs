using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Demo;

/// <summary>
/// Beispielteile des Demomandanten. Konsole 3 mm: gelasert, entgratet, gekantet, geschweißt und fremd gepulvert; die
/// Arbeitsgänge verweisen auf die Demo-Arbeitsplätze 3101, 3301, 3201 und 4101, die Sätze (Maschine + Lohn) entsprechen
/// deren Stammsätzen. Dieselben Werte zeigen die GUI-Entwürfe und das Designsystem; sie dienen zugleich als Referenztest.
/// </summary>
public static class Beispielkalkulation
{
    /// <summary>Standardzuschläge einer neuen Kalkulation (KA01): 8/10/9/6/12/2 %, Einmalkosten separat 10 %.</summary>
    public static Zuschlagssaetze Standardzuschlaege { get; } = new(
        MaterialgemeinkostenProzent: 8m,
        FremdleistungszuschlagProzent: 10m,
        VerwaltungsgemeinkostenProzent: 9m,
        VertriebsgemeinkostenProzent: 6m,
        GewinnProzent: 12m,
        SkontoProzent: 2m,
        EinmalkostenSeparatProzent: 10m);

    public static Kalkulationsauftrag Konsole(int losgroesse = 50) => new(
        Bezeichnung: "Konsole 3 mm, gelasert und gekantet",
        Losgroesse: losgroesse,
        MaterialeinzelkostenJeStueck: 4.64m,
        MaterialHinweis: "S235JR 3 mm, 0,59 kg inkl. Verschnitt",
        Arbeitsgaenge:
        [
            new("0010", "Laser TruLaser 3030", RuestzeitMin: 15m, StueckzeitMin: 0.62m, MaschinensatzEuro: 110m, LohnsatzEuro: 35m, Arbeitsplatz: "3101"),
            new("0020", "Entgraten", 5m, 0.8m, 18m, 40m, Arbeitsplatz: "3301"),
            new("0030", "Kanten", 25m, 1.1m, 58m, 37m, Arbeitsplatz: "3201"),
            new("0040", "Schweißen MAG", 10m, 2.4m, 30m, 42m, Arbeitsplatz: "4101"),
            new("0050", "Pulverbeschichten RAL 7016", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.JeStueck, 3.99m, LieferzeitAt: 5)),
        ],
        Einmalkosten: [new(Einmalkostenart.Programmierung, "Laserprogramm und Abwicklung", 45m, Verrechnung.Umlegen)],
        Zuschlaege: Standardzuschlaege);

    /// <summary>
    /// Distanzbuchse Ø20 × 30 aus Automatenstahl, galvanisch verzinkt (Konzept 3.7): Preiseinheit 100, Drehen auf 2101 mit
    /// übersteuerten Sätzen (Stangenlader, Bedienanteil 0,5, Energie getrennt), Verzinken je kg mit Mindestpreis, Programmierung
    /// umgelegt, Spannbacken separat. Material: 0,081383 kg × 1,04 Verschnitt × 1,45 €/kg je Stück.
    /// </summary>
    public static Kalkulationsauftrag Distanzbuchse(int losgroesse = 500) => new(
        Bezeichnung: "Distanzbuchse Ø20×30, verzinkt",
        Losgroesse: losgroesse,
        MaterialeinzelkostenJeStueck: 0.081383m * 1.04m * 1.45m,
        MaterialHinweis: "Automatenstahl Rund 20, Abschnitt 33 mm, 0,081383 kg × 1,04 × 1,45 €/kg",
        Arbeitsgaenge:
        [
            new("0010", "Drehen CNC mit Stangenlader", 45m, 0.85m, 52m, 36m, 36m, 0.5m, 2.40m, 0.60m, Arbeitsplatz: "2101", SatzUebersteuert: true),
            new("0020", "Verzinken galvanisch", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.JeKg, 0.95m, 85m, 25m, 5)),
        ],
        Einmalkosten:
        [
            new(Einmalkostenart.Programmierung, "CNC-Programm", 60m, Verrechnung.Umlegen),
            new(Einmalkostenart.Werkzeug, "Spannbacken weich", 180m, Verrechnung.Separat),
        ],
        Zuschlaege: Standardzuschlaege,
        Preiseinheit: 100,
        FertiggewichtKg: 0.052m);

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
                new("0010", "Drehen CNC", ergebnis.TrMin, ergebnis.TeMin, 50m, 38m, Arbeitsplatz: "2101", Detail: detail),
            ],
            Einmalkosten: [],
            Zuschlaege: Standardzuschlaege);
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
