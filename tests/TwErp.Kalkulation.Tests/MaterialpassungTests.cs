using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Tests;

/// <summary>Material der Kalkulation gegen das Rohteil der Detailkalkulation: Warnung in Klartext, nie eine Sperre.</summary>
public class MaterialpassungTests
{
    private static Materialposition Rund(decimal d, decimal? laenge = null, int teile = 1) =>
        new($"Rund {d:0}", Form: "StangeRund", Mass1: d, Laenge: laenge, TeileJeZuschnitt: teile, Einheit: "STK", PreisEuro: 5m);

    private static Materialposition Platte(decimal dicke, decimal l, decimal b) => new("Platte", Form: "Platte", Mass1: dicke, Laenge: l, Breite: b, Einheit: "STK", PreisEuro: 5m);

    private static Detailauftrag Drehen(decimal roh, decimal laenge) => new(Zerspanungskopf.Neu("P2", "HM", roh),
        [new Aufspannung(null, 20m, 0m, [new Elementeingabe("laengsdrehen", null, null, new Dictionary<string, decimal?> { ["dBis"] = 20m, ["laenge"] = laenge })])]);

    private static Detailauftrag Fraesen(decimal l, decimal b, decimal h) => new(
        Zerspanungskopf.Neu("P2", "HM") with { Werte = new Dictionary<string, decimal?> { ["rohteilLMm"] = l, ["rohteilBMm"] = b, ["rohteilHMm"] = h } },
        [new Aufspannung(null, 20m, 0m, [])], Technologie: "fraesen", Regelwerk: 1);

    private static Kalkulationsauftrag Auftrag(Detailauftrag? detail, params Materialposition[] material) =>
        new("Teil", 10, 0m, null, [new Arbeitsgang("0010", "Zerspanen", 10m, 1m, 60m, Detail: detail)], [], [], Materialpositionen: material);

    [Fact]
    public void Material_duenner_als_der_Ausgangsdurchmesser()
    {
        var auftrag = Auftrag(Drehen(50m, 40m), Rund(30m, 60m));

        const string text = "Arbeitsgang 0010 Zerspanen: Der Ausgangs-Ø 50 mm ist größer als das Material „Rund 30“ (Ø 30 mm). Material oder Detailkalkulation prüfen.";
        Assert.Equal([text], Materialpassung.Warnungen(auftrag));
        // Der Rechenkern gibt sie mit aus; der Preis bleibt derselbe.
        var ergebnis = Rechenkern.Berechne(auftrag);
        Assert.Equal([text], ergebnis.Materialwarnungen!);
        Assert.Equal(Rechenkern.Berechne(Auftrag(null, Rund(30m, 60m))).VerkaufspreisExakt, ergebnis.VerkaufspreisExakt);
    }

    [Fact]
    public void Abschnitt_kuerzer_als_die_Drehlaenge()
    {
        Assert.Contains("Gebraucht werden 80 mm Länge, der Abschnitt „Rund 50“ hat 60 mm.", Assert.Single(Materialpassung.Warnungen(Auftrag(Drehen(50m, 80m), Rund(50m, 60m)))), StringComparison.Ordinal);
        // Eine Stange für zehn Teile muss zehnmal reichen.
        Assert.Contains("Gebraucht werden 10 × 80 mm", Assert.Single(Materialpassung.Warnungen(Auftrag(Drehen(50m, 80m), Rund(50m, 700m, 10)))), StringComparison.Ordinal);
        Assert.Empty(Materialpassung.Warnungen(Auftrag(Drehen(50m, 80m), Rund(50m, 900m, 10))));
    }

    [Fact]
    public void Rohteil_groesser_als_der_Zuschnitt()
    {
        Assert.Contains("Das Rohteil 120 × 80 × 20 mm passt nicht in das Material „Platte“ (100 × 80 × 20 mm).", Assert.Single(Materialpassung.Warnungen(Auftrag(Fraesen(120m, 80m, 20m), Platte(20m, 100m, 80m)))), StringComparison.Ordinal);
        // Gleiche Maße in anderer Lage und dickeres Material (Hobeln) passen.
        Assert.Empty(Materialpassung.Warnungen(Auftrag(Fraesen(80m, 120m, 20m), Platte(25m, 120m, 80m))));
    }

    [Fact]
    public void Ohne_vergleichbare_Angaben_keine_Warnung()
    {
        Assert.Empty(Materialpassung.Warnungen(Auftrag(Drehen(50m, 80m))));
        Assert.Empty(Materialpassung.Warnungen(Auftrag(null, Rund(30m))));
        Assert.Empty(Materialpassung.Warnungen(Auftrag(Drehen(50m, 80m), Rund(50m))));
        Assert.Empty(Materialpassung.Warnungen(Auftrag(Drehen(50m, 80m), new Materialposition("Guss", Form: "Teil", PreisEuro: 1m, Einheit: "STK"))));
        Assert.Empty(Materialpassung.Warnungen(Auftrag(Fraesen(120m, 80m, 20m), Rund(150m))));
        Assert.Null(Rechenkern.Berechne(Auftrag(Drehen(50m, 80m), Rund(50m, 90m))).Materialwarnungen);
        // Ein passender Zuschnitt genügt (Baugruppe aus mehreren).
        Assert.Empty(Materialpassung.Warnungen(Auftrag(Drehen(50m, 80m), Rund(30m, 90m), Rund(60m, 90m))));
        // Drehteil aus der Platte: Ronde.
        Assert.Empty(Materialpassung.Warnungen(Auftrag(Drehen(100m, 15m), Platte(20m, 100m, 100m))));
    }
}
