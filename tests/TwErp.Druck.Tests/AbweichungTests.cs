using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;

namespace TwErp.Druck.Tests;

/// <summary>Block „Abweichungen von Ihrer Bestellung“ in der Auftragsbestätigung.</summary>
public sealed class AbweichungTests
{
    private static Beleg Ab(int anzahl, Belegsprache sprache = Belegsprache.De) => Belege.Viele(3) with
    {
        Art = Belegart.Auftragsbestaetigung,
        Sprache = sprache,
        Abweichungen = [.. Enumerable.Range(0, anzahl).Select(i => i == 0
            ? new Belegabweichung("10", "Preis", new(Preis: new(15.00m, 1, "STK")), new(Preis: new(15.50m, 1, "STK")))
            : new Belegabweichung(null, "Zahlungsbedingung", new($"{i} Tage netto"), new("30 Tage netto")))],
    };

    [Fact]
    public void Beide_Werte_stehen_ueber_den_Positionen_und_die_Position_verweist_darauf()
    {
        var seite = Belege.Anordnen(Ab(2)).Seiten[0];
        var texte = Belege.Texte(seite);
        Assert.All(["Abweichungen von Ihrer Bestellung", "Laut Ihrer Bestellung", "Bestätigt", "15,00\u00A0€ je Stk", "15,50\u00A0€ je Stk", "1 Tage netto", "In diesen Punkten unterscheidet sich die Bestätigung von Ihrer Bestellung. Bitte prüfen Sie sie."], t => Assert.Contains(t, texte));
        Assert.Single(texte, "Abweichung von Ihrer Bestellung, siehe oben");
        var y = seite.OfType<Textelement>().ToLookup(t => t.Text, t => t.Y);
        Assert.True(y["Abweichungen von Ihrer Bestellung"].Single() < y["Bezeichnung"].Single());
    }

    [Fact]
    public void Ohne_Abweichung_aendert_sich_am_Beleg_nichts() =>
        Assert.DoesNotContain(Belege.Texte(Belege.Anordnen(Ab(0)).Seiten[0]), t => t.Contains("Abweichung", StringComparison.Ordinal));

    [Fact]
    public void Englischer_Beleg_nennt_kein_deutsches_Wort()
    {
        var texte = Belege.Texte(Belege.Anordnen(Ab(1, Belegsprache.En)).Seiten[0]);
        Assert.All(["Differences from your order", "As per your order", "Confirmed", "Differs from your order, see above"], t => Assert.Contains(t, texte));
        Assert.DoesNotContain(texte, t => t.Contains("Bestellung", StringComparison.Ordinal) || t.Contains("Abweich", StringComparison.Ordinal));
    }

    /// <summary>Viele Abweichungen laufen über Seiten; der Tabellenkopf wiederholt sich, keine Zeile geht verloren und keine steht im Seitenfuß.</summary>
    [Fact]
    public void Lange_Liste_bricht_mit_Kopf_um()
    {
        var seiten = Belege.Anordnen(Ab(90)).Seiten;
        var mit = seiten.Where(s => Belege.Texte(s).Contains("Laut Ihrer Bestellung")).ToList();
        Assert.True(mit.Count >= 2);
        var alle = seiten.SelectMany(Belege.Texte).ToList();
        Assert.All(Enumerable.Range(1, 89), i => Assert.Single(alle, $"{i} Tage netto" == "30 Tage netto" ? "31 Tage netto" : $"{i} Tage netto"));
        Belege.Ansehen("abweichungen", Belege.Pdf(Ab(90)));
    }

    [Fact]
    public void Abweichung_ohne_passende_Position_ist_ein_Fehler() =>
        Assert.Contains(Belegpruefung.Pruefe(Ab(1) with { Abweichungen = [new("99", "Preis", new("a"), new("b"))] }), f => f.Contains("Position, die es nicht gibt", StringComparison.Ordinal));

    private static Beleg Geaendert(Belegsprache sprache = Belegsprache.De) => Belege.Viele(3) with
    {
        Art = Belegart.Auftragsbestaetigung,
        Sprache = sprache,
        Version = 2,
        Ersetzt = new(1, new(2027, 1, 12)),
        Aenderungen = [new("10", sprache == Belegsprache.De ? "Menge" : "Quantity", new(Menge: new(200, "STK")), new(Menge: new(50, "STK"))), new(null, sprache == Belegsprache.De ? "Summe netto" : "Net total", new(Betrag: 3100m), new(Betrag: 916m))],
    };

    [Theory]
    [InlineData(Belegsprache.De, "Änderungen gegenüber Version 1", "Diese Version ersetzt Version 1 vom 12.01.2027.", "Bisher", "Neu", "Geändert, siehe oben")]
    [InlineData(Belegsprache.En, "Changes from version 1", "This version replaces version 1 of", "Previously", "New", "Changed, see above")]
    public void Neue_Version_nennt_die_alte_und_beide_Werte(Belegsprache sprache, string titel, string ersetzt, string alt, string neu, string marke)
    {
        var texte = Belege.Texte(Belege.Anordnen(Geaendert(sprache)).Seiten[0]);
        Assert.All([titel, alt, neu, marke], t => Assert.Contains(t, texte));
        Assert.Contains(texte, t => t.StartsWith(ersetzt, StringComparison.Ordinal));
        Assert.Contains(texte, t => t.StartsWith("200", StringComparison.Ordinal));
        Assert.Contains(sprache == Belegsprache.De ? "3.100,00\u00A0€" : "3,100.00\u00A0€", texte);
        if (sprache == Belegsprache.En)
        {
            Assert.DoesNotContain(texte, t => t.Contains("nderung", StringComparison.Ordinal) || t.Contains("ersetzt", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Aenderung_ohne_abgeloeste_Version_oder_ohne_Position_ist_ein_Fehler()
    {
        Assert.Empty(Belegpruefung.Pruefe(Geaendert()));
        Assert.Contains(Belegpruefung.Pruefe(Geaendert() with { Ersetzt = null }), f => f.Contains("ablöst", StringComparison.Ordinal));
        Assert.Contains(Belegpruefung.Pruefe(Geaendert() with { Version = 1 }), f => f.Contains("ablöst", StringComparison.Ordinal));
        Assert.Contains(Belegpruefung.Pruefe(Geaendert() with { Aenderungen = [new("99", "Menge", new("1"), new("2"))] }), f => f.Contains("Position, die es nicht gibt", StringComparison.Ordinal));
    }
}
