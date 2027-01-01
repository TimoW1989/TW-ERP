using FsCheck.Xunit;
using TwErp.Fertigung.Contracts;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Tests;

/// <summary>Offene Menge, Status und Verteilung; alle Erwartungen von Hand.</summary>
public sealed class BefundregelnTests
{
    private static Teilentscheid E(Entscheidstand stand, int menge) => new(stand, menge);

    /// <summary>10 Stück: 3 gebucht, 2 beantragt, 1 vorgemerkt sind vergeben; 4 abgelehnte und 5 zurückgenommene zählen nicht. Offen sind 4.</summary>
    [Fact]
    public void Offen_ist_was_niemand_beantragt_oder_entschieden_hat()
    {
        Teilentscheid[] entscheide = [E(Entscheidstand.Gebucht, 3), E(Entscheidstand.Beantragt, 2), E(Entscheidstand.Vorgemerkt, 1), E(Entscheidstand.Abgelehnt, 4), E(Entscheidstand.Zurueckgenommen, 5)];
        Assert.Equal(4, Befundregeln.Offen(10, entscheide));
        Assert.Equal(0, Befundregeln.Offen(5, entscheide));
        Assert.Equal(0, Befundregeln.Offen(null, []));
    }

    [Theory]
    [InlineData(5, 0, 0, 0, Befundstatus.Offen)]
    [InlineData(5, 4, 0, 0, Befundstatus.Offen)]
    [InlineData(5, 5, 0, 0, Befundstatus.Entschieden)]
    [InlineData(5, 3, 2, 0, Befundstatus.Beantragt)]
    [InlineData(5, 3, 1, 0, Befundstatus.Offen)]
    [InlineData(5, 3, 0, 2, Befundstatus.Offen)] // die Buchung fehlt noch
    [InlineData(0, 0, 0, 0, Befundstatus.Zurueckgenommen)]
    public void Status_folgt_aus_der_Menge(int menge, int gebucht, int beantragt, int vorgemerkt, Befundstatus erwartet)
    {
        Teilentscheid[] entscheide = [.. new[] { E(Entscheidstand.Gebucht, gebucht), E(Entscheidstand.Beantragt, beantragt), E(Entscheidstand.Vorgemerkt, vorgemerkt) }.Where(e => e.Menge > 0)];
        Assert.Equal(erwartet, Befundregeln.Status(menge, abgeschlossen: false, entscheide));
    }

    [Fact]
    public void Ohne_bekannte_Menge_gilt_ein_Entscheid_fuer_alles()
    {
        Assert.Equal(Befundstatus.Offen, Befundregeln.Status(null, false, []));
        Assert.Equal(Befundstatus.Offen, Befundregeln.Status(null, false, [E(Entscheidstand.Abgelehnt, 0)]));
        Assert.Equal(Befundstatus.Beantragt, Befundregeln.Status(null, false, [E(Entscheidstand.Beantragt, 0)]));
        Assert.Equal(Befundstatus.Entschieden, Befundregeln.Status(null, false, [E(Entscheidstand.Gebucht, 0)]));
        Assert.Equal(Befundstatus.Entschieden, Befundregeln.Status(null, abgeschlossen: true, []));
    }

    /// <summary>7 Stück „prüfen“: erst die beiden mit demselben Grund (3 und 2), dann 2 vom ältesten anderen.</summary>
    [Fact]
    public void Verteilt_zuerst_auf_denselben_Grund_dann_auf_den_aeltesten()
    {
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (anteile, uebrig) = Befundregeln.Verteile([new(a, "K_MASS", 4), new(b, "K_PRUEFEN", 3), new(c, "K_PRUEFEN", 2)], "K_PRUEFEN", 7);
        Assert.Equal([(b, 3), (c, 2), (a, 2)], anteile);
        Assert.Equal(0, uebrig);
        Assert.Equal(1, Befundregeln.Verteile([new(a, "K_MASS", 4)], null, 5).Uebrig);
    }

    /// <summary>Was verteilt ist und was übrig bleibt, ergibt immer die Menge, und kein Befund bekommt mehr, als offen ist.</summary>
    [Property]
    public bool Verteilen_verliert_kein_Stueck(byte[] offen, byte menge)
    {
        var toepfe = offen.Select((o, i) => new Befundregeln.Topf(Guid.NewGuid(), i % 2 == 0 ? "A" : "B", o)).ToList();
        var (anteile, uebrig) = Befundregeln.Verteile(toepfe, "A", menge);
        return anteile.Sum(a => a.Menge) + uebrig == menge && anteile.All(a => a.Menge > 0 && a.Menge <= toepfe.Single(t => t.Befund == a.Befund).Offen);
    }

    [Theory]
    [InlineData(Entscheidart.InOrdnung, Mengentopf.Gut, null)]
    [InlineData(Entscheidart.Sonderfreigabe, Mengentopf.Gut, null)]
    [InlineData(Entscheidart.Nacharbeit, Mengentopf.Nacharbeit, Grundart.Nacharbeit)]
    [InlineData(Entscheidart.Ausschuss, Mengentopf.Ausschuss, Grundart.Ausschuss)]
    public void Entscheid_bestimmt_Topf_und_Grund(Entscheidart art, Mengentopf topf, Grundart? grund)
    {
        Assert.Equal(topf, Qualitaetsregeln.Topf(art));
        Assert.Equal(grund, Qualitaetsregeln.Grundart(art));
    }
}
