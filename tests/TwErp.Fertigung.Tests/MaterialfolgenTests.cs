using TwErp.Fertigung.Domain;

namespace TwErp.Fertigung.Tests;

/// <summary>Viele zufällige Folgen aus Scan, Rest und Zurücknehmen mit festen Startwerten, ohne Datenbank: Aus einer Charge kommt nie mehr heraus, als sie wog, und nichts verschwindet.</summary>
public sealed class MaterialfolgenTests
{
    private sealed record Buchung(int Auftrag, decimal Einsatz, decimal Rest, decimal Abzug);

    [Fact]
    public void Masse_geht_in_jeder_Folge_auf()
    {
#pragma warning disable CA5394 // Feste Folgen, kein Geheimnis.
        for (var startwert = 0; startwert < 2000; startwert++)
        {
            var zufall = new Random(startwert);
            var masse = 10m + (zufall.Next(9000) / 100m);
            var je = 0.35m + (zufall.Next(500) / 100m);
            List<Buchung> gebucht = [];
            for (var schritt = 0; schritt < 30; schritt++)
            {
                var auftrag = zufall.Next(3);
                // Waage: Was in Aufträgen steckt, liegt nicht mehr da; ein Rest liegt als eigene Charge da.
                decimal Steckt(int a) => gebucht.Where(b => b.Auftrag == a).Sum(b => b.Einsatz - b.Abzug);
                var frei = masse - Steckt(0) - Steckt(1) - Steckt(2) - gebucht.Sum(b => b.Rest);
                switch (zufall.Next(3))
                {
                    case 0:
                        var bedarf = 1 + zufall.Next(12);
                        var was = Materialregel.Vorschlag(new(bedarf, bedarf * je, "STK", true), 0m, Steckt(auftrag), new(masse, "KG", masse, frei));
                        // Von Hand: ganze Zuschnitte, so viele der offene Bedarf und das Freie hergeben.
                        var stueck = 0;
                        while (((stueck + 1) * je) + Steckt(auftrag) <= (bedarf * je) + 0.001m && (stueck + 1) * je <= frei + 0.001m && frei > 0.001m)
                        {
                            stueck++;
                        }
                        Assert.True((was?.Menge ?? 0m) == stueck, $"Start {startwert}, Schritt {schritt}: {was?.Menge} statt {stueck} Zuschnitte");
                        if (was is not null)
                        {
                            gebucht.Add(new(auftrag, was.MasseKg, 0m, 0m));
                        }
                        break;
                    case 1 when Steckt(auftrag) > 0.001m:
                        var rest = 0.5m + (zufall.Next(3000) / 100m);
                        var abzug = Materialregel.Restabzug(rest, frei, Steckt(auftrag));
                        // Mehr, als frei ist und im Auftrag steckt, kann nicht zurückkommen.
                        Assert.Equal(rest <= Math.Max(0m, frei) + Steckt(auftrag) + 0.001m, abzug is not null);
                        if (abzug is { } a)
                        {
                            gebucht.Add(new(auftrag, 0m, rest, a));
                        }
                        break;
                    case 2 when gebucht.Count > 0:
                        var weg = gebucht[zufall.Next(gebucht.Count)];
                        if (weg.Rest > 0m || !gebucht.Exists(b => b.Auftrag == weg.Auftrag && b.Rest > 0m))
                        {
                            gebucht.Remove(weg);
                        }
                        break;
                    default:
                        break;
                }
                var danach = gebucht.Sum(b => b.Einsatz - b.Abzug + b.Rest);
                Assert.True(danach <= masse + 0.05m, $"Start {startwert}, Schritt {schritt}: {danach} kg aus {masse} kg");
                Assert.All([0, 1, 2], a => Assert.True(Steckt(a) >= -0.01m, $"Start {startwert}, Schritt {schritt}: Auftrag {a} hat {Steckt(a)} kg"));
            }
        }
#pragma warning restore CA5394
    }
}
