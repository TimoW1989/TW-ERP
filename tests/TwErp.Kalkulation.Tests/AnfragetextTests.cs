using System.Text;
using FsCheck.Xunit;
using TwErp.Dms.Contracts;
using TwErp.Kalkulation.Domain.Anfragen;

namespace TwErp.Kalkulation.Tests;

/// <summary>Anfrage aus Text: einzelne Regeln. Ganze Mails mit Trefferquote stehen in <c>TwErp.Dms.Tests/Anfragen</c>.</summary>
public class AnfragetextTests
{
    private static readonly DateOnly Heute = new(2027, 1, 12);

    private static Anfragelesung Lesen(string text) => Anfragetext.Lesen(text, Heute);

    private static string? Wert(IReadOnlyDictionary<string, IReadOnlyList<Textwert>> werte, string feld) => werte.GetValueOrDefault(feld) is [{ Stufe: not Verlaesslichkeit.Unsicher } w, ..] ? w.Wert : null;

    [Theory]
    [InlineData("Summe")]
    [InlineData("Gesamt:")]
    [InlineData("Total")]
    [InlineData("Übertrag")]
    [InlineData("Zwischensumme")]
    [InlineData("Gesamtmenge")]
    [InlineData("Subtotal")]
    public void Summen_und_Fusszeilen_werden_nie_zum_Teil(string wort)
    {
        foreach (var fuss in (string[])[$"{wort}\t\t\t60", $"\t{wort}\t\t60", $"\t\t{wort}\t60"])
        {
            var t = Tabelleneinlesen.Lesen($"Zeichnung\tIndex\tBezeichnung\tMenge\nZ-1\tA\tBuchse\t10\nZ-2\tB\tWelle\t50\n{fuss}");
            Assert.Equal(["Z-1", "Z-2"], t.Zeilen.Select(z => z.Zeichnungsnummer));
            Assert.Contains(t.Hinweise, h => h.Contains("Fußzeile", StringComparison.Ordinal) && h.Contains('4', StringComparison.Ordinal));
        }
        var lesung = Lesen($"Guten Tag,\n\nZeichnung\tIndex\tBezeichnung\tMenge\nZ-100\tA\tBuchse\t10\n\t\t{wort}\t10");
        Assert.Single(lesung.Positionen);
    }

    [Theory]
    [InlineData("Summenzähler", "Z-3")]
    [InlineData("Totalisator", "Z-4")]
    [InlineData("Gesamtschneider", "Z-5")]
    public void Ein_Teil_dessen_Name_so_beginnt_bleibt_ein_Teil(string name, string nummer) =>
        Assert.Equal(nummer, Assert.Single(Tabelleneinlesen.Lesen($"Zeichnung\tBezeichnung\tMenge\n{nummer}\t{name}\t10").Zeilen).Zeichnungsnummer);

    [Fact]
    public void Jeder_Wert_nennt_Quelle_und_Zeile()
    {
        var lesung = Lesen("Guten Tag,\n\nbitte anbieten: Zeichnung ZB-100 Index B, 20 Stück.\nAngebot bis 22.01.2027.");
        var teil = Assert.Single(lesung.Positionen).Felder;
        Assert.Equal(("ZB-100", "B", "20"), (Wert(teil, "zeichnungsnummer"), Wert(teil, "index"), Wert(teil, "menge")));
        Assert.All(teil.Values.SelectMany(w => w), w => Assert.Equal("Eingefügter Text, Zeile 3", w.Quelle));
        Assert.Equal(("22.01.2027", "Eingefügter Text, Zeile 4"), (lesung.Kopf["angebotsfrist"][0].Wert, lesung.Kopf["angebotsfrist"][0].Quelle));
    }

    /// <summary>Am letzten Tag gilt die Frist noch, danach wird sie nicht mehr vorgeschlagen; der Rest wird gelesen wie sonst.</summary>
    [Theory]
    [InlineData("2027-01-20", true)]
    [InlineData("2027-01-21", false)]
    public void Verstrichene_Frist_wird_nicht_vorgeschlagen(string heute, bool frist)
    {
        var lesung = Anfragetext.Lesen("bitte bieten Sie an, Anfrage-Nr. BR-77, Angebot bis 20.01.2027:", DateOnly.Parse(heute, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("BR-77", lesung.Kopf["kundenreferenz"][0].Wert);
        Assert.Equal(frist ? "20.01.2027" : null, lesung.Kopf.TryGetValue("angebotsfrist", out var werte) ? werte[0].Wert : null);
        Assert.Equal(!frist, lesung.Hinweise.Any(h => h.Contains("kein künftiges Datum", StringComparison.Ordinal)));
    }

    [Fact]
    public void Mehrdeutiges_wird_angeboten_und_nicht_entschieden()
    {
        var frist = Lesen("Dear Sir,\nplease send your quote by 02/03/2027.").Kopf["angebotsfrist"];
        Assert.Equal((2, true), (frist.Count, frist.All(f => f.Stufe == Verlaesslichkeit.Unsicher)));
        var index = Assert.Single(Lesen("Hallo,\nZeichnung ZB-100 Index B, 10 Stück\nZeichnung ZB-100 Index C ist inzwischen gültig.").Positionen).Felder["index"];
        Assert.Equal(["B", "C"], index.Select(i => i.Wert).Order());
        Assert.All(index, i => Assert.Equal(Verlaesslichkeit.Unsicher, i.Stufe));
    }

    /// <summary>Was ohne „bitte prüfen“ im Kopf steht, muss stimmen; im Zweifel wird gefragt.</summary>
    [Theory]
    [InlineData("Guten Tag,\nhiermit bestätigen wir den Eingang Ihrer Ware (Lieferschein 88231, 120 Stück Buchse).", "mengen", "88231")]
    [InlineData("Guten Tag,\nwir haben mit Rechnung Nr. 4711 und 50 Stück bekommen.", "mengen", "4711")]
    [InlineData("Hallo,\nim letzten Jahr hatten wir 1200 Stück verbraucht. Zeichnung ZB-100 und Zeichnung ZB-200 bitte anbieten.", "mengen", "1200")]
    [InlineData("Position 1\nZeichnungsnummer: 7100-22-05\nMenge: 5 Stück\n\nAbgabetermin: 19.02.2027", "wunschtermin", "19.02.2027")]
    public void Falsch_verstandene_Zahlen_stehen_nicht_im_Kopf(string text, string feld, string falsch) =>
        Assert.DoesNotContain(Lesen(text).Kopf.GetValueOrDefault(feld) ?? [], w => w.Stufe != Verlaesslichkeit.Unsicher && w.Wert.Split('/').Contains(falsch));

    [Fact]
    public void Abgabetermin_ist_die_Frist_fuer_das_Angebot() =>
        Assert.Equal("19.02.2027", Wert(Lesen("Guten Tag,\n\nAbgabetermin: 19.02.2027").Kopf, "angebotsfrist"));

    [Fact]
    public void Zwei_Fristen_in_einem_Satz_stehen_beide_zur_Wahl()
    {
        var frist = Lesen("Das Angebot für die Muster brauchen wir bis 10.02.2027, das für die Serie bis 28.02.2027.").Kopf["angebotsfrist"];
        Assert.Equal(["10.02.2027", "28.02.2027"], frist.Select(f => f.Wert).Order());
        Assert.All(frist, f => Assert.Equal(Verlaesslichkeit.Unsicher, f.Stufe));
    }

    [Theory]
    [InlineData("Hiervon benötigen wir lediglich zwei Prototypen, damit unsere Versuchsabteilung bis zum 28.02.2027 Ergebnisse hat.", Verlaesslichkeit.Wahrscheinlich)]
    [InlineData("Liefertermin: 28.02.2027", Verlaesslichkeit.Sicher)]
    [InlineData("Die Lieferung sollte spätestens am 28.02.2027 erfolgen.", Verlaesslichkeit.Sicher)]
    public void Ein_Datum_weit_weg_vom_erklaerenden_Wort_ist_zu_pruefen(string text, Verlaesslichkeit stufe) =>
        Assert.Equal(("28.02.2027", stufe), Lesen(text).Kopf["wunschtermin"] is [{ } w] ? (w.Wert, w.Stufe) : default);

    [Theory]
    [InlineData("100Cr6")]
    [InlineData("GJS-400-15")]
    public void Ein_Werkstoff_wird_nicht_zur_Zeichnungsnummer(string werkstoff)
    {
        var teil = Assert.Single(Lesen($"Bitte anbieten: Zeichnung PS-0412 in {werkstoff}, 1000 Stück.").Positionen).Felder;
        Assert.Equal(("PS-0412", werkstoff, "1000"), (Wert(teil, "zeichnungsnummer"), Wert(teil, "werkstoff"), Wert(teil, "menge")));
    }

    [Fact]
    public void Werkstoffgruppe_nimmt_die_Legierung_mit() =>
        Assert.Equal("aluminium 6061", Wert(Assert.Single(Lesen("Please quote drawing CP-771 rev B in aluminium 6061, quantity 150 pcs.").Positionen).Felder, "werkstoff"));

    [Fact]
    public void Aus_einem_Bild_gelesen_ist_nichts_sicher_und_schwache_Woerter_stehen_nur_zur_Wahl()
    {
        Anfragelesung Mit(int sicherheit) => Anfragetext.Lesen([new("bitte anbieten: Zeichnung ZB-100 Index B, 20 Stück", 1, Seite: 1, Sicherheit: sicherheit)], null, Heute, "scan.pdf", texterkennung: true);
        Assert.All(Mit(95).Positionen[0].Felder.Values, w => Assert.Equal(Verlaesslichkeit.Wahrscheinlich, w[0].Stufe));
        Assert.All(Mit(50).Positionen[0].Felder.Values, w => Assert.Equal(Verlaesslichkeit.Unsicher, w[0].Stufe));
        Assert.Equal("scan.pdf, Seite 1, Zeile 1", Mit(95).Positionen[0].Felder["menge"][0].Quelle);
    }

    [Property(MaxTest = 300)]
    public void Kein_Text_wirft_und_jeder_Wert_passt_ins_Feld(string? text)
    {
        var lesung = Lesen(text ?? "");
        Assert.All(lesung.Positionen, p => Assert.All(p.Felder.Values, w => Assert.NotEmpty(w)));
    }

    /// <summary>Bausteine echter Mails wild gemischt: trifft die Regeln öfter als reiner Zufall.</summary>
    [Property(MaxTest = 300)]
    public void Gemischte_Bausteine_werfen_nicht(int[] wahl)
    {
        ArgumentNullException.ThrowIfNull(wahl);
        string[] teile = ["Zeichnung ", "ZB-1001-01", " Index ", "B", ", ", "je ", "10", "/", " Stück", "\n", "\t", "  ", "Summe", "Von: ", "Am 08.01.2027 schrieb X:", "> ", "KW 99", "31.02.2027", "Werkstoff: ", "C45 (1.0503)", "Pos. 1: ", "GmbH", "Mit freundlichen Grüßen", "999999999999", "bis ", "Angebot ", "(", ")", "_A.pdf", "¤"];
        var text = new StringBuilder();
        foreach (var i in wahl)
        {
            text.Append(teile[(int)((uint)i % teile.Length)]);
        }
        Lesen(text.ToString());
    }

    public static TheoryData<string> Boesartig => new()
    {
        new string('a', 300_000), new string(' ', 300_000), new string('1', 300_000), string.Concat(Enumerable.Repeat("1-", 150_000)), string.Concat(Enumerable.Repeat("1 / ", 75_000)),
        string.Concat(Enumerable.Repeat("a.a@", 75_000)), string.Concat(Enumerable.Repeat("Zeichnung ", 30_000)), string.Concat(Enumerable.Repeat("je 10, 20 und ", 20_000)),
        string.Concat(Enumerable.Repeat("ZB-1001 Index A 5 Stück und ", 10_000)), string.Concat(Enumerable.Repeat("ZB-1001 Index A, 5 Stück\n", 12_000)), string.Concat(Enumerable.Repeat("a\tb\tc\n", 50_000)),
        string.Concat(Enumerable.Repeat("x  y  z\n", 37_000)), string.Concat(Enumerable.Repeat("von: a\n", 40_000)), string.Concat(Enumerable.Repeat("a-", 1000).Append("!\n")) + string.Concat(Enumerable.Repeat(string.Concat(Enumerable.Repeat("(", 1999)) + "\n", 140)),
    };

    /// <summary>
    /// Der Text kommt von fremden Absendern und wird im Host ausgewertet. Statt Sekunden zählt das Verhältnis: Doppelt so viel Text darf nicht ein Vielfaches kosten.
    /// </summary>
    [Theory]
    [MemberData(nameof(Boesartig))]
    public void Aufwand_waechst_mit_der_Laenge_nicht_mit_ihrem_Quadrat(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        static double Dauer(string t)
        {
            var beste = double.MaxValue;
            for (var i = 0; i < 3; i++)
            {
                var ab = System.Diagnostics.Stopwatch.GetTimestamp();
                Lesen(t);
                beste = Math.Min(beste, System.Diagnostics.Stopwatch.GetElapsedTime(ab).TotalMilliseconds);
            }
            return beste;
        }
        Lesen(text[..1000]);
        var (viertel, ganz) = (Dauer(text[..(text.Length / 4)]), Dauer(text));
        // Linear wäre das Vierfache, quadratisch das Sechzehnfache; der Sockel fängt das Messrauschen kurzer Läufe.
        Assert.True(ganz <= (12 * viertel) + 1000, $"„{text[..12].ReplaceLineEndings(" ")}…“: {viertel:F0} ms, vierfach {ganz:F0} ms");
    }
}
