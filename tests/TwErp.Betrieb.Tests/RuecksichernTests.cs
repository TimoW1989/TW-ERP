namespace TwErp.Betrieb.Tests;

/// <summary>Sicherung einspielen, auch aus einer anderen Installation.</summary>
public sealed class RuecksichernTests : IDisposable
{
    private readonly Testinstallation _t = new();
    private readonly string _datei;

    public RuecksichernTests() => _datei = Path.Combine(_t.Ordner, "umzug.dump");

    public void Dispose() => _t.Dispose();

    private async Task VorbereitenAsync(Sicherungsinhalt vorlage)
    {
        await _t.EingerichtetAsync("prod");
        File.WriteAllText(_datei, "vorlage");
        _t.Postgres.Inhalte["umzug.dump"] = vorlage;
        _t.Dienste.Aufrufe.Clear();
    }

    private string[] Sicherungen() => Directory.GetFiles(_t.Layout.Sicherungen("prod"));

    [Fact]
    public async Task Spielt_ein_vergleicht_und_behaelt_den_bisherigen_Stand()
    {
        await VorbereitenAsync(FakePostgres.Inhalt("prod", 500));
        File.WriteAllText(_t.Layout.Einrichtungscode("prod"), "alter Code");

        await _t.Ablauf.RuecksichernAsync("prod", _datei, bestaetigt: true);

        Assert.Equal(500, _t.Postgres.Datenbank.Tabellen["auftrag.auftrag"].Zeilen);
        Assert.Contains(_t.Ausgabe, z => z.Contains("alles angekommen – 2 Tabellen, 502 Zeilen, 2 abgelegte Dateien", StringComparison.Ordinal));
        Assert.StartsWith("vor-ruecksichern-", Path.GetFileName(Assert.Single(Sicherungen())), StringComparison.Ordinal);
        Assert.False(File.Exists(_t.Layout.UpdateLaeuft("prod")));
        Assert.False(File.Exists(_t.Layout.Einrichtungscode("prod")));
        Assert.True(_t.Dienste.Laufend["TwErp-prod"]);
        Assert.Equal("vorlage", File.ReadAllText(_datei));
        Assert.Contains("auftrag.auftrag; 500; 500; gleich", File.ReadAllText(Assert.Single(Directory.GetFiles(_t.Layout.Logs("prod"), "abgleich-*.txt"))), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ohne_Bestaetigung_zeigt_es_nur_was_ersetzt_wird()
    {
        await VorbereitenAsync(FakePostgres.Inhalt("prod", 500));

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.RuecksichernAsync("prod", _datei, bestaetigt: false));

        Assert.Equal(7, fehler.ExitCode);
        Assert.Equal(1, _t.Postgres.Datenbank.Tabellen["auftrag.auftrag"].Zeilen);
        Assert.Empty(Sicherungen());
        Assert.Empty(_t.Dienste.Aufrufe);
    }

    [Theory]
    [InlineData("dev", "kern/001", "PROD und DEV bleiben getrennt")]
    [InlineData(null, "kern/001", "Umgebungsmarke fehlt")]
    [InlineData("prod", "kern/999", "neueren Version")]
    public async Task Unpassende_Sicherung_aendert_nichts(string? umgebung, string migration, string grund)
    {
        await VorbereitenAsync(FakePostgres.Inhalt(umgebung, 500, migration));

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.RuecksichernAsync("prod", _datei, bestaetigt: true));

        Assert.Equal(5, fehler.ExitCode);
        Assert.Contains(grund, fehler.Message, StringComparison.Ordinal);
        Assert.Empty(_t.Dienste.Aufrufe);
        Assert.Empty(Sicherungen());
    }

    [Fact]
    public async Task Fehlt_etwas_nach_dem_Einspielen_kommt_der_bisherige_Stand_zurueck()
    {
        await VorbereitenAsync(FakePostgres.Inhalt("prod", 500));
        _t.Postgres.Verlust = i => i.Zeilen > 400 ? FakePostgres.Inhalt("prod", 499) : i;

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.RuecksichernAsync("prod", _datei, bestaetigt: true));

        Assert.Equal(Betriebsablauf.ExitRueckfall, fehler.ExitCode);
        Assert.Contains("auftrag.auftrag: 499 statt 500 Zeilen", fehler.Message, StringComparison.Ordinal);
        Assert.Equal(1, _t.Postgres.Datenbank.Tabellen["auftrag.auftrag"].Zeilen);
        Assert.True(_t.Dienste.Laufend["TwErp-prod"]);
        Assert.False(File.Exists(_t.Layout.UpdateLaeuft("prod")));
    }

    [Fact]
    public async Task Unterbrochenes_Einspielen_raeumt_der_naechste_Befehl_auf()
    {
        await VorbereitenAsync(FakePostgres.Inhalt("prod", 500));
        _t.Host.VorMigration = () => throw new OperationCanceledException();
        await Assert.ThrowsAsync<OperationCanceledException>(() => _t.Ablauf.RuecksichernAsync("prod", _datei, bestaetigt: true));
        Assert.True(File.Exists(_t.Layout.UpdateLaeuft("prod")));

        Assert.True(await _t.Ablauf.StartwaechterAsync("prod"));

        Assert.Equal(1, _t.Postgres.Datenbank.Tabellen["auftrag.auftrag"].Zeilen);
        Assert.Equal("2026.12.1", _t.Aktiv("prod"));
        Assert.True(_t.Dienste.Laufend["TwErp-prod"]);
    }

    [Fact]
    public async Task Naechtliche_Sicherung_raeumt_auf_laesst_aber_die_von_Hand()
    {
        await _t.EingerichtetAsync("dev");
        var ordner = _t.Layout.Sicherungen("dev");
        foreach (var name in new[] { "manuell-20200101-010000", "taeglich-20260101-010000", "taeglich-20260102-010000", "taeglich-20260103-010000" })
        {
            File.WriteAllText(Path.Combine(ordner, name + ".dump"), "x");
        }

        var neu = await _t.Ablauf.SichernAsync("dev", naechtlich: true);

        Assert.StartsWith("taeglich-", Path.GetFileName(neu), StringComparison.Ordinal);
        Assert.Equal(new[] { "manuell-20200101-010000.dump", Path.GetFileName(neu), "taeglich-20260102-010000.dump", "taeglich-20260103-010000.dump" }.Order(StringComparer.Ordinal),
            Directory.GetFiles(ordner).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Gescheiterte_naechtliche_Sicherung_laesst_keine_Datei_zurueck()
    {
        await _t.EingerichtetAsync("dev");
        _t.Postgres.Vorher = _ => throw new BetriebsException("Platte voll");

        await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.SichernAsync("dev", naechtlich: true));

        Assert.Empty(Directory.GetFiles(_t.Layout.Sicherungen("dev")));
    }
}
