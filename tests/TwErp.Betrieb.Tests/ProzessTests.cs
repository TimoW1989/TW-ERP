using TwErp.Betrieb.Plattform;

namespace TwErp.Betrieb.Tests;

/// <summary>Programme, die enden, bevor sie ihre Eingabe gelesen haben, etwa psql ohne erreichbaren Server.</summary>
public class ProzessTests
{
    // Größer als jeder Puffer zwischen den Programmen, damit das Schreiben sicher ins Leere geht.
    private static readonly string Eingabe = new('x', 5_000_000);

    [Fact]
    public async Task Endet_das_Programm_vor_der_Eingabe_mit_Fehler_gilt_sein_Ergebnis()
    {
        var ergebnis = await new Prozess().AusfuehrenAsync("dotnet", ["gibt-es-nicht-4711.dll"], eingabe: Eingabe);
        Assert.NotEqual(0, ergebnis.ExitCode);
        Assert.Contains("gibt-es-nicht-4711.dll", ergebnis.Fehler + ergebnis.Ausgabe, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Meldet_es_Erfolg_ohne_die_Eingabe_gelesen_zu_haben_ist_das_ein_Fehler()
    {
        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => new Prozess().AusfuehrenAsync("dotnet", ["--version"], eingabe: Eingabe));
        Assert.Equal("dotnet hat seine Eingabe nicht vollständig gelesen.", fehler.Message);
    }
}
