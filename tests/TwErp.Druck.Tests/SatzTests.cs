using FsCheck.Xunit;
using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Kernel.Mengen;

namespace TwErp.Druck.Tests;

/// <summary>Text, Zahlen und Zeilenumbruch.</summary>
public sealed class SatzTests
{
    private static string Rein(string? text) => Belegsatz.Saeubern(text, new List<string>());

    [Theory]
    [InlineData("Größe ÄÖÜßẞ € m² m³ µ Ø ± ° „Platte“ – 1/2", "Größe ÄÖÜßẞ € m² m³ µ Ø ± ° „Platte“ – 1/2")]
    [InlineData("A\u0308nderung u\u0308ber", "Änderung über")]
    [InlineData("⌀ 12 ≤ 13 → 5\u202Fmm", "Ø 12 <= 13 -> 5\u00A0mm")]
    [InlineData("Łódź Dvořák Ω Київ", "Łódź Dvořák Ω Київ")]
    [InlineData("a\u202Eb\u200Bc\u0007d\u00ADe", "abcde")]
    [InlineData("eins\r\nzwei\rdrei\tvier", "eins\nzwei\ndrei vier")]
    [InlineData("(Klammer) \\ <</JS (x)>> endstream", "(Klammer) \\ <</JS (x)>> endstream")]
    [InlineData(null, "")]
    public void Saeubern_behaelt_Lesbares_und_entfernt_Unsichtbares(string? text, string erwartet) => Assert.Equal(erwartet, Rein(text));

    [Fact]
    public void Unbekannte_Zeichen_werden_Fragezeichen_und_gemeldet()
    {
        var unbekannt = new List<string>();
        Assert.Equal("Teil ? ? ?", Belegsatz.Saeubern("Teil 漢 😀 \uD800", unbekannt));
        Assert.Equal(["漢", "😀", "\uFFFD"], unbekannt);
    }

    [Property]
    public bool Gesaeubertes_ist_immer_darstellbar(string? text) => Rein(text).All(z => z == '\n' || (Schrift.Normal.Fuer(z) is not null && Schrift.Fett.Fuer(z) is not null));

    [Property]
    public bool Umbruch_haelt_die_Breite_und_verliert_nichts(string? text, byte breite)
    {
        var rein = Rein(text);
        var punkte = 20 + breite;
        var zeilen = Belegsatz.Umbrechen(rein, Schrift.Normal, 9, punkte);
        return zeilen.All(z => Schrift.Normal.Breite(z.TrimEnd(' '), 9) <= punkte)
            && string.Concat(zeilen).Replace("·", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal) == rein.Replace("·", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal);
    }

    [Fact]
    public void Umbruch_trennt_an_Leerzeichen_dann_an_Bindestrich_sonst_im_Wort()
    {
        Assert.Equal(["Halterung mit", "Bohrung"], Belegsatz.Umbrechen("Halterung mit Bohrung", Schrift.Normal, 9, 70));
        Assert.Equal(["Rollen-", "halterung"], Belegsatz.Umbrechen("Rollen-halterung", Schrift.Normal, 9, 50));
        Assert.True(Belegsatz.Umbrechen(new string('W', 60), Schrift.Normal, 9, 100).Count > 4);
        Assert.Equal(["a", "", "b"], Belegsatz.Umbrechen("a\n\nb", Schrift.Normal, 9, 100));
    }

    [Fact]
    public void Trennpunkt_steht_weder_am_Anfang_noch_am_Ende_einer_Zeile_und_die_Artikelnummer_bleibt_ganz()
    {
        for (var breite = 60; breite < 260; breite++)
        {
            var zeilen = Belegsatz.Umbrechen("3,81 m²/Stk, gesamt 7,63 m² · 70,91 kg/Stk · Art. no. 30000001 · Ihre Sachnummer A-1", Schrift.Normal, 8.5, breite);
            Assert.DoesNotContain(zeilen, z => z.StartsWith('·') || z.EndsWith('·'));
            Assert.Contains(zeilen, z => breite < 90 || z.Contains("Art. no. 30000001", StringComparison.Ordinal));
        }
        // Was jemand selbst so schreibt, bleibt.
        Assert.Equal(["· Punkt"], Belegsatz.Umbrechen("· Punkt", Schrift.Normal, 9, 100));
    }

    [Theory]
    [InlineData("1234567.891", "1.234.567,891 €", "1,234,567.891 €")]
    [InlineData("0.5", "0,50 €", "0.50 €")]
    [InlineData("-12", "-12,00 €", "-12.00 €")]
    public void Geld_je_Sprache(string wert, string de, string en)
    {
        var w = decimal.Parse(wert, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(de, Belegsatz.Geld(w, "EUR", Belegsprache.De, 6).Replace('\u00A0', ' '));
        Assert.Equal(en, Belegsatz.Geld(w, "EUR", Belegsprache.En, 6).Replace('\u00A0', ' '));
    }

    [Fact]
    public void Mengen_Preiseinheiten_und_Datum()
    {
        var platten = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["PLATTE"] = "Platten" };
        Assert.Equal("9,6\u00A0m²", Belegsatz.Menge(new(9.6m, "M2"), platten, Belegsprache.De));
        Assert.Equal("3\u00A0Platten", Belegsatz.Menge(new(3, "PLATTE"), platten, Belegsprache.De));
        Assert.Equal("1,500\u00A0pcs", Belegsatz.Menge(new(1500, "STK"), platten, Belegsprache.En));
        Assert.Equal("je 100\u00A0Stk", Belegsatz.JePreiseinheit(new Preis(1, 100, "STK"), platten, Belegsprache.De));
        Assert.Equal("per kg", Belegsatz.JePreiseinheit(new Preis(1, 1, "KG"), platten, Belegsprache.En));
        Assert.Equal("USD", Belegsatz.Geld(1, "USD", Belegsprache.De)[^3..]);
        Assert.Equal(("05.03.2026", "5 Mar 2026"), (Belegsatz.Datum(new(2026, 3, 5), Belegsprache.De), Belegsatz.Datum(new(2026, 3, 5), Belegsprache.En)));
    }

    [Fact]
    public void Platzhalter_werden_einmal_ersetzt_und_Zeilen_ohne_Wert_entfallen()
    {
        var (text, fehlend) = Platzhalter.Fuellen("Anfrage {Kundenreferenz}\nKontakt {Ansprechpartner}\nbis {GueltigBis}", new("{GueltigBis}", " ", new(2026, 3, 5)), Belegsprache.De);
        Assert.Equal("Kontakt {GueltigBis}\nbis 05.03.2026", text);
        Assert.Equal([Platzhalter.Kundenreferenz], fehlend);
        Assert.Equal("Ihre Anfrage Telefon 24.12.\nund Telefon 24.12. dazu", Platzhalter.Fuellen("Ihre Anfrage {Kundenreferenz}.\nund {Kundenreferenz} dazu", new(null, "Telefon 24.12.", null), Belegsprache.De).Text);
        Assert.Null(Platzhalter.Pruefe("Nur { offen und {Kundenreferenz}"));
        Assert.Contains("{Preis}", Platzhalter.Pruefe("Preis {Preis}"), StringComparison.Ordinal);
    }

    [Fact]
    public void Textregeln_nennen_jedes_falsche_Feld()
    {
        Assert.Empty(Textregeln.Pruefe("ANG-1", "Einleitung", "Text", Textplatz.Kopf, true));
        Assert.Equal(["kennung", "bezeichnung", "text", "vorgabe"], Textregeln.Pruefe("A B", " ", "漢", Textplatz.Position, true).Keys);
    }

    [Fact]
    public void Briefkopf_begrenzt_Laenge_Zeilen_und_Zeichen()
    {
        Assert.Null(Briefkopfregeln.Pruefe("  a\r\nb ", 3, 2));
        Assert.Equal("Höchstens 3 Zeichen.", Briefkopfregeln.Pruefe("abcd", 3, 2));
        Assert.Equal("Nur eine Zeile.", Briefkopfregeln.Pruefe("a\nb", 9, 1));
        Assert.Contains("漢", Briefkopfregeln.Pruefe("漢", 9, 1), StringComparison.Ordinal);
    }
}
