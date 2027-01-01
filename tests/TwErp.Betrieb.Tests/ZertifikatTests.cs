using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwErp.Betrieb.Vertrag;

namespace TwErp.Betrieb.Tests;

/// <summary>Öffentliches Zertifikat holen, umstellen, verlängern und zurück, mit simuliertem Dienst, der echte Zertifikate ausstellt.</summary>
public sealed class ZertifikatTests : IDisposable
{
    private const string Geheim = "streng+geheim/4711";

    private readonly Testinstallation _t = new(server: true);

    public ZertifikatTests()
    {
        _t.Uhr.Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        Jetzt("2027-01-12T18:00:00Z");
    }

    public void Dispose() => _t.Dispose();

    private static DateTimeOffset Utc(string zeit) => DateTimeOffset.Parse(zeit, CultureInfo.InvariantCulture);

    private void Jetzt(string zeit) => _t.Uhr.Angehalten = Utc(zeit);

    private JsonNode Konfig(string umgebung) => JsonNode.Parse(File.ReadAllText(_t.Layout.Konfig(umgebung)))!;

    private Task<int> EinrichtenAsync(string umgebung, string? adresse = null) =>
        _t.Ablauf.EinrichtenAsync(umgebung, _t.ReleaseOrdner("2026.12.1"), new Serverangaben(adresse));

    private readonly Queue<string?> _antworten = new([Geheim]);

    private readonly List<string> _gefragt = [];

    private Task ZertifikatAsync(string umgebung, Zertifikatsangaben angaben) => _t.Ablauf.ZertifikatAsync(umgebung, angaben, (name, _) =>
    {
        _gefragt.Add(name);
        return Task.FromResult(_antworten.Dequeue());
    });

    private static Zertifikatsangaben Mit(string? adresse, string? anbieter = "cloudflare", string? variable = "CF_DNS_API_TOKEN") =>
        new(true, adresse, anbieter, variable is null ? null : [variable]);

    private static Zertifikatsangaben Gemerkt(string? adresse = null) => new(true, adresse);

    private static readonly Zertifikatsangaben Verlaengern = new();

    private async Task<Betriebszustand> ZustandAsync(string umgebung = "prod")
    {
        await new Betriebsdienst(_t.Layout, _t.Werkzeuge, new Dienstkonfiguration(), new KeineVersionen(), new Plattform.EinfacheAuftragsablage(), "2026.12.1", _ => { }).TaktAsync();
        return Zustandsformat.Lesen(Betriebsordner.Zustandsdatei(_t.Layout.Betrieb, umgebung))!;
    }

    private sealed class KeineVersionen : IVeroeffentlichungen
    {
        public Task<IReadOnlyList<Veroeffentlichung>> LadenAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Veroeffentlichung>>([]);
    }

    private sealed class FesteZeit(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    /// <summary>Alles, was an der Umstellung hängt.</summary>
    private string Stand(string umgebung) => string.Join('\n',
        File.ReadAllText(_t.Layout.Konfig(umgebung)), _t.Server.Namen[umgebung], _t.Server.Zertifikate.GetValueOrDefault(umgebung) ?? "eigene",
        File.Exists(_t.Layout.Zertifikat(umgebung)) ? File.ReadAllText(_t.Layout.Zertifikat(umgebung)) : "ohne",
        File.Exists(_t.Layout.ZertifikatwahlDatei(umgebung)) ? File.ReadAllText(_t.Layout.ZertifikatwahlDatei(umgebung)) : "ohne");

    [Fact]
    public async Task Laufende_Installation_mit_Prod_und_Dev_umstellen()
    {
        await EinrichtenAsync("dev", "erp-dev.example");
        await EinrichtenAsync("prod", "erp.example");

        _t.Rechte.Aufrufe.Clear();
        // Konto und Arbeitsdateien: erst schützen, dann holen.
        _t.Zertifikate.Vorher = () => Assert.Contains("schuetzen acme", _t.Rechte.Aufrufe);
        await ZertifikatAsync("dev", Mit("erp-dev.firma.example"));
        Assert.Contains("schuetzen konfig", _t.Rechte.Aufrufe);
        await ZertifikatAsync("prod", Gemerkt("erp.firma.example"));

        Assert.Equal(["CF_DNS_API_TOKEN"], _gefragt);
        Assert.Equal(["erp-dev.firma.example", "erp.firma.example"], _t.Zertifikate.Abrufe.Select(a => a.Wahl.Name));
        Assert.All(_t.Zertifikate.Abrufe, a => Assert.Equal(("cloudflare", "CF_DNS_API_TOKEN=" + Geheim, Zertifikatwahl.Standard), (a.Anbieter, a.Werte, a.Wahl.Acmeserver)));
        Assert.Equal(["dev", "prod"], _t.Server.Verlaengert.Order());
        foreach (var (umgebung, name) in new[] { ("prod", "erp.firma.example"), ("dev", "erp-dev.firma.example") })
        {
            Assert.Equal(name, _t.Server.Namen[umgebung]);
            Assert.Equal(_t.Layout.Zertifikat(umgebung), _t.Server.Zertifikate[umgebung]);
            Assert.Equal(File.ReadAllText(_t.Layout.Zertifikat(umgebung)), _t.Server.Geladen[umgebung]);
            // Der alte Name gilt nicht mehr, der neue schon.
            Assert.Equal($"{Umgebungsprofil.Fuer(umgebung).Hostname};127.0.0.1;localhost;{name}", Konfig(umgebung)["AllowedHosts"]!.GetValue<string>());
        }
        Assert.Equal("https://erp-dev.firma.example/", Konfig("prod")["Umgebung"]!["Partner"]!["Adresse"]!.GetValue<string>());
        Assert.Equal("https://erp.firma.example/", Konfig("dev")["Umgebung"]!["Partner"]!["Adresse"]!.GetValue<string>());
        // Der Ordner mit dem Schlüssel ist geschützt, bevor etwas hineinkommt; der Proxy darf lesen.
        Assert.Contains("erlauben prod caddy RX", _t.Rechte.Aufrufe);
        Assert.Equal(0, _t.Rechte.InhaltBeimErstenErlauben[Path.GetDirectoryName(_t.Layout.Zertifikat("prod"))!]);
        Assert.Contains(_t.Ausgabe, z => z.Contains("erp.example gilt nicht mehr", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Wiederholung_einrichten_und_Update_holen_nichts_neu_und_setzen_nichts_zurueck()
    {
        await EinrichtenAsync("dev", "erp-dev.example");
        await ZertifikatAsync("dev", Mit("erp-dev.firma.example"));
        var (stand, starts) = (Stand("dev"), _t.Server.Proxystarts);
        _t.Dienste.Aufrufe.Clear();

        await ZertifikatAsync("dev", Gemerkt("erp-dev.firma.example"));
        await ZertifikatAsync("dev", Gemerkt());
        _antworten.Enqueue(Geheim);
        await ZertifikatAsync("dev", Mit(null));
        await ZertifikatAsync("dev", Verlaengern);
        Assert.DoesNotContain("stoppen TwErp-dev", _t.Dienste.Aufrufe);
        Assert.Equal(3, _t.Ausgabe.Count(z => z.StartsWith("Nichts zu tun: https://erp-dev.firma.example", StringComparison.Ordinal)));

        _t.Ausgabe.Clear();
        await EinrichtenAsync("dev");
        Assert.DoesNotContain(_t.Ausgabe, z => z.Contains("stammzertifikat", StringComparison.Ordinal));
        _t.Veroeffentlichen("2026.12.2");
        await _t.Ablauf.AktualisierenAsync("dev", "2026.12.2");

        Assert.Single(_t.Zertifikate.Abrufe);
        Assert.Equal((stand, starts), (Stand("dev"), _t.Server.Proxystarts));
    }

    [Fact]
    public async Task Ohne_Zertifikatsdatei_ruehrt_einrichten_den_gemeinsamen_Proxy_nicht_an()
    {
        await EinrichtenAsync("dev", "erp-dev.example");
        await ZertifikatAsync("dev", Mit("erp-dev.firma.example"));
        File.Delete(_t.Layout.Zertifikat("dev"));
        _t.Server.VorProxy = _ => Assert.Fail("Mit fehlender Datei startete der Proxy auch für Prod nicht mehr.");

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => EinrichtenAsync("dev"));

        Assert.Contains("twerp-betrieb zertifikat --umgebung dev", fehler.Message, StringComparison.Ordinal);
        _t.Server.VorProxy = null;
        await ZertifikatAsync("dev", Verlaengern);
        await EinrichtenAsync("dev");
    }

    [Fact]
    public async Task Zwei_Maschinen_der_Hinweis_nennt_den_Befehl_fuer_die_andere()
    {
        await _t.Ablauf.EinrichtenAsync("dev", _t.ReleaseOrdner("2026.12.1"), new Serverangaben("erp-dev.example", "erp.example"));

        await ZertifikatAsync("dev", Mit("erp-dev.firma.example"));

        Assert.Contains(_t.Ausgabe, z => z.Contains("PROD den neuen Namen angeben: twerp-betrieb einrichten --umgebung prod --partner erp-dev.firma.example", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Einrichten_mit_anderem_Namen_verweist_auf_den_richtigen_Befehl()
    {
        await EinrichtenAsync("prod");
        await ZertifikatAsync("prod", Mit("erp.firma.example"));
        var stand = Stand("prod");

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => EinrichtenAsync("prod", "neu.firma.example"));

        Assert.Contains("twerp-betrieb zertifikat --umgebung prod --art oeffentlich --adresse neu.firma.example", fehler.Message, StringComparison.Ordinal);
        Assert.Equal(stand, Stand("prod"));
    }

    [Theory]
    [InlineData("abruf")]
    [InlineData("name")]
    [InlineData("schluessel")]
    [InlineData("laufzeit")]
    [InlineData("uhr")]
    [InlineData("kette")]
    public async Task Ohne_brauchbares_Zertifikat_bleibt_alles_wie_es_war(string was)
    {
        await EinrichtenAsync("prod");
        var (stand, starts) = (Stand("prod"), _t.Server.Proxystarts);
        _t.Dienste.Aufrufe.Clear();
        var ablauf = _t.Ablauf;
        switch (was)
        {
            case "abruf": _t.Zertifikate.Vorher = () => throw new BetriebsException("abgelehnt"); break;
            case "name": _t.Zertifikate.FalscherName = "fremd.example"; break;
            case "schluessel": _t.Zertifikate.FremderSchluessel = true; break;
            // Die Uhr der Maschine geht nach.
            case "uhr": _t.Zertifikate.Vorher = () => Jetzt("2027-01-13T18:00:00Z"); ablauf = new Betriebsablauf(_t.Layout, _t.Werkzeuge with { Zeit = new FesteZeit(Utc("2027-01-12T18:00:00Z")) }, _t.Ausgabe.Add); break;
            case "laufzeit": _t.Zertifikate.Laufzeit = TimeSpan.Zero; break;
            default: ablauf = new Betriebsablauf(_t.Layout, _t.Werkzeuge with { Vertraut = [] }, _t.Ausgabe.Add); break;
        }

        await Assert.ThrowsAsync<BetriebsException>(() => ablauf.ZertifikatAsync("prod", Mit("erp.firma.example"), (_, _) => Task.FromResult<string?>(Geheim)));

        Assert.Equal((stand, starts), (Stand("prod"), _t.Server.Proxystarts));
        Assert.Empty(_t.Dienste.Aufrufe);
        // Ein Zugang, der nichts gebracht hat, wird nicht gemerkt.
        Assert.False(File.Exists(_t.Layout.DnszugangDatei));
        Assert.Empty(_t.Server.Verlaengert);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Antwortet_TW_ERP_danach_nicht_kommt_der_vorige_Stand_zurueck(bool vorherOeffentlich)
    {
        await EinrichtenAsync("dev", "erp-dev.example");
        await EinrichtenAsync("prod");
        if (vorherOeffentlich)
        {
            await ZertifikatAsync("prod", Mit("erp.firma.example"));
            _antworten.Enqueue(Geheim);
        }
        var (stand, dev) = (Stand("prod"), Stand("dev"));
        _t.Server.Stumm.Add("neu.firma.example");

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => ZertifikatAsync("prod", Mit("neu.firma.example")));

        Assert.Contains("Es läuft alles wie vorher: https://" + (vorherOeffentlich ? "erp.firma.example" : "erp.example"), fehler.Message, StringComparison.Ordinal);
        Assert.Equal((stand, dev), (Stand("prod"), Stand("dev")));
        Assert.Equal(vorherOeffentlich, _t.Server.Verlaengert.Contains("prod"));
        Assert.True(_t.Dienste.Laufend["TwErp-prod"]);
        if (vorherOeffentlich)
        {
            Assert.Equal(File.ReadAllText(_t.Layout.Zertifikat("prod")), _t.Server.Geladen["prod"]);
        }
    }

    [Fact]
    public async Task Beim_Umstellen_des_Proxys_sind_Zeitplan_und_Wahl_schon_da()
    {
        await EinrichtenAsync("prod");
        var gesehen = false;
        _t.Server.VorProxy = name =>
        {
            // Endete der Befehl ab hier plötzlich, liefe das Zertifikat ohne beides unbemerkt ab.
            Assert.Equal(["prod"], _t.Server.Verlaengert);
            Assert.Contains(name, File.ReadAllText(_t.Layout.ZertifikatwahlDatei("prod")), StringComparison.Ordinal);
            gesehen = true;
        };

        await ZertifikatAsync("prod", Mit("erp.firma.example"));

        Assert.True(gesehen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Abbruch_mit_vollem_Protokoll_und_stehendem_Dienst_bringt_den_Proxy_trotzdem_zurueck(bool dienstSteht)
    {
        await EinrichtenAsync("dev", "erp-dev.example");
        await EinrichtenAsync("prod");
        var (stand, dev) = (Stand("prod"), Stand("dev"));
        var protokoll = Path.Combine(_t.Layout.Logs("prod"), "betrieb.log");
        _t.Server.VorProxy = name =>
        {
            if (name != "erp.firma.example")
            {
                return;
            }
            // Schreiben scheitert ab jetzt wie bei voller Platte.
            File.Delete(protokoll);
            Directory.CreateDirectory(protokoll);
            if (dienstSteht)
            {
                _t.Gesundheit.Kaputt.Add("2026.12.1");
            }
            throw new OperationCanceledException();
        };

        var fehler = await Record.ExceptionAsync(() => ZertifikatAsync("prod", Mit("erp.firma.example")));

        if (dienstSteht)
        {
            Assert.Contains("ließ sich nicht wiederherstellen", Assert.IsType<BetriebsException>(fehler).Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.IsType<OperationCanceledException>(fehler);
        }
        Assert.Equal((stand, dev), (Stand("prod"), Stand("dev")));
        Assert.Empty(_t.Server.Verlaengert);
    }

    [Fact]
    public async Task Steht_TW_ERP_wird_kein_Zertifikat_verbraucht_und_der_Proxy_bleibt_in_Ruhe()
    {
        await EinrichtenAsync("dev", "erp-dev.example");
        await ZertifikatAsync("dev", Mit("erp-dev.firma.example"));
        var (stand, starts) = (Stand("dev"), _t.Server.Proxystarts);
        _t.Dienste.Laufend["TwErp-dev"] = false;
        _t.Dienste.Aufrufe.Clear();

        Jetzt("2027-04-01T03:00:00Z");
        foreach (var angaben in new[] { Verlaengern, Gemerkt("neu.firma.example"), new(false, "erp-dev.example") })
        {
            var fehler = await Assert.ThrowsAsync<BetriebsException>(() => ZertifikatAsync("dev", angaben));
            Assert.Contains("systemctl start TwErp-dev", fehler.Message, StringComparison.Ordinal);
        }
        Assert.Equal((1, starts, stand), (_t.Zertifikate.Abrufe.Count, _t.Server.Proxystarts, Stand("dev")));
        Assert.Empty(_t.Dienste.Aufrufe);

        _t.Dienste.Laufend["TwErp-dev"] = true;
        await ZertifikatAsync("dev", Verlaengern);
        Assert.Equal(2, _t.Zertifikate.Abrufe.Count);
    }

    [Fact]
    public async Task Verlaengert_wird_erst_im_letzten_Drittel_und_der_Proxy_startet_nur_dann_neu()
    {
        await EinrichtenAsync("prod");
        await ZertifikatAsync("prod", Mit("erp.firma.example"));
        var starts = _t.Server.Proxystarts;
        _t.Dienste.Aufrufe.Clear();

        // 90 Tage ab 12. Januar 18 Uhr: gültig bis 12. April, das letzte Drittel beginnt am 13. März 18 Uhr.
        Jetzt("2027-03-13T17:59:59Z");
        await ZertifikatAsync("prod", Verlaengern);
        Assert.Equal((1, starts), (_t.Zertifikate.Abrufe.Count, _t.Server.Proxystarts));

        Jetzt("2027-03-13T18:00:00Z");
        await ZertifikatAsync("prod", Verlaengern);

        Assert.Equal((2, starts + 1), (_t.Zertifikate.Abrufe.Count, _t.Server.Proxystarts));
        Assert.Equal(File.ReadAllText(_t.Layout.Zertifikat("prod")), _t.Server.Geladen["prod"]);
        Assert.Empty(_t.Dienste.Aufrufe);
        Assert.Equal(Utc("2027-06-11T18:00:00Z"), (await ZustandAsync()).Zertifikat!.Bis);
    }

    [Fact]
    public async Task Gescheiterte_Verlaengerung_laesst_das_alte_in_Betrieb_und_wird_gemeldet_bevor_Browser_warnen()
    {
        await EinrichtenAsync("prod");
        await ZertifikatAsync("prod", Mit("erp.firma.example"));
        var (stand, starts) = (Stand("prod"), _t.Server.Proxystarts);
        _t.Zertifikate.Vorher = () => throw new BetriebsException("abgelehnt");

        Jetzt("2027-03-14T03:00:00Z");
        await Assert.ThrowsAsync<BetriebsException>(() => ZertifikatAsync("prod", Verlaengern));
        Assert.Equal((stand, starts), (Stand("prod"), _t.Server.Proxystarts));
        Assert.Null((await ZustandAsync()).Zertifikat!.Warnung(_t.Uhr.GetUtcNow()));

        // Das letzte Viertel beginnt am 21. März 6 Uhr UTC.
        Jetzt("2027-03-21T06:00:00Z");
        Assert.Equal("ueberfaellig", (await ZustandAsync()).Zertifikat!.Warnung(_t.Uhr.GetUtcNow()));
        await _t.Ablauf.StatusAsync("prod");
        Assert.Contains(_t.Ausgabe, z => z.StartsWith("  Zertifikat: WARNUNG: für erp.firma.example nur noch gültig bis 12.04.2027 20:00", StringComparison.Ordinal));
    }

    [Theory]
    // Anteile der Laufzeit: 90, 45 und 6 Tage, eine Stunde.
    [InlineData("2027-01-01T00:00:00Z", "2027-04-01T00:00:00Z", "2027-03-02T00:00:00Z", "2027-03-09T12:00:00Z")]
    [InlineData("2027-01-01T00:00:00Z", "2027-02-15T00:00:00Z", "2027-01-31T00:00:00Z", "2027-02-03T18:00:00Z")]
    [InlineData("2027-01-01T00:00:00Z", "2027-01-07T00:00:00Z", "2027-01-04T00:00:00Z", "2027-01-05T12:00:00Z")]
    [InlineData("2027-01-01T00:00:00Z", "2027-01-01T01:00:00Z", "2027-01-01T00:30:00Z", "2027-01-01T00:45:00Z")]
    public void Fristen_richten_sich_nach_der_Laufzeit(string ab, string bis, string verlaengern, string warnen)
    {
        var stand = new Zertifikatstand(Utc(ab), Utc(bis));

        Assert.Equal(Utc(verlaengern), stand.VerlaengernAb);
        Assert.Null(stand.Warnung(Utc(warnen).AddSeconds(-1)));
        Assert.Equal("ueberfaellig", stand.Warnung(Utc(warnen)));
        Assert.Equal("ueberfaellig", stand.Warnung(Utc(bis).AddSeconds(-1)));
        Assert.Equal("abgelaufen", stand.Warnung(Utc(bis)));
    }

    [Fact]
    public async Task Zurueck_zur_eigenen_Zertifizierungsstelle()
    {
        await EinrichtenAsync("dev", "erp-dev.example");
        await EinrichtenAsync("prod");
        await ZertifikatAsync("dev", Mit("erp-dev.firma.example"));
        await ZertifikatAsync("prod", Gemerkt("erp.firma.example"));

        await ZertifikatAsync("prod", new(false, "erp.example"));

        Assert.Equal(("erp.example", null), (_t.Server.Namen["prod"], _t.Server.Zertifikate["prod"]));
        Assert.False(File.Exists(_t.Layout.Zertifikat("prod")));
        Assert.Equal(["dev"], _t.Server.Verlaengert);
        Assert.Null((await ZustandAsync()).Zertifikat);
        // Dev braucht den Zugang noch.
        Assert.True(File.Exists(_t.Layout.DnszugangDatei));

        await ZertifikatAsync("dev", new(false));
        Assert.Equal("erp-dev.firma.example", _t.Server.Namen["dev"]);
        Assert.False(File.Exists(_t.Layout.DnszugangDatei));
        await EinrichtenAsync("prod", "neu.example");
    }

    [Fact]
    public async Task Probe_benutzt_den_Uebungsdienst_merkt_den_Zugang_und_stellt_nichts_um()
    {
        await EinrichtenAsync("prod");
        var stand = Stand("prod");
        var ablauf = new Betriebsablauf(_t.Layout, _t.Werkzeuge with { Vertraut = [] }, _t.Ausgabe.Add);

        await ablauf.ZertifikatAsync("prod", Mit("erp.firma.example") with { Probe = true }, (_, _) => Task.FromResult<string?>(Geheim));

        Assert.Equal(Zertifikatwahl.Uebung, _t.Zertifikate.Abrufe.Single().Wahl.Acmeserver);
        Assert.Equal(stand, Stand("prod"));
        await ZertifikatAsync("prod", Gemerkt("erp.firma.example"));
        Assert.Empty(_gefragt);
        Assert.Equal(Zertifikatwahl.Standard, _t.Zertifikate.Abrufe[^1].Wahl.Acmeserver);
    }

    [Fact]
    public async Task Neuer_Zugang_und_Probe_brauchen_einen_frischen_Nachweis()
    {
        await EinrichtenAsync("dev", "erp-dev.example");
        await EinrichtenAsync("prod");
        await ZertifikatAsync("prod", Mit("erp.firma.example"));
        await ZertifikatAsync("dev", Gemerkt("erp-dev.firma.example"));
        Assert.Equal(1, _t.Zertifikate.NeueKonten);

        await ZertifikatAsync("prod", Gemerkt() with { Probe = true });
        Assert.Equal(2, _t.Zertifikate.NeueKonten);

        // Der neue gilt nicht: Der alte bleibt gemerkt.
        var stand = Stand("prod");
        _t.Zertifikate.Vorher = () => throw new BetriebsException("abgelehnt");
        _antworten.Enqueue("falsch-0815");
        await Assert.ThrowsAsync<BetriebsException>(() => ZertifikatAsync("prod", Mit(null)));
        Assert.Equal((3, stand), (_t.Zertifikate.NeueKonten, Stand("prod")));
        Assert.DoesNotContain("falsch-0815", File.ReadAllText(_t.Layout.DnszugangDatei), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Geheimnisse_stehen_in_keiner_Ausgabe_und_in_keinem_Protokoll()
    {
        await EinrichtenAsync("prod");
        await ZertifikatAsync("prod", Mit("erp.firma.example"));
        await _t.Ablauf.StatusAsync("prod");
        await ZustandAsync();

        Assert.DoesNotContain(_t.Ausgabe, z => z.Contains(Geheim, StringComparison.Ordinal));
        var mit = Directory.EnumerateFiles(_t.Layout.Wurzel, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Where(d => d != _t.Layout.Laufsperre && File.ReadAllText(d).Replace("\\u002B", "+", StringComparison.Ordinal).Contains(Geheim, StringComparison.Ordinal));
        Assert.Equal([_t.Layout.DnszugangDatei], mit);
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(_t.Layout.DnszugangDatei));
        }
        var zugang = JsonSerializer.Deserialize<Dnszugang>(File.ReadAllText(_t.Layout.DnszugangDatei))!;
        Assert.DoesNotContain(Geheim, zugang.ToString(), StringComparison.Ordinal);
        Assert.Equal("Schlüssel … und … abgelehnt", zugang.Schwaerzen($"Schlüssel {Geheim} und {Uri.EscapeDataString(Geheim)} abgelehnt"));
    }

    [Fact]
    public async Task Unbrauchbare_Angaben_aendern_nichts_und_wiederholen_kein_Geheimnis()
    {
        await EinrichtenAsync("prod");
        var stand = Stand("prod");
        foreach (var (angaben, text) in new (Zertifikatsangaben, string)[]
        {
            (Mit("erp.firma.example", variable: "CF_DNS_API_TOKEN=" + Geheim), "nur die Namen"),
            (Mit("erp.firma.example", variable: Geheim), "nur die Namen"),
            (Mit("erp.firma.example", anbieter: null), "--anbieter"),
            (Mit("erp.firma.example", anbieter: "--server"), "Kennung des DNS-Anbieters"),
            (Mit("erp"), "eigenen Domain"),
            (Gemerkt("erp.firma.example"), "fehlt der Zugang"),
            (new(Adresse: "erp.firma.example"), "--art"),
            (new(false, Probe: true), "gehören zu"),
            (Gemerkt("erp.firma.example") with { Acmeserver = "http://acme.example/dir" }, "https-Adresse"),
            (Gemerkt("erp.firma.example") with { Dnsserver = "dns.example" }, "IP-Adresse"),
        })
        {
            _antworten.Clear();
            _antworten.Enqueue("egal-1234");
            var fehler = await Assert.ThrowsAsync<BetriebsException>(() => ZertifikatAsync("prod", angaben));
            Assert.Contains(text, fehler.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(Geheim, fehler.Message, StringComparison.Ordinal);
            Assert.Equal(2, fehler.ExitCode);
        }
        Assert.Empty(_t.Zertifikate.Abrufe);
        Assert.Equal(stand, Stand("prod"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("zwei\nzeilen")]
    public async Task Leere_Eingabe_bricht_ab(string? eingabe)
    {
        await EinrichtenAsync("prod");
        _antworten.Clear();
        _antworten.Enqueue(eingabe);

        Assert.Equal(2, (await Assert.ThrowsAsync<BetriebsException>(() => ZertifikatAsync("prod", Mit("erp.firma.example")))).ExitCode);
        Assert.Empty(_t.Zertifikate.Abrufe);
    }

    [Fact]
    public async Task Fehlender_DNS_Eintrag_wird_gemeldet()
    {
        await EinrichtenAsync("prod");
        _t.Server.FuehrtHierher = false;

        // Schon die Probe sagt es, bevor der alte Name nicht mehr gilt.
        await ZertifikatAsync("prod", Mit("erp.firma.example") with { Probe = true });
        Assert.Contains(_t.Ausgabe, z => z.Contains("WARNUNG: erp.firma.example führt im Namensdienst dieses Netzes noch nicht", StringComparison.Ordinal));
        _t.Ausgabe.Clear();
        await ZertifikatAsync("prod", Gemerkt("erp.firma.example"));

        Assert.Contains(_t.Ausgabe, z => z.Contains("WARNUNG: erp.firma.example führt im Namensdienst", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unter_Windows_gibt_es_den_Befehl_nicht()
    {
        using var windows = new Testinstallation();
        await windows.EingerichtetAsync("prod");

        Assert.Equal(2, (await Assert.ThrowsAsync<BetriebsException>(() => windows.Ablauf.ZertifikatAsync("prod", Verlaengern, (_, _) => Task.FromResult<string?>(null)))).ExitCode);
        await windows.Ablauf.StatusAsync("prod");
        Assert.DoesNotContain(windows.Ausgabe, z => z.Contains("Zertifikat", StringComparison.Ordinal));
    }
}
