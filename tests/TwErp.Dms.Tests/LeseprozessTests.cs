using System.Buffers.Binary;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using TwErp.Dms.Auslesen;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Dms.Tests;

/// <summary>
/// Der echte Leseprozess mit echten Dateien: liest richtig, läuft eingesperrt, und keine Datei bringt den Host aus dem Tritt. Nacheinander,
/// damit die Zeitgrenzen etwas aussagen.
/// </summary>
[Collection(nameof(LeseprozessTests))]
[CollectionDefinition(nameof(LeseprozessTests), DisableParallelization = true)]
public sealed class LeseprozessTests : IDisposable
{
    private readonly Leseprozess _prozess = Neu();

    private static Leseprozess Neu(int sekunden = 60, int megabyte = 1024, int seiten = 5) => new(new(sekunden, megabyte, seiten, 2), NullLogger<Leseprozess>.Instance);

    public void Dispose() => _prozess.Dispose();

    private static Dictionary<Zeichnungsfeld, Feldergebnis> Felder(Leseergebnis lesung, string name = "scan_0001.pdf")
    {
        Assert.Equal((Leseabbruch.Keiner, Rohbefund.Gelesen), (lesung.Abbruch, lesung.Dokument?.Befund));
        return Schriftfeldleser.Auswerten(lesung.Dokument!, name, [], lesung.Nachlesungen).Felder.ToDictionary(f => f.Feld);
    }

    [LeseprozessTheory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public async Task Zeichnung_mit_Text_wird_in_jeder_Lage_gelesen(int drehung)
    {
        var felder = Felder(await _prozess.LesenAsync(Testblatt.Zeichnung(auf: new() { Drehung = drehung }).Pdf(), "pdf", Erkennungsart.Auto));

        Assert.Equal(["MA-4711-01", "B", "Führungsbuchse", "C45 (1.0503)", "0,150 kg", "brüniert", "ISO 2768-mK", "1:2"], felder.Values.Select(f => f.Vorschlag?.Wert));
        Assert.All(felder.Values, f => Assert.Equal((Verlaesslichkeit.Sicher, Angabenherkunft.Text), (f.Vorschlag!.Verlaesslichkeit, f.Vorschlag.Herkunft)));

        // Die Fundstelle liegt auf der angezeigten Seite: Nummer bei x 169 bis 200, y 197 bis 201 mm des ungedrehten Blatts.
        var (x, y) = ((169 + 12) / 297.0, 199 / 210.0);
        var (ax, ay) = drehung switch { 90 => (1 - y, x), 180 => (1 - x, 1 - y), 270 => (y, 1 - x), _ => (x, y) };
        var stelle = felder[Zeichnungsfeld.Zeichnungsnummer].Vorschlag!.Fundstelle!;
        Assert.True(stelle.X < ax && stelle.X + stelle.Breite > ax && stelle.Y < ay && stelle.Y + stelle.Hoehe > ay, $"{drehung}: {ax:F3} {ay:F3} nicht in {stelle}");
    }

    [LeseprozessFact]
    public async Task Unterschnittenes_Leerzeichen_trennt_Woerter()
    {
        // „EN“ ist in dieser Schrift 1,389 em breit; vor einem A bleibt vom Leerzeichen nur 0,223 em (Unterschneidung von CAD und Browsern).
        const double groesse = 4;
        var blatt = Testblatt.Zeichnung(werkstoff: "").Text(109, 167, "EN", groesse).Text(109 + ((1.389 + 0.223) * groesse), 167, "AW-6082 T6", groesse);

        Assert.Equal("EN AW-6082 T6", Felder(await _prozess.LesenAsync(blatt.Pdf(), "pdf", Erkennungsart.Auto))[Zeichnungsfeld.Werkstoff].Vorschlag!.Wert);
    }

    [LeseprozessTheory]
    [InlineData(0, 2338, 1653)]
    [InlineData(90, 1653, 2338)]
    public async Task Seite_als_Bild_steht_wie_im_Betrachter(int drehung, int breite, int hoehe)
    {
        var pdf = Testblatt.Zeichnung(auf: new() { Drehung = drehung }).Pdf();
        var png = await _prozess.SeiteAsync(pdf, "pdf", 1);

        Assert.True(png.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]));
        Assert.Equal((breite, hoehe), (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20))));
        // Das eigene Bild geht als Bilddatei wieder durch den Leseprozess: Aufbau und Prüfsummen stimmen also.
        Assert.NotNull(await _prozess.SeiteAsync(png!, "png", 1));
        Assert.Null(await _prozess.SeiteAsync(pdf, "pdf", 2));
        Assert.Null(await _prozess.SeiteAsync("%PDF-1.7\nkaputt"u8.ToArray(), "pdf", 1));
        Assert.Null(await _prozess.SeiteAsync(Riesig.Value[..5000], "pdf", 1));
    }

    [LeseprozessFact]
    public async Task Bild_ohne_Text_geht_durch_die_Texterkennung_und_gilt_nie_als_sicher()
    {
        var pdf = Testblatt.Zeichnung().Pdf();
        var lesung = await _prozess.LesenAsync(pdf, "pdf", Erkennungsart.Immer);
        var felder = Felder(lesung);

        Assert.Equal(Textquelle.Texterkennung, lesung.Dokument!.Seiten[0].Quelle);
        Assert.Equal(("MA-4711-01", Angabenherkunft.Texterkennung), (felder[Zeichnungsfeld.Zeichnungsnummer].Vorschlag!.Wert, felder[Zeichnungsfeld.Zeichnungsnummer].Vorschlag!.Herkunft));
        Assert.Equal("Führungsbuchse", felder[Zeichnungsfeld.Benennung].Vorschlag!.Wert);
        Assert.DoesNotContain(felder.Values, f => f.Vorschlag?.Verlaesslichkeit == Verlaesslichkeit.Sicher);
        // Zwei Quellen sind sich einig: Nummer und Index stehen auch im Dateinamen.
        var mitName = Felder(lesung, "MA-4711-01_RevB.pdf");
        Assert.Equal(Verlaesslichkeit.Sicher, mitName[Zeichnungsfeld.Zeichnungsnummer].Vorschlag!.Verlaesslichkeit);
    }

    [LeseprozessFact]
    public async Task Unsichtbare_Textebene_eines_Scanners_gilt_als_Texterkennung()
    {
        var lesung = await _prozess.LesenAsync(Testblatt.Zeichnung(auf: new() { Unsichtbar = true }).Pdf(), "pdf", Erkennungsart.Auto);

        Assert.Equal(Textquelle.Texterkennung, lesung.Dokument!.Seiten[0].Quelle);
        Assert.DoesNotContain(Felder(lesung).Values, f => f.Vorschlag?.Verlaesslichkeit == Verlaesslichkeit.Sicher);
    }

    [LeseprozessFact]
    public async Task Step_liefert_Namen_und_Einheit_aber_keine_Masse()
    {
        const string step = """
            ISO-10303-21;
            HEADER;
            FILE_DESCRIPTION(('Halter; Entwurf'),'2;1');
            FILE_NAME('10023456_B.stp','2026-12-01T10:00:00',('Muster'),(''),'','','');
            FILE_SCHEMA(('AP214_AUTOMOTIVE_DESIGN'));
            ENDSEC;
            DATA;
            #1=( LENGTH_UNIT() NAMED_UNIT(*) SI_UNIT(.MILLI.,.METRE.) );
            #2=PRODUCT('10023456','F\X2\00FC\X0\hrung ''lang''','',(#3));
            ENDSEC;
            END-ISO-10303-21;
            """;
        var lesung = await _prozess.LesenAsync(Encoding.ASCII.GetBytes(step), "step", Erkennungsart.Auto);

        var kopf = lesung.Dokument!.Step!;
        Assert.Equal(("mm", "10023456_B.stp", "AP214_AUTOMOTIVE_DESIGN"), (kopf.Einheit, kopf.Dateiname, kopf.Schema));
        Assert.Equal(["10023456", "Führung 'lang'"], kopf.Produkte);
        var ergebnis = Stepregeln.Auswerten(kopf, "10023456_B.stp");
        Assert.Equal(("10023456", Verlaesslichkeit.Wahrscheinlich), (ergebnis.Felder[0].Vorschlag!.Wert, ergebnis.Felder[0].Vorschlag!.Verlaesslichkeit));
        Assert.Null(ergebnis.GewichtKg);

        // Zoll ist über Millimeter erklärt; beides steht dann in der Datei.
        var zoll = step.Replace("#2=", "#5=( CONVERSION_BASED_UNIT('INCH',#6) LENGTH_UNIT() NAMED_UNIT(#7) );\n#2=", StringComparison.Ordinal);
        Assert.Equal("inch", (await _prozess.LesenAsync(Encoding.ASCII.GetBytes(zoll), "step", Erkennungsart.Auto)).Dokument!.Step!.Einheit);
    }

    // --- Schutz ---

    [LeseprozessFact]
    public void Eingesperrter_Prozess_hat_kein_Netz_liest_keine_fremde_Datei_und_schreibt_nirgends()
    {
        var ordner = Directory.CreateTempSubdirectory("twerp-schutz").FullName;
        try
        {
            var geheim = Path.Combine(ordner, "geheim.json");
            File.WriteAllText(geheim, "x");
            Assert.Equal("nichts", Probe(geheim, ordner));
            if (OperatingSystem.IsWindows())
            {
                // Auch was alle Benutzer lesen dürfen, bleibt dem Leseprozess nach dem Anlauf verschlossen.
                Assert.Equal("nichts", Probe(Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts"), ordner));
            }
            Assert.Equal([geheim], Directory.GetFiles(ordner));
        }
        finally
        {
            Directory.Delete(ordner, recursive: true);
        }
    }

    private static string Probe(string datei, string ordner)
    {
        var programm = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "twerp-auslesen.exe" : "twerp-auslesen");
        using var p = GeschuetzterProzess.Starten(programm, ["schutzprobe", datei, ordner], new(TimeSpan.FromSeconds(30), 512));
        using var aus = new StreamReader(p.Ausgabe);
        var text = aus.ReadToEnd();
        Assert.Equal(0, p.Endwert(TimeSpan.FromMinutes(1))); // begrenzt nur das Warten auf ein Scheitern
        return text;
    }

    /// <summary>Unter Linux richtet der Prozess den Schutz selbst ein.</summary>
    [WindowsFact]
    public async Task Ohne_Schutz_gestartet_liest_das_Programm_nichts()
    {
        var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "twerp-auslesen.exe"), "lesen --typ pdf --seiten 1 --erkennung auto")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var prozess = System.Diagnostics.Process.Start(start)!;
        prozess.StandardInput.Close(); // sonst wartete ein Programm ohne diese Sperre endlos auf die Datei, statt den Test rot zu machen
        Assert.Empty(await prozess.StandardOutput.ReadToEndAsync());
        await prozess.WaitForExitAsync();
        Assert.Equal(77, prozess.ExitCode);
    }

    // --- Kaputte und bösartige Dateien ---

    public static TheoryData<string> Kaputt => ["leer", "nur Kopf", "Müll", "abgeschnitten", "Seite fehlt", "falscher Strom"];

    [LeseprozessTheory]
    [MemberData(nameof(Kaputt))]
    public async Task Kaputte_Dateien_enden_mit_einem_Befund(string art)
    {
        var gut = Testblatt.Zeichnung().Pdf();
        var datei = art switch
        {
            "leer" => [],
            "nur Kopf" => "%PDF-1.7\n"u8.ToArray(),
            "Müll" => [.. "%PDF-1.7\n"u8, .. Zufall(200_000)],
            "abgeschnitten" => gut[..(gut.Length / 3)],
            "Seite fehlt" => Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(gut).Replace("/Kids [3 0 R]", "/Kids [9 0 R]", StringComparison.Ordinal)),
            _ => Testblatt.Pdf(Zufall(50_000)),
        };
        var lesung = await _prozess.LesenAsync(datei, "pdf", Erkennungsart.Auto);

        Assert.True(lesung is { Abbruch: Leseabbruch.Keiner, Dokument: not null } or { Abbruch: Leseabbruch.Fehlgeschlagen }, lesung.ToString());
        Assert.False(lesung.Dokument is { } d && d.Seiten.Any(s => s.Woerter.Any(w => w.T.Contains("4711", StringComparison.Ordinal))));
    }

    private static byte[] Zufall(int laenge)
    {
        var bytes = new byte[laenge];
        new Random(4711).NextBytes(bytes);
        return bytes;
    }

    [LeseprozessFact]
    public async Task Packbombe_im_Seiteninhalt_sprengt_nur_den_Leseprozess()
    {
        // 2 GB Leerzeichen aus rund 2 MB Datei.
        var block = new byte[1024 * 1024];
        Array.Fill(block, (byte)' ');
        var bombe = Testblatt.Pdf(Encoding.ASCII.GetBytes("/X Do"), ressourcen: "/XObject << /X 6 0 R >>", objekte: Testblatt.Strom("/Type /XObject /Subtype /Form /BBox [0 0 100 100]", z =>
        {
            for (var i = 0; i < 2048; i++)
            {
                z.Write(block);
            }
        }));
        await HaeltStand(bombe, megabyte: 512);
    }

    [LeseprozessFact]
    public async Task Riesiges_Bild_sprengt_nur_den_Leseprozess()
    {
        await HaeltStand(Riesig.Value, megabyte: 512);
    }

    /// <summary>
    /// Verglichen wird mit derselben Datei ohne Frist im selben Lauf: Eine feste Sekundenzahl misst auf einem beschäftigten Rechner nur, wie beschäftigt
    /// er ist. Die Datei entsteht vor der ersten Messung; sie zu packen dauert allein länger als die Frist.
    /// </summary>
    [LeseprozessFact]
    public async Task Nach_der_Frist_ist_der_Leseprozess_beendet()
    {
        // Dieselbe Seite so oft, bis das Lesen auf diesem Rechner deutlich länger dauert als die Frist.
        var seiten = 1;
        var datei = Riesig.Value;
        var (ganz, ohneFrist, _) = await BisProzessendeAsync(datei, sekunden: 120, seiten);
        while (ganz == Leseabbruch.Keiner && ohneFrist < TimeSpan.FromSeconds(3) && seiten < 64)
        {
            seiten *= 2;
            datei = MitSeiten(Riesig.Value, seiten);
            (ganz, ohneFrist, _) = await BisProzessendeAsync(datei, sekunden: 120, seiten);
        }
        Assert.Equal(Leseabbruch.Keiner, ganz);
        Assert.True(ohneFrist >= TimeSpan.FromSeconds(3), $"Auch {seiten} Seiten sind zu schnell gelesen, um die Frist zu prüfen: {ohneFrist}");
        // Erlaubt ist ein Bruchteil der Lesezeit über die Frist hinaus. Die Rechenzeitgrenze des Betriebssystems ist nur das Netz darunter und griffe erst nach der doppelten Frist.
        // Gezählt ab dem Augenblick, in dem eine gleiche Uhr daneben abläuft: Unter Volllast kommt jeder Zeitgeber zu spät, das ist nicht der Leseprozess.
        // Bis zu drei Versuche: Ein Aussetzer des Rechners trifft nicht jeden, ein Prozess, der zu spät beendet wird, ist es immer.
        List<TimeSpan> ueberzogen = [];
        while (ueberzogen.Count < 3 && !ueberzogen.Exists(d => d < 0.15 * ohneFrist))
        {
            var (abbruch, mitFrist, frist) = await BisProzessendeAsync(datei, sekunden: 1, seiten);
            Assert.Equal(Leseabbruch.ZuLange, abbruch);
            ueberzogen.Add(mitFrist - frist!.Value);
        }
        Assert.True(ueberzogen[^1] < 0.15 * ohneFrist, $"Beendet erst {string.Join("; ", ueberzogen)} nach der Frist; ohne Frist dauert das Lesen {ohneFrist}");
    }

    /// <summary>
    /// Dauer vom Aufruf bis zum Ende des Leseprozesses und Ablauf einer gleich langen Uhr daneben. Das Ende meldet der Prozess selbst an einen eigenen
    /// Thread; die Prozessliste abzufragen dauert auf einem beschäftigten Rechner lange und zählte sonst mit.
    /// </summary>
    private static async Task<(Leseabbruch Abbruch, TimeSpan Dauer, TimeSpan? Frist)> BisProzessendeAsync(byte[] datei, int sekunden, int seiten)
    {
        using var prozess = Neu(sekunden, seiten: seiten);
        var uhr = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan? abgelaufen = null;
        var ende = TimeSpan.Zero;
        using var frist = new CancellationTokenSource();
        using var stempel = frist.Token.Register(() => abgelaufen = uhr.Elapsed);
        using var fertig = new CancellationTokenSource();
        var waechter = new Thread(() =>
        {
            List<System.Diagnostics.Process> laufend;
            while ((laufend = Leseprozesse()).Count == 0 && !fertig.IsCancellationRequested)
            {
                Thread.Sleep(5);
            }
            foreach (var p in laufend)
            {
                using (p)
                {
                    p.WaitForExit();
                    ende = uhr.Elapsed;
                }
            }
        });
        waechter.IsBackground = true;
        waechter.Start();
        frist.CancelAfter(TimeSpan.FromSeconds(sekunden));
        var abbruch = (await prozess.LesenAsync(datei, "pdf", Erkennungsart.Auto)).Abbruch;
        await fertig.CancelAsync();
        Assert.True(waechter.Join(TimeSpan.FromMinutes(3)), "Der Leseprozess endet nicht.");
        Assert.True(ende > TimeSpan.Zero, "Der Leseprozess war nicht zu sehen.");
        // Ein zweiter, den der Wächter nicht kannte, zählt mit.
        while (Leseprozesse() is { Count: > 0 } rest)
        {
            rest.ForEach(p => p.Dispose());
            Assert.True(uhr.Elapsed < TimeSpan.FromMinutes(3), "Der Leseprozess endet nicht.");
            await Task.Delay(20);
            ende = uhr.Elapsed;
        }
        return (abbruch, ende, abgelaufen);
    }

    /// <summary>Nur die aus dem eigenen Programmordner: Eine andere Arbeitskopie liest womöglich gerade auch.</summary>
    private static List<System.Diagnostics.Process> Leseprozesse() => [.. System.Diagnostics.Process.GetProcessesByName("twerp-auslesen").Where(p =>
    {
        try
        {
            if (p.MainModule?.FileName.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase) == true)
            {
                return true;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // endet gerade
        }
        p.Dispose();
        return false;
    })];

    /// <summary>60.000 x 60.000 Bildpunkte in Farbe, entpackt über 10 GB; die Hälfte davon ist wirklich da und kostet Sekunden.</summary>
    private static readonly Lazy<byte[]> Riesig = new(() =>
    {
        var zeile = new byte[60_000 * 3];
        return Testblatt.Pdf(Encoding.ASCII.GetBytes("842 0 0 595 0 0 cm /X Do"), ressourcen: "/XObject << /X 6 0 R >>",
            objekte: Testblatt.Strom("/Type /XObject /Subtype /Image /Width 60000 /Height 60000 /ColorSpace /DeviceRGB /BitsPerComponent 8", z =>
            {
                for (var i = 0; i < 30_000; i++)
                {
                    z.Write(zeile);
                }
            }));
    });

    [LeseprozessFact]
    public async Task Verschachtelte_Formulare_halten_nichts_auf()
    {
        await HaeltStand(Verschachtelt());
    }

    private static byte[] Verschachtelt()
    {
        // Jede Ebene ruft die nächste zwanzigmal auf: 20 hoch 9 Aufrufe.
        var ebenen = Enumerable.Range(0, 9).Select(i => Testblatt.Strom(
            $"/Type /XObject /Subtype /Form /BBox [0 0 842 595] /Resources << /XObject << /X {7 + i} 0 R >> /Font << /F 5 0 R >> >>",
            Encoding.ASCII.GetBytes(i == 8 ? "0 0 m 800 500 l S" : string.Concat(Enumerable.Repeat("/X Do ", 20))))).ToArray();
        return Testblatt.Pdf(Encoding.ASCII.GetBytes("/X Do"), ressourcen: "/XObject << /X 6 0 R >>", objekte: ebenen);
    }

    [LeseprozessFact]
    public async Task Unsinnige_Blattgroesse_und_Seitenzahl()
    {
        var gross = await _prozess.LesenAsync(Testblatt.Pdf("BT /F 12 Tf 10 10 Td (Text) Tj ET"u8.ToArray(), 1e7, 1e7), "pdf", Erkennungsart.Auto);
        Assert.True(gross.Dokument is null || gross.Dokument.Seiten.All(s => s.Woerter.Count == 0));

        // Dieselbe Seite tausendmal; gelesen werden höchstens die erlaubten.
        var lesung = await _prozess.LesenAsync(MitSeiten(Testblatt.Zeichnung().Pdf(), 1000), "pdf", Erkennungsart.Auto);
        Assert.True(lesung.Dokument is null || lesung.Dokument.Seiten.Count <= 5);
    }

    /// <summary>Früher lief der Speicher ganz voll: Windows öffnete ein Fehlerfenster, und der Prozess hing bis zur Frist. Linux begrenzt den Adressraum und kennt kein Fenster.</summary>
    [WindowsFact]
    public async Task Voller_Speicher_beendet_den_Prozess_vor_der_Frist()
    {
        using var prozess = Neu(sekunden: 60, megabyte: 512);
        Assert.Equal(Leseabbruch.Fehlgeschlagen, (await prozess.LesenAsync(Verschachtelt(), "pdf", Erkennungsart.Auto)).Abbruch);
    }

    /// <summary>Dieselbe Datei, ihre einzige Seite mehrfach.</summary>
    private static byte[] MitSeiten(byte[] pdf, int anzahl) => Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(pdf).Replace(
        "/Kids [3 0 R] /Count 1", $"/Kids [{string.Join(' ', Enumerable.Repeat("3 0 R", anzahl))}] /Count {anzahl}", StringComparison.Ordinal));

    /// <summary>Endet in begrenzter Zeit mit einem Abbruch oder Befund, der Host bleibt klein und liest danach weiter.</summary>
    private static async Task HaeltStand(byte[] datei, int megabyte = 1024)
    {
        const int sekunden = 20;
        using var prozess = Neu(sekunden, megabyte);
        var vorher = GC.GetTotalMemory(forceFullCollection: true);
        // Eine gleich lange Frist daneben: Kommt auf einem beschäftigten Rechner jeder Zeitgeber zu spät, liegt das nicht am Leseprozess.
        var uhr = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan? abgelaufen = null;
        using var frist = new CancellationTokenSource(TimeSpan.FromSeconds(sekunden));
        using var stempel = frist.Token.Register(() => abgelaufen = uhr.Elapsed);
        var lesung = await prozess.LesenAsync(datei, "pdf", Erkennungsart.Auto);
        var ueberzogen = uhr.Elapsed - (abgelaufen ?? uhr.Elapsed);

        Assert.NotEqual(Leseabbruch.NichtVerfuegbar, lesung.Abbruch);
        // Ungebremst liefe es Stunden. Wie bald nach der Frist Schluss ist, prüft „Nach_der_Frist…“; hier zählt nur, dass sie greift.
        Assert.True(ueberzogen < TimeSpan.FromSeconds(60), $"dauerte {ueberzogen} länger als die Frist");
        Assert.True(GC.GetTotalMemory(forceFullCollection: true) - vorher < 200L * 1024 * 1024, "Der Host hält Speicher der Bombe.");
        // Dieselbe Instanz liest danach eine gewöhnliche Zeichnung. Auf einem beschäftigten Rechner kann auch die an der Frist scheitern, aber nicht dreimal.
        var danach = await prozess.LesenAsync(Testblatt.Zeichnung().Pdf(), "pdf", Erkennungsart.Auto);
        for (var i = 0; i < 2 && danach.Abbruch == Leseabbruch.ZuLange; i++)
        {
            danach = await prozess.LesenAsync(Testblatt.Zeichnung().Pdf(), "pdf", Erkennungsart.Auto);
        }
        Assert.Equal("MA-4711-01", Felder(danach)[Zeichnungsfeld.Zeichnungsnummer].Vorschlag!.Wert);
    }

    [LeseprozessFact]
    public async Task Frist_und_Abbruch_durch_den_Aufrufer_beenden_den_Prozess()
    {
        using var abbruch = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _prozess.LesenAsync(Testblatt.Zeichnung().Pdf(), "pdf", Erkennungsart.Immer, abbruch.Token));
        Assert.Equal(Leseabbruch.Keiner, (await _prozess.LesenAsync(Testblatt.Zeichnung().Pdf(), "pdf", Erkennungsart.Auto)).Abbruch);
    }

    [Fact]
    public async Task Fehlendes_Programm_heisst_nicht_verfuegbar()
    {
        using var ohne = new Leseprozess(new(10, 512, 1, 1), NullLogger<Leseprozess>.Instance) { Ordner = Path.GetTempPath() };
        Assert.Equal(Leseabbruch.NichtVerfuegbar, (await ohne.LesenAsync([], "pdf", Erkennungsart.Auto)).Abbruch);
    }
}
