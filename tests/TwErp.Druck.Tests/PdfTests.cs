using System.Diagnostics;
using System.Text;
using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Persistenz;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace TwErp.Druck.Tests;

/// <summary>Das fertige PDF: Inhalt gegen den Beleg gelesen, gleiche Daten gleiche Datei, Schriften eingebettet, Zeit und Speicher.</summary>
public sealed class PdfTests(ITestOutputHelper ausgabe)
{
    private const string Sonderfall = "Schweißbaugruppe Größe 2 ÄÖÜß € m² µ Ø 12 ± 0,1 „Platte“ (a) \\ ) ( <</OpenAction>> endstream";

    /// <summary>Was einen Betrachter etwas tun oder laden ließe, dazu der Zeitstempel.</summary>
    private static readonly string[] Unerwuenscht = ["/JavaScript", "/JS", "/URI", "/OpenAction", "/Launch", "/EmbeddedFile", "/Annots", "/CreationDate"];

    internal static List<string> Seiten(byte[] pdf)
    {
        using var d = PdfDocument.Open(pdf);
        return [.. d.GetPages().Select(s => string.Join('\n', s.Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).OrderByDescending(g => g.Key).Select(g => string.Concat(g.OrderBy(l => l.StartBaseLine.X).Select(l => l.Value)))).Replace('\u00A0', ' '))];
    }

    [Fact]
    public void Text_im_PDF_ist_lesbar_und_vollstaendig()
    {
        var beleg = Belege.Viele(80) with { Kopftext = Sonderfall, Fusstext = "Łódź, Dvořák, Ω, Київ" };
        var seiten = Seiten(Belege.Pdf(beleg));
        var alles = string.Join('\n', seiten);
        Assert.All(beleg.Positionen, p =>
        {
            Assert.Contains(p.Unterzeilen[0], alles, StringComparison.Ordinal);
            Assert.Contains(Belegsatz.Geld(p.Mengen[0].Wert, "EUR", Belegsprache.De).Replace('\u00A0', ' '), alles, StringComparison.Ordinal);
        });
        Assert.Contains(Sonderfall, seiten[0], StringComparison.Ordinal);
        Assert.Contains("Łódź, Dvořák, Ω, Київ", seiten[^1], StringComparison.Ordinal);
        Assert.Contains($"Seite {seiten.Count} von {seiten.Count}", seiten[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gleiche_Daten_ergeben_dieselbe_Datei_andere_eine_andere()
    {
        var kopf = Belege.Absender with { Logo = DruckDemodaten.Demologo() };
        var erste = Belege.Pdf(Belege.Viele(20), kopf);
        await Task.Delay(1100); // ein Zeitstempel fiele spätestens jetzt auf
        Assert.Equal(erste, Belege.Pdf(Belege.Viele(20), kopf));
        Assert.All(await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Belege.Pdf(Belege.Viele(20), kopf)))), p => Assert.Equal(erste, p));

        static string Kennung(byte[] pdf) => Encoding.Latin1.GetString(pdf)[^400..].Split("/ID")[1].Split(']')[0];
        Assert.NotEqual(Kennung(erste), Kennung(Belege.Pdf(Belege.Viele(20) with { Nummer = "A-1002" }, kopf)));
    }

    [Fact]
    public void Schriften_sind_eingebettet_und_nichts_ist_aktiv_oder_extern()
    {
        var pdf = Belege.Pdf(Belege.Viele(3) with { Kopftext = "http://example.com/x /JavaScript /URI", Zustand = Belegzustand.Muster });
        using var d = PdfDocument.Open(pdf);
        Assert.All(d.GetPages().SelectMany(s => s.Letters), l => Assert.StartsWith("IBMPlexSans", l.FontName, StringComparison.Ordinal));
        var roh = Encoding.Latin1.GetString(pdf);
        Assert.Contains("/FontFile2", roh, StringComparison.Ordinal);
        Assert.Contains("/ToUnicode", roh, StringComparison.Ordinal);
        Assert.All(Unerwuenscht, w => Assert.DoesNotContain(w, roh, StringComparison.Ordinal));
        Assert.Equal(("Angebot A-1001", "TW-ERP"), (d.Information.Title, d.Information.Producer));
    }

    [Fact]
    public void Mehr_als_250_verschiedene_Zeichen_eines_Bereichs_bleiben_lesbar()
    {
        var alle = string.Concat(Enumerable.Range(0x21, 0x2500).Select(z => (char)z).Where(z => Belegsatz.Saeubern($"{z}", []) == $"{z}"));
        Assert.True(alle.Length > 500);
        var gelesen = Seiten(Belege.Pdf(Belege.Viele(1) with { Kopftext = string.Join('\n', alle.Chunk(40).Select(c => new string(c))) }))[0].ToHashSet();
        Assert.Equal("", string.Concat(alle.Where(z => z != '\u00A0' && !gelesen.Contains(z))));
    }

    [Fact]
    public void Logo_steht_einmal_in_der_Datei_und_nur_auf_der_ersten_Seite()
    {
        using var d = PdfDocument.Open(Belege.Pdf(Belege.Viele(60), Belege.Absender with { Logo = DruckDemodaten.Demologo() }));
        Assert.Equal([1, .. Enumerable.Repeat(0, d.NumberOfPages - 1)], d.GetPages().Select(s => s.GetImages().Count()));
    }

    [Fact]
    public void Ohne_Firmendaten_nur_Entwurf_und_Muster()
    {
        var endgueltig = Belegdruck.Erzeugen(Belege.Viele(1), Absender.Leer, Belege.OhneEinheiten, false);
        Assert.Null(endgueltig.Pdf);
        Assert.Contains("Es fehlt: Sitz (§ 35a GmbHG), Pflege unter OX02.", endgueltig.Fehler);
        Assert.Equal(endgueltig.Fehlend.Count, endgueltig.Fehler.Count);
        Assert.Contains(new("Sitz", "§ 35a GmbHG", "#/t/OX02?feld=sitz"), endgueltig.Fehlend);
        var entwurf = Belegdruck.Erzeugen(Belege.Viele(1) with { Zustand = Belegzustand.Entwurf }, Absender.Leer, Belege.OhneEinheiten, false);
        Assert.NotNull(entwurf.Pdf);
        Assert.Equal(endgueltig.Fehlend, entwurf.Fehlend);
        Assert.Subset(entwurf.Hinweise.ToHashSet(), endgueltig.Fehler.ToHashSet());
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(entwurf.Pdf)), entwurf.Pruefsumme);
    }

    [Theory]
    [InlineData(Belegzustand.Endgueltig, 1, "DEMOBELEG_Rechnung_R-1-26.pdf", "DEMOBELEG – kein gültiger Beleg")]
    [InlineData(Belegzustand.Entwurf, 2, "DEMOBELEG_Rechnung_R-1-26_V2_Entwurf.pdf", "DEMOBELEG – Entwurf – kein gültiger Beleg")]
    [InlineData(Belegzustand.Muster, 1, "DEMOBELEG_Rechnung_R-1-26_Muster.pdf", "DEMOBELEG – Muster mit erfundenen Daten – kein gültiger Beleg")]
    public void Demobeleg_steht_auf_jeder_Seite_im_Namen_und_in_den_Metadaten(Belegzustand zustand, int version, string dateiname, string zeile)
    {
        var beleg = Belege.Rechnung(Belege.Viele(60)) with { Nummer = "R-1/26", Zustand = zustand, Version = version };
        var absender = Belege.Absender with { Firma = Belege.Absender.Firma with { UstIdNr = "DE000000003" } };
        var demo = Belegdruck.Erzeugen(beleg, absender, Belege.OhneEinheiten, true);
        Assert.Equal((true, dateiname), (demo.Demobeleg, demo.Dateiname));
        var seiten = Seiten(demo.Pdf!);
        Assert.True(seiten.Count > 1);
        Assert.All(seiten, s => Assert.Equal(zeile, s.Split('\n')[0]));
        using var d = PdfDocument.Open(demo.Pdf!);
        // Der große Aufdruck läuft schräg, jede Glyphe hat ihre eigene Grundlinie.
        Assert.All(d.GetPages(), s => Assert.Equal("DEMOBELEG", string.Concat(s.Letters.Where(l => l.PointSize > 40).Select(l => l.Value))));
        Assert.StartsWith("DEMOBELEG – Rechnung R-1/26", d.Information.Title, StringComparison.Ordinal);
        Assert.Equal(("DEMOBELEG – kein gültiger Beleg", "DEMOBELEG"), (d.Information.Subject, d.Information.Keywords));

        var echt = Belegdruck.Erzeugen(beleg, absender, Belege.OhneEinheiten, false);
        Assert.Equal((false, dateiname["DEMOBELEG_".Length..]), (echt.Demobeleg, echt.Dateiname));
        Assert.DoesNotContain("DEMOBELEG", Encoding.Latin1.GetString(echt.Pdf!) + string.Concat(Seiten(echt.Pdf!)), StringComparison.Ordinal);
    }

    /// <summary>Mit <c>TWERP_BELEGPROBEN=&lt;Ordner&gt;</c> liegen die Proben danach dort zum Ansehen.</summary>
    [Theory]
    [InlineData("muster-kurz", 1)]
    [InlineData("muster-kurz-en", 1)]
    [InlineData("muster-lang", 7)]
    [InlineData("muster-staffel", 1)]
    [InlineData("ohne-logo", 1)]
    [InlineData("sonderzeichen", 3)]
    [InlineData("entwurf", 1)]
    [InlineData("demobeleg", 1)]
    [InlineData("zuschnitt-alternative", 2)]
    public void Proben(string name, int seiten)
    {
        var demo = new Absender(DruckDemodaten.Demofirma, [DruckDemodaten.Demobank], new(Kopfzeilen: "Alle Angaben auf diesem Briefkopf sind Beispiele.", Zusatz: "Beispielangaben. Pflichtangaben vor dem ersten echten Beleg fachkundig prüfen."), DruckDemodaten.Demologo());
        const string kopftext = "Vielen Dank für Ihre Anfrage MUSTER-4711.\nWir bieten Ihnen an:";
        const string fusstext = "Das Angebot ist gültig bis 14.02.2026.\nIhr Ansprechpartner: Alex Beispiel\n\nBeispieltext, vor der Verwendung fachkundig prüfen.";
        Beleg Muster(Musterumfang u, Belegsprache s = Belegsprache.De) => s == Belegsprache.De ? Musterbeleg.Erzeugen(u, s, kopftext, fusstext)
            : Musterbeleg.Erzeugen(u, s, "Thank you for your enquiry MUSTER-4711.\nWe are pleased to offer:", "This offer is valid until 14 Feb 2026.\n\nSample text, have it reviewed before use.");
        // Hauptposition 60 passte noch auf Seite 1, ihre Alternative 70 nicht mehr: Beide stehen auf Seite 2. Summe: 5 × 916,00 + 811,20 = 5.391,20 €, mit 25,00 € Fracht 5.416,20 €.
        Beleg Umbruch(Beleg b) => b with
        {
            Positionen = [.. Enumerable.Range(1, 5).Select(i => b.Positionen[0] with { Nummer = $"{i * 10}" }), b.Positionen[1] with { Nummer = "60" }, b.Positionen[2] with { Nummer = "70", AlternativeZu = "60" }],
            Summe = [b.Summe[0] with { Betrag = 5391.20m }, b.Summe[1], b.Summe[2] with { Betrag = 5416.20m }],
        };
        var (beleg, kopf) = name switch
        {
            "zuschnitt-alternative" => (Umbruch(Muster(Musterumfang.Kurz)), demo),
            "muster-kurz" => (Muster(Musterumfang.Kurz), demo),
            "muster-kurz-en" => (Muster(Musterumfang.Kurz, Belegsprache.En), demo),
            "muster-lang" => (Muster(Musterumfang.Lang), demo),
            "muster-staffel" => (Muster(Musterumfang.Staffel), demo),
            "entwurf" => (Muster(Musterumfang.Kurz) with { Zustand = Belegzustand.Entwurf, Version = 2 }, demo),
            "demobeleg" => (Muster(Musterumfang.Kurz) with { Zustand = Belegzustand.Endgueltig, Nummer = "A-1001" }, demo),
            "ohne-logo" => (Muster(Musterumfang.Kurz) with { Zustand = Belegzustand.Endgueltig }, demo with { Logo = null }),
            _ => (Belege.Angebot([
                Belege.Position(10, Sonderfall, Belege.Zeile(12.5m, 1234.567891m, 1, "M2")) with { Unterzeilen = ["Zeichnung ÄÖÜ-4711/ß, Index B", "⌀ 12 ≤ 13, 漢字 und 😀 werden ersetzt"] },
                Belege.Position(20, new string('W', 200) + " " + string.Join(' ', Enumerable.Repeat("Donaudampfschifffahrtsgesellschaftskapitän", 6)), Belege.Zeile(99999.999m, 98765.43m, 1000, "KG")),
                Belege.Position(30, "Textposition über die ganze Breite: Łódź, Dvořák, Ω, Київ. " + string.Concat(Enumerable.Repeat("Freimaßtoleranzen nach Zeichnung, Kanten gebrochen. ", 12))),
                Belege.Position(40, string.Join(' ', Enumerable.Range(1, 170).Select(i => $"Langtext{i}")), Belege.Zeile(1, 999999999.99m)),
            ]) with
            { Kopftext = Sonderfall, Fusstext = "Zeile\n\nnach Leerzeile" }, demo),
        };
        var e = Belegdruck.Erzeugen(beleg, kopf, Belege.OhneEinheiten, name == "demobeleg");
        Assert.True(e.Pdf is not null, string.Join(" ", e.Fehler));
        Belege.Ansehen(name, e.Pdf);
        Assert.Equal(seiten, e.Seiten);
    }

    /// <summary>Großzügige Grenze, gemessen an einem Zehntel des Belegs statt in Sekunden: hält nur einen groben Rückschritt auf; die gemessenen Werte stehen in docs/ENTWICKLUNG.md „Belegdruck“.</summary>
    [Fact]
    public async Task Zweihundert_Positionen_auch_zehnmal_zugleich()
    {
        var kopf = Belege.Absender with { Logo = DruckDemodaten.Demologo() };
        Belege.Pdf(Belege.Viele(5), kopf);
        var uhr = Stopwatch.StartNew();
        var klein = Enumerable.Range(0, 3).Min(_ =>
        {
            uhr.Restart();
            Belege.Pdf(Belege.Viele(20), kopf);
            return uhr.Elapsed;
        });
        var vorher = GC.GetAllocatedBytesForCurrentThread();
        uhr.Restart();
        var pdf = Belege.Pdf(Belege.Viele(200), kopf);
        ausgabe.WriteLine($"200 Positionen: {uhr.ElapsedMilliseconds} ms (20 Positionen {klein.TotalMilliseconds:0} ms), {pdf.Length / 1024} KB, {Seiten(pdf).Count} Seiten, {(GC.GetAllocatedBytesForCurrentThread() - vorher) / 1048576} MB angefordert (mit Zurücklesen)");
        Assert.True(uhr.Elapsed < (100 * klein) + TimeSpan.FromSeconds(1), $"{uhr.Elapsed}, ein Zehntel davon {klein}");

        GC.Collect();
        var belegt = GC.GetTotalMemory(true);
        long spitze = 0;
        using var ende = new CancellationTokenSource();
        var wache = Task.Run(async () =>
        {
            while (!ende.IsCancellationRequested)
            {
                spitze = Math.Max(spitze, GC.GetTotalMemory(false));
                await Task.Delay(2);
            }
        });
        uhr.Restart();
        var alle = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => Belege.Pdf(Belege.Viele(200), kopf))));
        ausgabe.WriteLine($"10 zugleich: {uhr.ElapsedMilliseconds} ms, Spitze {(spitze - belegt) / 1048576} MB über Ruhe");
        await ende.CancelAsync();
        await wache;
        Assert.True(uhr.Elapsed < (1000 * klein) + TimeSpan.FromSeconds(1), $"{uhr.Elapsed}, ein Hundertstel davon {klein}");
        Assert.All(alle, p => Assert.Equal(pdf, p));
    }
}
