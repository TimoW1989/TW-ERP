using TwErp.Kernel.Modules;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Tests;

/// <summary>Wer an einer Rückfrage wann was darf, was eine Antwort braucht und wie Texte für die Aufgabenliste gekürzt werden.</summary>
public class RueckfragenregelnTests
{
    private static readonly DateOnly Heute = new(2027, 3, 10);

    private static readonly Rueckfrageart Termin = new()
    {
        Datumsfeld = "Wunschtermin",
        Optionen = [new("zugesagt", "Zugesagt") { MitDatum = true }, new("gegenvorschlag", "Gegenvorschlag") { MitDatum = true, AndererTag = true }, new("abgelehnt", "Abgelehnt") { BrauchtText = true }],
    };

    private static readonly Rueckfrageseite Absender = new(true, false);
    private static readonly Rueckfrageseite Empfaenger = new(false, true);

    /// <summary>Die ganze Tafel von Hand: je Stand, was Empfänger und Absender tun können.</summary>
    [Theory]
    [InlineData(Rueckfragestatus.Offen, "Uebernehmen Nachfragen Antworten", "Zurueckziehen")]
    [InlineData(Rueckfragestatus.Nachgefragt, "Antworten", "Ergaenzen Zurueckziehen")]
    [InlineData(Rueckfragestatus.Beantwortet, "", "Nachfragen")]
    [InlineData(Rueckfragestatus.Zurueckgezogen, "", "")]
    [InlineData(Rueckfragestatus.Hinfaellig, "", "")]
    public void Je_Stand_geht_genau_das(Rueckfragestatus status, string empfaenger, string absender)
    {
        string Was(Rueckfrageseite seite) => string.Join(' ', Enum.GetValues<Rueckfrageaktion>().Where(a => Rueckfragenregeln.Geht(a, status, seite, entschieden: false)));
        Assert.Equal((empfaenger, absender), (Was(Empfaenger), Was(Absender)));
        Assert.Equal("", Was(new(false, false)));
    }

    [Fact]
    public void Eine_Entscheidung_laesst_sich_nicht_wieder_oeffnen()
    {
        Assert.True(Rueckfragenregeln.Geht(Rueckfrageaktion.Nachfragen, Rueckfragestatus.Beantwortet, Absender, entschieden: false));
        Assert.False(Rueckfragenregeln.Geht(Rueckfrageaktion.Nachfragen, Rueckfragestatus.Beantwortet, Absender, entschieden: true));
    }

    [Theory]
    [InlineData(null, null, null, "option")]
    [InlineData("vielleicht", null, null, "option")]
    [InlineData("zugesagt", null, null, "datum")]
    [InlineData("zugesagt", "2027-03-09", null, "datum")]
    [InlineData("zugesagt", "2030-03-11", null, "datum")]
    [InlineData("zugesagt", "2027-03-10", null, "")]
    [InlineData("abgelehnt", null, null, "text")]
    [InlineData("abgelehnt", null, "  ", "text")]
    [InlineData("abgelehnt", null, "Presse ist belegt", "")]
    public void Entscheidung_braucht_Option_Tag_oder_Grund(string? option, string? datum, string? text, string felder) =>
        Assert.Equal(felder, string.Join(' ', Rueckfragenregeln.Antwortfehler(Termin, option, datum is null ? null : DateOnly.Parse(datum, System.Globalization.CultureInfo.InvariantCulture), text, Heute).Keys));

    [Theory]
    [InlineData("gegenvorschlag", "2027-03-15", "datum")]
    [InlineData("gegenvorschlag", "2027-03-16", "")]
    [InlineData("zugesagt", "2027-03-15", "")]
    public void Gegenvorschlag_nennt_einen_anderen_Tag_als_die_Frage(string option, string datum, string felder)
    {
        var gefragt = new DateOnly(2027, 3, 15);
        Assert.Equal(felder, string.Join(' ', Rueckfragenregeln.Antwortfehler(Termin, option, DateOnly.Parse(datum, System.Globalization.CultureInfo.InvariantCulture), null, Heute, gefragt).Keys));
    }

    [Fact]
    public void Ohne_Optionen_braucht_es_nur_einen_Text()
    {
        Assert.Equal(["text"], Rueckfragenregeln.Antwortfehler(new(), null, null, " ", Heute).Keys);
        Assert.Empty(Rueckfragenregeln.Antwortfehler(new(), null, null, "Maß ist 12,5", Heute));
        Assert.Equal(["option"], Rueckfragenregeln.Antwortfehler(new(), "zugesagt", null, "x", Heute).Keys);
        Assert.Equal(["text"], Rueckfragenregeln.Antwortfehler(new(), null, null, new string('x', 2001), Heute).Keys);
        Assert.Empty(Rueckfragenregeln.Antwortfehler(new(), null, null, new string('x', 2000), Heute));
        Assert.Equal(["text"], Rueckfragenregeln.Antwortfehler(new(), null, null, "12\0mm", Heute).Keys);
    }

    [Fact]
    public void Kurz_bricht_an_der_Wortgrenze_und_bleibt_eine_Zeile()
    {
        Assert.Equal("Passt das Maß?", Rueckfragenregeln.Kurz("  Passt\r\n das   Maß? ", 20));
        Assert.Equal("Passt das …", Rueckfragenregeln.Kurz("Passt das Maß an der Nut?", 14));
        Assert.Equal("aaaaaaaa …", Rueckfragenregeln.Kurz(new string('a', 30), 10));
    }
}
