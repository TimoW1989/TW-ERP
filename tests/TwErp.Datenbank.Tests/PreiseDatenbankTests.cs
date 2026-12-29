using System.Linq.Expressions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Preise.Contracts;
using TwErp.Testhilfen;
using Xunit.Abstractions;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Preislisten und Preisauskunft gegen PostgreSQL: Lebenslauf und Unveränderlichkeit, Freigaberegeln, gleichzeitige Zugriffe, Löschschutz, Protokoll,
/// Mandantentrennung, Migration und Antwortzeit bei vollem Bestand.
/// </summary>
public sealed class PreiseDatenbankTests(DatenbankFixture db, ITestOutputHelper ausgabe) : IClassFixture<DatenbankFixture>
{
    private const string L = "/api/preise/listen";
    private const string Auskunft = "/api/preise/auskunft";

    private static readonly DateOnly Heute = DateOnly.FromDateTime(DateTime.Now);

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Get(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.GetAsync(U(pfad)), erwartet);

    private static async Task<JsonNode> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PostAsJsonAsync(U(pfad), inhalt), erwartet);

    private static async Task<JsonNode> Put(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PutAsJsonAsync(U(pfad), inhalt), erwartet);

    private static object Gruppe(decimal von, decimal bis, decimal preis) =>
        new { werkstoff = "PE1000", sorte = "REIN", form = "Platte", dickeVon = von, dickeBis = bis, basis = "KG", staffel = new[] { new { abMenge = 0m, preis } } };

    private static object ArtikelZeile(string artikel, decimal preis) => new { artikel, basis = "STK", staffel = new[] { new { abMenge = 0m, preis } } };

    private static object Liste(string? kunde, DateOnly ab, DateOnly? bis, params object[] zeilen) => new { bezeichnung = "Testliste", kunde, gueltigAb = ab, gueltigBis = bis, zeilen };

    private static JsonNode Mit(JsonNode liste, Action<JsonNode> aendern)
    {
        var kopie = liste.DeepClone();
        aendern(kopie);
        return kopie;
    }

    private static int V(JsonNode n) => n["version"]!.GetValue<int>();

    private static string Pfad(JsonNode n) => $"{L}/{n["id"]}";

    private static decimal Betrag(JsonNode auskunft) => auskunft["preis"]?["betrag"]?.GetValue<decimal>() ?? throw new InvalidOperationException(auskunft.ToJsonString());

    private HttpClient Vertrieb(string? mandant = null) => db.Factory.Als(Systemrollen.Vertrieb, mandant);

    private static async Task<JsonNode> Freigegeben(HttpClient admin, object liste)
    {
        var neu = await Post(admin, L, liste, HttpStatusCode.Created);
        return await Post(admin, Pfad(neu) + "/freigeben", new { version = V(neu) });
    }

    [DatenbankFact]
    public async Task Lebenslauf_Entwurf_Freigabe_neue_Version_Rueckzug()
    {
        using var vertrieb = Vertrieb();
        using var admin = db.Client();
        var l = await Post(vertrieb, L, Liste("100003", Heute.AddDays(-10), Heute.AddDays(100), Gruppe(20, 30, 6.50m)), HttpStatusCode.Created);
        Assert.Matches("^5[0-9]{5}$", l["nummer"]!.ToString());
        Assert.Equal(("Entwurf", 1, "EUR"), (l["stand"]!.ToString(), l["versionsnummer"]!.GetValue<int>(), l["waehrung"]!.ToString()));
        var frage = new { artikel = "30000001", kunde = "100003", menge = 1m, einheit = "KG" };
        // Der Entwurf wirkt nicht: Es gilt der Standardpreis.
        Assert.Equal(6.80m, Betrag(await Post(vertrieb, Auskunft, frage)));

        l = await Put(vertrieb, Pfad(l), Mit(l, x => x["zeilen"]![0]!["staffel"]![0]!["preis"] = 6.47m));
        Assert.Equal(HttpStatusCode.Forbidden, (await vertrieb.PostAsJsonAsync(U(Pfad(l) + "/freigeben"), new { version = V(l) })).StatusCode);
        l = await Post(admin, Pfad(l) + "/freigeben", new { version = V(l) });
        Assert.Equal("Gueltig", l["stand"]!.ToString());
        var p = await Post(vertrieb, Auskunft, frage);
        Assert.Equal((6.47m, "KundePreisgruppe", l["nummer"]!.ToString()), (Betrag(p), p["preis"]!["herkunft"]!["quelle"]!.ToString(), p["preis"]!["herkunft"]!["liste"]!.ToString()));

        // Freigegebenes ändert und löscht niemand.
        Assert.Contains("unveränderlich", (await Put(admin, Pfad(l), l, HttpStatusCode.Conflict))["detail"]!.ToString(), StringComparison.Ordinal);
        await Lies(await admin.DeleteAsync(U($"{Pfad(l)}?version={V(l)}")), HttpStatusCode.Conflict);
        await Post(admin, Pfad(l) + "/freigeben", new { version = V(l) }, HttpStatusCode.Conflict);

        // Neue Version mit Beginn in zehn Tagen.
        var v2 = await Post(vertrieb, Pfad(l) + "/version", new { version = V(l) }, HttpStatusCode.Created);
        Assert.Equal((2, Heute.ToString("yyyy-MM-dd", null), l["gueltigBis"]!.ToString()), (v2["versionsnummer"]!.GetValue<int>(), v2["gueltigAb"]!.ToString(), v2["gueltigBis"]!.ToString()));
        v2 = await Put(vertrieb, Pfad(v2), Mit(v2, x => { x["gueltigAb"] = Heute.AddDays(10).ToString("yyyy-MM-dd", null); x["zeilen"]![0]!["staffel"]![0]!["preis"] = 6.60m; }));
        v2 = await Post(admin, Pfad(v2) + "/freigeben", new { version = V(v2) });
        Assert.Equal("Kuenftig", v2["stand"]!.ToString());
        async Task<decimal> Am(int tage) => Betrag(await Post(vertrieb, Auskunft, new { artikel = "30000001", kunde = "100003", menge = 1m, einheit = "KG", stichtag = Heute.AddDays(tage) }));
        Assert.Equal([6.47m, 6.47m, 6.60m], [await Am(0), await Am(9), await Am(10)]);

        // Zurückziehen braucht einen Grund; danach wirkt die alte Version wieder.
        Assert.NotNull((await Post(admin, Pfad(v2) + "/zurueckziehen", new { version = V(v2) }, HttpStatusCode.BadRequest))["errors"]!["grund"]);
        v2 = await Post(admin, Pfad(v2) + "/zurueckziehen", new { version = V(v2), grund = "Tippfehler" });
        Assert.Equal(("Zurueckgezogen", "Tippfehler"), (v2["stand"]!.ToString(), v2["rueckzugsgrund"]!.ToString()));
        Assert.Equal(6.47m, await Am(10));
        Assert.Equal(1, (await Get(vertrieb, $"{L}/nummer/{l["nummer"]}"))["versionsnummer"]!.GetValue<int>());

        // Übersicht: ohne Wunsch nur, womit man arbeitet.
        var nummer = l["nummer"]!.ToString();
        Assert.Equal(["1 Gueltig"], await Uebersicht(vertrieb, $"suche={nummer}"));
        Assert.Equal(["2 Zurueckgezogen"], await Uebersicht(vertrieb, $"suche={nummer}&stand=Zurueckgezogen"));

        // Protokoll nennt den alten und den neuen Preis.
        Assert.Contains("6.47", (await Get(vertrieb, Pfad(l) + "/aenderungen")).ToJsonString(), StringComparison.Ordinal);
    }

    private static async Task<List<string>> Uebersicht(HttpClient c, string filter) =>
        [.. (await Get(c, $"{L}?groesse=200&{filter}")).Zeilen().Select(z => $"{z!["versionsnummer"]} {z["stand"]}")];

    /// <summary>Demokunde 100001 hat „kein Rezyklat“, 100003 keine Vorgabe. Gewarnt wird, gesperrt nicht; der Preis bleibt derselbe.</summary>
    [DatenbankFact]
    public async Task Kunde_ohne_Rezyklat_bekommt_eine_Warnung_und_die_passende_Neuware()
    {
        using var vertrieb = Vertrieb();
        async Task<List<string>> Warnungen(string? kunde, object frage, bool mitPreis = true)
        {
            var inhalt = JsonSerializer.SerializeToNode(frage)!;
            inhalt["kunde"] = kunde;
            var e = await Post(vertrieb, Auskunft, inhalt);
            Assert.True(!mitPreis || e["preis"] is not null, e.ToJsonString());
            return [.. e["hinweise"]!.AsArray().Where(h => h!["art"]!.ToString() == "RezyklatVorgabe").Select(h => { Assert.True(h!["warnung"]!.GetValue<bool>()); return h["text"]!.ToString(); })];
        }
        object Artikel(string nummer, string einheit = "KG") => new { artikel = nummer, menge = 10m, einheit };
        object Zuschnitt(string werkstoff, string sorte, decimal? platte = null) =>
            new { menge = 2m, zuschnitt = new { werkstoff, sorte, laengeMm = 500m, breiteMm = 300m, staerkeMm = 20m, oberflaeche = "Gehobelt", ausgangsdickeMm = platte } };

        var text = Assert.Single(await Warnungen("100001", Artikel("30000003"), mitPreis: false));
        Assert.Contains("kein Regenerat", text, StringComparison.Ordinal);
        Assert.Contains("30000001", text, StringComparison.Ordinal);
        Assert.Contains("30000001", Assert.Single(await Warnungen("100001", Artikel("40000001", "STK"), mitPreis: false)), StringComparison.Ordinal);
        Assert.Contains("keine Neuware", Assert.Single(await Warnungen("100001", Zuschnitt("PE500", "Schwarz-Bunt"))), StringComparison.Ordinal);
        // Platte nur als Dicke vorgegeben: Was sie ist, weiß niemand.
        Assert.Contains("steht nicht fest", Assert.Single(await Warnungen("100001", Zuschnitt("PE1000", "REIN", 25m), mitPreis: false)), StringComparison.Ordinal);

        Assert.Empty(await Warnungen("100001", Artikel("30000001")));
        // 100002 nimmt nur an einer Lieferadresse kein Rezyklat: Das wird gesagt, weil die Auskunft die Adresse nicht kennt.
        Assert.Contains("Lager Nord", Assert.Single(await Warnungen("100002", Artikel("30000003"), mitPreis: false)), StringComparison.Ordinal);
        Assert.Empty(await Warnungen("100002", Artikel("30000001")));
        Assert.Empty(await Warnungen("100003", Artikel("30000003"), mitPreis: false));
        Assert.Empty(await Warnungen(null, Artikel("30000003"), mitPreis: false));
        Assert.Empty(await Warnungen("100003", Zuschnitt("PE500", "Schwarz-Bunt")));
    }

    [DatenbankFact]
    public async Task Eingaben_werden_am_Feld_gemeldet()
    {
        using var vertrieb = Vertrieb();
        var fehler = (await Post(vertrieb, L, new
        {
            kunde = "999999",
            zeilen = new object[] { ArtikelZeile("gibtsnicht", 5m), new { werkstoff = "XX1", form = "Platte", basis = "KG" }, Gruppe(20, 30, 5m), Gruppe(25, 40, 5m) },
        }, HttpStatusCode.BadRequest))["errors"]!.AsObject().Select(f => f.Key).ToList();
        foreach (var feld in new[] { "bezeichnung", "gueltigAb", "kunde", "zeilen[0].artikel", "zeilen[1].werkstoff", "zeilen[1].staffel", "zeilen[3].dickeVon" })
        {
            Assert.Contains(feld, fehler);
        }

        var leer = await Post(vertrieb, L, Liste(null, Heute, null), HttpStatusCode.Created);
        using var admin = db.Client();
        Assert.NotNull((await Post(admin, Pfad(leer) + "/freigeben", new { version = 1 }, HttpStatusCode.BadRequest))["errors"]!["zeilen"]);
        await Lies(await vertrieb.DeleteAsync(U($"{Pfad(leer)}?version=1")), HttpStatusCode.NoContent);
        await Get(vertrieb, Pfad(leer), HttpStatusCode.NotFound);
        await Post(vertrieb, Auskunft, new { artikel = "30000001" }, HttpStatusCode.BadRequest);
    }

    [DatenbankFact]
    public async Task Gleichzeitige_Zugriffe_erzeugen_weder_zwei_Entwuerfe_noch_verlorene_Aenderungen()
    {
        using var admin = db.Client();
        var l = await Freigegeben(admin, Liste("100002", Heute, null, Gruppe(1, 5, 9m)));
        var antworten = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => admin.PostAsJsonAsync(U(Pfad(l) + "/version"), new { version = V(l) })));
        Assert.Equal(1, antworten.Count(a => a.StatusCode == HttpStatusCode.Created));
        Assert.Equal(7, antworten.Count(a => a.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from {{p}}preise.preisliste where nummer = '{l["nummer"]}' and status = 'Entwurf'"));

        // Derselbe Entwurf, zweimal gesichert und zugleich freigegeben: genau einer gewinnt.
        var entwurf = await Get(admin, $"{L}/nummer/{l["nummer"]}");
        var wettlauf = await Task.WhenAll(
            admin.PutAsJsonAsync(U(Pfad(entwurf)), Mit(entwurf, x => x["bezeichnung"] = "A")),
            admin.PutAsJsonAsync(U(Pfad(entwurf)), Mit(entwurf, x => x["zeilen"]![0]!["staffel"]![0]!["preis"] = 1m)),
            admin.PostAsJsonAsync(U(Pfad(entwurf) + "/freigeben"), new { version = V(entwurf) }));
        Assert.Equal(1, wettlauf.Count(a => a.StatusCode == HttpStatusCode.OK));
        Assert.Equal(2, wettlauf.Count(a => a.StatusCode == HttpStatusCode.Conflict));

        // Zehn neue Listen zugleich: zehn Nummern.
        var neue = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Post(admin, L, Liste(null, Heute.AddYears(5), null), HttpStatusCode.Created)));
        Assert.Equal(10, neue.Select(n => n["nummer"]!.ToString()).Distinct().Count());
    }

    [DatenbankFact]
    public async Task Einstellungen_steuern_Ablauf_und_zweite_Person()
    {
        await db.MandantAnlegenAsync("791");
        using var admin = db.Client("791");
        await MaterialAsync(admin);
        var kunde = (await Post(admin, "/api/partner", new { name = "Beispiel Preise GmbH" }, HttpStatusCode.Created))["nummer"]!.ToString();
        await Freigegeben(admin, Liste(null, Heute.AddDays(-50), null, Gruppe(1, 100, 7m)));
        await Freigegeben(admin, Liste(kunde, Heute.AddDays(-50), Heute.AddDays(-1), Gruppe(1, 100, 6.65m)));
        var artikel = await PlatteAsync(admin);
        async Task<JsonNode> Frage() => await Post(admin, Auskunft, new { artikel, kunde, menge = 1m, einheit = "KG" });

        var e = await Get(admin, "/api/preise/einstellung");
        Assert.Equal(("Standardpreis", false, "KG", 0), (e["abgelaufenesKundenblatt"]!.ToString(), e["freigabeDurchAndere"]!.GetValue<bool>(), e["basisvorgabe"]!.ToString(), V(e)));
        var standard = await Frage();
        Assert.Equal(7m, Betrag(standard));
        Assert.Equal("KundenblattAbgelaufen", standard["hinweise"]![0]!["art"]!.ToString());

        e = await Put(admin, "/api/preise/einstellung", new { abgelaufenesKundenblatt = "Weitergelten", basisvorgabe = "M2", rundung = "Cent", mindermenge = "Auffuellen", version = 0 });
        Assert.Equal(6.65m, Betrag(await Frage()));
        await Put(admin, "/api/preise/einstellung", new { abgelaufenesKundenblatt = "KeinPreis", basisvorgabe = "KG", rundung = "Cent", mindermenge = "Auffuellen", version = 0 }, HttpStatusCode.Conflict);
        e = await Put(admin, "/api/preise/einstellung", new { abgelaufenesKundenblatt = "KeinPreis", freigabeDurchAndere = true, basisvorgabe = "KG", rundung = "Cent", mindermenge = "Auffuellen", version = V(e) });
        Assert.Null((await Frage())["preis"]);

        // Vier Augen: Wer angelegt hat, gibt nicht frei.
        var l = await Post(admin, L, Liste(null, Heute, null, Gruppe(1, 2, 9m)), HttpStatusCode.Created);
        Assert.True(l["freigabeDurchAndere"]!.GetValue<bool>());
        await Post(admin, Pfad(l) + "/freigeben", new { version = V(l) }, HttpStatusCode.Conflict);
        // Alle Testbenutzer haben dieselbe Id; ein anderer Ersteller entsteht deshalb in der Datenbank.
        await db.AusfuehrenAsync($"update {{p}}preise.preisliste set erstellt_von_id = gen_random_uuid() where id = '{l["id"]}'");
        await Post(admin, Pfad(l) + "/freigeben", new { version = V(l) }, HttpStatusCode.Conflict);
        await db.AusfuehrenAsync($"update {{p}}preise.preisliste set geaendert_von_id = gen_random_uuid() where id = '{l["id"]}'");
        Assert.Equal("Gueltig", (await Post(admin, Pfad(l) + "/freigeben", new { version = V(l) }))["stand"]!.ToString());
    }

    [DatenbankFact]
    public async Task Gehobelter_Zuschnitt_zahlt_die_Platte_aus_der_er_entsteht()
    {
        // 40000002: 400 × 400 aus Platte 20 mm (0,93 g/cm³), gehobelt auf 18 mm. Vor dem Hobeln 40 × 40 × 2 = 3.200 cm³ × 0,93 = 2,976 kg.
        // 2,976 × 6,80 = 20,2368 → 20,24 €; × 3 = 60,72 €. (Fertiggewicht 2,6784 kg ergäbe 18,21 €.)
        using var c = Vertrieb();
        var e = await Post(c, Auskunft, new { artikel = "40000002", menge = 3m, einheit = "STK" });
        Assert.Equal((20.24m, 60.72m, 8.928m), (Betrag(e), e["preis"]!["positionswert"]!.GetValue<decimal>(), e["preis"]!["gewichtKg"]!.GetValue<decimal>()));
        // Demo: Artikelzeile vor Preisgruppe, Kunde vor Standard, abgelaufenes Blatt mit Warnung.
        Assert.Equal(15.90m, Betrag(await Post(c, Auskunft, new { artikel = "40000001", menge = 1m, einheit = "STK" })));
        Assert.Equal(6.50m, Betrag(await Post(c, Auskunft, new { artikel = "30000001", kunde = "100001", menge = 1m, einheit = "KG" })));
        // Verkauf in m²: 2 cm × 10.000 cm² × 0,93 = 18,6 kg/m² × 6,80 = 126,48 €.
        Assert.Equal(126.48m, Betrag(await Post(c, Auskunft, new { artikel = "30000001", menge = 1m, einheit = "M2" })));
        Assert.Contains("gibt es nicht", (await Post(c, Auskunft, new { artikel = "30000001", kunde = "999999", menge = 1m, einheit = "KG" }))["keinPreis"]!.ToString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Artikel_und_Kunden_mit_Preisen_lassen_sich_nicht_loeschen()
    {
        await db.MandantAnlegenAsync("792");
        using var admin = db.Client("792");
        await MaterialAsync(admin);
        var artikel = await PlatteAsync(admin);
        var kunde = await Post(admin, "/api/partner", new { name = "Beispiel Loeschschutz GmbH" }, HttpStatusCode.Created);
        var l = await Post(admin, L, Liste(kunde["nummer"]!.ToString(), Heute, null, new { artikel, basis = "KG", staffel = new[] { new { abMenge = 0, preis = 3 } } }), HttpStatusCode.Created);

        var a = (await Get(admin, $"/api/material/artikel?nummern={artikel}")).Zeilen()[0]!;
        var stamm = await Get(admin, $"/api/material/artikel/{a["id"]}");
        var nein = await Lies(await admin.DeleteAsync(U($"/api/material/artikel/{a["id"]}?version={V(stamm)}")), HttpStatusCode.Conflict);
        Assert.Contains($"Preisliste {l["nummer"]}", nein.ToJsonString(), StringComparison.Ordinal);
        nein = await Lies(await admin.DeleteAsync(U($"/api/partner/{kunde["id"]}?version={V(kunde)}")), HttpStatusCode.Conflict);
        Assert.Contains("1 Preisliste", nein.ToJsonString(), StringComparison.Ordinal);

        await Lies(await admin.DeleteAsync(U($"{Pfad(l)}?version=1")), HttpStatusCode.NoContent);
        await Lies(await admin.DeleteAsync(U($"/api/material/artikel/{a["id"]}?version={V(stamm)}")), HttpStatusCode.NoContent);
        await Lies(await admin.DeleteAsync(U($"/api/partner/{kunde["id"]}?version={V(kunde)}")), HttpStatusCode.NoContent);
    }

    [DatenbankFact]
    public async Task Werkstoff_einer_Preisgruppe_laesst_sich_nicht_loeschen()
    {
        await db.MandantAnlegenAsync("794");
        using var admin = db.Client("794");
        var w = await Post(admin, "/api/material/werkstoffe", new { nummer = "PE1000", bezeichnung = "PE1000", art = "Kunststoff", dichteGcm3 = 0.93m }, HttpStatusCode.Created);
        var l = await Post(admin, L, Liste(null, Heute, null, Gruppe(1, 5, 7m)), HttpStatusCode.Created);
        var nein = await Lies(await admin.DeleteAsync(U($"/api/material/werkstoffe/{w["id"]}?version={V(w)}")), HttpStatusCode.Conflict);
        Assert.Contains($"Preisliste {l["nummer"]}", nein["detail"]!.ToString(), StringComparison.Ordinal);
        await Lies(await admin.DeleteAsync(U($"{Pfad(l)}?version=1")), HttpStatusCode.NoContent);
        await Lies(await admin.DeleteAsync(U($"/api/material/werkstoffe/{w["id"]}?version={V(w)}")), HttpStatusCode.NoContent);
    }

    [DatenbankFact]
    public async Task Blaetter_einer_ersetzten_Kundennummer_gelten_auch_fuer_die_neue()
    {
        await db.MandantAnlegenAsync("795");
        using var admin = db.Client("795");
        await MaterialAsync(admin);
        var artikel = await PlatteAsync(admin);
        async Task<JsonNode> Kunde(string name) => await Post(admin, "/api/partner", new { name }, HttpStatusCode.Created);
        async Task Ersetze(JsonNode alt, string neu) =>
            await Post(admin, $"/api/partner/{alt["id"]}/sperren", new { art = "Stammsatzsperre", sperrgrund = "Doppelt", sperrtext = "Doppelt angelegt", ersetztDurch = neu });
        var (a, b, neu) = (await Kunde("Beispiel Alt GmbH"), await Kunde("Beispiel Mitte GmbH"), await Kunde("Beispiel Neu GmbH"));
        var nummer = neu["nummer"]!.ToString();
        await Freigegeben(admin, Liste(null, Heute.AddDays(-50), null, Gruppe(1, 100, 7m)));
        // Das alte Blatt beginnt später als das eigene des neuen Kunden, geht ihm aber nicht vor.
        var alt = await Freigegeben(admin, Liste(a["nummer"]!.ToString(), Heute.AddDays(-5), null, Gruppe(1, 100, 6.65m)));
        await Ersetze(a, b["nummer"]!.ToString());
        await Ersetze(b, nummer);
        async Task<JsonNode> Frage(string kunde) => await Post(admin, Auskunft, new { artikel, kunde, menge = 1m, einheit = "KG" });

        var e = await Frage(nummer);
        Assert.Equal(6.65m, Betrag(e));
        Assert.Contains($"unter der ersetzten Nummer {a["nummer"]}", e["hinweise"]![0]!["text"]!.ToString(), StringComparison.Ordinal);
        Assert.Equal(6.65m, Betrag(await Frage(a["nummer"]!.ToString())));
        foreach (var filter in new[] { $"kunde={nummer}", $"suche={nummer}", $"suche={b["nummer"]}" })
        {
            Assert.Equal([alt["nummer"]!.ToString()], (await Get(admin, $"{L}?{filter}")).Zeilen().Select(z => z!["nummer"]!.ToString()));
        }

        await Freigegeben(admin, Liste(nummer, Heute.AddDays(-20), null, Gruppe(1, 100, 6.7m)));
        Assert.Equal([6.7m, 6.7m, 6.7m], [Betrag(await Frage(nummer)), Betrag(await Frage(b["nummer"]!.ToString())), Betrag(await Frage(a["nummer"]!.ToString()))]);
    }

    [DatenbankFact]
    public async Task Mandanten_sehen_nur_eigene_Listen()
    {
        await db.MandantAnlegenAsync("793");
        using var fremd = db.Client("793");
        using var eigen = db.Client();
        var id = (await Get(eigen, $"{L}/nummer/500000"))["id"]!;
        await Get(fremd, $"{L}/{id}", HttpStatusCode.NotFound);
        await Post(fremd, $"{L}/{id}/zurueckziehen", new { version = 1, grund = "x" }, HttpStatusCode.NotFound);
        Assert.Empty((await Get(fremd, L)).Zeilen());
        Assert.Null((await Post(fremd, Auskunft, new { artikel = "30000001", menge = 1m, einheit = "KG" }))["preis"]);
    }

    [DatenbankFact]
    public async Task Preise_im_Protokoll_nur_mit_dem_Recht_auf_Preislisten()
    {
        using var admin = db.Client();
        var l = await Post(admin, L, Liste(null, Heute.AddYears(6), null, Gruppe(20, 30, 4711.25m)), HttpStatusCode.Created);
        l = await Put(admin, Pfad(l), Mit(l, x => x["zeilen"]![0]!["staffel"]![0]!["preis"] = 4712.75m));
        var pfad = $"/api/system/protokoll?objektart=Preisliste&schluessel={Uri.EscapeDataString($"{l["nummer"]}/1")}";
        var mit = await Get(admin, pfad);
        Assert.Contains("4712.75", mit.ToJsonString(), StringComparison.Ordinal);
        var katalog = db.Factory.Services.GetRequiredService<Berechtigungskatalog>();
        using var ohne = db.Factory.MitBerechtigungen([.. katalog.Alle.Select(b => b.Schluessel).Where(s => !s.StartsWith("preise.", StringComparison.Ordinal))]);
        ohne.DefaultRequestHeaders.Add(TestAnmeldung.MandantKopf, "900");
        // Zeitpunkte und Kennungen enthalten zufällig auch einmal „471“ (…:23.984712); geprüft wird alles andere.
        var rest = Regex.Replace((await Get(ohne, pfad)).ToJsonString(), @"\d{4}-\d\d-\d\dT[\d:.]+|[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}", "");
        Assert.DoesNotContain("471", rest.Replace(l["nummer"]!.ToString(), "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Migration_zurueck_und_vor_legt_leere_Tabellen_an()
    {
        // Eigene Schemas: Andere Tests brauchen die Demolisten.
        var eigen = new DatenbankFixture();
        await eigen.InitializeAsync();
        try
        {
            var typ = typeof(TwErp.Preise.PreiseModule).Assembly.GetType("TwErp.Preise.Persistenz.PreiseDbContext", throwOnError: true)!;
            await using var scope = eigen.Factory.Services.CreateAsyncScope();
            var kontext = (DbContext)scope.ServiceProvider.GetRequiredService(typ);
            Assert.Equal(3, await eigen.ZaehleAsync("select count(*) from {p}preise.preisliste"));
            await kontext.GetService<IMigrator>().MigrateAsync("0");
            Assert.Equal(0, await eigen.ZaehleAsync("select count(*) from information_schema.tables where table_schema = '{p}preise' and table_name like 'preis%'"));
            await kontext.GetService<IMigrator>().MigrateAsync();
            Assert.Equal(0, await eigen.ZaehleAsync("select count(*) from {p}preise.preisliste"));
        }
        finally
        {
            await eigen.DisposeAsync();
        }
    }

    private static decimal Zahl(JsonNode? n) => n!.GetValue<decimal>();

    private static IEnumerable<(string, decimal)> Zeilen(JsonNode auskunft) => auskunft["beleg"]!["zeilen"]!.AsArray().Select(z => (z!["art"]!.ToString(), Zahl(z["betrag"])));

    [DatenbankFact]
    public async Task Zuschnitt_nach_Mass_findet_Platte_Preis_und_Belegzeilen()
    {
        using var c = Vertrieb();
        async Task<JsonNode> Frage(object zuschnitt, decimal menge, string? kunde = null, string? artikel = null) => await Post(c, Auskunft, new { zuschnitt, menge, kunde, artikel });

        // 1.000 × 500 × 18 aus 20 mm: 100 × 50 × 2 = 10.000 cm³ × 0,93 = 9,3 kg × 6,80 = 63,24 €; × 4 = 252,96 €. Fertig 9,3 × 18 ÷ 20 = 8,37 kg, × 4 = 33,48 kg.
        var duenn = new { laengeMm = 1000, breiteMm = 500, staerkeMm = 18, werkstoff = "PE1000", sorte = "REIN" };
        var e = await Frage(duenn, 4);
        Assert.Equal((63.24m, 252.96m, 37.2m), (Betrag(e), Zahl(e["preis"]!["positionswert"]), Zahl(e["preis"]!["gewichtKg"])));
        var z = e["zuschnitt"]!;
        Assert.Equal(("30000001", 20m, 2m, 33.48m), (z["platte"]!.ToString(), Zahl(z["ausgangsdickeMm"]), Zahl(z["abtragMm"]), Zahl(z["fertiggewichtKg"])));
        // Gerechnet wird mit dem Gewicht vor dem Hobeln, und das steht dabei; ohne Hobeln nicht.
        Assert.Equal("Menge in kg vor dem Hobeln", e["rechenweg"]![0]!["bezeichnung"]!.ToString());
        Assert.Equal("Menge in kg", (await Frage(new { laengeMm = 1000, breiteMm = 500, staerkeMm = 20, werkstoff = "PE1000", sorte = "REIN", oberflaeche = "Gehobelt" }, 4))["rechenweg"]![0]!["bezeichnung"]!.ToString());
        Assert.Contains("Zwischenstaerke", e["hinweise"]!.AsArray().Select(h => h!["art"]!.ToString()));
        Assert.Empty(Zeilen(e));
        // Kunde 100001: 9,3 × 6,50 = 60,45; × 4 = 241,80 → 8,20 € bis 250 €.
        e = await Frage(duenn, 4, "100001");
        Assert.Equal([("Mindermenge", 8.20m)], Zeilen(e));
        Assert.Equal(250m, Zahl(e["beleg"]!["summe"]));
        // Dieselbe Anfrage mit der Platte statt Werkstoff und Sorte.
        Assert.Equal(63.24m, Betrag(await Frage(new { laengeMm = 1000, breiteMm = 500, staerkeMm = 18 }, 4, artikel: "30000001")));

        // 25 mm gibt es im Stamm nicht: erst mit vorgegebener Dicke, dann Beispiel 1, 2 und 6 des Konzepts.
        var dick = new { laengeMm = 1000, breiteMm = 500, staerkeMm = 25, werkstoff = "PE1000", sorte = "REIN" };
        Assert.Contains("Dicke der Platte vorgeben", (await Frage(dick, 4))["keinPreis"]!.ToString(), StringComparison.Ordinal);
        var vorgegeben = new { laengeMm = 1000, breiteMm = 500, staerkeMm = 23, ausgangsdickeMm = 25, werkstoff = "PE1000", sorte = "REIN" };
        Assert.Equal(316.20m, Zahl((await Frage(vorgegeben, 4))["preis"]!["positionswert"]));
        Assert.Equal(302.24m, Zahl((await Frage(vorgegeben, 4, "100001"))["preis"]!["positionswert"]));
        // 50 Teile, 4 je Zuschnitt: 13 Zuschnitte zu 50 × 30 × 2,5 × 0,93 = 3,4875 kg = 45,3375 kg; 3,4875 × 6,80 = 23,715 → 23,72 €; × 13 = 308,36 €.
        e = await Frage(new { laengeMm = 500, breiteMm = 300, ausgangsdickeMm = 25, teileJeZuschnitt = 4, werkstoff = "PE1000", sorte = "REIN", oberflaeche = "Gehobelt" }, 50);
        Assert.Equal((23.72m, 308.36m, 45.3375m), (Betrag(e), Zahl(e["preis"]!["positionswert"]), Zahl(e["preis"]!["gewichtKg"])));
        Assert.Equal((13, 2), (e["zuschnitt"]!["zuschnitte"]!.GetValue<int>(), e["zuschnitt"]!["freiePlaetze"]!.GetValue<int>()));

        // PE 500: 10.000 cm³ × 0,95 = 9,5 kg × 3,60 = 34,20; × 2 = 68,40 €. Zuschlag 19 kg × 0,15 = 2,85 €.
        var bunt = new { laengeMm = 1000, breiteMm = 500, staerkeMm = 20, werkstoff = "PE500" };
        Assert.Equal([("Materialteuerung", 2.85m)], Zeilen(await Frage(bunt, 2)));
        // 100002 hat einen eigenen Mindestauftragswert von 150 €: 150 − 68,40 = 81,60; Summe 152,85. 100001 zahlt den Zuschlag nicht: 250 − 68,40 = 181,60.
        e = await Frage(bunt, 2, "100002");
        Assert.Equal([("Materialteuerung", 2.85m), ("Mindermenge", 81.60m)], Zeilen(e));
        Assert.Equal(152.85m, Zahl(e["beleg"]!["summe"]));
        Assert.Equal([("Mindermenge", 181.60m)], Zeilen(await Frage(bunt, 2, "100001")));
        // Ohne das Recht auf Konditionen fehlt die Zeile, die den Mindestauftragswert verriete.
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        e = await Post(av, Auskunft, new { zuschnitt = bunt, menge = 2, kunde = "100002" });
        Assert.Equal([("Materialteuerung", 2.85m)], Zeilen(e));
        Assert.Equal(71.25m, Zahl(e["beleg"]!["summe"]));
        // Der Satz 0,15 € je kg steht schon in der Zeile; sonst darf nichts auf die 150 € hinweisen.
        Assert.Equal([("Materialteuerung", 0.15m)], e["beleg"]!["saetze"]!.AsArray().Select(x => (x!["art"]!.GetValue<string>(), Zahl(x["wert"]))));
        Assert.Null(e["beleg"]!["mindestauftragswert"]);
        var ohneSaetze = e["beleg"]!.DeepClone().AsObject();
        ohneSaetze.Remove("saetze");
        Assert.DoesNotContain("150", ohneSaetze.ToJsonString(), StringComparison.Ordinal);

        // Interner Hinweis: 33 Stk zu 2,976 kg = 667,92 €, 34 Stk erreichen 100 kg und kosten 627,30 €. Bei 4 Teilen je Zuschnitt braucht es 34 Zuschnitte ab 133 Teilen.
        static List<(decimal, decimal, decimal)> Vorteile(JsonNode e) => [.. e["beleg"]!["mengenvorteile"]!.AsArray().Select(v => (Zahl(v!["menge"]), Zahl(v["gesamtpreis"]), Zahl(v["ersparnis"])))];
        var klein = new { laengeMm = 400, breiteMm = 400, staerkeMm = 20, werkstoff = "PE1000", sorte = "REIN", oberflaeche = "Gehobelt" };
        e = await Frage(klein, 33);
        Assert.Equal(667.92m, Zahl(e["preis"]!["positionswert"]));
        Assert.Equal([(34m, 627.30m, 40.62m)], Vorteile(e));
        Assert.DoesNotContain("627", e["hinweise"]!.ToJsonString() + e["rechenweg"]!.ToJsonString() + e["beleg"]!["zeilen"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Empty(Vorteile(await Frage(klein, 34)));
        Assert.Equal([(133m, 627.30m, 40.62m)], Vorteile(await Frage(new { laengeMm = 400, breiteMm = 400, staerkeMm = 20, teileJeZuschnitt = 4, werkstoff = "PE1000", sorte = "REIN", oberflaeche = "Gehobelt" }, 130)));
        // Sichtbar für jeden, der den Preis des Kunden sieht, auch ohne das Recht auf Konditionen.
        Assert.Single(Vorteile(await Post(av, Auskunft, new { zuschnitt = klein, menge = 33, kunde = "100002" })));

        // Was geliefert wird: die Zwischenstärke ist gehobelt, das Gewicht je Stück das nach dem Hobeln (9,3 × 18 ÷ 20 = 8,37 kg).
        string Text(JsonNode x) => x["ware"]!["text"]!.ToString();
        e = await Frage(new { laengeMm = 1000, breiteMm = 500, staerkeMm = 18, werkstoff = "PE1000", sorte = "REIN", dickentoleranzMm = 0.2m, kante = "Gefast" }, 4);
        Assert.Equal("PE1000 REIN natur, Neuware, 1.000 × 500 (DIN ISO 2768-m) × 18 ± 0,2 mm, gehobelt, Kanten gefast", Text(e));
        Assert.Equal((4m, 0.5m, 8.37m, "Gehobelt"), (Zahl(e["ware"]!["stueck"]), Zahl(e["ware"]!["flaecheJeStueckM2"]), Zahl(e["ware"]!["kgJeStueck"]), e["ware"]!["oberflaeche"]!.ToString()));
        // 20 mm gibt es gehobelt (30000001) und pressblank (30000005): ohne Angabe wird gefragt, mit Angabe gilt der eigene Artikel.
        var zwanzig = new { laengeMm = 400, breiteMm = 400, staerkeMm = 20, werkstoff = "PE1000", sorte = "REIN" };
        Assert.Equal("Die Oberfläche angeben: gehobelt oder pressblank.", (await Frage(zwanzig, 1))["keinPreis"]!.ToString());
        e = await Frage(new { laengeMm = 400, breiteMm = 400, staerkeMm = 20, werkstoff = "PE1000", sorte = "REIN", oberflaeche = "Pressblank" }, 1);
        Assert.Equal(("30000005", "PE1000 REIN natur, Neuware, 400 × 400 (DIN ISO 2768-m) × 20 −0/+4 mm, pressblank"), (e["zuschnitt"]!["platte"]!.ToString(), Text(e)));
        Assert.Contains("eigenen Artikel", (await Frage(new { laengeMm = 400, breiteMm = 400, oberflaeche = "Pressblank" }, 1, artikel: "30000001"))["keinPreis"]!.ToString(), StringComparison.Ordinal);
        Assert.StartsWith("PE500 Schwarz-Bunt schwarz, Regenerat, ", Text(await Frage(bunt, 2)), StringComparison.Ordinal);
        // Standardzuschnitt mit Endstärke 18 mm: dieselben Angaben aus dem Artikelstamm. 400 × 400 × 18 = 2.880 cm³ × 0,93 = 2,6784 kg.
        e = await Post(c, Auskunft, new { artikel = "40000002", menge = 3, einheit = "STK" });
        Assert.Equal(("PE1000 REIN natur, Neuware, 400 × 400 (DIN ISO 2768-m) × 18 ± 0,2 mm, gehobelt", 3m), (Text(e), Zahl(e["ware"]!["stueck"])));
        Assert.Equal(2.6784m, Zahl(e["ware"]!["kgJeStueck"]), 3);

        Assert.Equal("Die Sorte angeben: REIN, Schwarz.", (await Frage(new { laengeMm = 100, breiteMm = 100, staerkeMm = 20, werkstoff = "PE1000" }, 1))["keinPreis"]!.ToString());
        // Neuware ist bindend, mit gesuchter und mit vorgegebener Platte; die Sorten zur Wahl sind nur noch die aus Neuware.
        e = await Frage(new { laengeMm = 400, breiteMm = 400, staerkeMm = 20, werkstoff = "PE1000", sorte = "Schwarz", rezyklat = "Neuware", oberflaeche = "Gehobelt" }, 1);
        Assert.Equal((null, "Die Sorte Schwarz ist Regenerat, verlangt ist Neuware.", "30000001"), (e["preis"], e["keinPreis"]!.ToString(), e["vorschlag"]!["platte"]!.ToString()));
        e = await Frage(new { laengeMm = 400, breiteMm = 400, rezyklat = "Neuware", oberflaeche = "Gehobelt" }, 1, artikel: "30000003");
        Assert.Equal((null, "Die Platte 30000003 ist Regenerat, verlangt ist Neuware.", "30000001"), (e["preis"], e["keinPreis"]!.ToString(), e["vorschlag"]!["platte"]!.ToString()));
        Assert.Equal("Die Platte 30000001 ist REIN, verlangt ist Schwarz.", (await Frage(new { laengeMm = 400, breiteMm = 400, sorte = "Schwarz" }, 1, artikel: "30000001"))["keinPreis"]!.ToString());
        Assert.Equal("30000001", (await Frage(new { laengeMm = 400, breiteMm = 400, staerkeMm = 20, werkstoff = "PE1000", rezyklat = "Neuware", oberflaeche = "Gehobelt" }, 1))["zuschnitt"]!["platte"]!.ToString());
        Assert.Contains("Plattenformat", (await Frage(new { laengeMm = 4000, breiteMm = 500 }, 1, artikel: "30000001"))["hinweise"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Contains("nicht gehobelt", (await Frage(new { laengeMm = 100, breiteMm = 100, staerkeMm = 18 }, 1, artikel: "30000005"))["keinPreis"]!.ToString(), StringComparison.Ordinal);
        Assert.Contains("keine Platte", (await Frage(new { laengeMm = 100, breiteMm = 100 }, 1, artikel: "40000001"))["keinPreis"]!.ToString(), StringComparison.Ordinal);
        var fehler = await Post(c, Auskunft, new { zuschnitt = new { laengeMm = 0 }, menge = 1.5m }, HttpStatusCode.BadRequest);
        Assert.Equal(["menge", "zuschnitt.breiteMm", "zuschnitt.laengeMm", "zuschnitt.staerkeMm", "zuschnitt.werkstoff"], fehler["errors"]!.AsObject().Select(f => f.Key).Order(StringComparer.Ordinal));
    }

    [DatenbankFact]
    public async Task Regeln_Rundung_und_Mindestauftragswert_wirken()
    {
        const string R = "/api/preise/regeln";
        await db.MandantAnlegenAsync("796");
        using var admin = db.Client("796");
        await MaterialAsync(admin);
        var artikel = await PlatteAsync(admin);
        var kunde = await Post(admin, "/api/partner", new { name = "Beispiel Regeln GmbH" }, HttpStatusCode.Created);
        var nummer = kunde["nummer"]!.ToString();
        // 1 kg kostet 6,00 €; je Position mindestens 60 €.
        await Freigegeben(admin, Liste(null, Heute.AddDays(-5), null, new { werkstoff = "PE1000", sorte = "REIN", form = "Platte", dickeVon = 1, dickeBis = 100, basis = "KG", mindestpreis = 60m, staffel = new[] { new { abMenge = 0m, preis = 6m } } }));
        async Task<JsonNode> Frage(decimal menge, string? k = null) => await Post(admin, Auskunft, new { artikel, kunde = k, menge, einheit = "KG" });

        var e = await Frage(5m);
        Assert.Equal((6m, 60m, 60m), (Betrag(e), Zahl(e["preis"]!["positionswert"]), Zahl(e["preis"]!["mindestpreis"])));
        // 30 kg × 6,00 = 180 € → 70 € bis zum Standard von 250 €.
        e = await Frage(30m, nummer);
        Assert.Equal([("Mindermenge", 70m)], Zeilen(e));
        Assert.Equal(250m, Zahl(e["beleg"]!["summe"]));

        // Eigener Wert des Kunden, dann 0 = keiner: beides aus dem Kundenstamm, ohne Regel hier.
        async Task Mindestwert(decimal wert)
        {
            var p = await Get(admin, $"/api/partner/{kunde["id"]}");
            p["rollen"]![0]!["mindestauftragswertEuro"] = wert;
            await Put(admin, $"/api/partner/{kunde["id"]}", p);
        }
        await Mindestwert(400m);
        Assert.Equal([("Mindermenge", 220m)], Zeilen(await Frage(30m, nummer)));
        await Mindestwert(0m);
        Assert.Empty(Zeilen(await Frage(30m, nummer)));

        // Zuschlag 0,35 €/kg für alle, Kunde ausgenommen.
        var regel = new { art = "Materialteuerung", bezug = "JeKg", wert = 0.35m, kunde = (string?)null, werkstoff = "PE1000", gueltigAb = Heute };
        var zugleich = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => admin.PostAsJsonAsync(U(R), regel)));
        Assert.Equal(1, zugleich.Count(a => a.StatusCode == HttpStatusCode.Created));
        Assert.Equal(4, zugleich.Count(a => a.StatusCode == HttpStatusCode.BadRequest));
        Assert.Equal([("Materialteuerung", 10.50m)], Zeilen(await Frage(30m)));
        var ausnahme = await Post(admin, R, regel with { wert = 0m, kunde = nummer }, HttpStatusCode.Created);
        Assert.Equal((nummer, "Beispiel Regeln"), (ausnahme["kunde"]!.ToString(), ausnahme["kundenname"]!.ToString()));
        Assert.Empty(Zeilen(await Frage(30m, nummer)));

        // Im Preis statt im Beleg: 6,00 + 0,35 = 6,35 €.
        var satz = (await Get(admin, R)).AsArray().Single(r => r!["kunde"] is null)!;
        satz = await Put(admin, $"{R}/{satz["id"]}", Mit(satz, x => x["imBeleg"] = false));
        e = await Frage(30m);
        Assert.Equal(6.35m, Betrag(e));
        Assert.Empty(Zeilen(e));
        await Put(admin, $"{R}/{satz["id"]}", Mit(satz, x => x["version"] = 1), HttpStatusCode.Conflict);

        // Rundung auf 10 Cent und Pauschale statt Auffüllen.
        var einstellung = await Put(admin, "/api/preise/einstellung", new { abgelaufenesKundenblatt = "Standardpreis", basisvorgabe = "KG", rundung = "ZehnCent", mindermenge = "Pauschale", mindermengenpauschale = 25m, version = 0 });
        Assert.Equal(6.40m, Betrag(await Frage(30m)));
        await Mindestwert(250m);
        Assert.Equal([("Mindermenge", 25m)], Zeilen(await Frage(30m, nummer)));
        Assert.NotNull((await Put(admin, "/api/preise/einstellung", Mit(einstellung, x => x["mindermengenpauschale"] = null), HttpStatusCode.BadRequest))["errors"]!["mindermengenpauschale"]);
        await Put(admin, "/api/preise/einstellung", Mit(einstellung, x => x["rundung"] = "Cent"));
        Assert.Contains("ZehnCent", (await Get(admin, "/api/preise/einstellung/aenderungen")).ToJsonString(), StringComparison.Ordinal);
        Assert.Contains("0.35", (await Get(admin, $"{R}/{satz["id"]}/aenderungen")).ToJsonString(), StringComparison.Ordinal);

        // Prüfung, Löschschutz, Löschen.
        var felder = (await Post(admin, R, new { art = "Energie", wert = -1, kunde = "999999", werkstoff = "XX1" }, HttpStatusCode.BadRequest))["errors"]!.AsObject().Select(f => f.Key).ToList();
        Assert.Equal(["bezug", "gueltigAb", "kunde", "werkstoff", "wert"], felder.Order(StringComparer.Ordinal));
        kunde = await Get(admin, $"/api/partner/{kunde["id"]}");
        Assert.Contains("1 Zuschlagsregel", (await Lies(await admin.DeleteAsync(U($"/api/partner/{kunde["id"]}?version={V(kunde)}")), HttpStatusCode.Conflict)).ToJsonString(), StringComparison.Ordinal);
        // Ein Werkstoff ohne Artikel, den nur eine Regel nennt.
        var werkstoff = await Post(admin, "/api/material/werkstoffe", new { nummer = "PE500", bezeichnung = "PE500", art = "Kunststoff", dichteGcm3 = 0.95m }, HttpStatusCode.Created);
        await Post(admin, R, new { art = "Materialteuerung", bezug = "JeKg", wert = 0.10m, werkstoff = "PE500", gueltigAb = Heute }, HttpStatusCode.Created);
        Assert.Contains("Materialteuerungszuschlag ab", (await Lies(await admin.DeleteAsync(U($"/api/material/werkstoffe/{werkstoff["id"]}?version={V(werkstoff)}")), HttpStatusCode.Conflict)).ToJsonString(), StringComparison.Ordinal);
        await Lies(await admin.DeleteAsync(U($"{R}/{ausnahme["id"]}?version=7")), HttpStatusCode.Conflict);
        await Lies(await admin.DeleteAsync(U($"{R}/{ausnahme["id"]}?version=1")), HttpStatusCode.NoContent);

        // Ein anderer Mandant sieht nichts davon.
        await db.MandantAnlegenAsync("797");
        using var fremd = db.Client("797");
        Assert.Empty((await Get(fremd, R)).AsArray());
        await Put(fremd, $"{R}/{satz["id"]}", satz, HttpStatusCode.NotFound);
    }

    [DatenbankFact]
    public async Task Migration_vom_vorigen_Stand_behaelt_Listen_und_Einstellung()
    {
        var eigen = new DatenbankFixture();
        await eigen.InitializeAsync();
        try
        {
            var typ = typeof(TwErp.Preise.PreiseModule).Assembly.GetType("TwErp.Preise.Persistenz.PreiseDbContext", throwOnError: true)!;
            await using var scope = eigen.Factory.Services.CreateAsyncScope();
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261223061112_Anfang");
            Assert.Equal(0, await eigen.ZaehleAsync("select count(*) from information_schema.tables where table_schema = '{p}preise' and table_name = 'regel'"));
            await eigen.AusfuehrenAsync("insert into {p}preise.einstellung (id, mandant_nummer, abgelaufenes_kundenblatt, freigabe_durch_andere, basisvorgabe, geaendert_am, version) values (gen_random_uuid(), '900', 'Weitergelten', true, 'M2', now(), 3)");
            await wanderer.MigrateAsync();

            using var admin = eigen.Client();
            var e = await Get(admin, "/api/preise/einstellung");
            Assert.Equal(("Weitergelten", true, "M2", "Cent", "Auffuellen", 3),
                (e["abgelaufenesKundenblatt"]!.ToString(), e["freigabeDurchAndere"]!.GetValue<bool>(), e["basisvorgabe"]!.ToString(), e["rundung"]!.ToString(), e["mindermenge"]!.ToString(), V(e)));
            Assert.Equal(4, V(await Put(admin, "/api/preise/einstellung", e)));
            var l = await Get(admin, $"{L}/nummer/500000");
            Assert.Equal((7, null), (l["zeilen"]!.AsArray().Count, l["zeilen"]![0]!["mindestpreis"]));
            Assert.Equal(6.80m, Betrag(await Post(admin, Auskunft, new { artikel = "30000001", menge = 1m, einheit = "KG" })));
            Assert.Empty((await Get(admin, "/api/preise/regeln")).AsArray());
        }
        finally
        {
            await eigen.DisposeAsync();
        }
    }

    /// <summary>Konzept Abschnitt 11: 200 Kundenblätter mit 50.000 Zeilen, Preis für eine Position unter 50 ms im Median.</summary>
    [DatenbankFact]
    public async Task Auskunft_bleibt_bei_vollem_Bestand_schnell()
    {
        await db.AusfuehrenAsync("""
            insert into {p}preise.preisliste (id, mandant_nummer, nummer, versionsnummer, bezeichnung, preisart, kunde, waehrung, gueltig_ab, status, erstellt_von, geaendert_von, erstellt_am, geaendert_am, version)
            select gen_random_uuid(), '900', (700000 + i)::text, 1, 'Last', 'Verkauf', case when i % 4 = 0 then '100004' else (800000 + i)::text end, 'EUR', '2026-01-01', 'Freigegeben', 'Test', 'Test', now(), now(), 1 from generate_series(1, 200) i;
            insert into {p}preise.preiszeile (id, liste_id, nr, werkstoff, sorte, form, dicke_von, dicke_bis, basis, preismenge, staffel)
            select gen_random_uuid(), l.id, z, 'PE1000', 'REIN', 'Platte', z, z, 'KG', 1, '[{"abMenge":0,"preis":5.5},{"abMenge":100,"preis":5}]' from {p}preise.preisliste l, generate_series(1, 250) z where l.bezeichnung = 'Last';
            """);
        try
        {
            using var c = db.Client();
            var frage = new { artikel = "30000001", kunde = "100004", menge = 1m, einheit = "KG" };
            Assert.Equal(5.50m, Betrag(await Post(c, Auskunft, frage)));
            await PruefeAuskunftAsync(db, c, ausgabe, frage);
        }
        finally
        {
            await db.AusfuehrenAsync("delete from {p}preise.preisliste where bezeichnung = 'Last'");
        }
    }

    /// <summary>
    /// Grenzen für 200 Listen mit 50.000 Zeilen, davon 50 Blätter des Kunden mit 12.500 Zeilen. Gemessen (23.12.2026): 20 Befehle, 511 bis 617 Seiten, 131 bis 226 Zeilen,
    /// Verhältnis 2,7 bis 3,4 mit und ohne Nebenlast. Ein Durchsuchen der ganzen Zeilentabelle liest rund 1.500 Seiten, eine Abfrage je Blatt schickt 50 Befehle mehr.
    /// Geprüft wird erst mit der Statistik von vor dem Befüllen, dann mit frischer.
    /// </summary>
    internal static async Task PruefeAuskunftAsync(DatenbankFixture db, HttpClient c, ITestOutputHelper ausgabe, object frage)
    {
        foreach (var statistik in (string[])["alt", "frisch"])
        {
            if (statistik == "frisch")
            {
                await db.AusfuehrenAsync("analyze {p}preise.preisliste; analyze {p}preise.preiszeile; analyze {p}preise.vereinbarung");
            }
            var aufwand = await Abfragemesser.MessenAsync(db, c, x => Post(x, Auskunft, frage));
            ausgabe.WriteLine($"Statistik {statistik}: {aufwand}");
            Assert.True(aufwand is { Befehle: <= 22, Seiten: <= 900, Geliefert: <= 350, Uebersetzt: 0 }, $"Statistik {statistik}: {aufwand}");
        }
        // Was die Datenbank nicht zeigt: die Rechnung im Host. Bezug ist dieselbe Auskunft ohne Kunden, also ohne die 50 Blätter.
        var ohneKunde = new { artikel = "30000001", menge = 1m, einheit = "KG" };
        var verhaeltnis = await Zeitvergleich.VerhaeltnisAsync(() => Post(c, Auskunft, frage), () => Post(c, Auskunft, ohneKunde), ausgabe);
        Assert.True(verhaeltnis < 8, $"50 Blätter kosten das {verhaeltnis:0.0}-fache einer Auskunft ohne Blätter.");
    }

    /// <summary>
    /// Der eingebaute Speicher von EF war mit wenigen hundert Abfragen voll; danach übersetzte der Host jede Abfrage bei jedem Aufruf neu, und die Auskunft
    /// brauchte 500 bis 1.000 ms statt 50.
    /// </summary>
    [DatenbankFact]
    public async Task Abfragen_bleiben_uebersetzt_auch_wenn_der_Host_zweitausend_andere_kennt()
    {
        using var c = db.Client();
        var frage = new { artikel = "30000001", kunde = "100004", menge = 1m, einheit = "KG" };
        await Post(c, Auskunft, frage);
        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
            for (var i = 0; i < 2000; i++)
            {
                // Eine Konstante im Ausdruck macht jede Abfrage zu einer eigenen.
                var m = Expression.Parameter(typeof(MandantEintrag), "m");
                _ = kern.Mandanten.Where(Expression.Lambda<Func<MandantEintrag, bool>>(Expression.Equal(Expression.Property(m, nameof(MandantEintrag.Nummer)), Expression.Constant($"x{i}")), m)).ToQueryString();
            }
        }

        // Ohne neues Warmlaufen: Es würde verdecken, dass die Abfragen verdrängt waren.
        Assert.Equal(0, (await Abfragemesser.MessenAsync(db, c, x => Post(x, Auskunft, frage))).Uebersetzt);
    }

    [DatenbankFact]
    public async Task Vertrag_fuer_andere_Module_liefert_denselben_Preis()
    {
        await using var scope = db.Factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<MandantKontext>().Setze("900");
        var e = await scope.ServiceProvider.GetRequiredService<IPreisAuskunft>().PreisAsync(new(new(2027, 3, 15), new Menge(4, "KG"), "30000001", "100001"));
        Assert.Equal((6.50m, 26.00m), (e.Preis!.Betrag, e.Preis.Positionswert));
    }

    private static async Task MaterialAsync(HttpClient c) => await Post(c, "/api/material/werkstoffe", new { nummer = "PE1000", bezeichnung = "PE1000", art = "Kunststoff", dichteGcm3 = 0.93m }, HttpStatusCode.Created);

    private static async Task<string> PlatteAsync(HttpClient c) =>
        (await Post(c, "/api/material/artikel", new { vorlage = "pressplatte", bezeichnung = "Platte", werkstoff = "PE1000", sorte = "REIN", farbe = "natur", mass1 = 20m, laenge = 1000m, breite = 1000m, basiseinheit = "KG", lagereinheit = "STK" }, HttpStatusCode.Created))["nummer"]!.ToString();
}
