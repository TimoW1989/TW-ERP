using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Auftrag.Domain;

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
    [InlineData("2027-02-02", false, true, null, null)] // Vertrieb, Zuschnitt, genau der früheste Tag
    [InlineData("2027-02-01", false, true, null, "Früher als der 02.02.2027 sagt nur die Arbeitsvorbereitung zu.")]
    [InlineData("2027-02-02", false, false, null, "Diesen Termin sagt die Arbeitsvorbereitung zu.")]
    [InlineData("2027-02-01", true, false, null, "Früher als der früheste Termin (02.02.2027): bitte den Grund angeben.")]
    [InlineData("2027-02-01", true, false, "Material liegt schon da", null)]
    [InlineData("2027-01-11", true, true, "x", "Der Termin liegt in der Vergangenheit.")]
    public void Wer_was_zusagt(string termin, bool av, bool selbst, string? grund, string? fehler) =>
        Assert.Equal(fehler, Terminregel.Fehler(DateOnly.Parse(termin, System.Globalization.CultureInfo.InvariantCulture), Dienstag, new(2027, 2, 2), true, av, selbst, grund));

    [Fact]
    public void Kein_Arbeitstag_und_zu_weit()
    {
        Assert.Equal("Der 06.02.2027 ist kein Arbeitstag.", Terminregel.Fehler(new(2027, 2, 6), Dienstag, null, false, true, false, null));
        Assert.NotNull(Terminregel.Fehler(Dienstag.AddDays(Auftragsregeln.TerminMaxTage + 1), Dienstag, null, true, true, false, null));
        Assert.Equal("Ohne Lieferzeit sagt die Arbeitsvorbereitung den Termin zu.", Terminregel.Fehler(new(2027, 2, 2), Dienstag, null, true, false, true, null));
    }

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
