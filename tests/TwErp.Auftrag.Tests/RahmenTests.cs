using System.Globalization;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Auftrag.Domain;

namespace TwErp.Auftrag.Tests;

/// <summary>Rahmen und Abruf; Beispiel 13 aus Konzept Auftrag, Abschnitt 14: 1.200 Stück, 850 abgerufen, Rest 350, Abruf 400.</summary>
public sealed class RahmenTests
{
    private static readonly DateOnly Von = new(2027, 1, 1);
    private static readonly DateOnly Bis = new(2027, 12, 31);
    private static readonly DateOnly Mai = new(2027, 5, 3);
    private static readonly Rahmenmenge Beispiel = new(1200m, 850m);

    private static IReadOnlyList<Abrufanlass> Anlaesse(decimal menge, decimal bisher = 0m, decimal? mindestens = null, DateOnly? eingang = null, Rahmenmenge? rahmen = null, bool eingangNeu = true) =>
        Rahmenregel.Anlaesse(rahmen ?? Beispiel, menge, bisher, mindestens, eingang ?? Mai, Von, Bis, eingangNeu);

    [Fact]
    public void Beispiel_13_Abruf_ueber_den_Rest_fragt()
    {
        Assert.Equal(350m, Beispiel.Rest);
        Assert.Equal(50m, Rahmenregel.Ueber(Beispiel, 400m));
        Assert.Equal([Abrufanlass.UeberRest], Anlaesse(400m));
        Assert.Equal("50 Stück mehr, als im Rahmen übrig sind (noch 350 von 1.200).", Rahmenregel.Text(Abrufanlass.UeberRest, Beispiel, 400m, null, Von, Bis, "Stück"));
        Assert.Empty(Anlaesse(350m));
    }

    /// <summary>Wer schon über dem Rest liegt und kürzt, wird nicht noch einmal gefragt; wer weiter erhöht, schon.</summary>
    [Theory]
    [InlineData(400, 380, false)]
    [InlineData(400, 400, false)]
    [InlineData(400, 401, true)]
    [InlineData(300, 350, false)]
    [InlineData(300, 351, true)]
    public void Gefragt_wird_nur_wenn_die_Ueberschreitung_waechst(int bisher, int neu, bool fragt) =>
        Assert.Equal(fragt, Anlaesse(neu, bisher).Contains(Abrufanlass.UeberRest));

    [Theory]
    [InlineData("2026-12-31", true)]
    [InlineData("2027-01-01", false)]
    [InlineData("2027-12-31", false)]
    [InlineData("2028-01-01", true)]
    public void Ausserhalb_der_Laufzeit_fragt(string eingang, bool fragt)
    {
        var tag = DateOnly.Parse(eingang, CultureInfo.InvariantCulture);
        Assert.Equal(fragt, Anlaesse(100m, eingang: tag).Contains(Abrufanlass.AusserhalbLaufzeit));
        Assert.Empty(Anlaesse(100m, eingang: tag, eingangNeu: false));
    }

    /// <summary>Mindestens 200 je Abruf. Der letzte Rest darf kleiner sein.</summary>
    [Theory]
    [InlineData(199, 850, true)]
    [InlineData(200, 850, false)]
    [InlineData(150, 1050, false)]
    [InlineData(149, 1050, true)]
    public void Mindestabrufmenge_gilt_nicht_fuer_den_ganzen_Rest(int menge, int abgerufen, bool fragt) =>
        Assert.Equal(fragt, Anlaesse(menge, mindestens: 200m, rahmen: new(1200m, abgerufen)).Contains(Abrufanlass.UnterMindestmenge));

    [Theory]
    [InlineData(Auftragsstatus.Erfasst, 1200, "2027-05-03", Rahmenstatus.Erfasst)]
    [InlineData(Auftragsstatus.Bestaetigt, 350, "2027-12-31", Rahmenstatus.Bestaetigt)]
    [InlineData(Auftragsstatus.Bestaetigt, 350, "2028-01-01", Rahmenstatus.Abgelaufen)]
    [InlineData(Auftragsstatus.Bestaetigt, 0, "2027-05-03", Rahmenstatus.Ausgeschoepft)]
    [InlineData(Auftragsstatus.Bestaetigt, 0, "2028-01-01", Rahmenstatus.Ausgeschoepft)]
    [InlineData(Auftragsstatus.Bestaetigt, -50, "2027-05-03", Rahmenstatus.Ausgeschoepft)]
    [InlineData(Auftragsstatus.Storniert, 350, "2027-05-03", Rahmenstatus.Storniert)]
    public void Status_folgt_aus_Rest_und_Laufzeit(Auftragsstatus kopf, int rest, string heute, Rahmenstatus erwartet) =>
        Assert.Equal(erwartet, Rahmenregel.Status(kopf, [rest], Bis, DateOnly.Parse(heute, CultureInfo.InvariantCulture)));

    [Fact]
    public void Ausgeschoepft_erst_wenn_keine_Position_mehr_Rest_hat() =>
        Assert.Equal(Rahmenstatus.Bestaetigt, Rahmenregel.Status(Auftragsstatus.Bestaetigt, [0m, 1m], Bis, Mai));

    [Theory]
    [InlineData("2027-11-30", false)] // 31 Tage vorher
    [InlineData("2027-12-01", true)]
    [InlineData("2028-01-30", true)]
    [InlineData("2028-01-31", false)] // 31 Tage danach
    public void Laeuft_aus_30_Tage_vor_und_nach_dem_Ende(string heute, bool faellig)
    {
        var tag = DateOnly.Parse(heute, CultureInfo.InvariantCulture);
        Assert.Equal(faellig, Rahmenregel.LaeuftAus(Rahmenregel.Status(Auftragsstatus.Bestaetigt, [350m], Bis, tag), Bis, tag));
        Assert.False(Rahmenregel.LaeuftAus(Rahmenstatus.Ausgeschoepft, Bis, tag));
        Assert.False(Rahmenregel.LaeuftAus(Rahmenstatus.Erfasst, Bis, tag));
    }

    [Fact]
    public void Laufzeit_und_Vorschlaege()
    {
        Assert.Equal(Bis, Rahmenregel.Vorschlag(Von));
        Assert.Equal(new DateOnly(2028, 12, 31), Rahmenregel.Verlaengert(Bis, Mai));
        // Abgelaufen am 31.12.2027, verlängert am 01.03.2028: ein Jahr ab heute.
        Assert.Equal(new DateOnly(2029, 2, 28), Rahmenregel.Verlaengert(Bis, new(2028, 3, 1)));
        Assert.Null(Rahmenregel.Laufzeitfehler(Von, Von));
        Assert.Equal("Das Ende liegt vor dem Beginn.", Rahmenregel.Laufzeitfehler(Von, Von.AddDays(-1)));
        Assert.Equal("Bitte Beginn und Ende der Laufzeit angeben.", Rahmenregel.Laufzeitfehler(Von, null));
        Assert.Equal("Höchstens fünf Jahre.", Rahmenregel.Laufzeitfehler(Von, new(2033, 1, 1)));
    }

    [Theory]
    [InlineData(10, "AB-7", 200, 10, "ab 7", 300, true)] // dieselbe Abrufnummer, andere Schreibweise
    [InlineData(10, "AB-7", 200, 10, "AB-8", 200, false)]
    [InlineData(10, "AB-7", 200, 20, "AB-7", 200, false)] // ein Abruf über zwei Positionen des Rahmens
    [InlineData(10, null, 200, 10, null, 200, true)]
    [InlineData(10, null, 200, 10, null, 250, false)]
    [InlineData(10, null, 200, 10, "AB-7", 200, false)]
    public void Doppelt_ist_nur_derselbe_Abruf(int position, string? nummer, int menge, int anderePosition, string? andereNummer, int andereMenge, bool doppelt) =>
        Assert.Equal(doppelt, Rahmenregel.Doppelt(position, nummer, menge, Mai, anderePosition, andereNummer, andereMenge, Mai));

    [Fact]
    public void Ohne_Abrufnummer_unterscheidet_der_Wunschtermin() => Assert.False(Rahmenregel.Doppelt(10, null, 200m, Mai, 10, null, 200m, Mai.AddDays(7)));

    /// <summary>Beliebige Folge aus Abrufen, Änderungen und Stornos: Mehr als vereinbart ist nur abgerufen, wenn dabei ein Grund verlangt wurde.</summary>
    [Property]
    public Property Rest_wird_nie_unbemerkt_negativ(PositiveInt rahmen, (byte Welcher, NonNegativeInt Menge)[] schritte)
    {
        var abrufe = new decimal[4];
        var gefragt = false;
        foreach (var (welcher, menge) in schritte)
        {
            var i = welcher % abrufe.Length;
            var stand = new Rahmenmenge(rahmen.Get, abrufe.Sum() - abrufe[i]);
            gefragt |= Rahmenregel.Anlaesse(stand, menge.Get, abrufe[i], null, Mai, Von, Bis).Contains(Abrufanlass.UeberRest);
            abrufe[i] = menge.Get;
        }
        return (abrufe.Sum() <= rahmen.Get || gefragt).ToProperty();
    }

    /// <summary>Storno und Kürzung fragen nie nach dem Rest und geben genau die Menge zurück.</summary>
    [Property]
    public Property Kuerzen_gibt_die_Menge_zurueck(PositiveInt rahmen, NonNegativeInt andere, PositiveInt menge, NonNegativeInt weniger)
    {
        var neu = Math.Max(0, menge.Get - weniger.Get);
        var stand = new Rahmenmenge(rahmen.Get, andere.Get);
        return (!Rahmenregel.Anlaesse(stand, neu, menge.Get, null, Mai, Von, Bis).Contains(Abrufanlass.UeberRest)
            && stand.Rest - neu - (stand.Rest - menge.Get) == menge.Get - neu).ToProperty();
    }
}
