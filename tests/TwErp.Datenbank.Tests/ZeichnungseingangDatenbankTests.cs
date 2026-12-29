using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using TwErp.Dms.Persistenz;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Zeichnungen vor dem Anlegen (Paket A5): Eingang nur für den, der hochgeladen hat, Übernahme mit der Teileliste, Zuordnung zu vorhandenen Positionen,
/// Lernen aus der Bestätigung, Aufräumen. Mit echtem Leseprozess und angemeldeten Demobenutzern.
/// </summary>
public sealed class ZeichnungseingangDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string N = "/api/kalkulation/anfragen";
    private const string D = "/api/dms/dokumente";

    private static readonly string[] Kopf = ["JVBERi0="];
    private static readonly string[] Kunde = ["Kunde"];
    private static readonly string[] OhnePersonen = ["kalkulation.kalkulation.sehen", "kalkulation.anfrage.sehen", "kalkulation.anfrage.aendern"];

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private async Task<HttpClient> Angemeldet(string name, string passwort)
    {
        var client = db.Anonym();
        using var antwort = await client.PostAsJsonAsync(U("/api/system/anmeldung"), new { anmeldename = name, passwort });
        Assert.True(antwort.IsSuccessStatusCode, $"{name}: {antwort.StatusCode}");
        return client;
    }

    private Task<HttpClient> Vertrieb() => Angemeldet("demo.vertrieb", "Demo-Vertrieb-900!");

    private Task<HttpClient> Administrator() => Angemeldet("demo.admin", "Demo-Admin-900!");

    /// <summary>Schriftfeld ohne Rahmen; der Zusatz macht den Inhalt jeder Datei einmalig.</summary>
    private static byte[] Pdf(string nummer, string index, string zusatz = "")
    {
        var inhalt = $"BT /F 11 Tf 400 140 Td (Zeichnungsnummer: {nummer}) Tj ET\nBT /F 11 Tf 400 120 Td (Index: {index}) Tj ET\nBT /F 11 Tf 400 100 Td (Benennung: Buchse) Tj ET\nBT /F 11 Tf 400 80 Td (Werkstoff: C45) Tj ET\nBT /F 9 Tf 50 500 Td (Hinweis {zusatz}) Tj ET\n";
        return Encoding.Latin1.GetBytes("%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n3 0 obj\n"
            + "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 842 595] /Contents 4 0 R /Resources << /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> >>\nendobj\n"
            + $"4 0 obj\n<< /Length {inhalt.Length} >>\nstream\n{inhalt}\nendstream\nendobj\ntrailer\n<< /Size 5 /Root 1 0 R >>\n%%EOF\n");
    }

    private static async Task<(Guid Eingang, string Dokument)> Hochladen(HttpClient c, string dateiname, byte[] inhalt)
    {
        var eingang = Guid.NewGuid();
        using var antwort = await c.PostAsJsonAsync(U(D), new { modul = "dms", objektart = "Eingang", schluessel = eingang, dateiname, bloecke = new[] { Convert.ToBase64String(inhalt) } });
        return (eingang, (await Lies(antwort, HttpStatusCode.Created))["id"]!.ToString());
    }

    private static async Task<JsonNode> Auslesen(HttpClient c, string dokument, string? kunde = null, HttpStatusCode erwartet = HttpStatusCode.OK) =>
        await Lies(await c.PostAsJsonAsync(U($"{D}/{dokument}/versionen/1/auslesen"), new { kunde }), erwartet);

    private static async Task<List<string>> AmIndex(HttpClient c, JsonNode position) =>
        [.. (await Lies(await c.GetAsync(U($"{D}?modul=material&objektart=Artikelindex&schluessel={position["artikel"]}/{position["index"]}"))))["dokumente"]!.AsArray().Select(d => $"{d!["dateiname"]} {d["versionen"]!.AsArray().Count}")];

    private Task<long> ImEingang() => db.ZaehleAsync("select count(*) from \"{p}dms\".dokument where objektart = 'Eingang'");

    [DatenbankFact]
    public async Task Eingang_gehoert_dem_der_hochgeladen_hat()
    {
        using var vertrieb = await Vertrieb();
        using var admin = await Administrator();
        var (eingang, dokument) = await Hochladen(vertrieb, "a.pdf", Pdf("EG-1", "A"));

        Assert.Equal("EG-1", (await Auslesen(vertrieb, dokument))["felder"]![0]!["vorschlag"]!["wert"]!.ToString());
        using (var bild = await vertrieb.GetAsync(U($"{D}/{dokument}/versionen/1/seite/1")))
        {
            Assert.Equal((HttpStatusCode.OK, "image/png"), (bild.StatusCode, bild.Content.Headers.ContentType?.MediaType));
        }
        // Auch wer alle Rechte hat, sieht den Eingang eines anderen nicht: weder über das Dokument noch über die Kennung.
        await Auslesen(admin, dokument, erwartet: HttpStatusCode.NotFound);
        await Lies(await admin.GetAsync(U($"{D}/{dokument}/versionen/1/seite/1")), HttpStatusCode.NotFound);
        await Lies(await admin.GetAsync(U($"{D}/{dokument}/versionen/1/inhalt")), HttpStatusCode.NotFound);
        var teil = await Lies(await admin.PostAsJsonAsync(U("/api/material/vorartikel"), new { kunde = "Eingang GmbH", zeichnungsnummer = "EG-1", index = "A", bezeichnung = "Buchse", vorlage = "drehteil" }), HttpStatusCode.Created);
        var ziel = new { modul = "material", objektart = "Artikelindex", schluessel = $"{teil["artikel"]}/A", kunde = "Eingang GmbH" };
        await Lies(await admin.PostAsJsonAsync(U($"/api/dms/eingang/{eingang}/uebernehmen"), ziel), HttpStatusCode.NotFound);
        await Lies(await admin.DeleteAsync(U($"/api/dms/eingang/{eingang}")), HttpStatusCode.NoContent);
        Assert.Equal(1, await ImEingang());

        // Wer nur lesen darf, legt auch im Eingang nichts ab.
        using var lesen = await Angemeldet("demo.lesen", "Demo-Lesen-900-ok!");
        using var verboten = await lesen.PostAsJsonAsync(U(D), new { modul = "dms", objektart = "Eingang", schluessel = Guid.NewGuid(), dateiname = "a.pdf", bloecke = Kopf });
        Assert.Equal(HttpStatusCode.Forbidden, verboten.StatusCode);

        // Übernehmen räumt den Platz; ein zweites Mal findet nichts mehr.
        Assert.Equal("Angelegt", (await Lies(await vertrieb.PostAsJsonAsync(U($"/api/dms/eingang/{eingang}/uebernehmen"), ziel)))["befund"]!.ToString());
        await Lies(await vertrieb.PostAsJsonAsync(U($"/api/dms/eingang/{eingang}/uebernehmen"), ziel), HttpStatusCode.NotFound);
        Assert.Equal(0, await ImEingang());
        Assert.Equal(["a.pdf 1"], await AmIndex(vertrieb, new JsonObject { ["artikel"] = teil["artikel"]!.ToString(), ["index"] = "A" }));
    }

    [DatenbankFact]
    public async Task Anfrage_aus_Dateien_haengt_sie_an_den_Index_und_verdoppelt_nichts()
    {
        using var vertrieb = await Vertrieb();
        var (eins, zwei, modell) = (await Hochladen(vertrieb, "AD-1.pdf", Pdf("AD-1", "B")), await Hochladen(vertrieb, "AD-2.pdf", Pdf("AD-2", "-")), await Hochladen(vertrieb, "AD-1.stp", "ISO-10303-21;\nHEADER;\nENDSEC;\nEND-ISO-10303-21;\n"u8.ToArray()));
        await Auslesen(vertrieb, eins.Dokument, "Dateien GmbH");
        var zeilen = new[] { new { zeichnungsnummer = "AD-1", index = "B", bezeichnung = "Buchse", werkstoff = "C45" }, new { zeichnungsnummer = "AD-2", index = "offen", bezeichnung = "Buchse", werkstoff = "C45" } };
        var fehlt = Guid.NewGuid();
        object[] dateien = [new { eingang = eins.Eingang, zeile = 0, dateiname = "AD-1.pdf" }, new { eingang = modell.Eingang, zeile = 0, dateiname = "AD-1.stp" }, new { eingang = zwei.Eingang, zeile = 1, dateiname = "AD-2.pdf" }, new { eingang = fehlt, zeile = 1, dateiname = "weg.pdf" }];

        // Eine Datei ohne Zeile lehnt der Server ab, bevor etwas entsteht.
        await Lies(await vertrieb.PostAsJsonAsync(U(N), new { kopf = new { kunde = "Dateien GmbH" }, zeilen, dateien = new[] { new { eingang = fehlt, zeile = 2 } } }), HttpStatusCode.BadRequest);

        var r = await Lies(await vertrieb.PostAsJsonAsync(U(N), new { kopf = new { kunde = "Dateien GmbH" }, zeilen, dateien }), HttpStatusCode.Created);
        Assert.Equal((2, 3), ((int)r["angelegt"]!, (int)r["abgelegt"]!));
        // Die fehlende Datei hält nichts auf und wird genannt.
        var offen = Assert.Single(r["nichtAbgelegt"]!.AsArray())!;
        Assert.Equal((fehlt.ToString(), "weg.pdf: Die Datei liegt nicht mehr im Eingang. Bitte am Artikel ablegen."), (offen["eingang"]!.ToString(), offen["text"]!.ToString()));
        var positionen = r["anfrage"]!["positionen"]!.AsArray();
        Assert.Equal(["AD-1.pdf 1", "AD-1.stp 1"], (await AmIndex(vertrieb, positionen[0]!)).Order());
        Assert.Equal(["AD-2.pdf 1"], await AmIndex(vertrieb, positionen[1]!));
        Assert.True(await db.ZaehleAsync("select count(*) from \"{p}dms\".schriftfeldvorlage where kunde = 'DATEIEN GMBH'") >= 3);

        // Dieselbe Zeichnung noch einmal, anders geschrieben, dazu ein neuer Stand der Datei: keine zweite Position, die Dateien finden ihren Artikel.
        var (gleich, neu) = (await Hochladen(vertrieb, "AD-1.pdf", Pdf("AD-1", "B")), await Hochladen(vertrieb, "AD-1.pdf", Pdf("AD-1", "B", "neu")));
        var wieder = await Lies(await vertrieb.PostAsJsonAsync(U($"{N}/{r["anfrage"]!["id"]}/positionen"), new
        {
            zeilen = new[] { new { zeichnungsnummer = "ad 1", index = "b" }, new { zeichnungsnummer = "AD-1", index = "B" } },
            dateien = new[] { new { eingang = gleich.Eingang, zeile = 0 }, new { eingang = neu.Eingang, zeile = 1 } },
        }));
        Assert.Equal((0, 2, 2), ((int)wieder["angelegt"]!, (int)wieder["uebersprungen"]!, (int)wieder["abgelegt"]!));
        Assert.Equal(["AD-1.pdf 2", "AD-1.stp 1"], (await AmIndex(vertrieb, positionen[0]!)).Order());
        // Doppelt in derselben Liste, das Teil ist neu: Die Datei der zweiten Zeile gehört zum Teil der ersten.
        var doppelt = await Hochladen(vertrieb, "AD-3b.pdf", Pdf("AD-3", "A"));
        var dritte = await Lies(await vertrieb.PostAsJsonAsync(U($"{N}/{r["anfrage"]!["id"]}/positionen"), new
        {
            zeilen = new[] { new { zeichnungsnummer = "AD-3", index = "A", bezeichnung = "Buchse" }, new { zeichnungsnummer = "AD-3", index = "A", bezeichnung = "Buchse" } },
            dateien = new[] { new { eingang = doppelt.Eingang, zeile = 1 } },
        }));
        Assert.Equal(["AD-3b.pdf 1"], await AmIndex(vertrieb, dritte["anfrage"]!["positionen"]![2]!));
    }

    [DatenbankFact]
    public async Task Aufraeumen_loescht_nur_was_niemand_uebernommen_hat()
    {
        using var vertrieb = await Vertrieb();
        var inhalt = Pdf("PUTZ-1", "A", Guid.NewGuid().ToString());
        var (uebernommen, _) = await Hochladen(vertrieb, "PUTZ-1.pdf", inhalt);
        // Derselbe Inhalt liegt noch einmal im Eingang; gespeichert ist er nur einmal.
        await Hochladen(vertrieb, "Kopie.pdf", inhalt);
        await Hochladen(vertrieb, "PUTZ-2.pdf", Pdf("PUTZ-2", "A", Guid.NewGuid().ToString()));
        var (verworfen, _) = await Hochladen(vertrieb, "PUTZ-3.pdf", Pdf("PUTZ-3", "A", Guid.NewGuid().ToString()));
        var r = await Lies(await vertrieb.PostAsJsonAsync(U(N), new { kopf = new { kunde = "Putz GmbH" }, zeilen = new[] { new { zeichnungsnummer = "PUTZ-1", index = "A", bezeichnung = "Buchse" } }, dateien = new[] { new { eingang = uebernommen, zeile = 0 } } }), HttpStatusCode.Created);
        const string Dateien = "select count(*) from \"{p}dms\".datei";
        var vorher = await db.ZaehleAsync(Dateien);

        await Lies(await vertrieb.DeleteAsync(U($"/api/dms/eingang/{verworfen}")), HttpStatusCode.NoContent);
        Assert.Equal(vorher - 1, await db.ZaehleAsync(Dateien));

        Assert.Equal(0, await Eingangsputz.LaufAsync(db.Factory.Services, TimeSpan.FromHours(1), NullLogger.Instance));
        Assert.Equal(vorher - 1, await db.ZaehleAsync(Dateien));
        Assert.True(await Eingangsputz.LaufAsync(db.Factory.Services, TimeSpan.Zero, NullLogger.Instance) >= 2);
        Assert.Equal(0, await ImEingang());
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}dms\".datei d where not exists (select 1 from \"{p}dms\".dokumentversion v where v.datei_id = d.id)"));
        Assert.Equal(["PUTZ-1.pdf 1"], await AmIndex(vertrieb, r["anfrage"]!["positionen"]![0]!));
    }

    [DatenbankFact]
    public async Task Viele_Dateien_zugleich_uebernehmen_ohne_Verklemmen()
    {
        using var vertrieb = await Vertrieb();
        var auftraege = await Task.WhenAll(Enumerable.Range(1, 12).Select(async i =>
        {
            var (eingang, _) = await Hochladen(vertrieb, $"VD-{i}.pdf", Pdf($"VD-{i}", "A"));
            return new { kopf = new { kunde = $"Viele {i}" }, zeilen = new[] { new { zeichnungsnummer = $"VD-{i}", index = "A", bezeichnung = "Buchse" } }, dateien = new[] { new { eingang, zeile = 0 } } };
        }));
        var antworten = await Task.WhenAll(auftraege.Select(async a => await Lies(await vertrieb.PostAsJsonAsync(U(N), a), HttpStatusCode.Created)));
        Assert.All(antworten, a => Assert.Equal(1, (int)a["abgelegt"]!));
    }

    private readonly List<Guid> _eigene = [];

    private async Task<string> Ablegen(HttpClient c, string dateiname, byte[] inhalt)
    {
        var (eingang, dokument) = await Hochladen(c, dateiname, inhalt);
        _eigene.Add(eingang);
        return dokument;
    }

    /// <summary>Die Oberfläche verwirft gelesene Mails sofort; andere Tests hier zählen den Eingang.</summary>
    private async Task Verwerfen(HttpClient c)
    {
        foreach (var eingang in _eigene)
        {
            await Lies(await c.DeleteAsync(U($"/api/dms/eingang/{eingang}")), HttpStatusCode.NoContent);
        }
    }

    private const string Grenze = "\r\n--grenze\r\n";

    /// <summary>Mail mit zwei Teilen im Text, einer Zeichnung und einem Logo.</summary>
    private static byte[] Mail(string absender, string betreff, string firma) => Encoding.UTF8.GetBytes(
        $"From: Karla Muster <{absender}>\r\nTo: vertrieb@example.org\r\nSubject: {betreff}\r\nDate: Mon, 07 Dec 2026 09:00:00 +0100\r\nMIME-Version: 1.0\r\nContent-Type: multipart/mixed; boundary=grenze\r\n"
        + Grenze + "Content-Type: text/plain; charset=utf-8\r\n\r\nGuten Tag,\r\n\r\nbitte anbieten:\r\n1. Buchse, Zeichnung ML-100, Index B, Werkstoff C45, 20 Stück\r\n2. Welle, Zeichnung ML-200, Index A, 5 Stück\r\n\r\nMit freundlichen Grüßen\r\nKarla Muster\r\n" + firma
        + Grenze + "Content-Type: application/pdf\r\nContent-Transfer-Encoding: base64\r\nContent-Disposition: attachment; filename=\"ML-100_B.pdf\"\r\n\r\n" + Convert.ToBase64String(Pdf("ML-100", "B"), Base64FormattingOptions.InsertLineBreaks)
        + Grenze + "Content-Type: image/png\r\nContent-Disposition: inline; filename=logo.png\r\nContent-ID: <logo>\r\n\r\nx\r\n--grenze--\r\n");

    private static async Task<JsonNode> LiesText(HttpClient c, object auftrag, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PostAsJsonAsync(U($"{N}/text"), auftrag), erwartet);

    [DatenbankFact]
    public async Task Mail_wird_gelesen_findet_ihren_Kunden_und_gibt_die_Anhaenge_her()
    {
        using var vertrieb = await Vertrieb();
        using var admin = await Administrator();
        var kunde = await Lies(await admin.PostAsJsonAsync(U("/api/partner"), new { name = "Mailkunde Muster GmbH", eMail = "zentrale@mailkunde.example", rollen = Kunde }), HttpStatusCode.Created);
        var dokument = await Ablegen(vertrieb, "Anfrage.eml", Mail("zentrale@mailkunde.example", "Anfrage AF-77", "Mailkunde Muster GmbH"));

        var a = await LiesText(vertrieb, new { dokument = new { dokument, version = 1 }, dateiname = "Anfrage.eml" });
        Assert.Equal(("Gelesen", kunde["kurzname"]!.ToString(), kunde["nummer"]!.ToString(), "Sicher"), (a["stand"]!.ToString(), a["kunden"]![0]!["name"]!.ToString(), a["kunden"]![0]!["partner"]!.ToString(), a["kunden"]![0]!["stufe"]!.ToString()));
        Assert.Equal(("AF-77", "07.12.2026", "Karla Muster"), (a["kopf"]!["kundenreferenz"]![0]!["wert"]!.ToString(), a["kopf"]!["eingang"]![0]!["wert"]!.ToString(), a["kopf"]!["ansprechpartner"]![0]!["wert"]!.ToString()));
        Assert.Equal(["ML-100", "ML-200"], a["positionen"]!.AsArray().Select(p => p!["felder"]!["zeichnungsnummer"]![0]!["wert"]!.ToString()));
        // Die Mailadresse steht nicht in der Antwort, Preise und Kosten ohnehin nicht.
        Assert.DoesNotContain("mailkunde.example", a.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal([false, true], a["anhaenge"]!.AsArray().Select(x => (bool)x!["eingebettet"]!));
        // Gelesen heißt nicht angelegt.
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}kalkulation\".anfrage where kundenreferenz = 'AF-77'"));

        using (var anhang = await vertrieb.GetAsync(U($"{D}/{dokument}/versionen/1/anhang/{a["anhaenge"]![0]!["nummer"]}")))
        {
            Assert.Equal(("application/octet-stream", "nosniff"), (anhang.Content.Headers.ContentType?.MediaType, anhang.Headers.GetValues("X-Content-Type-Options").Single()));
            Assert.Equal(Pdf("ML-100", "B"), await anhang.Content.ReadAsByteArrayAsync());
        }
        await Lies(await vertrieb.GetAsync(U($"{D}/{dokument}/versionen/1/anhang/9")), HttpStatusCode.NotFound);
        // Der Eingang eines anderen bleibt auch auf diesem Weg zu.
        await Lies(await admin.GetAsync(U($"{D}/{dokument}/versionen/1/anhang/{a["anhaenge"]![0]!["nummer"]}")), HttpStatusCode.NotFound);
        Assert.Equal("NichtGefunden", (await LiesText(admin, new { dokument = new { dokument, version = 1 } }))["stand"]!.ToString());

        // Kollegin derselben Firma: wahrscheinlich, nicht sicher. Fremder Absender mit unbekannter Firma: nur ein Name zur Wahl.
        var zweite = await Ablegen(vertrieb, "b.eml", Mail("einkauf@mailkunde.example", "Anfrage 2", "Mailkunde Muster GmbH"));
        Assert.Equal((kunde["kurzname"]!.ToString(), "Wahrscheinlich"), ((await LiesText(vertrieb, new { dokument = new { dokument = zweite, version = 1 } }))["kunden"]![0] is { } k ? (k["name"]!.ToString(), k["stufe"]!.ToString()) : default));
        var dritte = await Ablegen(vertrieb, "c.eml", Mail("x@gmx.de", "Anfrage 3", "Unbekannt Beispiel GmbH"));
        var fremd = (await LiesText(vertrieb, new { dokument = new { dokument = dritte, version = 1 } }))["kunden"]![0]!;
        Assert.Equal(("Unbekannt Beispiel GmbH", null, "Unsicher"), (fremd["name"]!.ToString(), fremd["partner"]?.ToString(), fremd["stufe"]!.ToString()));
        await Verwerfen(vertrieb);
    }

    [DatenbankFact]
    public async Task Kaputte_Mail_und_falscher_Auftrag_geben_eine_Meldung()
    {
        using var vertrieb = await Vertrieb();
        var kaputt = await Ablegen(vertrieb, "kaputt.msg", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[600]]);
        var a = await LiesText(vertrieb, new { dokument = new { dokument = kaputt, version = 1 } });
        Assert.Equal(("Beschaedigt", 0), (a["stand"]!.ToString(), a["positionen"]!.AsArray().Count));
        Assert.NotEmpty(a["meldung"]!.ToString());
        await Verwerfen(vertrieb);
        await LiesText(vertrieb, new { }, HttpStatusCode.BadRequest);
        await LiesText(vertrieb, new { text = new string('x', 300_001) }, HttpStatusCode.BadRequest);
        Assert.Equal("OhneAngaben", (await LiesText(vertrieb, new { text = "Danke, bis morgen." }))["stand"]!.ToString());
        using var lesen = await Angemeldet("demo.lesen", "Demo-Lesen-900-ok!");
        await LiesText(lesen, new { text = "Zeichnung ML-1, 5 Stück" }, HttpStatusCode.Forbidden);
    }

    [DatenbankFact]
    public async Task Ansprechpartner_an_der_Anfrage_nur_mit_Feldrecht()
    {
        using var vertrieb = await Vertrieb();
        var r = await Lies(await vertrieb.PostAsJsonAsync(U(N), new { kopf = new { kunde = "Person GmbH", ansprechpartner = " Karla Muster " } }), HttpStatusCode.Created);
        var a = r["anfrage"]!;
        Assert.Equal("Karla Muster", a["ansprechpartner"]!.ToString());
        // Ohne das Recht an Ansprechpartnern fehlt das Feld; Sichern nimmt den Namen nicht weg und trägt keinen ein.
        using var ohne = db.Factory.MitBerechtigungen(OhnePersonen);
        Assert.Null((await Lies(await ohne.GetAsync(U($"{N}/{a["nummer"]}"))))["ansprechpartner"]);
        Assert.DoesNotContain("Karla", (await Lies(await ohne.GetAsync(U($"{N}/{a["id"]}/aenderungen")))).ToJsonString(), StringComparison.Ordinal);
        await Lies(await ohne.PutAsJsonAsync(U($"{N}/{a["id"]}"), new { version = (int)a["version"]!, kopf = new { kunde = "Person GmbH", bemerkung = "x", ansprechpartner = "Untergeschoben" } }));
        Assert.DoesNotContain("Karla", (await LiesText(ohne, new { text = "Guten Tag,\nZeichnung ML-1, 5 Stück\n\nMit freundlichen Grüßen\nKarla Muster" }))["kopf"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("Karla Muster", (await Lies(await vertrieb.GetAsync(U($"{N}/{a["nummer"]}"))))["ansprechpartner"]!.ToString());
        await Lies(await vertrieb.PostAsJsonAsync(U(N), new { kopf = new { kunde = "Person GmbH", ansprechpartner = new string('x', 101) } }), HttpStatusCode.BadRequest);
    }

    private static readonly double[] Spalten = [40, 80, 190, 240, 400, 500];

    /// <summary>Brief mit Positionstabelle: vom Blatt „keine Zeichnung“ über dieselbe Adresse wie eine Mail zu den Teilen.</summary>
    [DatenbankFact]
    public async Task Anschreiben_als_PDF_ist_keine_Zeichnung_und_liefert_seine_Positionen()
    {
        using var vertrieb = await Vertrieb();
        // Eine verstrichene Frist schlägt das Programm nicht vor: Sie liegt deshalb immer drei Wochen voraus.
        var frist = DateTime.Now.AddDays(21).ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture);
        string[][] zeilen = [["Pos", "Zeichnung", "Index", "Benennung", "Werkstoff", "Menge"], ["1", "BR-100", "A", "Buchse", "C45", "10"], ["2", "BR-200", "B", "Welle", "42CrMo4", "20"], ["", "", "", "Summe", "", "30"]];
        var inhalt = string.Concat(zeilen.SelectMany((z, i) => z.Select((t, s) => $"BT /F 10 Tf {Spalten[s]} {600 - (18 * i)} Td ({t}) Tj ET\n")))
            + $"BT /F 10 Tf 40 700 Td (Sehr geehrte Damen und Herren,) Tj ET\nBT /F 10 Tf 40 680 Td (bitte bieten Sie an, Anfrage-Nr. BR-77, Angebot bis {frist}:) Tj ET\n";
        var brief = Encoding.Latin1.GetBytes("%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n3 0 obj\n"
            + "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> >>\nendobj\n"
            + $"4 0 obj\n<< /Length {inhalt.Length} >>\nstream\n{inhalt}\nendstream\nendobj\ntrailer\n<< /Size 5 /Root 1 0 R >>\n%%EOF\n");
        var dokument = await Ablegen(vertrieb, "Brief.pdf", brief);

        var blatt = await Auslesen(vertrieb, dokument);
        Assert.Equal((true, "OhneAngaben", 0), ((bool)blatt["anschreiben"]!, blatt["stand"]!.ToString(), blatt["felder"]!.AsArray().Count));
        var a = await LiesText(vertrieb, new { dokument = new { dokument, version = 1 }, dateiname = "Brief.pdf" });
        Assert.Equal(("BR-77", frist), (a["kopf"]!["kundenreferenz"]![0]!["wert"]!.ToString(), a["kopf"]!["angebotsfrist"]![0]!["wert"]!.ToString()));
        Assert.Equal(["BR-100 A 10", "BR-200 B 20"], a["positionen"]!.AsArray().Select(p => string.Join(' ', p!["felder"]!["zeichnungsnummer"]![0]!["wert"], p["felder"]!["index"]![0]!["wert"], p["felder"]!["menge"]![0]!["wert"])));
        Assert.StartsWith("Brief.pdf, Seite 1, Zeile ", a["positionen"]![1]!["felder"]!["menge"]![0]!["quelle"]!.ToString(), StringComparison.Ordinal);
        // Eine Zeichnung geht nicht als Schreiben durch: kein Kopf, keine erfundenen Teile.
        var zeichnung = await Ablegen(vertrieb, "BR-300.pdf", Pdf("BR-300", "A"));
        Assert.False((bool)(await Auslesen(vertrieb, zeichnung))["anschreiben"]!);
        await Verwerfen(vertrieb);
    }
}
