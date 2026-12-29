using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Preise.Contracts;
using TwErp.Testhilfen;
using TwErp.Vorgang.Contracts;
using Xunit.Abstractions;

namespace TwErp.Datenbank.Tests;

/// <summary>Vereinbarungen (VK19), Sammeländerung (VK15), Einlesen, Ablaufaufgabe und der Vertrag für Belegmodule gegen PostgreSQL.</summary>
public sealed class PreisePflegeDatenbankTests(DatenbankFixture db, ITestOutputHelper ausgabe) : IClassFixture<DatenbankFixture>
{
    private const string L = "/api/preise/listen";
    private const string Vb = "/api/preise/vereinbarungen";
    private const string S = "/api/preise/sammelaenderung";
    private const string Auskunft = "/api/preise/auskunft";

    private static readonly DateOnly Heute = DateOnly.FromDateTime(DateTime.Now);

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Get(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.GetAsync(new Uri(pfad, UriKind.Relative)), erwartet);

    private static async Task<JsonNode> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PostAsJsonAsync(new Uri(pfad, UriKind.Relative), inhalt), erwartet);

    private static string T(JsonNode? n, string feld) => n![feld]?.ToString() ?? "";

    private static int V(JsonNode n) => n["version"]!.GetValue<int>();

    private static string Tag(DateOnly t) => t.ToString("yyyy-MM-dd", null);

    private static object Gruppe(decimal von, decimal bis, decimal preis) =>
        new { werkstoff = "PE1000", sorte = "REIN", form = "Platte", dickeVon = von, dickeBis = bis, basis = "KG", staffel = new[] { new { abMenge = 0m, preis } } };

    private async Task<JsonNode> ListeAsync(HttpClient admin, string? kunde, DateOnly ab, DateOnly? bis, bool freigeben, params object[] zeilen)
    {
        var l = await Post(admin, L, new { bezeichnung = "Pflegetest", kunde, gueltigAb = ab, gueltigBis = bis, zeilen }, HttpStatusCode.Created);
        if (!freigeben)
        {
            return l;
        }
        // Eine zweite Person: Weit unter dem Standardpreis gibt niemand seine eigene Liste frei.
        using var zweite = db.Factory.AlsZweite(Systemrollen.Vertriebsleitung);
        return await Post(zweite, $"{L}/{l["id"]}/freigeben", new { version = V(l) });
    }

    private static object Vereinbarung(string kunde, string artikel, decimal preis, string? index = null, int ab = 0, int? bis = null, decimal abMenge = 0m) => new
    {
        kunde,
        artikel,
        index,
        einheit = "KG",
        stufen = new[] { new { abMenge, preis } },
        gueltigAb = Heute.AddDays(ab),
        gueltigBis = bis is { } b ? Heute.AddDays(b) : (DateOnly?)null,
        belegart = "Bestellung",
        belegnummer = "4711",
    };

    private static async Task<(decimal Betrag, string Quelle)> PreisAsync(HttpClient c, string? kunde, string artikel = "30000001", int tage = 0, decimal menge = 1m)
    {
        var e = await Post(c, Auskunft, new { artikel, kunde, menge, einheit = "KG", stichtag = Heute.AddDays(tage) });
        return (e["preis"]!["betrag"]!.GetValue<decimal>(), T(e["preis"]!["herkunft"], "quelle"));
    }

    /// <summary>Eigener Kunde je Test, damit sich die Tests nicht in die Preise greifen.</summary>
    private async Task<string> KundeAsync()
    {
        using var admin = db.Client();
        return T(await Post(admin, "/api/partner", new { name = $"Beispiel Pflege {Guid.NewGuid():N} GmbH", trotzdem = true }, HttpStatusCode.Created), "nummer");
    }

    private static HttpClient Mit(DatenbankFixture db, Func<string, bool> recht)
    {
        var c = db.Factory.MitBerechtigungen([.. db.Factory.Services.GetRequiredService<Berechtigungskatalog>().Alle.Select(b => b.Schluessel).Where(recht)]);
        c.DefaultRequestHeaders.Add(TestAnmeldung.MandantKopf, "900");
        return c;
    }

    /// <summary>Preisliste als PDF: dieselben Regeln wie beim Angebot, je Stand mit oder ohne Aufdruck, nichts Internes, und nur mit Recht.</summary>
    [DatenbankFact]
    public async Task Preisliste_als_PDF_fuer_den_Kunden()
    {
        using var admin = db.Client();
        async Task<string> Pdf(JsonNode l)
        {
            using var antwort = await admin.GetAsync(new Uri($"{L}/{l["id"]}/pdf", UriKind.Relative));
            Assert.True(antwort.StatusCode == HttpStatusCode.OK, await antwort.Content.ReadAsStringAsync());
            Assert.Equal(("application/pdf", "nosniff", true), (antwort.Content.Headers.ContentType!.MediaType, antwort.Headers.GetValues("X-Content-Type-Options").Single(), antwort.Headers.CacheControl!.NoStore));
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(await antwort.Content.ReadAsByteArrayAsync());
            return string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text)).Replace('\u00a0', ' ');
        }
        var name = $"Beispiel Preisblatt {Guid.NewGuid():N}"[..36];
        var partner = await Post(admin, "/api/partner", new { name, trotzdem = true }, HttpStatusCode.Created);
        await Post(admin, $"/api/partner/{partner["id"]}/adressen", new { art = "Haupt", strasse = "Musterweg 1", ort = "00001 Musterstadt" });
        var kunde = T(partner, "nummer");
        var l = await Post(admin, L, new
        {
            bezeichnung = "Preisblatt Platten",
            kunde,
            gueltigAb = Heute,
            gueltigBis = Heute.AddDays(30),
            bemerkung = "Nur intern: Marge knapp",
            zeilen = new object[]
            {
                new { werkstoff = "PE1000", sorte = "REIN", form = "Platte", dickeVon = 10, dickeBis = 60, basis = "KG", mindestpreis = 25m, staffel = new[] { new { abMenge = 0m, preis = 6.50m }, new { abMenge = 100m, preis = 5.95m } } },
                new { artikel = "40000001", basis = "STK", staffel = new[] { new { abMenge = 0m, preis = 14.50m } } },
            },
        }, HttpStatusCode.Created);
        var text = await Pdf(l);
        Assert.All(["DEMOBELEG", "Preisliste", $"{T(l, "nummer")}", name, "Musterstadt", "Preisblatt Platten", "10 bis 60 mm dick", "6,50 €", "ab 100 kg", "5,95 €", "14,50 €", "mindestens 25,00 €", "zuzüglich Umsatzsteuer", Heute.AddDays(30).ToString("dd.MM.yyyy", null)],
            x => Assert.Contains(x, text, StringComparison.Ordinal));
        Assert.DoesNotContain("Marge", text, StringComparison.Ordinal);
        using var zweite = db.Factory.AlsZweite(Systemrollen.Vertriebsleitung);
        l = await Post(zweite, $"{L}/{l["id"]}/freigeben", new { version = V(l) });
        Assert.Contains("DEMOBELEG", await Pdf(l), StringComparison.Ordinal);

        // Eine Preisliste ist keine Rechnung: Ohne Anschrift genügt der Name.
        var ohne = await ListeAsync(admin, await KundeAsync(), Heute, null, true, Gruppe(20, 30, 6.50m));
        Assert.Contains("Beispiel Pflege", await Pdf(ohne), StringComparison.Ordinal);

        // Was nicht mehr gilt, geht nicht mehr hinaus.
        l = await Post(admin, $"{L}/{l["id"]}/zurueckziehen", new { version = V(l), grund = "Testende" });
        Assert.Contains("zurückgezogen", T(await Get(admin, $"{L}/{l["id"]}/pdf", HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Get(admin, $"{L}/{Guid.NewGuid()}/pdf", HttpStatusCode.NotFound);
        using var ohneRecht = Mit(db, r => r != "preise.liste.sehen");
        await Get(ohneRecht, $"{L}/{l["id"]}/pdf", HttpStatusCode.Forbidden);
    }

    [DatenbankFact]
    public async Task Vereinbarung_gilt_vor_dem_Kundenblatt_und_laesst_sich_beenden()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var admin = db.Client();
        var kunde = await KundeAsync();
        await ListeAsync(admin, kunde, Heute.AddDays(-5), null, true, Gruppe(20, 30, 6.50m));
        // Kundenblatt 6,50 €/kg, Standard der Demo 6,80 €/kg.
        Assert.Equal((6.50m, "KundePreisgruppe"), await PreisAsync(vertrieb, kunde));
        var pruefung = await Post(vertrieb, Vb + "/pruefen", Vereinbarung(kunde, "30000001", 6.47m, ab: 0, bis: 20));
        Assert.Equal(("Moeglich", ""), (T(pruefung, "befund"), T(pruefung["vereinbarung"], "nummer")));
        Assert.Equal((6.50m, "KundePreisgruppe"), await PreisAsync(vertrieb, kunde));
        var neu = (await Post(vertrieb, Vb, Vereinbarung(kunde, "30000001", 6.47m, ab: 0, bis: 20), HttpStatusCode.Created))["vereinbarung"]!;
        Assert.Matches("^V-[0-9]{6}$", T(neu, "nummer"));
        Assert.Equal([(6.47m, "Vereinbarung"), (6.47m, "Vereinbarung"), (6.50m, "KundePreisgruppe")], [await PreisAsync(vertrieb, kunde), await PreisAsync(vertrieb, kunde, tage: 20), await PreisAsync(vertrieb, kunde, tage: 21)]);
        // Kein anderer Kunde und niemand ohne Kunden bekommt den Preis oder erfährt davon.
        foreach (var anderer in new[] { await KundeAsync(), null })
        {
            var e = await Post(vertrieb, Auskunft, new { artikel = "30000001", kunde = anderer, menge = 1m, einheit = "KG" });
            Assert.Equal("6.80", T(e["preis"], "betrag").PadRight(4, '0'));
            Assert.DoesNotContain(T(neu, "nummer"), e.ToJsonString(), StringComparison.Ordinal);
        }
        // Überschneidung wird vor dem Bestätigen genannt.
        Assert.Contains(T(neu, "nummer"), (await Post(vertrieb, Vb + "/pruefen", Vereinbarung(kunde, "30000001", 6m, ab: 20)))["hinweise"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Empty((await Post(vertrieb, Vb + "/pruefen", Vereinbarung(kunde, "30000001", 6m, ab: 21)))["hinweise"]!.AsArray());

        var zeile = Assert.Single((await Get(vertrieb, $"{Vb}?kunde={kunde}&artikel=30000001")).Zeilen())!;
        Assert.Equal(("Gueltig", "Bestellung 4711"), (T(zeile, "stand"), T(zeile, "beleg")));
        var pfad = $"{Vb}/{zeile["id"]}/beenden";
        Assert.NotNull((await Post(vertrieb, pfad, new { version = 1, letzterTag = Heute.AddDays(-1), grund = "x" }, HttpStatusCode.BadRequest))["errors"]!["letzterTag"]);
        Assert.NotNull((await Post(vertrieb, pfad, new { version = 1, letzterTag = Heute.AddDays(20), grund = "x" }, HttpStatusCode.BadRequest))["errors"]!["letzterTag"]);
        Assert.NotNull((await Post(vertrieb, pfad, new { version = 1, letzterTag = Heute }, HttpStatusCode.BadRequest))["errors"]!["grund"]);
        await Post(vertrieb, pfad, new { version = 1, letzterTag = Heute, grund = "Neue Preisrunde" });
        Assert.Equal([(6.47m, "Vereinbarung"), (6.50m, "KundePreisgruppe")], [await PreisAsync(vertrieb, kunde), await PreisAsync(vertrieb, kunde, tage: 1)]);
        await Post(vertrieb, pfad, new { version = 1, grund = "veraltet" }, HttpStatusCode.Conflict);
        Assert.Equal("Zurueckgezogen", T(await Post(vertrieb, pfad, new { version = 2, grund = "Tippfehler" }), "stand"));
        Assert.Equal((6.50m, "KundePreisgruppe"), await PreisAsync(vertrieb, kunde));
        Assert.Contains("Tippfehler", (await Get(vertrieb, $"{Vb}/{zeile["id"]}/aenderungen")).ToJsonString(), StringComparison.Ordinal);
    }

    /// <summary>VK19: Zahlt der Kunde heute nach der neueren, heißt die ältere nicht mehr „gültig“. Endet die neuere, gilt wieder die ältere.</summary>
    [DatenbankFact]
    public async Task Abgeloeste_Vereinbarung_heisst_nicht_gueltig()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        var kunde = await KundeAsync();
        async Task<string> Neu(decimal preis, int ab, decimal abMenge = 0m) => T((await Post(vertrieb, Vb, Vereinbarung(kunde, "30000001", preis, ab: ab, abMenge: abMenge), HttpStatusCode.Created))["vereinbarung"], "nummer");
        async Task<Dictionary<string, JsonNode>> Liste(string mehr = "") => (await Get(vertrieb, $"{Vb}?kunde={kunde}{mehr}")).Zeilen().ToDictionary(z => T(z, "nummer"), z => z!);
        var alt = await Neu(6.47m, -10);
        // Die neue gilt erst ab 100 kg: Darunter zahlt der Kunde weiter 6,10, also gelten beide.
        var gross = await Neu(5.90m, -5, 100m);
        Assert.Equal(["Gueltig", "Gueltig"], (await Liste()).Values.Select(z => T(z, "stand")));
        var neu = await Neu(6.46m, -2);
        var kuenftig = await Neu(6.48m, 5);
        Assert.Equal((6.46m, "Vereinbarung"), await PreisAsync(vertrieb, kunde));
        var l = await Liste();
        Assert.Equal(["Abgeloest", "Abgeloest", "Gueltig", "Kuenftig"], new[] { alt, gross, neu, kuenftig }.Select(n => T(l[n], "stand")));
        Assert.Equal([neu, neu, "", ""], new[] { alt, gross, neu, kuenftig }.Select(n => T(l[n], "abgeloestDurch")));
        Assert.Equal([neu], (await Liste("&stand=Gueltig")).Keys);
        Assert.Equal([gross, alt], (await Liste("&stand=Abgeloest")).Keys);
        await Post(vertrieb, $"{Vb}/{l[neu]["id"]}/beenden", new { version = 1, grund = "Irrtum" });
        Assert.Equal((6.47m, "Vereinbarung"), await PreisAsync(vertrieb, kunde));
        Assert.Equal("Gueltig", T((await Liste())[alt], "stand"));
    }

    [DatenbankFact]
    public async Task Eingaben_werden_am_Feld_gemeldet_und_Zeichnungsteile_brauchen_einen_Index()
    {
        using var admin = db.Client();
        var teil = (await Get(admin, "/api/material/artikel?groesse=200")).Zeilen().First(a => a!["zeichnungsteil"]?.GetValue<bool>() == true || T(a, "nummer").StartsWith("50", StringComparison.Ordinal))!;
        var fehler = await Post(admin, Vb, Vereinbarung("100001", T(teil, "nummer"), 5m), HttpStatusCode.BadRequest);
        Assert.Contains("Index", T(fehler["errors"], "index"), StringComparison.Ordinal);
        fehler = await Post(admin, Vb, Vereinbarung("100001", T(teil, "nummer"), 5m, index: "ZZ"), HttpStatusCode.BadRequest);
        Assert.Contains("ZZ", T(fehler["errors"], "index"), StringComparison.Ordinal);
        fehler = await Post(admin, Vb, new { kunde = "999999", artikel = "gibtsnicht", einheit = "KG" }, HttpStatusCode.BadRequest);
        Assert.Equal(["artikel", "beleg", "gueltigAb", "kunde", "stufen"], fehler["errors"]!.AsObject().Select(f => f.Key).Order(StringComparer.Ordinal));
    }

    /// <summary>Kundenpreise sieht nur, wer Preislisten sehen darf: weder Liste noch Partnerseite, Protokoll, Dokumente oder Löschmeldung verraten sie.</summary>
    [DatenbankFact]
    public async Task Ohne_Recht_ist_nirgends_ein_Kundenpreis_zu_sehen()
    {
        using var admin = db.Client();
        var kunde = await KundeAsync();
        var neu = (await Post(admin, Vb, Vereinbarung(kunde, "30000001", 4711.25m), HttpStatusCode.Created))["vereinbarung"]!;
        var id = Assert.Single((await Get(admin, $"{Vb}?nummern={T(neu, "nummer")}")).Zeilen())!["id"]!.ToString();
        Assert.Contains("4711.25", (await Get(admin, $"/api/preise/kunden/{kunde}")).ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("4711.25", (await Get(admin, "/api/preise/kunden/100003")).ToJsonString(), StringComparison.Ordinal);
        using var ohne = Mit(db, s => !s.StartsWith("preise.", StringComparison.Ordinal));
        foreach (var pfad in new[] { Vb, $"{Vb}/{id}/aenderungen", $"/api/preise/kunden/{kunde}", L })
        {
            var antwort = await ohne.GetAsync(new Uri(pfad, UriKind.Relative));
            Assert.Equal(HttpStatusCode.Forbidden, antwort.StatusCode);
            Assert.DoesNotContain("4711", await antwort.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        var protokoll = $"/api/system/protokoll?objektart=Preisvereinbarung&schluessel={T(neu, "nummer")}";
        Assert.Contains("4711.25", (await Get(admin, protokoll)).ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("4711.25", (await Get(ohne, protokoll)).ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await ohne.GetAsync(new Uri("/api/dms/dokumente?modul=preise&objektart=Preisliste&schluessel=500001", UriKind.Relative))).StatusCode);
        var platte = T(await Post(admin, "/api/material/artikel", new { vorlage = "pressplatte", bezeichnung = "Platte Pflegetest", werkstoff = "PE1000", sorte = "REIN", farbe = "natur", mass1 = 21m, laenge = 777m, breite = 333m, basiseinheit = "KG", lagereinheit = "STK" }, HttpStatusCode.Created), "nummer");
        await Post(admin, Vb, Vereinbarung(kunde, platte, 4711.25m), HttpStatusCode.Created);
        // Löschschutz nennt die Nummer, nie den Preis.
        async Task<string> Loeschen(string pfad, string filter)
        {
            var satz = await Get(admin, $"{pfad}/{(await Get(admin, $"{pfad}?{filter}")).Zeilen()[0]!["id"]}");
            var text = (await Lies(await admin.DeleteAsync(new Uri($"{pfad}/{satz["id"]}?version={V(satz)}", UriKind.Relative)), HttpStatusCode.Conflict)).ToJsonString();
            Assert.DoesNotContain("4711.25", text, StringComparison.Ordinal);
            return text;
        }
        Assert.Contains("Preisvereinbarung V-", await Loeschen("/api/material/artikel", $"nummern={platte}"), StringComparison.Ordinal);
        Assert.Contains("2 Preisvereinbarungen", await Loeschen("/api/partner", $"nummern={kunde}"), StringComparison.Ordinal);
        // Lesen allein genügt nicht zum Anlegen.
        using var leser = Mit(db, s => s == "preise.liste.sehen");
        await Post(leser, Vb, Vereinbarung(kunde, "30000001", 1m), HttpStatusCode.Forbidden);

        await db.MandantAnlegenAsync("794");
        using var fremd = db.Client("794");
        Assert.Empty((await Get(fremd, Vb)).Zeilen());
        await Post(fremd, $"{Vb}/{id}/beenden", new { version = 1, grund = "x" }, HttpStatusCode.NotFound);
    }

    private async Task<T> ImVertragAsync<T>(Func<IPreisvereinbarung, Task<T>> tun, string rolle = Systemrollen.Vertrieb)
    {
        await using var scope = db.Factory.Services.CreateAsyncScope();
        var rechte = scope.ServiceProvider.GetRequiredService<Berechtigungskatalog>().Rolle(rolle);
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new(new ClaimsIdentity([new(TwClaims.Benutzer, TestAnmeldung.BenutzerId.ToString()), new(TwClaims.Name, "Test"), new(TwClaims.Mandant, "900"), .. rechte.Select(r => new Claim(TwClaims.Berechtigung, r))], Anmeldeschemas.Test)),
        };
        return await tun(scope.ServiceProvider.GetRequiredService<IPreisvereinbarung>());
    }

    /// <summary>Nahtstelle für das Modul angebot: vorschlagen, bestätigen, zweimal bestätigen, gleichzeitig bestätigen.</summary>
    [DatenbankFact]
    public async Task Vertrag_legt_je_Belegposition_genau_eine_an()
    {
        var (kunde, anderer) = (await KundeAsync(), await KundeAsync());
        Vereinbarungswunsch Wunsch(string position, string? fuer = null, string artikel = "30000001", decimal preis = 12.34m) =>
            new(fuer ?? kunde, artikel, null, "KG", 1m, [new(50, preis), new(100, preis - 1m)], Heute, Heute.AddDays(30), new("Angebot", "2000001", 2, position, new Objektbezug("angebot", "Angebot", "2000001")));
        // Ohne das Recht des angemeldeten Benutzers entsteht nichts, auch nicht über den Vertrag.
        Assert.Equal(Vereinbarungsbefund.KeinRecht, (await ImVertragAsync(d => d.AnlegenAsync([Wunsch("10")]), Systemrollen.Kalkulator))[0].Befund);
        var vorschlag = await ImVertragAsync(d => d.VorschlagenAsync([Wunsch("10"), Wunsch("20", artikel: "gibtsnicht")]));
        Assert.Equal([Vereinbarungsbefund.Moeglich, Vereinbarungsbefund.Ungueltig], vorschlag.Select(v => v.Befund));
        // Alle oder keine.
        var halb = await ImVertragAsync(d => d.AnlegenAsync([Wunsch("10"), Wunsch("20", artikel: "gibtsnicht")]));
        Assert.Equal([Vereinbarungsbefund.Moeglich, Vereinbarungsbefund.Ungueltig], halb.Select(v => v.Befund));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from {p}preise.vereinbarung where beleg like 'Angebot 2000001%'"));

        var gleichzeitig = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => ImVertragAsync(d => d.AnlegenAsync([Wunsch("10")]))));
        Assert.Equal(1, gleichzeitig.Count(e => e[0].Befund == Vereinbarungsbefund.Angelegt));
        Assert.Equal(5, gleichzeitig.Count(e => e[0].Befund == Vereinbarungsbefund.Vorhanden));
        Assert.Single(gleichzeitig.Select(e => e[0].Vereinbarung!.Nummer).Distinct());
        Assert.Equal("Angebot 2000001/2 Pos. 10", gleichzeitig[0][0].Vereinbarung!.Aus);
        // Dieselbe Position mit anderem Kunden: Fehler ohne Angaben zum ersten.
        var fremd = (await ImVertragAsync(d => d.AnlegenAsync([Wunsch("10", fuer: anderer)])))[0];
        Assert.Equal((Vereinbarungsbefund.Ungueltig, (VereinbarungInfo?)null), (fremd.Befund, fremd.Vereinbarung));
        Assert.DoesNotContain(kunde, string.Join(' ', fremd.Fehler.Values), StringComparison.Ordinal);

        Assert.Equal([12.34m, 11.34m], (await ImVertragAsync(d => d.ZuAsync(kunde, "30000001")))[0].Stufen.Select(s => s.Preis));
        Assert.Empty(await ImVertragAsync(d => d.ZuAsync(anderer, "30000001")));
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        // Zwischen den Staffeln gilt die erreichte, darunter keine.
        Assert.Equal([(12.34m, "Vereinbarung"), (11.34m, "Vereinbarung"), (6.80m, "StandardPreisgruppe")],
            [await PreisAsync(vertrieb, kunde, menge: 99.999m), await PreisAsync(vertrieb, kunde, menge: 100m), await PreisAsync(vertrieb, kunde, menge: 49.999m)]);
        // Zurückgezogen lässt sich dieselbe Position noch einmal bestätigen.
        var zeile = Assert.Single((await Get(vertrieb, $"{Vb}?kunde={kunde}")).Zeilen())!;
        Assert.Equal("angebot", T(zeile["objekt"], "modul"));
        await Post(vertrieb, $"{Vb}/{zeile["id"]}/beenden", new { version = 1, grund = "falscher Preis" });
        Assert.Equal(Vereinbarungsbefund.Angelegt, (await ImVertragAsync(d => d.AnlegenAsync([Wunsch("10", preis: 13m)])))[0].Befund);
    }

    [DatenbankFact]
    public async Task Sammelaenderung_zeigt_alt_und_neu_legt_Entwuerfe_an_und_laesst_sich_zuruecknehmen()
    {
        using var admin = db.Client();
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        var (ka, kb) = (await KundeAsync(), await KundeAsync());
        var a = await ListeAsync(admin, ka, Heute.AddDays(-30), null, true, Gruppe(20, 30, 6.80m), new { artikel = "40000001", basis = "STK", staffel = new[] { new { abMenge = 0m, preis = 12.50m } }, mindestpreis = 90m });
        var b = await ListeAsync(admin, kb, Heute.AddDays(-30), Heute.AddDays(10), true, Gruppe(20, 30, 6.20m));
        string na = T(a, "nummer"), nb = T(b, "nummer");
        object Auftrag(int ab, decimal wert = 4m, int? bis = null, string art = "Prozent", string? einheit = null, params object[] listen) =>
            new { listen, art, wert, einheit, gueltigAb = Heute.AddDays(ab), gueltigBis = bis is { } t ? Heute.AddDays(t) : (DateOnly?)null };
        object[] beide = [new { nummer = na, version = 1 }, new { nummer = nb, version = 1 }];

        await Post(vertrieb, S + "/vorschau", Auftrag(5, listen: beide), HttpStatusCode.Forbidden);
        Assert.NotNull((await Post(admin, S + "/vorschau", Auftrag(-1, listen: beide), HttpStatusCode.BadRequest))["errors"]!["gueltigAb"]);
        // Ab Tag 11 ist das zweite Blatt schon beendet: ohne neues Ende kein stilles Verlängern.
        var spaet = await Post(admin, S + "/vorschau", Auftrag(11, listen: beide));
        Assert.Equal(("", true), (T(spaet[0], "hindernis"), T(spaet[1], "hindernis").Contains("Gültig bis", StringComparison.Ordinal)));
        await Post(admin, S, Auftrag(11, listen: beide), HttpStatusCode.BadRequest);
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from {{p}}preise.preisliste where nummer = '{na}'"));

        // 6,80 × 1,04 = 7,072 → 7,07; 12,50 × 1,04 = 13,00; 6,20 × 1,04 = 6,448 → 6,45.
        var zeilen = (await Post(admin, $"{S}/vorschau/{na}", Auftrag(5))).AsArray();
        Assert.Equal([(6.80m, 7.07m), (12.50m, 13m)], zeilen.Select(z => (z!["alt"]![0]!["preis"]!.GetValue<decimal>(), z["neu"]![0]!["preis"]!.GetValue<decimal>())));
        // Je kg betrifft die Stückzeile nicht.
        zeilen = (await Post(admin, $"{S}/vorschau/{na}", Auftrag(5, 0.20m, art: "Betrag", einheit: "KG"))).AsArray();
        Assert.Equal([(7m, true), (12.50m, false)], zeilen.Select(z => (z!["neu"]![0]!["preis"]!.GetValue<decimal>(), z["betroffen"]!.GetValue<bool>())));

        var lauf = await Post(admin, S, Auftrag(5, listen: beide), HttpStatusCode.Created);
        Assert.Equal((2, 2), (lauf["listen"]!.GetValue<int>(), lauf["offen"]!.GetValue<int>()));
        // Nur Entwürfe: Der Preis ändert sich auch am Beginn noch nicht.
        Assert.Equal((6.80m, "KundePreisgruppe"), await PreisAsync(vertrieb, ka, tage: 5));
        Assert.Contains("Entwurf", T((await Post(admin, S + "/vorschau", Auftrag(6, listen: beide)))[0], "hindernis"), StringComparison.Ordinal);
        lauf = await Post(admin, $"{S}/{lauf["id"]}/zuruecknehmen", new { version = V(lauf) });
        Assert.Equal((0, true), (lauf["offen"]!.GetValue<int>(), lauf["zurueckgenommenAm"] is not null));
        await Post(admin, $"{S}/{lauf["id"]}/zuruecknehmen", new { version = V(lauf) }, HttpStatusCode.Conflict);
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from {{p}}preise.preisliste where nummer = '{na}'"));

        lauf = await Post(admin, S, Auftrag(5, bis: 400, listen: beide), HttpStatusCode.Created);
        // 6,45 € liegt 5,2 % unter dem Standardpreis: Wer den Lauf angelegt hat, gibt ihn nicht frei.
        Assert.Contains("5,2", T(await Post(admin, $"{S}/{lauf["id"]}/freigeben", new { version = V(lauf) }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        using var zweite = db.Factory.AlsZweite(Systemrollen.Vertriebsleitung);
        lauf = await Post(zweite, $"{S}/{lauf["id"]}/freigeben", new { version = V(lauf) });
        Assert.Equal((0, 2), (lauf["offen"]!.GetValue<int>(), lauf["freigegeben"]!.GetValue<int>()));
        Assert.Equal([(6.80m, "KundePreisgruppe"), (7.07m, "KundePreisgruppe")], [await PreisAsync(vertrieb, ka, tage: 4), await PreisAsync(vertrieb, ka, tage: 5)]);
        Assert.Equal((6.45m, "KundePreisgruppe"), await PreisAsync(vertrieb, kb, tage: 11));
        // Der Mindestpreis der Zeile bleibt, die Staffelgrenzen auch.
        var neu = await Get(admin, $"{L}/nummer/{na}");
        Assert.Equal((2, "90"), (neu["versionsnummer"]!.GetValue<int>(), T(neu["zeilen"]![1], "mindestpreis").Split('.')[0]));
        // Nach der Freigabe geht nichts mehr zurück, und eine veraltete Vorschau führt nichts aus.
        await Post(admin, $"{S}/{lauf["id"]}/zuruecknehmen", new { version = V(lauf) }, HttpStatusCode.Conflict);
        await Post(admin, S, Auftrag(20, listen: beide), HttpStatusCode.Conflict);
        // Das Ereignis je freigegebener Version, ohne Preise.
        Assert.Equal(2, await db.ZaehleAsync($"select count(*) from {{p}}preise.ausgang where art = 'preise.liste.gueltig' and daten::text like '%\"{na}\"%'"));
    }

    [DatenbankFact]
    public async Task Entwurf_einer_Sammelaenderung_wird_nach_dem_Beginn_nicht_mehr_freigegeben()
    {
        using var admin = db.Client();
        var a = await ListeAsync(admin, await KundeAsync(), Heute.AddDays(-30), null, true, Gruppe(20, 30, 6.80m));
        var lauf = await Post(admin, S, new { listen = new[] { new { nummer = T(a, "nummer") } }, art = "Prozent", wert = 4m, gueltigAb = Heute }, HttpStatusCode.Created);
        await db.AusfuehrenAsync($"update {{p}}preise.preisliste set gueltig_ab = gueltig_ab - 1 where nummer = '{a["nummer"]}' and status = 'Entwurf'");
        Assert.Contains("rückwirkend", T(await Post(admin, $"{S}/{lauf["id"]}/freigeben", new { version = V(lauf) }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        var entwurf = await Get(admin, $"{L}/nummer/{a["nummer"]}?version=2");
        Assert.NotNull((await Post(admin, $"{L}/{entwurf["id"]}/freigeben", new { version = V(entwurf) }, HttpStatusCode.BadRequest))["errors"]!["gueltigAb"]);
    }

    private static object Datei(string text, string? punkt = null, string? kunde = null, string? nummer = null, bool auslassen = false, string name = "preise.csv", string[]? spalten = null) =>
        new { dateiname = name, inhalt = Convert.ToBase64String(Encoding.UTF8.GetBytes(text)), punkt, kunde, nummer, fehlerAuslassen = auslassen, spalten, bezeichnung = "Aus Datei", gueltigAb = Heute, gueltigBis = Heute.AddDays(300) };

    [DatenbankFact]
    public async Task Neue_Version_der_Demoliste_protokolliert_nur_geaenderte_Preise()
    {
        using var admin = db.Client();
        var demo = await Get(admin, $"{L}/nummer/500001");
        var v2 = await Post(admin, $"{L}/{demo["id"]}/version", new { version = demo["version"]!.GetValue<int>() }, HttpStatusCode.Created);
        async Task<List<string>> Felder() => [.. (await Get(admin, $"{L}/{v2["id"]}/aenderungen")).AsArray().Where(z => T(z, "aktion") == "Geändert").SelectMany(z => z!["felder"]!.AsArray()).Select(f => $"{f!["feld"]}: {f["alt"]} → {f["neu"]}")];
        v2["bemerkung"] = "Nur die Bemerkung";
        v2 = await Lies(await admin.PutAsJsonAsync(new Uri($"{L}/{v2["id"]}", UriKind.Relative), v2), HttpStatusCode.OK);
        // Die Demoliste speichert 6,50, das Sichern 6,5: derselbe Preis.
        Assert.StartsWith("Bemerkung: ", Assert.Single(await Felder()), StringComparison.Ordinal);
        v2["zeilen"]![0]!["staffel"]![0]!["preis"] = 6.55m;
        await Lies(await admin.PutAsJsonAsync(new Uri($"{L}/{v2["id"]}", UriKind.Relative), v2), HttpStatusCode.OK);
        Assert.Contains(await Felder(), f => f.Contains("Staffel", StringComparison.Ordinal) && f.Contains("6.55", StringComparison.Ordinal));
    }

    [DatenbankFact]
    public async Task Einlesen_nennt_ueberall_die_Zeile_der_Datei()
    {
        using var admin = db.Client();
        const string datei = "Werkstoff;Sorte;Dicke von;Dicke bis;Ab Menge;Preis;Einheit\nPE1000;REIN;20;30;0;6,80;kg\nPE1000;REIN;20;30;100;6,20;kg\nPE1000;REIN;40;50;0;7,10;kg\nPE1000;REIN;45;60;0;7,30;kg\n";
        var v = await Post(admin, L + "/einlesen/vorschau", new { dateiname = "zeilen.csv", inhalt = Convert.ToBase64String(Encoding.UTF8.GetBytes(datei)) });
        var falsch = Assert.Single(v["zeilen"]!.AsArray(), z => z!["meldungen"]!.AsArray().Count > 0)!;
        Assert.Equal("[5]", falsch["dateizeilen"]!.ToJsonString());
        Assert.Equal("Der Dickenbereich überschneidet sich mit der Zeile 4. Beide Grenzen zählen mit.", falsch["meldungen"]![0]!.ToString());
    }

    [DatenbankFact]
    public async Task Einlesen_zaehlt_Dateizeilen_und_meldet_nichts_als_Folge()
    {
        using var admin = db.Client();
        // 2+3 doppelt, 4 unbekannte Einheit, 5 mehrdeutig (überschnitte sich, wäre die Grenze offen), 6 gut.
        const string datei = "Werkstoff;Sorte;Dicke von;Dicke bis;Preis;Einheit;Mindestpreis\nPE1000;REIN;20;30;6,80;kg;\nPE1000;REIN;20;30;6,20;kg;\nPE1000;REIN;31;32;6,20;Liter;\nPE1000;REIN;40;1.250;7,10;kg;\nPE1000;REIN;35;60;7,30;kg;45,00\n";
        var v = await Post(admin, L + "/einlesen/vorschau", new { dateiname = "zeilen.csv", inhalt = Convert.ToBase64String(Encoding.UTF8.GetBytes(datei)) });
        Assert.Equal((4, 3, 4), (v["zeilen"]!.AsArray().Count, v["mitFehlern"]!.GetValue<int>(), v["dateizeilenMitFehlern"]!.GetValue<int>()));
        Assert.Equal([1, 1, 1, 0], v["zeilen"]!.AsArray().Select(z => z!["meldungen"]!.AsArray().Count));
        Assert.StartsWith("Die Zeilen 2 und 3 ", v["zeilen"]![0]!["meldungen"]![0]!.ToString(), StringComparison.Ordinal);
        Assert.Equal(("", 45m), (T(v["zeilen"]![1]!, "basis"), v["zeilen"]![3]!["mindestpreis"]!.GetValue<decimal>()));
    }

    [DatenbankFact]
    public async Task Einlesen_markiert_mehrdeutige_Zahlen_merkt_die_Spalten_und_legt_das_Original_ab()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        var kunde = await KundeAsync();
        const string E = L + "/einlesen";
        const string text = "Werkstoff;Sorte;Dicke von;Dicke bis;Ab Menge;Preis;Einheit\nPE1000;REIN;20;30;0;6,80;kg\nPE1000;REIN;20;30;1.250;6,20;kg\nPE1000;REIN;40;50;0;7,10;kg\nXX99;;10;20;0;5;kg\n";
        var v = await Post(vertrieb, E + "/vorschau", Datei(text, kunde: kunde));
        Assert.Equal((3, 2, 1), (v["zeilen"]!.AsArray().Count, v["mitFehlern"]!.GetValue<int>(), v["anzahlMehrdeutig"]!.GetValue<int>()));
        Assert.Contains("1.250 oder 1,25", v["mehrdeutig"]![0]!.ToString(), StringComparison.Ordinal);
        Assert.Contains("XX99", v["zeilen"]![2]!["meldungen"]!.ToString(), StringComparison.Ordinal);
        await Post(vertrieb, E, Datei(text, kunde: kunde), HttpStatusCode.BadRequest);
        await Post(vertrieb, E, Datei(text, "Tausenderpunkt", kunde), HttpStatusCode.BadRequest);
        var neu = await Post(vertrieb, E, Datei(text, "Tausenderpunkt", kunde, auslassen: true), HttpStatusCode.Created);
        Assert.Equal((2, 1, ""), (neu["zeilen"]!.GetValue<int>(), neu["ausgelassen"]!.GetValue<int>(), T(neu, "hinweis")));
        var liste = await Get(vertrieb, $"{L}/nummer/{neu["nummer"]}");
        Assert.Equal(("Entwurf", kunde, 1250m), (T(liste, "stand"), T(liste, "kunde"), liste["zeilen"]![0]!["staffel"]![1]!["abMenge"]!.GetValue<decimal>()));
        var dokument = Assert.Single((await Get(vertrieb, $"/api/dms/dokumente?modul=preise&objektart=Preisliste&schluessel={neu["nummer"]}"))["dokumente"]!.AsArray())!;
        Assert.Equal("preise.csv", T(dokument, "dateiname"));

        // Eigene Zuordnung wird gemerkt und beim nächsten Mal vorgeschlagen; ein offener Entwurf verhindert eine zweite neue Version.
        const string fremd = "Nr;Was;VK\n30000001;Platte;6,40\n";
        Assert.NotEqual("", T(await Post(vertrieb, E + "/vorschau", Datei(fremd)), "fehler"));
        string[] spalten = ["Artikel", "Ignorieren", "Preis"];
        await Post(vertrieb, E, Datei(fremd, nummer: T(neu, "nummer"), spalten: spalten), HttpStatusCode.Conflict);
        await Post(vertrieb, E, Datei(fremd, kunde: kunde, spalten: spalten, name: "böse.exe"), HttpStatusCode.Created);
        var zweite = await Post(vertrieb, E + "/vorschau", Datei("Nr;Was;VK\n30000001;Platte;6,45\n"));
        Assert.Equal((true, "", 0), (zweite["gemerkt"]!.GetValue<bool>(), T(zweite, "fehler"), zweite["mitFehlern"]!.GetValue<int>()));
        Assert.Contains("keine Einheit", zweite["hinweise"]!.ToString(), StringComparison.Ordinal);

        // Neue Version aus einer Datei: Kunde und Nummer bleiben, die Zeilen kommen ganz aus der Datei.
        using var admin = db.Client();
        await Post(admin, $"{L}/{liste["id"]}/freigeben", new { version = V(liste) });
        var v2 = await Post(vertrieb, E, Datei(fremd, nummer: T(neu, "nummer"), kunde: "100001"), HttpStatusCode.Created);
        var geladen = await Get(vertrieb, $"{L}/nummer/{v2["nummer"]}?version=2");
        Assert.Equal((T(neu, "nummer"), kunde, 1), (T(v2, "nummer"), T(geladen, "kunde"), geladen["zeilen"]!.AsArray().Count));
    }

    /// <summary>Aufgabe ab der Vorwarnzeit, auch nach dem Ende; an den Betreuer; erledigt, sobald eine Version länger gilt. Der Text nennt keinen Preis.</summary>
    [DatenbankFact]
    public async Task Ablaufende_Blaetter_ergeben_genau_eine_Aufgabe_bis_zur_neuen_Version()
    {
        using var admin = db.Client();
        var kunde = await KundeAsync();
        async Task<List<Aufgabensoll>> Soll(params string[] nummern)
        {
            await using var scope = db.Factory.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<MandantKontext>().Setze("900");
            return [.. await scope.ServiceProvider.GetServices<IAufgabenquelle>().Single(q => q.Automatik == "preise.ablauf.erinnern").SollAsync(nummern)];
        }
        // Vorgabe 30 Tage, der Tag selbst zählt mit.
        var faellig = await ListeAsync(admin, kunde, Heute.AddDays(-30), Heute.AddDays(30), true, Gruppe(20, 30, 4711.25m));
        var spaeter = await ListeAsync(admin, kunde, Heute.AddDays(-30), Heute.AddDays(31), true, Gruppe(20, 30, 5m));
        var vorbei = await ListeAsync(admin, kunde, Heute.AddDays(-30), Heute.AddDays(-1), true, Gruppe(20, 30, 5m));
        var entwurf = await ListeAsync(admin, kunde, Heute, Heute, false, Gruppe(20, 30, 5m));
        string[] alle = [.. new[] { faellig, spaeter, vorbei, entwurf }.Select(l => T(l, "nummer"))];
        var soll = await Soll(alle);
        Assert.Equal([T(faellig, "nummer"), T(vorbei, "nummer")], soll.Select(s => s.Schluessel).Order(StringComparer.Ordinal));
        Assert.All(soll, s => { Assert.Contains(kunde, s.Text, StringComparison.Ordinal); Assert.DoesNotContain("4711", s.Text, StringComparison.Ordinal); });
        Assert.Equal(Heute.AddDays(30), soll.Single(s => s.Schluessel == T(faellig, "nummer")).FristTag);

        var v2 = await Post(admin, $"{L}/{faellig["id"]}/version", new { version = V(faellig) }, HttpStatusCode.Created);
        Assert.Equal(2, (await Soll(alle)).Count);
        v2["gueltigBis"] = null;
        v2 = await Lies(await admin.PutAsJsonAsync(new Uri($"{L}/{v2["id"]}", UriKind.Relative), v2), HttpStatusCode.OK);
        await Post(admin, $"{L}/{v2["id"]}/freigeben", new { version = V(v2) });
        await Post(admin, $"{L}/{vorbei["id"]}/zurueckziehen", new { version = V(vorbei), grund = "Kunde weg" });
        Assert.Empty(await Soll(alle));

        var e = await Get(admin, "/api/preise/einstellung");
        Assert.Equal(30, e["vorwarnzeitTage"]!.GetValue<int>());
        e["vorwarnzeitTage"] = 31;
        e = await Lies(await admin.PutAsJsonAsync(new Uri("/api/preise/einstellung", UriKind.Relative), e), HttpStatusCode.OK);
        Assert.Equal([T(spaeter, "nummer")], (await Soll(alle)).Select(s => s.Schluessel));
        (e["vorwarnzeitTage"], e["version"]) = (0, V(e));
        await Lies(await admin.PutAsJsonAsync(new Uri("/api/preise/einstellung", UriKind.Relative), e), HttpStatusCode.BadRequest);
        e["vorwarnzeitTage"] = 30;
        await Lies(await admin.PutAsJsonAsync(new Uri("/api/preise/einstellung", UriKind.Relative), e), HttpStatusCode.OK);
        Assert.Equal(["Gueltig", "Gueltig"], (await Get(admin, $"/api/preise/kunden/{kunde}"))["listen"]!.AsArray().Select(l => T(l, "stand")));
    }

    [DatenbankFact]
    public async Task Migration_von_Version_2026_12_23_behaelt_alle_Daten()
    {
        var eigen = new DatenbankFixture();
        await eigen.InitializeAsync();
        try
        {
            var typ = typeof(TwErp.Preise.PreiseModule).Assembly.GetType("TwErp.Preise.Persistenz.PreiseDbContext", throwOnError: true)!;
            await using var scope = eigen.Factory.Services.CreateAsyncScope();
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261223083407_ZuschnittUndRegeln");
            Assert.Equal(0, await eigen.ZaehleAsync("select count(*) from information_schema.tables where table_schema = '{p}preise' and table_name in ('vereinbarung', 'sammellauf', 'einlesezuordnung')"));
            await eigen.AusfuehrenAsync("""
                insert into {p}preise.einstellung (id, mandant_nummer, abgelaufenes_kundenblatt, freigabe_durch_andere, basisvorgabe, rundung, mindermenge, geaendert_am, version)
                values (gen_random_uuid(), '900', 'Weitergelten', false, 'M2', 'FuenfCent', 'Auffuellen', now(), 3)
                """);
            var vorher = (await eigen.ZaehleAsync("select count(*) from {p}preise.preisliste"), await eigen.ZaehleAsync("select count(*) from {p}preise.preiszeile"), await eigen.ZaehleAsync("select count(*) from {p}preise.regel"));
            await wanderer.MigrateAsync();
            Assert.Equal(vorher, (await eigen.ZaehleAsync("select count(*) from {p}preise.preisliste"), await eigen.ZaehleAsync("select count(*) from {p}preise.preiszeile"), await eigen.ZaehleAsync("select count(*) from {p}preise.regel")));
            using var admin = eigen.Client();
            var e = await Get(admin, "/api/preise/einstellung");
            Assert.Equal(("Weitergelten", "M2", "FuenfCent", 30, 3), (T(e, "abgelaufenesKundenblatt"), T(e, "basisvorgabe"), T(e, "rundung"), e["vorwarnzeitTage"]!.GetValue<int>(), V(e)));
            Assert.Equal((6.50m, "KundePreisgruppe"), await PreisAsync(admin, "100001"));
            await Post(admin, Vb, Vereinbarung("100001", "30000001", 6.47m), HttpStatusCode.Created);
            // Die Rundungsstufe 0,05 € ändert den vereinbarten Preis nicht.
            Assert.Equal((6.47m, "Vereinbarung"), await PreisAsync(admin, "100001"));
        }
        finally
        {
            await eigen.DisposeAsync();
        }
    }

    /// <summary>Konzept Abschnitt 11: 200 Blätter mit 50.000 Zeilen, dazu 20.000 Vereinbarungen. Preisauskunft unter 50 ms im Median; die Preisrunde über alles in einem Zug.</summary>
    [DatenbankFact]
    public async Task Volle_Listen_Auskunft_und_Preisrunde()
    {
        var kunde = await KundeAsync();
        await db.AusfuehrenAsync("""
            insert into {p}preise.preisliste (id, mandant_nummer, nummer, versionsnummer, bezeichnung, preisart, kunde, waehrung, gueltig_ab, status, erstellt_von, geaendert_von, erstellt_am, geaendert_am, version)
            select gen_random_uuid(), '900', (700000 + i)::text, 1, 'Last', 'Verkauf', case when i % 4 = 0 then 'KUNDE' else (800000 + i)::text end, 'EUR', '2026-01-01', 'Freigegeben', 'Test', 'Test', now(), now(), 1 from generate_series(1, 200) i;
            insert into {p}preise.preiszeile (id, liste_id, nr, werkstoff, sorte, form, dicke_von, dicke_bis, basis, preismenge, staffel)
            select gen_random_uuid(), l.id, z, 'PE1000', 'REIN', 'Platte', z, z, 'KG', 1, '[{"abMenge":0,"preis":5.5},{"abMenge":100,"preis":5}]' from {p}preise.preisliste l, generate_series(1, 250) z where l.bezeichnung = 'Last';
            insert into {p}preise.vereinbarung (id, mandant_nummer, nummer, kunde, kundenname, artikel, waehrung, basis, preismenge, staffel, gueltig_ab, beleg, zurueckgezogen, erstellt_von, erstellt_am, geaendert_am, version)
            select gen_random_uuid(), '900', 'L-' || i, case when i % 200 = 0 then 'KUNDE' else (800000 + i % 200)::text end, 'Last', case when i % 2 = 0 then '30000001' else (60000000 + i)::text end, 'EUR', 'KG', 1, '[{"abMenge":0,"preis":5.25}]',
                '2026-01-01'::date + (i / 200), 'Last', false, 'Test', now(), now(), 1 from generate_series(1, 20000) i;
            """.Replace("KUNDE", kunde, StringComparison.Ordinal));
        try
        {
            using var c = db.Client();
            c.Timeout = TimeSpan.FromMinutes(10); // Der Vergleich unten soll entscheiden, nicht die Vorgabe von 100 s.
            var frage = new { artikel = "30000001", kunde, menge = 1m, einheit = "KG" };
            Assert.Equal((5.25m, "Vereinbarung"), await PreisAsync(c, kunde));
            await PreiseDatenbankTests.PruefeAuskunftAsync(db, c, ausgabe, frage);

            // Zweimal mit 20 Listen: Der erste Lauf übersetzt die Abfragen. Danach zeigt der Vergleich je Liste, ob der Aufwand schneller wächst als die Zahl der Listen;
            // eine feste Grenze in Sekunden hinge vom Rechner und seiner Nebenlast ab.
            await RundeAsync(20);
            var klein = await RundeAsync(20);
            var gross = await RundeAsync(200);
            Assert.True(gross.Befehle <= 80, $"{gross.Befehle} Befehle für 200 Listen");
            Assert.True(gross.JeListe < 2 * klein.JeListe, $"Je Liste {gross.JeListe:0.0} ms bei 200 Listen, {klein.JeListe:0.0} ms bei 20");

            async Task<(int Befehle, double JeListe)> RundeAsync(int listen)
            {
                var auftrag = new { listen = Enumerable.Range(1, listen).Select(i => new { nummer = $"{700000 + i}", version = 1 }), art = "Prozent", wert = 4m, gueltigAb = Heute.AddDays(5) };
                JsonNode vorschau = new JsonArray();
                JsonNode lauf = new JsonObject();
                var uhr = Stopwatch.StartNew();
                var lesen = await Abfragemesser.ZaehlenAsync(db, c, async x => vorschau = await Post(x, S + "/vorschau", auftrag));
                var gelesen = uhr.ElapsedMilliseconds;
                var schreiben = await Abfragemesser.ZaehlenAsync(db, c, async x => lauf = await Post(x, S, auftrag, HttpStatusCode.Created));
                var geschrieben = uhr.ElapsedMilliseconds;
                var loeschen = await Abfragemesser.ZaehlenAsync(db, c, x => Post(x, $"{S}/{lauf["id"]}/zuruecknehmen", new { version = V(lauf) }));
                ausgabe.WriteLine($"{listen} Listen: Vorschau {gelesen} ms ({lesen} Befehle), Entwürfe {geschrieben - gelesen} ms ({schreiben}), zurücknehmen {uhr.ElapsedMilliseconds - geschrieben} ms ({loeschen})");
                Assert.Equal((listen, 0, listen), (vorschau.AsArray().Count, vorschau.AsArray().Count(l => l!["hindernis"] is not null), lauf["offen"]!.GetValue<int>()));
                return (lesen + schreiben + loeschen, uhr.Elapsed.TotalMilliseconds / listen);
            }
        }
        finally
        {
            await db.AusfuehrenAsync("delete from {p}preise.preisliste where bezeichnung = 'Last'; delete from {p}preise.vereinbarung where beleg = 'Last'");
        }
    }
}
