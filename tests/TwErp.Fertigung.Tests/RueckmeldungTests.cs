using FsCheck.Xunit;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Mengen;

namespace TwErp.Fertigung.Tests;

/// <summary>Welche Meldung ein Arbeitsgang annimmt, und was dabei immer gilt.</summary>
public sealed class RueckmeldungTests
{
    private static readonly DateTimeOffset Seit = new(2027, 3, 10, 7, 0, 0, TimeSpan.Zero);
    private static readonly Gangstand Offen = new(Gangstatus.Offen, null, null, Mengenstand.Leer, 105, true, false, false);
    private static readonly Gangstand Ruestet = Offen with { Status = Gangstatus.Laeuft, Phase = Zeitphase.Ruesten, LaeuftSeit = Seit };

    private static Meldung Fertig(int gut, params Mengenzeile[] mehr) => new(Meldungsart.Fertig, [new(Mengentopf.Gut, gut), .. mehr]);

    [Fact]
    public void Start_beginnt_mit_dem_Ruesten_und_ohne_Ruestzeit_mit_dem_Fertigen()
    {
        Assert.Equal(Zeitphase.Ruesten, Rueckmelderegel.Pruefe(Offen, new(Meldungsart.Start, [])).Buchung!.NeuePhase);
        Assert.Equal(Zeitphase.Fertigen, Rueckmelderegel.Pruefe(Offen with { Ruesten = false }, new(Meldungsart.Start, [])).Buchung!.NeuePhase);
        Assert.Equal(Zeitphase.Fertigen, Rueckmelderegel.Pruefe(Offen with { Geruestet = true, Status = Gangstatus.Unterbrochen }, new(Meldungsart.Start, [])).Buchung!.NeuePhase);
    }

    [Fact]
    public void Ruesten_fertig_trennt_die_Phasen()
    {
        var b = Rueckmelderegel.Pruefe(Ruestet, new(Meldungsart.RuestenFertig, [])).Buchung!;
        Assert.Equal((Zeitphase.Ruesten, Seit, Zeitphase.Fertigen, true), (b.Phase!.Value, b.ZeitVon!.Value, b.NeuePhase!.Value, b.Geruestet));
    }

    [Fact]
    public void Fertig_ohne_Ende_des_Ruestens_zaehlt_ungetrennt()
    {
        var b = Rueckmelderegel.Pruefe(Ruestet, Fertig(105)).Buchung!;
        Assert.Equal((Gangstatus.Fertig, Zeitphase.Ungetrennt, 105), (b.Status, b.Phase!.Value, b.Gebucht.Gut));
        Assert.Null(b.NeuePhase);
    }

    [Fact]
    public void Ausschuss_braucht_je_Zeile_einen_Grund()
    {
        var (b, fehler) = Rueckmelderegel.Pruefe(Ruestet, Fertig(100, new(Mengentopf.Ausschuss, 3, "MASS"), new(Mengentopf.Klaerung, 2)));
        Assert.Null(b);
        Assert.Equal(["zeilen[2].grund"], fehler.Keys);
        Assert.Equal(new Mengenstand(100, 3, 0, 2), Rueckmelderegel.Pruefe(Ruestet, Fertig(100, new(Mengentopf.Ausschuss, 1, "MASS"), new(Mengentopf.Ausschuss, 2, "MATERIAL"), new(Mengentopf.Klaerung, 2, "PRUEFUNG"))).Buchung!.Gebucht);
    }

    [Fact]
    public void Mehr_als_der_Eingang_nur_mit_Grund()
    {
        Assert.Contains("105", Rueckmelderegel.Pruefe(Ruestet, Fertig(106)).Fehler["mehrgrund"], StringComparison.Ordinal);
        Assert.NotNull(Rueckmelderegel.Pruefe(Ruestet, Fertig(106) with { Mehrgrund = "Stange ausgenutzt" }).Buchung);
    }

    [Fact]
    public void Ohne_Start_nur_wo_es_eingestellt_ist()
    {
        Assert.Equal("Bitte erst starten.", Rueckmelderegel.Pruefe(Offen, Fertig(105)).Fehler[Rueckmelderegel.Vorgang]);
        var b = Rueckmelderegel.Pruefe(Offen with { NurFertig = true }, Fertig(105) with { DauerMin = 60m }).Buchung!;
        Assert.Equal((Gangstatus.Fertig, Zeitphase.Ungetrennt), (b.Status, b.Phase!.Value));
        Assert.Contains("dauerMin", Rueckmelderegel.Pruefe(Ruestet, Fertig(105) with { DauerMin = 60m }).Fehler.Keys);
    }

    [Theory]
    [InlineData(Gangstatus.Fertig)]
    [InlineData(Gangstatus.Entfallen)]
    public void Fertige_und_entfallene_nehmen_nichts_mehr_an(Gangstatus status) =>
        Assert.All(Enum.GetValues<Meldungsart>(), a => Assert.Null(Rueckmelderegel.Pruefe(Ruestet with { Status = status }, new(a, [new(Mengentopf.Gut, 1)], "G")).Buchung));

    [Fact]
    public void Status_folgt_den_Arbeitsgaengen()
    {
        static Fertigungsstatus S(Fertigungsstatus bisher, params Gangstatus[] g) => Fertigungsregeln.Status(bisher, g);
        Assert.Equal(Fertigungsstatus.Freigegeben, S(Fertigungsstatus.InArbeit, Gangstatus.Offen, Gangstatus.Offen));
        Assert.Equal(Fertigungsstatus.InArbeit, S(Fertigungsstatus.Freigegeben, Gangstatus.Fertig, Gangstatus.Offen));
        Assert.Equal(Fertigungsstatus.Fertig, S(Fertigungsstatus.InArbeit, Gangstatus.Fertig, Gangstatus.Fertig, Gangstatus.Entfallen));
        Assert.Equal(Fertigungsstatus.Angelegt, S(Fertigungsstatus.Angelegt, Gangstatus.Fertig));
        Assert.Equal(Fertigungsstatus.Abgeschlossen, S(Fertigungsstatus.Abgeschlossen, Gangstatus.Offen));
    }

    [Fact]
    public void Eingefuegte_Arbeitsgaenge_aendern_keine_vergebene_Nummer()
    {
        Assert.Equal("0015", Fertigungsregeln.Gangnummer("0010", "0020"));
        Assert.Equal("0005", Fertigungsregeln.Gangnummer(null, "0010"));
        Assert.Equal("0030", Fertigungsregeln.Gangnummer("0025", null));
        Assert.Null(Fertigungsregeln.Gangnummer("0010", "0011"));
    }

    [Property]
    public bool Ohne_Mehrgrund_nie_mehr_als_der_Eingang(ushort eingang, ushort schon, ushort gut, ushort ausschuss)
    {
        var g = Ruestet with { Eingang = eingang, Mengen = new(Math.Min(schon, eingang), 0, 0, 0) };
        var b = Rueckmelderegel.Pruefe(g, Fertig(gut, new Mengenzeile(Mengentopf.Ausschuss, ausschuss, "MASS"))).Buchung;
        return b is null || g.Mengen.Plus(b.Gebucht).Summe <= eingang;
    }

    [Property]
    public bool Gegenbuchung_hebt_die_Meldung_auf(ushort gut, ushort ausschuss, ushort nacharbeit, ushort klaerung)
    {
        var m = new Mengenstand(gut, ausschuss, nacharbeit, klaerung);
        return m.Plus(m.Gegen()) == Mengenstand.Leer;
    }

    [Property]
    public bool Umlage_ergibt_genau_die_gemessene_Zeit(ushort minuten, byte a, byte b, byte c)
    {
        if (a + b + c == 0)
        {
            return true;
        }
        var anteile = Zeitrechnung.Umlage(minuten, [a, b, c]);
        return anteile.Sum() == minuten && anteile.All(x => x >= 0m);
    }

    [Property]
    public bool Sollzeit_steigt_nie_bei_kleinerer_Menge(ushort menge, byte weniger, byte je, byte ruesten, byte stueck) =>
        Zeitrechnung.Soll(ruesten, stueck / 10m, Math.Max(0, menge - weniger), je + 1) <= Zeitrechnung.Soll(ruesten, stueck / 10m, menge, je + 1);

    [Property]
    public bool Zwei_Teillose_brauchen_nie_weniger_Aufspannungen(ushort a, ushort b, byte je) =>
        Losrechnung.Aufgerundet(a, je + 1) + Losrechnung.Aufgerundet(b, je + 1) >= Losrechnung.Aufgerundet(a + b, je + 1);

    [Property]
    public bool Istzeit_ist_nie_laenger_als_die_Uhr(ushort start, ushort dauer, byte pause)
    {
        var tag = new DateTimeOffset(2027, 3, 8, 0, 0, 0, TimeSpan.Zero);
        Arbeitsfenster[] woche = [.. Enumerable.Range(0, 60).Select(i => new Arbeitsfenster(tag.AddDays(i).AddHours(6), tag.AddDays(i).AddHours(14), tag.AddDays(i).AddHours(9), tag.AddDays(i).AddHours(9).AddMinutes(pause)))];
        var von = tag.AddMinutes(start % 20_000);
        var ist = Zeitrechnung.Ist(von, von.AddMinutes(dauer), woche);
        return ist >= 0m && ist <= dauer;
    }
}
