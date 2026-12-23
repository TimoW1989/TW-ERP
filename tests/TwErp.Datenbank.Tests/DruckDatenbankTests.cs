using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TwErp.Dms.Contracts;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Belegdruck gegen PostgreSQL: Pflege, Mandanten, Vorgaben, Muster, Migration; dazu der abgelegte Beleg im Modul Dokumente.</summary>
public sealed class DruckDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string K = "/api/druck/briefkopf";
    private const string L = "/api/druck/briefkopf/logo";
    private const string T = "/api/druck/textbausteine";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private async Task<HttpClient> Mandant(string nummer)
    {
        await db.MandantAnlegenAsync(nummer);
        return db.Client(nummer);
    }

    private static object Text(string kennung, string text, bool vorgabe = false, string? partner = null, int version = 0, string platz = "Kopf", string sprache = "De") =>
        new { kennung, belegart = "Angebot", platz, sprache, bezeichnung = kennung, text, partner, vorgabe, version };

    /// <summary>1 × 1 Bildpunkt, erzeugt außerhalb des Projekts.</summary>
    private const string KleinesPng = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    [DatenbankFact]
    public async Task Briefkopf_und_Logo_je_Mandant_mit_Konflikt_Pruefung_und_Protokoll()
    {
        using var c = await Mandant("701");
        using var fremd = await Mandant("702");
        var leer = await Lies(await c.GetAsync(U(K)));
        Assert.Equal((0, ""), (leer["version"]!.GetValue<int>(), leer["firma"]!.GetValue<string>()));

        var fehler = await Lies(await c.PutAsJsonAsync(U(K), new { firma = " ", kopfzeilen = "1\n2\n3\n4\n5", fuss = new[] { "a", new string('x', 301) }, version = 0 }), HttpStatusCode.BadRequest);
        Assert.Equal(["firma", "kopfzeilen", "fuss2"], fehler["errors"]!.AsObject().Select(e => e.Key));

        var neu = await Lies(await c.PutAsJsonAsync(U(K), new { firma = " Prüfwerk GmbH ", absenderzeile = "Prüfwerk · Weg 1", fuss = new[] { "Zeile 1\r\nZeile 2", null, "Bank" }, version = 0 }));
        Assert.Equal(("Prüfwerk GmbH", "Zeile 1\nZeile 2", 1), (neu["firma"]!.GetValue<string>(), neu["fuss"]![0]!.GetValue<string>(), neu["version"]!.GetValue<int>()));
        var konflikt = await Lies(await c.PutAsJsonAsync(U(K), new { firma = "X", version = 0 }), HttpStatusCode.Conflict);
        Assert.Equal(1, konflikt["aktuelleVersion"]!.GetValue<int>());

        await Lies(await c.PutAsJsonAsync(U(L), new { dateiname = "x.svg", inhalt = Convert.ToBase64String("<svg/>"u8), version = 0 }), HttpStatusCode.BadRequest);
        await Lies(await c.PutAsJsonAsync(U(L), new { dateiname = "x.png", inhalt = "kein base64!", version = 0 }), HttpStatusCode.BadRequest);
        // Der echte Server bricht schon den Empfang ab (413); hier greift die Prüfung danach.
        Assert.Contains("1 MB", (await Lies(await c.PutAsJsonAsync(U(L), new { dateiname = "x.png", inhalt = new string('A', 2_000_000), version = 0 }), HttpStatusCode.BadRequest))["detail"]!.GetValue<string>(), StringComparison.Ordinal);
        var mitLogo = await Lies(await c.PutAsJsonAsync(U(L), new { dateiname = @"C:\Bilder\logo.png", inhalt = KleinesPng, version = 0 }));
        Assert.Equal("logo.png", mitLogo["logo"]!["dateiname"]!.GetValue<string>());
        using (var bild = await c.GetAsync(U(L)))
        {
            Assert.Equal(("image/png", "nosniff"), (bild.Content.Headers.ContentType!.MediaType, bild.Headers.GetValues("X-Content-Type-Options").Single()));
        }

        // Der andere Mandant sieht nichts davon.
        Assert.Equal(0, (await Lies(await fremd.GetAsync(U(K))))["version"]!.GetValue<int>());
        await Lies(await fremd.GetAsync(U(L)), HttpStatusCode.NotFound);

        var protokoll = (await Lies(await c.GetAsync(U(K + "/aenderungen")))).ToJsonString();
        Assert.Contains("Logo", protokoll, StringComparison.Ordinal);
        Assert.DoesNotContain(KleinesPng[..20], protokoll, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, (await c.DeleteAsync(U(L + "?version=9"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync(U(L + "?version=1"))).StatusCode);
    }

    [DatenbankFact]
    public async Task Textbausteine_Vorgabe_wechselt_und_der_Partner_geht_vor()
    {
        using var c = db.Client();
        var a = await Lies(await c.PostAsJsonAsync(U(T), Text("t-a", "Allgemein {GueltigBis}\nRef {Kundenreferenz}", vorgabe: true, platz: "Fuss")));
        Assert.Equal("T-A", a["kennung"]!.GetValue<string>());
        var p = await Lies(await c.PostAsJsonAsync(U(T), Text("T-P", "Nur für diesen Kunden", vorgabe: true, partner: "100001", platz: "Fuss")));
        Assert.False(string.IsNullOrEmpty(p["partnername"]!.GetValue<string>()));
        await Lies(await c.PostAsJsonAsync(U(T), Text("T-A", "doppelt")), HttpStatusCode.BadRequest);
        await Lies(await c.PostAsJsonAsync(U(T), Text("T-X", "Partner fehlt", partner: "999999")), HttpStatusCode.BadRequest);
        await Lies(await c.PostAsJsonAsync(U(T), Text("T-X", "Falsch {Preis}")), HttpStatusCode.BadRequest);
        await Lies(await c.PostAsJsonAsync(U(T), Text("T-X", "Text", vorgabe: true, platz: "Position")), HttpStatusCode.BadRequest);

        await using (var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test"))
        {
            var texte = scope.ServiceProvider.GetRequiredService<IBelegtexte>();
            async Task<IReadOnlyList<Belegtext>> Passend(string? partner) => await texte.PassendeAsync(Belegart.Angebot, Textplatz.Fuss, Belegsprache.De, partner, new(GueltigBis: new(2026, 3, 5)));
            var fuerPartner = await Passend("100001");
            Assert.Equal(("T-P", true), (fuerPartner[0].Kennung, fuerPartner[0].Vorgabe));
            Assert.Single(fuerPartner, t => t.Vorgabe);
            var fuerAndere = await Passend("100002");
            // Die Demovorgabe ist abgelöst, der Text des anderen Kunden nicht zu sehen.
            Assert.Equal(("T-A", "Allgemein 05.03.2026"), (fuerAndere[0].Kennung, fuerAndere[0].Text));
            Assert.Equal(["Kundenreferenz"], fuerAndere[0].Fehlend);
            Assert.DoesNotContain(fuerAndere, t => t.Kennung == "T-P");
            var verwendung = scope.ServiceProvider.GetServices<IPartnerbezug>().Single(b => b.Modul == "druck");
            Assert.Equal("1 Textbaustein", Assert.Single((await verwendung.VerwendungAsync(["100001", "100002"]))["100001"]));
        }

        var id = p["id"]!.GetValue<string>();
        var geaendert = await Lies(await c.PutAsJsonAsync(U($"{T}/{id}"), Text("egal", "Neuer Text", partner: "100001", version: 1)));
        Assert.Equal(("T-P", 2, false), (geaendert["kennung"]!.GetValue<string>(), geaendert["version"]!.GetValue<int>(), geaendert["vorgabe"]!.GetValue<bool>()));
        await Lies(await c.PutAsJsonAsync(U($"{T}/{id}"), Text("T-P", "Alt", version: 1)), HttpStatusCode.Conflict);
        Assert.Contains("Neuer Text", (await Lies(await c.GetAsync(U($"{T}/{id}/aenderungen")))).ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync(U($"{T}/{id}?version=2"))).StatusCode);
        using var fremd = await Mandant("703");
        await Lies(await fremd.PutAsJsonAsync(U($"{T}/{a["id"]}"), Text("T-A", "fremd", version: 1)), HttpStatusCode.NotFound);
    }

    [DatenbankFact]
    public async Task Gleichzeitige_Vorgaben_lassen_genau_eine_uebrig()
    {
        using var c = await Mandant("704");
        var antworten = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => c.PostAsJsonAsync(U(T), Text($"V{i}", "Text", vorgabe: true))));
        Assert.All(antworten, a => Assert.True(a.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, $"{a.StatusCode}"));
        var texte = (await Lies(await c.GetAsync(U(T)))).AsArray();
        Assert.Equal(antworten.Count(a => a.StatusCode == HttpStatusCode.OK), texte.Count);
        Assert.Single(texte, t => t!["vorgabe"]!.GetValue<bool>());
    }

    [DatenbankFact]
    public async Task Muster_zeigt_den_Briefkopf_auch_ohne_Pflege_und_laedt_nichts_nach()
    {
        using var demo = db.Client();
        foreach (var pfad in new[] { "/api/druck/muster", "/api/druck/muster?umfang=Lang", "/api/druck/muster?umfang=Staffel&sprache=En" })
        {
            using var antwort = await demo.GetAsync(U(pfad));
            Assert.Equal((HttpStatusCode.OK, "application/pdf"), (antwort.StatusCode, antwort.Content.Headers.ContentType?.MediaType));
            Assert.Contains("default-src 'none'", antwort.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
            Assert.Equal("%PDF-"u8.ToArray(), (await antwort.Content.ReadAsByteArrayAsync())[..5]);
        }
        using var ungepflegt = await Mandant("705");
        Assert.Equal(HttpStatusCode.OK, (await ungepflegt.GetAsync(U("/api/druck/muster"))).StatusCode);
    }

    // ---- Abgelegter Beleg ----

    /// <summary>Steht für das Modul Angebot: ein Objekt mit freier Nummer, an dem abgelegt werden darf.</summary>
    private sealed class Testangebot : IDokumentobjekt
    {
        public string Modul => "angebot";

        public string Objektart => "Angebot";

        public Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default) =>
            Task.FromResult<Dokumentobjektinfo?>(new(schluessel, $"Angebot {schluessel}", DarfSehen: true, DarfAblegen: true));
    }

    [DatenbankFact]
    public async Task Abgelegter_Beleg_bleibt_unveraendert_und_ist_wiederzufinden()
    {
        await using var host = db.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.RemoveAll<IDokumentobjekt>().AddScoped<IDokumentobjekt, Testangebot>()));
        using var c = host.Als(Systemrollen.Administrator);
        var objekt = new Objektbezug("angebot", "Angebot", "A-1001");
        var beleg = new Beleg(Belegart.Angebot, "A-1001", new(2026, 3, 5)) { Anschrift = ["Kunde GmbH"], Positionen = [new("10", "Halterung", [], [])] };

        async Task<(Ablageergebnis Ergebnis, byte[] Pdf)> Ausgeben(Beleg b, string name)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var rechte = scope.ServiceProvider.GetRequiredService<Berechtigungskatalog>().Rolle(Systemrollen.Administrator);
            scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
            {
                RequestServices = scope.ServiceProvider,
                User = new(new ClaimsIdentity([new(TwClaims.Benutzer, TestAnmeldung.BenutzerId.ToString()), new(TwClaims.Name, "Test"), new(TwClaims.Mandant, "900"), .. rechte.Select(r => new Claim(TwClaims.Berechtigung, r))], Anmeldeschemas.Test)),
            };
            var druck = await scope.ServiceProvider.GetRequiredService<IBelegdruck>().ErzeugenAsync(b);
            Assert.Empty(druck.Fehler);
            using var strom = new MemoryStream(druck.Pdf!);
            return (await scope.ServiceProvider.GetRequiredService<IDokumentablage>().AblegenAsync(new(objekt, name, Dokumentart.Angebot), strom), druck.Pdf!);
        }

        var (erste, pdf) = await Ausgeben(beleg, "A-1001.pdf");
        Assert.True(erste.Befund == Ablagebefund.Angelegt, erste.Meldung);
        var version = Assert.Single(erste.Dokument!.Versionen);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(pdf)), version.Sha256);
        // Noch einmal ausgeben: dieselbe Datei, kein zweites Dokument. Andere Daten unter demselben Namen: abgelehnt.
        Assert.Equal((Ablagebefund.Vorhanden, erste.Dokument.Id), ((await Ausgeben(beleg, "A-1001.pdf")).Ergebnis.Befund, (await Ausgeben(beleg, "A-1001.pdf")).Ergebnis.Dokument!.Id));
        Assert.Equal(Ablagebefund.KeinRecht, (await Ausgeben(beleg with { Datum = new(2026, 3, 6) }, "A-1001.pdf")).Ergebnis.Befund);
        Assert.Equal(Ablagebefund.Angelegt, (await Ausgeben(beleg with { Version = 2 }, "A-1001-V2.pdf")).Ergebnis.Befund);

        // Über die Oberfläche kommt auch der Administrator nicht daran vorbei.
        const string d = "/api/dms/dokumente";
        var id = erste.Dokument.Id;
        object Hochladen(string dateiname, string? art = null, Guid? dokument = null) => new { modul = "angebot", objektart = "Angebot", schluessel = "A-1001", dateiname, art, dokument, stand = 1, bloecke = new[] { Convert.ToBase64String(Encoding.ASCII.GetBytes("%PDF-1.7\nanders")) } };
        await Lies(await c.PostAsJsonAsync(U(d), Hochladen("a-1001.pdf")), HttpStatusCode.Forbidden);
        await Lies(await c.PostAsJsonAsync(U(d), Hochladen("x.pdf", dokument: id)), HttpStatusCode.Forbidden);
        await Lies(await c.PostAsJsonAsync(U(d), Hochladen("x.pdf", art: "Angebot")), HttpStatusCode.BadRequest);
        var liste = (await Lies(await c.GetAsync(U($"{d}?modul=angebot&objektart=Angebot&schluessel=A-1001"))))["dokumente"]!.AsArray();
        Assert.Equal(["Angebot", "Angebot"], liste.Select(x => x!["art"]!.GetValue<string>()));
        Assert.Single(liste.Single(x => x!["id"]!.GetValue<Guid>() == id)!["versionen"]!.AsArray());

        foreach (var (methode, pfad) in Schreibwege(host, id))
        {
            using var anfrage = new HttpRequestMessage(methode, U(pfad)) { Content = JsonContent.Create(new { stand = 1, art = "Sonstiges", grund = "falsch" }) };
            using var antwort = await c.SendAsync(anfrage);
            Assert.True(antwort.StatusCode == HttpStatusCode.Forbidden, $"{methode} {pfad}: {antwort.StatusCode}");
        }

        // Selbst wenn das Objekt verschwindet, bleibt der Beleg auffindbar und Byte für Byte gleich.
        await using (var scope = Systemkontext.Beginnen(host.Services, "900", "Test"))
        {
            await scope.ServiceProvider.GetRequiredService<IDokumentablage>().ObjektGeloeschtAsync(objekt, "gelöscht");
            Assert.Equal(2, (await scope.ServiceProvider.GetRequiredService<IDokumente>().ZuAsync(objekt)).Count);
        }
        Assert.Equal(pdf, await c.GetByteArrayAsync(U($"{d}/{id}/versionen/1/inhalt")));
    }

    /// <summary>Alle ändernden Endpunkte an einem bestimmten Dokument, aus den Routen gelesen: ein neuer fällt hier auf. Auslesen ändert das Dokument nicht.</summary>
    private static List<(HttpMethod, string)> Schreibwege(WebApplicationFactory<Program> host, Guid id)
    {
        var wege = host.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints.OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/dms/dokumente/{id", StringComparison.Ordinal) && !e.RoutePattern.RawText.Contains("/auslesen", StringComparison.Ordinal))
            .SelectMany(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()!.HttpMethods.Where(m => m != "GET").Select(m => (new HttpMethod(m), e.RoutePattern.RawText!.Replace("{id:guid}", id.ToString(), StringComparison.Ordinal)))).ToList();
        Assert.True(wege.Count >= 2, string.Join(", ", wege));
        return wege;
    }

    // ---- Migration ----

    /// <summary>
    /// Stand v2026.12.20 hatte kein Modul druck: Das Schema fehlt, alles andere hat Daten. Danach ist es da, leer für bestehende Mandanten, und
    /// am übrigen Bestand hat sich nichts geändert.
    /// </summary>
    [DatenbankFact]
    public async Task Migration_vom_Stand_v2026_12_20_legt_nur_das_Schema_druck_an()
    {
        var q = db.Praefix + "d1_";
        string S(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        host.CreateClient().Dispose();
        await db.AusfuehrenAsync(S("drop schema \"{q}druck\" cascade"));
        await db.AusfuehrenAsync(S("insert into \"{q}kern\".mandant (nummer, name, ist_demo, gesperrt) values ('100', 'Bestand', false, false)"));
        var artikel = await db.ZaehleAsync(S("select count(*) from \"{q}material\".artikel"));
        Assert.True(artikel > 0);

        await using var neu = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = neu.Als(Systemrollen.Administrator, "100");
        Assert.Equal(0, (await Lies(await c.GetAsync(U(K))))["version"]!.GetValue<int>());
        Assert.Empty((await Lies(await c.GetAsync(U(T)))).AsArray());
        Assert.Equal(artikel, await db.ZaehleAsync(S("select count(*) from \"{q}material\".artikel")));
        Assert.Equal(1, await db.ZaehleAsync(S("select count(*) from \"{q}druck\".briefkopf")));
        await using var scope = neu.Services.CreateAsyncScope();
        foreach (var datenbank in scope.ServiceProvider.GetServices<IModulDatenbank>())
        {
            Assert.Empty(await datenbank.AusstehendeMigrationenAsync());
        }
    }
}
