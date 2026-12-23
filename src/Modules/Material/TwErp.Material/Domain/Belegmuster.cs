using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;

namespace TwErp.Material.Domain;

/// <summary>Erfundene Position je Vorlage mit gefüllten Feldern, für die Vorschau in OMB1 und die Vergleichstexte der Tests.</summary>
public static class Belegmuster
{
    private const string Kunde = "100001";

    public static (Positionsanfrage Position, Belegartikel Artikel) Fuer(string vorlage, Belegzweck zweck, bool englisch = false)
    {
        var (bezeichnung, artikel, position) = Muster(vorlage);
        return (position with
        {
            Zweck = zweck,
            Englisch = englisch,
            Bezeichnung = bezeichnung,
            Partner = Kunde,
            Index = artikel.Zeichnungsnummer is null ? null : "C",
            Kundenbestellung = "4500012345, Pos. 20",
        }, artikel with { Eigentuemer = Kunde });
    }

    private static Belegartikel Pe1000(string nummer, string vorlage) => new(nummer, vorlage)
    {
        Werkstoffart = Werkstoffart.Kunststoff,
        Werkstoffname = "PE 1000",
        Werkstoffnummer = "PE1000",
        Werkstoffnamen = ["PE1000", "PE 1000"],
        Farbe = "natur",
        Sorte = "REIN",
        DichteGcm3 = 0.93m,
    };

    private static Belegartikel Metall(string nummer, string vorlage, Werkstoffart art, string name, string werkstoffnummer, decimal dichte) => new(nummer, vorlage)
    {
        Werkstoffart = art,
        Werkstoffname = name,
        Werkstoffnummer = werkstoffnummer,
        Werkstoffnamen = [name, werkstoffnummer],
        DichteGcm3 = dichte,
    };

    private static Belegartikel C45(string nummer, string vorlage) => Metall(nummer, vorlage, Werkstoffart.Stahl, "C45", "1.0503", 7.85m);

    private static Belegartikel S235(string nummer, string vorlage) => Metall(nummer, vorlage, Werkstoffart.Stahl, "S235JR", "1.0038", 7.85m);

    private static Belegartikel MitGewicht(Belegartikel a, decimal kg) => a with { Umrechnung = new("STK", [new("KG", kg, 1m)]) };

    /// <summary>Halbzeug mit den Brücken aus seiner Geometrie, wie am Artikel.</summary>
    private static Belegartikel MitMassen(Belegartikel a, Halbzeugform form, Masse masse) => a with
    {
        Form = form,
        Masse = masse,
        Umrechnung = new("KG", Halbzeuggeometrie.Bruecken(form, Artikelregeln.Rechenmasse(masse, a.Endstaerke), a.DichteGcm3, "KG").Wert),
    };

    private static Positionsanfrage Stk(decimal menge) => new(Belegzweck.Angebot) { Menge = menge, Einheit = "STK" };

    private static Positionsanfrage Mit(decimal menge, string einheit, decimal? stueck = null) => new(Belegzweck.Angebot) { Menge = menge, Einheit = einheit, Stueckzahl = stueck, Preiseinheit = einheit };

    private static (string Bezeichnung, Belegartikel Artikel, Positionsanfrage Position) Muster(string vorlage) => vorlage switch
    {
        "granulat" or "eigenmischung" => ("Granulat PE 1000 natur", Pe1000("10000001", vorlage) with
        {
            Form = Halbzeugform.Granulat,
            HerstellerTeilenummer = "G-1000-N",
            Umrechnung = new("KG", [new("SACK", 1m, 25m)]),
            Gebinde = new("Sack", 25m, "KG"),
        }, Mit(1000m, "KG") with { Zeugnis = "Werkszeugnis 2.2" }),
        "masterbatch" => ("Masterbatch schwarz", Pe1000("10000002", vorlage) with
        {
            Form = Halbzeugform.Granulat,
            Farbe = "schwarz",
            Sorte = null,
            Umrechnung = new("KG", [new("SACK", 1m, 25m)]),
            Gebinde = new("Sack", 25m, "KG"),
        }, Mit(100m, "KG")),
        "mahlgut" => ("Mahlgut PE 1000 Schwarz-Bunt", Pe1000("10000003", vorlage) with
        {
            Form = Halbzeugform.Granulat,
            Farbe = "schwarz",
            Sorte = "Schwarz-Bunt",
            Rezyklat = Rezyklatart.Mahlgut,
            Chargenpflichtig = true,
            Umrechnung = new("KG", [new("BIGBAG", 1m, 400m)]),
            Gebinde = new("Big Bag", 400m, "KG"),
        }, Mit(800m, "KG") with { Chargen = [new("26-000412", 800m)] }),
        "pulverlack" => ("Pulverlack Anthrazitgrau", new Belegartikel("10000004", vorlage)
        {
            Form = Halbzeugform.Pulver,
            Farbe = "RAL 7016",
            Glanzgrad = Domain.Glanzgrad.Seidenglaenzend,
            HerstellerTeilenummer = "PL-7016-SG",
            Umrechnung = new("KG", [new("KARTON", 1m, 20m)]),
            Gebinde = new("Karton", 20m, "KG"),
        }, Mit(60m, "KG")),
        "stange" => ("Rundstahl Ø 40 C45", MitMassen(C45("20000001", vorlage) with { Zustand = "+C", Ausfuehrung = "gezogen h9", Norm = "EN 10278" }, Halbzeugform.StangeRund, new(40m, Laenge: 6000m)),
            Mit(60m, "M") with { Zeugnis = "Abnahmeprüfzeugnis 3.1" }),
        "rohr" => ("Rohr 1.4301", MitMassen(Metall("20000003", vorlage, Werkstoffart.Edelstahl, "1.4301", "1.4301", 7.9m) with { Ausfuehrung = "nahtlos", Norm = "EN 10216-5" }, Halbzeugform.Rohr, new(60.3m, 5m, Laenge: 6000m)),
            Mit(12m, "M")),
        "profil" => ("Winkelprofil 40 × 40 × 4 S235JR", S235("20000006", vorlage) with { Form = Halbzeugform.Profil, Masse = new(Laenge: 6000m), Norm = "EN 10056-1", Umrechnung = new("KG", [new("M", 1m, 2.42m)]) },
            Mit(24m, "M")),
        "blech" => ("Blech 1.4301 3 mm", MitMassen(Metall("20000004", vorlage, Werkstoffart.Edelstahl, "1.4301", "1.4301", 7.9m) with { Ausfuehrung = "kaltgewalzt 2B, einseitig foliert" }, Halbzeugform.Blech, new(3m, Laenge: 3000m, Breite: 1500m)),
            Stk(5m)),
        "platte-zukauf" or "pressplatte" => ("Platte PE 1000 natur REIN 20 mm", MitMassen(Pe1000("30000005", vorlage) with { Oberflaeche = Domain.Oberflaeche.Gehobelt, DickentoleranzMm = 0.5m }, Halbzeugform.Platte, new(20m, Laenge: 2000m, Breite: 1000m)),
            Mit(10m, "M2", 5m)),
        "extrusionsprofil" => ("Führungsprofil PE 1000 natur", Pe1000("30000004", vorlage) with
        {
            Form = Halbzeugform.Profil,
            Zeichnungsnummer = "P-118",
            Masse = new(Laenge: 3000m),
            Umrechnung = new("KG", [new("M", 1m, 0.42m)]),
        }, Mit(600m, "M", 200m)),
        Belegkatalog.Zuschnittvorlage => ("Zuschnitt PE 1000 natur", Pe1000("40000002", vorlage) with
        {
            Form = Halbzeugform.Platte,
            Oberflaeche = Domain.Oberflaeche.Gehobelt,
            Masse = new(25m, Laenge: 500m, Breite: 300m),
            Endstaerke = 23m,
            DickentoleranzMm = 0.3m,
            Kanten = Kantenausfuehrung.Gefast,
            Chargenpflichtig = true,
            KundenSachnummer = "88-1204",
            Umrechnung = new("STK", [new("KG", 3.2085m, 1m)]),
        }, Stk(40m) with { Chargen = [new("26-000398", 40m)] }),
        "spritzgussteil" => ("Schutzkappe Ø 32", MitGewicht(Pe1000("50000003", vorlage) with { Zeichnungsnummer = "K-1205", KundenSachnummer = "77120-03" }, 0.0061m), Stk(10_000m)),
        "blechteil" => ("Abdeckblech 600 × 400", MitGewicht(S235("50000006", vorlage) with { Zeichnungsnummer = "B-0772", Beschichtung = "pulverbeschichtet", Farbton = "RAL 7016", Glanzgrad = Domain.Glanzgrad.Seidenglaenzend }, 5.65m), Stk(50m)),
        "drehteil" or "fraesteil" or "fertigteil-sonstig" => ("Achse Ø 38 × 120", MitGewicht(C45("50000002", vorlage) with { Zustand = "+QT", Beschichtung = "brüniert", Zeichnungsnummer = "Z-2041-07", KundenSachnummer = "4711-220" }, 1.05m),
            Stk(200m) with { Zeugnis = "Abnahmeprüfzeugnis 3.1" }),
        "montagebaugruppe" => ("Lagerbock montiert", MitGewicht(new Belegartikel("60000001", vorlage) { Zeichnungsnummer = "M-4410", KundenSachnummer = "51-0098" }, 3.6m), Stk(20m)),
        "schweissbaugruppe" => ("Konsole geschweißt", MitGewicht(S235("60000004", vorlage) with { Zeichnungsnummer = "S-2290", Beschichtung = "feuerverzinkt nach EN ISO 1461" }, 2.4m), Stk(10m)),
        "handelsware" => ("Zylinderschraube M8 × 30", new Belegartikel("70000001", vorlage) { Norm = "ISO 4762, 8.8", Ausfuehrung = "verzinkt" }, Stk(2000m)),
        "betriebsstoff" => ("Kühlschmierstoff, wassermischbar", new Belegartikel("80000001", vorlage)
        {
            HerstellerTeilenummer = "KSS-40",
            Umrechnung = new("L", [new("FASS", 1m, 200m)]),
            Gebinde = new("Fass", 200m, "L"),
        }, Mit(400m, "L")),
        "verpackung" => ("Faltkarton 600 × 400 × 300, zweiwellig", new Belegartikel("80000002", vorlage), Stk(500m)),
        "fremdleistung" => ("Feuerverzinken", new Belegartikel("90000001", vorlage), Mit(120m, "STK") with
        {
            Bezugsteil = "Teil 60000004 Konsole geschweißt, Zeichnung S-2290, Index A",
            Umfang = "Verfahren nach EN ISO 1461",
        }),
        "nebenleistung" => ("Werkzeugkostenanteil", new Belegartikel(null, vorlage), Stk(1m) with { Bezugsteil = "Position 20, Schutzkappe Ø 32", Umfang = "Spritzgießwerkzeug, 2 Kavitäten" }),
        _ => (vorlage, new Belegartikel(null, vorlage), Stk(1m)),
    };
}
