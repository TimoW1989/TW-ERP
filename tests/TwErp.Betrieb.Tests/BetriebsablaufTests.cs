using System.Text.Json.Nodes;

namespace TwErp.Betrieb.Tests;

/// <summary>Abnahme 1, 5 und 6 aus docs/konzepte/installation-betrieb.md (Paket 1) mit simulierten Diensten und Datenbank.</summary>
public sealed class BetriebsablaufTests : IDisposable
{
    private readonly Testinstallation _t = new();

    public void Dispose() => _t.Dispose();

    private static async Task<BetriebsException> Scheitert(Func<Task> aktion, int exitCode)
    {
        var fehler = await Assert.ThrowsAsync<BetriebsException>(aktion);
        Assert.Equal(exitCode, fehler.ExitCode);
        return fehler;
    }

    [Fact]
    public async Task Einrichten_legt_alles_an_und_zweiter_Aufruf_aendert_nichts()
    {
        var erste = await _t.Ablauf.EinrichtenAsync("dev", _t.ReleaseOrdner("2026.12.1"));
        var konfigVorher = await File.ReadAllTextAsync(_t.Layout.Konfig("dev"));
        var dienstAufrufe = _t.Dienste.Aufrufe.Count(a => a.StartsWith("anlegen", StringComparison.Ordinal));
        var postgresAufrufe = _t.Postgres.Aufrufe.Count(a => a.StartsWith("cluster", StringComparison.Ordinal));

        var zweite = await _t.Ablauf.EinrichtenAsync("dev", _t.ReleaseOrdner("2026.12.1"));

        Assert.True(erste > 5);
        Assert.Equal(0, zweite);
        Assert.Contains("Nichts zu tun – alles war schon eingerichtet.", _t.Ausgabe);
        Assert.Equal(konfigVorher, await File.ReadAllTextAsync(_t.Layout.Konfig("dev")));
        Assert.Equal(dienstAufrufe, _t.Dienste.Aufrufe.Count(a => a.StartsWith("anlegen", StringComparison.Ordinal)));
        Assert.Equal(1, postgresAufrufe);
        Assert.Equal(1, _t.Postgres.Aufrufe.Count(a => a == "cluster 5434"));
        Assert.Equal(["migrieren 2026.12.1 --marke-setzen"], _t.Host.Aufrufe);
        Assert.Equal("2026.12.1", _t.Aktiv("dev"));
        Assert.True(_t.Dienste.Laufend["TwErp-dev"]);
        // Rechte: Konfiguration geschützt, Dienstkonto nur lesen; Daten (Einrichtungscode) schreiben.
        Assert.Contains("schuetzen konfig", _t.Rechte.Aufrufe);
        Assert.Contains("schuetzen admin", _t.Rechte.Aufrufe);
        Assert.DoesNotContain(_t.Rechte.Aufrufe, a => a.StartsWith("erlauben admin", StringComparison.Ordinal));
        Assert.Contains(_t.Rechte.Aufrufe, a => a.StartsWith("erlauben konfig", StringComparison.Ordinal) && a.EndsWith(" RX", StringComparison.Ordinal));
        Assert.Contains(_t.Rechte.Aufrufe, a => a.StartsWith("erlauben daten", StringComparison.Ordinal) && a.EndsWith(" M", StringComparison.Ordinal));

        var konfig = JsonNode.Parse(konfigVorher)!;
        Assert.Equal("dev", konfig["Umgebung"]!["Kennung"]!.GetValue<string>());
        Assert.Equal("http://127.0.0.1:5200", konfig["Urls"]!.GetValue<string>());
        Assert.True(konfig["Datenbank"]!["DemoBeimStart"]!.GetValue<bool>());
        Assert.False(konfig["Datenbank"]!["MigrationBeimStart"]!.GetValue<bool>());
        var zugang = _t.Ablauf.ZugangLesen("dev");
        Assert.Equal(("localhost", "twerp_dev", "twerp_dev"), (zugang.Host, zugang.Datenbank, zugang.Benutzer));
        Assert.Equal(5434, zugang.Port);
        Assert.Equal(32, zugang.Passwort.Length);
        Assert.NotNull(Freigaben.Laden(_t.Layout.Freigaben).Versionen["2026.12.1"].DevErfolgreich);
    }

    [Fact]
    public async Task Prod_und_Dev_sind_getrennt_eingerichtet()
    {
        await _t.EingerichtetAsync("dev");
        await _t.EingerichtetAsync("prod");

        var prod = JsonNode.Parse(await File.ReadAllTextAsync(_t.Layout.Konfig("prod")))!;
        Assert.Equal("http://127.0.0.1:5100", prod["Urls"]!.GetValue<string>());
        Assert.False(prod["Datenbank"]!["DemoBeimStart"]!.GetValue<bool>());
        Assert.Contains("cluster 5433", _t.Postgres.Aufrufe);
        Assert.NotEqual(_t.Ablauf.ZugangLesen("prod").Passwort, _t.Ablauf.ZugangLesen("dev").Passwort);
        Assert.Equal("twerp_prod", _t.Ablauf.ZugangLesen("prod").Benutzer);
        Assert.True(_t.Dienste.Laufend["TwErp-prod"] && _t.Dienste.Laufend["TwErp-dev"]);
    }

    private JsonNode? Partner(string umgebung) => JsonNode.Parse(File.ReadAllText(_t.Layout.Konfig(umgebung)))!["Umgebung"]!["Partner"];

    /// <summary>Wie eine Installation bis 2026.12.2: Konfiguration ohne Partnerangabe.</summary>
    private void PartnerEntfernen(string umgebung)
    {
        var konfig = JsonNode.Parse(File.ReadAllText(_t.Layout.Konfig(umgebung)))!;
        konfig["Umgebung"]!.AsObject().Remove("Partner");
        File.WriteAllText(_t.Layout.Konfig(umgebung), konfig.ToJsonString());
    }

    [Fact]
    public async Task Einrichten_traegt_die_Umgebungswahl_in_beide_Konfigurationen_ein_sobald_beide_da_sind()
    {
        await _t.EingerichtetAsync("dev");
        Assert.Null(Partner("dev"));

        _t.Dienste.Aufrufe.Clear();
        var prod = await _t.Ablauf.EinrichtenAsync("prod", _t.ReleaseOrdner("2026.12.1"));

        Assert.Equal("DEV", Partner("prod")!["Name"]!.GetValue<string>());
        Assert.Equal("http://dev.twerp.localhost:5200/", Partner("prod")!["Adresse"]!.GetValue<string>());
        Assert.Equal("PROD", Partner("dev")!["Name"]!.GetValue<string>());
        Assert.Equal("http://twerp.localhost:5100/", Partner("dev")!["Adresse"]!.GetValue<string>());
        // Dev übernimmt die Angabe per Neustart; Verbindungsdaten bleiben, wie sie waren.
        Assert.Contains("stoppen TwErp-dev", _t.Dienste.Aufrufe);
        Assert.True(_t.Dienste.Laufend["TwErp-dev"] && _t.Dienste.Laufend["TwErp-prod"]);
        Assert.Contains(_t.Ausgabe, z => z.Contains("TwErp-dev neu gestartet (Umgebungswahl)", StringComparison.Ordinal));
        Assert.Equal("twerp_dev", _t.Ablauf.ZugangLesen("dev").Benutzer);
        Assert.True(prod > 5);

        var devVorher = await File.ReadAllTextAsync(_t.Layout.Konfig("dev"));
        var prodVorher = await File.ReadAllTextAsync(_t.Layout.Konfig("prod"));
        _t.Dienste.Aufrufe.Clear();
        Assert.Equal(0, await _t.Ablauf.EinrichtenAsync("prod", _t.ReleaseOrdner("2026.12.1")));
        Assert.Equal(0, await _t.Ablauf.EinrichtenAsync("dev", _t.ReleaseOrdner("2026.12.1")));
        Assert.Equal(devVorher, await File.ReadAllTextAsync(_t.Layout.Konfig("dev")));
        Assert.Equal(prodVorher, await File.ReadAllTextAsync(_t.Layout.Konfig("prod")));
        Assert.DoesNotContain(_t.Dienste.Aufrufe, a => a.StartsWith("stoppen", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ein_Dev_Ablauf_startet_Prod_nie_neu_und_angepasste_Partneradressen_bleiben()
    {
        await _t.EingerichtetAsync("prod");
        var konfig = JsonNode.Parse(await File.ReadAllTextAsync(_t.Layout.Konfig("prod")))!;
        konfig["Umgebung"]!["Partner"] = new JsonObject { ["Name"] = "SCHULUNG", ["Adresse"] = "https://erp-dev.example.test/" };
        await File.WriteAllTextAsync(_t.Layout.Konfig("prod"), konfig.ToJsonString());
        _t.Dienste.Aufrufe.Clear();

        await _t.EingerichtetAsync("dev");

        Assert.Equal("https://erp-dev.example.test/", Partner("prod")!["Adresse"]!.GetValue<string>());
        Assert.Equal("http://twerp.localhost:5100/", Partner("dev")!["Adresse"]!.GetValue<string>());
        Assert.DoesNotContain(_t.Dienste.Aufrufe, a => a.EndsWith("TwErp-prod", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Aktualisieren_ergaenzt_die_Umgebungswahl_bei_bestehenden_Installationen()
    {
        await _t.EingerichtetAsync("dev");
        await _t.EingerichtetAsync("prod");
        PartnerEntfernen("dev");
        PartnerEntfernen("prod");
        _t.Veroeffentlichen("2026.12.2");
        _t.Dienste.Aufrufe.Clear();

        await _t.Ablauf.AktualisierenAsync("dev", "2026.12.2");

        Assert.Equal("http://twerp.localhost:5100/", Partner("dev")!["Adresse"]!.GetValue<string>());
        Assert.Equal("http://dev.twerp.localhost:5200/", Partner("prod")!["Adresse"]!.GetValue<string>());
        Assert.DoesNotContain(_t.Dienste.Aufrufe, a => a.EndsWith("TwErp-prod", StringComparison.Ordinal));
        Assert.Contains(_t.Ausgabe, z => z.Contains("TwErp-prod zeigt die Umgebungswahl nach dem nächsten Neustart", StringComparison.Ordinal));

        var prodVorher = await File.ReadAllTextAsync(_t.Layout.Konfig("prod"));
        await _t.Ablauf.AktualisierenAsync("prod", "2026.12.2");
        Assert.Equal(prodVorher, await File.ReadAllTextAsync(_t.Layout.Konfig("prod")));
        Assert.Equal("2026.12.2", _t.Aktiv("prod"));
    }

    [Fact]
    public async Task Update_im_Normalfall_aktiviert_neue_Version_mit_Sicherung()
    {
        await _t.EingerichtetAsync("dev");
        _t.Veroeffentlichen("2026.12.2");

        await _t.Ablauf.AktualisierenAsync("dev", "2026.12.2");

        Assert.Equal("2026.12.2", _t.Aktiv("dev"));
        Assert.Equal("2026.12.1", _t.Vorher("dev"));
        Assert.Single(Directory.GetFiles(_t.Layout.Sicherungen("dev"), "vor-update-2026.12.2-*.dump"));
        Assert.Contains("migrieren 2026.12.2", _t.Host.Aufrufe);
        Assert.True(_t.Dienste.Laufend["TwErp-dev"]);
        Assert.False(File.Exists(_t.Layout.UpdateLaeuft("dev")));
        Assert.Contains("erfolgreich", await File.ReadAllTextAsync(_t.Layout.UpdateErgebnis("dev")), StringComparison.Ordinal);
        Assert.NotNull(Freigaben.Laden(_t.Layout.Freigaben).Versionen["2026.12.2"].DevErfolgreich);
        Assert.False(Directory.Exists(Path.Combine(_t.Layout.Downloads, "2026.12.2")));
    }

    [Fact]
    public async Task Falsche_Pruefsumme_bricht_ohne_Aenderung_ab()
    {
        await _t.EingerichtetAsync("dev");
        _t.Veroeffentlichen("2026.12.2", falschePruefsumme: true);
        var dienstAufrufe = _t.Dienste.Aufrufe.Count;

        var fehler = await Scheitert(() => _t.Ablauf.AktualisierenAsync("dev", "2026.12.2"), 4);

        Assert.Contains("Prüfsumme", fehler.Message, StringComparison.Ordinal);
        Assert.Equal("2026.12.1", _t.Aktiv("dev"));
        Assert.False(Directory.Exists(_t.Layout.Release("2026.12.2")));
        Assert.Empty(Directory.GetFiles(_t.Layout.Sicherungen("dev")));
        Assert.Equal(dienstAufrufe, _t.Dienste.Aufrufe.Count);
        Assert.DoesNotContain("migrieren 2026.12.2", _t.Host.Aufrufe);
    }

    [Fact]
    public async Task Kaputter_Health_Check_faellt_auf_die_vorige_Version_zurueck()
    {
        await _t.EingerichtetAsync("dev");
        _t.Veroeffentlichen("2026.12.2");
        _t.Gesundheit.Kaputt.Add("2026.12.2");

        var fehler = await Scheitert(() => _t.Ablauf.AktualisierenAsync("dev", "2026.12.2"), 6);

        Assert.Contains("Zurück auf 2026.12.1, Dienst läuft.", fehler.Message, StringComparison.Ordinal);
        Assert.Equal("2026.12.1", _t.Aktiv("dev"));
        Assert.Null(_t.Vorher("dev"));
        Assert.True(_t.Dienste.Laufend["TwErp-dev"]);
        // Migrationen liefen: Sicherung von vor dem Update wurde zurückgespielt.
        Assert.Contains(_t.Postgres.Aufrufe, a => a.StartsWith("ruecksichern vor-update-2026.12.2-", StringComparison.Ordinal));
        Assert.False(File.Exists(_t.Layout.UpdateLaeuft("dev")));
        Assert.Contains("gescheitert", await File.ReadAllTextAsync(_t.Layout.UpdateErgebnis("dev")), StringComparison.Ordinal);
        var stand = Freigaben.Laden(_t.Layout.Freigaben).Versionen["2026.12.2"];
        Assert.Null(stand.DevErfolgreich);
        Assert.Equal(["dev"], stand.Gescheitert);
    }

    [Fact]
    public async Task Fehlgeschlagene_Migration_spielt_Sicherung_zurueck_und_startet_alte_Version()
    {
        await _t.EingerichtetAsync("dev");
        _t.Veroeffentlichen("2026.12.2");
        _t.Host.MigrationExit = 1;

        var fehler = await Scheitert(() => _t.Ablauf.AktualisierenAsync("dev", "2026.12.2"), 6);

        Assert.Contains("Migration fehlgeschlagen", fehler.Message, StringComparison.Ordinal);
        Assert.Equal("2026.12.1", _t.Aktiv("dev"));
        Assert.True(_t.Dienste.Laufend["TwErp-dev"]);
        Assert.Contains(_t.Postgres.Aufrufe, a => a.StartsWith("ruecksichern", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Prod_lehnt_Version_ab_die_nicht_in_Dev_lief()
    {
        await _t.EingerichtetAsync("dev");
        await _t.EingerichtetAsync("prod");
        _t.Veroeffentlichen("2026.12.2");

        var fehler = await Scheitert(() => _t.Ablauf.AktualisierenAsync("prod", "2026.12.2"), 5);
        Assert.Contains("in Dev erfolgreich liefen", fehler.Message, StringComparison.Ordinal);
        Assert.Equal("2026.12.1", _t.Aktiv("prod"));

        await _t.Ablauf.AktualisierenAsync("dev", "2026.12.2");
        await _t.Ablauf.AktualisierenAsync("prod", "2026.12.2");

        Assert.Equal("2026.12.2", _t.Aktiv("prod"));
    }

    [Fact]
    public async Task Prod_mit_ohne_dev_wird_protokolliert()
    {
        await _t.EingerichtetAsync("prod");
        _t.Veroeffentlichen("2026.12.2");

        await _t.Ablauf.AktualisierenAsync("prod", "2026.12.2", ohneDev: true);

        Assert.Equal("2026.12.2", _t.Aktiv("prod"));
        Assert.Contains("WARNUNG: Freigaberegel mit --ohne-dev übergangen", await File.ReadAllTextAsync(Path.Combine(_t.Layout.Logs("prod"), "betrieb.log")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gescheiterte_Version_in_Dev_gilt_nicht_als_in_Dev_gelaufen()
    {
        await _t.EingerichtetAsync("dev");
        await _t.EingerichtetAsync("prod");
        _t.Veroeffentlichen("2026.12.2");
        _t.Gesundheit.Kaputt.Add("2026.12.2");
        await Scheitert(() => _t.Ablauf.AktualisierenAsync("dev", "2026.12.2"), 6);

        await Scheitert(() => _t.Ablauf.AktualisierenAsync("prod", "2026.12.2"), 5);
    }

    [Fact]
    public async Task Zurueck_nennt_Sicherung_verlangt_Bestaetigung_und_bietet_verlassene_Version_nicht_wieder_an()
    {
        await _t.EingerichtetAsync("dev");
        _t.Veroeffentlichen("2026.12.2");
        await _t.Ablauf.AktualisierenAsync("dev", "2026.12.2");

        await Scheitert(() => _t.Ablauf.ZurueckAsync("dev", bestaetigt: false), 7);
        Assert.Equal("2026.12.2", _t.Aktiv("dev"));
        Assert.Contains(_t.Ausgabe, z => z.Contains("vor-update-2026.12.2-", StringComparison.Ordinal) && z.Contains("gehen verloren", StringComparison.Ordinal));

        await _t.Ablauf.ZurueckAsync("dev", bestaetigt: true);

        Assert.Equal("2026.12.1", _t.Aktiv("dev"));
        Assert.Null(_t.Vorher("dev"));
        Assert.True(_t.Dienste.Laufend["TwErp-dev"]);
        Assert.Contains(_t.Postgres.Aufrufe, a => a.StartsWith("ruecksichern vor-update-2026.12.2-", StringComparison.Ordinal));
        await Scheitert(() => _t.Ablauf.AktualisierenAsync("dev", "2026.12.2"), 5);
        await _t.Ablauf.AktualisierenAsync("dev", "2026.12.2", erneut: true);
        Assert.Equal("2026.12.2", _t.Aktiv("dev"));
    }

    [Fact]
    public async Task Unterbrochenes_Update_wird_beim_naechsten_Aufruf_aufgeraeumt()
    {
        await _t.EingerichtetAsync("dev");
        _t.Veroeffentlichen("2026.12.2");
        _t.Veroeffentlichen("2026.12.3");
        await _t.Ablauf.AktualisierenAsync("dev", "2026.12.2");
        // Simuliert: Update auf 2026.12.3 brach nach dem Umschalten ab (Strom weg).
        var sicherung = Path.Combine(_t.Layout.Sicherungen("dev"), "vor-update-2026.12.3-x.dump");
        await File.WriteAllTextAsync(sicherung, "dump");
        await File.WriteAllTextAsync(_t.Layout.UpdateLaeuft("dev"), System.Text.Json.JsonSerializer.Serialize(
            new Updatemarke("2026.12.3", _t.Layout.Release("2026.12.2"), _t.Layout.Release("2026.12.1"), sicherung, DateTimeOffset.UtcNow)));
        _t.Verknuepfung.Setzen(_t.Layout.Aktuell("dev"), _t.Layout.Release("2026.12.1"));

        await _t.Ablauf.AktualisierenAsync("dev", "2026.12.2");

        Assert.Contains(_t.Ausgabe, z => z.StartsWith("Unterbrochenes Update auf 2026.12.3", StringComparison.Ordinal));
        Assert.Contains("ruecksichern vor-update-2026.12.3-x.dump", _t.Postgres.Aufrufe);
        Assert.Equal("2026.12.2", _t.Aktiv("dev"));
        Assert.Equal("2026.12.1", _t.Vorher("dev"));
        Assert.False(File.Exists(_t.Layout.UpdateLaeuft("dev")));
    }

    [Fact]
    public async Task Alte_Releases_ueber_drei_hinaus_werden_geloescht_benutzte_bleiben()
    {
        await _t.EingerichtetAsync("prod");
        await _t.EingerichtetAsync("dev");
        foreach (var v in new[] { "2026.12.2", "2026.12.3", "2026.12.4", "2026.12.5" })
        {
            _t.Veroeffentlichen(v);
            await _t.Ablauf.AktualisierenAsync("dev", v);
        }

        var releases = Directory.GetDirectories(_t.Layout.Releases).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();

        // Prod nutzt noch 2026.12.1; 2026.12.2 fällt heraus.
        Assert.Equal(["2026.12.1", "2026.12.3", "2026.12.4", "2026.12.5"], releases);
    }

    [Fact]
    public async Task Sichern_schreibt_und_prueft_eine_Sicherung()
    {
        await _t.EingerichtetAsync("dev");

        var datei = await _t.Ablauf.SichernAsync("dev");

        Assert.StartsWith("manuell-", Path.GetFileName(datei), StringComparison.Ordinal);
        Assert.Equal("dump twerp_dev", await File.ReadAllTextAsync(datei));
    }

    [Fact]
    public async Task Update_ohne_Einrichtung_und_unbekannte_Umgebung_werden_abgelehnt()
    {
        await Scheitert(() => _t.Ablauf.AktualisierenAsync("dev", "2026.12.2"), 1);
        await Scheitert(() => _t.Ablauf.AktualisierenAsync("test", "2026.12.2"), 2);
    }

    [Fact]
    public async Task Status_nennt_Version_Dienste_und_Health()
    {
        await _t.EingerichtetAsync("dev");
        _t.Ausgabe.Clear();

        await _t.Ablauf.StatusAsync("dev");

        Assert.Contains("  aktiv:   2026.12.1", _t.Ausgabe);
        Assert.Contains(_t.Ausgabe, z => z.Contains("TwErp-dev läuft", StringComparison.Ordinal));
        Assert.Contains(_t.Ausgabe, z => z.StartsWith("  Health:  200, Version 2026.12.1", StringComparison.Ordinal));
    }
}
