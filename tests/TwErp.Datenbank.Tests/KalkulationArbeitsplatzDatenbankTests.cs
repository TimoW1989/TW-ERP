using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Kalkulation mit Arbeitsplätzen aus der Fertigungsplanung (über den Vertrag IArbeitsplatzAuskunft):
/// Satzübernahme, Übersteuern, Abweichung nach Stammänderung, gesperrte Plätze, Auswahl und Liste.
/// </summary>
public sealed class KalkulationArbeitsplatzDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static async Task<JsonElement> Get(HttpClient client, string pfad)
    {
        using var antwort = await client.GetAsync(U(pfad));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        return await Json(antwort);
    }

    /// <summary>Legt einen eigenen Arbeitsplatz (Satz 50 + 30 = 80 €/h) an und liefert ihn als änderbares JSON.</summary>
    private static async Task<JsonObject> PlatzAnlegen(HttpClient client, string nummer)
    {
        var gruppe = (await Get(client, "/api/fertigungsplanung/gruppen")).EnumerateArray().First().GetProperty("id").GetGuid();
        var modell = (await Get(client, "/api/fertigungsplanung/schichtmodelle")).EnumerateArray().First().GetProperty("id").GetGuid();
        using var angelegt = await client.PostAsJsonAsync(U("/api/fertigungsplanung/arbeitsplaetze"), new
        {
            nummer,
            bezeichnung = $"Prüfplatz {nummer}",
            gruppeId = gruppe,
            kostenstelle = "9900",
            maschinenstundensatzEuro = 50m,
            lohnstundensatzEuro = 30m,
            plaetze = 1,
            nutzungsgradProzent = 80m,
            schichtmodellId = modell,
        });
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        return JsonNode.Parse(await angelegt.Content.ReadAsStringAsync())!.AsObject();
    }

    private static async Task PlatzAendern(HttpClient client, JsonObject platz, Action<JsonObject> aendern)
    {
        aendern(platz);
        using var antwort = await client.PutAsJsonAsync(U($"/api/fertigungsplanung/arbeitsplaetze/{platz["id"]}"), platz);
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        platz["version"] = (await Json(antwort)).GetProperty("version").GetInt32();
    }

    private static Kalkulationsauftrag Auftrag(params Arbeitsgang[] ags) =>
        Beispielkalkulation.Konsole() with { Bezeichnung = "Halter mit Arbeitsplatz", Arbeitsgaenge = ags };

    [DatenbankFact]
    public async Task Demo_Kalkulation_verweist_auf_die_Demo_Arbeitsplaetze_ohne_Abweichung()
    {
        using var client = db.Client();
        var demo = (await Get(client, "/api/kalkulation")).EnumerateArray().Single(k => k.GetProperty("bezeichnung").GetString() == Beispielkalkulation.Konsole().Bezeichnung);
        Assert.Equal(25.03m, demo.GetProperty("verkaufspreisJeStueck").GetDecimal());
        Assert.True(demo.GetProperty("nummer").GetInt32() >= 1);
        Assert.True(demo.GetProperty("herstellkostenJeStueck").GetDecimal() > 0m);

        var detail = await Get(client, $"/api/kalkulation/{demo.GetProperty("id").GetGuid()}");
        var abgleich = detail.GetProperty("abgleich").EnumerateArray().ToList();
        Assert.Equal(["3101", "3301", "3201", "4101"], abgleich.Select(a => a.GetProperty("arbeitsplatz").GetString()));
        Assert.All(abgleich, a => Assert.False(a.GetProperty("abweichung").GetBoolean()));
        Assert.Equal("Laser TruLaser 3030", abgleich[0].GetProperty("bezeichnung").GetString());
    }

    [DatenbankFact]
    public async Task Auswahl_zeigt_aktive_Arbeitsplaetze_mit_Satz_ohne_gesperrte()
    {
        using var client = db.Client();
        var platz = await PlatzAnlegen(client, "9811");
        await PlatzAendern(client, platz, p => p["gesperrt"] = true);

        var auswahl = (await Get(client, "/api/kalkulation/arbeitsplaetze")).EnumerateArray().ToList();
        var laser = auswahl.Single(a => a.GetProperty("nummer").GetString() == "3101");
        Assert.Equal((145m, "BLE", false), (laser.GetProperty("stundensatzEuro").GetDecimal(), laser.GetProperty("gruppe").GetString(), laser.GetProperty("gesperrt").GetBoolean()));
        Assert.DoesNotContain(auswahl, a => a.GetProperty("nummer").GetString() == "9811");
        Assert.Equal(auswahl.Select(a => a.GetProperty("nummer").GetString()).Order(StringComparer.Ordinal), auswahl.Select(a => a.GetProperty("nummer").GetString()));
    }

    [DatenbankFact]
    public async Task Satz_kommt_aus_dem_Stamm_ist_uebersteuerbar_und_Stammaenderung_zeigt_Abweichung()
    {
        using var client = db.Client();
        var platz = await PlatzAnlegen(client, "9812");

        // Satz 1 € beim Anlegen wird durch den Stammsatz 80 € ersetzt; der übersteuerte bleibt.
        using var angelegt = await client.PostAsJsonAsync(U("/api/kalkulation"), Auftrag(
            new("0010", "Prüfen", 10m, 1m, 1m, "9812"),
            new("0020", "Prüfen Sonder", 10m, 1m, 70m, "9812", SatzUebersteuert: true)));
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        var kalkulation = await Json(angelegt);
        var id = kalkulation.GetProperty("id").GetGuid();
        var ags = kalkulation.GetProperty("auftrag").GetProperty("arbeitsgaenge");
        Assert.Equal((80m, 70m), (ags[0].GetProperty("stundensatzEuro").GetDecimal(), ags[1].GetProperty("stundensatzEuro").GetDecimal()));
        Assert.True(ags[1].GetProperty("satzUebersteuert").GetBoolean());
        Assert.All(kalkulation.GetProperty("abgleich").EnumerateArray(), a => Assert.False(a.GetProperty("abweichung").GetBoolean()));

        // Stammsatz steigt auf 90 €: gespeicherter Satz bleibt, Abgleich meldet die Abweichung nur am nicht übersteuerten Arbeitsgang.
        await PlatzAendern(client, platz, p => p["lohnstundensatzEuro"] = 40m);
        var gelesen = await Get(client, $"/api/kalkulation/{id}");
        Assert.Equal(80m, gelesen.GetProperty("auftrag").GetProperty("arbeitsgaenge")[0].GetProperty("stundensatzEuro").GetDecimal());
        var abgleich = gelesen.GetProperty("abgleich");
        Assert.Equal((true, 90m), (abgleich[0].GetProperty("abweichung").GetBoolean(), abgleich[0].GetProperty("stammsatzEuro").GetDecimal()));
        Assert.False(abgleich[1].GetProperty("abweichung").GetBoolean());

        // Sichern ohne Übernahme behält 80 €; Übernahme per Knopf schickt den Stammsatz mit.
        var auftrag = gelesen.GetProperty("auftrag").Deserialize<Kalkulationsauftrag>(JsonSerializerOptions.Web)!;
        using var unveraendert = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new KalkulationAenderungDto(1, auftrag));
        Assert.Equal(HttpStatusCode.OK, unveraendert.StatusCode);
        Assert.Equal(80m, (await Json(unveraendert)).GetProperty("auftrag").GetProperty("arbeitsgaenge")[0].GetProperty("stundensatzEuro").GetDecimal());

        var uebernommen = auftrag with { Arbeitsgaenge = [auftrag.Arbeitsgaenge[0] with { StundensatzEuro = 90m }, auftrag.Arbeitsgaenge[1]] };
        using var nachher = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new KalkulationAenderungDto(2, uebernommen));
        Assert.Equal(HttpStatusCode.OK, nachher.StatusCode);
        var neu = await Json(nachher);
        Assert.Equal(90m, neu.GetProperty("auftrag").GetProperty("arbeitsgaenge")[0].GetProperty("stundensatzEuro").GetDecimal());
        Assert.False(neu.GetProperty("abgleich")[0].GetProperty("abweichung").GetBoolean());

        // Neuer Arbeitsgang beim Ändern bekommt den aktuellen Stammsatz.
        var erweitert = uebernommen with { Arbeitsgaenge = [.. uebernommen.Arbeitsgaenge, new("0030", "Nachprüfen", 0m, 0.5m, 0m, "9812")] };
        using var dritter = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new KalkulationAenderungDto(3, erweitert));
        Assert.Equal(90m, (await Json(dritter)).GetProperty("auftrag").GetProperty("arbeitsgaenge")[2].GetProperty("stundensatzEuro").GetDecimal());
    }

    [DatenbankFact]
    public async Task Gesperrter_Arbeitsplatz_ist_fuer_neue_Arbeitsgaenge_gesperrt_bestehende_warnen()
    {
        using var client = db.Client();
        var platz = await PlatzAnlegen(client, "9813");
        using var angelegt = await client.PostAsJsonAsync(U("/api/kalkulation"), Auftrag(new Arbeitsgang("0010", "Prüfen", 10m, 1m, 0m, "9813")));
        var id = (await Json(angelegt)).GetProperty("id").GetGuid();

        await PlatzAendern(client, platz, p => p["gesperrt"] = true);

        using var neu = await client.PostAsJsonAsync(U("/api/kalkulation"), Auftrag(new Arbeitsgang("0010", "Prüfen", 10m, 1m, 0m, "9813")));
        Assert.Equal(HttpStatusCode.BadRequest, neu.StatusCode);
        Assert.Equal("Arbeitsplatz 9813 ist gesperrt und für neue Arbeitsgänge nicht wählbar (Arbeitsgang 0010).", (await Json(neu)).GetProperty("detail").GetString());

        var gelesen = await Get(client, $"/api/kalkulation/{id}");
        Assert.True(gelesen.GetProperty("abgleich")[0].GetProperty("gesperrt").GetBoolean());
        var auftrag = gelesen.GetProperty("auftrag").Deserialize<Kalkulationsauftrag>(JsonSerializerOptions.Web)!;
        using var geaendert = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new KalkulationAenderungDto(1, auftrag with { Losgroesse = 20 }));
        Assert.Equal(HttpStatusCode.OK, geaendert.StatusCode);
    }

    [DatenbankFact]
    public async Task Unbekannter_Arbeitsplatz_liefert_400()
    {
        using var client = db.Client();
        using var antwort = await client.PostAsJsonAsync(U("/api/kalkulation"), Auftrag(new Arbeitsgang("0010", "X", 0m, 1m, 50m, "0000")));

        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        Assert.Contains("0000", (await Json(antwort)).GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Neue_Kalkulationen_bekommen_fortlaufende_Nummern()
    {
        using var client = db.Client();
        var ohne = Auftrag(new Arbeitsgang("0010", "Hand", 0m, 1m, 50m));
        var nummern = new List<int>();
        foreach (var _ in Enumerable.Range(0, 3))
        {
            using var antwort = await client.PostAsJsonAsync(U("/api/kalkulation"), ohne);
            nummern.Add((await Json(antwort)).GetProperty("nummer").GetInt32());
        }
        Assert.Equal([nummern[0], nummern[0] + 1, nummern[0] + 2], nummern);

        var liste = (await Get(client, "/api/kalkulation")).EnumerateArray().Select(k => k.GetProperty("nummer").GetInt32()).ToList();
        Assert.Equal(liste.OrderDescending(), liste);
        var eine = (await Get(client, $"/api/kalkulation?nummer={nummern[1]}")).EnumerateArray().Single();
        Assert.Equal(nummern[1], eine.GetProperty("nummer").GetInt32());
    }

    private sealed record KalkulationAenderungDto(int Version, Kalkulationsauftrag Auftrag);
}
