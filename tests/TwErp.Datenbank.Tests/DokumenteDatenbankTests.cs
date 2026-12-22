using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Dokumente am Zeichnungsindex und an der Kalkulation: Versionen, Rechte über das Objekt, Mandanten, Angriffsfälle, große Dateien. Eigene Fixture.</summary>
public sealed class DokumenteDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string D = "/api/dms/dokumente";
    private const string A = "/api/material/artikel";
    private const string Pdf = "%PDF-1.7\n";
    private static int _zaehler;

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static string Url(string objekt) => $"{D}?{string.Join('&', objekt.Split('|').Zip(["modul", "objektart", "schluessel"], (w, n) => $"{n}={Uri.EscapeDataString(w)}"))}";

    private static string Index(string artikel, string index) => $"material|Artikelindex|{artikel}/{index}";

    /// <summary>Anfrage wie aus der Oberfläche: Angaben, dann der Inhalt in Base64-Blöcken.</summary>
    private static string Koerper(string objekt, string dateiname, byte[] inhalt, object? zusatz = null, int block = 128 * 1024)
    {
        var teile = objekt.Split('|');
        var kopf = JsonSerializer.SerializeToNode(new { modul = teile[0], objektart = teile[1], schluessel = teile[2], dateiname })!.AsObject();
        foreach (var (name, wert) in JsonSerializer.SerializeToNode(zusatz ?? new { })!.AsObject().ToList())
        {
            kopf[name] = wert?.DeepClone();
        }
        return $"{kopf.ToJsonString()[..^1]},\"bloecke\":[{string.Join(',', inhalt.Chunk(block).Select(b => $"\"{Convert.ToBase64String(b)}\""))}]}}";
    }

    private static async Task<HttpResponseMessage> Senden(HttpClient client, string koerper)
    {
        using var inhalt = new StringContent(koerper, Encoding.UTF8, "application/json");
        return await client.PostAsync(U(D), inhalt);
    }

    private static Task<HttpResponseMessage> Ablegen(HttpClient client, string objekt, string dateiname, string inhalt, object? zusatz = null) =>
        Senden(client, Koerper(objekt, dateiname, Encoding.Latin1.GetBytes(inhalt), zusatz));

    private static async Task<JsonElement> Abgelegt(HttpClient client, string objekt, string dateiname, string inhalt, string befund = "Angelegt", object? zusatz = null)
    {
        using var antwort = await Ablegen(client, objekt, dateiname, inhalt, zusatz);
        Assert.True(antwort.IsSuccessStatusCode, $"{antwort.StatusCode}: {await antwort.Content.ReadAsStringAsync()}");
        var e = await Json(antwort);
        Assert.Equal(befund, e.GetProperty("befund").GetString());
        return e;
    }

    private static async Task<List<JsonElement>> Liste(HttpClient client, string objekt, string zusatz = "") =>
        [.. (await Json(await client.GetAsync(U(Url(objekt) + zusatz)))).GetProperty("dokumente").EnumerateArray()];

    private static string InhaltUrl(JsonElement d, int version = 1, string zusatz = "") => $"{D}/{d.GetProperty("id").GetString()}/versionen/{version}/inhalt{zusatz}";

    /// <summary>Frischer Vorartikel mit Index A in Arbeit.</summary>
    private async Task<(string Nummer, Guid Id, Guid IndexId, int Version)> Vorartikel(string? mandant = null)
    {
        using var client = db.Client(mandant);
        using var antwort = await client.PostAsJsonAsync(U("/api/material/vorartikel"),
            new { kunde = "Muster GmbH", zeichnungsnummer = $"DMS-{Interlocked.Increment(ref _zaehler)}", index = "A", bezeichnung = "Halter", vorlage = "fraesteil" });
        Assert.Equal(HttpStatusCode.Created, antwort.StatusCode);
        return await Artikel(client, (await Json(antwort)).GetProperty("artikel").GetString()!);
    }

    private static async Task<(string Nummer, Guid Id, Guid IndexId, int Version)> Artikel(HttpClient client, string nummer)
    {
        var a = (await Json(await client.GetAsync(U($"{A}?nummer={nummer}")))).Zeilen().Single();
        return (nummer, a.GetProperty("id").GetGuid(), a.GetProperty("indizes")[0].GetProperty("id").GetGuid(), a.GetProperty("version").GetInt32());
    }

    private async Task Freigeben((string Nummer, Guid Id, Guid IndexId, int Version) a)
    {
        using var client = db.Client();
        using var antwort = await client.PostAsJsonAsync(U($"{A}/{a.Id}/indizes/{a.IndexId}/freigeben"), new { version = a.Version });
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
    }

    [DatenbankFact]
    public async Task Ablegen_neue_Version_dieselbe_Datei_und_Inhalt_zurueck()
    {
        var a = await Vorartikel();
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        var objekt = Index(a.Nummer, "A");

        var erste = await Abgelegt(vertrieb, objekt, @"C:\Mails\Halter.pdf", Pdf + "eins");
        Assert.Equal(("Zeichnung", 1, "Halter.pdf"), (erste.GetProperty("art").GetString(), erste.GetProperty("version").GetInt32(), erste.GetProperty("dateiname").GetString()));
        await Abgelegt(vertrieb, objekt, "Halter Kopie.pdf", Pdf + "eins", "Vorhanden");
        // Schreibweise des Index egal; gleicher Name = neue Version.
        await Abgelegt(vertrieb, Index(a.Nummer, "a"), "HALTER.pdf", Pdf + "zwei", "NeueVersion");

        var d = Assert.Single(await Liste(vertrieb, objekt));
        Assert.Equal([2, 1], d.GetProperty("versionen").EnumerateArray().Select(v => v.GetProperty("nummer").GetInt32()));
        Assert.Equal(Pdf + "eins", await vertrieb.GetStringAsync(U(InhaltUrl(d))));
        Assert.Equal(Pdf + "zwei", await vertrieb.GetStringAsync(U(InhaltUrl(d, 2))));

        var protokoll = await Json(await vertrieb.GetAsync(U($"{D}/{d.GetProperty("id").GetString()}/aenderungen")));
        Assert.Equal(["Geändert", "Angelegt"], protokoll.EnumerateArray().Select(z => z.GetProperty("aktion").GetString()));
        Assert.Contains($"{a.Nummer}/A", protokoll[1].ToString(), StringComparison.Ordinal);

        // Vertrag für andere Module.
        await using var scope = TwErp.Kernel.Tenancy.Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        var info = Assert.Single(await scope.ServiceProvider.GetRequiredService<IDokumente>().ZuAsync(new("material", "Artikelindex", $"{a.Nummer}/A")));
        Assert.Equal((Dokumentart.Zeichnung, 2, Convert.ToHexStringLower(SHA256.HashData(Encoding.Latin1.GetBytes(Pdf + "zwei")))), (info.Art, info.Versionen[0].Nummer, info.Versionen[0].Sha256));
        // Ohne Benutzer legt niemand etwas ab.
        using var strom = new MemoryStream(Encoding.Latin1.GetBytes(Pdf));
        Assert.Equal(Ablagebefund.NichtGefunden, (await scope.ServiceProvider.GetRequiredService<IDokumentablage>().AblegenAsync(new(new("material", "Artikelindex", $"{a.Nummer}/A"), "x.pdf"), strom)).Befund);
    }

    [DatenbankFact]
    public async Task Gleicher_Inhalt_liegt_je_Mandant_nur_einmal()
    {
        await db.MandantAnlegenAsync("971");
        var (a, b, fremd) = (await Vorartikel(), await Vorartikel(), await Vorartikel("971"));
        using var client = db.Client();
        using var anderer = db.Client("971");
        var inhalt = Pdf + "mehrfach";
        await Abgelegt(client, Index(a.Nummer, "A"), "x.pdf", inhalt);
        await Abgelegt(client, Index(b.Nummer, "A"), "y.pdf", inhalt);
        await Abgelegt(anderer, Index(fremd.Nummer, "A"), "x.pdf", inhalt);

        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.Latin1.GetBytes(inhalt)));
        Assert.Equal(2, await db.ZaehleAsync($"select count(*) from \"{{p}}dms\".datei where sha256 = '{sha}'"));
        Assert.Equal(2, await db.ZaehleAsync($"select count(*) from \"{{p}}dms\".dateiblock b join \"{{p}}dms\".datei d on d.id = b.datei_id where sha256 = '{sha}'"));
    }

    [DatenbankFact]
    public async Task Gleichzeitig_abgelegt_ein_Dokument_lueckenlose_Versionen_ein_Inhalt()
    {
        var a = await Vorartikel();
        var objekt = Index(a.Nummer, "A");
        using var client = db.Client();
        // Zwanzig Ablagen desselben Namens mit fünf verschiedenen Inhalten.
        var antworten = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Ablegen(client, objekt, "Teil.pdf", $"{Pdf}Stand {i % 5}")));
        Assert.All(antworten, r => Assert.True(r.IsSuccessStatusCode, r.StatusCode.ToString()));

        var d = Assert.Single(await Liste(client, objekt));
        var nummern = d.GetProperty("versionen").EnumerateArray().Select(v => v.GetProperty("nummer").GetInt32()).Order().ToList();
        Assert.Equal(Enumerable.Range(1, nummern.Count), nummern);
        Assert.InRange(nummern.Count, 5, 20);
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from (select 1 from \"{p}dms\".datei group by mandant_nummer, sha256 having count(*) > 1) x"));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}dms\".datei where length(sha256) <> 64 or groesse = 0"));

        // Zwei Benutzer mit demselben Stand: der zweite bekommt den Konflikt gemeldet.
        var ziel = new { dokument = d.GetProperty("id").GetString(), stand = d.GetProperty("stand").GetInt32() };
        await Abgelegt(client, objekt, "Teil.pdf", Pdf + "von mir", "NeueVersion", ziel);
        using var spaeter = await Ablegen(client, objekt, "Teil.pdf", Pdf + "von dir", ziel);
        Assert.Equal(HttpStatusCode.Conflict, spaeter.StatusCode);
    }

    [DatenbankFact]
    public async Task Freigegebener_Index_Zeichnung_nur_mit_Recht_und_Grund_ersetzbar()
    {
        var a = await Vorartikel();
        var objekt = Index(a.Nummer, "A");
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        await Abgelegt(vertrieb, objekt, "Teil.pdf", Pdf + "A1");
        await Freigeben(a);

        using (var still = await Ablegen(vertrieb, objekt, "Teil.pdf", Pdf + "A2"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, still.StatusCode);
            Assert.Contains("Index A ist freigegeben", (await Json(still)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        }
        using (var ohneGrund = await Ablegen(av, objekt, "Teil.pdf", Pdf + "A2"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, ohneGrund.StatusCode);
            Assert.True((await Json(ohneGrund)).GetProperty("errors").TryGetProperty("grund", out _));
        }
        // Umweg über die Dokumentart ist zu.
        var d = Assert.Single(await Liste(vertrieb, objekt));
        using (var umweg = await vertrieb.PutAsJsonAsync(U($"{D}/{d.GetProperty("id").GetString()}"), new { art = "Sonstiges", stand = d.GetProperty("stand").GetInt32(), grund = "x" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, umweg.StatusCode);
        }
        await Abgelegt(vertrieb, objekt, "Teil.step", "ISO-10303-21;\nHEADER;");
        await Abgelegt(av, objekt, "Teil.pdf", Pdf + "A2", "NeueVersion", new { grund = "Scan war unleserlich" });

        d = (await Liste(vertrieb, objekt)).Single(x => x.GetProperty("art").GetString() == "Zeichnung");
        Assert.Equal("Scan war unleserlich", d.GetProperty("versionen")[0].GetProperty("grund").GetString());
        Assert.Equal(2, d.GetProperty("versionen").GetArrayLength());
    }

    [DatenbankFact]
    public async Task Entfernen_mit_Grund_ist_nur_ein_Kennzeichen()
    {
        var a = await Vorartikel();
        var objekt = Index(a.Nummer, "A");
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        await Abgelegt(vertrieb, objekt, "Falsch.pdf", Pdf + "falsch");
        var d = Assert.Single(await Liste(vertrieb, objekt));
        var url = U($"{D}/{d.GetProperty("id").GetString()}/entfernen");
        var stand = d.GetProperty("stand").GetInt32();

        Assert.Equal(HttpStatusCode.Forbidden, (await vertrieb.PostAsJsonAsync(url, new { stand, grund = "falsch" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await kalkulator.PostAsJsonAsync(url, new { stand, grund = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await kalkulator.PostAsJsonAsync(url, new { stand = stand + 1, grund = "falsch" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await kalkulator.PostAsJsonAsync(url, new { stand, grund = "gehört zu einem anderen Teil" })).StatusCode);

        Assert.Empty(await Liste(vertrieb, objekt));
        Assert.Equal(HttpStatusCode.NotFound, (await vertrieb.GetAsync(U(InhaltUrl(d)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await vertrieb.GetAsync(U(Url(objekt) + "&entfernte=true"))).StatusCode);
        var weg = Assert.Single(await Liste(kalkulator, objekt, "&entfernte=true"));
        Assert.Equal("gehört zu einem anderen Teil", weg.GetProperty("entfernt").GetProperty("grund").GetString());
        Assert.Equal(HttpStatusCode.OK, (await kalkulator.GetAsync(U(InhaltUrl(d)))).StatusCode);
        // Derselbe Name ist wieder frei.
        await Abgelegt(vertrieb, objekt, "Falsch.pdf", Pdf + "richtig");
    }

    [DatenbankFact]
    public async Task Rechte_gelten_ueber_das_Objekt_auch_ueber_die_Id()
    {
        await db.MandantAnlegenAsync("972");
        var a = await Vorartikel();
        var objekt = Index(a.Nummer, "A");
        using var admin = db.Client();
        await Abgelegt(admin, objekt, "Geheim.pdf", Pdf + "geheim");
        var d = Assert.Single(await Liste(admin, objekt));
        var id = d.GetProperty("id").GetString();

        // Alle Rechte am Modul Dokumente, aber der Artikel ist nicht sichtbar – und umgekehrt; dazu ein fremder Mandant.
        using var ohneArtikel = db.Factory.MitBerechtigungen("dms.dokument.sehen", "dms.dokument.ablegen", "dms.dokument.entfernen", "kalkulation.kalkulation.sehen", "kalkulation.kalkulation.aendern");
        using var fremd = db.Client("972");
        foreach (var client in new[] { ohneArtikel, fremd })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(U(Url(objekt)))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(U(InhaltUrl(d)))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(U($"{D}/{id}/aenderungen"))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(U($"{D}/{id}"), new { art = "Sonstiges", stand = 1 })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(U($"{D}/{id}/entfernen"), new { stand = 1, grund = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Ablegen(client, objekt, "x.pdf", Pdf)).StatusCode);
        }
        using var ohneDokumente = db.Factory.MitBerechtigungen("material.artikel.sehen", "material.artikel.aendern");
        Assert.Equal(HttpStatusCode.Forbidden, (await ohneDokumente.GetAsync(U(InhaltUrl(d)))).StatusCode);
        // Nur lesen: sehen ja, ablegen nein, auch nicht mit dem Recht am Modul Dokumente allein.
        using var leser = db.Factory.MitBerechtigungen("dms.dokument.sehen", "dms.dokument.ablegen", "material.artikel.sehen");
        Assert.Equal(HttpStatusCode.OK, (await leser.GetAsync(U(InhaltUrl(d)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Ablegen(leser, objekt, "x.pdf", Pdf)).StatusCode);
        // Ein Dokument über ein anderes, sichtbares Objekt zu versionieren geht nicht.
        var b = await Vorartikel();
        Assert.Equal(HttpStatusCode.NotFound, (await Ablegen(admin, Index(b.Nummer, "A"), "x.pdf", Pdf + "neu", new { dokument = id, stand = 1 })).StatusCode);
        // Unbekannte Objektarten nimmt niemand an.
        foreach (var falsch in new[] { "system|benutzer|1", "material|artikel|" + a.Nummer, "kalkulation|Kalkulation|999999", "kalkulation|Kalkulation|-1", "||" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(U(Url(falsch)))).StatusCode);
        }
    }

    [DatenbankFact]
    public async Task Angriffsfaelle_beim_Ablegen()
    {
        var a = await Vorartikel();
        var objekt = Index(a.Nummer, "A");
        using var client = db.Client();
        async Task<HttpStatusCode> Roh(string koerper) => (await Senden(client, koerper)).StatusCode;
        var kopf = $"{{\"modul\":\"material\",\"objektart\":\"Artikelindex\",\"schluessel\":\"{a.Nummer}/A\",\"dateiname\":\"x.pdf\"";
        var block = Convert.ToBase64String(Encoding.Latin1.GetBytes(Pdf));

        foreach (var (name, inhalt) in new[] { ("x.html", "<html>"), ("x.svg", "<svg/>"), ("x.pdf", "<html><script>alert(1)</script>"), ("x.png", "<svg onload=alert(1)>"), ("x.pdf.exe", Pdf), ("x.pdf", ""), ("", Pdf) })
        {
            using var antwort = await Ablegen(client, objekt, name, inhalt);
            Assert.True(antwort.StatusCode == HttpStatusCode.BadRequest, $"{name}: {antwort.StatusCode}");
        }
        // Abgeschnitten, kein Base64, Angaben hinter dem Inhalt, falsche Form, riesiger Block, tiefe Schachtelung.
        Assert.Equal(HttpStatusCode.BadRequest, await Roh($"{kopf},\"bloecke\":[\"{block}\""));
        Assert.Equal(HttpStatusCode.BadRequest, await Roh($"{kopf},\"bloecke\":[\"{block}\"]"));
        Assert.Equal(HttpStatusCode.BadRequest, await Roh($"{kopf},\"bloecke\":[\"{block}\",\"%%%\"]}}"));
        Assert.Equal(HttpStatusCode.BadRequest, await Roh($"{kopf},\"bloecke\":[\"{block}\"],\"art\":\"Zeichnung\"}}"));
        Assert.Equal(HttpStatusCode.BadRequest, await Roh($"{kopf},\"bloecke\":[\"{block}\",{{}}]}}"));
        Assert.Equal(HttpStatusCode.BadRequest, await Roh($"{kopf},\"bloecke\":\"{block}\"}}"));
        Assert.Equal(HttpStatusCode.BadRequest, await Roh($"{kopf},\"art\":\"Programm\",\"bloecke\":[\"{block}\"]}}"));
        Assert.Equal(HttpStatusCode.BadRequest, await Roh($"{kopf},\"art\":\"1\",\"bloecke\":[\"{block}\"]}}"));
        Assert.Equal(HttpStatusCode.BadRequest, await Roh($"{kopf},\"bloecke\":[\"{new string('A', 2_000_000)}\"]}}"));
        Assert.Equal(HttpStatusCode.BadRequest, await Roh(new string('[', 100_000)));
        Assert.Equal(HttpStatusCode.BadRequest, await Roh(""));
        using (var formular = new MultipartFormDataContent { { new ByteArrayContent(Encoding.Latin1.GetBytes(Pdf)), "datei", "x.pdf" } })
        {
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await client.PostAsync(U(D), formular)).StatusCode);
        }
        Assert.Empty(await Liste(client, objekt));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}dms\".datei d where not exists (select 1 from \"{p}dms\".dokumentversion v where v.datei_id = d.id)"));

        // Namen mit Pfad, Umbruch und Leserichtungszeichen kommen gesäubert an und brechen den Kopf der Antwort nicht auf.
        await Abgelegt(client, objekt, "../..\\geheim\r\nSet-Cookie: a=b\u202E;Größe\".pdf", Pdf);
        var d = Assert.Single(await Liste(client, objekt));
        Assert.Equal("geheimSet-Cookie_ a=b;Größe_.pdf", d.GetProperty("dateiname").GetString());
        using var datei = await client.GetAsync(U(InhaltUrl(d)));
        Assert.False(datei.Headers.Contains("Set-Cookie"));
        Assert.Equal("geheimSet-Cookie_ a=b;Größe_.pdf", datei.Content.Headers.ContentDisposition!.FileNameStar);
    }

    [DatenbankFact]
    public async Task Auslieferung_fester_Typ_nosniff_CSP_und_nur_PDF_und_Bilder_im_Browser()
    {
        var a = await Vorartikel();
        var objekt = Index(a.Nummer, "A");
        using var client = db.Client();
        await Abgelegt(client, objekt, "a.pdf", Pdf + "<html><script>alert(1)</script>");
        await Abgelegt(client, objekt, "b.eml", "Subject: <script>alert(1)</script>\r\n\r\n<html>");
        var liste = await Liste(client, objekt);

        async Task<(string? Typ, string? Art)> Hole(JsonElement d, string zusatz)
        {
            using var r = await client.GetAsync(U(InhaltUrl(d, 1, zusatz)));
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("default-src 'none'; sandbox; frame-ancestors 'self'", r.Headers.GetValues("Content-Security-Policy").Single());
            Assert.Equal("same-origin", r.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
            Assert.True(r.Headers.CacheControl!.NoStore);
            return (r.Content.Headers.ContentType!.MediaType, r.Content.Headers.ContentDisposition!.DispositionType);
        }
        Assert.Equal(("application/pdf", "attachment"), await Hole(liste[0], ""));
        Assert.Equal(("application/pdf", "inline"), await Hole(liste[0], "?ansicht=true"));
        Assert.Equal(("message/rfc822", "attachment"), await Hole(liste[1], "?ansicht=true"));
        Assert.False(liste[1].GetProperty("versionen")[0].GetProperty("ansicht").GetBoolean());
    }

    [DatenbankFact]
    public async Task Grosse_Datei_geht_durch_Uebergrosse_nicht_und_hinterlaesst_nichts()
    {
        var a = await Vorartikel();
        var objekt = Index(a.Nummer, "A");
        await using var host = db.NeuerHost(new() { ["Dokumente:MaxMegabyte"] = "40", ["Dokumente:MaxJeObjekt"] = "1" });
        using var client = host.Als(Systemrollen.Administrator);
        var gross = new byte[40 * 1024 * 1024];
        new Random(1).NextBytes(gross);
        Encoding.Latin1.GetBytes(Pdf).CopyTo(gross, 0);

        using (var antwort = await Senden(client, Koerper(objekt, "gross.pdf", gross)))
        {
            Assert.Equal(HttpStatusCode.Created, antwort.StatusCode);
        }
        var d = Assert.Single(await Liste(client, objekt));
        Assert.Equal(SHA256.HashData(gross), SHA256.HashData(await client.GetByteArrayAsync(U(InhaltUrl(d)))));

        var vorher = await db.ZaehleAsync("select count(*) from \"{p}dms\".dateiblock");
        // Ein Byte zu viel: erst der letzte Block verrät es.
        using (var antwort = await Senden(client, Koerper(objekt, "gross.pdf", [.. gross, 0])))
        {
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, antwort.StatusCode);
            Assert.Contains("40 MB", (await Json(antwort)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        }
        Assert.Equal(vorher, await db.ZaehleAsync("select count(*) from \"{p}dms\".dateiblock"));
        using var zuViele = await Ablegen(client, objekt, "zweite.pdf", Pdf);
        Assert.Equal(HttpStatusCode.BadRequest, zuViele.StatusCode);
    }

    [DatenbankFact]
    public async Task Dokumente_der_Kalkulation_nur_mit_Recht_auf_die_Kosten_und_bis_zum_Loeschen()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        var auftrag = await Json(await kalkulator.GetAsync(U("/api/kalkulation/beispiel/auftrag")));
        var k = await Json(await kalkulator.PostAsJsonAsync(U("/api/kalkulation"), auftrag));
        var objekt = $"kalkulation|Kalkulation|{k.GetProperty("nummer").GetInt32()}";
        await Abgelegt(kalkulator, objekt, "Anfrage.eml", "From: x\r\n\r\nHallo");

        var d = Assert.Single(await Liste(kalkulator, objekt));
        var id = d.GetProperty("id").GetString();

        // Lieferantenangebote nennen Einkaufspreise: ohne kalkulation.details.sehen gibt es weder Liste (und damit keine Zahl) noch Inhalt
        // oder Verlauf, auch nicht über die Id; die Kalkulation selbst sehen Vertrieb und „Nur lesen“ weiter.
        foreach (var rolle in new[] { Systemrollen.Vertrieb, Systemrollen.NurLesen, Systemrollen.Werker })
        {
            using var ohne = db.Factory.Als(rolle);
            if (rolle != Systemrollen.Werker)
            {
                Assert.Equal(HttpStatusCode.OK, (await ohne.GetAsync(U($"/api/kalkulation/{k.GetProperty("id").GetString()}"))).StatusCode);
            }
            Assert.Equal(HttpStatusCode.NotFound, (await ohne.GetAsync(U(Url(objekt)))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await ohne.GetAsync(U(InhaltUrl(d)))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await ohne.GetAsync(U($"/api/dms/dokumente/{id}/aenderungen"))).StatusCode);
        }
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        Assert.Equal(HttpStatusCode.NotFound, (await Ablegen(vertrieb, objekt, "x.pdf", Pdf)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await vertrieb.PutAsJsonAsync(U($"/api/dms/dokumente/{id}"), new { art = "Sonstiges", stand = 1 })).StatusCode);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        Assert.Single(await Liste(av, objekt));

        Assert.Equal(HttpStatusCode.NoContent, (await kalkulator.DeleteAsync(U($"/api/kalkulation/{k.GetProperty("id").GetString()}"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await kalkulator.GetAsync(U(InhaltUrl(d)))).StatusCode);
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}dms\".dokument where id = '{d.GetProperty("id").GetString()}' and grund like '%gelöscht'"));
    }

    [DatenbankFact]
    public async Task Geloeschter_Index_gibt_seine_Dokumente_nicht_an_den_neuen_gleichen_Namens_weiter()
    {
        var a = await Vorartikel();
        using var client = db.Client();
        async Task<JsonElement> B(int version) => await Json(await client.PostAsJsonAsync(U($"{A}/{a.Id}/indizes"), new { index = "B", aenderungsgrund = "Bohrung", version }));
        var mitB = await B(a.Version);
        await Abgelegt(client, Index(a.Nummer, "B"), "Teil.pdf", Pdf + "B");
        var indexId = mitB.GetProperty("indizes").EnumerateArray().Single(i => i.GetProperty("index").GetString() == "B").GetProperty("id").GetString();
        var ohneB = await Json(await client.DeleteAsync(U($"{A}/{a.Id}/indizes/{indexId}?version={mitB.GetProperty("version").GetInt32()}")));
        await B(ohneB.GetProperty("version").GetInt32());

        Assert.Empty(await Liste(client, Index(a.Nummer, "B")));
        Assert.Single(await Liste(client, Index(a.Nummer, "B"), "&entfernte=true"));
    }

    [DatenbankFact]
    public async Task Zuruecksetzen_des_Demomandanten_loescht_Dokumente_samt_Inhalt()
    {
        await db.MandantAnlegenAsync("973", demo: true);
        var a = await Vorartikel("973");
        using var client = db.Client("973");
        await Abgelegt(client, Index(a.Nummer, "A"), "x.pdf", Pdf + "demo");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}dms\".datei where mandant_nummer = '973'"));
    }
}
