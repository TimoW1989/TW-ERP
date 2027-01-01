using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Betrieb.Vertrag;
using TwErp.Kernel.Data.Betrieb;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Update über die Oberfläche (Paket 7a) auf der Seite des Hosts: Rechte, Passwort und Kontosperre, Vorlauf, Auftrag, Ergebnis,
/// Protokoll. Den Betriebsdienst spielt der Test über dieselben Dateien.
/// </summary>
public sealed class UpdateDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>, IDisposable
{
    private const string Passwort = "Update-Passwort-2027";
    private const string Installiert = "2026.12.1";
    private const string Neu = "2026.12.2";

    private readonly string _betrieb = Directory.CreateTempSubdirectory("twerp-betrieb-").FullName;
    private readonly Uhr _uhr = new();
    private readonly List<WebApplicationFactory<Program>> _hosts = [];

    public void Dispose()
    {
        foreach (var host in _hosts)
        {
            host.Dispose();
        }
        Directory.Delete(_betrieb, recursive: true);
    }

    private sealed class Uhr : TimeProvider
    {
        public TimeSpan Versatz { get; set; }

        /// <summary>Feste Zeit statt der echten.</summary>
        public DateTimeOffset? Angehalten { get; set; }

        public override DateTimeOffset GetUtcNow() => Angehalten ?? DateTimeOffset.UtcNow + Versatz;
    }

    private static Uri U(string pfad = "") => new("/api/system/update" + pfad, UriKind.Relative);

    /// <summary>Host wie in einer Installation; der Wächter läuft nur auf Zuruf. Mehrere Hosts = Neustart.</summary>
    private WebApplicationFactory<Program> Host(string umgebung = "dev", string version = Installiert)
    {
        var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.AddSingleton(new BetriebsdienstOptionen(_betrieb, umgebung, Unterstuetzt: true, WaechterAktiv: false));
            s.AddSingleton(new Hostversion(version));
            s.AddSingleton<TimeProvider>(_uhr);
        }));
        _hosts.Add(host);
        return host;
    }

    private static async Task WaechterAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<Updatesteuerung>().DurchlaufAsync(CancellationToken.None);
    }

    private void DienstMeldet(string umgebung = "dev", Laufstand? lauf = null, string[]? inDev = null, string? stoerung = null, DateTimeOffset? geprueft = null, TimeSpan? alter = null, Nachtsicherung? sicherung = null, Zertifikatstand? zertifikat = null)
    {
        Directory.CreateDirectory(Betriebsordner.Auftraege(_betrieb, umgebung));
        Directory.CreateDirectory(Betriebsordner.Zustand(_betrieb, umgebung));
        var jetzt = _uhr.GetUtcNow();
        File.WriteAllBytes(Betriebsordner.Zustandsdatei(_betrieb, umgebung), Zustandsformat.Schreiben(new Betriebszustand(
            Zustandsformat.Nummer, jetzt - (alter ?? TimeSpan.Zero), Installiert,
            [new Umgebungsstand("dev", Installiert, null), new Umgebungsstand("prod", Installiert, null)], inDev ?? [],
            new Versionspruefung(geprueft ?? jetzt, geprueft ?? jetzt, null, [new Veroeffentlichung(Neu, jetzt, true, ["Neues"]), new Veroeffentlichung(Installiert, jetzt, true, [])]),
            stoerung, lauf, sicherung, zertifikat)));
    }

    private Updateauftrag? Auftrag(string umgebung = "dev")
    {
        var dateien = Directory.GetFiles(Betriebsordner.Auftraege(_betrieb, umgebung));
        if (dateien.Length == 0)
        {
            return null;
        }
        var datei = Assert.Single(dateien);
        var (auftrag, grund) = Auftragsformat.Lesen(File.ReadAllBytes(datei), Path.GetFileName(datei));
        Assert.Null(grund);
        File.Delete(datei);
        return auftrag;
    }

    /// <summary>Benutzer mit eigenem, schon geändertem Passwort; angemeldet am Host.</summary>
    private static async Task<(HttpClient Client, string Name)> AngemeldetAsync(WebApplicationFactory<Program> host, bool systemverwalter = true, string rolle = Systemrollen.Administrator)
    {
        const string Start = "Start-Passwort-2027";
        var name = $"up{Guid.NewGuid():N}"[..16];
        using var admin = host.Als(Systemrollen.Administrator);
        var rollen = await admin.GetFromJsonAsync<JsonElement>(new Uri("/api/system/rollen", UriKind.Relative));
        var rolleId = rollen.EnumerateArray().Single(r => r.GetProperty("name").GetString() == rolle).GetProperty("id").GetGuid();
        using var angelegt = await admin.PostAsJsonAsync(new Uri("/api/system/benutzer", UriKind.Relative), new
        {
            anmeldename = name,
            name = "Test " + name,
            startpasswort = Start,
            aktiv = true,
            systemverwalter,
            mandanten = new[] { new { nummer = "900", rollen = new[] { rolleId } } },
        });
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        var client = await AnmeldenAsync(host, name, Start);
        using var gewechselt = await client.PostAsJsonAsync(new Uri("/api/system/ich/passwort", UriKind.Relative), new { alt = Start, neu = Passwort });
        Assert.Equal(HttpStatusCode.OK, gewechselt.StatusCode);
        return (client, name);
    }

    private static async Task<HttpClient> AnmeldenAsync(WebApplicationFactory<Program> host, string name, string passwort, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-TW-Anfrage", "1");
        using var antwort = await client.PostAsJsonAsync(new Uri("/api/system/anmeldung", UriKind.Relative), new { anmeldename = name, passwort });
        Assert.Equal(erwartet, antwort.StatusCode);
        return client;
    }

    private static Task<HttpResponseMessage> StartenAsync(HttpClient client, string version = Neu, int vorlauf = 5, string passwort = Passwort) =>
        client.PostAsJsonAsync(U(), new { version, vorlaufMinuten = vorlauf, passwort });

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        return dokument.RootElement.Clone();
    }

    private static Task<JsonElement> SeiteAsync(HttpClient client) => client.GetFromJsonAsync<JsonElement>(U());

    private async Task AufraeumenAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<Updatesteuerung>().AbbrechenAsync("test", CancellationToken.None);
        await db.AusfuehrenAsync("delete from \"{p}kern\".updatelauf");
        await db.AusfuehrenAsync("delete from \"{p}kern\".updateeinstellung");
    }

    // ---------- Rechte und Passwort ----------

    [DatenbankFact]
    public async Task Nur_Systemverwalter_mit_dem_Recht_kommen_an_die_Seite()
    {
        DienstMeldet();
        var host = Host();
        var (verwalter, _) = await AngemeldetAsync(host);
        var (administrator, _) = await AngemeldetAsync(host, systemverwalter: false);
        var (ohneRecht, _) = await AngemeldetAsync(host, systemverwalter: true, rolle: Systemrollen.Vertrieb);
        using (verwalter)
        using (administrator)
        using (ohneRecht)
        {
            Assert.Equal(HttpStatusCode.OK, (await verwalter.GetAsync(U())).StatusCode);
            foreach (var (client, fehlt) in new[] { (administrator, "systemverwalter"), (ohneRecht, "system.update.ausfuehren") })
            {
                foreach (var antwort in new[]
                {
                    await client.GetAsync(U()), await StartenAsync(client), await client.PostAsync(U("/abbrechen"), null), await client.PostAsync(U("/pruefen"), null),
                    await client.PutAsJsonAsync(U("/einstellungen"), new { taeglichPruefen = false, vorlaufMinuten = 1 }),
                })
                {
                    Assert.Equal(HttpStatusCode.Forbidden, antwort.StatusCode);
                    Assert.Equal(fehlt, (await Json(antwort)).GetProperty("berechtigung").GetString());
                }
                // Den Hinweis sieht jeder Angemeldete.
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(U("/hinweis"))).StatusCode);
            }
        }
        Assert.Null(Auftrag());
        using var fremd = host.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await fremd.GetAsync(U("/hinweis"))).StatusCode);
    }

    /// <summary>Jeder offene Browser fragt regelmäßig: das darf die gleitende Sitzungsdauer nicht am Leben halten.</summary>
    [DatenbankFact]
    public async Task Hinweis_verlaengert_die_Sitzung_nicht()
    {
        var host = Host();
        var (client, _) = await AngemeldetAsync(host);
        using (client)
        {
            // Die Tests prüfen den Stempel bei jeder Anfrage, jede andere Anfrage erneuert das Cookie.
            using var ich = await client.GetAsync(new Uri("/api/system/ich", UriKind.Relative));
            Assert.True(ich.Headers.Contains("Set-Cookie"));
            _uhr.Versatz = TimeSpan.FromHours(5);
            using var hinweis = await client.GetAsync(U("/hinweis"));
            Assert.Equal(HttpStatusCode.OK, hinweis.StatusCode);
            Assert.False(hinweis.Headers.Contains("Set-Cookie"));
        }
    }

    [DatenbankFact]
    public async Task Ohne_CSRF_Kopf_startet_nichts()
    {
        DienstMeldet();
        var host = Host();
        var (client, _) = await AngemeldetAsync(host);
        using (client)
        {
            client.DefaultRequestHeaders.Remove("X-TW-Anfrage");
            using var antwort = await StartenAsync(client);
            Assert.Equal(HttpStatusCode.Forbidden, antwort.StatusCode);
            Assert.Equal("Anfrage abgelehnt", (await Json(antwort)).GetProperty("title").GetString());
        }
    }

    [DatenbankFact]
    public async Task Falsches_Passwort_startet_nichts_und_zaehlt_fuer_die_Kontosperre()
    {
        DienstMeldet();
        var host = Host();
        var (client, name) = await AngemeldetAsync(host);
        using (client)
        {
            // Ungültige Eingaben kosten keinen Versuch.
            Assert.Equal(HttpStatusCode.Conflict, (await StartenAsync(client, version: "2026.12.77", passwort: "falsch")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await StartenAsync(client, vorlauf: 121, passwort: "falsch")).StatusCode);
            for (var i = 0; i < 5; i++)
            {
                using var falsch = await StartenAsync(client, passwort: "falsch-falsch-falsch");
                Assert.Equal(HttpStatusCode.BadRequest, falsch.StatusCode);
                Assert.True((await Json(falsch)).GetProperty("errors").TryGetProperty("passwort", out _));
            }
            using var gesperrt = await StartenAsync(client);
            Assert.Equal(HttpStatusCode.BadRequest, gesperrt.StatusCode);
            (await AnmeldenAsync(host, name, Passwort, HttpStatusCode.Unauthorized)).Dispose();
        }
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}benutzer\".anmeldeereignis where anmeldename = '{name}' and art = 'Sperre'"));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}kern\".updatelauf"));
        Assert.Null(Auftrag());
    }

    [DatenbankFact]
    public async Task Demobenutzer_koennen_kein_Update_starten()
    {
        DienstMeldet();
        var host = Host();
        await db.AusfuehrenAsync("update \"{p}benutzer\".benutzer set systemverwalter = true where anmeldename = 'demo.admin'");
        try
        {
            using var demo = await AnmeldenAsync(host, "demo.admin", Demobenutzer("demo.admin"));
            using var antwort = await StartenAsync(demo, passwort: Demobenutzer("demo.admin"));
            Assert.Equal(HttpStatusCode.Forbidden, antwort.StatusCode);
            Assert.Contains("Demobenutzer", (await SeiteAsync(demo)).GetProperty("startsperre").GetString(), StringComparison.Ordinal);
        }
        finally
        {
            await db.AusfuehrenAsync("update \"{p}benutzer\".benutzer set systemverwalter = false where anmeldename = 'demo.admin'");
        }
        Assert.Null(Auftrag());
    }

    private static string Demobenutzer(string name) => Kernel.Data.Benutzer.Demobenutzer.Alle.Single(d => d.Anmeldename == name).Passwort;

    // ---------- Vorlauf, Auftrag, Ergebnis ----------

    [DatenbankFact]
    public async Task Vorlauf_erscheint_bei_allen_und_laesst_sich_bis_zum_Start_abbrechen()
    {
        DienstMeldet();
        var host = Host();
        var (client, name) = await AngemeldetAsync(host);
        var (kollege, _) = await AngemeldetAsync(host, systemverwalter: false, rolle: Systemrollen.Vertrieb);
        using (client)
        using (kollege)
        {
            Assert.Equal(JsonValueKind.Null, (await kollege.GetFromJsonAsync<JsonElement>(U("/hinweis"))).GetProperty("lauf").ValueKind);
            using var gestartet = await StartenAsync(client);
            Assert.Equal(HttpStatusCode.Accepted, gestartet.StatusCode);
            using var zweites = await StartenAsync(client);
            Assert.Equal(HttpStatusCode.Conflict, zweites.StatusCode);

            var hinweis = await kollege.GetFromJsonAsync<JsonElement>(U("/hinweis"));
            Assert.Equal(("geplant", Neu), (hinweis.GetProperty("lauf").GetProperty("status").GetString(), hinweis.GetProperty("lauf").GetProperty("auf").GetString()));
            Assert.DoesNotContain(name, hinweis.GetRawText(), StringComparison.Ordinal);
            var rest = hinweis.GetProperty("lauf").GetProperty("faelligAm").GetDateTimeOffset() - hinweis.GetProperty("jetzt").GetDateTimeOffset();
            Assert.InRange(rest.TotalMinutes, 4.5, 5);
            await WaechterAsync(host);
            Assert.Null(Auftrag());

            using var abgebrochen = await client.PostAsync(U("/abbrechen"), null);
            Assert.Equal(HttpStatusCode.NoContent, abgebrochen.StatusCode);
            _uhr.Versatz = TimeSpan.FromMinutes(6);
            await WaechterAsync(host);
            Assert.Null(Auftrag());
            Assert.Equal(JsonValueKind.Null, (await kollege.GetFromJsonAsync<JsonElement>(U("/hinweis"))).GetProperty("lauf").ValueKind);
            DienstMeldet();
            var eintrag = Assert.Single((await SeiteAsync(client)).GetProperty("protokoll").EnumerateArray());
            Assert.Equal(("abgebrochen", name, $"Abgebrochen von {name}."),
                (eintrag.GetProperty("status").GetString(), eintrag.GetProperty("benutzer").GetString(), eintrag.GetProperty("grund").GetString()));
        }
        await AufraeumenAsync(host);
    }

    [DatenbankFact]
    public async Task Faelliges_Update_wird_einmal_beauftragt_und_das_Ergebnis_nach_dem_Neustart_eingetragen()
    {
        DienstMeldet();
        var host = Host();
        var (client, name) = await AngemeldetAsync(host);
        using (client)
        {
            using var gestartet = await StartenAsync(client, vorlauf: 1);
            var id = (await Json(gestartet)).GetProperty("id").GetGuid().ToString("N");
            _uhr.Versatz = TimeSpan.FromMinutes(1.1);
            await WaechterAsync(host);
            await WaechterAsync(host);

            var auftrag = Auftrag()!;
            Assert.Equal(new Updateauftrag(1, id, "aktualisieren", "dev", Neu, name, auftrag.Zeitpunkt), auftrag);
            Assert.InRange((_uhr.GetUtcNow() - auftrag.Zeitpunkt).TotalSeconds, 0, 30);
            using var zuSpaet = await client.PostAsync(U("/abbrechen"), null);
            Assert.Equal(HttpStatusCode.Conflict, zuSpaet.StatusCode);

            // Der Betriebsdienst meldet Schritte, der Host zeigt sie allen.
            var lauf = new Laufstand(id, "dev", Installiert, Neu, name, _uhr.GetUtcNow(), Updateschritt.Sichern);
            DienstMeldet(lauf: lauf);
            await WaechterAsync(host);
            Assert.Equal("sichern", (await client.GetFromJsonAsync<JsonElement>(U("/hinweis"))).GetProperty("lauf").GetProperty("schritt").GetString());

            // Neustart mit der neuen Version: sie findet den offenen Lauf in der Datenbank und das Ergebnis beim Dienst.
            DienstMeldet(lauf: lauf with { Ende = _uhr.GetUtcNow(), Ergebnis = Laufergebnis.Erfolgreich, Schritt = Updateschritt.Pruefen });
            var neu = Host(version: Neu);
            await WaechterAsync(neu);
            using var danach = await AnmeldenAsync(neu, name, Passwort);
            var hinweis = await danach.GetFromJsonAsync<JsonElement>(U("/hinweis"));
            Assert.Equal((Neu, JsonValueKind.Null), (hinweis.GetProperty("version").GetString(), hinweis.GetProperty("lauf").ValueKind));
            var seite = await SeiteAsync(danach);
            Assert.Empty(seite.GetProperty("versionen").EnumerateArray());
            var eintrag = Assert.Single(seite.GetProperty("protokoll").EnumerateArray());
            Assert.Equal((Installiert, Neu, "erfolgreich"),
                (eintrag.GetProperty("von").GetString(), eintrag.GetProperty("auf").GetString(), eintrag.GetProperty("status").GetString()));
        }
        await AufraeumenAsync(host);
    }

    [DatenbankFact]
    public async Task Rueckfall_steht_mit_Grund_im_Protokoll_und_ein_neuer_Versuch_ist_moeglich()
    {
        DienstMeldet();
        var host = Host();
        var (client, name) = await AngemeldetAsync(host);
        using (client)
        {
            using var gestartet = await StartenAsync(client, vorlauf: 0);
            // Auch ohne Vorlauf sieht jeder offene Browser vorher den Hinweis.
            await WaechterAsync(host);
            Assert.Null(Auftrag());
            _uhr.Versatz = TimeSpan.FromSeconds(31);
            await WaechterAsync(host);
            var auftrag = Auftrag()!;
            DienstMeldet(lauf: new Laufstand(auftrag.Kennung, "dev", Installiert, Neu, name, _uhr.GetUtcNow(), Updateschritt.Rueckfall, _uhr.GetUtcNow(), Laufergebnis.Rueckfall, "Health-Check nicht grün"));
            await WaechterAsync(host);

            var seite = await SeiteAsync(client);
            var eintrag = Assert.Single(seite.GetProperty("protokoll").EnumerateArray());
            Assert.Equal(("rueckfall", "Health-Check nicht grün"), (eintrag.GetProperty("status").GetString(), eintrag.GetProperty("grund").GetString()));
            Assert.Equal(JsonValueKind.Null, seite.GetProperty("lauf").ValueKind);
            using var nochmal = await StartenAsync(client);
            Assert.Equal(HttpStatusCode.Accepted, nochmal.StatusCode);
        }
        await AufraeumenAsync(host);
    }

    [DatenbankFact]
    public async Task Verpasster_Termin_und_stummer_Betriebsdienst_verfallen()
    {
        DienstMeldet();
        var host = Host();
        var (client, _) = await AngemeldetAsync(host);
        using (client)
        {
            // Host stand zum Termin still: kein überraschendes Update danach.
            using (await StartenAsync(client, vorlauf: 5))
            {
                _uhr.Versatz = TimeSpan.FromMinutes(20);
                await WaechterAsync(host);
                Assert.Null(Auftrag());
            }
            DienstMeldet();
            using (await StartenAsync(client, vorlauf: 0))
            {
                _uhr.Versatz += TimeSpan.FromSeconds(31);
                await WaechterAsync(host);
                Assert.NotNull(Auftrag());
                _uhr.Versatz += TimeSpan.FromMinutes(11);
                await WaechterAsync(host);
                Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}kern\".updatelauf where status = 'beauftragt'"));
                _uhr.Versatz += TimeSpan.FromMinutes(2);
                await WaechterAsync(host);
            }
            var protokoll = (await SeiteAsync(client)).GetProperty("protokoll").EnumerateArray().ToList();
            Assert.All(protokoll, p => Assert.Equal("verfallen", p.GetProperty("status").GetString()));
            Assert.Contains("TwErp-Betrieb", protokoll[0].GetProperty("grund").GetString(), StringComparison.Ordinal);
            Assert.Contains("geplanten Zeitpunkt", protokoll[1].GetProperty("grund").GetString(), StringComparison.Ordinal);
        }
        await AufraeumenAsync(host);
    }

    // ---------- Nächtliche Sicherung ----------

    private static DateTimeOffset Utc(string zeit) => DateTimeOffset.Parse(zeit, System.Globalization.CultureInfo.InvariantCulture);

    private static (string? Zuletzt, string? Warnung)? Sicherung(JsonElement antwort) =>
        antwort.GetProperty("sicherung") is { ValueKind: JsonValueKind.Object } s ? (s.GetProperty("zuletzt").GetString(), s.GetProperty("warnung").GetString()) : null;

    [DatenbankFact]
    public async Task Naechtliche_Sicherung_steht_auf_der_Seite_und_ihre_Warnung_nur_beim_Systemverwalter_im_Hinweis()
    {
        // Weit voraus, damit kein Cookie nach der echten Uhr abläuft.
        _uhr.Angehalten = Utc("2099-01-13T12:10:00Z");
        var host = Host();
        var (verwalter, _) = await AngemeldetAsync(host);
        var (administrator, _) = await AngemeldetAsync(host, systemverwalter: false);
        var (ohneRecht, _) = await AngemeldetAsync(host, systemverwalter: true, rolle: Systemrollen.Vertrieb);
        using (verwalter)
        using (administrator)
        using (ohneRecht)
        {
            var (seit, nacht, spaeter) = (Utc("2099-01-01T08:00:00Z"), Utc("2099-01-12T00:10:00Z"), Utc("2099-01-13T00:20:00Z"));
            const string Nacht = "2099-01-12T00:10:00+00:00";
            foreach (var (stand, seite, warnt) in new (Nachtsicherung?, (string?, string?)?, bool)[]
            {
                (null, null, false),
                (new(seit, nacht, null), (Nacht, null), false), // genau 36 Stunden
                (new(seit, nacht.AddSeconds(-1), null), ("2099-01-12T00:09:59+00:00", "zuAlt"), true),
                (new(seit, nacht, spaeter), (Nacht, "gescheitert"), true),
                (new(seit, null, null), (null, "fehlt"), true),
                (new(Utc("2099-01-13T08:00:00Z"), null, null), (null, null), false), // heute eingerichtet
            })
            {
                DienstMeldet(sicherung: stand);
                Assert.Equal(seite, Sicherung(await SeiteAsync(verwalter)));
                Assert.Equal(warnt ? seite : null, Sicherung(await verwalter.GetFromJsonAsync<JsonElement>(U("/hinweis"))));
                Assert.Null(Sicherung(await administrator.GetFromJsonAsync<JsonElement>(U("/hinweis"))));
                Assert.Null(Sicherung(await ohneRecht.GetFromJsonAsync<JsonElement>(U("/hinweis"))));
            }

            // Steht der Betriebsdienst, weiß niemand, ob seitdem gesichert wurde.
            DienstMeldet(sicherung: new(seit, null, spaeter), alter: TimeSpan.FromMinutes(2));
            Assert.Null(Sicherung(await SeiteAsync(verwalter)));
            Assert.Null(Sicherung(await verwalter.GetFromJsonAsync<JsonElement>(U("/hinweis"))));
        }
    }

    [DatenbankFact]
    public async Task Zertifikat_steht_auf_der_Seite_und_seine_Warnung_nur_beim_Systemverwalter_im_Hinweis()
    {
        _uhr.Angehalten = Utc("2099-03-09T11:59:00Z");
        var host = Host();
        var (verwalter, _) = await AngemeldetAsync(host);
        var (administrator, _) = await AngemeldetAsync(host, systemverwalter: false);
        using (verwalter)
        using (administrator)
        {
            static (string?, string?)? Zertifikat(JsonElement antwort) => antwort.GetProperty("zertifikat") is { ValueKind: JsonValueKind.Object } z
                ? (z.GetProperty("gueltigBis").GetString(), z.GetProperty("warnung").GetString()) : null;
            // 80 Minuten, damit die Anmeldung den Ablauf erlebt; das letzte Viertel beginnt um 12 Uhr.
            var ab = Utc("2099-03-09T11:00:00Z");
            const string Bis = "2099-03-09T12:20:00+00:00";
            foreach (var (jetzt, warnung) in new[] { ("2099-03-09T11:59:59Z", null), ("2099-03-09T12:00:00Z", "ueberfaellig"), ("2099-03-09T12:20:00Z", "abgelaufen") })
            {
                _uhr.Angehalten = Utc(jetzt);
                DienstMeldet(zertifikat: new(ab, ab.AddMinutes(80)));
                Assert.Equal((Bis, warnung), Zertifikat(await SeiteAsync(verwalter)));
                Assert.Equal(warnung is null ? null : (Bis, warnung), Zertifikat(await verwalter.GetFromJsonAsync<JsonElement>(U("/hinweis"))));
                Assert.Null(Zertifikat(await administrator.GetFromJsonAsync<JsonElement>(U("/hinweis"))));
            }
            DienstMeldet();
            Assert.Null(Zertifikat(await SeiteAsync(verwalter)));
        }
    }

    private sealed record Antwort(string Name, string Methode, string Pfad, int Status, string[]? Felder);

    /// <summary>
    /// Die Oberfläche und ihre nachgestellten Antworten (Vitest, E2E) richten sich nach <c>tests/updateantworten.json</c>; hier antwortet der
    /// echte Host. Anlass: „Jetzt prüfen“ antwortete 202 ohne Inhalt, die Nachstellung mit 204 verdeckte den Fehler der Oberfläche.
    /// </summary>
    [DatenbankFact]
    public async Task Antworten_des_Hosts_sind_die_der_Oberflaeche()
    {
        var vertrag = JsonSerializer.Deserialize<List<Antwort>>(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "updateantworten.json")), JsonSerializerOptions.Web)!;
        Assert.Equal(["seite", "hinweis", "starten", "abbrechen", "pruefen", "einstellungen"], vertrag.Select(a => a.Name));
        DienstMeldet();
        var host = Host();
        var (client, _) = await AngemeldetAsync(host);
        using (client)
        {
            foreach (var a in vertrag)
            {
                using var anfrage = new HttpRequestMessage(new HttpMethod(a.Methode), U(a.Pfad));
                anfrage.Content = a.Name switch
                {
                    "starten" => JsonContent.Create(new { version = Neu, vorlaufMinuten = 5, passwort = Passwort }),
                    "einstellungen" => JsonContent.Create(new { taeglichPruefen = true, vorlaufMinuten = 5 }),
                    _ => null,
                };
                using var antwort = await client.SendAsync(anfrage);
                var inhalt = await antwort.Content.ReadAsStringAsync();
                Assert.True(a.Status == (int)antwort.StatusCode, $"{a.Name}: {antwort.StatusCode} {inhalt}");
                Assert.Equal(a.Felder?.Order(StringComparer.Ordinal), inhalt.Length == 0 ? null : JsonDocument.Parse(inhalt).RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            }
        }
        Directory.Delete(Betriebsordner.Auftraege(_betrieb, "dev"), recursive: true);
        await AufraeumenAsync(host);
    }

    // ---------- Sperren ----------

    [DatenbankFact]
    public async Task Prod_ist_gesperrt_bis_die_Version_in_Dev_lief()
    {
        DienstMeldet("prod");
        var host = Host("prod");
        var (client, _) = await AngemeldetAsync(host);
        using (client)
        {
            using var gesperrt = await StartenAsync(client, vorlauf: 0);
            Assert.Equal(HttpStatusCode.Conflict, gesperrt.StatusCode);
            var version = Assert.Single((await SeiteAsync(client)).GetProperty("versionen").EnumerateArray());
            Assert.Contains("Entwicklungsumgebung", version.GetProperty("sperrgrund").GetString(), StringComparison.Ordinal);

            DienstMeldet("prod", inDev: [Neu]);
            using var frei = await StartenAsync(client, vorlauf: 0);
            Assert.Equal(HttpStatusCode.Accepted, frei.StatusCode);
            _uhr.Versatz = TimeSpan.FromSeconds(31);
            await WaechterAsync(host);
            Assert.Equal("prod", Auftrag("prod")!.Umgebung);
        }
        await db.AusfuehrenAsync("delete from \"{p}kern\".updatelauf");
    }

    [DatenbankFact]
    public async Task Fehlender_stiller_oder_gestoerter_Betriebsdienst_wird_erklaert()
    {
        var host = Host();
        var (client, _) = await AngemeldetAsync(host);
        using (client)
        {
            var seite = await SeiteAsync(client);
            Assert.Equal("fehlt", seite.GetProperty("dienst").GetString());
            Assert.EndsWith(OperatingSystem.IsWindows() ? "twerp-betrieb.exe\" einrichten --umgebung dev" : "twerp-betrieb einrichten --umgebung dev", seite.GetProperty("einrichtungsbefehl").GetString(), StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Conflict, (await StartenAsync(client)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(U("/pruefen"), null)).StatusCode);

            DienstMeldet(alter: TimeSpan.FromMinutes(3));
            seite = await SeiteAsync(client);
            Assert.Equal("antwortetNicht", seite.GetProperty("dienst").GetString());
            Assert.Equal(OperatingSystem.IsWindows() ? null : "systemctl restart TwErp-Betrieb", seite.GetProperty("einrichtungsbefehl").GetString());
            Assert.Equal(HttpStatusCode.Conflict, (await StartenAsync(client)).StatusCode);

            DienstMeldet(stoerung: "Unsichere Dateirechte");
            seite = await SeiteAsync(client);
            Assert.Equal("bereit", seite.GetProperty("dienst").GetString());
            Assert.Equal("Unsichere Dateirechte", Assert.Single(seite.GetProperty("versionen").EnumerateArray()).GetProperty("sperrgrund").GetString());
            Assert.Equal(HttpStatusCode.Conflict, (await StartenAsync(client)).StatusCode);

            DienstMeldet();
            Assert.Equal(HttpStatusCode.Conflict, (await StartenAsync(client, version: Installiert)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await StartenAsync(client, version: "../../x")).StatusCode);
        }
        Assert.Null(Auftrag());
    }

    // ---------- Versionsprüfung und Einstellungen ----------

    [DatenbankFact]
    public async Task Versionspruefung_auf_Knopfdruck_und_hoechstens_taeglich_abschaltbar()
    {
        DienstMeldet(geprueft: _uhr.GetUtcNow().AddHours(-25));
        var host = Host();
        var (client, name) = await AngemeldetAsync(host);
        using (client)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync(U("/pruefen"), null)).StatusCode);
            Assert.Equal(("pruefen", "", name), (Auftrag() is { } a ? (a.Art, a.Version, a.Benutzer) : default));

            Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(U("/einstellungen"), new { taeglichPruefen = false, vorlaufMinuten = 10 })).StatusCode);
            await WaechterAsync(host);
            Assert.Null(Auftrag());

            Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(U("/einstellungen"), new { taeglichPruefen = true, vorlaufMinuten = 10 })).StatusCode);
            await WaechterAsync(host);
            Assert.Equal("automatisch", Auftrag()!.Benutzer);
            await WaechterAsync(host);
            Assert.Null(Auftrag());

            var seite = await SeiteAsync(client);
            Assert.Equal((true, 10), (seite.GetProperty("taeglichPruefen").GetBoolean(), seite.GetProperty("vorlaufMinuten").GetInt32()));
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(U("/einstellungen"), new { taeglichPruefen = true, vorlaufMinuten = 999 })).StatusCode);
        }
        // Vor Ablauf eines Tages fragt niemand von selbst.
        DienstMeldet(geprueft: _uhr.GetUtcNow().AddHours(-23));
        await WaechterAsync(Host());
        Assert.Null(Auftrag());
        await AufraeumenAsync(host);
    }

    [Theory]
    [InlineData("prod", "prod", true)]
    [InlineData("prod", "dev", false)]
    [InlineData("prod", null, false)]
    public void Ordner_des_Betriebsdienstes_folgt_aus_dem_Ort_der_Konfiguration(string ordner, string? umgebung, bool gefunden)
    {
        var konfig = Path.Combine(_betrieb, ordner, "konfig", "twerp.json");
        Assert.Equal(gefunden ? Path.Combine(_betrieb, "betrieb") : null, BetriebsdienstOptionen.OrdnerAus(konfig, umgebung));
        Assert.Null(BetriebsdienstOptionen.OrdnerAus(Path.Combine(_betrieb, "twerp.json"), umgebung));
    }
}
