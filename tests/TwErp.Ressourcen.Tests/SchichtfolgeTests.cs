using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Tests;

/// <summary>Schichten als Zeitfenster auf der Uhr des Betriebs: Daraus rechnet die Fertigung, was zwischen Start und Ende gearbeitet worden ist.</summary>
public class SchichtfolgeTests
{
    private static readonly HashSet<DateOnly> Keine = [];

    private static Schicht S(DayOfWeek tag, string von, string bis, int pause) => new(tag, TimeOnly.Parse(von, null), TimeOnly.Parse(bis, null), pause);

    private static DateTimeOffset Utc(int monat, int tag, int stunde, int minute = 0) => new(2027, monat, tag, stunde, minute, 0, TimeSpan.Zero);

    /// <summary>Montag, 11.01.2027, 6 bis 14:30 Uhr mit 30 min Pause: Die Pause liegt in der Mitte der Arbeitszeit, ab 10 Uhr. In Berlin gilt Winterzeit, eine Stunde vor UTC.</summary>
    [Fact]
    public void Tagschicht_mit_Pause_in_der_Mitte()
    {
        var f = Assert.Single(Schichtfolge.Fenster(new("Früh", [S(DayOfWeek.Monday, "06:00", "14:30", 30)]), new(2027, 1, 11), new(2027, 1, 17), Keine));
        Assert.Equal((Utc(1, 11, 5), Utc(1, 11, 13, 30), Utc(1, 11, 9), 30), (f.Beginn, f.Ende, f.PauseBeginn, f.PauseMinuten));
    }

    [Fact]
    public void Feiertag_ohne_Schicht_und_Nachtschicht_in_den_naechsten_Tag()
    {
        Schichtmodell nacht = new("Nacht", [S(DayOfWeek.Monday, "22:00", "06:00", 0), S(DayOfWeek.Tuesday, "22:00", "06:00", 0)]);
        var f = Assert.Single(Schichtfolge.Fenster(nacht, new(2027, 1, 11), new(2027, 1, 12), new HashSet<DateOnly> { new(2027, 1, 12) }));
        Assert.Equal((Utc(1, 11, 21), Utc(1, 12, 5)), (f.Beginn, f.Ende));
        Assert.Null(f.PauseBeginn);
    }

    /// <summary>In der Nacht zum 28.03.2027 fehlt eine Stunde: 22 bis 6 Uhr sind sieben Stunden.</summary>
    [Fact]
    public void Umstellung_auf_Sommerzeit_kuerzt_die_Nachtschicht()
    {
        var f = Assert.Single(Schichtfolge.Fenster(new("Nacht", [S(DayOfWeek.Saturday, "22:00", "06:00", 0)]), new(2027, 3, 27), new(2027, 3, 28), Keine));
        Assert.Equal(TimeSpan.FromHours(7), f.Ende - f.Beginn);
    }
}
