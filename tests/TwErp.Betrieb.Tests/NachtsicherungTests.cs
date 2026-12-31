using System.Globalization;
using System.Text.Json;
using TwErp.Betrieb.Plattform;
using TwErp.Betrieb.Vertrag;

namespace TwErp.Betrieb.Tests;

/// <summary>
/// Meldung der nächtlichen Sicherung: was der Betriebsdienst weitergibt und ab wann es eine Warnung ist. Feste Uhr, Ortszeit Berlin (im Januar
/// eine Stunde vor UTC); alle Erwartungen sind von Hand gerechnet.
/// </summary>
public sealed class NachtsicherungTests : IDisposable
{
    private readonly Testinstallation _t = new(server: true);
    private readonly List<string> _log = [];

    public NachtsicherungTests()
    {
        _t.Uhr.Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        Jetzt("2027-01-12T18:00:00Z");
    }

    public void Dispose() => _t.Dispose();

    private static DateTimeOffset Utc(string zeit) => DateTimeOffset.Parse(zeit, CultureInfo.InvariantCulture);

    private void Jetzt(string zeit) => _t.Uhr.Angehalten = Utc(zeit);

    private Betriebsdienst Dienst(Testinstallation? t = null) =>
        new((t ?? _t).Layout, (t ?? _t).Werkzeuge, new Dienstkonfiguration(), new KeineVersionen(), new EinfacheAuftragsablage(), "2026.12.1", _log.Add);

    private sealed class KeineVersionen : IVeroeffentlichungen
    {
        public Task<IReadOnlyList<Veroeffentlichung>> LadenAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Veroeffentlichung>>([]);
    }

    private string Zustandsdatei(string umgebung = "prod") => Betriebsordner.Zustandsdatei(_t.Layout.Betrieb, umgebung);

    /// <summary>Ein Durchlauf eines neu gestarteten Dienstes und was er meldet.</summary>
    private async Task<Nachtsicherung> GemeldetAsync()
    {
        await Dienst().TaktAsync();
        return Zustandsformat.Lesen(Zustandsdatei())!.Sicherung!;
    }

    private void Ablegen(params string[] namen)
    {
        foreach (var name in namen)
        {
            File.WriteAllText(Path.Combine(_t.Layout.Sicherungen("prod"), name), "x");
        }
    }

    [Theory]
    // Die Nacht zum 12. um 01:10 Ortszeit; 36 Stunden später ist der 13. um 13:10.
    [InlineData("2027-01-12T00:10:00Z", null, "2027-01-13T12:10:00Z", null)]
    [InlineData("2027-01-12T00:10:00Z", null, "2027-01-13T12:10:01Z", "zuAlt")]
    // Gescheitert zählt sofort, aber nur, solange danach nichts gelang.
    [InlineData("2027-01-12T00:10:00Z", "2027-01-13T00:11:00Z", "2027-01-13T06:00:00Z", "gescheitert")]
    [InlineData("2027-01-13T00:26:00Z", "2027-01-13T00:11:00Z", "2027-01-13T06:00:00Z", null)]
    [InlineData(null, "2027-01-13T00:11:00Z", "2027-01-13T06:00:00Z", "gescheitert")]
    // Nie gelaufen: Die Frist beginnt mit der Einrichtung am 11. um 20:00 UTC.
    [InlineData(null, null, "2027-01-13T08:00:00Z", null)]
    [InlineData(null, null, "2027-01-13T08:00:01Z", "fehlt")]
    public void Warnung_ab_36_Stunden_oder_sofort_nach_einem_Fehler(string? gut, string? gescheitert, string jetzt, string? erwartet) =>
        Assert.Equal(erwartet, new Nachtsicherung(Utc("2027-01-11T20:00:00Z"), gut is null ? null : Utc(gut), gescheitert is null ? null : Utc(gescheitert)).Warnung(Utc(jetzt)));

    [Fact]
    public void Ohne_jede_Angabe_wird_nichts_behauptet() => Assert.Null(new Nachtsicherung(null, null, null).Warnung(Utc("2027-01-13T08:00:00Z")));

    [Fact]
    public async Task Frisch_eingerichtet_wartet_auf_die_erste_Nacht_auch_ueber_einen_Neustart_des_Dienstes()
    {
        await _t.EingerichtetAsync("prod");
        Assert.Equal(new Nachtsicherung(Utc("2027-01-12T18:00:00Z"), null, null), await GemeldetAsync());

        Jetzt("2027-01-14T06:00:01Z");
        var danach = await GemeldetAsync();

        Assert.Equal(new Nachtsicherung(Utc("2027-01-12T18:00:00Z"), null, null), danach);
        Assert.Equal("fehlt", danach.Warnung(Utc("2027-01-14T06:00:01Z")));
    }

    [Fact]
    public async Task Eine_zweite_Umgebung_setzt_die_Frist_der_ersten_nicht_zurueck()
    {
        await _t.EingerichtetAsync("prod");
        await GemeldetAsync();
        Jetzt("2027-01-13T18:00:00Z");
        await _t.Ablauf.EinrichtenAsync("dev", _t.ReleaseOrdner("2026.12.1"), new Serverangaben("dev.example"));

        Assert.Equal(Utc("2027-01-12T18:00:00Z"), (await GemeldetAsync()).Seit);
        Assert.Equal(Utc("2027-01-13T18:00:00Z"), Zustandsformat.Lesen(Zustandsdatei("dev"))!.Sicherung!.Seit);
    }

    [Fact]
    public async Task Entfernte_und_neu_eingerichtete_Umgebung_beginnt_von_vorn()
    {
        await _t.EingerichtetAsync("prod");
        await GemeldetAsync();
        var konfig = File.ReadAllText(_t.Layout.Konfig("prod"));
        File.Delete(_t.Layout.Konfig("prod"));
        await Dienst().TaktAsync();
        File.WriteAllText(_t.Layout.Konfig("prod"), konfig);

        Jetzt("2027-03-01T10:00:00Z");

        Assert.Equal(Utc("2027-03-01T10:00:00Z"), (await GemeldetAsync()).Seit);
    }

    [Fact]
    public async Task Es_zaehlen_nur_fertige_naechtliche_Sicherungen()
    {
        await _t.EingerichtetAsync("prod");
        Jetzt("2027-01-20T12:00:00Z");
        Ablegen("taeglich-20270118-011000.dump", "taeglich-20270119-011003.dump", "taeglich-20270120-011000.dump.teil", "kontrolle.teil",
            "manuell-20270120-090000.dump", "vor-update-2026.12.2-20270120-100000.dump", "vor-ruecksichern-20270120-110000.dump",
            // Eine Uhr, die einmal vorging, soll keinen Ausfall verdecken.
            "taeglich-20300101-011000.dump");

        Assert.Equal(Utc("2027-01-19T00:10:03Z"), (await GemeldetAsync()).Gut);
    }

    [Fact]
    public async Task Gescheiterte_Nacht_wird_gemeldet_bis_eine_gelingt()
    {
        await _t.EingerichtetAsync("prod");
        await GemeldetAsync();
        Jetzt("2027-01-13T00:10:00Z");
        await _t.Ablauf.SichernAsync("prod", naechtlich: true);
        Jetzt("2027-01-14T00:10:00Z");
        _t.Postgres.Vorher = _ => throw new BetriebsException("Platte voll auf /geheim");
        await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.SichernAsync("prod", naechtlich: true));

        Assert.Equal(new Nachtsicherung(Utc("2027-01-12T18:00:00Z"), Utc("2027-01-13T00:10:00Z"), Utc("2027-01-14T00:10:00Z")), await GemeldetAsync());
        // Nur Zeitpunkte: weder Grund noch Ort.
        var datei = await File.ReadAllTextAsync(Zustandsdatei());
        Assert.DoesNotContain("Platte", datei, StringComparison.Ordinal);
        Assert.DoesNotContain(".dump", datei, StringComparison.Ordinal);

        // Eine von Hand ohne --naechtlich ändert daran nichts.
        _t.Postgres.Vorher = null;
        Jetzt("2027-01-14T00:20:00Z");
        await _t.Ablauf.SichernAsync("prod");
        Assert.Equal(Utc("2027-01-14T00:10:00Z"), (await GemeldetAsync()).Gescheitert);

        Jetzt("2027-01-14T00:25:00Z");
        await _t.Ablauf.SichernAsync("prod", naechtlich: true);
        Assert.Equal(new Nachtsicherung(Utc("2027-01-12T18:00:00Z"), Utc("2027-01-14T00:25:00Z"), null), await GemeldetAsync());
    }

    [Fact]
    public async Task Belegte_Installation_und_Sicherung_von_Hand_gelten_nicht_als_gescheiterte_Nacht()
    {
        await _t.EingerichtetAsync("prod");
        using (new FileStream(_t.Layout.Laufsperre, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(Betriebsablauf.ExitGesperrt, (await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.SichernAsync("prod", naechtlich: true))).ExitCode);
        }
        _t.Postgres.Vorher = _ => throw new BetriebsException("Platte voll");
        await Assert.ThrowsAsync<BetriebsException>(() => _t.Ablauf.SichernAsync("prod"));

        Assert.Null((await GemeldetAsync()).Gescheitert);
    }

    [Fact]
    public async Task Unter_Windows_meldet_der_Dienst_keine_naechtliche_Sicherung()
    {
        using var windows = new Testinstallation();
        await windows.EingerichtetAsync("prod");
        await Dienst(windows).TaktAsync();

        var zustand = Zustandsformat.Lesen(Betriebsordner.Zustandsdatei(windows.Layout.Betrieb, "prod"));

        Assert.NotNull(zustand);
        Assert.Null(zustand.Sicherung);
    }

    [Fact]
    public async Task Status_warnt_auch_wenn_nur_noch_von_Hand_gesichert_wird()
    {
        await _t.EingerichtetAsync("prod");
        Jetzt("2027-01-20T12:00:00Z");
        Ablegen("taeglich-20270118-011000.dump", "manuell-20270120-090000.dump");

        await _t.Ablauf.StatusAsync("prod");

        Assert.Contains(_t.Ausgabe, z => z == "  Letzte Sicherung: manuell-20270120-090000.dump  WARNUNG: die nächtliche Sicherung fehlt");
    }

    // ---------- Dienst und Programm verschieden alt ----------

    /// <summary>Zustand, wie ihn der Betriebsdienst von v2026.12.36 schreibt.</summary>
    private const string AlterZustand = """
        {"format":1,"zeit":"2027-01-12T18:00:00+00:00","dienstversion":"2026.12.36","umgebungen":[{"kennung":"prod","aktiv":"2026.12.36","vorher":null}],
        "inDevGelaufen":[],"pruefung":{"versuch":null,"erfolg":null,"fehler":null,"versionen":[]},"stoerung":null,"lauf":null}
        """;

    /// <summary>Was das Programm von v2026.12.36 davon liest.</summary>
    private sealed record Zustand36(
        int Format, DateTimeOffset Zeit, string Dienstversion, IReadOnlyList<Umgebungsstand> Umgebungen, IReadOnlyList<string> InDevGelaufen,
        Versionspruefung Pruefung, string? Stoerung, Laufstand? Lauf);

    [Fact]
    public async Task Alter_Dienst_mit_neuem_Programm_und_umgekehrt()
    {
        await _t.EingerichtetAsync("prod");
        await File.WriteAllTextAsync(Zustandsdatei(), AlterZustand);
        var alt = Zustandsformat.Lesen(Zustandsdatei());
        Assert.Equal("2026.12.36", alt?.Dienstversion);
        Assert.Null(alt!.Sicherung);

        await GemeldetAsync();
        var gelesen = JsonSerializer.Deserialize<Zustand36>(await File.ReadAllTextAsync(Zustandsdatei()), JsonSerializerOptions.Web)!;
        Assert.Equal((1, Utc("2027-01-12T18:00:00Z"), "2026.12.1"), (gelesen.Format, gelesen.Zeit, gelesen.Umgebungen.Single(u => u.Kennung == "prod").Aktiv));
    }

    [Fact]
    public async Task Gedaechtnis_eines_alten_Dienstes_bleibt_erhalten()
    {
        await _t.EingerichtetAsync("prod");
        await File.WriteAllTextAsync(_t.Layout.BetriebGedaechtnis,
            """{"Erledigt":{"a1":"2027-01-12T17:59:00+00:00"},"Laeufe":{},"Pruefung":{"Versuch":null,"Erfolg":null,"Fehler":null,"Versionen":[]}}""");

        Assert.Equal(Utc("2027-01-12T18:00:00Z"), (await GemeldetAsync()).Seit);

        Assert.Contains("a1", await File.ReadAllTextAsync(_t.Layout.BetriebGedaechtnis), StringComparison.Ordinal);
    }
}
