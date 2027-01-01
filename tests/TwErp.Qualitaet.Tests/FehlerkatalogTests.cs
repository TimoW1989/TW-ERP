using TwErp.Fertigung.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Tests;

public sealed class FehlerkatalogTests
{
    private static readonly Grund[] Grundlage = [new("MASS", Grundart.Ausschuss, "Maß nicht eingehalten"), new("EINRICHTEN", Grundart.Ausschuss, "Einrichtteil"), new("K_PRUEFEN", Grundart.Klaerung, "Muss geprüft werden"), new("S_MASCHINE", Grundart.Stoerung, "Maschine steht")];

    [Fact]
    public void Ab_Werk_gibt_es_einen_Befund_fuer_Fehler_aber_nicht_fuer_Einrichtteile_und_stehende_Maschinen()
    {
        var katalog = Fehlerkatalog.Mit(Grundlage, []);
        Assert.Equal(["MASS", "EINRICHTEN", "K_PRUEFEN", "S_MASCHINE", "S_QUALITAET"], katalog.Select(g => g.Schluessel));
        Assert.Equal(["MASS", "K_PRUEFEN", "S_QUALITAET"], katalog.Where(g => g.MitBefund).Select(g => g.Schluessel));
    }

    [Fact]
    public void Gepflegtes_geht_vor_behaelt_seinen_Platz_und_Neues_steht_hinten()
    {
        var katalog = Fehlerkatalog.Mit(Grundlage, [new("VERZUG", Grundart.Ausschuss, "Verzogen", false, true), new("MASS", Grundart.Ausschuss, "Maß falsch", true, false), new("K_PRUEFEN", Grundart.Klaerung, "Noch zu prüfen", false, false)]);
        Assert.Equal(["MASS", "EINRICHTEN", "K_PRUEFEN", "S_MASCHINE", "S_QUALITAET", "VERZUG"], katalog.Select(g => g.Schluessel));
        Assert.Equal(new Fehlergrund("MASS", Grundart.Ausschuss, "Maß falsch", true, false), katalog[0]);
        // Auch ein nur umbenannter, nicht gesperrter Grund.
        Assert.Equal(new Fehlergrund("K_PRUEFEN", Grundart.Klaerung, "Noch zu prüfen", false, false), katalog[2]);
    }

    /// <summary>In der Fertigung schon gesperrt: bleibt gesperrt, auch ohne eigene Zeile.</summary>
    [Fact]
    public void Sperre_aus_der_Fertigung_gilt_weiter() => Assert.True(Fehlerkatalog.Mit([new("ALT", Grundart.Ausschuss, "Alt", true)], [])[0].Gesperrt);
}
