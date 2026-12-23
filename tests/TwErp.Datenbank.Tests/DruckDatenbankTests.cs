using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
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
        Assert.Equal((0, null), (leer["version"]!.GetValue<int>(), leer["zusatz"]));

        var fehler = await Lies(await c.PutAsJsonAsync(U(K), new { kopfzeilen = "1\n2\n3\n4\n5", zusatz = "1\n2\n3\n4\n5\n6\n7", zusatzEn = new string('x', 1301), version = 0 }), HttpStatusCode.BadRequest);
        Assert.Equal(["kopfzeilen", "zusatz", "zusatzEn"], fehler["errors"]!.AsObject().Select(e => e.Key));

        var neu = await Lies(await c.PutAsJsonAsync(U(K), new { absenderzeile = " Prüfwerk · Weg 1 ", zusatz = "Zeile 1\r\nZeile 2", zusatzPruefen = true, version = 0 }));
        Assert.Equal(("Prüfwerk · Weg 1", "Zeile 1\nZeile 2", false, 1), (neu["absenderzeile"]!.GetValue<string>(), neu["zusatz"]!.GetValue<string>(), neu["zusatzPruefen"]!.GetValue<bool>(), neu["version"]!.GetValue<int>()));
        var konflikt = await Lies(await c.PutAsJsonAsync(U(K), new { absenderzeile = "X", version = 0 }), HttpStatusCode.Conflict);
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

    // ---- Firmendaten und Bankverbindungen (OX02) ----

    private const string F = "/api/druck/firma";
    private const string B = "/api/druck/bankverbindungen";
    private const string Iban1 = "DE09000000000000000001";
    private const string Iban2 = "DE79000000000000000002";

    private static object Firma(string? firma = "Prüfwerk GmbH", string rechtsform = "GmbH", string? registernummer = "hrb 1", string? vorname = "Alex") => new
    {
        firma,
        rechtsform,
        strasse = "Weg 1",
        plz = "12345",
        ort = "Ort",
        sitz = "Ort",
        registergericht = "Amtsgericht Ort",
        registernummer,
        vertretung = vorname is null ? [] : new object[] { new { vorname, nachname = "Beispiel", funktion = "Geschaeftsfuehrung" } },
        komplementaerin = new { },
    };

    private static object Bank(string iban, string bank = "Musterbank", bool standard = false, int version = 0, string? belegart = null, string waehrung = "EUR") =>
        new { iban, bank, waehrung, standard, belegarten = belegart is null ? [] : new[] { belegart }, version };

    private static async Task<List<string>> Offen(HttpClient c, string belegart) =>
        [.. (await Lies(await c.GetAsync(U("/api/druck/pruefliste")))).AsArray().Single(p => p!["belegart"]!.GetValue<string>() == belegart)!["punkte"]!.AsArray()
            .Where(p => p!["stufe"]!.GetValue<string>() == "Pflicht" && p["erfuellt"] is { } e && !e.GetValue<bool>()).Select(p => p!["feld"]!.GetValue<string>())];

    [DatenbankFact]
    public async Task Firmendaten_je_Mandant_mit_Pruefliste_Konflikt_und_Protokoll()
    {
        using var c = await Mandant("706");
        using var fremd = await Mandant("707");
        var leer = await Lies(await c.GetAsync(U(F)));
        Assert.Equal((0, "GmbH", null), (leer["version"]!.GetValue<int>(), leer["daten"]!["rechtsform"]!.GetValue<string>(), leer["daten"]!["firma"]));
        Assert.Contains("sitz", await Offen(c, "Angebot"));

        var fehler = await Lies(await c.PutAsJsonAsync(U(F), new { daten = Firma(registernummer: "HRA 1", vorname: "A."), version = 0 }), HttpStatusCode.BadRequest);
        Assert.Equal(["registernummer", "vertretung1Vorname"], fehler["errors"]!.AsObject().Select(e => e.Key).Order(StringComparer.Ordinal));
        await Lies(await c.PutAsJsonAsync(U(F), new { version = 0 }), HttpStatusCode.BadRequest);

        // Unvollständig geht; die Prüfliste nennt, was fehlt.
        var eins = await Lies(await c.PutAsJsonAsync(U(F), new { daten = Firma("Prüfwerk", vorname: null), version = 0 }));
        Assert.Equal("HRB 1", eins["daten"]!["registernummer"]!.GetValue<string>());
        Assert.Equal(["firma", "vertretung"], await Offen(c, "Angebot"));
        Assert.Equal(["firma", "vertretung", "ustIdNr"], await Offen(c, "Rechnung"));
        await Lies(await c.PutAsJsonAsync(U(F), new { daten = Firma(), version = 0 }), HttpStatusCode.Conflict);
        var zwei = await Lies(await c.PutAsJsonAsync(U(F), new { daten = Firma(), version = 1 }));
        Assert.Equal((2, "Alex"), (zwei["version"]!.GetValue<int>(), zwei["daten"]!["vertretung"]![0]!["vorname"]!.GetValue<string>()));
        Assert.Empty(await Offen(c, "Angebot"));
        await Lies(await c.PutAsJsonAsync(U(F), new { daten = Firma(vorname: "Kim"), version = 2 }));
        var protokoll = (await Lies(await c.GetAsync(U(F + "/aenderungen")))).ToJsonString();
        Assert.Contains("Alex", protokoll, StringComparison.Ordinal);
        Assert.Contains("Kim", protokoll, StringComparison.Ordinal);
        Assert.Equal(0, (await Lies(await fremd.GetAsync(U(F))))["version"]!.GetValue<int>());
    }

    [DatenbankFact]
    public async Task Bankverbindungen_haben_genau_einen_Standard_und_ein_Protokoll_mit_alt_und_neu()
    {
        using var c = await Mandant("708");
        await Lies(await c.PostAsJsonAsync(U(B), Bank("DE88000000000000000001")), HttpStatusCode.BadRequest);
        // Die erste ist Standard, auch ohne Häkchen.
        var a = await Lies(await c.PostAsJsonAsync(U(B), Bank("de09 0000 0000 0000 0000 01")));
        Assert.Equal((Iban1, true), (a["iban"]!.GetValue<string>(), a["standard"]!.GetValue<bool>()));
        await Lies(await c.PostAsJsonAsync(U(B), Bank(Iban1)), HttpStatusCode.BadRequest);
        var b = await Lies(await c.PostAsJsonAsync(U(B), Bank(Iban2, "Zweitbank", standard: true, belegart: "Rechnung")));
        var liste = (await Lies(await c.GetAsync(U(B)))).AsArray();
        Assert.Equal("Zweitbank", Assert.Single(liste, x => x!["standard"]!.GetValue<bool>())!["bank"]!.GetValue<string>());

        // Standard abwählen oder löschen geht nur über einen anderen.
        await Lies(await c.PutAsJsonAsync(U($"{B}/{b["id"]}"), Bank(Iban2, version: 1)), HttpStatusCode.BadRequest);
        await Lies(await c.DeleteAsync(U($"{B}/{b["id"]}?version=1")), HttpStatusCode.BadRequest);
        // Ablösen hat die Version des alten Standards erhöht.
        await Lies(await c.PutAsJsonAsync(U($"{B}/{a["id"]}"), Bank(Iban1, version: 1)), HttpStatusCode.Conflict);
        await Lies(await c.PutAsJsonAsync(U($"{B}/{a["id"]}"), Bank(Iban1, belegart: "Rechnung", version: 2)), HttpStatusCode.BadRequest);
        await Lies(await c.PutAsJsonAsync(U($"{B}/{a["id"]}"), Bank("DE52000000000000000003", version: 2)));
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync(U($"{B}/{a["id"]}?version=3"))).StatusCode);

        var protokoll = (await Lies(await c.GetAsync(U(B + "/aenderungen")))).AsArray();
        var iban = protokoll.Where(z => z!["aktion"]!.GetValue<string>() == "Geändert").SelectMany(z => z!["felder"]!.AsArray()).Single(f => f!["feld"]!.GetValue<string>() == "Iban")!;
        Assert.Equal((Iban1, "DE52000000000000000003"), (iban["alt"]!.GetValue<string>(), iban["neu"]!.GetValue<string>()));
        Assert.Contains("Gelöscht: Musterbank, IBAN DE52000000000000000003, EUR", string.Join('|', protokoll.SelectMany(z => z!["felder"]!.AsArray()).Select(f => f!["neu"]?.GetValue<string>())), StringComparison.Ordinal);
        using var fremd = await Mandant("709");
        await Lies(await fremd.PutAsJsonAsync(U($"{B}/{b["id"]}"), Bank(Iban2, version: 1)), HttpStatusCode.NotFound);
    }

    [DatenbankFact]
    public async Task Gleichzeitige_Bankverbindungen_lassen_genau_einen_Standard_uebrig()
    {
        using var c = await Mandant("710");
        string[] waehrungen = ["EUR", "USD", "CHF", "GBP", "PLN", "CZK"];
        var antworten = await Task.WhenAll(waehrungen.Select(w => c.PostAsJsonAsync(U(B), Bank(Iban1, standard: true, waehrung: w))));
        Assert.All(antworten, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
        var liste = (await Lies(await c.GetAsync(U(B)))).AsArray();
        Assert.Equal(waehrungen.Length, liste.Count);
        Assert.Single(liste, b => b!["standard"]!.GetValue<bool>());
    }

    [DatenbankFact]
    public async Task Zuruecksetzen_stellt_Firmendaten_Bank_und_Briefkopf_der_Demo_wieder_her()
    {
        using var c = db.Client();
        async Task<string> Stand()
        {
            var bank = (await Lies(await c.GetAsync(U(B)))).AsArray();
            return (await c.GetStringAsync(U(F))) + await c.GetStringAsync(U(K)) + string.Join(',', bank.Select(b => $"{b!["iban"]} {b["bank"]} {b["standard"]} {b["version"]}"));
        }

        await Lies(await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null));
        var vorher = await Stand();
        await Lies(await c.PutAsJsonAsync(U(F), new { daten = Firma(), version = 1 }));
        await Lies(await c.PutAsJsonAsync(U(K), new { zusatz = "anders", version = 1 }));
        await Lies(await c.PostAsJsonAsync(U(B), Bank(Iban2, "Zweitbank", standard: true)));
        Assert.NotEqual(vorher, await Stand());
        await Lies(await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null));
        Assert.Equal(vorher, await Stand());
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
        var beleg = new Beleg(Belegart.Angebot, "A-1001", new(2026, 3, 5)) { Anschrift = ["Kunde GmbH"], Positionen = [new("10", "Halterung", [], [])], Konditionen = new() { Zahlung = "30 Tage netto", Lieferung = "FCA Musterstadt, einschließlich Verpackung" } };

        async Task<Druckergebnis> Drucken(Beleg b)
        {
            await using var scope = Systemkontext.Beginnen(host.Services, "900", "Test");
            return await scope.ServiceProvider.GetRequiredService<IBelegdruck>().ErzeugenAsync(b);
        }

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
        Assert.StartsWith("DEMOBELEG_Angebot_A-1001", (await Drucken(beleg)).Dateiname, StringComparison.Ordinal);
        Assert.Equal((Ablagebefund.Vorhanden, erste.Dokument.Id), ((await Ausgeben(beleg, "A-1001.pdf")).Ergebnis.Befund, (await Ausgeben(beleg, "A-1001.pdf")).Ergebnis.Dokument!.Id));
        Assert.Equal(Ablagebefund.KeinRecht, (await Ausgeben(beleg with { Datum = new(2026, 3, 6) }, "A-1001.pdf")).Ergebnis.Befund);
        Assert.Equal(Ablagebefund.Angelegt, (await Ausgeben(beleg with { Version = 2 }, "A-1001-V2.pdf")).Ergebnis.Befund);

        // Neue Firmendaten gelten für den nächsten Druck; der abgelegte Beleg behält die von damals (Vergleich der Bytes am Ende).
        var firma = await Lies(await c.GetAsync(U(F)));
        var geaendert = firma["daten"]!.DeepClone();
        geaendert["strasse"] = "Neue Straße 2";
        var stand = (await Lies(await c.PutAsJsonAsync(U(F), new { daten = geaendert, version = firma["version"]!.GetValue<int>() })))["version"]!.GetValue<int>();
        Assert.NotEqual(pdf, (await Drucken(beleg)).Pdf);
        await Lies(await c.PutAsJsonAsync(U(F), new { daten = firma["daten"]!.DeepClone(), version = stand }));
        Assert.Equal(pdf, (await Drucken(beleg)).Pdf);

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

    /// <summary>
    /// Stand v2026.12.21 mit gepflegtem Briefkopf: Der Name kommt in die Firmendaten, der freie Seitenfuß bleibt als Zusatz erhalten und ist zu
    /// prüfen. Der unberührte Demobriefkopf weicht den neuen Demodaten. Zurück geht es ohne Verlust des Fußes.
    /// </summary>
    [DatenbankFact]
    public async Task Migration_uebernimmt_Firma_und_freien_Seitenfuss_aus_OVT1()
    {
        const string davor = "20261223061828_Initial";
        var q = db.Praefix + "d2_";
        string S(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        static async Task Migriere(IServiceProvider dienste, string? ziel)
        {
            await using var scope = dienste.CreateAsyncScope();
            var kontext = typeof(TwErp.Druck.DruckModule).Assembly.GetType("TwErp.Druck.Persistenz.DruckDbContext")!;
            await ((DbContext)scope.ServiceProvider.GetRequiredService(kontext)).GetService<IMigrator>().MigrateAsync(ziel);
        }

        await using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q }))
        {
            host.CreateClient().Dispose();
            await Migriere(host.Services, davor);
            await db.AusfuehrenAsync(S("insert into \"{q}kern\".mandant (nummer, name, ist_demo, gesperrt) values ('100', 'Bestand', false, false), ('101', 'Nur Name', false, false)"));
            await db.AusfuehrenAsync(S("delete from \"{q}druck\".briefkopf"));
            await db.AusfuehrenAsync(S("""
                insert into "{q}druck".briefkopf (id, mandant_nummer, firma, absenderzeile, fuss1, fuss3, fuss4, fuss_en2, erstellt_am, geaendert_am, version) values
                    (gen_random_uuid(), '100', 'Altwerk GmbH', 'Altwerk · Weg 1', E'Altwerk GmbH\nWeg 1\n12345 Ort', E'Bank\nIBAN frei getippt', repeat('ä', 300), 'English footer', now(), now(), 7),
                    (gen_random_uuid(), '101', 'Nur Name', null, null, null, null, null, now(), now(), 1),
                    (gen_random_uuid(), '900', 'Demofirma (erfunden)', 'Demofirma (erfunden) · Beispielstraße 1 · 12345 Musterstadt', 'Demofirma (erfunden)', null, null, null, now(), now(), 1)
                """));
            await db.AusfuehrenAsync(S("update \"{q}druck\".textbaustein set text = E'Vielen Dank.\\nWir bieten Ihnen freibleibend an:' where kennung = 'ANG-KOPF' and sprache = 'De'"));
            await db.AusfuehrenAsync(S("update \"{q}druck\".textbaustein set text = E'Own words.\\nWe are pleased to offer, subject to confirmation:', version = 2 where kennung = 'ANG-KOPF' and sprache = 'En'"));
        }

        await using var neu = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using (var c = neu.Als(Systemrollen.Administrator, "100"))
        {
            var kopf = await Lies(await c.GetAsync(U(K)));
            Assert.Equal($"Altwerk GmbH · Weg 1 · 12345 Ort\nBank · IBAN frei getippt\n{new string('ä', 300)}", kopf["zusatz"]!.GetValue<string>());
            Assert.Equal(("English footer", true, "Altwerk · Weg 1", 7), (kopf["zusatzEn"]!.GetValue<string>(), kopf["zusatzPruefen"]!.GetValue<bool>(), kopf["absenderzeile"]!.GetValue<string>(), kopf["version"]!.GetValue<int>()));
            var firma = await Lies(await c.GetAsync(U(F)));
            Assert.Equal(("Altwerk GmbH", "GmbH", null, 1), (firma["daten"]!["firma"]!.GetValue<string>(), firma["daten"]!["rechtsform"]!.GetValue<string>(), firma["daten"]!["strasse"], firma["version"]!.GetValue<int>()));
            Assert.Empty((await Lies(await c.GetAsync(U(B)))).AsArray());
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(U("/api/druck/muster"))).StatusCode);
        }
        using (var c = neu.Als(Systemrollen.Administrator, "101"))
        {
            Assert.False((await Lies(await c.GetAsync(U(K))))["zusatzPruefen"]!.GetValue<bool>());
        }
        using (var c = neu.Als(Systemrollen.Administrator, "900"))
        {
            Assert.False((await Lies(await c.GetAsync(U(K))))["zusatzPruefen"]!.GetValue<bool>());
            Assert.Empty(await Offen(c, "Rechnung"));
            // Der alte Demotext weicht, ein von Hand geänderter bleibt.
            var texte = (await Lies(await c.GetAsync(U(T)))).ToJsonString();
            Assert.DoesNotContain("freibleibend", texte, StringComparison.Ordinal);
            Assert.Contains("Wir bieten Ihnen an:", texte, StringComparison.Ordinal);
            Assert.Contains("Own words.", texte, StringComparison.Ordinal);
        }

        await Migriere(neu.Services, davor);
        Assert.Equal(1, await db.ZaehleAsync(S("select count(*) from \"{q}druck\".briefkopf where mandant_nummer = '100' and firma = 'Altwerk GmbH' and fuss1 = 'Altwerk GmbH · Weg 1 · 12345 Ort' and fuss3 = repeat('ä', 300) and fuss_en1 = 'English footer'")));
        await Migriere(neu.Services, null);
    }
}
