using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Auftrag.Domain;
using TwErp.Ressourcen.Domain;

namespace TwErp.Auftrag.Tests;

/// <summary>Terminrechnung und Statusableitung; Beispiele 9 und 10 aus Konzept Auftrag, Abschnitt 14.</summary>
public sealed class TerminUndStatusTests
{
    private static readonly DateOnly Dienstag = new(2027, 1, 12);

    [Fact]
    public void Beispiel_9_15_Arbeitstage_ab_Bestaetigung() =>
        // 13., 14., 15.01. (3), 18.–22.01. (8), 25.–29.01. (13), 01., 02.02. (15)
        Assert.Equal(new DateOnly(2027, 2, 2), Terminregel.MontagBisFreitag(Terminregel.Starttag(Dienstag, false, null)!.Value, 15));

    [Fact]
    public void Beispiel_10_mit_Beistellung_ab_Materialeingang() =>
        // 21., 22.01. (2), 25.–29.01. (7), 01.–05.02. (12), 08., 09., 10.02. (15)
        Assert.Equal(new DateOnly(2027, 2, 10), Terminregel.MontagBisFreitag(Terminregel.Starttag(Dienstag, true, new(2027, 1, 20))!.Value, 15));

    [Fact]
    public void Ohne_Materialeingang_kein_Starttag_und_nie_vor_der_Bestaetigung()
    {
        Assert.Null(Terminregel.Starttag(Dienstag, true, null));
        Assert.Equal(Dienstag, Terminregel.Starttag(Dienstag, true, Dienstag.AddDays(-5)));
        Assert.Equal(new DateOnly(2027, 1, 18), Terminregel.MontagBisFreitag(new(2027, 1, 16), 0));
    }

    [Theory]
    [InlineData("2027-02-02", null, null)]
    [InlineData("2027-02-01", null, "Früher als der früheste Termin (02.02.2027): bitte den Grund angeben.")]
    [InlineData("2027-02-01", "Material liegt schon da", null)]
    [InlineData("2027-01-11", "x", "Der Termin liegt in der Vergangenheit.")]
    public void Zusage_frueher_als_moeglich_nur_mit_Grund(string termin, string? grund, string? fehler) =>
        Assert.Equal(fehler, Terminregel.Fehler(DateOnly.Parse(termin, System.Globalization.CultureInfo.InvariantCulture), Dienstag, new(2027, 2, 2), true, grund));

    [Fact]
    public void Kein_Arbeitstag_und_zu_weit()
    {
        Assert.Equal("Der 06.02.2027 ist kein Arbeitstag.", Terminregel.Fehler(new(2027, 2, 6), Dienstag, null, false, null));
        Assert.NotNull(Terminregel.Fehler(Dienstag.AddDays(Auftragsregeln.TerminMaxTage + 1), Dienstag, null, true, null));
        Assert.Null(Terminregel.Fehler(new(2027, 2, 2), Dienstag, null, true, null));
    }

    [Fact]
    public void Der_Vertrieb_sagt_nie_frueher_zu_als_moeglich()
    {
        Assert.Equal(new DateOnly(2027, 2, 2), Terminregel.Selbstzusage(new(2027, 2, 2), new(2027, 1, 20)));
        Assert.Equal(new DateOnly(2027, 2, 9), Terminregel.Selbstzusage(new(2027, 2, 2), new(2027, 2, 9)));
        Assert.Equal(new DateOnly(2027, 2, 2), Terminregel.Selbstzusage(new(2027, 2, 2), null));
    }

    /// <summary>
    /// Kalender: Karfreitag 26.03. und Ostermontag 29.03.2027, Betriebsruhe 24.12.2026 bis 01.01.2027 und 02. bis 13.08.2027. Der Wunsch auf einem freien Tag wird der letzte Arbeitstag davor, wenn er machbar ist, sonst der erste mögliche danach.
    /// </summary>
    [Theory]
    [InlineData("2027-01-09", "2027-01-04", "2027-01-08", "Wunsch 09.01.2027 ist kein Arbeitstag. Vorgeschlagen ist der letzte davor: 08.01.2027.")] // Samstag
    [InlineData("2027-01-10", "2027-01-08", "2027-01-08", "Wunsch 10.01.2027 ist kein Arbeitstag. Vorgeschlagen ist der letzte davor: 08.01.2027.")] // Sonntag, Freitag ist gerade noch möglich
    [InlineData("2027-01-10", "2027-01-09", "2027-01-11", "Wunsch 10.01.2027 ist kein Arbeitstag. Der letzte davor ist nicht zu schaffen, frühestens geht der 11.01.2027.")]
    [InlineData("2027-03-29", "2027-03-01", "2027-03-25", "Wunsch 29.03.2027 ist kein Arbeitstag. Vorgeschlagen ist der letzte davor: 25.03.2027.")] // Ostermontag
    [InlineData("2027-03-29", "2027-03-30", "2027-03-30", null)] // früher als möglich, das sagt ein anderer Hinweis
    [InlineData("2027-08-11", "2027-07-05", "2027-07-30", "Wunsch 11.08.2027 ist kein Arbeitstag. Vorgeschlagen ist der letzte davor: 30.07.2027.")] // Betriebsruhe
    [InlineData("2027-08-11", "2027-08-02", "2027-08-16", "Wunsch 11.08.2027 ist kein Arbeitstag. Der letzte davor ist nicht zu schaffen, frühestens geht der 16.08.2027.")]
    [InlineData("2027-01-01", "2026-12-14", "2026-12-23", "Wunsch 01.01.2027 ist kein Arbeitstag. Vorgeschlagen ist der letzte davor: 23.12.2026.")] // Jahreswechsel
    [InlineData("2027-01-02", "2026-12-28", "2027-01-04", "Wunsch 02.01.2027 ist kein Arbeitstag. Der letzte davor ist nicht zu schaffen, frühestens geht der 04.01.2027.")]
    [InlineData("2027-01-13", "2027-01-04", "2027-01-13", null)] // Arbeitstag
    public async Task Wunsch_auf_einem_freien_Tag_wird_der_letzte_Arbeitstag_davor(string wunsch, string fruehester, string vorschlag, string? hinweis)
    {
        static DateOnly Tag(string t) => DateOnly.Parse(t, System.Globalization.CultureInfo.InvariantCulture);
        static IEnumerable<DateOnly> Von(string a, int tage) => Enumerable.Range(0, tage).Select(Tag(a).AddDays);
        HashSet<DateOnly> frei = [Tag("2027-03-26"), Tag("2027-03-29"), .. Von("2026-12-24", 9), .. Von("2027-08-02", 12)];
        var tag = await Terminregel.VorschlagAsync(Tag(fruehester), Tag(wunsch), (ab, tage) => Task.FromResult(Arbeitstage.Verschieben(ab, tage, frei)));
        Assert.Equal(Tag(vorschlag), tag);
        if (Tag(wunsch) >= Tag(fruehester))
        {
            Assert.Equal(hinweis, Terminregel.Freihinweis(Tag(wunsch), tag));
        }
    }

    /// <summary>Ohne Betriebskalender zählt nur das Wochenende, rückwärts wie vorwärts.</summary>
    [Fact]
    public async Task Ohne_Kalender_wird_der_Samstag_zum_Freitag()
    {
        static Task<DateOnly> Kalender(DateOnly ab, int tage) => Task.FromResult(Terminregel.MontagBisFreitag(ab, tage));
        Assert.Equal(new DateOnly(2027, 1, 8), await Terminregel.VorschlagAsync(new(2027, 1, 4), new(2027, 1, 9), Kalender));
        Assert.Equal(new DateOnly(2027, 1, 11), await Terminregel.VorschlagAsync(new(2027, 1, 9), new(2027, 1, 10), Kalender));
        Assert.Equal(new DateOnly(2027, 1, 11), await Terminregel.VorschlagAsync(new(2027, 1, 9), null, Kalender));
    }

    [Theory]
    [InlineData(null, "Die Menge fehlt.")]
    [InlineData(0, "Die Menge muss größer als 0 sein.")]
    [InlineData(-3, "Die Menge muss größer als 0 sein.")]
    [InlineData(3, null)]
    public void Menge_null_oder_negativ_sagt_was_falsch_ist(int? menge, string? meldung) => Assert.Equal(meldung, Auftragsregeln.Mengenfehler(menge, "STK"));

    [Property]
    public Property Fruehester_Termin_ist_monoton_und_ein_Arbeitstag(byte a, byte b, short versatz)
    {
        var ab = Dienstag.AddDays(versatz % 400);
        var (kurz, lang) = (Math.Min(a, b), Math.Max(a, b));
        var t = Terminregel.MontagBisFreitag(ab, kurz);
        return (t <= Terminregel.MontagBisFreitag(ab, lang) && t <= Terminregel.MontagBisFreitag(ab.AddDays(1), kurz) && t >= ab && t.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToProperty();
    }

    [Theory]
    [InlineData(Auftragsstatus.Erfasst)]
    [InlineData(Auftragsstatus.Erfasst, Positionsstatus.Offen, Positionsstatus.Bestaetigt)]
    [InlineData(Auftragsstatus.Bestaetigt, Positionsstatus.Bestaetigt, Positionsstatus.Storniert)]
    [InlineData(Auftragsstatus.Teilgeliefert, Positionsstatus.Bestaetigt, Positionsstatus.Geliefert)]
    [InlineData(Auftragsstatus.Teilgeliefert, Positionsstatus.Teilgeliefert)]
    [InlineData(Auftragsstatus.Geliefert, Positionsstatus.Geliefert, Positionsstatus.Berechnet)]
    [InlineData(Auftragsstatus.Abgeschlossen, Positionsstatus.Berechnet, Positionsstatus.Storniert)]
    [InlineData(Auftragsstatus.Storniert, Positionsstatus.Storniert)]
    public void Kopfstatus_folgt_aus_den_Positionen(Auftragsstatus kopf, params Positionsstatus[] positionen) => Assert.Equal(kopf, Statusregel.Kopf(positionen));

    [Property]
    public Property Reihenfolge_der_Positionen_ist_egal(Positionsstatus[] p) => (Statusregel.Kopf(p) == Statusregel.Kopf([.. p.Reverse()])).ToProperty();
}
