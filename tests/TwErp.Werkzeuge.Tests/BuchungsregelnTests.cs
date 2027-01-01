using System.Globalization;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Tests;

/// <summary>Was jede Buchung am Bestand ändert, was sie verbraucht und was sie ablehnt.</summary>
public sealed class BuchungsregelnTests
{
    /// <summary>Der Dienst läuft auch auf Rechnern mit anderer Sprache; die Meldung bleibt deutsch.</summary>
    [Fact]
    public void Grenze_steht_mit_deutschem_Tausenderpunkt_da()
    {
        var vorher = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            Assert.Equal("Eine ganze Zahl von 1 bis 100.000.", Buchungsregeln.Bewegung(Buchungsart.Zugang, 0, null, null).Fehler);
        }
        finally
        {
            CultureInfo.CurrentCulture = vorher;
        }
    }

    private static readonly Guid A = new("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = new("00000000-0000-0000-0000-00000000000b");

    private static Bestandsplatz? P(string? text) => text is null ? null : new(text[0] == 'A' ? A : B, Enum.Parse<Bestandszustand>(text[2..]));

    /// <summary>Spalten: Änderung am neuen Bestand, Verbrauch, wohin es wirklich geht.</summary>
    [Theory]
    [InlineData(Buchungsart.Zugang, 5, null, "A Neu", 5, 0, "A Neu")]
    [InlineData(Buchungsart.Zugang, 5, null, "A Gebraucht", 0, 0, "A Gebraucht")]
    [InlineData(Buchungsart.Entnahme, 2, "A Neu", null, -2, 2, null)]
    [InlineData(Buchungsart.Entnahme, 2, "A Gebraucht", null, 0, 0, null)]
    [InlineData(Buchungsart.Rueckgabe, 1, null, "A Neu", 1, -1, "A Neu")]
    [InlineData(Buchungsart.Rueckgabe, 1, null, "A ZumSchleifen", 0, 0, "A ZumSchleifen")]
    [InlineData(Buchungsart.Umlagerung, 3, "A Neu", "B Neu", 0, 0, "B Neu")]
    [InlineData(Buchungsart.Umlagerung, 3, "A Neu", "A Gebraucht", -3, 3, "A Gebraucht")]
    [InlineData(Buchungsart.Bruch, 1, "A Neu", null, -1, 1, "A Schrott")]
    [InlineData(Buchungsart.Bruch, 1, null, null, 0, 0, null)]
    [InlineData(Buchungsart.Verschleiss, 1, "A Gebraucht", null, 0, 0, "A Schrott")]
    [InlineData(Buchungsart.Schliff, 4, "A ZumSchleifen", null, 0, 0, "A BeimSchleifer")]
    [InlineData(Buchungsart.Schliff, 4, "A BeimSchleifer", "B Gebraucht", 0, 0, "B Gebraucht")]
    public void Wirkung(Buchungsart art, int menge, string? von, string? nach, int neu, int verbrauch, string? ziel)
    {
        var (b, _, fehler) = Buchungsregeln.Bewegung(art, menge, P(von), P(nach));
        Assert.Null(fehler);
        Assert.Equal((neu, verbrauch, menge), (b!.Neu, Buchungsregeln.Verbrauch(art, b), b.Menge));
        Assert.Equal((P(von), P(ziel)), (b.Von, b.Nach));
        // Zurückgenommen steht der Bestand wie davor.
        Assert.Equal((-neu, P(ziel), P(von)), (b.Umgekehrt.Neu, b.Umgekehrt.Von, b.Umgekehrt.Nach));
    }

    [Theory]
    [InlineData(7, 10, 3, true)]
    [InlineData(10, 7, 3, false)]
    [InlineData(10, 0, 10, false)]
    public void Korrektur_setzt_auf_die_gezaehlte_Menge(int da, int gezaehlt, int menge, bool mehr)
    {
        var (b, _, _) = Buchungsregeln.Bewegung(Buchungsart.Korrektur, gezaehlt, null, P("A Neu"), da);
        Assert.Equal((menge, mehr ? menge : -menge, 0), (b!.Menge, b.Neu, Buchungsregeln.Verbrauch(Buchungsart.Korrektur, b)));
    }

    [Theory]
    [InlineData(Buchungsart.Zugang, 0, null, "A Neu", "menge")]
    [InlineData(Buchungsart.Zugang, 100_001, null, "A Neu", "menge")]
    [InlineData(Buchungsart.Zugang, 1, null, null, "nachLagerort")]
    [InlineData(Buchungsart.Zugang, 1, null, "A Schrott", "nachZustand")]
    [InlineData(Buchungsart.Entnahme, 1, null, null, "vonLagerort")]
    [InlineData(Buchungsart.Entnahme, 1, "A BeimSchleifer", null, "vonZustand")]
    [InlineData(Buchungsart.Umlagerung, 1, "A Neu", "A Neu", "nachLagerort")]
    [InlineData(Buchungsart.Umlagerung, 1, "A Gebraucht", "A Neu", "nachZustand")]
    [InlineData(Buchungsart.Umlagerung, 1, "A Gebraucht", "A BeimSchleifer", "nachZustand")]
    [InlineData(Buchungsart.Bruch, 1, "A Schrott", null, "vonZustand")]
    [InlineData(Buchungsart.Schliff, 1, "A Neu", null, "vonZustand")]
    [InlineData(Buchungsart.Schliff, 1, "A BeimSchleifer", "A Neu", "nachZustand")]
    [InlineData(Buchungsart.Korrektur, -1, null, "A Neu", "menge")]
    [InlineData(Buchungsart.Korrektur, 0, null, "A Neu", "menge")]
    public void Abgelehnt_mit_Feld(Buchungsart art, int menge, string? von, string? nach, string feld)
    {
        var (b, wo, fehler) = Buchungsregeln.Bewegung(art, menge, P(von), P(nach));
        Assert.Null(b);
        Assert.Equal(feld, wo);
        Assert.NotEmpty(fehler!);
    }
}
