using TwErp.Druck.Contracts;
using TwErp.Kernel.Sicherheit;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;
using TwErp.Qualitaet.Persistenz;

namespace TwErp.Qualitaet.Tests;

/// <summary>8D-Bericht: was auf dem Papier steht, und was nicht.</summary>
public sealed class ReklamationsberichtTests
{
    private static ReklamationEintrag Fall()
    {
        var r = new ReklamationEintrag { Nummer = "QR-2027-00007", Partnername = "Demokunde", Fremdreferenz = "R 88", Eingang = new(2027, 1, 4), Team = "Qualität\nDreherei", Ursache = "Warm gemessen", KostenEuro = 1234.56m };
        r.Befunde.Add(new() { Nummer = "QB-2027-00001", Fehlerart = "MASS", Menge = 1200, Artikel = "50000001", ArtikelIndex = "A", Charge = "27-000004", Beschreibung = "Bohrung zu eng" });
        r.Massnahmen.Add(new() { Nr = 2, Art = Massnahmenart.Abstellen, Text = "Erst abkühlen lassen", Person = "Geheime Person", Frist = new(2027, 1, 20), PruefenAm = new(2027, 2, 20), ErledigtAm = new(2027, 1, 15, 9, 0, 0, TimeSpan.Zero), Wirksam = true, Pruefergebnis = "40 Teile gut", GeprueftAm = new(2027, 2, 21, 9, 0, 0, TimeSpan.Zero) });
        r.Massnahmen.Add(new() { Nr = 1, Art = Massnahmenart.Sofort, Text = "Bestand sortieren", Frist = new(2027, 1, 6) });
        r.Massnahmen.Add(new() { Nr = 3, Art = Massnahmenart.Sofort, Text = "Doch nicht nötig", Entfallen = true });
        return r;
    }

    private static Beleg Beleg(ReklamationEintrag? r = null) => Reklamationsbericht.Beleg(r ?? Fall(), Belegzustand.Endgueltig, 2, ["Demokunde"], null, new Dictionary<string, string> { ["MASS"] = "Maß nicht eingehalten" }, new Dictionary<string, string> { ["50000001"] = "Lagerbuchse" }, new(2027, 2, 22));

    private static IReadOnlyList<string> Schritt(Beleg b, string nummer) => b.Positionen.Single(p => p.Nummer == nummer).Unterzeilen;

    [Fact]
    public void Acht_Schritte_aus_Reklamation_Befund_und_Massnahmen()
    {
        var b = Beleg();
        Assert.Equal(["D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8"], b.Positionen.Select(p => p.Nummer));
        Assert.Equal(["Qualität", "Dreherei"], Schritt(b, "D1"));
        Assert.Equal(["Artikel 50000001 Lagerbuchse, Index A · Charge 27-000004 · 1.200 Stück", "Maß nicht eingehalten", "Bohrung zu eng"], Schritt(b, "D2"));
        Assert.Equal(["Bestand sortieren", "Geplant bis 06.01.2027"], Schritt(b, "D3"));
        Assert.Equal(["Erst abkühlen lassen", "Erledigt am 15.01.2027"], Schritt(b, "D5"));
        Assert.Equal(["Erst abkühlen lassen: wirksam, geprüft am 21.02.2027", "40 Teile gut"], Schritt(b, "D6"));
        Assert.Equal(["noch offen"], Schritt(b, "D7"));
        Assert.Equal(["noch offen"], Schritt(b, "D8"));
        Assert.Equal([new Belegangabe("Ihre Nummer", "R 88"), new Belegangabe("Eingang", "04.01.2027")], b.Bezug);
    }

    [Fact]
    public void Nennt_weder_Kosten_noch_die_verantwortliche_Person()
    {
        var b = Beleg();
        var text = string.Join('\n', b.Positionen.SelectMany(p => p.Unterzeilen));
        Assert.DoesNotContain("1.234", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Geheime Person", text, StringComparison.Ordinal);
        Assert.All(b.Positionen, p => Assert.Empty(p.Mengen));
        Assert.Empty(b.Summe);
    }

    /// <summary>War die Meldung zum Befund ein Versehen, gehört sie nicht in einen Bericht nach außen.</summary>
    [Fact]
    public void Zurueckgenommene_Befunde_stehen_nicht_im_Bericht()
    {
        var r = Fall();
        r.Befunde.Add(new() { Nummer = "QB-2027-00002", Fehlerart = "MASS", Menge = 0, Beschreibung = "Vertippt", Status = Befundstatus.Zurueckgenommen });
        Assert.Equal(Schritt(Beleg(), "D2"), Schritt(Beleg(r), "D2"));
        r.Befunde.RemoveAt(0);
        Assert.Equal(["noch offen"], Schritt(Beleg(r), "D2"));
    }

    [Fact]
    public void Ohne_Adresse_steht_der_Name_aus_der_Reklamation_da() => Assert.Equal(["Demokunde"], Reklamationsbericht.Anschrift(Fall(), null));

    /// <summary>Jede Art im Vertrag hat einen Klartext; neue fallen hier auf.</summary>
    [Fact]
    public void Richtungen_und_Entscheide_haben_Klartext()
    {
        Assert.Equal(["in Ordnung", "Sonderfreigabe", "Nacharbeit", "Ausschuss"], Enum.GetValues<Entscheidart>().Select(Qualitaetsregeln.Text));
        Assert.Equal(["vom Kunden", "an den Lieferanten", "intern"], Enum.GetValues<Reklamationsrichtung>().Select(Qualitaetsregeln.Text));
    }

    /// <summary>Die Rolle darf alles im Modul, und der Werker nur melden.</summary>
    [Fact]
    public void Rollen()
    {
        Assert.Equal(QualitaetBerechtigungen.Alle.Select(b => b.Schluessel), QualitaetBerechtigungen.Rollen[Systemrollen.Qualitaet]);
        Assert.Equal(["qualitaet.befund.melden"], QualitaetBerechtigungen.Rollen[Systemrollen.Werker]);
    }
}
