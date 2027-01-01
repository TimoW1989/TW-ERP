using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>
/// Durchsetzung ohne Datenbank: 401 ohne Anmeldung, 403 mit Schlüssel, Rolle × Endpunkt, CSRF-Kopf, Gast-Modus.
/// Ohne Datenbank heißt „erlaubt“: die Anfrage kommt an der Prüfung vorbei (meist 503 oder 400), nie 401/403.
/// </summary>
public sealed partial class SicherheitHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private sealed record Ziel(string Methode, string Pfad, IReadOnlyList<string> Schluessel);

    private List<Ziel> Endpunkte(Func<RouteEndpoint, bool> filter)
    {
        using var _ = factory.CreateClient();
        return [.. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Where(filter)
            .Select(e => new Ziel(
                e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods[0] ?? "GET",
                "/" + Platzhalter().Replace(e.RoutePattern.RawText!.TrimStart('/'), m => m.Value.Contains(":guid", StringComparison.Ordinal) ? Guid.Empty.ToString() : "0010"),
                [.. e.Metadata.GetOrderedMetadata<BerechtigungMetadata>().Select(b => b.Schluessel)]))];
    }

    private static HttpRequestMessage Anfrage(string methode, string pfad, bool csrf = true)
    {
        var anfrage = new HttpRequestMessage(new HttpMethod(methode), new Uri(pfad, UriKind.Relative));
        if (methode is "POST" or "PUT")
        {
            anfrage.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }
        if (csrf)
        {
            anfrage.Headers.Add("X-TW-Anfrage", "1");
        }
        return anfrage;
    }

    private static async Task<JsonElement> Problem(HttpResponseMessage antwort)
    {
        Assert.Equal("application/problem+json", antwort.Content.Headers.ContentType?.MediaType);
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        return dokument.RootElement.Clone();
    }

    [Fact]
    public async Task Ohne_Anmeldung_liefert_jeder_nicht_anonyme_Endpunkt_401_als_ProblemDetails()
    {
        var ziele = Endpunkte(e => e.Metadata.GetMetadata<AnonymMetadata>() is null);
        using var client = factory.CreateClient();
        Assert.NotEmpty(ziele);

        foreach (var z in ziele)
        {
            using var anfrage = Anfrage(z.Methode, z.Pfad);
            using var antwort = await client.SendAsync(anfrage);
            Assert.True(antwort.StatusCode == HttpStatusCode.Unauthorized, $"{z.Methode} {z.Pfad}: {antwort.StatusCode}");
            Assert.Equal("Nicht angemeldet", (await Problem(antwort)).GetProperty("title").GetString());
        }
    }

    public static TheoryData<string> Rollen => [.. Systemrollen.Alle];

    [Theory]
    [MemberData(nameof(Rollen))]
    public async Task Jede_Rolle_erreicht_genau_die_Endpunkte_ihrer_Berechtigungen(string rolle)
    {
        var katalog = factory.Services.GetRequiredService<ModuleCatalog>().Berechtigungen;
        var hat = katalog.Rolle(rolle);
        using var client = factory.Als(rolle);
        var fehler = new List<string>();

        foreach (var z in Endpunkte(e => e.Metadata.GetOrderedMetadata<BerechtigungMetadata>().Count > 0))
        {
            using var anfrage = Anfrage(z.Methode, z.Pfad);
            using var antwort = await client.SendAsync(anfrage);
            var fehlt = z.Schluessel.Where(s => !hat.Contains(s)).ToList();
            if (fehlt.Count == 0 && antwort.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                fehler.Add($"{z.Methode} {z.Pfad}: erlaubt erwartet, {antwort.StatusCode}");
            }
            else if (fehlt.Count > 0)
            {
                if (antwort.StatusCode != HttpStatusCode.Forbidden)
                {
                    fehler.Add($"{z.Methode} {z.Pfad}: 403 erwartet, {antwort.StatusCode}");
                    continue;
                }
                var problem = await Problem(antwort);
                if (!fehlt.Contains(problem.GetProperty("berechtigung").GetString()!))
                {
                    fehler.Add($"{z.Methode} {z.Pfad}: 403 nennt {problem.GetProperty("berechtigung")}, fehlend {string.Join(", ", fehlt)}");
                }
            }
        }

        Assert.True(fehler.Count == 0, string.Join(Environment.NewLine, fehler));
    }

    /// <summary>Stichproben aus Tabelle 2.3 von Hand: A K AV V VL W L, x = erlaubt.</summary>
    [Theory]
    [InlineData("GET", "/api/kalkulation/beispiel", "x x x x x - - x - - -")]
    [InlineData("POST", "/api/kalkulation/berechnen", "x x x - - - - - - - -")]
    [InlineData("GET", "/api/kalkulation", "x x x x x - - x - - -")]
    [InlineData("POST", "/api/kalkulation", "x x x - - - - - - - -")]
    [InlineData("PUT", "/api/kalkulation/00000000-0000-0000-0000-000000000000", "x x x - - - - - - - -")]
    [InlineData("DELETE", "/api/kalkulation/00000000-0000-0000-0000-000000000000", "x x - - - - - - - - -")]
    [InlineData("GET", "/api/kalkulation/00000000-0000-0000-0000-000000000000/arbeitsgaenge/0010/detail", "x x x x x - - x - - -")]
    [InlineData("PUT", "/api/kalkulation/00000000-0000-0000-0000-000000000000/arbeitsgaenge/0010/detail", "x x x - - - - - - - -")]
    [InlineData("GET", "/api/kalkulation/detail/stamm", "x x x x x - - x - - -")]
    [InlineData("PUT", "/api/kalkulation/schnittwerte/00000000-0000-0000-0000-000000000000", "x x x - - - - - - - -")]
    [InlineData("GET", "/api/kalkulation/detail/vorlagen", "x x x - - - - x - - -")]
    [InlineData("POST", "/api/kalkulation/detail/vorlagen", "x x - - - - - - - - -")]
    [InlineData("GET", "/api/ressourcen/arbeitsplaetze", "x x x - - x x x x x x")]
    [InlineData("PUT", "/api/ressourcen/arbeitsplaetze/00000000-0000-0000-0000-000000000000", "x - x - - - - - - - -")]
    [InlineData("GET", "/api/ressourcen/kapazitaet/uebersicht", "x x x - - x x x x x x")]
    [InlineData("GET", "/api/ressourcen/feiertage/bundeslaender", "x x x - - x x x - - -")]
    [InlineData("POST", "/api/ressourcen/kalender/zeitraum", "x - x - - - - - - - -")]
    [InlineData("GET", "/api/ressourcen/schichtmodelle", "x x x - - x - x - - -")]
    [InlineData("GET", "/api/system/benutzer", "x - - - - - - - - - -")]
    [InlineData("POST", "/api/system/rollen", "x - - - - - - - - - -")]
    [InlineData("POST", "/api/system/demo/zuruecksetzen", "x - - - - - - - - - -")]
    [InlineData("GET", "/api/system/demo/zusatz", "x - - - - - - - - - -")]
    [InlineData("POST", "/api/system/demo/zusatz/lagerplatten", "x - - - - - - - - - -")]
    public async Task Stichproben_der_Rollentabelle(string methode, string pfad, string erwartet)
    {
        var erlaubt = erwartet.Split(' ');
        for (var i = 0; i < Systemrollen.Alle.Count; i++)
        {
            using var client = factory.Als(Systemrollen.Alle[i]);
            using var anfrage = Anfrage(methode, pfad);
            using var antwort = await client.SendAsync(anfrage);
            if (erlaubt[i] == "x")
            {
                Assert.True(antwort.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized), $"{Systemrollen.Alle[i]}: {antwort.StatusCode}");
            }
            else
            {
                Assert.True(antwort.StatusCode == HttpStatusCode.Forbidden, $"{Systemrollen.Alle[i]}: {antwort.StatusCode}");
            }
        }
    }

    [Fact]
    public async Task Forbidden_nennt_Schluessel_und_Bezeichnung()
    {
        using var client = factory.Als(Systemrollen.Vertrieb);
        using var antwort = await client.GetAsync(new Uri("/api/kalkulation/schnittwerte", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Forbidden, antwort.StatusCode);
        var problem = await Problem(antwort);
        Assert.Equal("Keine Berechtigung", problem.GetProperty("title").GetString());
        Assert.Equal("kalkulation.schnittwerte.sehen", problem.GetProperty("berechtigung").GetString());
        Assert.Contains("Schnittwerte anzeigen", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Systemrollen.Vertrieb, false)]
    [InlineData(Systemrollen.NurLesen, false)]
    [InlineData(Systemrollen.Arbeitsvorbereitung, true)]
    [InlineData(Systemrollen.Kalkulator, true)]
    public async Task Feldfilter_entfernt_Saetze_Zuschlaege_und_Kosten_ohne_details_sehen(string rolle, bool sieht)
    {
        using var client = factory.Als(rolle);
        using var antwort = await client.GetAsync(new Uri("/api/kalkulation/beispiel", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var json = await antwort.Content.ReadAsStringAsync();
        Assert.Contains("\"preisJePreiseinheit\"", json, StringComparison.Ordinal);
        foreach (var feld in new[] { "\"schema\"", "\"selbstkosten\"", "\"herstellkosten\"", "\"kostenJeStueck\"" })
        {
            Assert.Equal(sieht, json.Contains(feld, StringComparison.Ordinal));
        }
    }

    /// <summary>Der Freitext zum Material nennt Preise und gehört zu den Kosten.</summary>
    [Theory]
    [InlineData(Systemrollen.Vertrieb, false)]
    [InlineData(Systemrollen.NurLesen, false)]
    [InlineData(Systemrollen.Arbeitsvorbereitung, true)]
    [InlineData(Systemrollen.Kalkulator, true)]
    public async Task Rechenweg_zum_Material_nur_mit_details_sehen(string rolle, bool sieht)
    {
        using var client = factory.Als(rolle);
        var json = await client.GetStringAsync(new Uri("/api/kalkulation/beispiel/auftrag", UriKind.Relative));
        Assert.Equal(sieht, json.Contains("materialHinweis", StringComparison.Ordinal));
        Assert.Contains("\"stueckzeitMin\"", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Systemrollen.Vertrieb, false)]
    [InlineData(Systemrollen.NurLesen, false)]
    [InlineData(Systemrollen.Kalkulator, true)]
    public async Task Schemaauswahl_ohne_Datenbank_ist_STANDARD_1_und_Saetze_nur_mit_details_sehen(string rolle, bool sieht)
    {
        using var client = factory.Als(rolle);
        using var antwort = await client.GetAsync(new Uri("/api/kalkulation/schemata/auswahl", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        var schema = Assert.Single(dokument.RootElement.EnumerateArray());
        Assert.Equal("STANDARD", schema.GetProperty("kennung").GetString());
        Assert.Equal(1, schema.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("Aktiv", schema.GetProperty("status").GetString());
        var zeile20 = schema.GetProperty("zeilen").EnumerateArray().Single(z => z.GetProperty("nummer").GetString() == "20");
        Assert.Equal("ZuschlagVomHundert", zeile20.GetProperty("typ").GetString());
        Assert.Equal(["10"], zeile20.GetProperty("basis").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(sieht, zeile20.TryGetProperty("satzProzent", out _));
    }

    [Theory]
    [InlineData(Systemrollen.Vertrieb, "GET", "/api/kalkulation/schemata", HttpStatusCode.Forbidden, "kalkulation.schema.sehen")]
    [InlineData(Systemrollen.Werker, "GET", "/api/kalkulation/schemata/auswahl", HttpStatusCode.Forbidden, "kalkulation.kalkulation.sehen")]
    [InlineData(Systemrollen.NurLesen, "GET", "/api/kalkulation/schemata", HttpStatusCode.ServiceUnavailable, null)]
    [InlineData(Systemrollen.NurLesen, "POST", "/api/kalkulation/schemata", HttpStatusCode.Forbidden, "kalkulation.schema.aendern")]
    [InlineData(Systemrollen.NurLesen, "POST", "/api/kalkulation/schemata/00000000-0000-0000-0000-000000000001/aktivieren", HttpStatusCode.Forbidden, "kalkulation.schema.aendern")]
    [InlineData(Systemrollen.Arbeitsvorbereitung, "POST", "/api/kalkulation/schemata/probe", HttpStatusCode.Forbidden, "kalkulation.schema.sehen")]
    [InlineData(Systemrollen.Kalkulator, "POST", "/api/kalkulation/schemata", HttpStatusCode.ServiceUnavailable, null)]
    public async Task Schemapflege_KS01_bis_KS03_braucht_die_Schemarechte(string rolle, string methode, string pfad, HttpStatusCode erwartet, string? schluessel)
    {
        using var client = factory.Als(rolle);
        using var anfrage = Anfrage(methode, pfad);
        using var antwort = await client.SendAsync(anfrage);
        Assert.Equal(erwartet, antwort.StatusCode);
        if (schluessel is not null)
        {
            Assert.Equal(schluessel, (await Problem(antwort)).GetProperty("berechtigung").GetString());
        }
    }

    [Fact]
    public async Task Werker_sieht_nur_Kapazitaet_Kalender_Betriebsmittel_Material_Fertigung_Pruefmittel_und_Werkzeuge()
    {
        using var client = factory.Als(Systemrollen.Werker);

        using var ich = await client.GetAsync(new Uri("/api/system/ich", UriKind.Relative));
        using var dokument = JsonDocument.Parse(await ich.Content.ReadAsStringAsync());
        Assert.Equal(["dms.dokument.sehen", "fertigung.auftrag.sehen", "fertigung.rueckmeldung.melden", "fertigung.vorgabezeit.sehen", "material.artikel.sehen", "material.charge.sehen", "material.rezyklat.pruefen", "material.werkstoff.sehen", "material.zeugnis.sehen", "partner.stamm.sehen", "pruefmittel.ausgabe.buchen", "pruefmittel.pruefmittel.sehen", "pruefmittel.pruefmittel.sperren", "qualitaet.befund.melden", "ressourcen.arbeitsplatz.sehen", "ressourcen.betriebsmittel.sehen", "ressourcen.kalender.sehen", "vorgang.rueckfrage.sehen", "vorgang.rueckfrage.stellen", "werkzeuge.bestand.buchen", "werkzeuge.ruesten.buchen", "werkzeuge.stamm.sehen"],
            dokument.RootElement.GetProperty("berechtigungen").EnumerateArray().Select(b => b.GetString()));

        foreach (var (pfad, status) in new[]
        {
            ("/api/ressourcen/feiertage/vorschlag?jahr=2027", HttpStatusCode.OK),
            ("/api/ressourcen/kapazitaet/uebersicht", HttpStatusCode.ServiceUnavailable),
            ("/api/ressourcen/kalender", HttpStatusCode.ServiceUnavailable),
            ("/api/ressourcen/arbeitsplaetze", HttpStatusCode.ServiceUnavailable),
            ("/api/ressourcen/schichtmodelle", HttpStatusCode.Forbidden),
            ("/api/ressourcen/betriebsmittel/stamm", HttpStatusCode.OK),
            ("/api/ressourcen/energiepreise", HttpStatusCode.Forbidden),
            ("/api/ressourcen/presszeiten", HttpStatusCode.ServiceUnavailable),
            ("/api/kalkulation/beispiel", HttpStatusCode.Forbidden),
            ("/api/kalkulation/detail/stamm", HttpStatusCode.Forbidden),
            ("/api/system/benutzer", HttpStatusCode.Forbidden),
            ("/api/system/berechtigungen", HttpStatusCode.Forbidden),
        })
        {
            using var antwort = await client.GetAsync(new Uri(pfad, UriKind.Relative));
            Assert.True(antwort.StatusCode == status, $"{pfad}: {antwort.StatusCode} statt {status}");
        }
    }

    [Fact]
    public async Task Fehlender_CSRF_Kopf_oder_fremde_Herkunft_ergibt_403()
    {
        using var client = factory.CreateClient();

        using var ohne = Anfrage("POST", "/api/system/anmeldung", csrf: false);
        using var a1 = await client.SendAsync(ohne);
        Assert.Equal(HttpStatusCode.Forbidden, a1.StatusCode);
        Assert.Equal("Anfrage abgelehnt", (await Problem(a1)).GetProperty("title").GetString());

        using var fremd = Anfrage("POST", "/api/system/anmeldung");
        fremd.Headers.Add("Sec-Fetch-Site", "cross-site");
        using var a2 = await client.SendAsync(fremd);
        Assert.Equal(HttpStatusCode.Forbidden, a2.StatusCode);

        using var gleich = Anfrage("POST", "/api/system/anmeldung");
        gleich.Headers.Add("Sec-Fetch-Site", "same-origin");
        using var a3 = await client.SendAsync(gleich);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, a3.StatusCode); // durch die Prüfung, ohne Datenbank keine Anmeldung

        using var formular = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/system/anmeldung", UriKind.Relative))
        {
            Content = new StringContent("anmeldename=x", Encoding.UTF8, "application/x-www-form-urlencoded"),
        };
        formular.Headers.Add("X-TW-Anfrage", "1");
        using var a4 = await client.SendAsync(formular);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, a4.StatusCode);

        using var lesen = await client.GetAsync(new Uri("/api/system", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, lesen.StatusCode);
    }

    [Fact]
    public async Task Ohne_Datenbank_ist_der_Gast_hier_gesperrt()
    {
        using var client = factory.CreateClient();

        using var ich = await client.GetAsync(new Uri("/api/system/ich", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, ich.StatusCode);
        using var rechnen = await client.GetAsync(new Uri("/api/kalkulation/beispiel", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, rechnen.StatusCode);
    }

    private static WebApplicationFactory<Program> GastHost(string umgebung) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseEnvironment(umgebung);
        b.ConfigureAppConfiguration((_, k) => k.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:TwErp"] = "",
            ["Anmeldung:OhneDatenbank"] = "Gast",
        }));
    });

    [Fact]
    public async Task Gast_greift_ohne_Datenbank_in_Development_mit_allen_Berechtigungen()
    {
        await using var host = GastHost("Development");
        using var client = host.CreateClient();

        using var system = await client.GetAsync(new Uri("/api/system", UriKind.Relative));
        Assert.Contains("\"anmeldung\":\"gast\"", await system.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var ich = await client.GetAsync(new Uri("/api/system/ich", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, ich.StatusCode);
        using var dokument = JsonDocument.Parse(await ich.Content.ReadAsStringAsync());
        Assert.Equal("gast", dokument.RootElement.GetProperty("art").GetString());
        Assert.Equal("900", dokument.RootElement.GetProperty("mandant").GetProperty("nummer").GetString());
        Assert.Contains(dokument.RootElement.GetProperty("berechtigungen").EnumerateArray(), b => b.GetString() == "system.benutzer.anlegen");
        using var rechnen = await client.GetAsync(new Uri("/api/kalkulation/beispiel", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, rechnen.StatusCode);
    }

    [Fact]
    public async Task Gast_greift_in_Production_nie()
    {
        await using var host = GastHost("Production");
        using var client = host.CreateClient();

        using var system = await client.GetAsync(new Uri("/api/system", UriKind.Relative));
        Assert.Contains("\"anmeldung\":\"gesperrt\"", await system.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var ich = await client.GetAsync(new Uri("/api/system/ich", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, ich.StatusCode);
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Platzhalter();
}
