using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Tests;

/// <summary>Fristrechnung in Arbeitszeit: Referenzfälle von Hand (Fenster 7 bis 15 Uhr, 8 Stunden) und Eigenschaften.</summary>
public class ArbeitszeitTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly Arbeitszeitfenster Fenster = Arbeitszeitfenster.Vorgabe;

    /// <summary>Feiertage 2026/27 rund um den Jahreswechsel und Ostern.</summary>
    private static readonly HashSet<DateOnly> Frei = [new(2026, 12, 25), new(2027, 1, 1), new(2027, 3, 26), new(2027, 3, 29)];

    private static bool IstArbeitstag(DateOnly t) => t.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !Frei.Contains(t);

    private static Task<DateOnly> Arbeitstag(DateOnly ab, int tage)
    {
        while (!IstArbeitstag(ab))
        {
            ab = ab.AddDays(1);
        }
        for (; tage > 0; tage--)
        {
            do
            {
                ab = ab.AddDays(1);
            }
            while (!IstArbeitstag(ab));
        }
        return Task.FromResult(ab);
    }

    private static Arbeitszeit Rechnung(Arbeitszeitfenster? fenster = null) => new(fenster ?? Fenster, Berlin, Arbeitstag);

    private static DateTimeOffset Ort(string text)
    {
        var t = DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        return new DateTimeOffset(t, Berlin.GetUtcOffset(t));
    }

    [Theory]
    // Innerhalb eines Tages und genau bis Feierabend (nicht bis zum nächsten Morgen).
    [InlineData("2026-12-22T09:30", 2, "2026-12-22T11:30")]
    [InlineData("2026-12-22T07:00", 8, "2026-12-22T15:00")]
    [InlineData("2026-12-22T13:00", 2, "2026-12-22T15:00")]
    // Vor Beginn und nach Feierabend zählt ab dem nächsten Arbeitsbeginn.
    [InlineData("2026-12-22T05:00", 1, "2026-12-22T08:00")]
    [InlineData("2026-12-22T15:00", 1, "2026-12-23T08:00")]
    [InlineData("2026-12-22T22:15", 8, "2026-12-23T15:00")]
    // Mi 23.12. 14 Uhr + 16 h: 1 h Mi, 8 h Do, Fr 25.12. Feiertag, Sa/So, 7 h Mo → 14 Uhr.
    [InlineData("2026-12-23T14:00", 16, "2026-12-28T14:00")]
    // Samstag: Beginn am Montag.
    [InlineData("2026-12-19T10:00", 3, "2026-12-21T10:00")]
    // Do 24.12. 14 Uhr + 2 h über Feiertag und Wochenende.
    [InlineData("2026-12-24T14:00", 2, "2026-12-28T08:00")]
    // Zeitumstellung So 28.03.2027 (Ostern: Fr und Mo frei): Wanduhr zählt, Do 14 Uhr + 2 h → Di 8 Uhr Sommerzeit.
    [InlineData("2027-03-25T14:00", 2, "2027-03-30T08:00")]
    // Umstellung auf Winterzeit So 25.10.2026: Fr 14 Uhr + 2 h → Mo 8 Uhr.
    [InlineData("2026-10-23T14:00", 2, "2026-10-26T08:00")]
    // Null Stunden: der nächste Augenblick, in dem gearbeitet wird.
    [InlineData("2026-12-22T09:30", 0, "2026-12-22T09:30")]
    [InlineData("2026-12-25T09:30", 0, "2026-12-28T07:00")]
    public async Task Frist_nach_Arbeitsstunden(string ab, int stunden, string erwartet) =>
        Assert.Equal(Ort(erwartet), await Rechnung().NachAsync(Ort(ab), stunden));

    [Fact]
    public async Task Umstellung_mitten_im_Fenster_verschiebt_die_Uhrzeit_nicht()
    {
        // Betrieb ohne Wochenende, Fenster 0 bis 8 Uhr: am 28.03.2027 fehlt die Stunde 2 bis 3, am 25.10.2026 gibt es sie doppelt.
        var immer = new Arbeitszeit(new(new TimeOnly(0, 0), new TimeOnly(8, 0)), Berlin, (t, n) => Task.FromResult(t.AddDays(n)));
        Assert.Equal(Ort("2027-03-28T05:00"), await immer.NachAsync(Ort("2027-03-27T05:00"), 8));
        Assert.Equal(new DateTimeOffset(2027, 3, 28, 3, 0, 0, TimeSpan.Zero), await immer.NachAsync(Ort("2027-03-27T05:00"), 8));
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 4, 0, 0, TimeSpan.Zero), await immer.NachAsync(Ort("2026-10-24T05:00"), 8));
        // Eine Frist, die in die ausgelassene Stunde fiele, gilt ab 3 Uhr Sommerzeit.
        Assert.Equal(new DateTimeOffset(2027, 3, 28, 1, 0, 0, TimeSpan.Zero), await immer.NachAsync(Ort("2027-03-27T02:00"), 8));
    }

    [Fact]
    public async Task Fester_Tag_gilt_bis_Feierabend_auch_wenn_er_frei_ist_Wiedervorlage_am_naechsten_Arbeitstag()
    {
        Assert.Equal(Ort("2026-12-25T15:00"), Rechnung().Ende(new(2026, 12, 25)));
        Assert.Equal(Ort("2026-12-28T07:00"), await Rechnung().BeginnAsync(new(2026, 12, 25)));
        Assert.Equal(new DateOnly(2026, 12, 23), Rechnung().Tag(new DateTimeOffset(2026, 12, 22, 23, 30, 0, TimeSpan.Zero)));
    }

    [Fact]
    public async Task Ohne_Betriebskalender_zaehlen_Montag_bis_Freitag()
    {
        Assert.Equal(new DateOnly(2026, 12, 21), await Arbeitszeit.MontagBisFreitag(new(2026, 12, 19), 0));
        Assert.Equal(new DateOnly(2026, 12, 28), await Arbeitszeit.MontagBisFreitag(new(2026, 12, 24), 2));
    }

    [Theory]
    [InlineData("07:00", "15:00", true)]
    [InlineData("07:00", "08:00", true)]
    [InlineData("07:00", "07:30", false)]
    [InlineData("22:00", "06:00", false)]
    public void Fenster_hat_mindestens_eine_Stunde_am_selben_Tag(string beginn, string ende, bool gut) =>
        Assert.Equal(gut, new Arbeitszeitfenster(TimeOnly.Parse(beginn, null), TimeOnly.Parse(ende, null)).Fehler() is null);

    /// <summary>Unabhängige Gegenrechnung: Arbeitsminuten zwischen zwei Zeitpunkten, Minute für Minute auf der Wanduhr gezählt.</summary>
    private static int Gezaehlt(DateTimeOffset von, DateTimeOffset bis, Arbeitszeitfenster f)
    {
        var (a, b) = (TimeZoneInfo.ConvertTime(von, Berlin).DateTime, TimeZoneInfo.ConvertTime(bis, Berlin).DateTime);
        var anzahl = 0;
        for (var t = a; t < b; t = t.AddMinutes(1))
        {
            var uhr = TimeOnly.FromDateTime(t);
            if (IstArbeitstag(DateOnly.FromDateTime(t)) && uhr >= f.Beginn && uhr < f.Ende)
            {
                anzahl++;
            }
        }
        return anzahl;
    }

    /// <summary>Zeitpunkte aus dem Herbst 2026 bis Frühjahr 2027 (beide Umstellungen, Weihnachten, Ostern), Fenster von 1 bis 12 Stunden.</summary>
    private static Arbitrary<(DateTimeOffset Ab, int Stunden, Arbeitszeitfenster Fenster)> Faelle() => (
        from minute in Gen.Choose(0, 200 * 24 * 60)
        from stunden in Gen.Choose(0, 60)
        from beginn in Gen.Choose(4, 11)
        from dauer in Gen.Choose(1, 12)
        select (new DateTimeOffset(2026, 10, 12, 0, 0, 0, TimeSpan.Zero).AddMinutes(minute), stunden, new Arbeitszeitfenster(new TimeOnly(beginn, 0), new TimeOnly(beginn + dauer, 0)))).ToArbitrary();

    [Property(MaxTest = 300)]
    public Property Zwischen_Beginn_und_Frist_liegen_genau_die_Arbeitsstunden() => Prop.ForAll(Faelle(), x =>
        Gezaehlt(x.Ab, Rechnung(x.Fenster).NachAsync(x.Ab, x.Stunden).Result, x.Fenster) == x.Stunden * 60);

    [Property(MaxTest = 300)]
    public Property Frist_faellt_in_die_Arbeitszeit_eines_Arbeitstags() => Prop.ForAll(Faelle(), x =>
    {
        var frist = TimeZoneInfo.ConvertTime(Rechnung(x.Fenster).NachAsync(x.Ab, x.Stunden).Result, Berlin);
        var uhr = TimeOnly.FromDateTime(frist.DateTime);
        return IstArbeitstag(DateOnly.FromDateTime(frist.DateTime)) && uhr >= x.Fenster.Beginn && uhr <= x.Fenster.Ende && frist >= x.Ab;
    });

    [Property(MaxTest = 300)]
    public Property Spaeter_beginnen_und_laenger_brauchen_ergibt_nie_eine_fruehere_Frist() => Prop.ForAll(Faelle(), Gen.Choose(0, 5000).ToArbitrary(), (x, spaeter) =>
    {
        var r = Rechnung(x.Fenster);
        var frist = r.NachAsync(x.Ab, x.Stunden).Result;
        return r.NachAsync(x.Ab.AddMinutes(spaeter), x.Stunden).Result >= frist && r.NachAsync(x.Ab, x.Stunden + 1).Result > frist;
    });
}
