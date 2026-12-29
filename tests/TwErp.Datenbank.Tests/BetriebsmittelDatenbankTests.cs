using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Ressourcen.Contracts;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Kern-Datenmodell Paket B2 gegen PostgreSQL: Betriebsmittel (Nummernkreis, Kundeneigentum, Konflikt, Mandantentrennung,
/// Protokoll, Feldrecht Anschaffungswert), Energiepreise (Gültigkeit, Preisrecht) und Energie je Arbeitsplatz samt Verträgen.
/// </summary>
public sealed class BetriebsmittelDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Api = "/api/ressourcen";

    private static Uri U(string pfad) => new(Api + pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static async Task<List<JsonElement>> Liste(HttpClient client, string pfad)
    {
        using var antwort = await client.GetAsync(U(pfad));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        return [.. (await Json(antwort)).EnumerateArray()];
    }

    private static string? S(JsonElement e, string feld) => e.TryGetProperty(feld, out var w) && w.ValueKind != JsonValueKind.Null ? w.ToString() : null;

    private static object Neu(string bezeichnung, string? nummer = null, string eigentum = "Eigen", string? kunde = null, string? arbeitsplatz = null) => new
    {
        nummer,
        bezeichnung,
        art = "Werkzeug",
        status = "Verfuegbar",
        eigentum,
        kunde,
        kundenkennzeichnung = kunde is null ? null : "K-1",
        arbeitsplatz,
        standort = "Regal 1",
        anschaffungswertEuro = 500m,
    };

    [DatenbankFact]
    public async Task Demodaten_mit_Kundenform()
    {
        using var client = db.Client();
        var liste = await Liste(client, "/betriebsmittel");

        // Sieben Demo-Betriebsmittel BM-00001 … BM-00007 (andere Tests dieser Klasse legen eigene dazu).
        Assert.Equal([.. Enumerable.Range(1, 7).Select(i => $"BM-{i:00000}")], liste.Take(7).Select(b => S(b, "nummer")));
        var form = liste.Single(b => S(b, "art") == "Form");
        Assert.Equal(("Kunde", "Demokunde 10001", "WZ-4711", "BaldFaellig"), (S(form, "eigentum"), S(form, "kunde"), S(form, "kundenkennzeichnung"), S(form, "frist")));
        Assert.Equal("Stk", S(form, "standmengeAnzeige"));
        Assert.Equal(3, (await Liste(client, "/betriebsmittel?arbeitsplatz=3201")).Count + (await Liste(client, "/betriebsmittel?arbeitsplatz=3101")).Count);
    }

    [DatenbankFact]
    public async Task Anlegen_mit_Nummernkreis_aendern_konflikt_protokoll_loeschen()
    {
        using var client = db.Client();
        var vorschlag = await Json(await client.GetAsync(U("/betriebsmittel/vorschlag")));
        using var angelegt = await client.PostAsJsonAsync(U("/betriebsmittel"), Neu("Abkantwerkzeug Test", eigentum: "Kunde", kunde: "Demokunde 10002", arbeitsplatz: "3201"));
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        var b = await Json(angelegt);
        var id = b.GetProperty("id").GetGuid();
        Assert.Equal(S(vorschlag, "nummer"), S(b, "nummer"));
        Assert.Matches("^BM-[0-9]{5}$", S(b, "nummer"));
        Assert.Equal(("Kantpresse TruBend 5130", 1), (S(b, "arbeitsplatzBezeichnung"), b.GetProperty("version").GetInt32()));

        // Von Hand vergebene Nummer im Kreisformat zieht den Kreis nach; doppelt → 400.
        using var hand = await client.PostAsJsonAsync(U("/betriebsmittel"), Neu("Von Hand", nummer: "BM-00500"));
        Assert.Equal(HttpStatusCode.Created, hand.StatusCode);
        using var doppelt = await client.PostAsJsonAsync(U("/betriebsmittel"), Neu("Doppelt", nummer: "BM-00500"));
        Assert.Equal(HttpStatusCode.BadRequest, doppelt.StatusCode);
        Assert.Equal("BM-00501", S(await Json(await client.GetAsync(U("/betriebsmittel/vorschlag"))), "nummer"));

        // Auf eigenes Eigentum umstellen löscht Kunde und Kennzeichnung.
        var aenderung = JsonSerializer.SerializeToNode(Neu("Abkantwerkzeug Test", arbeitsplatz: "3201"), JsonSerializerOptions.Web)!;
        aenderung["kunde"] = "bleibt nicht";
        aenderung["status"] = "Wartung";
        aenderung["version"] = 1;
        using var geaendert = await client.PutAsJsonAsync(U($"/betriebsmittel/{id}"), aenderung);
        Assert.Equal(HttpStatusCode.OK, geaendert.StatusCode);
        var neu = await Json(geaendert);
        Assert.Equal((2, "Eigen", null, "In Wartung", false), (neu.GetProperty("version").GetInt32(), S(neu, "eigentum"), S(neu, "kunde"), S(neu, "statusText"), neu.GetProperty("einsetzbar").GetBoolean()));

        using var veraltet = await client.PutAsJsonAsync(U($"/betriebsmittel/{id}"), aenderung);
        Assert.Equal(HttpStatusCode.Conflict, veraltet.StatusCode);

        var protokoll = await Liste(client, $"/betriebsmittel/{id}/aenderungen");
        Assert.Contains(protokoll, e => e.GetRawText().Contains("Demokunde 10002", StringComparison.Ordinal));

        // Ein Arbeitsplatz mit zugeordnetem Betriebsmittel lässt sich nicht löschen.
        var platz = (await Liste(client, "/arbeitsplaetze")).Single(p => S(p, "nummer") == "3201");
        using var platzWeg = await client.DeleteAsync(U($"/arbeitsplaetze/{platz.GetProperty("id").GetGuid()}"));
        Assert.Equal(HttpStatusCode.Conflict, platzWeg.StatusCode);
        Assert.Contains("Betriebsmittel BM-00001", (await Json(platzWeg)).GetRawText(), StringComparison.Ordinal);

        using var geloescht = await client.DeleteAsync(U($"/betriebsmittel/{id}?version=2"));
        Assert.Equal(HttpStatusCode.NoContent, geloescht.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(U($"/betriebsmittel/{id}"))).StatusCode);
    }

    [DatenbankFact]
    public async Task Ungueltige_Werte_liefern_400_je_Feld()
    {
        using var client = db.Client();
        using var antwort = await client.PostAsJsonAsync(U("/betriebsmittel"), new { bezeichnung = "", art = "Hammer", status = "Verfuegbar", eigentum = "Kunde", arbeitsplatz = "9999" });
        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        var fehler = (await Json(antwort)).GetProperty("errors");
        Assert.Equal(["arbeitsplatz", "art", "bezeichnung", "kunde"], fehler.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Contains("9999", fehler.GetProperty("arbeitsplatz")[0].GetString(), StringComparison.Ordinal);
    }

    /// <summary>Weder beim Anlegen noch über einen Wechsel der Art entsteht hier noch ein Prüfmittel.</summary>
    [DatenbankFact]
    public async Task Pruefmittel_werden_auf_PM01_verwiesen()
    {
        using var client = db.Client();
        var neu = JsonSerializer.SerializeToNode(Neu("Messschieber"), JsonSerializerOptions.Web)!;
        neu["art"] = "Pruefmittel";
        using var anlegen = await client.PostAsJsonAsync(U("/betriebsmittel"), neu);
        Assert.Equal(HttpStatusCode.BadRequest, anlegen.StatusCode);
        Assert.Contains("PM01", (await Json(anlegen)).GetProperty("errors").GetProperty("art")[0].GetString(), StringComparison.Ordinal);
        var da = (await Liste(client, "/betriebsmittel"))[0];
        neu["version"] = da.GetProperty("version").GetInt32();
        using var wechsel = await client.PutAsJsonAsync(U($"/betriebsmittel/{da.GetProperty("id").GetGuid()}"), neu);
        Assert.Equal(HttpStatusCode.BadRequest, wechsel.StatusCode);
    }

    [DatenbankFact]
    public async Task Werker_sieht_Betriebsmittel_ohne_Anschaffungswert_und_aendert_nichts()
    {
        using var werker = db.Factory.Als(Systemrollen.Werker);
        var liste = await Liste(werker, "/betriebsmittel");
        Assert.NotEmpty(liste);
        Assert.All(liste, b => Assert.False(b.TryGetProperty("anschaffungswertEuro", out _)));
        using var anlegen = await werker.PostAsJsonAsync(U("/betriebsmittel"), Neu("Werker"));
        Assert.Equal(HttpStatusCode.Forbidden, anlegen.StatusCode);
        using var preise = await werker.GetAsync(U("/energiepreise"));
        Assert.Equal(HttpStatusCode.Forbidden, preise.StatusCode);
    }

    [DatenbankFact]
    public async Task Mandant_100_sieht_keine_Betriebsmittel_von_900_und_zaehlt_eigene_Nummern()
    {
        await db.MandantAnlegenAsync("100");
        using var andere = db.Client("100");
        using var demo = db.Client("900");
        var fremd = (await Liste(demo, "/betriebsmittel"))[0].GetProperty("id").GetGuid();

        Assert.Empty(await Liste(andere, "/betriebsmittel"));
        Assert.Empty(await Liste(andere, "/energiepreise"));
        Assert.Equal(HttpStatusCode.NotFound, (await andere.GetAsync(U($"/betriebsmittel/{fremd}"))).StatusCode);
        using var neu = await andere.PostAsJsonAsync(U("/betriebsmittel"), Neu("Eigenes im Mandanten 100"));
        Assert.Equal("BM-00001", S(await Json(neu), "nummer"));
        using var fremderPlatz = await andere.PostAsJsonAsync(U("/betriebsmittel"), Neu("Mit fremdem Platz", arbeitsplatz: "3101"));
        Assert.Equal(HttpStatusCode.BadRequest, fremderPlatz.StatusCode);
    }

    [DatenbankFact]
    public async Task Energiepreise_mit_Gueltigkeit_und_Energie_des_Lasers_am_Stichtag()
    {
        using var client = db.Client();
        var preise = await Liste(client, "/energiepreise?energieart=Strom");
        Assert.Equal(["2027-01-01", "2026-01-01"], preise.Select(p => S(p, "gueltigAb")).Order(StringComparer.Ordinal).Reverse());

        var laser = (await Liste(client, "/arbeitsplaetze")).Single(p => S(p, "nummer") == "3101");
        Assert.Equal("Strom", S(laser.GetProperty("energiebedarf")[0], "energieart"));
        var id = laser.GetProperty("id").GetGuid();

        // Laser: Strom 24 kW in Betrieb, 6 kW Bereitschaft. 2026: 0,24 €/kWh → 5,76 €/h und 1,44 €/h; 2027: 0,26 → 6,24 €/h.
        var e2026 = await Json(await client.GetAsync(U($"/arbeitsplaetze/{id}/energie?stichtag=2026-12-21")));
        var k = e2026.GetProperty("energiekosten");
        Assert.Equal((5.76m, 1.44m), (k.GetProperty("betriebEuroJeStunde").GetDecimal(), k.GetProperty("bereitschaftEuroJeStunde").GetDecimal()));
        Assert.Contains("Preisstand vom 01.01.2026", S(k.GetProperty("zeilen")[0], "rechenweg"), StringComparison.Ordinal);
        var e2027 = await Json(await client.GetAsync(U($"/arbeitsplaetze/{id}/energie?stichtag=2027-01-04")));
        Assert.Equal(6.24m, e2027.GetProperty("energiekosten").GetProperty("betriebEuroJeStunde").GetDecimal());

        // Neuer Preis ab 01.07.2027; doppeltes Datum → 400; Energieart bleibt beim Ändern.
        using var neu = await client.PostAsJsonAsync(U("/energiepreise"), new { energieart = "Strom", gueltigAb = "2027-07-01", energiepreisEuro = 0.3m });
        Assert.Equal(HttpStatusCode.Created, neu.StatusCode);
        var preis = await Json(neu);
        using var doppelt = await client.PostAsJsonAsync(U("/energiepreise"), new { energieart = "Strom", gueltigAb = "2027-07-01", energiepreisEuro = 0.3m });
        Assert.Equal(HttpStatusCode.BadRequest, doppelt.StatusCode);
        var e2028 = await Json(await client.GetAsync(U($"/arbeitsplaetze/{id}/energie?stichtag=2028-01-01")));
        Assert.Equal(7.2m, e2028.GetProperty("energiekosten").GetProperty("betriebEuroJeStunde").GetDecimal());

        using var geloescht = await client.DeleteAsync(U($"/energiepreise/{preis.GetProperty("id").GetGuid()}?version=1"));
        Assert.Equal(HttpStatusCode.NoContent, geloescht.StatusCode);
    }

    [DatenbankFact]
    public async Task Energiebedarf_pflegen_und_ohne_Feld_unveraendert()
    {
        using var client = db.Client();
        var platz = (await Liste(client, "/arbeitsplaetze")).Single(p => S(p, "nummer") == "3301");
        var id = platz.GetProperty("id").GetGuid();
        var knoten = JsonNode.Parse(platz.GetRawText())!.AsObject();

        knoten["energiebedarf"] = new JsonArray(new JsonObject { ["energieart"] = "Strom", ["einheit"] = "kW", ["anschlussleistung"] = 5m, ["leistungBetrieb"] = 6m });
        using var falsch = await client.PutAsJsonAsync(U($"/arbeitsplaetze/{id}"), knoten);
        Assert.Equal(HttpStatusCode.BadRequest, falsch.StatusCode);
        Assert.True((await Json(falsch)).GetProperty("errors").TryGetProperty("energiebedarf[0].leistungBetrieb", out _));

        knoten["energiebedarf"] = new JsonArray(new JsonObject { ["energieart"] = "Gas", ["einheit"] = "kW", ["anschlussleistung"] = 12m });
        using var gut = await client.PutAsJsonAsync(U($"/arbeitsplaetze/{id}"), knoten);
        Assert.Equal(HttpStatusCode.OK, gut.StatusCode);
        var neu = await Json(gut);
        Assert.Equal(("Gas", "KW"), (S(neu.GetProperty("energiebedarf")[0], "energieart"), S(neu.GetProperty("energiebedarf")[0], "einheit")));

        knoten.Remove("energiebedarf");
        knoten["version"] = neu.GetProperty("version").GetInt32();
        using var ohne = await client.PutAsJsonAsync(U($"/arbeitsplaetze/{id}"), knoten);
        Assert.Equal(1, (await Json(ohne)).GetProperty("energiebedarf").GetArrayLength());
    }

    [DatenbankFact]
    public async Task Kalkulator_ohne_Pflegerecht_und_AV_ohne_Saetze_bekommen_kein_Preisrecht()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        using var anlegen = await kalkulator.PostAsJsonAsync(U("/energiepreise"), new { energieart = "Gas", gueltigAb = "2030-01-01", energiepreisEuro = 0.1m });
        Assert.Equal(HttpStatusCode.Forbidden, anlegen.StatusCode);
        var liste = await Liste(kalkulator, "/energiepreise");
        Assert.All(liste, p => Assert.True(p.TryGetProperty("energiepreisEuro", out _)));

        using var leser = db.Factory.Als(Systemrollen.NurLesen);
        var ohnePreis = await Liste(leser, "/energiepreise");
        Assert.All(ohnePreis, p => Assert.False(p.TryGetProperty("energiepreisEuro", out _)));
        var platz = (await Liste(leser, "/arbeitsplaetze")).Single(p => S(p, "nummer") == "3101");
        var energie = await Json(await leser.GetAsync(U($"/arbeitsplaetze/{platz.GetProperty("id").GetGuid()}/energie")));
        Assert.False(energie.TryGetProperty("energiekosten", out _));
        Assert.True(energie.GetProperty("bedarf").GetArrayLength() > 0);
    }

    [DatenbankFact]
    public async Task Vertraege_Betriebsmittel_und_Energie_fuer_die_Kalkulation()
    {
        // Demodaten liegen nach dem ersten Aufruf vor.
        using (var client = db.Client())
        {
            await Liste(client, "/betriebsmittel");
        }
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        var mittel = scope.ServiceProvider.GetRequiredService<IBetriebsmittelAuskunft>();
        var energie = scope.ServiceProvider.GetRequiredService<IEnergieAuskunft>();

        var formen = await mittel.AlleAsync(Betriebsmittelart.Form);
        Assert.Equal((Eigentum.Kunde, "Demokunde 10001"), (formen.Single().Eigentum, formen.Single().Kunde));
        Assert.Equal(2, (await mittel.FuerArbeitsplatzAsync("3201")).Count);
        Assert.Contains("BM-00001", (await mittel.LesenAsync(["BM-00001", "BM-99999"])).Keys);

        Assert.Equal(0.26m, (await energie.PreisAsync(Energieart.Strom, new DateOnly(2027, 3, 1)))!.EnergiepreisEuro);
        Assert.Null(await energie.PreisAsync(Energieart.Strom, new DateOnly(2025, 3, 1)));
        var laser = (await energie.FuerArbeitsplaetzeAsync(["3101", "0000"], new DateOnly(2026, 12, 21)))["3101"];
        Assert.Equal((5.76m, 1.44m), (laser.BetriebEuroJeStunde, laser.BereitschaftEuroJeStunde));
        Assert.Equal(new TwErp.Kernel.Mengen.Menge(40m, "KW"), laser.Bedarf[0].Anschlussleistung);
    }
}
