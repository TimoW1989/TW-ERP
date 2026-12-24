using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TwErp.Kernel.Sicherheit;
using TwErp.Preise.Contracts;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Materialpreise (VK16) gegen PostgreSQL: Übernahme der Richtpreise mit Rücknahme, gleiche Ergebnisse vorher und nachher, Meldungen in der Kalkulation und dass ohne Kostenrecht nichts herauskommt.
/// </summary>
public sealed class EinsatzpreiseDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string E = "/api/preise/einsatz";
    private const string K = "/api/kalkulation";

    private static readonly DateOnly Heute = DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Die sieben Richtpreise, die der Demomandant bis Welle 7 hatte.</summary>
    private static readonly (string Werkstoff, decimal Preis)[] Altwerte = [("1.0038", 1.10m), ("1.0503", 1.35m), ("1.4301", 4.20m), ("EN AW-6082", 4.60m), ("PE1000", 5.00m), ("PE500", 4.10m), ("PP-H", 3.90m)];

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Get(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.GetAsync(U(pfad)), erwartet);

    private static async Task<JsonNode> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PostAsJsonAsync(U(pfad), inhalt), erwartet);

    private static async Task<JsonNode> Put(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PutAsJsonAsync(U(pfad), inhalt), erwartet);

    private static string T(JsonNode? n, string feld) => n![feld]?.ToString() ?? "";

    private static decimal D(JsonNode? n, string feld) => n![feld]!.GetValue<decimal>();

    private static int V(JsonNode n) => n["version"]!.GetValue<int>();

    private static string Kanonisch(JsonNode? n) => n switch
    {
        JsonObject o => "{" + string.Join(',', o.Select(p => $"{p.Key}:{Kanonisch(p.Value)}")) + "}",
        JsonArray a => "[" + string.Join(',', a.Select(Kanonisch)) + "]",
        JsonValue v when v.GetValueKind() == JsonValueKind.Number => v.GetValue<decimal>().ToString("G29", System.Globalization.CultureInfo.InvariantCulture),
        null => "null",
        _ => n.ToJsonString(),
    };

    /// <summary>Stand einer Installation vor Welle 8: Richtpreise in der Kalkulation, nichts im Modul Preise.</summary>
    private Task AltstandAsync() => db.AusfuehrenAsync("delete from \"{p}preise\".einsatzpreis; delete from \"{p}preise\".einsatzuebernahme; delete from \"{p}kalkulation\".materialrichtpreis; "
        + "insert into \"{p}kalkulation\".materialrichtpreis (id, mandant_nummer, werkstoff, preis_euro, stand, geaendert_am, version) values "
        + string.Join(", ", Altwerte.Select(a => FormattableString.Invariant($"(gen_random_uuid(), '900', '{a.Werkstoff}', {a.Preis}, current_date - 20, now(), 1)"))));

    private static object Auftrag(string? sichtbar, decimal? wert) => new { zeilen = new[] { new { werkstoff = sichtbar, preis = wert, stand = Heute } } };

    private static async Task<JsonNode> UebernehmenAsync(HttpClient c)
    {
        var vorschau = await Get(c, E + "/uebernahme");
        return await Post(c, E + "/uebernahme", new { zeilen = vorschau["zeilen"] });
    }

    /// <summary>Gleitleiste, vier je Zuschnitt 520 × 180 aus der 20-mm-Platte: 1,74096 kg und 0,0936 m² je Zuschnitt.</summary>
    private static JsonObject Gleitleiste(string bezeichnung, string? artikel = null, string werkstoff = "PE1000", decimal? preis = null, string herkunft = "Manuell", string einheit = "KG") => new()
    {
        ["bezeichnung"] = bezeichnung,
        ["losgroesse"] = 50,
        ["materialeinzelkostenJeStueck"] = 0m,
        ["arbeitsgaenge"] = new JsonArray(new JsonObject { ["nummer"] = "0010", ["bezeichnung"] = "Sägen", ["ruestzeitMin"] = 10m, ["stueckzeitMin"] = 2m, ["stundensatzEuro"] = 60m }),
        ["einmalkosten"] = new JsonArray(),
        ["saetze"] = new JsonArray(),
        ["teil"] = new JsonObject { ["ohneArtikel"] = true },
        ["materialpositionen"] = new JsonArray(new JsonObject
        {
            ["bezeichnung"] = "Zuschnitt",
            ["artikel"] = artikel,
            ["werkstoff"] = werkstoff,
            ["form"] = "Platte",
            ["mass1"] = 20m,
            ["laenge"] = 520m,
            ["breite"] = 180m,
            ["teileJeZuschnitt"] = 4,
            ["einheit"] = einheit,
            ["preisEuro"] = preis,
            ["preisherkunft"] = herkunft,
        }),
        ["staffelmengen"] = new JsonArray(10, 200),
    };

    private static JsonNode Material(JsonNode k) => k["auftrag"]!["materialpositionen"]![0]!;

    private static async Task<Dictionary<string, string>> AlleErgebnisseAsync(HttpClient c)
    {
        var ergebnisse = new Dictionary<string, string>();
        foreach (var z in (await Get(c, K + "?anzahl=200")).Zeilen())
        {
            var k = await Get(c, $"{K}/{T(z, "id")}");
            var auftrag = k["auftrag"]!;
            var name = $"{T(k, "nummer")}/{T(k, "versionsnummer")}";
            ergebnisse[name + " gesichert"] = Kanonisch(k["ergebnis"]);
            ergebnisse[name + " gerechnet"] = Kanonisch(await Post(c, K + "/berechnen", auftrag));
            ergebnisse[name + " Staffel"] = Kanonisch(await Post(c, K + "/staffel?losgroessen=1&losgroessen=10&losgroessen=50&losgroessen=333&losgroessen=5000", auftrag));
            // Preise, die aus dem Stamm kommen, noch einmal holen lassen.
            foreach (var m in auftrag["materialpositionen"]?.AsArray() ?? [])
            {
                if (T(m, "preisherkunft") != "Manuell")
                {
                    m!["preisEuro"] = null;
                }
            }
            ergebnisse[name + " neu geholt"] = Kanonisch(await Post(c, K + "/berechnen", auftrag));
        }
        return ergebnisse;
    }

    /// <summary>Alle Demokalkulationen und je Werkstoff mit Richtpreis eine eigene: vor und nach der Übernahme bis zur letzten Stelle gleich.</summary>
    [DatenbankFact]
    public async Task Uebernahme_aendert_keine_Kalkulation_und_laesst_sich_zuruecknehmen()
    {
        // Nur die Demokalkulationen, nicht die der anderen Tests.
        using (var admin = db.Client())
        {
            await Lies(await admin.PostAsync(U("/api/system/demo/zuruecksetzen"), null), HttpStatusCode.OK);
        }
        await AltstandAsync();
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        foreach (var (w, _) in Altwerte)
        {
            var k = await Post(c, K, Gleitleiste("Vergleich " + w, werkstoff: w), HttpStatusCode.Created);
            Assert.Equal("Richtpreis", T(Material(k), "preisherkunft"));
        }
        var vorher = await AlleErgebnisseAsync(c);
        Assert.True(vorher.Count >= 4 * (Altwerte.Length + 4), $"nur {vorher.Count} Ergebnisse");

        // Solange die Altwerte gelten, gibt es in VK16 nichts zu pflegen.
        await Post(c, E, new { werkstoff = "PE1000", preis = 9m }, HttpStatusCode.Conflict);
        var vorschau = await Get(c, E + "/uebernahme");
        Assert.Equal(Altwerte, vorschau["zeilen"]!.AsArray().Select(z => (T(z, "werkstoff"), D(z, "preis"))).ToArray());
        Assert.True(vorschau["offen"]!.GetValue<bool>());
        // Ein Wert, der sich nach der Vorschau geändert hat, verhindert den Lauf.
        await Post(c, E + "/uebernahme", Auftrag("PE1000", 5m), HttpStatusCode.Conflict);
        var alt = (await Get(c, K + "/richtpreise")).AsArray().Single(z => T(z, "werkstoff") == "PE1000")!;
        Assert.False(alt["gesperrt"]!.GetValue<bool>());
        await Put(c, K + "/richtpreise/PE1000", new { preisEuro = 5.01m, stand = T(alt, "stand"), version = V(alt) });
        await Post(c, E + "/uebernahme", new { zeilen = vorschau["zeilen"] }, HttpStatusCode.Conflict);
        await Put(c, K + "/richtpreise/PE1000", new { preisEuro = 5m, stand = T(alt, "stand"), version = V(alt) + 1 });

        var lauf = (await UebernehmenAsync(c))["lauf"]!;
        Assert.Equal((Altwerte.Length, ""), (lauf["anzahl"]!.GetValue<int>(), T(lauf, "gesperrt")));
        Assert.Equal(vorher, await AlleErgebnisseAsync(c));
        var abgleich = await Post(c, K, Gleitleiste("Danach"), HttpStatusCode.Created);
        Assert.Equal(("Materialpreis", 5m, "Materialpreis PE1000 ab " + Heute.AddDays(-20).ToString("dd.MM.yyyy", null), Heute.ToString("yyyy-MM-dd", null)),
            (T(Material(abgleich), "preisherkunft"), D(Material(abgleich), "preisEuro"), T(Material(abgleich), "preisnachweis"), T(Material(abgleich), "preisstichtag")));

        // KA13 bleibt lesbar, aber fest: eine Quelle.
        alt = (await Get(c, K + "/richtpreise")).AsArray().Single(z => T(z, "werkstoff") == "PE1000")!;
        Assert.Equal((5m, true), (D(alt, "richtpreisEuro"), alt["gesperrt"]!.GetValue<bool>()));
        await Put(c, K + "/richtpreise/PE1000", new { preisEuro = 6m, version = V(alt) }, HttpStatusCode.Conflict);
        await Post(c, E + "/uebernahme", new { zeilen = vorschau["zeilen"] }, HttpStatusCode.Conflict);

        // Zurücknehmen: Die Altwerte gelten wieder, die Ergebnisse bleiben.
        var zurueck = await Post(c, $"{E}/uebernahme/{T(lauf, "id")}/zuruecknehmen", new { version = V(lauf) });
        Assert.True(zurueck["offen"]!.GetValue<bool>());
        Assert.Empty((await Get(c, E)).Zeilen());
        await Post(c, $"{E}/uebernahme/{T(lauf, "id")}/zuruecknehmen", new { version = V(lauf) + 1 }, HttpStatusCode.Conflict);

        // Ein zweiter Lauf geht; nach einer Änderung lässt er sich nicht mehr zurücknehmen.
        lauf = (await UebernehmenAsync(c))["lauf"]!;
        await Post(c, E, new { werkstoff = "PE1000", preis = 5.50m, gueltigAb = Heute.AddDays(3) }, HttpStatusCode.Created);
        Assert.Contains("gingen sie verloren", T((await Post(c, $"{E}/uebernahme/{T(lauf, "id")}/zuruecknehmen", new { version = V(lauf) }, HttpStatusCode.Conflict)), "detail"), StringComparison.Ordinal);
    }

    private async Task<string> NeuerWerkstoffAsync()
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var nummer = "T" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await Post(av, "/api/material/werkstoffe", new { nummer, bezeichnung = "Testwerkstoff " + nummer, art = "Kunststoff", dichteGcm3 = 0.93m }, HttpStatusCode.Created);
        return nummer;
    }

    private async Task NeueWeltAsync() => await db.AusfuehrenAsync("delete from \"{p}kalkulation\".materialrichtpreis");

    /// <summary>
    /// Von Hand: 0,52 × 0,18 m = 0,0936 m² × 186,00 €/m² = 17,4096 € je Zuschnitt; 1,74096 kg × 10,00 €/kg = 17,4096 €. 13 Zuschnitte für 50 Teile = 226,3248 €.
    /// </summary>
    [DatenbankFact]
    public async Task Preis_je_Quadratmeter_rechnet_in_jeder_Einheit_dasselbe()
    {
        await NeueWeltAsync();
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        var w = await NeuerWerkstoffAsync();
        await Post(c, E, new { werkstoff = w, form = "Platte", dickeVon = 15m, dickeBis = 25m, einheit = "M2", preis = 186m }, HttpStatusCode.Created);
        foreach (var (einheit, preis) in new[] { ("KG", 10m), ("M2", 186m), ("STK", 17.4096m) })
        {
            var k = await Post(c, K, Gleitleiste("Fläche " + einheit, werkstoff: w, einheit: einheit), HttpStatusCode.Created);
            Assert.Equal((preis, 226.3248m), (D(Material(k), "preisEuro"), D(k["ergebnis"]!["material"]![0], "kostenJeLos")));
            Assert.False(k["materialabgleich"]![0]!["abweichung"]!.GetValue<bool>());
        }
        // Beim Wählen des Materials die Einheit, in der der Preis gepflegt ist.
        var frage = new JsonObject { ["positionen"] = Gleitleiste("x", werkstoff: w)["materialpositionen"]!.DeepClone(), ["eigeneEinheit"] = true };
        var antwort = (await Post(c, K + "/materialpreise", frage))[0]!;
        Assert.Equal(("M2", 186m), (T(antwort, "einheit"), D(antwort, "preisEuro")));
        // Andere Dicke: kein Preis, und die Meldung sagt es.
        var duenn = Gleitleiste("dünn", werkstoff: w);
        duenn["materialpositionen"]![0]!["mass1"] = 10m;
        Assert.Contains($"Materialposition 1: Der Preis fehlt. Für {w} gibt es keinen Materialpreis.", (await Post(c, K, duenn, HttpStatusCode.BadRequest)).ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), StringComparison.Ordinal);
    }

    /// <summary>
    /// Platte 2050 × 1020 × 20 mm: 38,8926 kg. 217,80 € je Stk ÷ 38,8926 = 5,600037 €/kg statt der 5,00 € des Werkstoffs. 13 Zuschnitte zu 1,74096 kg = 22,63248 kg × 5,600037 = 126,7427 €.
    /// </summary>
    [DatenbankFact]
    public async Task Preis_je_Platte_gilt_auch_fuer_den_Zuschnitt_daraus()
    {
        await NeueWeltAsync();
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        using var admin = db.Client();
        var w = await NeuerWerkstoffAsync();
        var artikel = T(await Post(admin, "/api/material/artikel", new { vorlage = "pressplatte", bezeichnung = "Platte " + w, werkstoff = w, sorte = "REIN", farbe = "schwarz", mass1 = 20, laenge = 2050, breite = 1020, basiseinheit = "KG", lagereinheit = "STK" }, HttpStatusCode.Created), "nummer");
        await Post(c, E, new { werkstoff = w, preis = 5m }, HttpStatusCode.Created);
        await Post(c, E, new { artikel, einheit = "STK", preis = 217.80m }, HttpStatusCode.Created);
        var k = await Post(c, K, Gleitleiste("Platte je Stk", artikel, w), HttpStatusCode.Created);
        Assert.Equal((5.600037m, 126.7427m), (D(Material(k), "preisEuro"), Math.Round(D(k["ergebnis"]!["material"]![0], "kostenJeLos"), 4)));
        Assert.Contains($"Artikel {artikel}", T(Material(k), "preisnachweis"), StringComparison.Ordinal);
        // Nach dem Neuladen gilt derselbe Preis, ohne Hinweis auf einen allgemeineren.
        var abgleich = (await Get(c, $"{K}/{T(k, "id")}"))["materialabgleich"]![0]!;
        Assert.Equal((false, null), (abgleich["abweichung"]!.GetValue<bool>(), abgleich["preis"]!["hinweis"]));
    }

    [DatenbankFact]
    public async Task Geaenderter_und_abgelaufener_Preis_faellt_im_Entwurf_auf_und_aendert_nie_eine_freigegebene_Fassung()
    {
        await NeueWeltAsync();
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        var w = await NeuerWerkstoffAsync();
        var preis = await Post(c, E, new { werkstoff = w, preis = 4m, gueltigAb = Heute.AddDays(-10) }, HttpStatusCode.Created);
        async Task<JsonObject> Teil(string name)
        {
            var artikel = T(await Post(c, "/api/material/vorartikel", new { kunde = "Demokunde 10009", zeichnungsnummer = name + w, index = "A", bezeichnung = name, vorlage = "fraesteil", werkstoff = w }, HttpStatusCode.Created), "artikel");
            var auftrag = Gleitleiste(name + w, werkstoff: w);
            auftrag["teil"] = new JsonObject { ["artikel"] = artikel, ["index"] = "A" };
            return auftrag;
        }
        var fest = await Post(c, K, await Teil("Fest"), HttpStatusCode.Created);
        await Post(c, $"{K}/{T(fest, "id")}/freigeben", new { version = V(fest) });
        fest = await Get(c, $"{K}/{T(fest, "id")}");
        var offen = await Post(c, K, await Teil("Offen"), HttpStatusCode.Created);

        // Neuer Preis ab heute: Der Entwurf rechnet weiter mit 4,00 € und meldet es.
        var neu = await Post(c, E, new { werkstoff = w, preis = 4.5m, gueltigAb = Heute }, HttpStatusCode.Created);
        offen = await Get(c, $"{K}/{T(offen, "id")}");
        Assert.Equal((4m, true, 4.5m), (D(Material(offen), "preisEuro"), offen["materialabgleich"]![0]!["abweichung"]!.GetValue<bool>(), D(offen["materialabgleich"]![0]!["preis"], "preisEuro")));
        Assert.Contains("Materialpreis hat sich seit der Übernahme geändert", string.Join(' ', offen["fassung"]!["freigabewarnungen"]!.AsArray()), StringComparison.Ordinal);
        await Post(c, $"{K}/{T(offen, "id")}/freigeben", new { version = V(offen) }, HttpStatusCode.BadRequest);

        // Übernehmen ist Leeren und Sichern: 4,50 €.
        var auftrag = offen["auftrag"]!.DeepClone();
        auftrag["materialpositionen"]![0]!["preisEuro"] = null;
        offen = await Put(c, $"{K}/{T(offen, "id")}", new { version = V(offen), auftrag });
        Assert.Equal((4.5m, false), (D(Material(offen), "preisEuro"), offen["materialabgleich"]![0]!["abweichung"]!.GetValue<bool>()));

        // Der neue endet, der alte lebt nicht auf: Meldung statt 4,00 €.
        await Put(c, $"{E}/{T(neu, "id")}", new { einheit = "KG", preis = 4.5m, gueltigBis = Heute, version = 1 });
        await db.AusfuehrenAsync($"update \"{{p}}preise\".einsatzpreis set gueltig_ab = gueltig_ab - 2, gueltig_bis = gueltig_bis - 1 where werkstoff = '{w}'");
        offen = await Get(c, $"{K}/{T(offen, "id")}");
        Assert.Equal(4.5m, D(Material(offen), "preisEuro"));
        Assert.Contains("abgelaufen", T(offen["materialabgleich"]![0], "meldung"), StringComparison.Ordinal);
        Assert.Contains("abgelaufen", string.Join(' ', offen["fassung"]!["freigabewarnungen"]!.AsArray()), StringComparison.Ordinal);
        Assert.Contains("abgelaufen", (await Post(c, K, Gleitleiste("Neu " + w, werkstoff: w), HttpStatusCode.BadRequest)).ToJsonString(), StringComparison.Ordinal);

        var danach = await Get(c, $"{K}/{T(fest, "id")}");
        Assert.Equal(Kanonisch(fest["auftrag"]) + Kanonisch(fest["ergebnis"]) + Kanonisch(fest["schnappschuss"]), Kanonisch(danach["auftrag"]) + Kanonisch(danach["ergebnis"]) + Kanonisch(danach["schnappschuss"]));
        await Lies(await c.DeleteAsync(U($"{E}/{T(preis, "id")}?version=1")), HttpStatusCode.NoContent);
    }

    [DatenbankFact]
    public async Task Pflege_prueft_protokolliert_und_haelt_Mandanten_getrennt()
    {
        await NeueWeltAsync();
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var w = await NeuerWerkstoffAsync();
        var z = await Post(c, E, new { werkstoff = w, preis = 7.35m, preismenge = 1m, bemerkung = "Angebot Händler" }, HttpStatusCode.Created);
        Assert.Equal(("Gueltig", "KG", w), (T(z, "stand"), T(z, "einheit"), T(z, "material")));
        await Post(c, E, new { werkstoff = w, preis = 8m }, HttpStatusCode.BadRequest);
        await Post(c, E, new { werkstoff = "GIBTSNICHT", preis = 8m }, HttpStatusCode.BadRequest);
        await Post(c, E, new { artikel = "99999999", preis = 8m }, HttpStatusCode.BadRequest);
        await Post(c, E, new { werkstoff = w, preis = 0m, gueltigAb = Heute.AddDays(1) }, HttpStatusCode.BadRequest);
        await Post(av, E, new { werkstoff = w, preis = 8m, gueltigAb = Heute.AddDays(1) }, HttpStatusCode.Forbidden);
        z = await Put(c, $"{E}/{T(z, "id")}", new { einheit = "KG", preis = 7.45m, version = 1 });
        await Put(c, $"{E}/{T(z, "id")}", new { einheit = "KG", preis = 9m, version = 1 }, HttpStatusCode.Conflict);
        var protokoll = (await Get(av, $"{E}/{T(z, "id")}/aenderungen")).ToJsonString();
        Assert.Contains("7.35", protokoll, StringComparison.Ordinal);
        Assert.Contains("7.45", protokoll, StringComparison.Ordinal);
        Assert.Equal([T(z, "id")], (await Get(av, $"{E}?suche={w}")).Zeilen().Select(x => T(x, "id")));
        // Ein Werkstoff mit Materialpreis lässt sich nicht löschen; der Grund nennt keinen Betrag.
        var stoff = (await Get(av, "/api/material/werkstoffe")).AsArray().Single(x => T(x, "nummer") == w)!;
        var grund = (await Lies(await av.DeleteAsync(U($"/api/material/werkstoffe/{T(stoff, "id")}")), HttpStatusCode.Conflict)).ToJsonString();
        Assert.Contains("VK16", grund, StringComparison.Ordinal);
        Assert.DoesNotContain("7,45", grund, StringComparison.Ordinal);
        using var admin = db.Client();
        var nummer = "8" + Guid.NewGuid().ToString("N")[..2];
        await db.AusfuehrenAsync($"insert into \"{{p}}preise\".einsatzpreis (id, mandant_nummer, schluessel, protokollschluessel, werkstoff, einheit, preismenge, preis, gueltig_ab, geaendert_von, geaendert_am, version) values (gen_random_uuid(), '{nummer}', 'W|x|||', 'FREMD', 'FREMD', 'KG', 1, 1, current_date, 'x', now(), 1)");
        Assert.Empty((await Get(admin, E + "?suche=FREMD")).Zeilen());
    }

    /// <summary>VK16: Folgt ein neuer Preis, endet der alte am Tag davor, auch wenn er unbefristet eingetragen ist.</summary>
    [DatenbankFact]
    public async Task Alter_Preis_nennt_seinen_letzten_Tag_wenn_ein_neuer_folgt()
    {
        await NeueWeltAsync();
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        var w = await NeuerWerkstoffAsync();
        await Post(c, E, new { werkstoff = w, preis = 7m }, HttpStatusCode.Created);
        await Post(c, E, new { werkstoff = w, preis = 8m, gueltigAb = Heute.AddDays(10), gueltigBis = Heute.AddDays(12) }, HttpStatusCode.Created);
        await Post(c, E, new { werkstoff = w, preis = 9m, gueltigAb = Heute.AddDays(20) }, HttpStatusCode.Created);
        var zeilen = (await Get(c, $"{E}?suche={w}")).Zeilen().ToDictionary(z => z!["preis"]!.GetValue<decimal>(), z => (T(z, "gueltigBis"), T(z, "giltBis")));
        string Tag(int n) => Heute.AddDays(n).ToString("yyyy-MM-dd", null);
        Assert.Equal(("", Tag(9)), zeilen[7m]);
        Assert.Equal((Tag(12), Tag(12)), zeilen[8m]);
        Assert.Equal(("", ""), zeilen[9m]);
    }

    /// <summary>Ein auffälliger Preis, den niemand ohne Kostenrecht zu sehen bekommt, auf keinem Weg.</summary>
    [DatenbankFact]
    public async Task Ohne_Kostenrecht_erscheint_der_Preis_nirgends()
    {
        await NeueWeltAsync();
        using var c = db.Factory.Als(Systemrollen.Kalkulator);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var leser = db.Factory.Als(Systemrollen.NurLesen);
        var artikel = "30000001";
        var z = await Post(c, E, new { artikel, preis = 77.123457m, gueltigAb = Heute }, HttpStatusCode.Created);
        var k = await Post(c, K, Gleitleiste("Geheim", artikel), HttpStatusCode.Created);
        Assert.Equal(77.123457m, D(Material(k), "preisEuro"));
        await Put(c, $"{E}/{T(z, "id")}", new { einheit = "KG", preis = 77.223457m, version = 1 });

        var protokollleser = db.Factory.MitBerechtigungen(Kernberechtigungen.ProtokollSehen, "preise.liste.sehen", "kalkulation.kalkulation.sehen");
        foreach (var (wer, darfProtokoll) in new[] { (vertrieb, false), (leser, false), (protokollleser, true) })
        {
            await Get(wer, E, HttpStatusCode.Forbidden);
            await Get(wer, $"{E}/{T(z, "id")}/aenderungen", HttpStatusCode.Forbidden);
            await Get(wer, E + "/uebernahme", HttpStatusCode.Forbidden);
            await Get(wer, K + "/richtpreise", HttpStatusCode.Forbidden);
            var antworten = new List<string>();
            foreach (var pfad in new[]
            {
                "/api/preise/listen", "/api/preise/vereinbarungen", $"/api/preise/listen?suche={artikel}", $"{K}/{T(k, "id")}", $"{K}/{T(k, "id")}/aenderungen", $"{K}/{T(k, "id")}/freigabevorschau", K + "?suche=Geheim",
                K + "/materialauswahl", $"/api/material/artikel?nummer={artikel}", "/api/vorgang/aufgaben", "/api/vorgang/leitung", "/api/material/artikel?suche=77", "/api/preise/listen?suche=77", K + "?suche=77", "/api/system/protokoll", "/api/system/protokoll?modul=preise",
                "/api/system/protokoll?objektart=Materialpreis",
            })
            {
                var antwort = await wer.GetAsync(U(pfad));
                antworten.Add($"{pfad} {(int)antwort.StatusCode} {await antwort.Content.ReadAsStringAsync()}");
                Assert.True(antwort.StatusCode is HttpStatusCode.OK or HttpStatusCode.Forbidden, antworten[^1]);
                if (darfProtokoll && pfad.Contains("objektart", StringComparison.Ordinal))
                {
                    Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
                    Assert.Contains("Artikel 30000001", antworten[^1], StringComparison.Ordinal);
                }
            }
            foreach (var (pfad, inhalt) in new (string, object)[]
            {
                ("/api/preise/auskunft", new { artikel, menge = 1m, einheit = "KG", stichtag = Heute }), ("/api/preise/auskunft", new { artikel, menge = 1m, einheit = "KG", stichtag = Heute, preisart = "Einsatzmaterial" }),
                (K + "/berechnen", Gleitleiste("Probe", artikel)), (K + "/staffel?losgroessen=1", Gleitleiste("Probe", artikel)), (K + "/materialpreise", new { positionen = new[] { new { artikel, einheit = "KG" } } }),
            })
            {
                var antwort = await wer.PostAsJsonAsync(U(pfad), inhalt);
                antworten.Add($"{pfad} {(int)antwort.StatusCode} {await antwort.Content.ReadAsStringAsync()}");
            }
            // Das eigene Ergebnis der Kalkulation darf den Betrag ebenfalls nicht tragen; der Verkaufspreis enthält ihn nur verrechnet.
            Assert.All(antworten, a => Assert.DoesNotMatch(@"77[.,][12]2", a));
        }
        protokollleser.Dispose();
        // Zur Gegenprobe: Mit dem Recht steht er im Protokoll.
        using var admin = db.Client();
        Assert.Contains("77.223457", (await Get(admin, "/api/system/protokoll?objektart=Materialpreis")).ToJsonString(), StringComparison.Ordinal);
    }

    /// <summary>Leitplanke T4: Ohne das Modul Preise kommt der Preis von Hand, nichts bricht ab und kein Altwert rechnet still mit.</summary>
    [DatenbankFact]
    public async Task Ohne_Modul_Preise_rechnet_die_Kalkulation_mit_Preisen_von_Hand()
    {
        await AltstandAsync();
        await using var host = db.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.RemoveAll<IEinsatzpreisAuskunft>()));
        using var c = host.Als(Systemrollen.Kalkulator);
        Assert.Contains("Der Preis fehlt", (await Post(c, K, Gleitleiste("Ohne"), HttpStatusCode.BadRequest)).ToJsonString(), StringComparison.Ordinal);
        var k = await Post(c, K, Gleitleiste("Ohne", preis: 5m), HttpStatusCode.Created);
        Assert.Equal(("Manuell", 113.1624m), (T(Material(k), "preisherkunft"), D(k["ergebnis"]!["material"]![0], "kostenJeLos")));
        Assert.Null((await Post(c, K + "/materialpreise", new { positionen = Gleitleiste("x")["materialpositionen"] }))[0]);
        var alt = (await Get(c, K + "/richtpreise")).AsArray().Single(z => T(z, "werkstoff") == "PE1000")!;
        Assert.Equal((5m, true), (D(alt, "richtpreisEuro"), alt["gesperrt"]!.GetValue<bool>()));
    }

    [DatenbankFact]
    public async Task Zuruecksetzen_des_Demomandanten_beginnt_mit_Materialpreisen_ohne_Altwerte()
    {
        await AltstandAsync();
        using var admin = db.Client();
        await Lies(await admin.PostAsync(U("/api/system/demo/zuruecksetzen"), null), HttpStatusCode.OK);
        Assert.Equal(Altwerte, (await Get(admin, E)).Zeilen().Select(z => (T(z, "material"), D(z, "preis"))).ToArray());
        Assert.False((await Get(admin, E + "/uebernahme"))["offen"]!.GetValue<bool>());
        Assert.All((await Get(admin, K + "/richtpreise")).AsArray(), z => Assert.Null(z!["richtpreisEuro"]));
    }
}
