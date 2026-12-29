using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Echte Anmeldung (PBKDF2 mit gesenkter Iterationszahl, Cookie) gegen PostgreSQL: Sperre, Passwortwechsel, Mandant aus der
/// Sitzung, Schutzregeln, Benutzer- und Rollenpflege, Rollenabgleich, Demobenutzer, Neustart.
/// </summary>
public sealed class BenutzerDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Startpasswort = "Start-Passwort-2027";
    private static readonly string[] AendernUndUnbekannt = ["kalkulation.kalkulation.aendern", "weg.modul.sehen"];
    private static readonly string[] NurSehen = ["kalkulation.kalkulation.sehen"];

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        return dokument.RootElement.Clone();
    }

    private static async Task<HttpResponseMessage> AnmeldungAsync(HttpClient client, string name, string passwort, string? mandant = null) =>
        await client.PostAsJsonAsync(U("/api/system/anmeldung"), new { anmeldename = name, passwort, mandant });

    private async Task<HttpClient> AngemeldetAsync(string name, string passwort, string? mandant = null)
    {
        var client = db.Anonym();
        using var antwort = await AnmeldungAsync(client, name, passwort, mandant);
        Assert.True(antwort.StatusCode == HttpStatusCode.OK, $"Anmeldung {name}: {antwort.StatusCode} {await antwort.Content.ReadAsStringAsync()}");
        return client;
    }

    private async Task<Dictionary<string, Guid>> RollenAsync()
    {
        using var admin = db.Client();
        var rollen = await admin.GetFromJsonAsync<JsonElement>(U("/api/system/rollen"));
        return rollen.EnumerateArray().ToDictionary(r => r.GetProperty("name").GetString()!, r => r.GetProperty("id").GetGuid());
    }

    /// <summary>Benutzer per Test-Administrator anlegen (Startpasswort, Wechsel nötig) und optional das Passwort gleich ändern.</summary>
    private async Task<JsonElement> BenutzerAsync(string name, string rolle, string mandant = "900", bool systemverwalter = false, string[]? weitereMandanten = null)
    {
        var rollen = await RollenAsync();
        using var admin = db.Client();
        var zuordnung = new List<object> { new { nummer = mandant, rollen = new[] { rollen[rolle] } } };
        zuordnung.AddRange((weitereMandanten ?? []).Select(m => (object)new { nummer = m, rollen = new[] { rollen[rolle] } }));
        using var antwort = await admin.PostAsJsonAsync(U("/api/system/benutzer"), new
        {
            anmeldename = name,
            name = $"Test {name}",
            startpasswort = Startpasswort,
            aktiv = true,
            systemverwalter,
            mandanten = zuordnung,
        });
        Assert.True(antwort.StatusCode == HttpStatusCode.Created, await antwort.Content.ReadAsStringAsync());
        return await Json(antwort);
    }

    private static string Name(string basis) => $"{basis}{Guid.NewGuid():N}"[..20];

    [DatenbankFact]
    public async Task Demobenutzer_melden_sich_an_und_bekommen_die_Berechtigungen_ihrer_Rolle()
    {
        using var client = db.Anonym();
        using var antwort = await AnmeldungAsync(client, "demo.kalkulator", "Demo-Kalkulator-900!");

        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var cookie = antwort.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(BenutzerDienste.CookieName + "=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires", cookie, StringComparison.OrdinalIgnoreCase); // Sitzungscookie
        var ich = await client.GetFromJsonAsync<JsonElement>(U("/api/system/ich"));
        Assert.Equal("demo.kalkulator", ich.GetProperty("benutzer").GetProperty("anmeldename").GetString());
        Assert.True(ich.GetProperty("benutzer").GetProperty("demo").GetBoolean());
        Assert.Equal("900", ich.GetProperty("mandant").GetProperty("nummer").GetString());
        Assert.Equal("buero", ich.GetProperty("art").GetString());
        Assert.Contains(ich.GetProperty("berechtigungen").EnumerateArray(), b => b.GetString() == "kalkulation.kalkulation.aendern");
        Assert.DoesNotContain(ich.GetProperty("berechtigungen").EnumerateArray(), b => b.GetString() == "ressourcen.arbeitsplatz.aendern");

        using var liste = await client.GetAsync(U("/api/kalkulation"));
        Assert.Equal(HttpStatusCode.OK, liste.StatusCode);
        var arbeitsplaetze = await client.GetFromJsonAsync<JsonElement>(U("/api/ressourcen/arbeitsplaetze"));
        var ap = arbeitsplaetze.EnumerateArray().First();
        using var aendern = await client.PutAsJsonAsync(U($"/api/ressourcen/arbeitsplaetze/{ap.GetProperty("id").GetGuid()}"), ap);
        Assert.Equal(HttpStatusCode.Forbidden, aendern.StatusCode);
        Assert.Equal("ressourcen.arbeitsplatz.aendern", (await Json(aendern)).GetProperty("berechtigung").GetString());

        foreach (var (name, passwort) in Demobenutzer.Alle.Select(d => (d.Anmeldename, d.Passwort)))
        {
            using var c = db.Anonym();
            using var a = await AnmeldungAsync(c, name, passwort);
            Assert.True(a.StatusCode == HttpStatusCode.OK, name);
        }
    }

    [DatenbankFact]
    public async Task Werker_und_Nur_lesen_sehen_nur_Erlaubtes()
    {
        using var werker = await AngemeldetAsync("demo.werker", "Demo-Werker-900!");
        Assert.Equal(HttpStatusCode.OK, (await werker.GetAsync(U("/api/ressourcen/kalender?jahr=2027"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await werker.GetAsync(U("/api/ressourcen/kapazitaet/uebersicht"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await werker.GetAsync(U("/api/ressourcen/arbeitsplaetze"))).StatusCode); // ohne Sätze (Feldfilter)
        Assert.Equal(HttpStatusCode.Forbidden, (await werker.GetAsync(U("/api/kalkulation"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await werker.GetAsync(U("/api/system/benutzer"))).StatusCode);

        using var lesen = await AngemeldetAsync("demo.lesen", "Demo-Lesen-900-ok!");
        Assert.Equal(HttpStatusCode.OK, (await lesen.GetAsync(U("/api/ressourcen/schichtmodelle"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await lesen.GetAsync(U("/api/kalkulation/schnittwerte"))).StatusCode);
        using var anlegen = await lesen.PostAsJsonAsync(U("/api/ressourcen/gruppen"), new { nummer = "XX", bezeichnung = "x" });
        Assert.Equal(HttpStatusCode.Forbidden, anlegen.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await lesen.GetAsync(U("/api/kalkulation"))).StatusCode); // Feldfilter statt Vorstufe: Liste ohne Kosten
    }

    [DatenbankFact]
    public async Task Falsches_Passwort_und_unbekannter_Name_melden_dasselbe()
    {
        using var client = db.Anonym();
        using var falsch = await AnmeldungAsync(client, "demo.av", "falsch-falsch-falsch");
        using var unbekannt = await AnmeldungAsync(client, "gibt.es.nicht", "falsch-falsch-falsch");

        Assert.Equal(HttpStatusCode.Unauthorized, falsch.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unbekannt.StatusCode);
        Assert.Equal((await Json(falsch)).GetProperty("detail").GetString(), (await Json(unbekannt)).GetProperty("detail").GetString());
        Assert.Equal("Anmeldung nicht möglich", (await Json(falsch)).GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(U("/api/system/ich"))).StatusCode);
    }

    /// <summary>
    /// Ursache des sporadischen E2E-Fehlers „Direktlink“: steht der Fehlversuchszähler nicht auf 0, setzt jede richtige
    /// Anmeldung ihn zurück; gleichzeitige Anmeldungen desselben Benutzers scheiterten daran mit 401.
    /// </summary>
    [DatenbankFact]
    public async Task Gleichzeitige_Anmeldungen_nach_Fehlversuch_gelingen_alle()
    {
        var name = Name("parallel");
        await BenutzerAsync(name, Systemrollen.Vertrieb);
        for (var runde = 0; runde < 5; runde++)
        {
            using (var falsch = await AnmeldungAsync(db.Anonym(), name, "falsch-falsch-falsch"))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, falsch.StatusCode);
            }
            var antworten = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => AnmeldungAsync(db.Anonym(), name, Startpasswort)));
            Assert.All(antworten, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
            Assert.Equal(0, await db.ZaehleAsync($"select fehlversuche from \"{{p}}benutzer\".benutzer where anmeldename = '{name}'"));
        }
    }

    /// <summary>Gleichzeitige Fehlversuche zählen alle: fünf auf einmal sperren das Konto.</summary>
    [DatenbankFact]
    public async Task Gleichzeitige_Fehlversuche_zaehlen_alle_und_sperren()
    {
        var name = Name("ansturm");
        await BenutzerAsync(name, Systemrollen.Vertrieb);
        var falsch = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => AnmeldungAsync(db.Anonym(), name, $"falsch-falsch-{i}")));
        Assert.All(falsch, a => Assert.Equal(HttpStatusCode.Unauthorized, a.StatusCode));

        using var richtig = await AnmeldungAsync(db.Anonym(), name, Startpasswort);
        Assert.Equal(HttpStatusCode.Unauthorized, richtig.StatusCode);
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}benutzer\".benutzer where anmeldename = '{name}' and gesperrt_bis > now()"));
    }

    [DatenbankFact]
    public async Task Fuenf_Fehlversuche_sperren_Entsperren_und_Ablauf_heben_die_Sperre_auf()
    {
        var name = Name("sperre");
        var b = await BenutzerAsync(name, Systemrollen.Kalkulator);
        var id = b.GetProperty("id").GetGuid();
        using var client = db.Anonym();
        for (var i = 0; i < 5; i++)
        {
            using var fehl = await AnmeldungAsync(client, name, "falsch-falsch-falsch");
            Assert.Equal(HttpStatusCode.Unauthorized, fehl.StatusCode);
        }
        using (var gesperrt = await AnmeldungAsync(client, name, Startpasswort))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, gesperrt.StatusCode);
        }
        using var admin = db.Client();
        var stand = await admin.GetFromJsonAsync<JsonElement>(U($"/api/system/benutzer/{id}"));
        Assert.True(stand.GetProperty("gesperrt").GetBoolean());
        var bis = stand.GetProperty("gesperrtBis").GetDateTimeOffset();
        Assert.InRange(bis - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15.5));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}benutzer\".anmeldeereignis where benutzer_id = '{id}' and art = 'Sperre'"));

        using (var entsperren = await admin.PostAsync(U($"/api/system/benutzer/{id}/entsperren"), null))
        {
            Assert.Equal(HttpStatusCode.OK, entsperren.StatusCode);
        }
        using (var ok = await AnmeldungAsync(client, name, Startpasswort))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        // Sperre läuft nach 15 min von selbst ab (Sperrzeit in der Datenbank vorverlegt).
        using var zweiter = db.Anonym();
        for (var i = 0; i < 5; i++)
        {
            (await AnmeldungAsync(zweiter, name, "falsch-falsch-falsch")).Dispose();
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await AnmeldungAsync(zweiter, name, Startpasswort)).StatusCode);
        await db.AusfuehrenAsync($"update \"{{p}}benutzer\".benutzer set gesperrt_bis = now() - interval '1 minute' where id = '{id}'");
        Assert.Equal(HttpStatusCode.OK, (await AnmeldungAsync(zweiter, name, Startpasswort)).StatusCode);
    }

    [DatenbankFact]
    public async Task Startpasswort_erzwingt_den_Wechsel_mit_Passwortregeln()
    {
        var name = Name("wechsel");
        await BenutzerAsync(name, Systemrollen.Kalkulator);
        using var client = await AngemeldetAsync(name, Startpasswort);

        var ich = await client.GetFromJsonAsync<JsonElement>(U("/api/system/ich"));
        Assert.True(ich.GetProperty("benutzer").GetProperty("passwortWechselNoetig").GetBoolean());
        Assert.Empty(ich.GetProperty("berechtigungen").EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(U("/api/kalkulation"))).StatusCode);

        using (var alt = await client.PostAsJsonAsync(U("/api/system/ich/passwort"), new { alt = "falsch-falsch-falsch", neu = "Neues-Passwort-2027" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, alt.StatusCode);
            Assert.True((await Json(alt)).GetProperty("errors").TryGetProperty("alt", out _));
        }
        using (var kurz = await client.PostAsJsonAsync(U("/api/system/ich/passwort"), new { alt = Startpasswort, neu = "kurz-11-zch" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, kurz.StatusCode);
            Assert.Contains("12 Zeichen", (await Json(kurz)).GetProperty("errors").GetProperty("neu")[0].GetString(), StringComparison.Ordinal);
        }
        using (var name12 = await client.PostAsJsonAsync(U("/api/system/ich/passwort"), new { alt = Startpasswort, neu = $"x{name}x" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, name12.StatusCode);
        }
        using (var produkt = await client.PostAsJsonAsync(U("/api/system/ich/passwort"), new { alt = Startpasswort, neu = "mein-TW-ERP-2027" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, produkt.StatusCode);
        }
        using (var ok = await client.PostAsJsonAsync(U("/api/system/ich/passwort"), new { alt = Startpasswort, neu = "lang genug ohne Klassen" }))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            Assert.False((await Json(ok)).GetProperty("benutzer").GetProperty("passwortWechselNoetig").GetBoolean());
        }
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(U("/api/kalkulation"))).StatusCode); // dieselbe Sitzung gilt weiter

        using var neu = await AngemeldetAsync(name, "lang genug ohne Klassen");
        Assert.Equal(HttpStatusCode.Unauthorized, (await AnmeldungAsync(db.Anonym(), name, Startpasswort)).StatusCode);
    }

    [DatenbankFact]
    public async Task Abmelden_beendet_die_Sitzung_und_ohne_CSRF_Kopf_wird_nichts_geschrieben()
    {
        using var client = await AngemeldetAsync("demo.av", "Demo-AV-900-Plan!");

        using var ohneKopf = new HttpRequestMessage(HttpMethod.Post, U("/api/ressourcen/gruppen")) { Content = JsonContent.Create(new { nummer = "CS", bezeichnung = "CSRF" }) };
        ohneKopf.Headers.Remove("X-TW-Anfrage");
        using var plain = db.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var cookie = await SitzungscookieAsync("demo.av", "Demo-AV-900-Plan!");
        ohneKopf.Headers.Add("Cookie", cookie);
        using (var abgelehnt = await plain.SendAsync(ohneKopf))
        {
            Assert.Equal(HttpStatusCode.Forbidden, abgelehnt.StatusCode);
            Assert.Equal("Anfrage abgelehnt", (await Json(abgelehnt)).GetProperty("title").GetString());
        }

        using (var ab = await client.PostAsync(U("/api/system/abmeldung"), null))
        {
            Assert.Equal(HttpStatusCode.NoContent, ab.StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(U("/api/system/ich"))).StatusCode);
    }

    private async Task<string> SitzungscookieAsync(string name, string passwort, WebApplicationFactory<Program>? host = null)
    {
        using var client = (host ?? db.Factory).CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add("X-TW-Anfrage", "1");
        using var antwort = await AnmeldungAsync(client, name, passwort);
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        return antwort.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(BenutzerDienste.CookieName + "=", StringComparison.Ordinal)).Split(';')[0];
    }

    [DatenbankFact]
    public async Task Mandant_kommt_aus_der_Sitzung_und_Wechsel_nur_in_zugeordnete_Mandanten()
    {
        await db.MandantAnlegenAsync("100");
        var name = Name("mandant");
        var b = await BenutzerAsync(name, Systemrollen.Kalkulator, "900", weitereMandanten: ["100"]);
        await db.MandantAnlegenAsync("777");
        using var client = await AngemeldetAsync(name, Startpasswort, "900");
        (await client.PostAsJsonAsync(U("/api/system/ich/passwort"), new { alt = Startpasswort, neu = "Mandanten-Wechsel-2027" })).Dispose();

        // X-Mandant wirkt mit Cookie-Sitzung nicht.
        using var mitKopf = new HttpRequestMessage(HttpMethod.Get, U("/api/system/ich"));
        mitKopf.Headers.Add("X-Mandant", "100");
        using (var ich = await client.SendAsync(mitKopf))
        {
            Assert.Equal("900", (await Json(ich)).GetProperty("mandant").GetProperty("nummer").GetString());
        }
        var in900 = (await client.GetFromJsonAsync<JsonElement>(U("/api/kalkulation"))).GetProperty("gesamt").GetInt32();
        Assert.True(in900 > 0);

        using (var fremd = await client.PostAsJsonAsync(U("/api/system/ich/mandant"), new { nummer = "777" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, fremd.StatusCode);
        }
        using (var wechsel = await client.PostAsJsonAsync(U("/api/system/ich/mandant"), new { nummer = "100" }))
        {
            Assert.Equal(HttpStatusCode.OK, wechsel.StatusCode);
            var ich = await Json(wechsel);
            Assert.Equal("100", ich.GetProperty("mandant").GetProperty("nummer").GetString());
            Assert.Equal(["100", "900"], ich.GetProperty("mandanten").EnumerateArray().Select(m => m.GetProperty("nummer").GetString()));
        }
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>(U("/api/kalkulation"))).GetProperty("gesamt").GetInt32());

        using (var anmeldungFremd = await AnmeldungAsync(db.Anonym(), name, "Mandanten-Wechsel-2027", "777"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, anmeldungFremd.StatusCode);
        }

        // Zuordnung entzogen → Daten des Mandanten sofort gesperrt.
        using var admin = db.Client();
        var rollen = await RollenAsync();
        var version = b.GetProperty("version").GetInt32() + 1; // Passwortwechsel zählt hoch
        using (var nur900 = await admin.PutAsJsonAsync(U($"/api/system/benutzer/{b.GetProperty("id").GetGuid()}"), new
        {
            name = "Nur 900",
            aktiv = true,
            mandanten = new[] { new { nummer = "900", rollen = new[] { rollen[Systemrollen.Kalkulator] } } },
            version,
        }))
        {
            Assert.Equal(HttpStatusCode.OK, nur900.StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(U("/api/kalkulation"))).StatusCode);
    }

    [DatenbankFact]
    public async Task Sitzung_ueberlebt_Neustart_und_Deaktivieren_beendet_sie()
    {
        var name = Name("neustart");
        var b = await BenutzerAsync(name, Systemrollen.Vertrieb);
        var cookie = await SitzungscookieAsync(name, Startpasswort);

        await using (var neu = db.NeuerHost())
        {
            using var client = neu.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
            client.DefaultRequestHeaders.Add("Cookie", cookie);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(U("/api/system/ich"))).StatusCode);
        }

        using var admin = db.Client();
        var id = b.GetProperty("id").GetGuid();
        var rollen = await RollenAsync();
        using (var aus = await admin.PutAsJsonAsync(U($"/api/system/benutzer/{id}"), new
        {
            name = "deaktiviert",
            aktiv = false,
            mandanten = new[] { new { nummer = "900", rollen = new[] { rollen[Systemrollen.Vertrieb] } } },
            version = b.GetProperty("version").GetInt32(),
        }))
        {
            Assert.Equal(HttpStatusCode.OK, aus.StatusCode);
        }
        using var alt = db.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        alt.DefaultRequestHeaders.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await alt.GetAsync(U("/api/system/ich"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await AnmeldungAsync(db.Anonym(), name, Startpasswort)).StatusCode);
    }

    private sealed class Uhr : TimeProvider
    {
        public TimeSpan Vor { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Vor;
    }

    /// <summary>Mit dem üblichen Prüfabstand von 5 min (die anderen Tests prüfen bei jeder Anfrage): Eine Änderung am Konto wirkt trotzdem sofort.</summary>
    [DatenbankFact]
    public async Task Deaktivieren_und_neues_Startpasswort_beenden_Sitzungen_sofort_und_endgueltig()
    {
        var uhr = new Uhr();
        await using var basis = db.NeuerHost(new() { ["Anmeldung:StempelPruefungSekunden"] = "300" });
        await using var host = basis.WithWebHostBuilder(h => h.ConfigureServices(s => s.AddSingleton<TimeProvider>(uhr)));
        using var admin = host.Als(Systemrollen.Administrator);
        var rollen = await RollenAsync();
        async Task<HttpClient> Sitzung(string name, string passwort)
        {
            var c = host.CreateClient();
            c.DefaultRequestHeaders.Add(BenutzerDienste.CsrfKopf, "1");
            using var antwort = await AnmeldungAsync(c, name, passwort);
            Assert.True(antwort.StatusCode == HttpStatusCode.OK, await antwort.Content.ReadAsStringAsync());
            // Die Anmeldung liegt nach dem Start und vor der Änderung: Allein der Prüfabstand ließe die Sitzung weiterlaufen.
            uhr.Vor += TimeSpan.FromSeconds(20);
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(U("/api/system/ich"))).StatusCode);
            return c;
        }
        async Task<int> Aktiv(JsonElement b, int version, bool aktiv)
        {
            using var antwort = await admin.PutAsJsonAsync(U($"/api/system/benutzer/{b.GetProperty("id").GetGuid()}"), new
            { name = "Sitzung", aktiv, mandanten = new[] { new { nummer = "900", rollen = new[] { rollen[Systemrollen.Vertrieb] } } }, version });
            Assert.True(antwort.StatusCode == HttpStatusCode.OK, await antwort.Content.ReadAsStringAsync());
            return (await Json(antwort)).GetProperty("version").GetInt32();
        }

        host.Services.GetRequiredService<Sitzungsaenderungen>();
        uhr.Vor += TimeSpan.FromSeconds(20);

        // Deaktiviert und gleich wieder aktiv, ohne Anfrage dazwischen: Die alte Sitzung bleibt trotzdem beendet, eine neue Anmeldung geht.
        var (kurz, start) = (Name("kurz"), Name("start"));
        var a = await BenutzerAsync(kurz, Systemrollen.Vertrieb);
        using var alt = await Sitzung(kurz, Startpasswort);
        await Aktiv(a, await Aktiv(a, a.GetProperty("version").GetInt32(), false), true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await alt.GetAsync(U("/api/system/ich"))).StatusCode);
        using var neu = await Sitzung(kurz, Startpasswort);

        // Neues Startpasswort: bestehende Sitzungen enden mit der nächsten Anfrage.
        var b = await BenutzerAsync(start, Systemrollen.Vertrieb);
        using var vorher = await Sitzung(start, Startpasswort);
        using (var gesetzt = await admin.PostAsJsonAsync(U($"/api/system/benutzer/{b.GetProperty("id").GetGuid()}/passwort"), new { passwort = "Neues-Startwort-2027" }))
        {
            Assert.Equal(HttpStatusCode.OK, gesetzt.StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await vorher.GetAsync(U("/api/system/ich"))).StatusCode);
    }

    [DatenbankFact]
    public async Task Letzter_Administrator_und_letzter_Systemverwalter_sind_geschuetzt()
    {
        await db.MandantAnlegenAsync("LA1");
        var rollen = await RollenAsync();
        var a = await BenutzerAsync(Name("adminA"), Systemrollen.Administrator, "LA1");
        using var admin = db.Client();
        object Zuordnung(string rolle) => new[] { new { nummer = "LA1", rollen = new[] { rollen[rolle] } } };

        using (var aus = await admin.PutAsJsonAsync(U($"/api/system/benutzer/{a.GetProperty("id").GetGuid()}"), new
        { name = "A", aktiv = false, mandanten = Zuordnung(Systemrollen.Administrator), version = a.GetProperty("version").GetInt32() }))
        {
            Assert.Equal(HttpStatusCode.Conflict, aus.StatusCode);
            Assert.Contains("letzte Administrator des Mandanten LA1", (await Json(aus)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        }
        using (var herab = await admin.PutAsJsonAsync(U($"/api/system/benutzer/{a.GetProperty("id").GetGuid()}"), new
        { name = "A", aktiv = true, mandanten = Zuordnung(Systemrollen.Kalkulator), version = a.GetProperty("version").GetInt32() }))
        {
            Assert.Equal(HttpStatusCode.Conflict, herab.StatusCode);
        }
        await BenutzerAsync(Name("adminB"), Systemrollen.Administrator, "LA1");
        using (var jetzt = await admin.PutAsJsonAsync(U($"/api/system/benutzer/{a.GetProperty("id").GetGuid()}"), new
        { name = "A", aktiv = true, mandanten = Zuordnung(Systemrollen.Kalkulator), version = a.GetProperty("version").GetInt32() }))
        {
            Assert.Equal(HttpStatusCode.OK, jetzt.StatusCode);
        }

        // Selbstschutz: der Demo-Administrator deaktiviert sich nicht selbst und entzieht sich nicht die Rolle.
        using var demoAdmin = await AngemeldetAsync("demo.admin", "Demo-Admin-900!");
        var liste = await demoAdmin.GetFromJsonAsync<JsonElement>(U("/api/system/benutzer"));
        var selbst = liste.EnumerateArray().Single(x => x.GetProperty("anmeldename").GetString() == "demo.admin");
        using (var sich = await demoAdmin.PutAsJsonAsync(U($"/api/system/benutzer/{selbst.GetProperty("id").GetGuid()}"), new
        { name = "x", aktiv = false, mandanten = new[] { new { nummer = "900", rollen = new[] { rollen[Systemrollen.Administrator] } } }, version = selbst.GetProperty("version").GetInt32() }))
        {
            Assert.Equal(HttpStatusCode.Conflict, sich.StatusCode);
        }
        // Der Mandanten-Administrator sieht nur Benutzer seiner Mandanten, keine Systemverwalter.
        Assert.DoesNotContain(liste.EnumerateArray(), x => x.GetProperty("mandanten").EnumerateArray().Any(m => m.GetProperty("nummer").GetString() != "900"));
        using (var sv = await demoAdmin.PostAsJsonAsync(U("/api/system/benutzer"), new
        { anmeldename = Name("svversuch"), name = "x", startpasswort = Startpasswort, systemverwalter = true, mandanten = new[] { new { nummer = "900", rollen = Array.Empty<Guid>() } } }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, sv.StatusCode);
        }
        using (var fremd = await demoAdmin.PostAsJsonAsync(U("/api/system/benutzer"), new
        { anmeldename = Name("fremd"), name = "x", startpasswort = Startpasswort, mandanten = new[] { new { nummer = "LA1", rollen = Array.Empty<Guid>() } } }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, fremd.StatusCode);
        }

        // Letzter Systemverwalter (in diesem Lauf der einzige).
        var s = await BenutzerAsync(Name("sv"), Systemrollen.Kalkulator, "LA1", systemverwalter: true);
        using (var herab = await admin.PutAsJsonAsync(U($"/api/system/benutzer/{s.GetProperty("id").GetGuid()}"), new
        { name = "S", aktiv = true, systemverwalter = false, mandanten = Zuordnung(Systemrollen.Kalkulator), version = s.GetProperty("version").GetInt32() }))
        {
            Assert.Equal(HttpStatusCode.Conflict, herab.StatusCode);
            Assert.Contains("letzte aktive Systemverwalter", (await Json(herab)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        }
        using (var weg = await admin.DeleteAsync(U($"/api/system/benutzer/{s.GetProperty("id").GetGuid()}")))
        {
            Assert.Equal(HttpStatusCode.Conflict, weg.StatusCode);
        }
    }

    [DatenbankFact]
    public async Task Benutzer_anlegen_aendern_loeschen_mit_Versionskonflikt()
    {
        var name = Name("crud");
        var b = await BenutzerAsync(name, Systemrollen.Vertrieb);
        var id = b.GetProperty("id").GetGuid();
        Assert.True(b.GetProperty("passwortWechselNoetig").GetBoolean());
        Assert.Equal("Vertrieb", b.GetProperty("mandanten")[0].GetProperty("rollen")[0].GetProperty("name").GetString());
        using var admin = db.Client();

        using (var doppelt = await admin.PostAsJsonAsync(U("/api/system/benutzer"), new { anmeldename = name.ToUpperInvariant(), name = "x", startpasswort = Startpasswort }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, doppelt.StatusCode);
            Assert.True((await Json(doppelt)).GetProperty("errors").TryGetProperty("anmeldename", out _));
        }
        using (var schwach = await admin.PostAsJsonAsync(U("/api/system/benutzer"), new { anmeldename = Name("schwach"), name = "x", startpasswort = "zu-kurz" }))
        {
            Assert.True((await Json(schwach)).GetProperty("errors").TryGetProperty("startpasswort", out _));
        }

        var rollen = await RollenAsync();
        var eingabe = new { name = "Geändert", aktiv = true, mandanten = new[] { new { nummer = "900", rollen = new[] { rollen[Systemrollen.NurLesen] } } }, version = 1 };
        using (var ok = await admin.PutAsJsonAsync(U($"/api/system/benutzer/{id}"), eingabe))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            Assert.Equal(2, (await Json(ok)).GetProperty("version").GetInt32());
        }
        using (var alt = await admin.PutAsJsonAsync(U($"/api/system/benutzer/{id}"), eingabe))
        {
            Assert.Equal(HttpStatusCode.Conflict, alt.StatusCode);
            Assert.Equal(2, (await Json(alt)).GetProperty("aktuelleVersion").GetInt32());
        }
        using (var neuesPasswort = await admin.PostAsJsonAsync(U($"/api/system/benutzer/{id}/passwort"), new { passwort = "Neues-Start-2027-x" }))
        {
            Assert.Equal(HttpStatusCode.OK, neuesPasswort.StatusCode);
        }

        // Nie angemeldet → löschen; angemeldet → 409, bitte deaktivieren.
        using (var weg = await admin.DeleteAsync(U($"/api/system/benutzer/{id}?version=3")))
        {
            Assert.True(weg.StatusCode == HttpStatusCode.NoContent, await weg.Content.ReadAsStringAsync());
        }
        var angemeldet = await BenutzerAsync(Name("angemeldet"), Systemrollen.Vertrieb);
        (await AngemeldetAsync(angemeldet.GetProperty("anmeldename").GetString()!, Startpasswort)).Dispose();
        using (var nicht = await admin.DeleteAsync(U($"/api/system/benutzer/{angemeldet.GetProperty("id").GetGuid()}")))
        {
            Assert.Equal(HttpStatusCode.Conflict, nicht.StatusCode);
            Assert.Contains("deaktivieren", (await Json(nicht)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        }
    }

    [DatenbankFact]
    public async Task Rollen_pflegen_Voraussetzungen_mitgelieferte_und_verwendete_Rollen()
    {
        using var admin = db.Client();
        var name = Name("Rolle ");
        using var anlegen = await admin.PostAsJsonAsync(U("/api/system/rollen"), new
        { name, beschreibung = "Test", berechtigungen = AendernUndUnbekannt });
        Assert.Equal(HttpStatusCode.Created, anlegen.StatusCode);
        var rolle = await Json(anlegen);
        var id = rolle.GetProperty("id").GetGuid();
        Assert.Equal(["kalkulation.details.sehen", "kalkulation.kalkulation.aendern", "kalkulation.kalkulation.sehen"],
            rolle.GetProperty("berechtigungen").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(["weg.modul.sehen"], rolle.GetProperty("unbekannt").EnumerateArray().Select(x => x.GetString()));

        using (var doppelt = await admin.PostAsJsonAsync(U("/api/system/rollen"), new { name = name.ToUpperInvariant(), berechtigungen = Array.Empty<string>() }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, doppelt.StatusCode);
        }
        using (var aendern = await admin.PutAsJsonAsync(U($"/api/system/rollen/{id}"), new { name, berechtigungen = NurSehen, version = 1 }))
        {
            Assert.Equal(HttpStatusCode.OK, aendern.StatusCode);
        }
        using (var veraltet = await admin.PutAsJsonAsync(U($"/api/system/rollen/{id}"), new { name, berechtigungen = Array.Empty<string>(), version = 1 }))
        {
            Assert.Equal(HttpStatusCode.Conflict, veraltet.StatusCode);
        }
        var rollen = await RollenAsync();
        using (var mitgeliefert = await admin.PutAsJsonAsync(U($"/api/system/rollen/{rollen[Systemrollen.Kalkulator]}"), new { name = "Kalk", berechtigungen = Array.Empty<string>(), version = 0 }))
        {
            Assert.Equal(HttpStatusCode.Conflict, mitgeliefert.StatusCode);
        }
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync(U($"/api/system/rollen/{rollen[Systemrollen.Werker]}"))).StatusCode);

        // Eigene Rolle wirkt sofort; verwendet → nicht löschbar.
        var benutzer = await BenutzerAsync(Name("eigen"), name);
        using (var verwendet = await admin.DeleteAsync(U($"/api/system/rollen/{id}")))
        {
            Assert.Equal(HttpStatusCode.Conflict, verwendet.StatusCode);
        }
        var einzel = await admin.GetFromJsonAsync<JsonElement>(U($"/api/system/rollen/{id}"));
        Assert.Equal(1, einzel.GetProperty("verwendungen").GetInt32());
        Assert.Equal(benutzer.GetProperty("anmeldename").GetString(), einzel.GetProperty("zuordnungen")[0].GetProperty("anmeldename").GetString());
    }

    [DatenbankFact]
    public async Task Rollenabgleich_beim_Start_und_Demobenutzer_nach_Zuruecksetzen()
    {
        await db.AusfuehrenAsync("delete from \"{p}benutzer\".rolle_berechtigung where schluessel = 'kalkulation.kalkulation.aendern' and rolle_id = (select id from \"{p}benutzer\".rolle where name = 'Kalkulator')");
        var extra = await BenutzerAsync(Name("nur900"), Systemrollen.Vertrieb);
        await db.AusfuehrenAsync("update \"{p}benutzer\".benutzer set aktiv = false, gesperrt_bis = now() + interval '1 hour' where anmeldename = 'demo.vertrieb'");

        await using (var neu = db.NeuerHost())
        {
            neu.CreateClient().Dispose();
        }
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}benutzer\".rolle_berechtigung where schluessel = 'kalkulation.kalkulation.aendern' and rolle_id = (select id from \"{p}benutzer\".rolle where name = 'Kalkulator')"));

        using var admin = db.Client();
        using (var reset = await admin.PostAsync(U("/api/system/demo/zuruecksetzen"), null))
        {
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await AnmeldungAsync(db.Anonym(), "demo.vertrieb", "Demo-Vertrieb-900!")).StatusCode);
        Assert.Equal(0, await db.ZaehleAsync($"select count(*) from \"{{p}}benutzer\".benutzer where id = '{extra.GetProperty("id").GetGuid()}'"));
        Assert.Equal(Demobenutzer.Alle.Count, await db.ZaehleAsync("select count(*) from \"{p}benutzer\".benutzer where demo"));

        // Ein fremdes Passwort heilt die nächste Rücksetzung, auch wenn sie das richtige schon einmal geprüft hat.
        await db.AusfuehrenAsync("update \"{p}benutzer\".benutzer set passwort_hash = (select passwort_hash from \"{p}benutzer\".benutzer where anmeldename = 'demo.av') where anmeldename = 'demo.vertrieb'");
        Assert.NotEqual(HttpStatusCode.OK, (await AnmeldungAsync(db.Anonym(), "demo.vertrieb", "Demo-Vertrieb-900!")).StatusCode);
        using (var reset = await admin.PostAsync(U("/api/system/demo/zuruecksetzen"), null))
        {
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await AnmeldungAsync(db.Anonym(), "demo.vertrieb", "Demo-Vertrieb-900!")).StatusCode);
    }

    /// <summary>
    /// Update bringt neue Rechte (Paket R1): die mitgelieferte Rolle Arbeitsvorbereitung bekommt sie beim Start, eine vom
    /// Betrieb angelegte Rolle (Kopie) bleibt genau so, wie sie war.
    /// </summary>
    [DatenbankFact]
    public async Task Rollenabgleich_gibt_der_Standardrolle_neue_Rechte_und_laesst_eigene_Rollen_stehen()
    {
        const string Neu = "('kalkulation.kalkulation.anlegen', 'kalkulation.kalkulation.aendern', 'kalkulation.details.sehen')";
        const string Kalkulationsrechte = "kalkulation.kalkulation.sehen,kalkulation.schnittwerte.sehen,kalkulation.schnittwerte.aendern,kalkulation.vorlagen.sehen";
        var eigene = Name("AV Halle 2 ");
        using var admin = db.Client();
        using (var anlegen = await admin.PostAsJsonAsync(U("/api/system/rollen"), new { name = eigene, berechtigungen = Kalkulationsrechte.Split(',') }))
        {
            Assert.Equal(HttpStatusCode.Created, anlegen.StatusCode);
        }
        // Stand vor dem Update: die Arbeitsvorbereitung darf Kalkulationen nur lesen, das Zuschlagsrecht gibt es nicht.
        await db.AusfuehrenAsync($"delete from \"{{p}}benutzer\".rolle_berechtigung where schluessel in {Neu} and rolle_id = (select id from \"{{p}}benutzer\".rolle where name = 'Arbeitsvorbereitung')");
        await db.AusfuehrenAsync("delete from \"{p}benutzer\".rolle_berechtigung where schluessel = 'kalkulation.zuschlaege.aendern'");

        await using (var neu = db.NeuerHost())
        {
            neu.CreateClient().Dispose();
        }

        async Task<HashSet<string>> Rechte(string rolle) => [.. (await admin.GetFromJsonAsync<JsonElement>(U($"/api/system/rollen/{(await RollenAsync())[rolle]}")))
            .GetProperty("berechtigungen").EnumerateArray().Select(b => b.GetString()!)];
        var av = await Rechte(Systemrollen.Arbeitsvorbereitung);
        Assert.Superset(new HashSet<string> { "kalkulation.kalkulation.anlegen", "kalkulation.kalkulation.aendern", "kalkulation.details.sehen" }, av);
        Assert.DoesNotContain("kalkulation.zuschlaege.aendern", av);
        Assert.DoesNotContain("kalkulation.kalkulation.loeschen", av);
        Assert.Contains("kalkulation.zuschlaege.aendern", await Rechte(Systemrollen.Kalkulator));
        Assert.Contains("kalkulation.zuschlaege.aendern", await Rechte(Systemrollen.Administrator));
        Assert.Equal([.. Kalkulationsrechte.Split(',').Order(StringComparer.Ordinal)], (await Rechte(eigene)).Order(StringComparer.Ordinal));
    }

    [DatenbankFact]
    public async Task Gast_ist_mit_Datenbank_aus()
    {
        await using var host = db.NeuerHost(new() { ["Anmeldung:OhneDatenbank"] = "Gast" });
        using var client = host.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(U("/api/system/ich"))).StatusCode);
        Assert.Contains("\"anmeldung\":\"normal\"", await client.GetStringAsync(U("/api/system")), StringComparison.Ordinal);
    }
}

/// <summary>Erstinstallation mit eigenem Schemasatz (sie verändert, ob es einen Systemverwalter gibt).</summary>
public sealed class EinrichtungDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    [DatenbankFact]
    public async Task Einrichtung_mit_Code_funktioniert_genau_einmal()
    {
        using var client = db.Anonym();
        var system = await client.GetFromJsonAsync<JsonElement>(U("/api/system"));
        Assert.True(system.GetProperty("einrichtungNoetig").GetBoolean());
        var code = (await File.ReadAllTextAsync(db.Einrichtungsdatei)).Split("Einrichtungscode: ")[1][..8];
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}benutzer\".einstellung where schluessel = 'einrichtungscode' and wert <> '" + code + "'"));

        using (var falsch = await client.PostAsJsonAsync(U("/api/system/einrichtung"), new { code = "AAAAAAAA", anmeldename = "chef", name = "Chef", passwort = "Erste-Einrichtung-2027" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, falsch.StatusCode);
        }
        using (var ok = await client.PostAsJsonAsync(U("/api/system/einrichtung"), new { code = code.ToLowerInvariant(), anmeldename = "chef", name = "Chef", passwort = "Erste-Einrichtung-2027" }))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            using var ich = JsonDocument.Parse(await ok.Content.ReadAsStringAsync());
            Assert.True(ich.RootElement.GetProperty("benutzer").GetProperty("systemverwalter").GetBoolean());
            Assert.Contains(ich.RootElement.GetProperty("berechtigungen").EnumerateArray(), b => b.GetString() == "system.demo.zuruecksetzen");
        }
        Assert.False(File.Exists(db.Einrichtungsdatei));
        var benutzer = await client.GetFromJsonAsync<JsonElement>(U("/api/system/benutzer"));
        // Die Einrichtung meldet an: SU01 zeigt das als letzte Anmeldung.
        Assert.Equal(JsonValueKind.String, benutzer.EnumerateArray().Single(b => b.GetProperty("anmeldename").GetString() == "chef").GetProperty("letzteAnmeldung").ValueKind);
        using (var nochmal = await db.Anonym().PostAsJsonAsync(U("/api/system/einrichtung"), new { code, anmeldename = "chef2", name = "Chef", passwort = "Erste-Einrichtung-2027" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, nochmal.StatusCode);
        }
        Assert.False((await client.GetFromJsonAsync<JsonElement>(U("/api/system"))).GetProperty("einrichtungNoetig").GetBoolean());
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}benutzer\".einstellung"));
    }
}
