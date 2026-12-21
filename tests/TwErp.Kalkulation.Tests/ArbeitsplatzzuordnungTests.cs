using TwErp.Fertigungsplanung.Contracts;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>Satzübernahme aus dem Arbeitsplatzstamm, Übersteuern, Abweichung bei Stammänderung, gesperrte Plätze.</summary>
public class ArbeitsplatzzuordnungTests
{
    private static readonly Dictionary<string, ArbeitsplatzInfo> Stamm = new()
    {
        ["3101"] = new("3101", "Laser TruLaser 3030", "BLE", 145m, false),
        ["3201"] = new("3201", "Kantpresse TruBend 5130", "BLE", 95m, false),
        ["9001"] = new("9001", "Alte Stanze", "BLE", 60m, true),
    };

    private static Arbeitsgang Ag(string nr, string bez, decimal tr, decimal te, decimal satz, string? platz = null, bool SatzUebersteuert = false) =>
        new(nr, bez, tr, te, satz, platz, SatzUebersteuert);

    private static Kalkulationsauftrag Mit(params Arbeitsgang[] ags) => Beispielkalkulation.Konsole() with { Arbeitsgaenge = ags };

    [Fact]
    public void Neuer_Arbeitsgang_uebernimmt_den_Stammsatz()
    {
        var (auftrag, fehler) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Laser", 15m, 0.6m, 0m, " 3101 ")), null, Stamm);

        Assert.Null(fehler);
        Assert.Equal(145m, auftrag!.Arbeitsgaenge[0].StundensatzEuro);
        Assert.Equal("3101", auftrag.Arbeitsgaenge[0].Arbeitsplatz);
    }

    [Fact]
    public void Uebersteuerter_Satz_bleibt()
    {
        var (auftrag, _) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Laser", 15m, 0.6m, 130m, "3101", SatzUebersteuert: true)), null, Stamm);

        Assert.Equal(130m, auftrag!.Arbeitsgaenge[0].StundensatzEuro);
        Assert.True(auftrag.Arbeitsgaenge[0].SatzUebersteuert);
    }

    [Fact]
    public void Ohne_Arbeitsplatz_bleibt_der_freie_Satz_und_das_Kennzeichen_entfaellt()
    {
        var (auftrag, _) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Handarbeit", 0m, 1m, 50m, "  ", SatzUebersteuert: true)), null, Stamm);

        Assert.Equal(new Arbeitsgang("0010", "Handarbeit", 0m, 1m, 50m), auftrag!.Arbeitsgaenge[0]);
    }

    [Fact]
    public void Bestehender_Arbeitsgang_behaelt_seinen_Satz_auch_wenn_der_Stamm_sich_aendert()
    {
        var bisher = Mit(Ag("0010", "Laser", 15m, 0.6m, 140m, "3101"));
        var (auftrag, _) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Laser", 20m, 0.6m, 140m, "3101")), bisher, Stamm);

        Assert.Equal(140m, auftrag!.Arbeitsgaenge[0].StundensatzEuro);
    }

    [Fact]
    public void Gewechselter_Arbeitsplatz_bekommt_dessen_Stammsatz()
    {
        var bisher = Mit(Ag("0010", "Laser", 15m, 0.6m, 145m, "3101"));
        var (auftrag, _) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Kanten", 15m, 0.6m, 145m, "3201")), bisher, Stamm);

        Assert.Equal(95m, auftrag!.Arbeitsgaenge[0].StundensatzEuro);
    }

    [Fact]
    public void Unbekannter_Arbeitsplatz_ist_ein_Fehler()
    {
        var (auftrag, fehler) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "X", 0m, 1m, 50m, "7777")), null, Stamm);

        Assert.Null(auftrag);
        Assert.Equal("Arbeitsplatz 7777 (Arbeitsgang 0010) ist im Arbeitsplatzstamm nicht vorhanden.", fehler);
    }

    [Fact]
    public void Zu_lange_Arbeitsplatznummer_ist_ein_Fehler()
    {
        var (_, fehler) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "X", 0m, 1m, 50m, new string('1', 21))), null, Stamm);

        Assert.Contains("länger als 20 Zeichen", fehler, StringComparison.Ordinal);
    }

    [Fact]
    public void Gesperrter_Arbeitsplatz_ist_fuer_neue_Arbeitsgaenge_nicht_waehlbar()
    {
        var (auftrag, fehler) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Stanzen", 0m, 1m, 60m, "9001")), null, Stamm);

        Assert.Null(auftrag);
        Assert.Equal("Arbeitsplatz 9001 ist gesperrt und für neue Arbeitsgänge nicht wählbar (Arbeitsgang 0010).", fehler);
    }

    [Fact]
    public void Gesperrter_Arbeitsplatz_bleibt_in_bestehender_Kalkulation_erlaubt()
    {
        var bisher = Mit(Ag("0010", "Stanzen", 0m, 1m, 55m, "9001"));
        var (auftrag, fehler) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Stanzen", 0m, 2m, 55m, "9001")), bisher, Stamm);

        Assert.Null(fehler);
        Assert.Equal(55m, auftrag!.Arbeitsgaenge[0].StundensatzEuro);
    }

    [Fact]
    public void Abgleich_meldet_Abweichung_gesperrt_und_unbekannt()
    {
        var auftrag = Mit(
            Ag("0010", "Laser", 15m, 0.6m, 140m, "3101"),
            Ag("0020", "Kanten", 15m, 0.6m, 80m, "3201", SatzUebersteuert: true),
            Ag("0030", "Hand", 0m, 1m, 40m),
            Ag("0040", "Stanzen", 0m, 1m, 60m, "9001"),
            Ag("0050", "Weg", 0m, 1m, 60m, "8888"));

        var abgleich = Arbeitsplatzzuordnung.Abgleichen(auftrag, Stamm);

        Assert.Equal([0, 1, 3, 4], abgleich.Select(a => a.Index));
        Assert.Equal(new ArbeitsgangAbgleich(0, "0010", "3101", true, "Laser TruLaser 3030", 145m, false, true), abgleich[0]);
        Assert.False(abgleich[1].Abweichung);
        Assert.Equal(95m, abgleich[1].StammsatzEuro);
        Assert.True(abgleich[2].Gesperrt);
        Assert.False(abgleich[2].Abweichung);
        Assert.Equal(new ArbeitsgangAbgleich(4, "0050", "8888", false, null, null, false, false), abgleich[3]);
    }

    [Fact]
    public void Nummern_sammelt_eindeutig_aus_beiden_Fassungen()
    {
        var neu = Mit(Ag("0010", "Laser", 0m, 1m, 1m, "3101"), Ag("0020", "Laser", 0m, 1m, 1m, "3101"));
        var alt = Mit(Ag("0010", "Kanten", 0m, 1m, 1m, "3201"), Ag("0020", "Hand", 0m, 1m, 1m));

        Assert.Equal(["3101", "3201"], Arbeitsplatzzuordnung.Nummern(neu, alt, null));
    }

    [Fact]
    public void Demo_Konsole_verweist_auf_die_Demo_Arbeitsplaetze()
    {
        Assert.Equal(["3101", "3301", "3201", "4101"], Beispielkalkulation.Konsole().Arbeitsgaenge.Select(a => a.Arbeitsplatz));
    }
}
