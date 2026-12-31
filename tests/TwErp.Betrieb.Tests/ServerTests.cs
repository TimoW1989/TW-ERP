using System.Text.Json;
using System.Text.Json.Nodes;

namespace TwErp.Betrieb.Tests;

/// <summary>Einrichten und Aktualisieren auf einem Linux-Server, mit simuliertem System.</summary>
public sealed class ServerTests : IDisposable
{
    private readonly Testinstallation _t = new(server: true);

    public void Dispose() => _t.Dispose();

    private JsonNode Konfig(string umgebung) => JsonNode.Parse(File.ReadAllText(_t.Layout.Konfig(umgebung)))!;

    private Task<int> EinrichtenAsync(string umgebung, string? adresse = null, string? partner = null, string version = "2026.12.1") =>
        _t.Ablauf.EinrichtenAsync(umgebung, _t.ReleaseOrdner(version), new Serverangaben(adresse, partner));

    [Fact]
    public async Task Einrichten_legt_Benutzer_Dienste_HTTPS_und_Sicherung_an_und_aendert_beim_zweiten_Mal_nichts()
    {
        Assert.True(await EinrichtenAsync("prod", "https://ERP.example/") > 0);

        var profil = Umgebungsprofil.Fuer("prod");
        Assert.Equal([profil.Dienstkonto, "twerp-prod-pg"], _t.Server.Konten);
        Assert.Equal("erp.example", _t.Server.Namen["prod"]);
        Assert.Equal(Dienstart.Datenbank, _t.Dienste.Definitionen["TwErp-prod-pg"].Art);
        Assert.Equal("twerp-prod-pg", _t.Dienste.Definitionen["TwErp-prod-pg"].Konto);
        Assert.Equal(Dienstart.Betriebsdienst, _t.Dienste.Definitionen["TwErp-Betrieb"].Art);
        Assert.Contains("zeitplan prod", _t.Server.Aufrufe);
        Assert.Contains("  Leseschutz für Zeichnungen und E-Mails: wirksam.", _t.Ausgabe);

        var konfig = Konfig("prod");
        Assert.Equal("https://erp.example/", konfig["Umgebung"]!["Adresse"]!.GetValue<string>());
        Assert.Equal("twerp.localhost;127.0.0.1;localhost;erp.example", konfig["AllowedHosts"]!.GetValue<string>());
        Assert.True(konfig["Betrieb"]!["ForwardedHeaders"]!.GetValue<bool>());
        Assert.Equal("http://127.0.0.1:5100", konfig["Urls"]!.GetValue<string>());

        _t.Dienste.Aufrufe.Clear();
        var vorher = File.ReadAllText(_t.Layout.Konfig("prod"));
        Assert.Equal(0, await EinrichtenAsync("prod"));
        Assert.Equal(vorher, File.ReadAllText(_t.Layout.Konfig("prod")));
        Assert.DoesNotContain(_t.Dienste.Aufrufe, a => a.StartsWith("stoppen", StringComparison.Ordinal) || a.StartsWith("anlegen", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Der_Host_darf_nur_in_Daten_und_Auftraege_schreiben_und_beide_gibt_es_vor_seinem_Start()
    {
        var gesehen = false;
        _t.Dienste.Vorher = was =>
        {
            if (was == "starten TwErp-prod")
            {
                gesehen = _t.Dienste.Definitionen["TwErp-prod"].Schreibt!.All(Directory.Exists);
            }
        };

        await EinrichtenAsync("prod");

        Assert.True(gesehen);
        Assert.Equal(2, _t.Dienste.Definitionen["TwErp-prod"].Schreibt!.Count);
    }

    [Fact]
    public async Task Neue_Adresse_ersetzt_die_alte_auch_bei_der_anderen_Umgebung()
    {
        await EinrichtenAsync("dev", "erp-dev.example");
        await EinrichtenAsync("prod", "erp.example");
        Assert.Equal("https://erp.example/", Konfig("dev")["Umgebung"]!["Partner"]!["Adresse"]!.GetValue<string>());

        await EinrichtenAsync("prod", "neu.example");

        Assert.Equal("https://neu.example/", Konfig("dev")["Umgebung"]!["Partner"]!["Adresse"]!.GetValue<string>());
        Assert.Equal("twerp.localhost;127.0.0.1;localhost;neu.example", Konfig("prod")["AllowedHosts"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("192.0.2.7")]
    [InlineData("erp example")]
    [InlineData("erp.example/pfad")]
    [InlineData("-erp.example")]
    [InlineData("erp.example {\n")]
    public async Task Unbrauchbarer_Name_aendert_nichts(string name)
    {
        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => EinrichtenAsync("prod", name));

        Assert.Equal(2, fehler.ExitCode);
        Assert.False(File.Exists(_t.Layout.Konfig("prod")));
        Assert.Empty(_t.Dienste.Aufrufe);
    }

    [Fact]
    public async Task Zwei_Umgebungen_teilen_sich_keinen_Namen()
    {
        await EinrichtenAsync("dev");

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => EinrichtenAsync("prod"));

        Assert.Contains("--adresse prod.erp.example", fehler.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Kurz_belegte_Installation_wartet_statt_abzubrechen()
    {
        await EinrichtenAsync("prod");
        var andere = new FileStream(_t.Layout.Laufsperre, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var ablauf = new Betriebsablauf(_t.Layout, _t.Werkzeuge with { Warten = new Freigebend(andere) }, _t.Ausgabe.Add);

        Assert.True(File.Exists(await ablauf.SichernAsync("prod")));
    }

    [Fact]
    public async Task Dauerhaft_belegte_Installation_wird_gemeldet()
    {
        await EinrichtenAsync("prod");
        await using var andere = new FileStream(_t.Layout.Laufsperre, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        Assert.Equal(Betriebsablauf.ExitGesperrt, (await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.SichernAsync("prod"))).ExitCode);
    }

    private sealed class Freigebend(FileStream sperre) : IWarten
    {
        public Task WartenAsync(TimeSpan dauer, CancellationToken ct = default) => sperre.DisposeAsync().AsTask();
    }

    [Fact]
    public async Task Ohne_Leseschutz_laeuft_TW_ERP_aber_die_Einrichtung_sagt_es_laut()
    {
        _t.Server.Leseschutz = false;

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => EinrichtenAsync("prod"));

        Assert.Equal(Betriebsablauf.ExitOhneLeseschutz, fehler.ExitCode);
        Assert.Contains(_t.Ausgabe, z => z.Contains("WARNUNG: Der Leseschutz greift", StringComparison.Ordinal));
        Assert.True(_t.Dienste.Laufend["TwErp-prod"]);
        Assert.True(_t.Dienste.Laufend["TwErp-Betrieb"]);
    }

    [Fact]
    public async Task Was_auf_der_anderen_Maschine_in_Dev_gesund_laeuft_darf_nach_Prod()
    {
        _t.Server.AndereMaschine = new Gesundheitsantwort(200, "2026.12.1", "dev", "ok", 0);
        await EinrichtenAsync("prod", "erp.example", "erp-dev.example");
        Assert.Equal("https://erp-dev.example/", Konfig("prod")["Umgebung"]!["Partner"]!["Adresse"]!.GetValue<string>());
        _t.Veroeffentlichen("2026.12.2");

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.AktualisierenAsync("prod", "2026.12.2"));
        Assert.Equal(5, fehler.ExitCode);

        _t.Server.AndereMaschine = new Gesundheitsantwort(200, "2026.12.2", "dev", "ok", 0);
        await _t.Ablauf.AktualisierenAsync("prod", "2026.12.2");
        Assert.Equal("2026.12.2", _t.Aktiv("prod"));
    }

    [Theory]
    [InlineData(200, "prod", 0)]
    [InlineData(503, "dev", 0)]
    [InlineData(200, "dev", 3)]
    public async Task Nur_ein_gesundes_Dev_gibt_frei(int status, string umgebung, int ausstehend)
    {
        _t.Server.AndereMaschine = new Gesundheitsantwort(status, "2026.12.2", umgebung, "ok", ausstehend);
        await EinrichtenAsync("prod", "erp.example", "erp-dev.example");
        _t.Veroeffentlichen("2026.12.2");

        await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.AktualisierenAsync("prod", "2026.12.2"));

        Assert.Equal("2026.12.1", _t.Aktiv("prod"));
    }

    [Fact]
    public async Task Einrichten_einer_veroeffentlichten_Version_prueft_das_Paket()
    {
        _t.Veroeffentlichen("2026.11.4");

        await _t.Ablauf.EinrichtenAsync("dev", _t.ReleaseOrdner("2026.12.1"), new Serverangaben(Version: "2026.11.4"));

        Assert.Equal("2026.11.4", _t.Aktiv("dev"));
        Assert.Contains(_t.Ausgabe, z => z.StartsWith("  Prüfsumme ok", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Programmkopie_ohne_Oberflaeche_wird_nie_zum_Release()
    {
        var ordner = _t.ReleaseOrdner("2026.12.1");
        Directory.Delete(Path.Combine(ordner, "wwwroot"), recursive: true);

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.EinrichtenAsync("dev", ordner));

        Assert.Contains("--version", fehler.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(_t.Layout.Release("2026.12.1")));
    }
}
