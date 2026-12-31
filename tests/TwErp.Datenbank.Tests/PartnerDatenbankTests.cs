using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Partner.Contracts;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Geschäftspartner gegen PostgreSQL: ein Satz mit mehreren Rollen, Nummernvergabe und Teile bei gleichzeitigen Zugriffen, Dublettenhinweis,
/// Suche, Rechte und Feldrechte je Rolle, Sperren, Vorgaben samt Rezyklatprüfung, Anonymisieren und Mandantentrennung.
/// </summary>
public sealed class PartnerDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string P = "/api/partner";

    private static readonly string[] TechnikEinkauf = ["Technik", "Einkauf"];
    private static readonly string[] Angebot = ["Angebot"];
    private static readonly string[] Spediteur = ["Spediteur"];
    private static readonly string[] Lieferant = ["Lieferant"];

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        if (text.Length == 0)
        {
            return default;
        }
        using var dokument = JsonDocument.Parse(text);
        return dokument.RootElement.Clone();
    }

    private static async Task<JsonElement> Get(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.GetAsync(U(pfad)), erwartet);

    private static async Task<JsonElement> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PostAsJsonAsync(U(pfad), inhalt), erwartet);

    private static async Task<JsonElement> Put(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PutAsJsonAsync(U(pfad), inhalt), erwartet);

    private static async Task<JsonElement> Neu(HttpClient c, object inhalt) => await Post(c, P, inhalt, HttpStatusCode.Created);

    private static string S(JsonElement e, string feld) => e.GetProperty(feld).GetString()!;

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static int V(JsonElement e) => e.GetProperty("version").GetInt32();

    private static string Fehler(JsonElement problem, string feld) => problem.GetProperty("errors").GetProperty(feld)[0].GetString()!;

    private static async Task<JsonElement> Nummer(HttpClient c, string nummer) => await Get(c, $"{P}/nummer/{nummer}");

    private static async Task<List<string>> Suche(HttpClient c, string suche, string mehr = "") =>
        [.. (await Get(c, $"{P}?groesse=200&suche={Uri.EscapeDataString(suche)}{mehr}")).Zeilen().Select(z => S(z, "nummer"))];

    /// <summary>Eingabe zum gelesenen Partner, wie die Oberfläche sie zurückschickt.</summary>
    private static JsonObject Eingabe(JsonElement partner) => JsonNode.Parse(partner.GetRawText())!.AsObject();

    private HttpClient Vertrieb(string? mandant = null) => db.Factory.Als(Systemrollen.Vertrieb, mandant);

    [DatenbankFact]
    public async Task Interessent_braucht_nur_den_Namen_und_wird_ohne_Neuerfassung_zum_Kunden()
    {
        using var vertrieb = Vertrieb();
        var p = await Neu(vertrieb, new { name = "Beispiel Neukunde GmbH" });

        Assert.Matches("^1[0-9]{5}$", S(p, "nummer"));
        Assert.Equal(("Beispiel Neukunde", "DE", "de", "EUR", "Inland"), (S(p, "kurzname"), S(p, "land"), S(p, "spracheWirksam"), S(p, "waehrung"), S(p, "steuerfallWirksam")));
        var kunde = Assert.Single(p.GetProperty("rollen").EnumerateArray());
        Assert.Equal(("Kunde", "Interessent", "N30", "EXW"), (S(kunde, "rolle"), S(kunde, "status"), S(kunde, "zahlungsbedingung"), S(kunde, "lieferbedingung")));
        // Bedingungen und Steuerfall sind vorbelegt: Offen bleibt nur die Adresse.
        Assert.Single(kunde.GetProperty("fehlt").EnumerateArray());
        var id = Id(p);
        Assert.Contains("Rechnungsadresse", Fehler(await Post(vertrieb, $"{P}/{id}/rollen/Kunde/aktivieren", new { version = 1 }, HttpStatusCode.BadRequest), "rollen"), StringComparison.Ordinal);

        p = await Post(vertrieb, $"{P}/{id}/adressen", new { art = "Haupt", strasse = "Musterweg 1", ort = "00001 Musterstadt" });
        Assert.Equal(("00001", "Musterstadt"), (S(p.GetProperty("adressen")[0], "plz"), S(p.GetProperty("adressen")[0], "ort")));
        p = await Post(vertrieb, $"{P}/{id}/rollen/Kunde/aktivieren", new { version = 1 });
        Assert.Equal("Aktiv", S(p.GetProperty("rollen")[0], "status"));

        // Dieselbe Firma liefert auch: eine zweite Rolle am selben Satz, dieselbe Nummer.
        var eingabe = Eingabe(p);
        eingabe["rollen"]!.AsArray().Add(new JsonObject { ["rolle"] = "Lieferant", ["regelLieferzeitTage"] = 4 });
        var danach = await Put(vertrieb, $"{P}/{id}", eingabe);
        Assert.Equal(S(p, "nummer"), S(danach, "nummer"));
        Assert.Equal(["Kunde Aktiv", "Lieferant Angefragt"], danach.GetProperty("rollen").EnumerateArray().Select(r => $"{S(r, "rolle")} {S(r, "status")}"));
        Assert.Contains(S(p, "nummer"), await Suche(vertrieb, "neukunde", "&rolle=Lieferant&status=Angefragt"));
        Assert.DoesNotContain(S(p, "nummer"), await Suche(vertrieb, "neukunde", "&rolle=Lieferant&status=Aktiv"));

        // Eine aktive Rolle verschwindet nicht einfach.
        var ohneKunde = Eingabe(danach);
        ohneKunde["rollen"]!.AsArray().RemoveAt(0);
        Assert.Contains("aktiv", Fehler(await Put(vertrieb, $"{P}/{id}", ohneKunde, HttpStatusCode.BadRequest), "rollen"), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Drei_Angaben_aus_dem_Telefonat_landen_an_der_richtigen_Stelle()
    {
        using var vertrieb = Vertrieb();
        var mitPerson = await Neu(vertrieb, new { name = "Muster Anruf GmbH", ansprechpartner = "Jo Beispiel", telefon = "+49 000 555-1" });
        Assert.Equal(JsonValueKind.Null, mitPerson.GetProperty("telefon").ValueKind);
        Assert.Equal("+49 000 555-1", S(mitPerson.GetProperty("ansprechpartner")[0], "telefon"));

        var ohnePerson = await Neu(vertrieb, new { name = "Muster Zentrale GmbH", ort = "00009 Demoheim", telefon = "+49 000 666-0" });
        Assert.Equal("+49 000 666-0", S(ohnePerson, "telefon"));
        Assert.Empty(ohnePerson.GetProperty("ansprechpartner").EnumerateArray());
        Assert.Equal(("Haupt", "00009", true), (S(ohnePerson.GetProperty("adressen")[0], "art"), S(ohnePerson.GetProperty("adressen")[0], "plz"), ohnePerson.GetProperty("adressen")[0].GetProperty("vorgabe").GetBoolean()));

        var falsch = await Post(vertrieb, P, new { name = " ", telefon = "abc", eMail = "x", land = "XX" }, HttpStatusCode.BadRequest);
        Assert.Equal(["eMail", "land", "name", "telefon"], falsch.GetProperty("errors").EnumerateObject().Select(f => f.Name).Order(StringComparer.Ordinal));
    }

    [DatenbankFact]
    public async Task Gleichzeitig_angelegte_Partner_bekommen_verschiedene_Nummern_im_Bereich()
    {
        await db.MandantAnlegenAsync("921");
        using var admin = db.Client("921");
        var alle = await Task.WhenAll(Enumerable.Range(1, 12).Select(i => Neu(admin, new { name = $"Muster Parallel {i}" })));

        Assert.Equal(Enumerable.Range(100000, 12).Select(n => $"{n}"), alle.Select(p => S(p, "nummer")).Order(StringComparer.Ordinal));
        // Mandant ohne Katalog: nichts vorbelegt, die Liste nennt es.
        Assert.Equal(3, alle[0].GetProperty("rollen")[0].GetProperty("fehlt").GetArrayLength());
    }

    [DatenbankFact]
    public async Task Veraltete_Version_wird_abgelehnt_und_die_Nummer_bleibt()
    {
        using var vertrieb = Vertrieb();
        var p = await Neu(vertrieb, new { name = "Muster Konflikt GmbH" });
        var eingabe = Eingabe(p);
        eingabe["name"] = "Muster Konflikt Neu GmbH";
        eingabe["nummer"] = "999999";
        var gesichert = await Put(vertrieb, $"{P}/{Id(p)}", eingabe);
        Assert.Equal((S(p, "nummer"), 2, "Muster Konflikt Neu GmbH"), (S(gesichert, "nummer"), V(gesichert), S(gesichert, "name")));

        var konflikt = await Put(vertrieb, $"{P}/{Id(p)}", eingabe, HttpStatusCode.Conflict);
        Assert.Equal(2, konflikt.GetProperty("aktuelleVersion").GetInt32());

        // Zwei Sicherungen derselben Version zugleich: genau eine gewinnt.
        eingabe["version"] = 2;
        var beide = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => vertrieb.PutAsJsonAsync(U($"{P}/{Id(p)}"), eingabe)));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], beide.Select(b => b.StatusCode).Order());
    }

    [DatenbankFact]
    public async Task Gleiche_UStIdNr_verlangt_einen_Grund_und_falsche_Pruefziffer_faellt_auf()
    {
        using var vertrieb = Vertrieb();
        Assert.Contains("Prüfziffer", Fehler(await Post(vertrieb, P, new { name = "Muster Ust", ustIdNr = "DE123456789" }, HttpStatusCode.BadRequest), "ustIdNr"), StringComparison.Ordinal);

        Assert.Contains("100001", Fehler(await Post(vertrieb, P, new { name = "Muster Zweitwerk", ustIdNr = "de 000 000 100" }, HttpStatusCode.BadRequest), "dublettengrund"), StringComparison.Ordinal);
        var p = await Neu(vertrieb, new { name = "Muster Zweitwerk", ustIdNr = "DE000000100", dublettengrund = "Eigenes Werk mit eigener Buchhaltung" });
        // Wer den Satz danach ändert, wird nicht noch einmal gefragt.
        var eingabe = Eingabe(p);
        eingabe["bemerkung"] = "geändert";
        await Put(vertrieb, $"{P}/{Id(p)}", eingabe);

        // Buchungsnummern sind je Mandant eindeutig.
        eingabe["version"] = 2;
        eingabe["debitorennummer"] = "D10001";
        Assert.Contains("schon", Fehler(await Put(vertrieb, $"{P}/{Id(p)}", eingabe, HttpStatusCode.BadRequest), "debitorennummer"), StringComparison.Ordinal);
    }

    private static async Task<List<(string Nummer, string Stufe, string Gruende)>> Hinweis(HttpClient c, object anfrage) =>
        [.. (await Post(c, $"{P}/dubletten", anfrage)).EnumerateArray().Select(t => (S(t, "nummer"), S(t, "stufe"), string.Join("; ", t.GetProperty("gruende").EnumerateArray().Select(g => g.GetString()))))];

    [DatenbankFact]
    public async Task Dublettenhinweis_nennt_Gruende_nur_aus_sichtbaren_Feldern_und_verbietet_nichts()
    {
        using var vertrieb = Vertrieb();
        Assert.Contains(("100005", "Wahrscheinlich", "gleicher Name und Ort"), await Hinweis(vertrieb, new { name = "DEMO VERZINKEREI SUED", ort = "00007 Demoheim" }));
        Assert.Contains(("100001", "Sicher", "gleiche USt-IdNr."), await Hinweis(vertrieb, new { name = "Völlig anders", ustIdNr = "DE000000100" }));
        Assert.Contains(("100002", "Wahrscheinlich", "gleiche E-Mail-Domäne"), await Hinweis(vertrieb, new { name = "Völlig anders", eMail = "neu@kunde2.example.com" }));
        Assert.Contains(("100003", "Wahrscheinlich", "gleiche Telefonnummer"), await Hinweis(vertrieb, new { name = "Völlig anders", telefon = "0049 (000) 10003 1" }));
        Assert.Contains(await Hinweis(vertrieb, new { name = "Beispiel Födertechnik" }), t => t.Nummer == "100003" && t.Gruende == "ähnlicher Name"); // Tippfehler
        Assert.Empty(await Hinweis(vertrieb, new { name = "Völlig anders", ort = "00001 Musterstadt" }));
        Assert.Empty(await Hinweis(vertrieb, new { name = "Ab" }));
        // Der eigene Satz ist beim Ändern kein Treffer.
        Assert.DoesNotContain(await Hinweis(vertrieb, new { name = "Demo Verzinkerei Süd GmbH", ohne = Id(await Nummer(vertrieb, "100005")) }), t => t.Nummer == "100005");

        using var ohneFelder = db.Factory.MitBerechtigungen("partner.stamm.sehen", "partner.stamm.anlegen");
        Assert.Empty(await Hinweis(ohneFelder, new { name = "Völlig anders", ustIdNr = "DE000000100", eMail = "neu@kunde2.example.com", telefon = "+49 000 10003-1" }));

        // Trotz deutlichem Treffer lässt sich anlegen (Konzern mit mehreren Werken).
        await Neu(vertrieb, new { name = "Demo Verzinkerei Süd GmbH", ort = "00007 Demoheim" });

        // Je Mandant abschaltbar (Leitplanke F16).
        await db.MandantAnlegenAsync("922");
        using var admin = db.Client("922");
        await Neu(admin, new { name = "Muster Schalter" });
        Assert.Single(await Hinweis(admin, new { name = "Muster Schalter" }));
        await Put(admin, "/api/system/automatiken/partner.dublette.hinweisen", new { aktiv = false, version = 0 });
        Assert.Empty(await Hinweis(admin, new { name = "Muster Schalter" }));
    }

    [DatenbankFact]
    public async Task Suche_findet_Schreibweisen_und_Kontakte_nur_mit_Feldrecht()
    {
        using var vertrieb = Vertrieb();
        using var werker = db.Factory.Als(Systemrollen.Werker);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        foreach (var suche in new[] { "Fördertechnik", "foerdertechnik beispiel", "100003", "00005 fördertechnik GmbH", "Beispielhausen Beispiel" })
        {
            Assert.Contains("100003", await Suche(werker, suche));
        }
        // Person, Telefon, E-Mail: Vertrieb und AV ja, Werker nein.
        foreach (var suche in new[] { "Kim Muster", "000/10002", "kunde2.example.com" })
        {
            Assert.Contains("100002", await Suche(vertrieb, suche));
            Assert.Contains("100002", await Suche(av, suche));
            Assert.DoesNotContain("100002", await Suche(werker, suche));
        }
        // Auch Personen in beiden Schreibweisen, mit demselben Feldrecht.
        var person = S(await Neu(vertrieb, new { name = "Umlautprobe GmbH", ansprechpartner = "Jörg Größmüller" }), "nummer");
        var umschrift = S(await Neu(vertrieb, new { name = "Umschriftprobe GmbH", ansprechpartner = "Joerg Groessmueller" }), "nummer");
        foreach (var suche in new[] { "Größmüller", "groessmueller", "JOERG" })
        {
            Assert.Equal([person, umschrift], (await Suche(vertrieb, suche)).Order(StringComparer.Ordinal));
            Assert.Empty(await Suche(werker, suche));
        }
        // USt-IdNr. und Buchungsnummer: nur mit Konditionen.
        foreach (var suche in new[] { "DE000000206", "d10002" })
        {
            Assert.Equal(["100002"], await Suche(vertrieb, suche));
            Assert.Empty(await Suche(av, suche));
        }
        // Ohne Zentrale steht in der Liste die Nummer des ersten Ansprechpartners.
        Assert.Equal("+49 000 10002-0", S((await Get(vertrieb, $"{P}?nummern=100002")).Zeilen().Single(), "telefon"));
        // Gesperrter Stammsatz nur auf Wunsch oder mit seiner Nummer („Zuletzt bearbeitet“).
        Assert.DoesNotContain("100008", await Suche(vertrieb, "Demokunde"));
        Assert.Contains("100008", await Suche(vertrieb, "Demokunde", "&gesperrte=true"));
        Assert.Equal(["100008"], await Suche(vertrieb, "", "&nummern=100008"));
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from pg_indexes where case when schemaname = '{p}partner' and tablename = 'partner' then indexdef like '%USING gin (suche%gin_trgm_ops)' end"));
    }

    [DatenbankFact]
    public async Task Genaue_Nummer_schlaegt_alles_und_Telefon_bleibt_Vorschlag_gesperrte_mit_Grund()
    {
        using var admin = db.Client();
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var gesperrt = await Neu(admin, new { name = "Zz Gesperrte Suche", ort = "00009 Zielort" });
        var nummer = S(gesperrt, "nummer");
        // Kommt nach dem Namen zuerst, passt aber nur über das Telefon; der dritte trägt die Nummer im Namen.
        var telefon = await Neu(admin, new { name = "Aa Anschluss", telefon = $"+49 000 {nummer}-0" });
        var name = await Neu(admin, new { name = $"Mm Werk {nummer}" });
        await Post(admin, $"{P}/{Id(gesperrt)}/sperren", new { art = "Stammsatzsperre", sperrgrund = "Zahlungsverzug" });

        async Task<List<JsonElement>> Zeilen(HttpClient c, string suche) => [.. (await Get(c, $"{P}?gesperrte=true&groesse=20&rolle=Kunde&suche={suche}")).Zeilen()];
        var zeilen = await Zeilen(admin, nummer);
        Assert.Equal([nummer, S(name, "nummer"), S(telefon, "nummer")], zeilen.Select(z => S(z, "nummer")));
        Assert.Equal([false, false, true], zeilen.Select(z => z.GetProperty("nurVorschlag").GetBoolean()));
        Assert.Equal("Zahlungsverzug", S(zeilen[0], "sperrgrund"));
        // Der Grund ist ein Feldrecht; dass gesperrt ist, sieht jeder.
        var ohneRecht = (await Zeilen(av, nummer))[0];
        Assert.False(ohneRecht.TryGetProperty("sperrgrund", out _));
        Assert.Equal("Stammsatzsperre", ohneRecht.GetProperty("sperren")[0].GetString());

        // Nummernanfang vor Name vor Ort.
        var ort = await Neu(admin, new { name = "Aa Woanders", ort = "00009 Qqstadt" });
        var imNamen = await Neu(admin, new { name = "Zz Qqstadt Werke" });
        Assert.Equal([S(imNamen, "nummer"), S(ort, "nummer")], (await Zeilen(admin, "qqstadt")).Select(z => S(z, "nummer")));
        // Auch in anderer Schreibweise.
        var ortUmlaut = await Neu(admin, new { name = "Aa Anderswo", ort = "00009 Xüßstadt" });
        var nameUmlaut = await Neu(admin, new { name = "Zz Xüßstadt Werke" });
        foreach (var suche in new[] { "xuessstadt", "xüßstadt", "xüssstadt" })
        {
            Assert.Equal([S(nameUmlaut, "nummer"), S(ortUmlaut, "nummer")], (await Zeilen(admin, suche)).Select(z => S(z, "nummer")));
        }
        Assert.StartsWith(nummer[..5], S((await Zeilen(admin, nummer[..5]))[0], "nummer"), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Rechte_und_Feldrechte_je_Rolle()
    {
        using var admin = db.Client();
        var id = Id(await Nummer(admin, "100002"));
        string[] kontakt = ["ansprechpartner", "telefon"];
        string[] konditionen = ["ustIdNr", "debitorennummer", "steuerfallWirksam"];
        foreach (var (rolle, siehtKontakt, siehtKonditionen) in new[]
        {
            (Systemrollen.Administrator, true, true), (Systemrollen.Kalkulator, true, true), (Systemrollen.Vertrieb, true, true),
            (Systemrollen.Arbeitsvorbereitung, true, false), (Systemrollen.Werker, false, false), (Systemrollen.NurLesen, false, false),
        })
        {
            using var c = db.Factory.Als(rolle);
            var p = await Get(c, $"{P}/{id}");
            Assert.Equal("Demokunde 10002 GmbH & Co. KG", S(p, "name"));
            Assert.All(kontakt, f => Assert.True(p.TryGetProperty(f, out _) == siehtKontakt, $"{rolle} {f}"));
            Assert.All(konditionen, f => Assert.True(p.TryGetProperty(f, out _) == siehtKonditionen, $"{rolle} {f}"));
            Assert.Equal(siehtKonditionen, p.GetProperty("rollen")[0].TryGetProperty("zahlungsbedingung", out _));
            // Dass gesperrt ist und welche Vorgaben gelten, sieht jeder; warum gesperrt ist, nicht.
            var sperre = Assert.Single(p.GetProperty("sperren").EnumerateArray());
            Assert.Equal(siehtKonditionen, sperre.TryGetProperty("sperrgrund", out _));
            Assert.Equal(siehtKonditionen, sperre.TryGetProperty("sperrtext", out _));
            Assert.Single(p.GetProperty("vorgaben").EnumerateArray());

            var darfPflegen = rolle is Systemrollen.Administrator or Systemrollen.Vertrieb;
            var nurAdmin = rolle == Systemrollen.Administrator;
            async Task Pruefe(HttpMethod methode, string pfad, bool erlaubt)
            {
                using var anfrage = new HttpRequestMessage(methode, U(pfad)) { Content = methode == HttpMethod.Get ? null : JsonContent.Create(new { version = 99 }) };
                using var antwort = await c.SendAsync(anfrage);
                Assert.True((antwort.StatusCode != HttpStatusCode.Forbidden) == erlaubt, $"{rolle} {methode} {pfad}: {antwort.StatusCode}");
            }
            await Pruefe(HttpMethod.Post, P, darfPflegen);
            await Pruefe(HttpMethod.Put, $"{P}/{id}", darfPflegen);
            await Pruefe(HttpMethod.Post, $"{P}/{id}/adressen", darfPflegen);
            await Pruefe(HttpMethod.Post, $"{P}/{id}/ansprechpartner", darfPflegen);
            await Pruefe(HttpMethod.Post, $"{P}/{id}/vorgaben", darfPflegen);
            await Pruefe(HttpMethod.Post, $"{P}/{id}/sperren", nurAdmin);
            await Pruefe(HttpMethod.Post, $"{P}/bedingungen", nurAdmin);
            await Pruefe(HttpMethod.Delete, $"{P}/{id}?version=99", nurAdmin);
            await Pruefe(HttpMethod.Get, $"{P}/bedingungen", siehtKonditionen);
        }
    }

    [DatenbankFact]
    public async Task Aendern_ohne_Feldrecht_laesst_verborgene_Angaben_stehen()
    {
        using var admin = db.Client();
        var p = await Neu(admin, new { name = "Muster Verborgen GmbH", telefon = "+49 000 777-0", ustIdNr = "ATU12345675", land = "AT", dublettengrund = "Test" });
        using var ohne = db.Factory.MitBerechtigungen("partner.stamm.sehen", "partner.stamm.aendern");
        var eingabe = Eingabe(await Get(ohne, $"{P}/{Id(p)}"));
        Assert.False(eingabe.ContainsKey("telefon"));
        eingabe["bemerkung"] = "nur das";
        eingabe["telefon"] = "+49 1";
        eingabe["ustIdNr"] = null;
        await Put(ohne, $"{P}/{Id(p)}", eingabe);

        var danach = await Get(admin, $"{P}/{Id(p)}");
        Assert.Equal(("nur das", "+49 000 777-0", "ATU12345675", "N30"), (S(danach, "bemerkung"), S(danach, "telefon"), S(danach, "ustIdNr"), S(danach.GetProperty("rollen")[0], "zahlungsbedingung")));
        await Post(ohne, $"{P}/{Id(p)}/ansprechpartner", new { name = "X" }, HttpStatusCode.Forbidden);
    }

    [DatenbankFact]
    public async Task Je_Adressart_genau_eine_Vorgabe_auch_bei_gleichzeitigem_Anlegen()
    {
        using var vertrieb = Vertrieb();
        var id = Id(await Neu(vertrieb, new { name = "Muster Adressen GmbH", ort = "00001 Musterstadt" }));
        await Task.WhenAll(Enumerable.Range(1, 6).Select(i => Post(vertrieb, $"{P}/{id}/adressen", new { art = "Liefer", bezeichnung = $"Werk {i}", ort = "Beispielhausen", vorgabe = true })));

        var adressen = (await Get(vertrieb, $"{P}/{id}")).GetProperty("adressen").EnumerateArray().ToList();
        Assert.Equal(Enumerable.Range(1, 7), adressen.Select(a => a.GetProperty("nummer").GetInt32()).Order());
        var vorgabe = Assert.Single(adressen, a => S(a, "art") == "Liefer" && a.GetProperty("vorgabe").GetBoolean());

        // Nicht mehr verwendet: Die Vorgabe geht auf eine andere über, die Adresse bleibt lesbar.
        var weg = JsonNode.Parse(vorgabe.GetRawText())!.AsObject();
        weg["nichtMehrVerwenden"] = true;
        adressen = [.. (await Put(vertrieb, $"{P}/{id}/adressen/{Id(vorgabe)}", weg)).GetProperty("adressen").EnumerateArray()];
        Assert.Equal(7, adressen.Count);
        Assert.NotEqual(Id(vorgabe), Id(Assert.Single(adressen, a => S(a, "art") == "Liefer" && a.GetProperty("vorgabe").GetBoolean())));

        Assert.Contains("schon eine Hauptadresse", Fehler(await Post(vertrieb, $"{P}/{id}/adressen", new { art = "Haupt", ort = "Anderswo" }, HttpStatusCode.BadRequest), "art"), StringComparison.Ordinal);
        await Put(vertrieb, $"{P}/{id}/adressen/{Id(vorgabe)}", weg, HttpStatusCode.Conflict);
    }

    [DatenbankFact]
    public async Task Ansprechpartner_im_Protokoll_nur_mit_Feldrecht_und_nach_dem_Anonymisieren_nirgends_mehr()
    {
        using var admin = db.Client();
        using var vertrieb = Vertrieb();
        var p = await Neu(vertrieb, new { name = "Muster Datenschutz GmbH", ansprechpartner = "Erste Person" });
        var id = Id(p);
        var person = p.GetProperty("ansprechpartner")[0];
        p = await Put(vertrieb, $"{P}/{id}/ansprechpartner/{Id(person)}", new { name = "Geheimname Musterperson", eMail = "geheim@kunde.example.com", mobil = "+49 000 98765", aufgaben = TechnikEinkauf, vorgabeFuer = Angebot, version = 1 });
        person = p.GetProperty("ansprechpartner")[0];
        Assert.Equal(["Einkauf", "Technik"], person.GetProperty("aufgaben").EnumerateArray().Select(a => a.GetString()));
        // Je Beleg ein Empfänger: die zweite Person übernimmt das Angebot.
        p = await Post(vertrieb, $"{P}/{id}/ansprechpartner", new { name = "Zweite Person", vorgabeFuer = Angebot });
        Assert.Empty(p.GetProperty("ansprechpartner")[0].GetProperty("vorgabeFuer").EnumerateArray());

        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        Assert.Contains("Geheimname", (await Get(vertrieb, $"{P}/{id}/aenderungen")).GetRawText(), StringComparison.Ordinal);
        var verdeckt = await Get(lesen, $"{P}/{id}/aenderungen");
        Assert.DoesNotContain("Geheim", verdeckt.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains(verdeckt.EnumerateArray(), z => S(z, "objektart") == "Ansprechpartner" && z.GetProperty("verborgen").GetInt32() >= 3);

        person = p.GetProperty("ansprechpartner")[0];
        await Post(vertrieb, $"{P}/{id}/ansprechpartner/{Id(person)}/anonymisieren", new { version = V(person) }, HttpStatusCode.Forbidden);
        p = await Post(admin, $"{P}/{id}/ansprechpartner/{Id(person)}/anonymisieren", new { version = V(person) });
        var leer = p.GetProperty("ansprechpartner").EnumerateArray().Single(a => Id(a) == Id(person));
        Assert.Equal(("Anonymisiert", true, 1), (S(leer, "name"), leer.GetProperty("inaktiv").GetBoolean(), leer.GetProperty("nummer").GetInt32()));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}partner\".aenderung where aenderungen::text ilike '%geheim%' or aenderungen::text ilike '%98765%' or aenderungen::text ilike '%Erste Person%'"));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}partner\".ansprechpartner a where a::text ilike '%geheim%' or a::text like '%98765%'"));
        Assert.Contains("anonymisiert", (await Get(admin, $"{P}/{id}/aenderungen")).GetRawText(), StringComparison.Ordinal);
        Assert.Empty(await Suche(vertrieb, "Geheimname"));
        await Put(vertrieb, $"{P}/{id}/ansprechpartner/{Id(person)}", new { name = "Wieder da", version = V(leer) }, HttpStatusCode.Conflict);
    }

    [DatenbankFact]
    public async Task Sperren_wirken_in_der_Auskunft_und_veroeffentlichen_Ereignisse_ohne_Grund()
    {
        using var admin = db.Client();
        var p = await Neu(admin, new { name = "Muster Sperre GmbH" });
        var (id, nummer) = (Id(p), S(p, "nummer"));
        Assert.Contains("Lieferanten", Fehler(await Post(admin, $"{P}/{id}/sperren", new { art = "Bestellsperre", sperrgrund = "Qualitaet" }, HttpStatusCode.BadRequest), "art"), StringComparison.Ordinal);
        Assert.Contains("Text", Fehler(await Post(admin, $"{P}/{id}/sperren", new { art = "Auftragssperre", sperrgrund = "Sonstiges" }, HttpStatusCode.BadRequest), "sperrtext"), StringComparison.Ordinal);

        // Zwei Administratoren zugleich: eine Sperre, einer bekommt 409.
        var beide = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => admin.PostAsJsonAsync(U($"{P}/{id}/sperren"), new { art = "Auftragssperre", sperrgrund = "Zahlungsverzug", sperrtext = "vertraulicher Text" })));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], beide.Select(b => b.StatusCode).Order());

        async Task<string> Befund(Vorhaben vorhaben)
        {
            await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
            return (await scope.ServiceProvider.GetRequiredService<IKundenAuskunft>().PruefeAsync(nummer, vorhaben)).Zulaessigkeit.ToString();
        }
        Assert.Equal(("Warnung", "Gesperrt", "Frei"), (await Befund(Vorhaben.Angebot), await Befund(Vorhaben.Auftrag), await Befund(Vorhaben.Lieferschein)));
        p = await Get(admin, $"{P}/{id}");
        Assert.Equal(["Angebot Warnung", "Auftrag Gesperrt", "Lieferschein Frei"], p.GetProperty("wirkungen").EnumerateArray().Select(w => $"{S(w, "vorhaben")} {S(w, "zulaessigkeit")}"));

        // Befristet abgelaufen: wirkt nicht mehr und steht einer neuen nicht im Weg.
        await Post(admin, $"{P}/{id}/sperren", new { art = "Liefersperre", sperrgrund = "Reklamation", bis = DateOnly.FromDateTime(DateTime.Now) });
        Assert.Equal("Gesperrt", await Befund(Vorhaben.Lieferschein));
        await db.AusfuehrenAsync("update \"{p}partner\".sperre set bis = current_date - 1 where art = 'Liefersperre' and partner_nummer = '" + nummer + "'");
        Assert.Equal("Frei", await Befund(Vorhaben.Lieferschein));
        await Post(admin, $"{P}/{id}/sperren", new { art = "Liefersperre", sperrgrund = "Reklamation" });

        p = await Get(admin, $"{P}/{id}");
        var auftrag = p.GetProperty("sperren").EnumerateArray().Single(s => S(s, "art") == "Auftragssperre");
        Assert.Equal("Der Grund fehlt.", Fehler(await Post(admin, $"{P}/{id}/sperren/{Id(auftrag)}/aufheben", new { version = 1 }, HttpStatusCode.BadRequest), "grund"));
        await Post(admin, $"{P}/{id}/sperren/{Id(auftrag)}/aufheben", new { version = 1, grund = "bezahlt" });
        Assert.Equal("Warnung", await Befund(Vorhaben.Auftrag)); // die Liefersperre bleibt

        Assert.Equal(3, await db.ZaehleAsync("select count(*) from \"{p}partner\".ausgang where art = 'partner.kunde.gesperrt' and daten::text like '%" + nummer + "%'"));
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}partner\".ausgang where art = 'partner.kunde.entsperrt' and daten::text like '%" + nummer + "%'"));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}partner\".ausgang where daten::text like '%vertraulich%'"));
        // Wer Sperrgründe nicht sieht, findet sie auch nicht im Protokoll.
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        Assert.DoesNotContain("vertraulich", (await Get(av, $"{P}/{id}/aenderungen")).GetRawText(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Ersetzter_Stammsatz_fuehrt_die_Auskunft_zum_Nachfolger_und_nie_im_Kreis()
    {
        using var admin = db.Client();
        var a = await Neu(admin, new { name = "Muster Alt GmbH" });
        var b = await Neu(admin, new { name = "Muster Folge GmbH", land = "AT", ustIdNr = "ATU12345675", dublettengrund = "Test", ort = "Musterdorf" });
        await Post(admin, $"{P}/{Id(a)}/sperren", new { art = "Stammsatzsperre", sperrgrund = "Doppelt", ersetztDurch = S(b, "nummer") });
        Assert.Contains("sich selbst", Fehler(await Post(admin, $"{P}/{Id(b)}/sperren", new { art = "Stammsatzsperre", sperrgrund = "Doppelt", ersetztDurch = S(a, "nummer") }, HttpStatusCode.BadRequest), "ersetztDurch"), StringComparison.Ordinal);

        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        var kunden = scope.ServiceProvider.GetRequiredService<IKundenAuskunft>();
        var k = await kunden.LesenAsync(S(a, "nummer"));
        Assert.Equal((S(b, "nummer"), S(a, "nummer"), "EuMitUstIdNr", "Musterdorf"), (k!.Nummer, k.ErsetztFuer, k.Steuerfall, k.Rechnungsadresse!.Ort));
        Assert.Equal(30, k.Zahlungsbedingung!.TageNetto);
        Assert.Equal([S(b, "nummer")], (await kunden.SucheAsync("Muster Folge", 5)).Select(t => t.Nummer));
        Assert.Empty(await kunden.SucheAsync("Muster Alt", 5)); // gesperrt: nicht wählbar

        var lieferanten = scope.ServiceProvider.GetRequiredService<ILieferantenAuskunft>();
        Assert.Null(await lieferanten.LesenAsync("100001"));
        var l = await lieferanten.LesenAsync("100005");
        Assert.Equal(["Verzinken", "Strahlen"], l!.Verfahren);
        Assert.Equal((6, 80m), (l.RegelLieferzeitTage, l.MindestbestellwertEuro));
        Assert.Equal(Zulaessigkeit.Gesperrt, (await lieferanten.PruefeAsync("999999", Vorhaben.Bestellung)).Zulaessigkeit);
        Assert.Equal(["100006"], (await lieferanten.SucheAsync("beispiel", Partnerrolle.Spediteur, 5)).Select(t => t.Nummer));
        Assert.Equal("Werk Süd", (await kunden.LesenAsync("100001"))!.Lieferadresse!.Bezeichnung);
    }

    private sealed class Belege : IPartnerbezug
    {
        public string Modul => "test";

        public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(partnernummern.ToDictionary(n => n, IReadOnlyList<string> (_) => ["2 Testbelege"]));

        public Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => throw new NotSupportedException();
    }

    [DatenbankFact]
    public async Task Loeschen_nur_solange_nichts_auf_den_Partner_verweist()
    {
        using var admin = db.Client();
        Assert.Contains("sperren", S(await Lies(await admin.DeleteAsync(U($"{P}/{Id(await Nummer(admin, "100001"))}")), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        var spediteur = await Neu(admin, new { name = "Muster Fuhrpark", rollen = Spediteur });
        var kunde = await Neu(admin, new { name = "Muster Versandkunde" });
        var eingabe = Eingabe(kunde);
        eingabe["rollen"]![0]!["regelspediteur"] = S(spediteur, "nummer");
        await Put(admin, $"{P}/{Id(kunde)}", eingabe);
        Assert.Contains($"Partner {S(kunde, "nummer")}", S(await Lies(await admin.DeleteAsync(U($"{P}/{Id(spediteur)}")), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        // Belegmodule melden ihre Verwendung über den Erweiterungspunkt im Kern.
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IPartnerbezug, Belege>()));
        using var mitBelegen = host.Als(Systemrollen.Administrator);
        Assert.Contains("2 Testbelege", S(await Lies(await mitBelegen.DeleteAsync(U($"{P}/{Id(kunde)}")), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        await Lies(await admin.DeleteAsync(U($"{P}/{Id(kunde)}?version=1")), HttpStatusCode.Conflict); // veraltet
        await Lies(await admin.DeleteAsync(U($"{P}/{Id(kunde)}?version=2")), HttpStatusCode.NoContent);
        await Lies(await admin.DeleteAsync(U($"{P}/{Id(spediteur)}")), HttpStatusCode.NoContent);
        await Get(admin, $"{P}/{Id(kunde)}", HttpStatusCode.NotFound);
        Assert.Equal(0, await db.ZaehleAsync($"select count(*) from \"{{p}}partner\".rolle where partner_id = '{Id(kunde)}'"));
    }

    [DatenbankFact]
    public async Task Kein_Rezyklat_wirkt_sofort_in_der_Rezyklatpruefung_und_nicht_an_ihr_vorbei()
    {
        using var vertrieb = Vertrieb();
        var chargen = (await Get(vertrieb, "/api/material/chargen?sortierung=-rezyklatAnteilProzent&groesse=200")).Zeilen().ToList();
        static decimal Anteil(JsonElement c) => c.GetProperty("rezyklatAnteilProzent").GetDecimal();
        var (mit, rein) = (chargen[0], chargen.First(c => Anteil(c) == 0m));
        Assert.True(Anteil(mit) > 0m);
        async Task<JsonElement> Pruefe(string kunde, JsonElement charge, string mehr = "") => await Get(vertrieb, $"{P}/rezyklat/pruefung?kunde={kunde}&charge={S(charge, "nummer")}{mehr}");
        static bool Ja(JsonElement befund) => befund.GetProperty("zulaessig").GetBoolean();

        var p = await Neu(vertrieb, new { name = "Muster Regenerat GmbH", ort = "00001 Musterstadt" });
        var (id, nummer) = (Id(p), S(p, "nummer"));
        Assert.True(Ja(await Pruefe(nummer, mit)));

        await Post(vertrieb, $"{P}/{id}/vorgaben", new { art = "Rezyklat", wert = "Gesperrt" });
        var befund = await Pruefe(nummer, mit);
        Assert.False(Ja(befund));
        Assert.Contains($"{nummer} Muster Regenerat", S(befund, "begruendung"), StringComparison.Ordinal);
        Assert.Equal("vom Kunden", S(befund.GetProperty("vorgabe"), "herkunft"));
        Assert.True(Ja(await Pruefe(nummer, rein)));
        Assert.False(Ja(await Get(vertrieb, $"{P}/rezyklat/pruefung?kunde={nummer}&artikel=30000003")));
        Assert.True(Ja(await Get(vertrieb, $"{P}/rezyklat/pruefung?kunde={nummer}&artikel=30000001")));

        // Ausnahme für einen Artikel nur mit Quelle; sie gilt über die Charge auch ohne genannten Artikel und nur für diesen.
        var artikel = S(mit, "artikel");
        Assert.Contains("Quelle", Fehler(await Post(vertrieb, $"{P}/{id}/vorgaben", new { art = "Rezyklat", wert = "Erlaubt", artikel }, HttpStatusCode.BadRequest), "quelle"), StringComparison.Ordinal);
        await Post(vertrieb, $"{P}/{id}/vorgaben", new { art = "Rezyklat", wert = "Erlaubt", artikel, quelle = "Freigabe vom 1.12." });
        Assert.True(Ja(await Pruefe(nummer, mit)));
        Assert.False(Ja(await Pruefe(nummer, chargen.First(c => Anteil(c) > 0m && S(c, "artikel") != artikel))));

        // Nur eine Lieferadresse verlangt es: Ohne Adresse zulässig, aber mit Hinweis.
        befund = await Pruefe("100002", mit);
        Assert.True(Ja(befund));
        Assert.Contains("Lager Nord", S(befund, "hinweis"), StringComparison.Ordinal);
        Assert.False(Ja(await Pruefe("100002", mit, "&lieferadresse=2")));

        // Unbekannte Kunden, Partner ohne Kundenrolle und unbekannte Chargen sind nie zulässig; der ersetzte Satz folgt dem Nachfolger.
        Assert.False(Ja(await Pruefe("999999", rein)));
        Assert.False(Ja(await Pruefe("100005", rein)));
        Assert.False(Ja(await Get(vertrieb, $"{P}/rezyklat/pruefung?kunde={nummer}&charge=gibtesnicht")));
        befund = await Pruefe("100008", mit);
        Assert.Equal(("100001", false), (S(befund, "kunde"), Ja(befund)));

        // Ab morgen gilt noch nicht heute.
        var morgen = await Neu(vertrieb, new { name = "Muster Morgen GmbH" });
        await Post(vertrieb, $"{P}/{Id(morgen)}/vorgaben", new { art = "Rezyklat", wert = "Gesperrt", gueltigAb = DateOnly.FromDateTime(DateTime.Now).AddDays(1) });
        Assert.True(Ja(await Pruefe(S(morgen, "nummer"), mit)));

        using var ohneMaterial = db.Factory.MitBerechtigungen("partner.stamm.sehen");
        Assert.Equal("material.rezyklat.pruefen", S(await Get(ohneMaterial, $"{P}/rezyklat/pruefung?kunde={nummer}&charge=x", HttpStatusCode.Forbidden), "berechtigung"));
        Assert.Equal(2, await db.ZaehleAsync("select count(*) from \"{p}partner\".ausgang where art = 'partner.vorgabe.geaendert' and daten::text like '%" + nummer + "%'"));
    }

    [DatenbankFact]
    public async Task Vorgaben_pflegen_mit_Grund_beim_Entfernen_und_Vorschlag_Chargenpflicht()
    {
        using var vertrieb = Vertrieb();
        var demo = await Nummer(vertrieb, "100001");
        var zeugnis = demo.GetProperty("vorgaben").EnumerateArray().Single(v => S(v, "art") == "Zeugnis");
        Assert.Contains("60000001", S(zeugnis, "vorschlag"), StringComparison.Ordinal);
        Assert.False(zeugnis.GetProperty("automatisch").GetBoolean());

        var p = await Neu(vertrieb, new { name = "Muster Vorgaben GmbH" });
        var id = Id(p);
        // 50000002 ist schon chargenpflichtig: kein Vorschlag.
        p = await Post(vertrieb, $"{P}/{id}/vorgaben", new { art = "Zeugnis", wert = "A31Charge", artikel = "50000002" });
        Assert.Equal(JsonValueKind.Null, p.GetProperty("vorgaben")[0].GetProperty("vorschlag").ValueKind);
        await Post(vertrieb, $"{P}/{id}/vorgaben", new { art = "Zeugnis", wert = "A31Charge", artikel = "50000002" }, HttpStatusCode.BadRequest); // gleicher Beginn
        foreach (var (feld, falsch) in new (string, object)[]
        {
            ("artikel", new { art = "Zeugnis", wert = "A31Charge", artikel = "123" }), ("wert", new { art = "Ueberlieferung", wert = "120" }),
            ("lieferadresse", new { art = "Rezyklat", wert = "Gesperrt", lieferadresse = 7 }), ("art", new { wert = "x" }),
        })
        {
            Assert.NotEmpty(Fehler(await Post(vertrieb, $"{P}/{id}/vorgaben", falsch, HttpStatusCode.BadRequest), feld));
        }

        var v = p.GetProperty("vorgaben")[0];
        p = await Put(vertrieb, $"{P}/{id}/vorgaben/{Id(v)}", new { wert = "A32Charge", version = 1 });
        var neu = p.GetProperty("vorgaben")[0];
        Assert.Equal(("3.2 je Charge", "für Artikel 50000002", S(v, "gueltigAb")), (S(neu, "wertText"), S(neu, "herkunft"), S(neu, "gueltigAb")));
        await Put(vertrieb, $"{P}/{id}/vorgaben/{Id(v)}", new { wert = "A31Charge", version = 1 }, HttpStatusCode.Conflict);

        await Post(vertrieb, $"{P}/{id}/vorgaben/{Id(v)}/entfernen", new { version = 2 }, HttpStatusCode.BadRequest);
        p = await Post(vertrieb, $"{P}/{id}/vorgaben/{Id(v)}/entfernen", new { version = 2, grund = "Kunde verzichtet" });
        Assert.Empty(p.GetProperty("vorgaben").EnumerateArray());
        Assert.Contains("Kunde verzichtet", (await Get(vertrieb, $"{P}/{id}/aenderungen")).GetRawText(), StringComparison.Ordinal);

        var lieferant = await Neu(vertrieb, new { name = "Muster Nurlieferant", rollen = Lieferant });
        Assert.Contains("Kunde", Fehler(await Post(vertrieb, $"{P}/{Id(lieferant)}/vorgaben", new { art = "Rezyklat", wert = "Gesperrt" }, HttpStatusCode.BadRequest), "art"), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Bedingungen_haben_je_Art_eine_Vorgabe_und_verwendete_bleiben()
    {
        await db.MandantAnlegenAsync("923");
        using var admin = db.Client("923");
        var a = await Post(admin, $"{P}/bedingungen", new { art = "Zahlung", schluessel = "n10", bezeichnung = "10 Tage", tageNetto = 10, vorgabe = true });
        Assert.Equal("N10", S(a, "schluessel"));
        await Post(admin, $"{P}/bedingungen", new { art = "Zahlung", schluessel = "N20", bezeichnung = "20 Tage", tageNetto = 20, skontoProzent = 2, skontoTage = 10, vorgabe = true });
        await Post(admin, $"{P}/bedingungen", new { art = "Lieferung", schluessel = "N20", bezeichnung = "Frei Haus", vorgabe = true });
        Assert.Contains("gibt es schon", Fehler(await Post(admin, $"{P}/bedingungen", new { art = "Zahlung", schluessel = "N20", bezeichnung = "x", tageNetto = 1 }, HttpStatusCode.BadRequest), "schluessel"), StringComparison.Ordinal);
        Assert.NotEmpty(Fehler(await Post(admin, $"{P}/bedingungen", new { art = "Zahlung", schluessel = "X", bezeichnung = "x", tageNetto = 10, skontoProzent = 2, skontoTage = 14 }, HttpStatusCode.BadRequest), "skontoTage"));
        var alle = (await Get(admin, $"{P}/bedingungen")).EnumerateArray().ToList();
        Assert.Equal(["Zahlung N20", "Lieferung N20"], alle.Where(b => b.GetProperty("vorgabe").GetBoolean()).Select(b => $"{S(b, "art")} {S(b, "schluessel")}"));

        await Neu(admin, new { name = "Muster Bedingung" });
        var verwendet = (await Get(admin, $"{P}/bedingungen")).EnumerateArray().Single(b => S(b, "schluessel") == "N20" && S(b, "art") == "Zahlung");
        Assert.Equal(1, verwendet.GetProperty("verwendet").GetInt32());
        await Lies(await admin.DeleteAsync(U($"{P}/bedingungen/{Id(verwendet)}")), HttpStatusCode.Conflict);
        await Lies(await admin.DeleteAsync(U($"{P}/bedingungen/{Id(a)}")), HttpStatusCode.NoContent);
        Assert.Equal("Zahlung/N20", S(Assert.Single((await Get(admin, $"{P}/bedingungen/{Id(verwendet)}/aenderungen")).EnumerateArray()), "objektschluessel"));
    }

    [DatenbankFact]
    public async Task Mandanten_sehen_einander_nicht()
    {
        await db.MandantAnlegenAsync("924");
        using var fremd = db.Client("924");
        using var admin = db.Client();
        var id = Id(await Nummer(admin, "100001"));

        Assert.Empty(await Suche(fremd, "", "&gesperrte=true"));
        await Get(fremd, $"{P}/{id}", HttpStatusCode.NotFound);
        await Get(fremd, $"{P}/{id}/aenderungen", HttpStatusCode.NotFound);
        await Post(fremd, $"{P}/{id}/adressen", new { art = "Liefer", ort = "X" }, HttpStatusCode.NotFound);
        await Post(fremd, $"{P}/{id}/sperren", new { art = "Auftragssperre", sperrgrund = "Kreditgrenze" }, HttpStatusCode.NotFound);
        await Post(fremd, $"{P}/{id}/vorgaben", new { art = "Rezyklat", wert = "Gesperrt" }, HttpStatusCode.NotFound);
        await Lies(await fremd.DeleteAsync(U($"{P}/{id}")), HttpStatusCode.NotFound);
        Assert.Empty(await Hinweis(fremd, new { name = "Demokunde 10001", ustIdNr = "DE000000100" }));
        // Dieselbe USt-IdNr. im anderen Mandanten ist keine Dublette.
        await Neu(fremd, new { name = "Muster Fremd", ustIdNr = "DE000000100" });
        Assert.False((await Get(fremd, $"{P}/rezyklat/pruefung?kunde=100001&artikel=30000001")).GetProperty("zulaessig").GetBoolean());
    }

    [DatenbankFact]
    public async Task Dokumente_am_Partner_nur_mit_Konditionen_ablegen_nur_mit_Aenderungsrecht()
    {
        using var vertrieb = Vertrieb();
        const string liste = "/api/dms/dokumente?modul=partner&objektart=Partner&schluessel=100001";
        var datei = new { modul = "partner", objektart = "Partner", schluessel = "100001", dateiname = "rahmenvertrag-demo.pdf", bloecke = new[] { Convert.ToBase64String(Encoding.ASCII.GetBytes("%PDF-1.4\n% Demo\n%%EOF\n")) } };
        await Post(vertrieb, "/api/dms/dokumente", datei, HttpStatusCode.Created);
        Assert.True((await Get(vertrieb, liste)).GetProperty("objekt").GetProperty("darfAblegen").GetBoolean());

        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        Assert.False((await Get(kalkulator, liste)).GetProperty("objekt").GetProperty("darfAblegen").GetBoolean());
        await Post(kalkulator, "/api/dms/dokumente", datei, HttpStatusCode.Forbidden);
        foreach (var rolle in new[] { Systemrollen.Arbeitsvorbereitung, Systemrollen.Werker, Systemrollen.NurLesen })
        {
            using var c = db.Factory.Als(rolle);
            await Get(c, liste, HttpStatusCode.NotFound);
        }
    }

    [DatenbankFact]
    public async Task Demodaten_sind_wiederholbar_und_das_Zuruecksetzen_behaelt_die_Nummern()
    {
        await db.MandantAnlegenAsync("925", demo: true);
        using var admin = db.Client("925");
        await Lies(await admin.PostAsync(U("/api/system/demo/zuruecksetzen"), null), HttpStatusCode.OK);
        var erste = await Suche(admin, "", "&gesperrte=true");
        Assert.Equal(Enumerable.Range(100001, 8).Select(n => $"{n}"), erste.Order(StringComparer.Ordinal));
        Assert.Equal("100009", S(await Neu(admin, new { name = "Muster Danach" }), "nummer"));
        await Lies(await admin.PutAsJsonAsync(U("/api/partner/einstellung"), new { mindestauftragswertEuro = 333, version = 0 }), HttpStatusCode.OK);
        await Lies(await admin.PostAsync(U("/api/system/demo/zuruecksetzen"), null), HttpStatusCode.OK);
        Assert.Equal(erste, await Suche(admin, "", "&gesperrte=true"));
        Assert.Equal(250m, (await Get(admin, "/api/partner/einstellung")).GetProperty("mindestauftragswertEuro").GetDecimal());
    }
}
