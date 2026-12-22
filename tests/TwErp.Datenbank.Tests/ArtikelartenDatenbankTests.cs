using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Artikelarten und Nummernvergabe (Paket N2) gegen PostgreSQL. Eigene Fixture.</summary>
public sealed class ArtikelartenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string A = "/api/material/artikel";

    private static readonly string[] JeArt = ["granulat", "stange", "pressplatte", "zuschnitt", "drehteil", "montagebaugruppe", "handelsware", "betriebsstoff", "fremdleistung"];

    private static readonly string[] Importnummern = ["70000002", "70000003", "79999999", "0815-X"];

    private static readonly string[] MitAnlegerecht = [Systemrollen.Administrator, Systemrollen.Arbeitsvorbereitung, Systemrollen.Kalkulator];

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static string? T(JsonElement e, string feld) => e.GetProperty(feld).ValueKind == JsonValueKind.Null ? null : e.GetProperty(feld).ToString();

    private static async Task<JsonElement> Anlegen(HttpClient client, JsonObject artikel)
    {
        using var antwort = await client.PostAsJsonAsync(U(A), artikel);
        Assert.True(antwort.StatusCode == HttpStatusCode.Created, await antwort.Content.ReadAsStringAsync());
        return await Json(antwort);
    }

    private static async Task<Dictionary<string, string>> Fehler(Task<HttpResponseMessage> anfrage)
    {
        using var antwort = await anfrage;
        Assert.True(antwort.StatusCode == HttpStatusCode.BadRequest, $"{antwort.StatusCode}: {await antwort.Content.ReadAsStringAsync()}");
        return (await Json(antwort)).GetProperty("errors").EnumerateObject().ToDictionary(f => f.Name, f => f.Value[0].GetString()!);
    }

    private static async Task<JsonElement> Artikel(HttpClient client, string nummer) => (await Json(await client.GetAsync(U($"{A}?nummer={nummer}")))).EnumerateArray().Single();

    /// <summary>Gesicherter Artikel als Eingabe zum Ändern (Stückgewicht statt seiner Umrechnung).</summary>
    private static JsonObject Eingabe(JsonElement artikel)
    {
        var a = JsonNode.Parse(artikel.GetRawText())!.AsObject();
        a["einheiten"] = new JsonArray([.. a["einheiten"]!.AsArray().Where(e => e!["herkunft"]!.GetValue<string>() == "Manuell" && a["stueckgewichtKg"] is null).Select(e => e!.DeepClone())]);
        return a;
    }

    private static JsonObject Neu(string vorlage, string bezeichnung = "Test")
    {
        JsonObject a = vorlage switch
        {
            "granulat" => new() { ["werkstoff"] = "PP-H", ["farbe"] = "natur", ["sorte"] = "REIN", ["basiseinheit"] = "KG" },
            "stange" => new() { ["werkstoff"] = "C45", ["form"] = "StangeRund", ["mass1"] = 30m, ["basiseinheit"] = "KG", ["lagereinheit"] = "M" },
            "pressplatte" => new() { ["werkstoff"] = "PE1000", ["mass1"] = 25m, ["laenge"] = 2000m, ["breite"] = 1000m, ["farbe"] = "natur", ["sorte"] = "REIN", ["basiseinheit"] = "KG", ["lagereinheit"] = "STK" },
            "zuschnitt" => new() { ["ausgangsartikel"] = "30000003", ["laenge"] = 200m, ["breite"] = 100m },
            "drehteil" => new() { ["werkstoff"] = "C45", ["zeichnungsnummer"] = $"T-{Guid.NewGuid():N}"[..20], ["zeichnungsindex"] = "A", ["basiseinheit"] = "STK" },
            "montagebaugruppe" => new() { ["zeichnungsnummer"] = "BG-1", ["zeichnungsindex"] = "A", ["basiseinheit"] = "STK" },
            "fremdleistung" => new() { ["basiseinheit"] = "H" },
            "betriebsstoff" => new() { ["basiseinheit"] = "L" },
            _ => new() { ["basiseinheit"] = "STK" },
        };
        (a["vorlage"], a["bezeichnung"]) = (vorlage, bezeichnung);
        return a;
    }

    [DatenbankFact]
    public async Task Je_Art_kommt_die_Nummer_aus_ihrem_Kreis()
    {
        using var client = db.Client();
        var arten = (await Json(await client.GetAsync(U("/api/material/artikelvorlagen")))).GetProperty("arten");
        foreach (var (vorlage, ziffer) in JeArt.Select((v, i) => (v, i + 1)))
        {
            var art = T(arten[ziffer - 1], "art");
            var vorschau = T(await Json(await client.GetAsync(U($"{A}/naechste-nummer?art={art}"))), "nummer");
            var a = await Anlegen(client, Neu(vorlage, $"Art {ziffer}"));
            Assert.Equal((vorschau, art, ziffer, "Freigegeben"), (T(a, "nummer"), T(a, "art"), a.GetProperty("ziffer").GetInt32(), T(a, "status")));
            Assert.Matches($"^{ziffer}[0-9]{{7}}$", T(a, "nummer")!);
        }
        var leistung = (await Json(await client.GetAsync(U($"{A}?art=Dienstleistung")))).EnumerateArray().First();
        Assert.Equal((false, false), (leistung.GetProperty("lagergefuehrt").GetBoolean(), leistung.GetProperty("chargenpflichtig").GetBoolean()));
    }

    [DatenbankFact]
    public async Task Nummer_vorgeben_nur_mit_dem_Importrecht_belegte_werden_uebersprungen()
    {
        var mitNummer = Neu("handelsware", "Import");
        mitNummer["nummer"] = "70000050";
        foreach (var rolle in MitAnlegerecht)
        {
            using var client = db.Factory.Als(rolle);
            Assert.Contains("vergibt das System", (await Fehler(client.PostAsJsonAsync(U(A), mitNummer)))["nummer"], StringComparison.Ordinal);
        }
        await db.MandantAnlegenAsync("951");
        using var import = db.Importeur("951");
        using var ohne = db.Client("951");
        foreach (var nummer in Importnummern)
        {
            mitNummer["nummer"] = nummer;
            Assert.Equal(nummer, T(await Anlegen(import, (JsonObject)mitNummer.DeepClone()), "nummer"));
        }
        mitNummer["nummer"] = "70000003";
        Assert.Contains("gibt es schon", (await Fehler(import.PostAsJsonAsync(U(A), mitNummer)))["nummer"], StringComparison.Ordinal);
        var nummern = new List<string?>();
        for (var i = 0; i < 3; i++)
        {
            nummern.Add(T(await Anlegen(ohne, Neu("handelsware", $"Ohne {i}")), "nummer"));
        }
        // Die übernommene 79999999 am Ende des Bereichs leert den Kreis nicht.
        Assert.Equal(["70000001", "70000004", "70000005"], nummern);
    }

    [DatenbankFact]
    public async Task Gleichzeitig_angelegte_Artikel_bekommen_verschiedene_Nummern()
    {
        await db.MandantAnlegenAsync("952");
        using var client = db.Client("952");
        var nummern = await Task.WhenAll(Enumerable.Range(0, 30).Select(async i => T(await Anlegen(client, Neu("handelsware", $"Gleichzeitig {i}")), "nummer")));
        Assert.Equal(Enumerable.Range(70_000_001, 30).Select(x => x.ToString(CultureInfo.InvariantCulture)), nummern.Order(StringComparer.Ordinal));
    }

    [DatenbankFact]
    public async Task Art_und_Vorlage_fest_Wechsel_ueber_neuen_Artikel_mit_ersetzt_durch()
    {
        using var client = db.Client();
        var zugekauft = Neu("handelsware", "Buchse zugekauft");
        zugekauft["chargenpflichtig"] = true;
        var alt = await Anlegen(client, zugekauft);
        var neu = await Anlegen(client, Neu("drehteil", "Buchse selbst gefertigt"));
        var pfadAlt = U($"{A}/{T(alt, "id")}");
        var pfadNeu = U($"{A}/{T(neu, "id")}");

        var art = Eingabe(alt);
        art["art"] = "Fertigteil";
        Assert.Contains("Ersetzt durch", (await Fehler(client.PutAsJsonAsync(pfadAlt, art)))["art"], StringComparison.Ordinal);
        var vorlage = Eingabe(alt);
        vorlage["vorlage"] = "drehteil";
        Assert.True((await Fehler(client.PutAsJsonAsync(pfadAlt, vorlage))).ContainsKey("vorlage"));
        var teil = Eingabe(neu);
        teil["vorlage"] = "fraesteil";
        Assert.Contains("seit der Freigabe fest", (await Fehler(client.PutAsJsonAsync(pfadNeu, teil)))["vorlage"], StringComparison.Ordinal);

        var ersetzt = Eingabe(alt);
        ersetzt["ersetztDurch"] = T(alt, "nummer");
        Assert.Contains("selbst", (await Fehler(client.PutAsJsonAsync(pfadAlt, ersetzt)))["ersetztDurch"], StringComparison.Ordinal);
        ersetzt["ersetztDurch"] = "50000004"; // Vorartikel
        Assert.Contains("nicht freigegeben", (await Fehler(client.PutAsJsonAsync(pfadAlt, ersetzt)))["ersetztDurch"], StringComparison.Ordinal);
        (ersetzt["ersetztDurch"], ersetzt["gesperrt"], ersetzt["sperrgrund"]) = (T(neu, "nummer"), true, "Wechsel der Artikelart");
        using var gesichert = await client.PutAsJsonAsync(pfadAlt, ersetzt);
        Assert.True(gesichert.StatusCode == HttpStatusCode.OK, await gesichert.Content.ReadAsStringAsync());
        var zurueck = Eingabe(neu);
        zurueck["ersetztDurch"] = T(alt, "nummer");
        Assert.Contains("im Kreis", (await Fehler(client.PutAsJsonAsync(pfadNeu, zurueck)))["ersetztDurch"], StringComparison.Ordinal);
        var charge = new { artikel = T(alt, "nummer"), stufe = "Zukauf", menge = 1m, einheit = "STK" };
        Assert.Contains($"ersetzt durch {T(neu, "nummer")}", (await Fehler(client.PostAsJsonAsync(U("/api/material/chargen"), charge)))["artikel"], StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Standardzuschnitt_erbt_von_der_Platte_und_rechnet_mit_der_Endstaerke()
    {
        using var client = db.Client();
        var platte = await Anlegen(client, Neu("pressplatte", "Platte 25"));
        var nr = T(platte, "nummer")!;
        Assert.Equal(("Gehobelt", "Neuware", true), (T(platte, "oberflaeche"), T(platte, "rezyklat"), platte.GetProperty("chargenpflichtig").GetBoolean()));

        var z = Neu("zuschnitt", "Zuschnitt 23");
        (z["ausgangsartikel"], z["laenge"], z["breite"], z["endstaerke"], z["farbe"]) = (nr, 500m, 300m, 23m, "rosa");
        var zuschnitt = await Anlegen(client, z);
        Assert.Equal(("PE1000", "natur", "REIN", "Gehobelt", nr), (T(zuschnitt, "werkstoff"), T(zuschnitt, "farbe"), T(zuschnitt, "sorte"), T(zuschnitt, "oberflaeche"), T(zuschnitt, "ausgangsartikel")));
        Assert.Equal((25m, 23m), (zuschnitt.GetProperty("mass1").GetDecimal(), zuschnitt.GetProperty("endstaerke").GetDecimal()));
        // 500 × 300 × 23 × 0,93 ÷ 10⁶ = 3,2085 kg.
        Assert.Equal(3.2085m, zuschnitt.GetProperty("einheiten").EnumerateArray().Single(e => T(e, "einheit") == "KG").GetProperty("basisInEinheit").GetDecimal());

        async Task Abgelehnt(string feld, string text, Action<JsonObject> aenderung)
        {
            var e = (JsonObject)z.DeepClone();
            aenderung(e);
            var fehler = await Fehler(client.PostAsJsonAsync(U(A), e));
            Assert.True(fehler.TryGetValue(feld, out var m) && m.Contains(text, StringComparison.Ordinal), $"{feld}: {string.Join("; ", fehler)}");
        }
        await Abgelehnt("endstaerke", "nicht über der Dicke", e => e["endstaerke"] = 26m);
        await Abgelehnt("ausgangsartikel", "keine Platte", e => e["ausgangsartikel"] = "20000001");
        await Abgelehnt("ausgangsartikel", "gibt es", e => e["ausgangsartikel"] = "39999999");
        await Abgelehnt("ausgangsartikel", "fehlt", e => e["ausgangsartikel"] = null);
        await Abgelehnt("endstaerke", "pressblank", e => (e["ausgangsartikel"], e["endstaerke"]) = ("30000005", 18m));
        await Abgelehnt("laenge", "passt nicht", e => e["laenge"] = 2100m);

        // Die Platte trägt jetzt dieselben Werte wie der Zuschnitt: nicht still ändern, nicht löschen.
        var andere = Eingabe(platte);
        (andere["mass1"], andere["oberflaeche"]) = (30m, "Pressblank");
        Assert.Equal(["mass1", "oberflaeche"], (await Fehler(client.PutAsJsonAsync(U($"{A}/{T(platte, "id")}"), andere))).Keys.Order());
        using var loeschen = await client.DeleteAsync(U($"{A}/{T(platte, "id")}"));
        Assert.Equal(HttpStatusCode.Conflict, loeschen.StatusCode);
        Assert.Contains($"Standardzuschnitt {T(zuschnitt, "nummer")}", T(await Json(loeschen), "detail"), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Pressblank_ist_ein_eigener_Artikel_mit_Chargen_ist_die_Oberflaeche_fest()
    {
        using var client = db.Client();
        var pressblank = Neu("pressplatte", "Platte pressblank");
        pressblank["oberflaeche"] = "Pressblank";
        Assert.Equal("Pressblank", T(await Anlegen(client, pressblank), "oberflaeche"));
        var mitChargen = await Artikel(client, "30000001");
        var geaendert = Eingabe(mitChargen);
        geaendert["oberflaeche"] = "Pressblank";
        Assert.Contains("oberflaeche", (await Fehler(client.PutAsJsonAsync(U($"{A}/{T(mitChargen, "id")}"), geaendert))).Keys);
        var stange = Neu("stange", "Stange");
        stange["oberflaeche"] = "Pressblank";
        Assert.True((await Fehler(client.PostAsJsonAsync(U(A), stange))).ContainsKey("oberflaeche"));
    }

    [DatenbankFact]
    public async Task Felder_die_die_Vorlage_nicht_kennt_werden_abgelehnt_Kunden_Sachnummer_ist_suchbar()
    {
        using var client = db.Client();
        var granulat = Neu("granulat");
        (granulat["kundenSachnummer"], granulat["zeichnungsnummer"], granulat["stueckgewichtKg"]) = ("X", "Z", 1m);
        Assert.Equal(["kundenSachnummer", "stueckgewichtKg", "zeichnungsnummer"], (await Fehler(client.PostAsJsonAsync(U(A), granulat))).Keys.Order());
        Assert.True((await Fehler(client.PostAsJsonAsync(U(A), new { bezeichnung = "ohne Vorlage", basiseinheit = "STK" }))).ContainsKey("vorlage"));

        var teil = Neu("drehteil", "Bolzen");
        (teil["kundenSachnummer"], teil["kunde"], teil["stueckgewichtKg"]) = ("KSN 88-12", "Demokunde 10009", 0.5m);
        var a = await Anlegen(client, teil);
        Assert.Equal([T(a, "nummer")], (await Json(await client.GetAsync(U($"{A}?suche=ksn88-12")))).EnumerateArray().Select(x => T(x, "nummer")));
        // Ein neues Stückgewicht ersetzt die Umrechnung.
        var schwerer = Eingabe(a);
        schwerer["stueckgewichtKg"] = 0.6m;
        using var gut = await client.PutAsJsonAsync(U($"{A}/{T(a, "id")}"), schwerer);
        Assert.Equal(0.6m, (await Json(gut)).GetProperty("einheiten").EnumerateArray().Single().GetProperty("basisInEinheit").GetDecimal());

        // Dieselbe Zeichnung desselben Kunden in anderer Schreibweise ist kein zweiter Artikel.
        var doppelt = (JsonObject)teil.DeepClone();
        doppelt["zeichnungsnummer"] = teil["zeichnungsnummer"]!.GetValue<string>().Replace('-', ' ').ToLowerInvariant();
        doppelt["kunde"] = "DEMOKUNDE  10009";
        Assert.Contains($"Artikel {T(a, "nummer")}", (await Fehler(client.PostAsJsonAsync(U(A), doppelt)))["zeichnungsnummer"], StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Erster_Index_ohne_Freigaberecht_bleibt_in_Arbeit()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        var a = await Anlegen(kalkulator, Neu("drehteil", "vom Kalkulator"));
        Assert.Equal((null, "InArbeit"), (T(a, "zeichnungsindex"), T(a.GetProperty("indizes")[0], "status")));
        var aenderung = Eingabe(a);
        aenderung["bezeichnung"] = "umbenannt";
        using var put = await kalkulator.PutAsJsonAsync(U($"{A}/{T(a, "id")}"), aenderung);
        Assert.True(put.StatusCode == HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        Assert.Equal("A", T(await Anlegen(av, Neu("drehteil", "von der AV")), "zeichnungsindex"));
    }

    [DatenbankFact]
    public async Task Demodaten_belegen_jede_Art_und_ueberstehen_das_Zuruecksetzen()
    {
        using var client = db.Client();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        var alle = (await Json(await client.GetAsync(U($"{A}?auswahl=Alle")))).EnumerateArray().ToList();
        Assert.Equal(9, alle.Select(a => T(a, "art")).Distinct().Count());
        Assert.All(alle, a => Assert.StartsWith(T(a, "ziffer")!, T(a, "nummer"), StringComparison.Ordinal));
        Assert.Equal(["50000004", "50000005", "50000006"], alle.Where(a => T(a, "status") == "Vorartikel").Select(a => T(a, "nummer")));
        Assert.Equal(14, (await Json(await client.GetAsync(U("/api/material/chargen")))).GetArrayLength());
        // Nach dem Zurücksetzen zählt der Kreis hinter den Demodaten weiter.
        Assert.Equal("50000007", T(await Json(await client.GetAsync(U($"{A}/naechste-nummer?art=Fertigteil"))), "nummer"));
    }
}
