using FsCheck.Xunit;
using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;

namespace TwErp.Druck.Tests;

/// <summary>Seitenumbruch, Übertrag und Rechenprobe ohne PDF.</summary>
public sealed class AufbauTests
{
    private static string? Neben(IReadOnlyList<Element> seite, string text, bool letzter = false)
    {
        var t = seite.OfType<Textelement>().ToList();
        var marke = letzter ? t.FindLast(x => x.Text == text) : t.Find(x => x.Text == text);
        return marke is null ? null : t.Where(x => x.Y == marke.Y && x.X > marke.X).MaxBy(x => x.X)?.Text;
    }

    [Fact]
    public void Kleiner_Beleg_passt_auf_eine_Seite_ohne_Uebertrag()
    {
        var (seiten, titel, hinweise) = Belege.Anordnen(Belege.Viele(3));
        var texte = Belege.Texte(Assert.Single(seiten));
        Assert.Equal("Angebot A-1001", titel);
        Assert.Contains("Seite 1 von 1", texte);
        Assert.DoesNotContain("Übertrag", texte);
        Assert.Equal("31,52\u00A0€", Neben(seiten[0], "Nettosumme"));
        Assert.Empty(hinweise);
    }

    [Fact]
    public void Lange_Liste_wiederholt_den_Kopf_und_uebertraegt_die_Zwischensumme()
    {
        var beleg = Belege.Viele(80);
        var (seiten, _, _) = Belege.Anordnen(beleg);
        Assert.True(seiten.Count >= 4);
        var werte = beleg.Positionen.ToDictionary(p => p.Nummer, p => p.Mengen[0].Wert);
        var laufend = 0m;
        for (var s = 0; s < seiten.Count; s++)
        {
            var texte = Belege.Texte(seiten[s]);
            Assert.Single(texte, "Bezeichnung");
            Assert.Contains($"Seite {s + 1} von {seiten.Count}", texte);
            if (s > 0)
            {
                Assert.Equal(Belegsatz.Geld(laufend, "EUR", Belegsprache.De), Neben(seiten[s], "Übertrag"));
            }
            laufend += seiten[s].OfType<Textelement>().Where(t => t.X < 72 && t.Groesse == 9 && werte.ContainsKey(t.Text)).Sum(t => werte[t.Text]);
            if (s < seiten.Count - 1)
            {
                Assert.Equal(Belegsatz.Geld(laufend, "EUR", Belegsprache.De), Neben(seiten[s], "Übertrag", letzter: true));
            }
        }
        Assert.Equal(beleg.Summe[0].Betrag, laufend);
        Assert.Equal(Belegsatz.Geld(beleg.Summe[2].Betrag, "EUR", Belegsprache.De), Neben(seiten[^1], "Nettosumme"));
    }

    [Fact]
    public void Staffelangebot_hat_weder_Summe_noch_Uebertrag()
    {
        var beleg = Belege.Angebot([.. Enumerable.Range(1, 60).Select(i => Belege.Position(i, "Teil", Belege.Zeile(10, 2), Belege.Zeile(100, 1.5m)) with { Lieferzeit = new(i) })], summe: false);
        var texte = Belege.Anordnen(beleg).Seiten.SelectMany(Belege.Texte).ToList();
        Assert.DoesNotContain("Übertrag", texte);
        Assert.Equal(60, texte.Count(t => t.StartsWith("Lieferzeit: ", StringComparison.Ordinal) && t.EndsWith(" ab Auftragsbestätigung", StringComparison.Ordinal)));
        Assert.Equal(60, texte.Count(t => t == "Mengen zur Wahl"));
        Assert.Contains(texte, t => t.StartsWith("Keine Gesamtsumme, weil", StringComparison.Ordinal));
        Assert.Contains(texte, t => t.Contains("nächstkleineren angebotenen Menge", StringComparison.Ordinal));
    }

    [Fact]
    public void Ueberlange_Position_wird_mit_Hinweis_fortgesetzt()
    {
        var lang = string.Join(' ', Enumerable.Range(1, 900).Select(i => $"Wort{i}"));
        var (seiten, _, _) = Belege.Anordnen(Belege.Angebot([Belege.Position(10, "Kurz", Belege.Zeile(1, 5)), Belege.Position(20, lang, Belege.Zeile(1, 7))]));
        Assert.True(seiten.Count >= 3);
        Assert.All(seiten.Skip(1).Take(seiten.Count - 2), s => Assert.Contains("Fortsetzung", Belege.Texte(s)));
        Assert.Equal(lang, string.Join(' ', seiten.SelectMany(s => s).OfType<Textelement>().Where(t => t.Fett && t.Text.StartsWith("Wort", StringComparison.Ordinal)).Select(t => t.Text)));
    }

    [Fact]
    public void Alternative_ist_gekennzeichnet_und_zaehlt_nicht()
    {
        var beleg = Belege.Angebot([Belege.Position(10, "A", Belege.Zeile(1, 100)), Belege.Position(20, "B", Belege.Zeile(1, 90)) with { Art = Positionsart.Alternative, AlternativeZu = "10" }, Belege.Position(30, "C", Belege.Zeile(1, 5)) with { Art = Positionsart.Optional }]);
        Assert.Empty(Belegpruefung.Pruefe(beleg));
        var texte = string.Join(' ', Belege.Texte(Belege.Anordnen(beleg).Seiten[0]));
        Assert.Contains("20 Alternative zu Pos. 10 1\u00A0Stk", texte, StringComparison.Ordinal);
        Assert.True(texte.IndexOf("Alternative zu Pos. 10", StringComparison.Ordinal) < texte.IndexOf(" B ", StringComparison.Ordinal));
        Assert.Contains("(90,00\u00A0€)", texte, StringComparison.Ordinal);
        Assert.Contains("(5,00\u00A0€)", texte, StringComparison.Ordinal);
        Assert.Contains("Auf Wunsch", texte, StringComparison.Ordinal);
        Assert.Contains("nicht in der Summe", texte, StringComparison.Ordinal);
        Assert.Contains("112,50\u00A0€", texte, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Belegzustand.Endgueltig, null)]
    [InlineData(Belegzustand.Entwurf, "ENTWURF")]
    [InlineData(Belegzustand.Muster, "MUSTER")]
    public void Entwurf_und_Muster_tragen_den_Aufdruck_auf_jeder_Seite(Belegzustand zustand, string? aufdruck)
    {
        var (seiten, _, _) = Belege.Anordnen(Belege.Viele(60) with { Zustand = zustand });
        Assert.All(seiten, s => Assert.Equal(aufdruck, s.OfType<Aufdruck>().SingleOrDefault()?.Text));
        Assert.All(seiten, s => Assert.Equal(aufdruck is not null, Belege.Texte(s).Exists(t => t.Contains("kein gültiger Beleg", StringComparison.Ordinal))));
    }

    /// <summary>Preisliste: Preise ab einer Menge, keine Beträge und keine Summe; jede Stufe steht auf ihrer eigenen Zeile.</summary>
    [Fact]
    public void Preisliste_nennt_Mengenstufen_statt_Betraegen()
    {
        static Preisstufe Stufe(decimal ab, decimal preis) => new(new(ab, "KG"), new(preis, 1, "KG"));
        var liste = Belege.Angebot([Belege.Position(1, "Platte") with { Preisstufen = [Stufe(0, 6.5m), Stufe(100, 5.95m)] }], summe: false) with { Art = Belegart.Preisliste };
        var (seiten, titel, _) = Belege.Anordnen(liste);
        var texte = seiten.SelectMany(Belege.Texte).Select(t => t.Replace('\u00a0', ' ')).ToList();
        Assert.StartsWith("Preisliste", titel, StringComparison.Ordinal);
        Assert.Single(texte, t => t.StartsWith("ab ", StringComparison.Ordinal) && t.Contains("100", StringComparison.Ordinal));
        Assert.Contains(texte, t => t.Contains("6,50", StringComparison.Ordinal));
        Assert.Contains(texte, t => t.Contains("5,95", StringComparison.Ordinal));
        Assert.DoesNotContain(texte, t => t is "Betrag" || t.StartsWith("ab 0", StringComparison.Ordinal));
        Assert.Contains(Belegpruefung.Pruefe(liste with { Positionen = [liste.Positionen[0] with { Mengen = [Belege.Zeile(1, 1m)] }] }), f => f.Contains("Preisstufen", StringComparison.Ordinal));
    }

    [Fact]
    public void Englischer_Beleg_ist_durchgehend_englisch()
    {
        var texte = Belege.Anordnen(Belege.Viele(60) with { Sprache = Belegsprache.En, Version = 3 }).Seiten.SelectMany(Belege.Texte).ToList();
        Assert.Contains("Quotation A-1001 – Version 3", texte);
        Assert.Contains("Carried forward", texte);
        Assert.Contains("5 Mar 2026", texte);
        Assert.DoesNotContain(texte, t => t is "Übertrag" or "Menge" or "Datum" || t.StartsWith("Seite ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Belegsprache.De, "kein gültiger Beleg")]
    [InlineData(Belegsprache.En, "not a valid document")]
    public void Demobeleg_ersetzt_jeden_anderen_Aufdruck(Belegsprache sprache, string zeile)
    {
        foreach (var art in Enum.GetValues<Belegart>())
        {
            foreach (var zustand in Enum.GetValues<Belegzustand>())
            {
                var (seiten, _, _) = Belege.Anordnen(Belege.Viele(60) with { Art = art, Zustand = zustand, Sprache = sprache }, demo: true);
                Assert.All(seiten, s =>
                {
                    Assert.Equal("DEMOBELEG", s.OfType<Aufdruck>().Single().Text);
                    Assert.Contains(Belege.Texte(s), t => t.StartsWith("DEMOBELEG – ", StringComparison.Ordinal) && t.EndsWith(zeile, StringComparison.Ordinal));
                });
            }
        }
    }

    /// <summary>Beliebige Belege: nichts steht über dem Rand oder über anderem Text, nichts geht verloren, jeder Umbruch endet.</summary>
    [Property(MaxTest = 150)]
    public void Kein_Text_ueberlappt_oder_steht_ueber(byte positionen, byte kopfzeilen, byte fusszeilen, string? text, int saat)
    {
        var zufall = new Random(saat);
        string Text(int woerter) => string.Join(' ', Enumerable.Range(0, woerter).Select(_ => new string((char)('a' + zufall.Next(26)), zufall.Next(1, 30)))) + (text ?? "").Replace('\n', ' ');
        var beleg = Belege.Angebot([.. Enumerable.Range(1, (positionen % 70) + 1).Select(i => new Belegposition($"{i}", "P" + Text(zufall.Next(1, zufall.Next(10) == 0 ? 300 : 20)),
            [.. Enumerable.Range(0, zufall.Next(4)).Select(_ => Text(zufall.Next(1, 9)))], [.. Enumerable.Range(0, zufall.Next(2)).Select(_ => Belege.Zeile(zufall.Next(1, 99999), zufall.Next(1, 9999999) / 100m, 100))]) { Lieferzeit = zufall.Next(2) == 0 ? new(zufall.Next(99), Lieferbeginn.Materialeingang) : null })])
        with
        {
            Kopftext = string.Join('\n', Enumerable.Range(0, kopfzeilen % 90).Select(_ => Text(zufall.Next(0, 25)))),
            Fusstext = string.Join('\n', Enumerable.Range(0, fusszeilen % 90).Select(_ => Text(zufall.Next(0, 25)))),
        };
        var (seiten, _, _) = Belege.Anordnen(beleg);

        Assert.All(seiten, s =>
        {
            var kaesten = s.OfType<Textelement>().Where(t => t.Text.Length > 0).Select(t => (t, B: (t.Fett ? Schrift.Fett : Schrift.Normal).Breite(t.Text.TrimEnd(' '), t.Groesse))).ToList();
            Assert.All(kaesten, k => Assert.True(k.t.X >= 70 && k.t.X + k.B <= 539 && k.t.Y is > 15 and < 830, $"Außerhalb: {k.t}"));
            foreach (var zeile in kaesten.GroupBy(k => Math.Round(k.t.Y, 1)))
            {
                var ende = 0d;
                foreach (var (t, breite) in zeile.OrderBy(k => k.t.X))
                {
                    Assert.True(t.X >= ende - 0.01, $"Überlappt: {t}");
                    ende = t.X + breite;
                }
            }
            // Zeilen darüber und darunter: mindestens die Schriftgröße Abstand, wenn sie sich waagerecht berühren.
            foreach (var (a, b) in kaesten.OrderBy(k => k.t.Y).Zip(kaesten.OrderBy(k => k.t.Y).Skip(1)))
            {
                var beruehrt = a.t.X < b.t.X + b.B && b.t.X < a.t.X + a.B;
                Assert.True(!beruehrt || b.t.Y - a.t.Y >= (0.9 * Math.Min(a.t.Groesse, b.t.Groesse)) - 0.01, $"Zu eng: {a.t} / {b.t}");
            }
        });
        Assert.Equal(beleg.Positionen.Select(p => p.Nummer), seiten.SelectMany(s => s).OfType<Textelement>().Where(t => t.X < 72 && t.Groesse == 9 && !t.Grau && int.TryParse(t.Text, out _)).Select(t => t.Text));
    }

    [Fact]
    public void Lange_Anschrift_bleibt_ueber_dem_Text_und_wird_gemeldet()
    {
        var beleg = Belege.Viele(1) with { Anschrift = [.. Enumerable.Range(0, 8).Select(i => $"Zeile {i} " + new string('x', 150))] };
        var (seiten, _, hinweise) = Belege.Anordnen(beleg);
        Assert.Contains("Fenster", Assert.Single(hinweise), StringComparison.Ordinal);
        var texte = seiten[0].OfType<Textelement>().ToList();
        Assert.True(texte.Where(t => t.Text.Contains("xxx", StringComparison.Ordinal)).Max(t => t.Y) < texte.Single(t => t.Text == "Angebot A-1001").Y - 14);
    }

    // ---- Prüfung ----

    [Fact]
    public void Rechenprobe_haelt_falsche_Werte_und_Summen_auf()
    {
        var gut = Belege.Viele(2);
        Assert.Empty(Belegpruefung.Pruefe(gut));
        var falsch = gut.Positionen[0] with { Mengen = [gut.Positionen[0].Mengen[0] with { Wert = 99 }] };
        Assert.Equal(["Position 10: Der Wert ist nicht Menge mal Preis.", "Die Summe der Positionen stimmt nicht mit den Positionen überein."], Belegpruefung.Pruefe(gut with { Positionen = [falsch, gut.Positionen[1]] }));
        Assert.Equal(["„Nettosumme“ stimmt nicht mit den Zeilen darüber überein."], Belegpruefung.Pruefe(gut with { Summe = [gut.Summe[0], gut.Summe[2]] }));
        Assert.Equal(["Der Summenblock beginnt mit der Summe der Positionen."], Belegpruefung.Pruefe(gut with { Summe = [gut.Summe[0] with { Art = Summenart.Betrag }] }));
        Assert.Contains("Ein Staffelangebot hat keine Summe.", Belegpruefung.Pruefe(Belege.Angebot([Belege.Position(1, "A", Belege.Zeile(1, 1), Belege.Zeile(2, 1))])));
    }

    [Fact]
    public void Preis_in_anderer_Dimension_ist_ohne_Artikelumrechnung_nicht_pruefbar() =>
        Assert.Empty(Belegpruefung.Pruefe(Belege.Angebot([Belege.Position(1, "A", new Mengenzeile(new(10, "STK"), new(4.2m, 1, "KG"), 16.34m))])));

    [Fact]
    public void Grenzen_werden_gemeldet_statt_gedruckt()
    {
        var b = Belege.Viele(1);
        Assert.Contains("keine Position", Assert.Single(Belegpruefung.Pruefe(b with { Positionen = [], Summe = [] })), StringComparison.Ordinal);
        Assert.Contains("Belegnummer", Assert.Single(Belegpruefung.Pruefe(b with { Nummer = " " })), StringComparison.Ordinal);
        Assert.Contains("Währung", Assert.Single(Belegpruefung.Pruefe(b with { Waehrung = "eur" })), StringComparison.Ordinal);
        Assert.Contains("doppelt", Assert.Single(Belegpruefung.Pruefe(Belege.Angebot([Belege.Position(1, "A"), Belege.Position(1, "B")]))), StringComparison.Ordinal);
        Assert.Contains("mehr als 1000", Assert.Single(Belegpruefung.Pruefe(Belege.Viele(1001))), StringComparison.Ordinal);
        Assert.Equal(20, Belegpruefung.Pruefe(Belege.Angebot([.. Enumerable.Range(1, 50).Select(i => Belege.Position(i, " "))])).Count);
    }
}
