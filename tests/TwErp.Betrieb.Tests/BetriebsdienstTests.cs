using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwErp.Betrieb.Plattform;
using TwErp.Betrieb.Vertrag;

namespace TwErp.Betrieb.Tests;

/// <summary>
/// Betriebsdienst (Paket 7a) mit simulierten Diensten und echten Dateien: Aufträge annehmen und ablehnen, Fortschritt und Ergebnis,
/// Rückfall, Stromausfall in jedem Schritt, Selbstaktualisierung. „Neuer Dienst“ heißt: neuer Prozess mit demselben Ordner.
/// </summary>
public sealed class BetriebsdienstTests : IDisposable
{
    private const string Alt = "2026.12.1";
    private const string Neu = "2026.12.2";

    private readonly Testinstallation _t = new();
    private readonly FakeVeroeffentlichungen _quelle = new();
    private readonly List<string> _log = [];

    public void Dispose() => _t.Dispose();

    /// <summary>Kurz wartet nur, wer eine festgehaltene Datei prüft; sonst hielte ein beschäftigter Rechner jeden Auftrag für festgehalten.</summary>
    private Betriebsdienst Dienst(IAuftragsablage? ablage = null, Dienstkonfiguration? konfig = null) =>
        new(_t.Layout, _t.Werkzeuge, konfig ?? new Dienstkonfiguration(), _quelle, ablage ?? Ablage, Alt, _log.Add) { Lesezeit = TimeSpan.FromSeconds(ablage is null ? 60 : 2) };

    /// <summary>Unter Windows die echte Ablage mit Prüfung am Handle.</summary>
    private static IAuftragsablage Ablage => OperatingSystem.IsWindows() ? new WindowsAuftragsablage() : OperatingSystem.IsLinux() ? new LinuxAuftragsablage() : new EinfacheAuftragsablage();

    private async Task BeideAsync()
    {
        await _t.EingerichtetAsync("dev");
        await _t.EingerichtetAsync("prod");
        _t.Veroeffentlichen(Neu);
    }

    private Updateauftrag Auftrag(string umgebung, string version = Neu, string art = Auftragsart.Aktualisieren) =>
        new(Auftragsformat.Nummer, Guid.NewGuid().ToString("N"), art, umgebung, version, "chef", _t.Uhr.GetUtcNow());

    private string Ordner(string umgebung) => Betriebsordner.Auftraege(_t.Layout.Betrieb, umgebung);

    private void Ablegen(Updateauftrag auftrag, string? ordner = null) =>
        File.WriteAllBytes(Path.Combine(Ordner(ordner ?? auftrag.Umgebung), Auftragsformat.Dateiname(auftrag.Kennung)), Auftragsformat.Schreiben(auftrag));

    private Betriebszustand Zustand(string umgebung) => Zustandsformat.Lesen(Betriebsordner.Zustandsdatei(_t.Layout.Betrieb, umgebung))!;

    private void NichtsGeschehen(string umgebung, string version = Alt)
    {
        Assert.Equal(version, _t.Aktiv(umgebung));
        Assert.DoesNotContain(_t.Host.Aufrufe, a => a == "migrieren " + Neu);
        Assert.Empty(Directory.GetFiles(_t.Layout.Sicherungen(umgebung)));
        Assert.Empty(Directory.GetFiles(Ordner(umgebung)));
    }

    // ---------- Ablauf ----------

    [Fact]
    public async Task Auftrag_aktualisiert_erst_Dev_dann_Prod_und_meldet_Schritte_und_Ergebnis()
    {
        await BeideAsync();
        var schritte = new List<string>();
        _t.Dienste.Vorher = a => schritte.Add($"{a}: {Zustand("dev").Lauf?.Schritt}");
        var dienst = Dienst();
        var auftrag = Auftrag("dev");
        Ablegen(auftrag);

        // Prod gibt es: der Dienst selbst bleibt nach einem Dev-Update bei seiner Version.
        Assert.False(await dienst.TaktAsync());

        Assert.Equal(Neu, _t.Aktiv("dev"));
        Assert.Equal(Alt, _t.Aktiv("prod"));
        Assert.Equal(["stoppen TwErp-dev: stoppen", "starten TwErp-dev: starten"], schritte);
        var dev = Zustand("dev");
        Assert.Equal((auftrag.Kennung, Alt, Neu, "chef", Laufergebnis.Erfolgreich), (dev.Lauf!.Kennung, dev.Lauf.Von, dev.Lauf.Auf, dev.Lauf.Benutzer, dev.Lauf.Ergebnis));
        Assert.NotNull(dev.Lauf.Ende);
        Assert.Contains(Neu, dev.InDevGelaufen);
        Assert.Null(dev.Stoerung);
        // Prod erfährt den Stand von Dev, aber nicht, wer dort was gestartet hat.
        Assert.Null(Zustand("prod").Lauf);
        Assert.Equal(Neu, Zustand("prod").Umgebungen.Single(u => u.Kennung == "dev").Aktiv);
        Assert.Contains(_log, z => z.Contains("Auftrag von chef", StringComparison.Ordinal));
        Assert.Empty(Directory.GetFiles(Ordner("dev")));

        _t.Dienste.Vorher = null;
        Ablegen(Auftrag("prod"));
        Assert.True(await dienst.TaktAsync());

        Assert.Equal(Neu, _t.Aktiv("prod"));
        Assert.Equal(Laufergebnis.Erfolgreich, Zustand("prod").Lauf!.Ergebnis);
    }

    [Fact]
    public async Task Nach_dem_Update_von_Prod_liegt_die_neue_Programmkopie_bereit_und_die_alte_bleibt()
    {
        await BeideAsync();
        Assert.Equal(Alt, Path.GetFileName(_t.Verknuepfung.Ziel(_t.Layout.BetriebAktuell)));
        var dienst = Dienst();
        Ablegen(Auftrag("dev"));
        Assert.False(await dienst.TaktAsync());
        Assert.Equal(Alt, Path.GetFileName(_t.Verknuepfung.Ziel(_t.Layout.BetriebAktuell)));

        Ablegen(Auftrag("prod"));
        Assert.True(await dienst.TaktAsync());

        Assert.Equal(Neu, Path.GetFileName(_t.Verknuepfung.Ziel(_t.Layout.BetriebAktuell)));
        Assert.Equal([Alt, Neu], Directory.GetDirectories(_t.Layout.BetriebProgramme).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.True(File.Exists(Path.Combine(_t.Layout.BetriebAktuell, Layout.BetriebExe)));
        Assert.False(Directory.Exists(Path.Combine(_t.Layout.BetriebAktuell, "wwwroot")));
        // Der neu gestartete Dienst ist schon aktuell und startet nicht im Kreis.
        Assert.False(await Dienst().TaktAsync());
    }

    [Fact]
    public async Task Startet_die_neue_Programmkopie_nicht_bleibt_der_Dienst_bei_der_alten()
    {
        await BeideAsync();
        await _t.Ablauf.AktualisierenAsync("dev", Neu);
        _t.Host.FalscheBetriebsversion = "0.0.0";
        Ablegen(Auftrag("prod"));

        Assert.False(await Dienst().TaktAsync());

        Assert.Equal(Neu, _t.Aktiv("prod"));
        Assert.Equal(Laufergebnis.Erfolgreich, Zustand("prod").Lauf!.Ergebnis);
        Assert.Equal(Alt, Path.GetFileName(_t.Verknuepfung.Ziel(_t.Layout.BetriebAktuell)));
        Assert.Contains(_log, z => z.StartsWith("Betriebsdienst nicht aktualisiert", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Gescheitertes_Update_meldet_Rueckfall_mit_Grund_und_Prod_bleibt_gesperrt()
    {
        await BeideAsync();
        _t.Gesundheit.Kaputt.Add(Neu);
        var dienst = Dienst();
        Ablegen(Auftrag("dev"));

        await dienst.TaktAsync();

        var lauf = Zustand("dev").Lauf!;
        Assert.Equal(Laufergebnis.Rueckfall, lauf.Ergebnis);
        Assert.Contains("Health-Check", lauf.Grund, StringComparison.Ordinal);
        Assert.Equal(Alt, _t.Aktiv("dev"));
        Assert.True(_t.Dienste.Laufend["TwErp-dev"]);
        Ablegen(Auftrag("prod"));
        await dienst.TaktAsync();
        Assert.Equal(Laufergebnis.Abgelehnt, Zustand("prod").Lauf!.Ergebnis);
        Assert.Equal(Alt, _t.Aktiv("prod"));
    }

    [Fact]
    public async Task Falsche_Pruefsumme_und_fehlendes_Paket_aendern_nichts()
    {
        await _t.EingerichtetAsync("dev");
        _t.Veroeffentlichen(Neu, falschePruefsumme: true);
        var dienst = Dienst();
        Ablegen(Auftrag("dev"));
        await dienst.TaktAsync();
        Assert.Equal(Laufergebnis.Unveraendert, Zustand("dev").Lauf!.Ergebnis);
        Assert.Contains("Prüfsumme", Zustand("dev").Lauf!.Grund, StringComparison.Ordinal);
        NichtsGeschehen("dev");

        Ablegen(Auftrag("dev", "2026.12.9"));
        await dienst.TaktAsync();
        Assert.Equal(Laufergebnis.Unveraendert, Zustand("dev").Lauf!.Ergebnis);
        NichtsGeschehen("dev");
    }

    // ---------- Ablehnungen ----------

    [Fact]
    public async Task Prod_ohne_erfolgreichen_Dev_Lauf_oder_nach_Verlassen_in_Dev_wird_abgelehnt()
    {
        await BeideAsync();
        var dienst = Dienst();
        Ablegen(Auftrag("prod"));
        await dienst.TaktAsync();
        Assert.Equal(Laufergebnis.Abgelehnt, Zustand("prod").Lauf!.Ergebnis);
        Assert.Contains("in Dev erfolgreich", Zustand("prod").Lauf!.Grund, StringComparison.Ordinal);
        NichtsGeschehen("prod");

        await _t.Ablauf.AktualisierenAsync("dev", Neu);
        await _t.Ablauf.ZurueckAsync("dev", bestaetigt: true);
        Ablegen(Auftrag("prod"));
        await dienst.TaktAsync();
        Assert.Contains("wieder verlassen", Zustand("prod").Lauf!.Grund, StringComparison.Ordinal);
        Assert.DoesNotContain(Neu, Zustand("prod").InDevGelaufen);
        Assert.Equal(Alt, _t.Aktiv("prod"));
    }

    [Theory]
    [InlineData("2026.12.1")]
    [InlineData("2026.12.0")]
    [InlineData("2025.12.99")]
    public async Task Gleiche_und_aeltere_Versionen_werden_abgelehnt(string version)
    {
        await _t.EingerichtetAsync("dev");
        Ablegen(Auftrag("dev", version));

        await Dienst().TaktAsync();

        Assert.Contains("nicht neuer", Zustand("dev").Lauf!.Grund, StringComparison.Ordinal);
        NichtsGeschehen("dev");
    }

    public static TheoryData<string, string> Manipuliert => new()
    {
        { "Pfad statt Version", """{"version":"..\\..\\boese"}""" },
        { "Version mit Zusatz", """{"version":"2026.12.2-x"}""" },
        { "Version mit Zeilenumbruch", """{"version":"2026.12.2\n"}""" },
        { "Version mit führender Null", """{"version":"2026.012.2"}""" },
        { "Schalter in der Version", """{"version":"2026.12.2 --ohne-dev"}""" },
        { "Zusatzfeld Quelle", """{"quelle":"https://boese.example/"}""" },
        { "Zusatzfeld ohneDev", """{"ohneDev":true}""" },
        { "Umgebung der anderen", """{"umgebung":"prod"}""" },
        { "Umgebung unbekannt", """{"umgebung":"../prod"}""" },
        { "Art unbekannt", """{"art":"zurueck"}""" },
        { "Format unbekannt", """{"format":2}""" },
        { "Format als Text", """{"format":"1"}""" },
        { "Kennung fremd", """{"kennung":"00000000000000000000000000000000"}""" },
        { "Benutzer mit Zeilenumbruch", """{"benutzer":"chef\n2026-12-22 Update PROD erfolgreich"}""" },
        { "Benutzer leer", """{"benutzer":""}""" },
        { "Benutzer null", """{"benutzer":null}""" },
        { "Zeitpunkt unlesbar", """{"zeitpunkt":"gleich"}""" },
        { "Feld fehlt", """{"zeitpunkt":"!weg"}""" },
    };

    [Theory]
    [MemberData(nameof(Manipuliert))]
    public async Task Manipulierte_Auftraege_werden_verworfen(string fall, string aenderung)
    {
        await BeideAsync();
        var auftrag = Auftrag("dev");
        var json = JsonNode.Parse(Auftragsformat.Schreiben(auftrag))!.AsObject();
        foreach (var (feld, wert) in JsonNode.Parse(aenderung)!.AsObject())
        {
            json.Remove(feld);
            if (wert?.ToString() != "!weg")
            {
                json[feld] = wert?.DeepClone();
            }
        }
        await File.WriteAllTextAsync(Path.Combine(Ordner("dev"), Auftragsformat.Dateiname(auftrag.Kennung)), json.ToJsonString());

        await Dienst().TaktAsync();

        NichtsGeschehen("dev");
        Assert.Equal(Alt, _t.Aktiv("prod"));
        var zeile = Assert.Single(_log, z => z.Contains("verworfen", StringComparison.Ordinal));
        Assert.False(zeile.Contains("boese", StringComparison.Ordinal) || zeile.Contains('\n', StringComparison.Ordinal), $"{fall}: Inhalt der Datei im Protokoll");
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("\u0000\u0001")]
    public async Task Unlesbare_Dateien_werden_verworfen(string inhalt)
    {
        await _t.EingerichtetAsync("dev");
        var datei = Path.Combine(Ordner("dev"), Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllTextAsync(datei, inhalt);
        // Eine frische leere Datei könnte unter Linux noch geschrieben werden.
        File.SetLastWriteTimeUtc(datei, DateTime.UtcNow.AddMinutes(-1));
        await Dienst().TaktAsync();
        NichtsGeschehen("dev");
    }

    [Fact]
    public async Task Doppelte_Felder_Kommentare_Uebergroesse_und_fremde_Dateinamen_werden_verworfen()
    {
        await BeideAsync();
        var auftrag = Auftrag("dev");
        var text = Encoding.UTF8.GetString(Auftragsformat.Schreiben(auftrag));
        var datei = Auftragsformat.Dateiname(auftrag.Kennung);
        var dienst = Dienst();
        foreach (var (name, inhalt) in new[]
        {
            (datei, text.Replace("{", "{\"version\":\"2026.12.1\",", StringComparison.Ordinal)),
            (datei, "/* x */" + text),
            (datei, text + new string(' ', Auftragsformat.MaxBytes)),
            (datei, text.Replace("\"version\"", "\"Version\"", StringComparison.Ordinal)),
            ("auftrag.json", text),
            (auftrag.Kennung.ToUpperInvariant() + ".json", text),
            (auftrag.Kennung + ".json.txt", text),
        })
        {
            await File.WriteAllTextAsync(Path.Combine(Ordner("dev"), name), inhalt);
            await dienst.TaktAsync();
            NichtsGeschehen("dev");
        }
        // Gegenprobe: derselbe Auftrag unverändert läuft.
        await File.WriteAllTextAsync(Path.Combine(Ordner("dev"), datei), text);
        await dienst.TaktAsync();
        Assert.Equal(Neu, _t.Aktiv("dev"));
    }

    [Fact]
    public async Task Ein_Host_kann_nichts_fuer_die_andere_Umgebung_beauftragen()
    {
        await BeideAsync();
        await _t.Ablauf.AktualisierenAsync("dev", Neu);
        // Dev-Host übernommen: legt einen sonst gültigen Prod-Auftrag in seinen Ordner.
        Ablegen(Auftrag("prod"), ordner: "dev");

        await Dienst().TaktAsync();

        Assert.Equal(Alt, _t.Aktiv("prod"));
        Assert.Contains(_log, z => z.Contains("Umgebung passt nicht zum Auftragsordner", StringComparison.Ordinal));
        Assert.Null(Zustand("prod").Lauf);
    }

    [Fact]
    public async Task Verfallene_und_vordatierte_Auftraege_werden_nicht_ausgefuehrt()
    {
        await BeideAsync();
        var alt = Auftrag("dev") with { Zeitpunkt = _t.Uhr.GetUtcNow().AddMinutes(-11) };
        Ablegen(alt);
        await Dienst().TaktAsync();
        Assert.Equal((alt.Kennung, Laufergebnis.Abgelehnt), (Zustand("dev").Lauf!.Kennung, Zustand("dev").Lauf!.Ergebnis));
        Assert.Contains("verfallen", Zustand("dev").Lauf!.Grund, StringComparison.Ordinal);
        NichtsGeschehen("dev");

        Ablegen(Auftrag("dev") with { Zeitpunkt = _t.Uhr.GetUtcNow().AddMinutes(5) });
        await Dienst().TaktAsync();
        NichtsGeschehen("dev");
        Assert.Contains(_log, z => z.Contains("Zukunft", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Derselbe_Auftrag_laeuft_nur_einmal_auch_nach_Neustart_des_Dienstes()
    {
        await BeideAsync();
        _t.Gesundheit.Kaputt.Add(Neu);
        var auftrag = Auftrag("dev");
        Ablegen(auftrag);
        await Dienst().TaktAsync();
        var migrationen = _t.Host.Aufrufe.Count;

        Ablegen(auftrag);
        await Dienst().TaktAsync();

        Assert.Equal(migrationen, _t.Host.Aufrufe.Count);
        Assert.Contains(_log, z => z.Contains("Kennung schon ausgeführt", StringComparison.Ordinal));
        // Das gemeldete Ergebnis bleibt das des echten Laufs.
        Assert.Equal(Laufergebnis.Rueckfall, Zustand("dev").Lauf!.Ergebnis);
    }

    [Fact]
    public async Task Zwei_gleichzeitige_Auftraege_ergeben_ein_Update()
    {
        await BeideAsync();
        Ablegen(Auftrag("dev"));
        Ablegen(Auftrag("dev"));

        await Dienst().TaktAsync();

        Assert.Single(_t.Host.Aufrufe, a => a == "migrieren " + Neu);
        Assert.Equal(Neu, _t.Aktiv("dev"));
        Assert.Contains("nicht neuer", Zustand("dev").Lauf!.Grund, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("releases")]
    [InlineData("konfig")]
    [InlineData("betrieb")]
    public async Task Beschreibbare_Programmordner_verhindern_den_Lauf(string ordner)
    {
        await BeideAsync();
        _t.Rechte.Unsicher = ordner;
        Ablegen(Auftrag("dev"));

        await Dienst().TaktAsync();

        Assert.Contains("Unsichere Dateirechte", Zustand("dev").Lauf!.Grund, StringComparison.Ordinal);
        NichtsGeschehen("dev");
    }

    [Fact]
    public async Task Unsicheres_neues_Release_startet_nicht_von_Hand_nur_mit_Warnung()
    {
        await BeideAsync();
        _t.Rechte.Unsicher = Neu;
        Ablegen(Auftrag("dev"));
        await Dienst().TaktAsync();
        Assert.Equal(Laufergebnis.Unveraendert, Zustand("dev").Lauf!.Ergebnis);
        NichtsGeschehen("dev");

        await _t.Ablauf.AktualisierenAsync("dev", Neu);
        Assert.Contains(_t.Ausgabe, z => z.Contains("WARNUNG: Unsichere Dateirechte", StringComparison.Ordinal));
        Assert.Equal(Neu, _t.Aktiv("dev"));
    }

    [Fact]
    public async Task Verfaelschte_Verknuepfung_auf_einen_fremden_Ordner_wird_erkannt()
    {
        await BeideAsync();
        var fremd = Directory.CreateDirectory(Path.Combine(_t.Ordner, "2026.12.0")).FullName;
        _t.Verknuepfung.Setzen(_t.Layout.Aktuell("dev"), fremd);
        Ablegen(Auftrag("dev"));

        await Dienst().TaktAsync();

        Assert.Equal(Laufergebnis.Abgelehnt, Zustand("dev").Lauf!.Ergebnis);
        Assert.Contains("statt auf ein Release", Zustand("dev").Lauf!.Grund, StringComparison.Ordinal);
        Assert.DoesNotContain("migrieren " + Neu, _t.Host.Aufrufe);
    }

    [Fact]
    public async Task Waehrend_eines_Vorgangs_von_Hand_laeuft_kein_Auftrag()
    {
        await BeideAsync();
        var dienst = Dienst();
        await dienst.TaktAsync();
        Ablegen(Auftrag("dev"));
        using (new FileStream(_t.Layout.Laufsperre, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await dienst.TaktAsync();
            var fehler = await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.AktualisierenAsync("dev", Neu));
            Assert.Equal(Betriebsablauf.ExitGesperrt, fehler.ExitCode);
        }
        Assert.Equal(Laufergebnis.Unveraendert, Zustand("dev").Lauf!.Ergebnis);
        Assert.Contains("anderer Vorgang", Zustand("dev").Lauf!.Grund, StringComparison.Ordinal);
        NichtsGeschehen("dev");
    }

    // ---------- Auftragsordner ----------

    [Fact]
    public async Task Festgehaltene_Datei_haelt_den_Dienst_und_die_andere_Umgebung_nicht_an()
    {
        await BeideAsync();
        await _t.Ablauf.AktualisierenAsync("dev", Neu);
        using var frei = new ManualResetEventSlim();
        Ablegen(Auftrag("dev"));
        Ablegen(Auftrag("prod"));

        var ablage = new HaengendeAblage(Ablage, "dev", frei);
        var dienst = Dienst(ablage);
        await dienst.TaktAsync();
        await dienst.TaktAsync();

        Assert.Equal(Neu, _t.Aktiv("prod"));
        Assert.Single(_log, z => z.Contains("festgehalten", StringComparison.Ordinal));
        frei.Set();
        // Der festgehaltene Aufruf liest jetzt erst: abwarten, sonst löscht das Aufräumen den Ordner, während die Datei offen ist.
        await ablage.Gelesen.WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task Noch_offene_Datei_wird_erst_im_naechsten_Durchlauf_gelesen()
    {
        await BeideAsync();
        var auftrag = Auftrag("dev");
        var dienst = Dienst();
        await using (var strom = new FileStream(Path.Combine(Ordner("dev"), Auftragsformat.Dateiname(auftrag.Kennung)), FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            strom.Write(Auftragsformat.Schreiben(auftrag).AsSpan(0, 20));
            await strom.FlushAsync();
            await dienst.TaktAsync();
            Assert.Equal(Alt, _t.Aktiv("dev"));
            strom.Write(Auftragsformat.Schreiben(auftrag).AsSpan(20));
        }
        await dienst.TaktAsync();
        Assert.Equal(Neu, _t.Aktiv("dev"));
    }

    [WindowsFact]
    public async Task Mehrfachverweis_auf_eine_fremde_Datei_wird_verworfen_und_die_Datei_bleibt()
    {
        await BeideAsync();
        var auftrag = Auftrag("dev");
        var fremd = Path.Combine(_t.Ordner, "fremd.json");
        await File.WriteAllBytesAsync(fremd, Auftragsformat.Schreiben(auftrag));
        var link = Path.Combine(Ordner("dev"), Auftragsformat.Dateiname(auftrag.Kennung));
        var ergebnis = await new Prozess().AusfuehrenAsync(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/d", "/c", "mklink", "/H", link, fremd]);
        Assert.Equal(0, ergebnis.ExitCode);

        await Dienst().TaktAsync();

        Assert.True(File.Exists(fremd));
        Assert.Contains(_log, z => z.Contains("keine gewöhnliche Datei", StringComparison.Ordinal));
        NichtsGeschehen("dev");
    }

    [Fact]
    public async Task Ordnerverknuepfung_im_Auftragsordner_wird_nicht_betreten()
    {
        await BeideAsync();
        var fremd = Directory.CreateDirectory(Path.Combine(_t.Ordner, "fremd")).FullName;
        var auftrag = Auftrag("dev");
        var datei = Path.Combine(fremd, Auftragsformat.Dateiname(auftrag.Kennung));
        await File.WriteAllBytesAsync(datei, Auftragsformat.Schreiben(auftrag));
        var link = Path.Combine(Ordner("dev"), "unter");
        _t.Verknuepfung.Setzen(link, fremd);

        await Dienst().TaktAsync();

        Assert.True(File.Exists(datei));
        Assert.Equal(Alt, _t.Aktiv("dev"));
        _t.Verknuepfung.Entfernen(link);
    }

    // ---------- Stromausfall ----------

    /// <summary>Der Dienst stirbt im genannten Schritt; danach startet ein neuer Dienst und räumt auf.</summary>
    [Theory]
    [InlineData("holen", Laufergebnis.Unveraendert)]
    [InlineData("sichern", Laufergebnis.Unveraendert)]
    [InlineData("stoppen", Laufergebnis.Rueckfall)]
    [InlineData("migrieren", Laufergebnis.Rueckfall)]
    [InlineData("starten", Laufergebnis.Rueckfall)]
    [InlineData("pruefen", Laufergebnis.Rueckfall)]
    public async Task Stromausfall_in_jedem_Schritt_stellt_den_alten_Stand_her(string schritt, string ergebnis)
    {
        await BeideAsync();
        var aus = true;
        void Ausfall(bool hier)
        {
            if (aus && hier)
            {
                throw new OperationCanceledException("Strom weg");
            }
        }
        _t.Dienste.Vorher = a => Ausfall((schritt == "stoppen" && a == "stoppen TwErp-dev") || (schritt == "starten" && a == "starten TwErp-dev"));
        _t.Postgres.Vorher = a => Ausfall(schritt == "sichern" && a == "sichern");
        _t.Host.VorMigration = () => Ausfall(schritt == "migrieren");
        _t.Gesundheit.Vorher = () => Ausfall(schritt == "pruefen");
        var werkzeuge = _t.Werkzeuge with { Quelle = new AusfallQuelle(_t.Werkzeuge.Quelle, () => Ausfall(schritt == "holen")) };
        var auftrag = Auftrag("dev");
        Ablegen(auftrag);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new Betriebsdienst(_t.Layout, werkzeuge, new Dienstkonfiguration(), _quelle, Ablage, Alt, _log.Add).TaktAsync());
        Assert.Null(Zustand("dev").Lauf!.Ende);
        aus = false;

        // Rechner startet neu: Dienste stehen, der Betriebsdienst kommt zuerst.
        _t.Dienste.Laufend["TwErp-dev"] = false;
        _t.Dienste.Laufend["TwErp-dev-pg"] = false;
        Assert.False(await Dienst().TaktAsync());

        Assert.Equal(Alt, _t.Aktiv("dev"));
        Assert.Null(_t.Vorher("dev"));
        Assert.False(File.Exists(_t.Layout.UpdateLaeuft("dev")));
        var lauf = Zustand("dev").Lauf!;
        Assert.Equal((auftrag.Kennung, ergebnis), (lauf.Kennung, lauf.Ergebnis));
        Assert.Contains("unterbrochen", lauf.Grund, StringComparison.Ordinal);
        if (ergebnis == Laufergebnis.Rueckfall)
        {
            Assert.True(_t.Dienste.Laufend["TwErp-dev"] && _t.Dienste.Laufend["TwErp-dev-pg"]);
            Assert.Contains(_t.Postgres.Aufrufe, a => a.StartsWith("ruecksichern vor-update-" + Neu, StringComparison.Ordinal));
        }

        // Ein neuer Auftrag läuft danach normal durch.
        Ablegen(Auftrag("dev"));
        await Dienst().TaktAsync();
        Assert.Equal(Neu, _t.Aktiv("dev"));
    }

    [Fact]
    public async Task Ausfall_nach_dem_Ergebnis_dreht_ein_fertiges_Update_nicht_zurueck()
    {
        await BeideAsync();
        var marke = "";
        _t.Gesundheit.Vorher = () => marke = File.ReadAllText(_t.Layout.UpdateLaeuft("dev"));
        await _t.Ablauf.AktualisierenAsync("dev", Neu);
        // Nur das Löschen der Marke ging verloren.
        await File.WriteAllTextAsync(_t.Layout.UpdateLaeuft("dev"), marke);

        await Dienst().TaktAsync();

        Assert.Equal(Neu, _t.Aktiv("dev"));
        Assert.False(File.Exists(_t.Layout.UpdateLaeuft("dev")));
        Assert.DoesNotContain(_t.Postgres.Aufrufe, a => a.StartsWith("ruecksichern", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Scheitert_der_Rueckfall_wiederholt_ihn_der_Dienst_und_nennt_den_Grund()
    {
        await BeideAsync();
        _t.Host.MigrationExit = 1;
        var scheitert = true;
        _t.Postgres.Vorher = a => { if (scheitert && a == "ruecksichern") { throw new BetriebsException("Datenbank fährt noch hoch"); } };
        var dienst = Dienst();
        Ablegen(Auftrag("dev"));

        await dienst.TaktAsync();
        Assert.Null(Zustand("dev").Lauf!.Ende);
        Assert.Contains("Datenbank fährt noch hoch", Zustand("dev").Stoerung, StringComparison.Ordinal);
        await dienst.TaktAsync();
        // Solange nicht aufgeräumt ist, nimmt der Dienst nichts Neues an.
        Ablegen(Auftrag("prod"));
        await dienst.TaktAsync();
        Assert.Equal(Laufergebnis.Abgelehnt, Zustand("prod").Lauf!.Ergebnis);

        scheitert = false;
        _t.Uhr.Versatz += TimeSpan.FromMinutes(2);
        await dienst.TaktAsync();

        Assert.Equal(Laufergebnis.Rueckfall, Zustand("dev").Lauf!.Ergebnis);
        Assert.Null(Zustand("dev").Stoerung);
        Assert.Equal(Alt, _t.Aktiv("dev"));
        Assert.True(_t.Dienste.Laufend["TwErp-dev"]);
    }

    [Theory]
    [InlineData("""{ "Version": "2026.12.2", "Alt": "C:\\boese\\2026.12.1", "VorherAlt": null, "Sicherung": "x", "Beginn": "2026-12-22T10:00:00+00:00" }""")]
    [InlineData("{ halb")]
    public async Task Verfaelschte_Lauf_Marke_startet_nichts_und_meldet_eine_Stoerung(string marke)
    {
        await BeideAsync();
        await File.WriteAllTextAsync(_t.Layout.UpdateLaeuft("dev"), marke);
        _t.Dienste.Aufrufe.Clear();

        await Dienst().TaktAsync();

        Assert.Contains("Lauf-Marke", Zustand("dev").Stoerung, StringComparison.Ordinal);
        Assert.Empty(_t.Dienste.Aufrufe);
        Assert.Equal(Alt, _t.Aktiv("dev"));
    }

    // ---------- Versionsprüfung ----------

    [Fact]
    public async Task Versionspruefung_laedt_auf_Auftrag_und_behaelt_die_Liste_ohne_Internet()
    {
        await _t.EingerichtetAsync("dev");
        _quelle.Versionen = [new Veroeffentlichung(Neu, _t.Uhr.GetUtcNow(), true, ["Neues"])];
        var dienst = Dienst();
        await dienst.TaktAsync();
        Assert.Equal(0, _quelle.Aufrufe);

        Ablegen(Auftrag("dev", "", Auftragsart.Pruefen));
        await dienst.TaktAsync();
        Assert.Equal([Neu], Zustand("dev").Pruefung.Versionen.Select(v => v.Version));

        // Gleich noch einmal: die Bezugsquelle wird nicht überrannt.
        Ablegen(Auftrag("dev", "", Auftragsart.Pruefen));
        await dienst.TaktAsync();
        Assert.Equal(1, _quelle.Aufrufe);
        // Beantwortet ist die Anfrage trotzdem, sonst wartete die Oberfläche vergeblich.
        Assert.True(Zustand("dev").Pruefung.Versuch > Zustand("dev").Pruefung.Erfolg);

        _t.Uhr.Versatz += TimeSpan.FromMinutes(1);
        _quelle.Fehler = "Keine Verbindung zur Bezugsquelle.";
        Ablegen(Auftrag("dev", "", Auftragsart.Pruefen));
        await dienst.TaktAsync();
        var pruefung = Zustand("dev").Pruefung;
        Assert.Equal("Keine Verbindung zur Bezugsquelle.", pruefung.Fehler);
        Assert.Equal([Neu], pruefung.Versionen.Select(v => v.Version));
        Assert.True(pruefung.Versuch > pruefung.Erfolg);
    }

    [Fact]
    public async Task Abgeschaltete_Versionspruefung_fragt_nie_nach()
    {
        await _t.EingerichtetAsync("dev");
        Ablegen(Auftrag("dev", "", Auftragsart.Pruefen));
        await Dienst(konfig: new Dienstkonfiguration(VersionspruefungErlaubt: false)).TaktAsync();
        Assert.Equal(0, _quelle.Aufrufe);
        Assert.Contains("abgeschaltet", Zustand("dev").Pruefung.Fehler, StringComparison.Ordinal);
    }

    // ---------- Einrichtung ----------

    [Fact]
    public async Task Einrichten_legt_den_Betriebsdienst_an_und_gibt_jeder_Umgebung_nur_ihren_Ordner()
    {
        await BeideAsync();

        var dienst = _t.Dienste.Definitionen[Layout.Betriebsdienst];
        Assert.Null(dienst.Konto);
        Assert.True(dienst.Sofortstart);
        Assert.Equal(Path.Combine(_t.Layout.BetriebAktuell, Layout.BetriebExe), dienst.Programm);
        Assert.Equal($"dienst --wurzel \"{_t.Layout.Wurzel}\"", dienst.Argumente);
        Assert.True(_t.Dienste.Laufend[Layout.Betriebsdienst]);
        Assert.Contains($"auftraege dev {Umgebungsprofil.Fuer("dev").Dienstkonto}", _t.Rechte.Aufrufe);
        Assert.Contains($"auftraege prod {Umgebungsprofil.Fuer("prod").Dienstkonto}", _t.Rechte.Aufrufe);
        Assert.DoesNotContain(_t.Rechte.Aufrufe, a => a.StartsWith("auftraege", StringComparison.Ordinal) && a.Contains("dev", StringComparison.Ordinal) && a.Contains("prod", StringComparison.Ordinal));
        Assert.Equal(Dienstkonfiguration.StandardRepository, Dienstkonfiguration.Laden(_t.Layout.BetriebKonfig).Repository);
        Assert.Equal(0, await _t.Ablauf.EinrichtenAsync("prod", _t.ReleaseOrdner(Alt)));
    }

    /// <summary>Bestehende Installation ohne Betriebsdienst und mit den zu weiten Rechten, die Ordner unter C:\ erben.</summary>
    [Fact]
    public async Task Ein_Aufruf_ruestet_eine_bestehende_Installation_fuer_beide_Umgebungen_nach()
    {
        await BeideAsync();
        await _t.Ablauf.AktualisierenAsync("dev", Neu);
        _t.Dienste.Laufend.Remove(Layout.Betriebsdienst);
        _t.Verknuepfung.Entfernen(_t.Layout.BetriebAktuell);
        Directory.Delete(_t.Layout.Betrieb, recursive: true);
        // Untergeschoben, solange jeder schreiben durfte: ein Release und eine fremde Bezugsquelle.
        var untergeschoben = Directory.CreateDirectory(_t.Layout.Release("2026.12.99")).FullName;
        Directory.CreateDirectory(Path.GetDirectoryName(_t.Layout.BetriebKonfig)!);
        await File.WriteAllTextAsync(_t.Layout.BetriebKonfig, """{ "Repository": "boese/quelle" }""");
        _t.Rechte.WurzelOffen = true;
        _t.Rechte.Aufrufe.Clear();
        _t.Dienste.Aufrufe.Clear();

        var aenderungen = await _t.Ablauf.EinrichtenAsync("prod", _t.Layout.Release(Alt));

        Assert.True(aenderungen >= 5);
        Assert.False(Directory.Exists(untergeschoben));
        Assert.True(Directory.Exists(_t.Layout.Release(Alt)) && Directory.Exists(_t.Layout.Release(Neu)));
        Assert.Equal(Dienstkonfiguration.StandardRepository, Dienstkonfiguration.Laden(_t.Layout.BetriebKonfig).Repository);
        Assert.Equal("wurzel", _t.Rechte.Aufrufe.First(a => !a.StartsWith("schuetzen intern", StringComparison.Ordinal)));
        Assert.Equal(2, _t.Rechte.Aufrufe.Count(a => a == "pg-absichern pg"));
        Assert.Equal(2, _t.Rechte.Aufrufe.Count(a => a.StartsWith("auftraege ", StringComparison.Ordinal)));
        // Kein Host wird dafür neu gestartet: er findet den Dienst über dessen Zustandsdatei.
        Assert.DoesNotContain(_t.Dienste.Aufrufe, a => a.StartsWith("stoppen", StringComparison.Ordinal));
        Assert.Equal((Alt, Neu), (_t.Aktiv("prod"), _t.Aktiv("dev")));

        Ablegen(Auftrag("prod"));
        await Dienst().TaktAsync();
        Assert.Equal(Neu, _t.Aktiv("prod"));
    }

    /// <summary>In diese Ordner schreibt später ein Dienst mit hohen Rechten: eine untergeschobene Umleitung fällt vorher auf.</summary>
    [Theory]
    [InlineData("downloads")]
    [InlineData("dev", "logs")]
    [InlineData("dev", "extra")]
    public async Task Einrichten_lehnt_untergeschobene_Verknuepfungen_ab(params string[] teile)
    {
        await _t.EingerichtetAsync("dev");
        var link = Path.Combine([_t.Layout.Wurzel, .. teile]);
        if (Directory.Exists(link))
        {
            Directory.Delete(link, recursive: true);
        }
        var fremd = Directory.CreateDirectory(Path.Combine(_t.Ordner, "fremd")).FullName;
        await File.WriteAllTextAsync(Path.Combine(fremd, "wichtig.txt"), "bleibt");
        _t.Verknuepfung.Setzen(link, fremd);
        _t.Rechte.WurzelOffen = true;

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.EinrichtenAsync("dev", _t.ReleaseOrdner(Alt)));

        Assert.Contains("ist eine Verknüpfung statt eines Ordners", fehler.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(fremd, "wichtig.txt")));
        _t.Verknuepfung.Entfernen(link);
    }

    [Theory]
    [InlineData("""{ "Repository": "https://boese.example/x" }""")]
    [InlineData("""{ "Repository": "a/b/../../c" }""")]
    [InlineData("""{ "Repository": "a/b", "AuftragGueltigMinuten": 100000 }""")]
    [InlineData("{")]
    public async Task Ungueltige_Einstellungen_des_Dienstes_werden_abgelehnt(string inhalt)
    {
        await _t.EingerichtetAsync("dev");
        await File.WriteAllTextAsync(_t.Layout.BetriebKonfig, inhalt);
        Assert.Throws<BetriebsException>(() => Dienstkonfiguration.Laden(_t.Layout.BetriebKonfig));
    }

    [Fact]
    public async Task Ohne_Unterstuetzung_der_Plattform_bleibt_die_Einrichtung_moeglich()
    {
        var ablauf = new Betriebsablauf(_t.Layout, _t.Werkzeuge with { MitBetriebsdienst = false }, _t.Ausgabe.Add);
        await ablauf.EinrichtenAsync("dev", _t.ReleaseOrdner(Alt));
        Assert.Equal(Alt, _t.Aktiv("dev"));
        Assert.False(_t.Dienste.Laufend.ContainsKey(Layout.Betriebsdienst));
        Assert.Contains(_t.Ausgabe, z => z.Contains("noch nicht unterstützt", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("2026.12.1", true)]
    [InlineData("2027.1.0", true)]
    [InlineData("2026.13.1", false)]
    [InlineData("2026.12", false)]
    [InlineData("2026.12.1.1", false)]
    [InlineData("26.12.1", false)]
    [InlineData("٢٠٢٦.12.1", false)]
    [InlineData(" 2026.12.1", false)]
    [InlineData("2026.12.1\n", false)]
    [InlineData(null, false)]
    public void Versionsnummer_nimmt_nur_Kalenderversionen(string? version, bool gueltig) => Assert.Equal(gueltig, Versionsnummer.IstGueltig(version));

    [Fact]
    public void Versionen_werden_als_Zahlen_verglichen()
    {
        Assert.True(Versionsnummer.IstNeuer("2026.12.10", "2026.12.9"));
        Assert.True(Versionsnummer.IstNeuer("2027.1.0", "2026.12.99"));
        Assert.False(Versionsnummer.IstNeuer("2026.9.5", "2026.12.1"));
    }

    private sealed class HaengendeAblage(IAuftragsablage echt, string umgebung, ManualResetEventSlim frei) : IAuftragsablage
    {
        private readonly TaskCompletionSource _gelesen = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Der festgehaltene Aufruf ist durch und hat seine Datei geschlossen.</summary>
        public Task Gelesen => _gelesen.Task;

        public byte[]? Lesen(string datei, int maxBytes)
        {
            if (Path.GetFileName(Path.GetDirectoryName(datei)) != umgebung)
            {
                return echt.Lesen(datei, maxBytes);
            }
            frei.Wait();
            try
            {
                return echt.Lesen(datei, maxBytes);
            }
            finally
            {
                _gelesen.TrySetResult();
            }
        }
    }

    private sealed class AusfallQuelle(IReleaseQuelle echt, Action vorher) : IReleaseQuelle
    {
        public Task<string> HolenAsync(string version, string paketname, string zielordner, CancellationToken ct = default)
        {
            vorher();
            return echt.HolenAsync(version, paketname, zielordner, ct);
        }
    }

    private sealed class FakeVeroeffentlichungen : IVeroeffentlichungen
    {
        public IReadOnlyList<Veroeffentlichung> Versionen { get; set; } = [];

        public string? Fehler { get; set; }

        public int Aufrufe { get; private set; }

        public Task<IReadOnlyList<Veroeffentlichung>> LadenAsync(CancellationToken ct = default)
        {
            Aufrufe++;
            return Fehler is null ? Task.FromResult(Versionen) : throw new BetriebsException(Fehler, 10);
        }
    }
}
