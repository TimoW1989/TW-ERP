using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Material.Domain;
using Xunit.Abstractions;
using static TwErp.Material.Domain.Artikelart;
using static TwErp.Material.Domain.Dublettenstufe;

namespace TwErp.Material.Tests;

/// <summary>
/// Dublettenregel: eine Liste erfundener Paare, wie sie im Stamm eines Lohnfertigers vorkommen, und Eigenschaften (symmetrisch,
/// unabhängig von der Schreibweise, jeder Treffer über die Schlüssel auffindbar).
/// </summary>
public class ArtikeldublettenTests(ITestOutputHelper ausgabe)
{
    private const string Pe = "w-pe", C45 = "w-c45", Va = "w-1.4301", S235 = "w-s235";

    private static readonly Dictionary<string, string[]> Namen = new()
    {
        [Pe] = ["PE1000", "PE 1000", "Polyethylen PE-UHMW"],
        [C45] = ["C45", "1.0503"],
        [Va] = ["1.4301", "X5CrNi18-10"],
        [S235] = ["S235JR", "1.0038"],
    };

    private static Artikelmerkmale M(Artikelart art, string name, Halbzeugform form, string? werkstoff = null, decimal? a = null, decimal? b = null, decimal? c = null, decimal? l = null, decimal? br = null) =>
        new(art, null, name, form, new Masse(a, b, c, l, br), werkstoff, werkstoff is null ? null : Namen[werkstoff]);

    private static Artikelmerkmale Platte(decimal dicke, decimal l, decimal b, string sorte = "REIN", string farbe = "natur", Oberflaeche o = Oberflaeche.Gehobelt, string name = "") =>
        M(Eigenhalbzeug, name.Length > 0 ? name : FormattableString.Invariant($"Platte PE 1000 {farbe} {sorte} {dicke} mm, {l} × {b}"), Halbzeugform.Platte, Pe, dicke, l: l, br: b) with { Sorte = sorte, Farbe = farbe, Oberflaeche = o };

    private static Artikelmerkmale Zuschnitt(decimal dicke, decimal l, decimal b, Kantenausfuehrung? kante = null, string? kunde = null) =>
        Platte(dicke, l, b, name: FormattableString.Invariant($"Zuschnitt PE 1000 natur REIN {dicke} × {l} × {b}")) with { Art = Standardzuschnitt, Kante = kante, Kunde = kunde };

    private static Artikelmerkmale Rund(decimal d, string werkstoff = C45, decimal? l = null, string name = "") =>
        M(Halbzeug, name.Length > 0 ? name : FormattableString.Invariant($"Rundstahl Ø {d} {Namen[werkstoff][0]}"), Halbzeugform.StangeRund, werkstoff, d, l: l);

    private static Artikelmerkmale Granulat(string sorte, string farbe, string name = "Granulat PE") => M(Rohstoff, name, Halbzeugform.Granulat, Pe) with { Sorte = sorte, Farbe = farbe };

    private static Artikelmerkmale Teil(string? zeichnung, string? kunde, string name, params string[] indizes) =>
        M(Fertigteil, name, Halbzeugform.Teil) with { Zeichnungsnummer = zeichnung, Kunde = Vorartikelregeln.Kundenschluessel(kunde), Indizes = indizes };

    private static Artikelmerkmale Ware(string name, string? nummer = null, string? hersteller = null, Artikelart art = Handelsware) =>
        M(art, name, Halbzeugform.Teil) with { HerstellerTeilenummer = nummer, Hersteller = hersteller };

    /// <summary>Was ein Mensch sagt: Sicher, Wahrscheinlich oder null = zwei Artikel. <c>Bekannt</c>: die Regel irrt hier, mit Absicht.</summary>
    private sealed record Paar(string Was, Artikelmerkmale A, Artikelmerkmale B, Dublettenstufe? Erwartet, bool Bekannt = false);

    private static IReadOnlyList<Paar> Beispiele { get; } =
    [
        // Halbzeug, Platten, Rohstoffe: dasselbe
        new("Platte noch einmal", Platte(20, 3050, 1250), Platte(20, 3050, 1250), Sicher),
        new("Platte, Farbe anders geschrieben", Platte(20, 3050, 1250), Platte(20, 3050, 1250, "Rein", "Natur"), Sicher),
        new("Platte mit eigenem Namen", Platte(20, 3050, 1250), Platte(20, 3050, 1250, name: "Pressplatte für Muldenkipper"), Sicher),
        new("Sorte mit Bindestrich", Platte(20, 3050, 1250, "Schwarz-Bunt", "schwarz"), Platte(20, 3050, 1250, "schwarz bunt", "Schwarz"), Sicher),
        new("Rundstange noch einmal", Rund(40), Rund(40, name: "Welle roh 40"), Sicher),
        new("Rundstange mit Länge", Rund(40, l: 3000), Rund(40, l: 3000), Sicher),
        new("Vierkant mit und ohne Höhe", M(Halbzeug, "Vierkant 30", Halbzeugform.StangeVierkant, S235, 30), M(Halbzeug, "Vierkant 30x30", Halbzeugform.StangeVierkant, S235, 30, 30), Sicher),
        new("Granulat gleiche Sorte", Granulat("Typ A", "natur"), Granulat("typ a", "Natur", "PE-Granulat naturfarben"), Sicher),
        new("Zuschnitt noch einmal", Zuschnitt(20, 400, 300), Zuschnitt(20, 400, 300), Sicher),
        new("Profil, gleiches Metergewicht", M(Halbzeug, "Winkel 50", Halbzeugform.Profil, S235) with { KgJeMeter = 3.77m }, M(Halbzeug, "L-Profil 50x50x5", Halbzeugform.Profil, S235) with { KgJeMeter = 3.77m }, Sicher),
        // Hersteller-Teilenummer
        new("Kugellager, gleiche Nummer", Ware("Kugellager", "6204-2RS", "Muster Lager"), Ware("Rillenkugellager 20x47x14", "6204-2rs", "Muster Lager GmbH"), Sicher),
        new("Nummer mit Leerzeichen, Hersteller fehlt", Ware("Dichtring", "HX 100 200"), Ware("O-Ring", "hx100200", "Beispiel Dichtungen"), Sicher),
        new("Hilfsstoff gleiche Nummer", Ware("Kühlschmierstoff", "KS-40", art: Hilfsstoff), Ware("Emulsion Fräsen", "KS-40", art: Hilfsstoff), Sicher),
        new("Nummer ohne Bindestrich", Ware("Griff", "GN-105"), Ware("Bügelgriff", "GN105"), Wahrscheinlich),
        new("Handelsware und Hilfsstoff", Ware("Schmierfett", "SF-2"), Ware("Fett Kartusche", "SF-2", art: Hilfsstoff), Wahrscheinlich),
        new("Granulat, andere Lieferantennummer", Granulat("Typ A", "natur") with { HerstellerTeilenummer = "G1" }, Granulat("Typ A", "natur") with { HerstellerTeilenummer = "G2" }, Wahrscheinlich),
        // Zeichnungen
        new("Zeichnung ohne Kunde", Teil("Z-2041-07", null, "Welle"), Teil("z 2041.07", null, "Antriebswelle"), Sicher),
        new("Zeichnung beim selben Kunden", Teil("Z-2041-07", "Muster Anlagenbau", "Welle"), Teil("Z204107", "MUSTER  Anlagenbau", "Welle kurz"), Sicher),
        new("Fertigteil und Baugruppe, eine Zeichnung", Teil("Z-900", null, "Rahmen"), Teil("Z-900", null, "Rahmen geschweißt") with { Art = Baugruppe }, Sicher),
        new("Zeichnung bei anderem Kunden", Teil("Z-2041-07", "Muster Anlagenbau", "Welle"), Teil("Z-2041-07", "Beispiel Fördertechnik", "Bolzen"), Wahrscheinlich),
        new("Kunde fehlt bei einem", Teil("Z-2041-07", "Muster Anlagenbau", "Welle"), Teil("Z-2041-07", null, "Welle"), Wahrscheinlich),
        new("Schrägstrich statt Bindestrich", Teil("4711/12", "K", "Halter"), Teil("4711-12", "K", "Halter"), Wahrscheinlich),
        new("Index angehängt", Teil("Z-2041-07 B", "K", "Welle"), Teil("Z-2041-07", "K", "Welle", "A"), Wahrscheinlich),
        new("Index mit Rev.", Teil("Z-2041-07 Rev. 2", "K", "Welle"), Teil("Z-2041-07", "K", "Welle", "1"), Wahrscheinlich),
        new("Index direkt angehängt", Teil("4711C", null, "Flansch"), Teil("4711", null, "Flansch", "B"), Wahrscheinlich),
        new("Beide mit Index in der Nummer", Teil("4711-A", "K", "Flansch"), Teil("4711-B", "K", "Flansch"), Wahrscheinlich),
        new("Zahl, die der Index ist", Teil("4711-02", "K", "Flansch"), Teil("4711", "K", "Flansch", "01", "02"), Wahrscheinlich),
        // Bezeichnung in anderer Schreibweise
        new("Leerzeichen und Malzeichen", Ware("Zylinderschraube M6x20 DIN 912"), Ware("Zylinderschraube M 6 × 20 DIN912"), Wahrscheinlich),
        new("Wortfolge", Ware("Sechskantschraube M8x30 verzinkt"), Ware("M8 x 30 Sechskantschraube, verzinkt"), Wahrscheinlich),
        new("Groß geschrieben", Ware("Sechskantmutter M8"), Ware("SECHSKANTMUTTER M8"), Wahrscheinlich),
        new("Umlaut", Ware("Gummipuffer Größe 3"), Ware("Gummipuffer Groesse 3"), Wahrscheinlich),
        new("Eszett", Ware("Verschlußstopfen 20 mm"), Ware("Verschlussstopfen 20"), Wahrscheinlich),
        new("Bindestrich im Wort", Ware("Zylinder-Schraube M6x20"), Ware("Zylinderschraube M6x20"), Wahrscheinlich),
        new("Bindestrich und Wortfolge", Ware("Spann-Ring 40 schwarz"), Ware("schwarz Spannring 40"), Wahrscheinlich),
        new("Dezimalnull", Ware("Passscheibe 20,0 x 28 x 0,50"), Ware("Passscheibe 20x28x0,5"), Wahrscheinlich),
        new("Verpackung", Ware("Faltkarton 600 × 400", art: Hilfsstoff), Ware("Faltkarton 600x400 mm", art: Hilfsstoff), Wahrscheinlich),
        new("Dienstleistung", Ware("Verzinken bis 50 kg", art: Dienstleistung), Ware("verzinken bis 50kg", art: Dienstleistung), Wahrscheinlich),
        new("Teil ohne Zeichnung", Teil(null, "K", "Lagerdeckel links"), Teil(null, "K", "Deckel links Lager"), null),
        new("Teil, eine Zeichnung fehlt", Teil(null, "K", "Lagerdeckel links"), Teil("L-100", "K", "Lagerdeckel, links"), Wahrscheinlich),
        new("Platte ohne Sorte, gleicher Name", Platte(20, 3050, 1250) with { Sorte = null, Art = Halbzeug }, Platte(20, 3050, 1250) with { Art = Halbzeug }, Wahrscheinlich),
        // Vertauschte Maße
        new("Platte Länge und Breite", Platte(20, 3050, 1250), Platte(20, 1250, 3050), Wahrscheinlich),
        new("Zuschnitt Länge und Breite", Zuschnitt(20, 400, 300), Zuschnitt(20, 300, 400), Wahrscheinlich),
        new("Flachstange Breite und Dicke", M(Halbzeug, "Flach 40x10", Halbzeugform.Flach, S235, 40, 10), M(Halbzeug, "Flach 10x40", Halbzeugform.Flach, S235, 10, 40), Wahrscheinlich),
        new("Rechteckrohr", M(Halbzeug, "Rohr 60x40x3", Halbzeugform.RohrRechteck, S235, 60, 40, 3), M(Halbzeug, "Rohr 40x60x3", Halbzeugform.RohrRechteck, S235, 40, 60, 3), Wahrscheinlich),
        // Maße nur in der Bezeichnung
        new("Rundstahl als Handelsware", Rund(40), Ware("Rundstahl Ø 40 mm C45"), Wahrscheinlich),
        new("Flach als Profil erfasst", M(Halbzeug, "Flachstahl 40 × 10 S235JR", Halbzeugform.Flach, S235, 40, 10), M(Halbzeug, "Flach 40x10", Halbzeugform.Profil, S235), Wahrscheinlich),
        new("Blech als Handelsware", M(Halbzeug, "Blech 3 mm", Halbzeugform.Blech, Va, 3, l: 2000, br: 1000), Ware("Blech 1.4301 3x1000x2000"), Wahrscheinlich),
        // Zwei Artikel: Größen einer Reihe und echte Unterschiede
        new("Schraubenlänge", Ware("Zylinderschraube M6x20 DIN 912"), Ware("Zylinderschraube M6x25 DIN 912"), null),
        new("Gewinde und Norm überkreuz", Ware("Schraube M6 DIN 8"), Ware("Schraube M8 DIN 6"), null),
        new("Festigkeit", Ware("Sechskantschraube M8x30 8.8"), Ware("Sechskantschraube M8x30 10.9"), null),
        new("Mutter M8 und M10", Ware("Sechskantmutter M8"), Ware("Sechskantmutter M10"), null),
        new("Plattendicke 10 und 12", Platte(10, 3050, 1250), Platte(12, 3050, 1250), null),
        new("Plattenformat", Platte(20, 3050, 1250), Platte(20, 2000, 1000), null),
        new("Plattenfarbe", Platte(20, 3050, 1250), Platte(20, 3050, 1250, farbe: "schwarz"), null),
        new("Plattensorte", Platte(20, 3050, 1250), Platte(20, 3050, 1250, "Schwarz-Bunt"), null),
        new("Gehobelt und pressblank", Platte(20, 3050, 1250), Platte(20, 3050, 1250, o: Oberflaeche.Pressblank), null),
        new("Dicke ist nicht Breite", M(Halbzeug, "Blech", Halbzeugform.Blech, Va, 20, l: 1000, br: 30), M(Halbzeug, "Blech", Halbzeugform.Blech, Va, 30, l: 1000, br: 20), null),
        new("Rundstange 40 und 42", Rund(40), Rund(42), null),
        new("Anderer Werkstoff", Rund(40), Rund(40, Va), null),
        new("Stangenlänge", Rund(40, l: 3000), Rund(40, l: 6000), null),
        new("Rund und Sechskant", Rund(40), M(Halbzeug, "Sechskant 40 C45", Halbzeugform.StangeSechskant, C45, 40), null),
        new("Wanddicke", M(Halbzeug, "Rohr 60x3", Halbzeugform.Rohr, S235, 60, 3), M(Halbzeug, "Rohr 60x4", Halbzeugform.Rohr, S235, 60, 4), null),
        new("Profile, anderes Gewicht", M(Halbzeug, "Winkel 50x5", Halbzeugform.Profil, S235) with { KgJeMeter = 3.77m }, M(Halbzeug, "Winkel 50x6", Halbzeugform.Profil, S235) with { KgJeMeter = 4.47m }, null),
        new("Zuschnitt, andere Kante", Zuschnitt(20, 400, 300), Zuschnitt(20, 400, 300, Kantenausfuehrung.Gefast), null),
        new("Neuware und Regenerat", Granulat("Typ A", "natur"), Granulat("Typ A", "natur") with { Rezyklat = Rezyklatart.Mahlgut }, null),
        new("Blattnummern", Teil("4711-01", "K", "Halter"), Teil("4711-02", "K", "Halter"), null),
        new("Blatt und Hauptzeichnung", Teil("4711-07", "K", "Halter"), Teil("4711", "K", "Gestell", "A"), null),
        new("Links und rechts", Teil("4711L", "K", "Halter links"), Teil("4711R", "K", "Halter rechts"), null),
        new("Ähnliche Nummer, anderer Kunde", Teil("4711/1", "K1", "Halter"), Teil("4711-1", "K2", "Bolzen"), null),
        new("Zwei Wellen", Teil("Z-1", "K", "Welle"), Teil("Z-2", "K", "Welle"), null),
        new("Allerweltsname ohne Zeichnung", Teil(null, "K", "Deckel"), Teil(null, "K", "Deckel"), null),
        new("Gleiche Nummer, anderer Hersteller", Ware("Kugellager A", "6204", "Muster Lager"), Ware("Motor B", "6204", "Beispiel Antriebe"), null),
        new("Ein Hersteller, zwei Nummern", Ware("Sensor", "S-1", "Muster Sensorik"), Ware("Sensor", "S-2", "Muster Sensorik"), null),
        new("Kunststoffstab und Schraube", M(Halbzeug, "Sechskant 8", Halbzeugform.StangeSechskant, S235, 8), Ware("Sechskantschraube 8 S235JR"), null),
        new("Reihenfolge mit Kürzel", Ware("O-Ring 20x2 rot"), Ware("O-Ring rot 20x2"), Wahrscheinlich),
        // Grenzen der Regel, bewusst in Kauf genommen
        new("Tippfehler", Ware("Sechskantmutter M8"), Ware("Sechskantmuter M8"), Wahrscheinlich, Bekannt: true),
        new("Abkürzung", Ware("Zylinderschraube M6x20"), Ware("Zyl.-Schr. M6x20"), Wahrscheinlich, Bekannt: true),
        new("Umgekehrt benannter Hinweis", Ware("Scheibe 8 für M10"), Ware("Scheibe für M10 8"), Wahrscheinlich),
        new("Gleiche Nummer, zwei Kunden, zwei Teile", Teil("100", "K1", "Deckel"), Teil("100", "K2", "Welle"), null, Bekannt: true),
    ];

    /// <summary>Misst Treffer und Fehlalarme; die Zahlen stehen im Backlog.</summary>
    /// <summary>Gleiches Maß, andere Ausführung oder anderer Zustand sind zwei Artikel; ein leeres Feld widerspricht nicht.</summary>
    /// <summary>Schlüssel und Abdruck aus der Zeit vor der Umbenennung gelten weiter, auch „Kein Duplikat“.</summary>
    [Fact]
    public void Regenerat_und_Rezyklat_sind_im_Namen_dasselbe_Wort() =>
        Assert.Equal(Namensvergleich.Schluessel("Platte PE 1000 (rezyklat) 20 mm"), Namensvergleich.Schluessel("Platte PE 1000 (Regenerat) 20 mm"));

    [Fact]
    public void Ausfuehrung_und_Zustand_unterscheiden_Halbzeuge()
    {
        var gezogen = Rund(40) with { Ausfuehrung = "gezogen h9", Zustand = "+C" };
        Assert.Null(Artikeldubletten.Vergleiche(gezogen, Rund(40) with { Ausfuehrung = "geschält h9" }));
        Assert.Null(Artikeldubletten.Vergleiche(gezogen, Rund(40) with { Zustand = "+N" }));
        Assert.Equal(Sicher, Artikeldubletten.Vergleiche(gezogen, Rund(40))?.Stufe);
        Assert.NotEqual(Artikeldubletten.Abdruck(gezogen), Artikeldubletten.Abdruck(Rund(40)));
    }

    [Fact]
    public void Beispielliste_Treffer_und_Fehlalarme()
    {
        var ergebnis = Beispiele.Select(p => (Paar: p, Ist: Artikeldubletten.Vergleiche(p.A, p.B)?.Stufe)).ToList();
        foreach (var (p, ist) in ergebnis.Where(x => x.Ist != x.Paar.Erwartet))
        {
            ausgabe.WriteLine($"{p.Was}: erwartet {p.Erwartet?.ToString() ?? "–"}, Regel {ist?.ToString() ?? "–"}{(p.Bekannt ? " (bekannt)" : "")}");
        }
        int Zahl(Func<(Paar Paar, Dublettenstufe? Ist), bool> wann) => ergebnis.Count(wann);
        ausgabe.WriteLine($"Paare {ergebnis.Count}; Dubletten {Zahl(x => x.Paar.Erwartet is not null)}, gefunden {Zahl(x => x.Paar.Erwartet is not null && x.Ist is not null)}, "
            + $"richtige Stufe {Zahl(x => x.Paar.Erwartet is not null && x.Ist == x.Paar.Erwartet)}; verschiedene {Zahl(x => x.Paar.Erwartet is null)}, Fehlalarme {Zahl(x => x.Paar.Erwartet is null && x.Ist is not null)}, "
            + $"davon sicher {Zahl(x => x.Paar.Erwartet is null && x.Ist == Sicher)}");

        Assert.True(Beispiele.Count >= 60);
        Assert.Empty(ergebnis.Where(x => x.Ist != x.Paar.Erwartet && !x.Paar.Bekannt).Select(x => $"{x.Paar.Was}: {x.Ist}"));
        Assert.All(ergebnis.Where(x => x.Paar.Bekannt), x => Assert.NotEqual(x.Paar.Erwartet, x.Ist));
        Assert.DoesNotContain(ergebnis, x => x.Paar.Erwartet != Sicher && x.Ist == Sicher);
    }

    public static TheoryData<int> Alle => [.. Enumerable.Range(0, Beispiele.Count)];

    [Theory]
    [MemberData(nameof(Alle))]
    public void Jedes_Paar_ist_symmetrisch_und_ueber_die_Schluessel_auffindbar(int i)
    {
        var (a, b) = (Beispiele[i].A, Beispiele[i].B);
        var urteil = Artikeldubletten.Vergleiche(a, b);
        Assert.Equal(urteil, Artikeldubletten.Vergleiche(b, a));
        Auffindbar(a, b, urteil);
    }

    /// <summary>Artikel aus <c>tests/dublettenbeispiele.json</c>; Feldnamen wie in der Eingabe.</summary>
    private sealed record Beispielartikel(Artikelart Art, string Bezeichnung, Halbzeugform? Form, decimal? Mass1, decimal? Mass2, decimal? Mass3, decimal? Laenge, decimal? Breite, decimal? Endstaerke,
        string? Werkstoff, string? Sorte, string? Farbe, Oberflaeche? Oberflaeche, Rezyklatart? Rezyklat, decimal? KgJeMeter, Kantenausfuehrung? Kante, string? Hersteller, string? HerstellerTeilenummer,
        string? Zeichnungsnummer, string? Kunde, string[]? Indizes)
    {
        public Artikelmerkmale Merkmale() => new(Art, null, Bezeichnung, Form ?? Halbzeugform.Teil, new Masse(Mass1, Mass2, Mass3, Laenge, Breite), Werkstoff, Werkstoff is null ? null : [Werkstoff],
            Sorte, Farbe, Rezyklat ?? Rezyklatart.Neuware, Oberflaeche ?? (Form == Halbzeugform.Platte ? Domain.Oberflaeche.Gehobelt : null), Endstaerke, KgJeMeter, null, Kante, Hersteller, HerstellerTeilenummer,
            Zeichnungsnummer, null, Vorartikelregeln.Kundenschluessel(Kunde), Indizes);
    }

    private sealed record Beispielpaar(string Was, Dublettenstufe? Erwartet, Beispielartikel A, Beispielartikel B);

    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    /// <summary>
    /// Zweite Liste, ohne Kenntnis der Regel geschrieben: Sie misst, wie gut die Regel fremde Stammdaten trifft. Die Grenzen halten den
    /// erreichten Stand fest; ein sicherer Fehlalarm hielte eine berechtigte Anlage an und ist nie erlaubt.
    /// </summary>
    [Fact]
    public void Unabhaengige_Beispielliste_Treffer_und_Fehlalarme()
    {
        var paare = System.Text.Json.JsonSerializer.Deserialize<Beispielpaar[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "dublettenbeispiele.json")), Json)!;
        var ergebnis = paare.Select(p => (p.Was, p.Erwartet, A: p.A.Merkmale(), B: p.B.Merkmale())).Select(p => (p.Was, p.Erwartet, Ist: Artikeldubletten.Vergleiche(p.A, p.B), p.A, p.B)).ToList();
        foreach (var x in ergebnis.Where(x => x.Ist?.Stufe != x.Erwartet))
        {
            ausgabe.WriteLine($"{x.Was}: erwartet {x.Erwartet?.ToString() ?? "–"}, Regel {(x.Ist is { } u ? $"{u.Stufe} ({u.Grund})" : "–")} | {x.A.Bezeichnung} | {x.B.Bezeichnung}");
        }
        var (dubletten, verschiedene) = (ergebnis.Where(x => x.Erwartet is not null).ToList(), ergebnis.Where(x => x.Erwartet is null).ToList());
        var (gefunden, fehlalarme) = (dubletten.Count(x => x.Ist is not null), verschiedene.Count(x => x.Ist is not null));
        ausgabe.WriteLine($"Paare {ergebnis.Count}; Dubletten {dubletten.Count}, gefunden {gefunden}, richtige Stufe {dubletten.Count(x => x.Ist?.Stufe == x.Erwartet)}; verschiedene {verschiedene.Count}, Fehlalarme {fehlalarme}");
        Assert.All(ergebnis, x => Auffindbar(x.A, x.B, x.Ist));
        Assert.True(gefunden >= 40, $"nur {gefunden} gefunden");
        Assert.Equal(0, fehlalarme);
    }

    private static void Auffindbar(Artikelmerkmale a, Artikelmerkmale b, Dublettenurteil? urteil)
    {
        if (urteil is null)
        {
            return;
        }
        Assert.NotEmpty(Artikeldubletten.Suchschluessel(a).Intersect(Artikeldubletten.Speicherschluessel(b)));
        Assert.NotEmpty(Artikeldubletten.Suchschluessel(b).Intersect(Artikeldubletten.Speicherschluessel(a)));
        if (urteil.Stufe == Sicher)
        {
            Assert.NotEmpty(Artikeldubletten.Sperrschluessel(a).Intersect(Artikeldubletten.Sperrschluessel(b)));
        }
    }

    /// <summary>Artikel aus kleinen Wertebereichen, damit Treffer häufig sind.</summary>
    private static Gen<Artikelmerkmale> Artikel()
    {
        Gen<T> E<T>(params T[] werte) => Gen.Elements(werte);
        var mass = E<decimal?>(null, 10m, 12m, 20m, 40m);
        return
            from art in E(Enum.GetValues<Artikelart>())
            from form in E(Enum.GetValues<Halbzeugform>())
            from name in E("Rundstahl Ø 40 C45", "Rund 40 C 45", "Flach 40x10 S235JR", "Zylinder-Schraube M6x20", "M6x20 Zylinderschraube", "Deckel", "Deckel links", "Platte PE1000 20x40x40", "", "20")
            from werkstoff in E(null, C45, Pe, S235)
            from sorte in E(null, "REIN", "rein", "Bunt")
            from m1 in mass
            from m2 in mass
            from m3 in mass
            from l in mass
            from b in mass
            from nummer in E(null, "A-1", "a1", "B2")
            from hersteller in E(null, "Muster GmbH", "Muster", "Beispiel")
            from zeichnung in E(null, "Z-1", "z1", "Z/1", "Z-1 A", "Z-1-02", "Z-1-03", "Z1 Rev B", "/")
            from kunde in E(null, "K1", "K2")
            from partner in E(null, "10001", "10002")
            from index in E<string[]>([], ["2"], ["02", "A"])
            from kante in E<Kantenausfuehrung?>(null, Kantenausfuehrung.Gefast)
            from meter in E<decimal?>(null, 1.5m)
            select new Artikelmerkmale(art, null, name, form, new Masse(m1, m2, m3, l, b), werkstoff, werkstoff is null ? null : Namen[werkstoff], sorte, KgJeMeter: meter, Kante: kante,
                Hersteller: hersteller, HerstellerTeilenummer: nummer, Zeichnungsnummer: zeichnung, Partner: partner, Kunde: kunde, Indizes: index);
    }

    [Property(MaxTest = 5000)]
    public Property Symmetrisch_und_jeder_Treffer_teilt_einen_Schluessel() => Prop.ForAll(Artikel().Two().ToArbitrary(), p =>
    {
        // Zwei zufällige Artikel sind selten verwandt: der zweite übernimmt Art und Form des ersten.
        foreach (var b in new[] { p.Item2, p.Item2 with { Art = p.Item1.Art, Form = p.Item1.Form, Masse = p.Item1.Masse }, p.Item2 with { Art = p.Item1.Art, Bezeichnung = p.Item1.Bezeichnung, Zeichnungsnummer = null } })
        {
            var urteil = Artikeldubletten.Vergleiche(p.Item1, b);
            Assert.Equal(urteil, Artikeldubletten.Vergleiche(b, p.Item1));
            Auffindbar(p.Item1, b, urteil);
        }
    });

    [Property(MaxTest = 1000)]
    public Property Gleiche_Merkmale_haben_denselben_Abdruck_und_dasselbe_Urteil_in_jeder_Schreibweise()
    {
        var gen = from a in Artikel() from b in Artikel() from s in Gen.Choose(0, 3) select (a, b: b with { Art = a.Art }, s);
        return Prop.ForAll(gen.ToArbitrary(), t =>
        {
            var anders = t.a with
            {
                Bezeichnung = Schreibweise(t.a.Bezeichnung, t.s),
                Sorte = t.a.Sorte?.ToUpperInvariant(),
                Hersteller = t.a.Hersteller?.ToUpperInvariant(),
                HerstellerTeilenummer = t.a.HerstellerTeilenummer is { } n ? " " + n.ToLowerInvariant() + " " : null,
                Zeichnungsnummer = t.a.Zeichnungsnummer?.ToLowerInvariant(),
            };
            var (x, y) = (Artikeldubletten.Vergleiche(t.a, t.b), Artikeldubletten.Vergleiche(anders, t.b));
            // „gleiche Bezeichnung“ gegen „in anderer Schreibweise“ ist nur der Text.
            return Artikeldubletten.Abdruck(t.a) == Artikeldubletten.Abdruck(anders) && x?.Stufe == y?.Stufe && x?.NeuerIndex == y?.NeuerIndex;
        });
    }

    private static string Schreibweise(string name, int art) => art switch
    {
        0 => name.ToUpperInvariant(),
        1 => name.Replace(" ", "  ", StringComparison.Ordinal),
        2 => name.Replace("x", " × ", StringComparison.Ordinal),
        _ => name.ToLowerInvariant() + " mm",
    };

    [Theory]
    [InlineData("Größe", "groesse")]
    [InlineData("GROẞ", "gross")]
    [InlineData("Café", "cafe")]
    [InlineData(null, "")]
    public void Falten_schreibt_Umlaute_aus(string? text, string erwartet) => Assert.Equal(erwartet, Namensvergleich.Falten(text));

    [Theory]
    [InlineData("Rundstahl Ø 40,0 × 3000 C45", "40 3000")]
    [InlineData("Blech 1.4301 3x1000x2000 mm", "3 1000 2000")]
    [InlineData("Schraube M6x20", "")]
    public void Masse_im_Namen(string name, string erwartet) =>
        Assert.Equal(erwartet, string.Join(' ', Namensvergleich.Masse(name).Select(d => d.ToString(System.Globalization.CultureInfo.InvariantCulture))));

    [Fact]
    public void Neuer_Index_fuehrt_zum_vorhandenen_Artikel()
    {
        var urteil = Artikeldubletten.Vergleiche(Teil("Z-2041-07 B", "K", "Welle"), Teil("Z-2041-07", "K", "Welle", "A"));
        Assert.Equal(new Dublettenurteil(Wahrscheinlich, "gleiche Zeichnung mit anderem Index", NeuerIndex: true), urteil);
        var teile = Zeichnungsteile.Aus("Z-2041-07 B")!;
        Assert.Equal(("Z204107", "B"), (teile.Stamm, teile.Index));
    }
}
