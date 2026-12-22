using TwErp.Dms.Contracts;
using TwErp.Dms.Domain;
using TwErp.Kernel.Objekte;

namespace TwErp.Dms.Tests;

/// <summary>Neues Dokument, neue Version oder schon da; Festschreibung am freigegebenen Index; Entfernen nur mit Grund.</summary>
public class AblageregelnTests
{
    private static readonly Objektbezug Objekt = new("m", "o", "1");
    private static readonly Objektrechte Offen = new("Artikel 1, Index A", true, true, null, false);
    private static readonly Objektrechte Fest = Offen with { Festgeschrieben = "Index A ist freigegeben" };
    private static readonly Objektrechte FestMitRecht = Fest with { FestesAendern = true };
    private static readonly Bestand Zeichnung = new(Guid.NewGuid(), "Teil.pdf", Dokumentart.Zeichnung, 1, 1, "aa");
    private static readonly Bestand Mail = new(Guid.NewGuid(), "Anfrage.eml", Dokumentart.EMail, 3, 1, "cc");

    private static Entscheidung Entscheide(Objektrechte rechte, string name, string? sha, string? grund = null, Guid? dokument = null, int? stand = null, Dokumentart? art = null, int max = 10, params Bestand[] bestand) =>
        Ablageregeln.Entscheide(new(Objekt, name, art, dokument, stand, grund), name, sha, rechte, bestand, max);

    [Fact]
    public void Neu_gleicher_Name_wird_Version_gleicher_Inhalt_bleibt()
    {
        Assert.Equal((Ablagebefund.Angelegt, Dokumentart.Zeichnung), (Entscheide(Offen, "Teil.pdf", "aa").Befund, Entscheide(Offen, "Teil.pdf", "aa").Art));
        Assert.Equal((Ablagebefund.NeueVersion, Zeichnung.Id), Kurz(Entscheide(Offen, "TEIL.PDF", "bb", bestand: Zeichnung)));
        Assert.Equal((Ablagebefund.Vorhanden, Zeichnung.Id), Kurz(Entscheide(Offen, "anders.pdf", "aa", bestand: Zeichnung)));
        Assert.Equal(Dokumentart.Zeugnis, Entscheide(Offen, "x.pdf", "bb", art: Dokumentart.Zeugnis).Art);
    }

    private static (Ablagebefund, Guid?) Kurz(Entscheidung e) => (e.Befund, e.Dokument);

    [Fact]
    public void Version_eines_bestimmten_Dokuments_mit_Konflikterkennung()
    {
        Assert.Equal((Ablagebefund.NeueVersion, Zeichnung.Id), Kurz(Entscheide(Offen, "Neu.pdf", "bb", dokument: Zeichnung.Id, stand: 1, bestand: Zeichnung)));
        Assert.Equal(Ablagebefund.Konflikt, Entscheide(Offen, "Neu.pdf", "bb", dokument: Zeichnung.Id, stand: 0, bestand: Zeichnung).Befund);
        Assert.Equal(Ablagebefund.Konflikt, Entscheide(Offen, "anfrage.EML", "bb", dokument: Zeichnung.Id, stand: 1, bestand: [Zeichnung, Mail]).Befund);
        Assert.Equal(Ablagebefund.NichtGefunden, Entscheide(Offen, "Neu.pdf", "bb", dokument: Guid.NewGuid(), bestand: Zeichnung).Befund);
    }

    [Fact]
    public void Freigegebener_Index_Zeichnung_nicht_still_austauschbar()
    {
        // Nachreichen der ersten Zeichnung und alles, was das Teil nicht beschreibt, geht ohne Begründung.
        Assert.Equal(Ablagebefund.Angelegt, Entscheide(Fest, "Teil.pdf", "aa").Befund);
        Assert.Equal(Ablagebefund.Angelegt, Entscheide(Fest, "Teil.stp", "bb", bestand: Zeichnung).Befund);
        Assert.Equal(Ablagebefund.NeueVersion, Entscheide(Fest, "Anfrage.eml", "dd", bestand: Mail).Befund);

        // Ersetzen und eine zweite Zeichnung daneben nicht.
        foreach (var name in new[] { "Teil.pdf", "Teil2.pdf" })
        {
            Assert.Equal(Ablagebefund.KeinRecht, Entscheide(Fest, name, "bb", grund: "Scan unleserlich", bestand: Zeichnung).Befund);
            var ohne = Entscheide(FestMitRecht, name, "bb", bestand: Zeichnung);
            Assert.Equal((Ablagebefund.Ungueltig, "grund"), (ohne.Befund, ohne.Feld));
            Assert.Contains(Entscheide(FestMitRecht, name, "bb", grund: "Scan unleserlich", bestand: Zeichnung).Befund, new[] { Ablagebefund.NeueVersion, Ablagebefund.Angelegt });
        }
        // Dieselbe Datei noch einmal ist kein Austausch.
        Assert.Equal(Ablagebefund.Vorhanden, Entscheide(Fest, "Teil.pdf", "aa", bestand: Zeichnung).Befund);
    }

    [Fact]
    public void Umwidmen_umgeht_die_Festschreibung_nicht()
    {
        Assert.Equal(Ablagebefund.KeinRecht, Ablageregeln.PruefeArt(Zeichnung, Dokumentart.Sonstiges, "x", Fest, [Zeichnung])!.Befund);
        Assert.Equal("grund", Ablageregeln.PruefeArt(Zeichnung, Dokumentart.Sonstiges, null, FestMitRecht, [Zeichnung])!.Feld);
        Assert.Null(Ablageregeln.PruefeArt(Zeichnung, Dokumentart.Sonstiges, "war ein Foto", FestMitRecht, [Zeichnung]));
        Assert.Equal(Ablagebefund.KeinRecht, Ablageregeln.PruefeArt(Mail, Dokumentart.Zeichnung, "x", Fest, [Zeichnung, Mail])!.Befund);
        Assert.Null(Ablageregeln.PruefeArt(Mail, Dokumentart.Zeichnung, null, Fest, [Mail]));
        Assert.Null(Ablageregeln.PruefeArt(Zeichnung, Dokumentart.Sonstiges, null, Offen, [Zeichnung]));
    }

    [Fact]
    public void Entfernen_nur_mit_Recht_und_Grund()
    {
        Assert.Equal(Ablagebefund.KeinRecht, Ablageregeln.PruefeEntfernen(Mail, "doppelt", Offen with { Entfernen = false })!.Befund);
        Assert.Equal("grund", Ablageregeln.PruefeEntfernen(Mail, " ", Offen)!.Feld);
        Assert.Equal("grund", Ablageregeln.PruefeEntfernen(Mail, new string('x', 201), Offen)!.Feld);
        Assert.Null(Ablageregeln.PruefeEntfernen(Mail, "doppelt", Fest));
        Assert.Equal(Ablagebefund.KeinRecht, Ablageregeln.PruefeEntfernen(Zeichnung, "falsch", Fest)!.Befund);
        Assert.Null(Ablageregeln.PruefeEntfernen(Zeichnung, "falsch", FestMitRecht));
    }

    [Fact]
    public void Grenzen_und_fehlendes_Recht()
    {
        Assert.Equal(Ablagebefund.KeinRecht, Entscheide(Offen with { Ablegen = false }, "a.pdf", "bb").Befund);
        Assert.Equal(Ablagebefund.Ungueltig, Entscheide(Offen, "b.pdf", "bb", max: 1, bestand: Mail).Befund);
        Assert.Equal(Ablagebefund.NeueVersion, Entscheide(Offen, "anfrage.eml", "bb", max: 1, bestand: Mail).Befund);
        Assert.Equal(Ablagebefund.Ungueltig, Entscheide(Offen, "anfrage.eml", "bb", bestand: Mail with { Versionen = Ablageregeln.MaxVersionen }).Befund);
    }
}
