using System.Text.Json;
using TwErp.Kalkulation.Contracts;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Persistenz;

namespace TwErp.Kalkulation.Tests;

/// <summary>Arbeitsplan für die Fertigung: Mengen und Zeiten mit ihrem Bezug, nie ein Satz oder Preis.</summary>
public class ArbeitsplanAuskunftTests
{
    private static readonly Kalkulationsauftrag Auftrag = new("Halteplatte", 100, 12.34m, null,
        [
            new("0010", "Sägen", 5m, 2m, 77.77m, Arbeitsplatz: "1101", Zeitbezug: Zeitbezug.JeZuschnitt),
            new("0020", "Fräsen", 30m, 8m, 77.77m, 55.55m, Bedienanteil: 0.5m, Arbeitsplatz: "2201", Zeitbezug: Zeitbezug.JeAufspannung, TeileJeAufspannung: 6),
            new("0030", "Eloxieren", 9m, 9m, 77.77m, Arbeitsplatz: "9999", Fremd: new Fremdbezug(Abrechnungsbasis.JeStueck, 33.33m, 0m, 0m, LieferzeitAt: 7)),
        ],
        [], [], Einstellteile: 2, AusschussProzent: 3m,
        Materialpositionen: [new("Platte", Materialart.Zuschnitt, Werkstoff: "PE1000", Form: "FLACH", Mass1: 20m, Laenge: 500m, Breite: 300m, TeileJeZuschnitt: 4, KgJeZuschnitt: 2.9m, VerschnittProzent: 8m, PreisEuro: 66.66m)]);

    [Fact]
    public void Zeiten_behalten_ihren_Bezug_und_Fremdarbeit_ihre_Lieferzeit()
    {
        var plan = ArbeitsplanAuskunft.Plan(4711, 2, Auftrag);
        Assert.Equal((2, 3m), (plan.Einstellteile, plan.AusschussProzent));
        Assert.Equal([(Planzeitbezug.JeZuschnitt, 4, 1m, "1101"), (Planzeitbezug.JeAufspannung, 6, 0.5m, "2201"), (Planzeitbezug.JeTeil, 1, 0m, null)],
            plan.Arbeitsgaenge.Select(g => (g.Zeitbezug, g.TeileJeEinheit, g.Bedienanteil, g.Arbeitsplatz)));
        Assert.Equal((true, 7, 0m, 0m), (plan.Arbeitsgaenge[2].Fremd, plan.Arbeitsgaenge[2].LieferzeitAt, plan.Arbeitsgaenge[2].RuestzeitMin, plan.Arbeitsgaenge[2].StueckzeitMin));
        Assert.Equal((4, 2.9m, 8m), (plan.Material[0].TeileJeZuschnitt, plan.Material[0].KgJeZuschnitt, plan.Material[0].VerschnittProzent));
    }

    [Fact]
    public void Kein_Satz_und_kein_Preis_kommt_mit()
    {
        var json = JsonSerializer.Serialize(ArbeitsplanAuskunft.Plan(4711, 2, Auftrag));
        foreach (var betrag in new[] { "77.77", "55.55", "33.33", "66.66", "12.34" })
        {
            Assert.DoesNotContain(betrag, json, StringComparison.Ordinal);
        }
    }
}
