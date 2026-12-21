using TwErp.Ressourcen.Contracts;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>Satzübernahme (Maschine, Lohn, Energie) aus dem Arbeitsplatzstamm, Übersteuern, Abweichung, gesperrte Plätze.</summary>
public class ArbeitsplatzzuordnungTests
{
    private static readonly Dictionary<string, ArbeitsplatzInfo> Stamm = new()
    {
        ["3101"] = new("3101", "Laser TruLaser 3030", "BLE", 145m, false, MaschinenstundensatzEuro: 110m, LohnstundensatzEuro: 35m),
        ["3201"] = new("3201", "Kantpresse TruBend 5130", "BLE", 95m, false, MaschinenstundensatzEuro: 58m, LohnstundensatzEuro: 37m),
        ["2101"] = new("2101", "Drehen CNC", "ZER", 88m, false, MaschinenstundensatzEuro: 50m, LohnstundensatzEuro: 38m, EnergieGetrennt: true),
        ["9001"] = new("9001", "Alte Stanze", "BLE", 60m, true, MaschinenstundensatzEuro: 30m, LohnstundensatzEuro: 30m),
    };

    private static readonly Dictionary<string, EnergieInfo> Energie = new()
    {
        ["2101"] = new("2101", new DateOnly(2026, 12, 1), [], 2.40m, 0.60m, []),
        ["3101"] = new("3101", new DateOnly(2026, 12, 1), [], 9.99m, 1.11m, []),
    };

    private static Arbeitsgang Ag(string nr, string bez, decimal tr, decimal te, decimal ms, decimal ls = 0m, string? platz = null, bool uebersteuert = false) =>
        new(nr, bez, tr, te, ms, ls, Arbeitsplatz: platz, SatzUebersteuert: uebersteuert);

    private static Kalkulationsauftrag Mit(params Arbeitsgang[] ags) => Beispielkalkulation.Konsole() with { Arbeitsgaenge = ags };

    [Fact]
    public void Neuer_Arbeitsgang_uebernimmt_Maschinen_und_Lohnsatz_einzeln()
    {
        var (auftrag, fehler) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Laser", 15m, 0.6m, 0m, 0m, " 3101 ")), null, Stamm, Energie);

        Assert.Null(fehler);
        var ag = auftrag!.Arbeitsgaenge[0];
        Assert.Equal((110m, 35m, "3101"), (ag.MaschinensatzEuro, ag.LohnsatzEuro, ag.Arbeitsplatz));
        // Ohne Schalter „Energie getrennt“ steckt die Energie im Maschinensatz.
        Assert.Equal((0m, 0m), (ag.EnergieBetriebEuro, ag.EnergieBereitschaftEuro));
    }

    [Fact]
    public void Mit_Schalter_Energie_getrennt_kommen_Betrieb_und_Bereitschaft_dazu()
    {
        var (auftrag, _) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Drehen", 30m, 1m, 0m, 0m, "2101")), null, Stamm, Energie);
        var ag = auftrag!.Arbeitsgaenge[0];

        Assert.Equal((50m, 38m, 2.40m, 0.60m), (ag.MaschinensatzEuro, ag.LohnsatzEuro, ag.EnergieBetriebEuro, ag.EnergieBereitschaftEuro));
    }

    [Fact]
    public void Uebersteuerter_Satz_bleibt()
    {
        var (auftrag, _) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Laser", 15m, 0.6m, 130m, 20m, "3101", uebersteuert: true)), null, Stamm);

        Assert.Equal((130m, 20m), (auftrag!.Arbeitsgaenge[0].MaschinensatzEuro, auftrag.Arbeitsgaenge[0].LohnsatzEuro));
        Assert.True(auftrag.Arbeitsgaenge[0].SatzUebersteuert);
    }

    [Fact]
    public void Ohne_Arbeitsplatz_bleibt_der_freie_Satz_und_das_Kennzeichen_entfaellt()
    {
        var (auftrag, _) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Handarbeit", 0m, 1m, 50m, 0m, "  ", uebersteuert: true)), null, Stamm);

        Assert.Equal(new Arbeitsgang("0010", "Handarbeit", 0m, 1m, 50m), auftrag!.Arbeitsgaenge[0]);
    }

    [Fact]
    public void Fremdarbeitsgang_hat_keinen_Arbeitsplatz_und_keine_Saetze()
    {
        var fremd = new Arbeitsgang("0090", "Verzinken", 5m, 1m, 50m, Arbeitsplatz: "3101", Fremd: new Fremdbezug(Abrechnungsbasis.JeKg, 0.95m));
        var (auftrag, fehler) = Arbeitsplatzzuordnung.FuerSichern(Mit(fremd), null, Stamm);

        Assert.Null(fehler);
        var ag = auftrag!.Arbeitsgaenge[0];
        Assert.Equal((null, 0m, 0m, 0m), (ag.Arbeitsplatz, ag.RuestzeitMin, ag.StueckzeitMin, ag.MaschinensatzEuro));
        Assert.Equal(0.95m, ag.Fremd!.PreisEuro);
        Assert.Empty(Arbeitsplatzzuordnung.Nummern(Mit(fremd)));
    }

    [Fact]
    public void Bestehender_Arbeitsgang_behaelt_seine_Saetze_auch_wenn_der_Stamm_sich_aendert()
    {
        var bisher = Mit(Ag("0010", "Laser", 15m, 0.6m, 100m, 40m, "3101"));
        var (auftrag, _) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Laser", 20m, 0.6m, 100m, 40m, "3101")), bisher, Stamm);

        Assert.Equal((100m, 40m), (auftrag!.Arbeitsgaenge[0].MaschinensatzEuro, auftrag.Arbeitsgaenge[0].LohnsatzEuro));
    }

    [Fact]
    public void Gewechselter_Arbeitsplatz_bekommt_dessen_Stammsaetze()
    {
        var bisher = Mit(Ag("0010", "Laser", 15m, 0.6m, 110m, 35m, "3101"));
        var (auftrag, _) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Kanten", 15m, 0.6m, 110m, 35m, "3201")), bisher, Stamm);

        Assert.Equal((58m, 37m), (auftrag!.Arbeitsgaenge[0].MaschinensatzEuro, auftrag.Arbeitsgaenge[0].LohnsatzEuro));
    }

    [Fact]
    public void Unbekannter_Arbeitsplatz_ist_ein_Fehler()
    {
        var (auftrag, fehler) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "X", 0m, 1m, 50m, 0m, "7777")), null, Stamm);

        Assert.Null(auftrag);
        Assert.Equal("Arbeitsplatz 7777 (Arbeitsgang 0010) ist im Arbeitsplatzstamm nicht vorhanden.", fehler);
    }

    [Fact]
    public void Zu_lange_Arbeitsplatznummer_ist_ein_Fehler()
    {
        var (_, fehler) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "X", 0m, 1m, 50m, 0m, new string('1', 21))), null, Stamm);

        Assert.Contains("länger als 20 Zeichen", fehler, StringComparison.Ordinal);
    }

    [Fact]
    public void Gesperrter_Arbeitsplatz_ist_fuer_neue_Arbeitsgaenge_nicht_waehlbar()
    {
        var (auftrag, fehler) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Stanzen", 0m, 1m, 60m, 0m, "9001")), null, Stamm);

        Assert.Null(auftrag);
        Assert.Equal("Arbeitsplatz 9001 ist gesperrt und für neue Arbeitsgänge nicht wählbar (Arbeitsgang 0010).", fehler);
    }

    [Fact]
    public void Gesperrter_Arbeitsplatz_bleibt_in_bestehender_Kalkulation_erlaubt()
    {
        var bisher = Mit(Ag("0010", "Stanzen", 0m, 1m, 55m, 0m, "9001"));
        var (auftrag, fehler) = Arbeitsplatzzuordnung.FuerSichern(Mit(Ag("0010", "Stanzen", 0m, 2m, 55m, 0m, "9001")), bisher, Stamm);

        Assert.Null(fehler);
        Assert.Equal(55m, auftrag!.Arbeitsgaenge[0].MaschinensatzEuro);
    }

    [Fact]
    public void Abgleich_meldet_Abweichung_gesperrt_und_unbekannt()
    {
        var auftrag = Mit(
            Ag("0010", "Laser", 15m, 0.6m, 100m, 40m, "3101"),
            Ag("0020", "Kanten", 15m, 0.6m, 80m, 0m, "3201", uebersteuert: true),
            Ag("0030", "Hand", 0m, 1m, 40m),
            Ag("0040", "Stanzen", 0m, 1m, 30m, 30m, "9001"),
            Ag("0050", "Weg", 0m, 1m, 60m, 0m, "8888"));

        var abgleich = Arbeitsplatzzuordnung.Abgleichen(auftrag, Stamm);

        Assert.Equal([0, 1, 3, 4], abgleich.Select(a => a.Index));
        Assert.Equal(new ArbeitsgangAbgleich(0, "0010", "3101", true, "Laser TruLaser 3030", 145m, false, true, 110m, 35m, false, 0m, 0m, false), abgleich[0]);
        Assert.False(abgleich[1].Abweichung);
        Assert.Equal(95m, abgleich[1].StammsatzEuro);
        Assert.True(abgleich[2].Gesperrt);
        Assert.False(abgleich[2].Abweichung);
        Assert.Equal(new ArbeitsgangAbgleich(4, "0050", "8888", false, null, null, false, false), abgleich[3]);
    }

    [Fact]
    public void Altbestand_ungeteilt_gilt_als_Abweichung_bis_zur_Uebernahme()
    {
        var alt = new Arbeitsgang("0010", "Laser", 15m, 0.6m, 145m, Arbeitsplatz: "3101", SatzUngeteilt: true);

        var abgleich = Arbeitsplatzzuordnung.Abgleichen(Mit(alt), Stamm).Single();

        Assert.True(abgleich.Abweichung);
        Assert.True(abgleich.Ungeteilt);
    }

    [Fact]
    public void Abgleich_mit_Energie_vergleicht_Betrieb_und_Bereitschaft()
    {
        var ag = new Arbeitsgang("0010", "Drehen", 30m, 1m, 50m, 38m, EnergieBetriebEuro: 2.40m, EnergieBereitschaftEuro: 0.60m, Arbeitsplatz: "2101");

        Assert.False(Arbeitsplatzzuordnung.Abgleichen(Mit(ag), Stamm, Energie).Single().Abweichung);
        Assert.True(Arbeitsplatzzuordnung.Abgleichen(Mit(ag with { EnergieBetriebEuro = 2m }), Stamm, Energie).Single().Abweichung);
    }

    [Fact]
    public void Nummern_sammelt_eindeutig_aus_beiden_Fassungen()
    {
        var neu = Mit(Ag("0010", "Laser", 0m, 1m, 1m, 0m, "3101"), Ag("0020", "Laser", 0m, 1m, 1m, 0m, "3101"));
        var alt = Mit(Ag("0010", "Kanten", 0m, 1m, 1m, 0m, "3201"), Ag("0020", "Hand", 0m, 1m, 1m));

        Assert.Equal(["3101", "3201"], Arbeitsplatzzuordnung.Nummern(neu, alt, null));
    }

    [Fact]
    public void Demo_Konsole_verweist_auf_die_Demo_Arbeitsplaetze()
    {
        Assert.Equal(["3101", "3301", "3201", "4101", null], Beispielkalkulation.Konsole().Arbeitsgaenge.Select(a => a.Arbeitsplatz));
    }
}
