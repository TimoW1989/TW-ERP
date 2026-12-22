using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>Welche Änderung braucht das Recht „Zuschläge und Gewinn ändern“?</summary>
public class ZuschlagsrechtTests
{
    private static Kalkulationsauftrag Mit(params (string Zeile, decimal Wert)[] saetze) =>
        Beispielkalkulation.Konsole() with { Saetze = [.. saetze.Select(s => new Satzwert(s.Zeile, s.Wert))], Schema = new Schemabezug("STANDARD", 1) };

    [Fact]
    public void Gleiche_Saetze_brauchen_kein_Recht()
    {
        Assert.Null(Zuschlagsrecht.Aenderung(Mit(), null));
        Assert.Null(Zuschlagsrecht.Aenderung(Mit(("120", 9m), ("20", 5m)), Mit(("20", 5.0m), ("120", 9.00m))));
        Assert.Null(Zuschlagsrecht.Aenderung(Mit(("120", 7m), ("120", 9m)), Mit(("120", 9m)))); // letzter gilt
        Assert.Null(Zuschlagsrecht.Aenderung(Mit(("120", 9m)) with { Losgroesse = 7, Schema = null }, Mit(("120", 9m))));
        Assert.Null(Zuschlagsrecht.Aenderung(Mit() with { Schema = new Schemabezug("ANDERES", 3) }, null)); // neue Kalkulation wählt frei
    }

    [Fact]
    public void Abweichende_neue_und_entfernte_Saetze_und_Schemawechsel_nennt_der_Text()
    {
        Assert.Equal("Satz in Zeile 120 geändert", Zuschlagsrecht.Aenderung(Mit(("120", 9m)), null));
        Assert.Equal("Satz in Zeile 120 geändert", Zuschlagsrecht.Aenderung(Mit(), Mit(("120", 0m))));
        Assert.Equal("Sätze in den Zeilen 120, 20 geändert", Zuschlagsrecht.Aenderung(Mit(("120", 9.5m)), Mit(("120", 9m), ("20", 5m))));
        Assert.Equal("Kalkulationsschema STANDARD 1 durch STANDARD 2 ersetzt", Zuschlagsrecht.Aenderung(Mit() with { Schema = new Schemabezug("STANDARD", 2) }, Mit()));
    }
}
