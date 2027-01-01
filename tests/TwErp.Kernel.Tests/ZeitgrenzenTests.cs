using System.Globalization;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Objekte;

namespace TwErp.Kernel.Tests;

/// <summary>Heute und diese Woche in Berlin: Mitternacht, Wochenanfang Montag, Zeitumstellung, Jahreswechsel. Eingaben und Grenzen in UTC.</summary>
public sealed class ZeitgrenzenTests
{
    private static DateTimeOffset Utc(string text) => DateTimeOffset.ParseExact(text, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    [Theory]
    // Winterzeit: 23 Uhr UTC ist in Berlin schon der nächste Tag.
    [InlineData("2026-12-23 22:59:59", "2026-12-23", "2026-12-27", "2026-12-23 23:00:00", "2026-12-27 23:00:00")]
    [InlineData("2026-12-23 23:00:00", "2026-12-24", "2026-12-27", "2026-12-24 23:00:00", "2026-12-27 23:00:00")]
    // Sommerzeit: zwei Stunden Abstand.
    [InlineData("2026-07-15 21:59:59", "2026-07-15", "2026-07-19", "2026-07-15 22:00:00", "2026-07-19 22:00:00")]
    [InlineData("2026-07-15 22:00:00", "2026-07-16", "2026-07-19", "2026-07-16 22:00:00", "2026-07-19 22:00:00")]
    // Sonntag gehört zur laufenden Woche, Montag 0 Uhr beginnt die nächste.
    [InlineData("2026-12-27 22:59:59", "2026-12-27", "2026-12-27", "2026-12-27 23:00:00", "2026-12-27 23:00:00")]
    [InlineData("2026-12-27 23:00:00", "2026-12-28", "2027-01-03", "2026-12-28 23:00:00", "2027-01-03 23:00:00")]
    // Umstellungstage mit 23 und 25 Stunden.
    [InlineData("2026-03-28 23:00:00", "2026-03-29", "2026-03-29", "2026-03-29 22:00:00", "2026-03-29 22:00:00")]
    [InlineData("2026-03-25 12:00:00", "2026-03-25", "2026-03-29", "2026-03-25 23:00:00", "2026-03-29 22:00:00")]
    [InlineData("2026-10-24 22:00:00", "2026-10-25", "2026-10-25", "2026-10-25 23:00:00", "2026-10-25 23:00:00")]
    public void Tag_und_Woche_folgen_der_Uhr_in_Berlin(string jetzt, string heute, string wochenende, string morgen, string naechsteWoche)
    {
        var g = Zeitgrenzen.Zu(Utc(jetzt));
        Assert.Equal((heute, wochenende), (g.Heute.ToString("O", CultureInfo.InvariantCulture), g.Wochenende.ToString("O", CultureInfo.InvariantCulture)));
        Assert.Equal((Utc(morgen), Utc(naechsteWoche)), (g.Morgen, g.NaechsteWoche));
        Assert.Equal((TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero), (g.Jetzt.Offset, g.Morgen.Offset, g.NaechsteWoche.Offset));
    }

    [Fact]
    public void Zeitpunkt_mit_Versatz_ergibt_dieselben_Grenzen() =>
        Assert.Equal(Zeitgrenzen.Zu(Utc("2026-12-23 23:30:00")), Zeitgrenzen.Zu(new DateTimeOffset(2026, 12, 24, 5, 0, 0, TimeSpan.FromHours(5.5))));

    private sealed class Rechner(DateTimeOffset jetzt, string zone) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;

        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById(zone);
    }

    [Theory]
    [InlineData("2026-12-31 22:30:00", "2026-12-31")]
    [InlineData("2026-12-31 23:30:00", "2027-01-01")]
    [InlineData("2027-06-30 21:30:00", "2027-06-30")]
    [InlineData("2027-06-30 22:30:00", "2027-07-01")]
    public void Heute_haengt_nicht_an_der_Zeitzone_des_Rechners(string jetzt, string tag)
    {
        foreach (var zone in new[] { "UTC", "Europe/Berlin", "America/New_York" })
        {
            Assert.Equal((zone, tag), (zone, Betriebsuhr.Heute(new Rechner(Utc(jetzt), zone)).ToString("O", CultureInfo.InvariantCulture)));
        }
        Assert.Equal(tag, Betriebsuhr.Tag(Utc(jetzt).ToOffset(TimeSpan.FromHours(-5))).ToString("O", CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("2000003/2", "2000003", 2)]
    [InlineData("2000003", "2000003", null)]
    [InlineData("2000003/", "2000003/", null)]
    [InlineData("2000003/0", "2000003/0", null)]
    [InlineData("/2", "/2", null)]
    [InlineData("A/B/3", "A/B", 3)]
    public void Belegnummer_trennt_die_Version(string eingabe, string nummer, int? version) => Assert.Equal((nummer, version), Belegnummer.Teile(eingabe));

    [Theory]
    [InlineData("12", 12)]
    [InlineData("0", null)]
    [InlineData("-3", null)]
    [InlineData("+3", null)]
    [InlineData("99999999999", null)]
    [InlineData("KA01", null)]
    public void Nur_ganze_Zahlen_sind_Zahlennummern(string eingabe, int? zahl) => Assert.Equal(zahl, Belegnummer.AlsZahl(eingabe));
}
