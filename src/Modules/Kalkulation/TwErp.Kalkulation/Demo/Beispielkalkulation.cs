using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Baugruppen;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kalkulation.Domain.Folgen;
using TwErp.Kalkulation.Domain.Fremdleistungen;

namespace TwErp.Kalkulation.Demo;

/// <summary>
/// Beispielteile des Demomandanten. Konsole 3 mm: gelasert, entgratet, gekantet, geschweißt und fremd gepulvert; die
/// Arbeitsgänge verweisen auf die Demo-Arbeitsplätze 3101, 3301, 3201 und 4101, die Sätze (Maschine + Lohn) entsprechen
/// deren Stammsätzen. Dieselben Werte zeigen die GUI-Entwürfe und das Designsystem; sie dienen zugleich als Referenztest.
/// </summary>
public static class Beispielkalkulation
{
    /// <summary>Standardzuschläge einer neuen Kalkulation (KA01): 8/10/9/6/12/2 %, Einmalkosten separat 10 % (Satzvorgaben von STANDARD 1).</summary>
    public static Zuschlagssaetze Standardzuschlaege => Standardschema.Vorgabesaetze;

    /// <summary>Kennung des zweiten Demoschemas.</summary>
    public const string FgkSchemaKennung = "FGK-PROVISION";

    /// <summary>
    /// Zweites Demoschema (Abnahme Paket 2): Maschinen- und Lohnkosten getrennt, Fertigungsgemeinkosten 60 % auf den
    /// Fertigungslohn, Barverkaufspreis, Vertreterprovision 5 % und Skonto 2 % im Hundert. Sonst wie STANDARD 1.
    /// </summary>
    public static Kalkulationsschema FgkProvision() => new(FgkSchemaKennung, 1,
    [
        new("10", "Materialeinzelkosten", Zeilentyp.Kostenart, [Kostenart.Material], []),
        new("20", "Materialgemeinkosten", Zeilentyp.ZuschlagVomHundert, [], ["10"], 8m, Uebersteuerbar: true),
        new("30", "Materialkosten", Zeilentyp.Summe, [], ["10", "20"], Rolle: Schemarolle.Materialkosten, Zwischensumme: true),
        new("40", "Maschinenkosten", Zeilentyp.Kostenart,
            [Kostenart.RuestenMaschine, Kostenart.RuestenEnergie, Kostenart.LaufenMaschine, Kostenart.LaufenEnergie], []),
        new("41", "Fertigungslohn", Zeilentyp.Kostenart, [Kostenart.RuestenLohn, Kostenart.LaufenLohn], []),
        new("42", "Fertigungsgemeinkosten", Zeilentyp.ZuschlagVomHundert, [], ["41"], 60m, Uebersteuerbar: true),
        new("43", "Verbrauchsmaterial", Zeilentyp.Kostenart, [Kostenart.Verbrauch], []),
        new("45", "Fertigungskosten", Zeilentyp.Summe, [], ["40", "41", "42", "43"], Rolle: Schemarolle.Fertigungskosten, Zwischensumme: true),
        new("50", "Einmalkosten umgelegt", Zeilentyp.Kostenart, [Kostenart.EinmalkostenUmgelegt], []),
        new("60", "Fremdleistungen", Zeilentyp.Kostenart, [Kostenart.Fremdleistung], []),
        new("70", "Fremdleistungszuschlag", Zeilentyp.ZuschlagVomHundert, [], ["60"], 10m, Uebersteuerbar: true),
        new("80", "Herstellkosten", Zeilentyp.Summe, [], ["30", "45", "50", "60", "70"], Rolle: Schemarolle.Herstellkosten, Zwischensumme: true),
        new("90", "Verwaltungsgemeinkosten", Zeilentyp.ZuschlagVomHundert, [], ["80"], 9m, Uebersteuerbar: true),
        new("100", "Vertriebsgemeinkosten", Zeilentyp.ZuschlagVomHundert, [], ["80"], 6m, Uebersteuerbar: true),
        new("110", "Selbstkosten", Zeilentyp.Summe, [], ["80", "90", "100"], Rolle: Schemarolle.Selbstkosten, Zwischensumme: true),
        new("120", "Gewinn", Zeilentyp.ZuschlagVomHundert, [], ["110"], 12m, Uebersteuerbar: true),
        new("125", "Barverkaufspreis", Zeilentyp.Summe, [], ["110", "120"], Rolle: Schemarolle.Barverkaufspreis, Zwischensumme: true),
        new("130", "Vertreterprovision im Hundert", Zeilentyp.ZuschlagImHundert, [], ["125"], 5m, Uebersteuerbar: true),
        new("135", "Skonto im Hundert", Zeilentyp.ZuschlagImHundert, [], ["125", "130"], 2m, Uebersteuerbar: true),
        new("140", "Verkaufspreis Staffelmenge", Zeilentyp.Summe, [], ["125", "130", "135"], Rolle: Schemarolle.Verkaufspreis, Zwischensumme: true),
        new("150", "Einmalkosten separat", Zeilentyp.EinmalkostenSeparat, [], [], 10m, Uebersteuerbar: true),
    ], "Fertigungsgemeinkosten auf Lohn, Provision");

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
        Saetze: [],
        Teil: OhneArtikel,
        Staffelmengen: [1, 10, 50, 100, 500]);

    /// <summary>Die Beispielteile stehen nicht im Artikelstamm und sind ausdrücklich so gekennzeichnet.</summary>
    private static Teilbezug OhneArtikel { get; } = new(OhneArtikel: true);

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
        Saetze: [],
        Preiseinheit: 100,
        FertiggewichtKg: 0.052m,
        Teil: OhneArtikel,
        Staffelmengen: [100, 200, 500, 1000, 5000]);

    /// <summary>Maschinenparameter des Demo-Arbeitsplatzes 2101 „Drehen CNC“ (wie im Demostamm des Moduls Ressourcen).</summary>
    public static Maschinendaten DrehenCnc { get; } = new(4000, 15m, 3m, "Arbeitsplatz 2101");

    private static Elementeingabe E(string typ, string bezeichnung, params (string Name, decimal Wert)[] werte) =>
        new(typ, bezeichnung, null, werte.ToDictionary(w => w.Name, w => (decimal?)w.Wert));

    /// <summary>Detail des Dreh-AG der Welle: Rohteil Ø40 × 120, C45 (P2), Hartmetall.</summary>
    public static Detailauftrag WelleDetail() => new(
        Zerspanungskopf.Neu("P2", "HM", 40m, 10m, 30m, 5m, 2m),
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
            Saetze: [],
            Teil: OhneArtikel,
            Staffelmengen: [10, 25, 50, 100, 500]);
    }

    /// <summary>Unterteile der Demobaugruppe mit ihrer Menge je Halter.</summary>
    public static IReadOnlyList<(Kalkulationsauftrag Teil, int Menge)> Halterteile { get; } =
    [
        (new("Grundplatte 10 mm zum Halter", 20, 5.60m, "S235JR 10 mm, 4,1 kg inkl. Verschnitt",
            [new("0010", "Laser TruLaser 3030", 15m, 1.2m, 110m, 35m, Arbeitsplatz: "3101"), new("0020", "Entgraten", 5m, 1m, 18m, 40m, Arbeitsplatz: "3301")], [], [], FertiggewichtKg: 3.1m, Teil: OhneArtikel), 1),
        (new("Rippe 6 mm zum Halter", 40, 0.85m, "S235JR 6 mm, 0,6 kg inkl. Verschnitt",
            [new("0010", "Laser TruLaser 3030", 15m, 0.45m, 110m, 35m, Arbeitsplatz: "3101"), new("0020", "Entgraten", 5m, 0.5m, 18m, 40m, Arbeitsplatz: "3301")], [], [], FertiggewichtKg: 0.45m, Teil: OhneArtikel), 2),
    ];

    /// <summary>Schweißbaugruppe aus einer Grundplatte und zwei Rippen mit eigener Kalkulation, zwei Kaufteilen, Schweißen und Fremdverzinken nach Gewicht.</summary>
    public static Kalkulationsauftrag Halter(IReadOnlyList<Unterteil> teile) => new("Halter geschweißt, verzinkt", 20, 0m, null,
        [
            new("0010", "Schweißen MAG", 20m, 6m, 30m, 42m, VerbrauchJeStueckEuro: 0.35m, Arbeitsplatz: "4101"),
            new("0020", "Verzinken galvanisch", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.JeKg, 0.95m, 85m, 25m, 5)),
        ], [], [], FertiggewichtKg: 4.1m,
        Materialpositionen: [new("Schweißmutter M12", Materialart.Menge, MengeJeTeil: 2m, Einheit: "STK", PreisEuro: 0.18m)],
        Teil: OhneArtikel, Staffelmengen: [10, 20, 50, 100], Unterteile: teile);

    /// <summary>Richtpreise des Demomandanten in €/kg (erfunden) je Werkstoffnummer des Demostamms.</summary>
    public static IReadOnlyDictionary<string, decimal> Richtpreise { get; } = new Dictionary<string, decimal>
    {
        ["1.0038"] = 1.10m,
        ["1.0503"] = 1.35m,
        ["1.4301"] = 4.20m,
        ["EN AW-6082"] = 4.60m,
        ["PE1000"] = 5.00m,
        ["PE500"] = 4.10m,
        ["PP-H"] = 3.90m,
    };

    /// <summary>Steht als Bemerkung an jedem Demopreis, damit ihn niemand für einen echten hält.</summary>
    public const string Demopreis = "Demopreis, erfunden";

    /// <summary>Preise für Fremdleistungen des Demomandanten (erfunden); 100005 ist die Verzinkerei im Demostamm der Partner, die übrigen sind Freitext.</summary>
    public static IReadOnlyList<(string Art, string? Lieferant, string? Nummer, Abrechnungsbasis Basis, Preisstufe[] Staffel, decimal Mindest, decimal Transport, int Lieferzeit)> Fremdpreise { get; } =
    [
        ("VERZINKEN", "Demo Verzinkerei", "100005", Abrechnungsbasis.JeKg, [new(0m, 0.95m), new(100m, 0.80m), new(500m, 0.65m)], 85m, 25m, 5),
        ("VERZINKEN", "Demo Galvanik Nord", null, Abrechnungsbasis.JeStueck, [new(0m, 0.40m), new(500m, 0.28m)], 60m, 35m, 8),
        ("ELOXIEREN", "Demo Eloxalwerk", null, Abrechnungsbasis.JeStueck, [new(0m, 2.60m), new(100m, 1.90m)], 75m, 25m, 7),
        ("ELOXIEREN", "Beispiel Oberflächentechnik", null, Abrechnungsbasis.JeM2, [new(0m, 38m), new(10m, 32m)], 90m, 20m, 6),
        ("BRUENIEREN", "Demo Galvanik Nord", null, Abrechnungsbasis.JeKg, [new(0m, 2.40m), new(100m, 1.90m)], 45m, 20m, 4),
        ("PHOSPHATIEREN", "Demo Galvanik Nord", null, Abrechnungsbasis.JeKg, [new(0m, 1.90m), new(200m, 1.50m)], 50m, 20m, 4),
        ("PULVERBESCHICHTEN", "Beispiel Oberflächentechnik", null, Abrechnungsbasis.JeM2, [new(0m, 14m), new(50m, 11m)], 60m, 20m, 5),
        ("PULVERBESCHICHTEN", "Muster Pulverwerk", null, Abrechnungsbasis.JeStueck, [new(0m, 4.80m), new(100m, 3.90m)], 80m, 30m, 5),
        ("HAERTEN", "Demo Härterei", null, Abrechnungsbasis.JeKg, [new(0m, 2.80m), new(50m, 2.20m)], 120m, 30m, 6),
        ("HAERTEN", "Muster Wärmebehandlung", null, Abrechnungsbasis.Pauschal, [new(0m, 190m)], 0m, 0m, 10),
    ];

    /// <summary>Arbeitsgangfolgen des Demomandanten mit seinen Arbeitsplätzen; die Zeiten sind Richtwerte zum Anpassen.</summary>
    public static IReadOnlyList<Folgenangabe> Folgen { get; } =
    [
        new("Drehteil von der Stange", "drehteil", [new("0010", "Drehen CNC", "2101", 40m, 3m), new("0020", "Entgraten", "3301", 0m, 0.5m)]),
        new("Drehteil, verzinkt", null, [new("0010", "Drehen CNC", "2101", 40m, 3m), new("0020", "Entgraten", "3301", 0m, 0.5m), new("0030", "Verzinken", FremdArt: "VERZINKEN")]),
        new("Frästeil, zwei Aufspannungen", "fraesteil", [new("0010", "Fräsen Seite 1", "2201", 45m, 6m), new("0020", "Fräsen Seite 2", "2201", 30m, 4m), new("0030", "Entgraten", "3301", 0m, 1.5m)]),
        new("Blechteil lasern und kanten", "blechteil", [new("0010", "Laserschneiden", "3101", 15m, 0.6m), new("0020", "Entgraten", "3301", 5m, 0.8m), new("0030", "Kanten", "3201", 25m, 1.1m)]),
        new("Schweißbaugruppe", "schweissbaugruppe", [new("0010", "Heften und Schweißen MAG", "4101", 30m, 28m), new("0020", "Verputzen", "3301", 0m, 6m)]),
    ];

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
