using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Tests;

public class SchichtmodellTests
{
    private static Schicht S(DayOfWeek tag, string von, string bis, int pause) =>
        new(tag, TimeOnly.Parse(von, System.Globalization.CultureInfo.InvariantCulture), TimeOnly.Parse(bis, System.Globalization.CultureInfo.InvariantCulture), pause);

    [Theory]
    [InlineData("06:00", "14:00", 480)]
    [InlineData("22:00", "06:00", 480)]
    [InlineData("00:00", "00:00", 1440)]
    [InlineData("23:45", "00:00", 15)]
    public void Bruttodauer_rechnet_ueber_Mitternacht(string von, string bis, int minuten) =>
        Assert.Equal(minuten, S(DayOfWeek.Monday, von, bis, 0).BruttoMinuten);

    [Fact]
    public void Pause_muss_kuerzer_als_die_Schicht_und_nicht_negativ_sein()
    {
        Assert.Contains("kürzer", new Schichtmodell("X", [S(DayOfWeek.Monday, "06:00", "06:30", 30)]).Pruefe(), StringComparison.Ordinal);
        Assert.Contains("negativ", new Schichtmodell("X", [S(DayOfWeek.Monday, "06:00", "14:00", -1)]).Pruefe(), StringComparison.Ordinal);
    }

    [Fact]
    public void Ueberschneidende_Schichten_am_selben_Tag_werden_abgelehnt()
    {
        var fehler = new Schichtmodell("X", [S(DayOfWeek.Tuesday, "06:00", "14:00", 30), S(DayOfWeek.Tuesday, "13:00", "21:00", 30)]).Pruefe();
        Assert.Equal("Die Schichten 06:00–14:00 und 13:00–21:00 am Dienstag überschneiden sich.", fehler);
        Assert.Null(new Schichtmodell("X", [S(DayOfWeek.Tuesday, "06:00", "14:00", 30), S(DayOfWeek.Wednesday, "13:00", "21:00", 30)]).Pruefe());
    }

    [Fact]
    public void Mehr_als_24_Stunden_an_einem_Tag_werden_abgelehnt() =>
        Assert.Contains("mehr als 24 Stunden", new Schichtmodell("X", [S(DayOfWeek.Friday, "00:00", "23:00", 0), S(DayOfWeek.Friday, "23:00", "22:00", 0)]).Pruefe(), StringComparison.Ordinal);

    [Fact]
    public void Name_ist_Pflicht() =>
        Assert.Equal("Der Name des Schichtmodells fehlt.", new Schichtmodell(" ", []).Pruefe());

    [Fact]
    public void Wochentage_nach_ISO()
    {
        Assert.Equal(7, Wochentage.Iso(DayOfWeek.Sunday));
        Assert.Equal(DayOfWeek.Monday, Wochentage.AusIso(1));
        Assert.Equal(DayOfWeek.Sunday, Wochentage.AusIso(7));
        Assert.Throws<ArgumentOutOfRangeException>(() => Wochentage.AusIso(0));
        Assert.Equal(("Mo", "Samstag"), (Wochentage.Kurz(DayOfWeek.Monday), Wochentage.Lang(DayOfWeek.Saturday)));
    }
}

public class FeiertageTests
{
    [Theory]
    [InlineData(2019, 4, 21)]
    [InlineData(2024, 3, 31)]
    [InlineData(2025, 4, 20)]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    [InlineData(2038, 4, 25)]
    [InlineData(2285, 3, 22)]
    public void Ostersonntag(int jahr, int monat, int tag) =>
        Assert.Equal(new DateOnly(jahr, monat, tag), Feiertage.Ostersonntag(jahr));

    [Fact]
    public void Bundesweite_Feiertage_2027()
    {
        var tage = Feiertage.Bundesweit(2027).Select(t => $"{t.Datum:dd.MM.} {t.Bezeichnung}");
        Assert.Equal(
        [
            "01.01. Neujahr", "26.03. Karfreitag", "29.03. Ostermontag", "01.05. Tag der Arbeit", "06.05. Christi Himmelfahrt",
            "17.05. Pfingstmontag", "03.10. Tag der Deutschen Einheit", "25.12. 1. Weihnachtstag", "26.12. 2. Weihnachtstag",
        ], tage);
    }

    [Fact]
    public void Himmelfahrt_am_1_Mai_2008_bleibt_als_zweiter_Eintrag() =>
        Assert.Equal(2, Feiertage.Bundesweit(2008).Count(t => t.Datum == new DateOnly(2008, 5, 1)));

    [Fact]
    public void Jahr_ausserhalb_des_gregorianischen_Kalenders_wird_abgelehnt() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Feiertage.Ostersonntag(1582));
}

public class ArbeitsplatzRegelnTests
{
    private static readonly Arbeitsplatzwerte Gueltig = new("3101", "Laser TruLaser 3030", "3100", 110m, 35m, 1, 85m);

    [Fact]
    public void Gueltige_Werte_haben_keine_Fehler() => Assert.Empty(ArbeitsplatzRegeln.Pruefe(Gueltig));

    [Fact]
    public void Kostenstelle_darf_leer_sein() => Assert.Empty(ArbeitsplatzRegeln.Pruefe(Gueltig with { Kostenstelle = null }));

    public static TheoryData<Arbeitsplatzwerte, string, string> Fehlerfaelle => new()
    {
        { Gueltig with { Nummer = "" }, "nummer", "Die Arbeitsplatznummer fehlt." },
        { Gueltig with { Nummer = "31 01" }, "nummer", "Die Arbeitsplatznummer darf nur Buchstaben, Ziffern, „-“, „.“ und „_“ enthalten." },
        { Gueltig with { Nummer = new string('1', 21) }, "nummer", "Die Arbeitsplatznummer darf höchstens 20 Zeichen haben." },
        { Gueltig with { Bezeichnung = "  " }, "bezeichnung", "Die Bezeichnung fehlt." },
        { Gueltig with { Kostenstelle = "12345678901" }, "kostenstelle", "Die Kostenstelle darf höchstens 10 Zeichen haben." },
        { Gueltig with { MaschinenstundensatzEuro = -1m }, "maschinenstundensatzEuro", "Der Maschinenstundensatz muss zwischen 0 und 9.999,99 €/h liegen." },
        { Gueltig with { LohnstundensatzEuro = 35.555m }, "lohnstundensatzEuro", "Der Lohnstundensatz hat höchstens zwei Nachkommastellen." },
        { Gueltig with { LohnstundensatzEuro = null }, "lohnstundensatzEuro", "Der Lohnstundensatz fehlt." },
        { Gueltig with { Plaetze = 0 }, "plaetze", "Die Anzahl der Plätze muss eine ganze Zahl zwischen 1 und 99 sein." },
        { Gueltig with { NutzungsgradProzent = 150m }, "nutzungsgradProzent", "Der Nutzungsgrad muss zwischen 1 und 100 % liegen (höchstens eine Nachkommastelle)." },
        { Gueltig with { NutzungsgradProzent = 85.25m }, "nutzungsgradProzent", "Der Nutzungsgrad muss zwischen 1 und 100 % liegen (höchstens eine Nachkommastelle)." },
        { Gueltig with { SaegeSchnittlaengeMm = 0 }, "saegeSchnittlaengeMm", "Der längste Schnitt muss zwischen 1 und 50.000 mm liegen (oder leer bleiben)." },
        { Gueltig with { SaegeSchnitthoeheMm = 1_001 }, "saegeSchnitthoeheMm", "Die dickste Platte muss zwischen 1 und 1.000 mm liegen (oder leer bleiben)." },
        { Gueltig with { SaegePlattenmasseKg = 0 }, "saegePlattenmasseKg", "Die schwerste Platte muss zwischen 1 und 50.000 kg liegen (oder leer bleiben)." },
        { Gueltig with { SaegeKlemmrandMm = 0 }, "saegeKlemmrandMm", "Der Klemmrand muss zwischen 1 und 1.000 mm liegen (oder leer bleiben)." },
        { Gueltig with { SaegeSchnittstufen = 6 }, "saegeSchnittstufen", "Die Schnittstufen müssen zwischen 1 und 5 liegen (oder leer bleiben)." },
        { Gueltig with { HobelSpanMm = 1.25m }, "hobelSpanMm", "Der größte Span je Durchgang muss zwischen 0,1 und 20 mm liegen (eine Nachkommastelle) oder leer bleiben." },
        { Gueltig with { PressEtagen = 0 }, "pressEtagen", "Die Etagen müssen zwischen 1 und 50 liegen (oder leer bleiben)." },
        { Gueltig with { PressDickeVonMm = 10m }, "pressDickeBisMm", "Zum Dickenbereich gehören beide Werte, von und bis." },
        { Gueltig with { PressDickeBisMm = 100m }, "pressDickeVonMm", "Zum Dickenbereich gehören beide Werte, von und bis." },
        { Gueltig with { PressDickeVonMm = 100.1m, PressDickeBisMm = 100m }, "pressDickeBisMm", "Die dickste Rohplatte darf nicht dünner sein als die dünnste." },
        { Gueltig with { PressDickeVonMm = 10m, PressDickeBisMm = 100.05m }, "pressDickeBisMm", "Die dickste Rohplatte muss zwischen 0,1 und 1.000 mm liegen (eine Nachkommastelle) oder leer bleiben." },
        { Gueltig with { DrehzahlMax = 0 }, "drehzahlMax", "Die Höchstdrehzahl muss zwischen 1 und 100.000 1/min liegen (oder leer bleiben)." },
        { Gueltig with { DrehzahlMax = 100_001 }, "drehzahlMax", "Die Höchstdrehzahl muss zwischen 1 und 100.000 1/min liegen (oder leer bleiben)." },
        { Gueltig with { AntriebsleistungKw = 0m }, "antriebsleistungKw", "Die Antriebsleistung muss größer 0 und höchstens 10.000 kW sein (eine Nachkommastelle) oder leer bleiben." },
        { Gueltig with { AntriebsleistungKw = 15.25m }, "antriebsleistungKw", "Die Antriebsleistung muss größer 0 und höchstens 10.000 kW sein (eine Nachkommastelle) oder leer bleiben." },
        { Gueltig with { WerkzeugwechselS = 601m }, "werkzeugwechselS", "Die Werkzeugwechselzeit muss zwischen 0 und 600 s liegen (eine Nachkommastelle) oder leer bleiben." },
        { Gueltig with { VorschubMaxMmMin = 0 }, "vorschubMaxMmMin", "Der größte Vorschub muss zwischen 1 und 200.000 mm/min liegen (oder leer bleiben)." },
        { Gueltig with { VorschubMaxMmMin = 200_001 }, "vorschubMaxMmMin", "Der größte Vorschub muss zwischen 1 und 200.000 mm/min liegen (oder leer bleiben)." },
        { Gueltig with { VerfahrwegXMm = 0 }, "verfahrwegXMm", "Der Verfahrweg X muss zwischen 1 und 50.000 mm liegen (oder leer bleiben)." },
        { Gueltig with { VerfahrwegXMm = 50_001 }, "verfahrwegXMm", "Der Verfahrweg X muss zwischen 1 und 50.000 mm liegen (oder leer bleiben)." },
        { Gueltig with { VerfahrwegZMm = -5 }, "verfahrwegZMm", "Der Verfahrweg Z muss zwischen 1 und 50.000 mm liegen (oder leer bleiben)." },
        { Gueltig with { VerfahrwegZMm = 50_001 }, "verfahrwegZMm", "Der Verfahrweg Z muss zwischen 1 und 50.000 mm liegen (oder leer bleiben)." },
        { Gueltig with { VakuumLaengeMm = 0 }, "vakuumLaengeMm", "Die Länge der Vakuumplatte muss zwischen 1 und 50.000 mm liegen (oder leer bleiben)." },
        { Gueltig with { VakuumLaengeMm = 50_001 }, "vakuumLaengeMm", "Die Länge der Vakuumplatte muss zwischen 1 und 50.000 mm liegen (oder leer bleiben)." },
        { Gueltig with { VakuumBreiteMm = 0 }, "vakuumBreiteMm", "Die Breite der Vakuumplatte muss zwischen 1 und 50.000 mm liegen (oder leer bleiben)." },
        { Gueltig with { VakuumBreiteMm = 50_001 }, "vakuumBreiteMm", "Die Breite der Vakuumplatte muss zwischen 1 und 50.000 mm liegen (oder leer bleiben)." },
        { Gueltig with { VerteilzeitProzent = 100.5m }, "verteilzeitProzent", "Der Verteilzeitzuschlag muss zwischen 0 und 100 % liegen (eine Nachkommastelle) oder leer bleiben." },
        { Gueltig with { GrundruestzeitMin = -1m }, "grundruestzeitMin", "Das Grundrüsten muss zwischen 0 und 1.440 min liegen (eine Nachkommastelle) oder leer bleiben." },
        { Gueltig with { RuestzeitJeWerkzeugMin = 5.25m }, "ruestzeitJeWerkzeugMin", "Das Rüsten je Werkzeug muss zwischen 0 und 240 min liegen (eine Nachkommastelle) oder leer bleiben." },
        { Gueltig with { WerkstueckwechselS = 3601m }, "werkstueckwechselS", "Der Werkstückwechsel muss zwischen 0 und 3.600 s liegen (eine Nachkommastelle) oder leer bleiben." },
        { Gueltig with { NebenzeitJeSchnittS = 61m }, "nebenzeitJeSchnittS", "Die Zeit je Schnitt muss zwischen 0 und 60 s liegen (eine Nachkommastelle) oder leer bleiben." },
        { Gueltig with { Kalibrierfaktor = 0.49m }, "kalibrierfaktor", "Der Kalibrierfaktor muss zwischen 0,5 und 2,0 liegen (zwei Nachkommastellen) oder leer bleiben (= 1,0)." },
        { Gueltig with { Kalibrierfaktor = 1.055m }, "kalibrierfaktor", "Der Kalibrierfaktor muss zwischen 0,5 und 2,0 liegen (zwei Nachkommastellen) oder leer bleiben (= 1,0)." },
    };

    [Fact]
    public void Vorgaben_sind_optional_und_mit_Grenzwerten_gueltig()
    {
        Assert.Empty(ArbeitsplatzRegeln.Pruefe(Gueltig with { VerteilzeitProzent = 0m, GrundruestzeitMin = 0m, RuestzeitJeWerkzeugMin = 0m, WerkstueckwechselS = 0m, NebenzeitJeSchnittS = 0m, Kalibrierfaktor = 0.5m }));
        Assert.Empty(ArbeitsplatzRegeln.Pruefe(Gueltig with { VerteilzeitProzent = 100m, GrundruestzeitMin = 1440m, RuestzeitJeWerkzeugMin = 240m, WerkstueckwechselS = 3600m, NebenzeitJeSchnittS = 60m, Kalibrierfaktor = 2m }));
    }

    [Fact]
    public void Maschinendaten_sind_optional_und_mit_Grenzwerten_gueltig()
    {
        Assert.Empty(ArbeitsplatzRegeln.Pruefe(Gueltig with { SaegeSchnittlaengeMm = 4300, SaegeSchnitthoeheMm = 120, SaegeAnschlagMm = 4300, SaegeTeilMinMm = 30, SaegeSchnittstufen = 3, SaegePlattenmasseKg = 800, SaegeKlemmrandMm = 120, HobelSpanMm = 1.0m }));
        Assert.Empty(ArbeitsplatzRegeln.Pruefe(Gueltig with { PressEtagen = 50, PressDickeVonMm = 0.1m, PressDickeBisMm = 1_000m }));
        Assert.Empty(ArbeitsplatzRegeln.Pruefe(Gueltig with { DrehzahlMax = 4000, AntriebsleistungKw = 15.5m, WerkzeugwechselS = 0m }));
        Assert.Empty(ArbeitsplatzRegeln.Pruefe(Gueltig with { DrehzahlMax = 100_000, AntriebsleistungKw = 10_000m, WerkzeugwechselS = 600m }));
        Assert.Empty(ArbeitsplatzRegeln.Pruefe(Gueltig with { VorschubMaxMmMin = 1, VerfahrwegXMm = 1, VerfahrwegYMm = 1, VerfahrwegZMm = 1, VakuumLaengeMm = 1, VakuumBreiteMm = 1 }));
        Assert.Empty(ArbeitsplatzRegeln.Pruefe(Gueltig with { VorschubMaxMmMin = 200_000, VerfahrwegXMm = 50_000, VerfahrwegYMm = 50_000, VerfahrwegZMm = 50_000, VakuumLaengeMm = 50_000, VakuumBreiteMm = 50_000 }));
    }

    [Theory]
    [MemberData(nameof(Fehlerfaelle))]
    public void Ungueltige_Werte_nennen_das_Feld(Arbeitsplatzwerte werte, string feld, string meldung)
    {
        var fehler = ArbeitsplatzRegeln.Pruefe(werte);
        Assert.Equal([feld], fehler.Keys);
        Assert.Equal(meldung, fehler[feld]);
    }
}
