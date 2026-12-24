using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Detailkalkulation mit Datenbank: Detail je Arbeitsgang speichern, übernehmen, übersteuern und wieder öffnen;
/// Maschinenparameter über den Vertrag des Moduls Ressourcen; Schnittwerte mit Herkunft; Bausteinbibliothek.
/// </summary>
public sealed class DetailkalkulationDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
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

    private static Elementeingabe E(string typ, params (string Name, decimal Wert)[] werte) =>
        new(typ, null, null, werte.ToDictionary(w => w.Name, w => (decimal?)w.Wert));

    private static Detailauftrag Absatz(decimal laenge, string schneidstoff = "HM") =>
        new(Zerspanungskopf.Neu("P2", schneidstoff, 40m), [new Aufspannung("Futter", 20m, 0m, [E("laengsdrehen", ("dBis", 30m), ("laenge", laenge))])]);

    private static async Task<(Guid Id, int Version)> AnlegenAsync(HttpClient client, string bezeichnung)
    {
        var auftrag = Beispielkalkulation.Konsole() with
        {
            Bezeichnung = bezeichnung,
            Arbeitsgaenge = [new Arbeitsgang("0010", "Drehen", 10m, 1m, 88m, Arbeitsplatz: "2101")],
        };
        using var antwort = await client.PostAsJsonAsync(U("/api/kalkulation"), auftrag);
        Assert.Equal(HttpStatusCode.Created, antwort.StatusCode);
        var k = await Json(antwort);
        return (k.GetProperty("id").GetGuid(), k.GetProperty("version").GetInt32());
    }

    [DatenbankFact]
    public async Task Demo_Welle_hat_Detail_mit_Maschinendaten_von_2101_und_keine_Abweichung()
    {
        using var client = db.Client();
        var welle = (await Get(client, "/api/kalkulation")).Zeilen().Single(k => k.GetProperty("bezeichnung").GetString() == Beispielkalkulation.Welle().Bezeichnung);

        var detail = await Get(client, $"/api/kalkulation/{welle.GetProperty("id").GetGuid()}/arbeitsgaenge/0010/detail");

        Assert.Equal((50m, 2.53m), (detail.GetProperty("ruestzeitMin").GetDecimal(), detail.GetProperty("stueckzeitMin").GetDecimal()));
        Assert.False(detail.GetProperty("abweichung").GetBoolean());
        Assert.False(detail.GetProperty("zeitenUebersteuert").GetBoolean());
        var ergebnis = detail.GetProperty("ergebnis");
        Assert.Equal(2.53m, ergebnis.GetProperty("teMin").GetDecimal());
        Assert.Equal(("Arbeitsplatz 2101", 4000), (ergebnis.GetProperty("maschine").GetProperty("herkunft").GetString(), ergebnis.GetProperty("maschine").GetProperty("drehzahlMax").GetInt32()));
        Assert.Equal(7, detail.GetProperty("detail").GetProperty("aufspannungen")[0].GetProperty("elemente").GetArrayLength());

        var platz = (await Get(client, "/api/ressourcen/arbeitsplaetze")).EnumerateArray().Single(p => p.GetProperty("nummer").GetString() == "2101");
        Assert.Equal((4000, 15m, 3m), (platz.GetProperty("drehzahlMax").GetInt32(), platz.GetProperty("antriebsleistungKw").GetDecimal(), platz.GetProperty("werkzeugwechselS").GetDecimal()));
    }

    [DatenbankFact]
    public async Task Detail_speichern_uebernimmt_tr_te_und_ist_nach_dem_Neuladen_wieder_da()
    {
        using var client = db.Client();
        var (id, version) = await AnlegenAsync(client, "Bolzen Detailtest");

        // Absatz Ø40 → 30 L50 auf 2101 (n max 4.000 greift nicht, Vorgaben zv 12 %, Grundrüsten 40): th 0,3488 + tn 0,1 + 20 s 0,3333 → te 0,7821 · 1,12 = 0,88; tr = 40 + 5 = 45
        using var gespeichert = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}/arbeitsgaenge/0010/detail"), new DetailSpeichernDto(version, Absatz(50m), true));
        Assert.Equal(HttpStatusCode.OK, gespeichert.StatusCode);
        var k = await Json(gespeichert);
        Assert.Equal(version + 1, k.GetProperty("version").GetInt32());
        var ag = k.GetProperty("auftrag").GetProperty("arbeitsgaenge")[0];
        Assert.Equal((45m, 0.88m, false), (ag.GetProperty("ruestzeitMin").GetDecimal(), ag.GetProperty("stueckzeitMin").GetDecimal(), ag.GetProperty("zeitenUebersteuert").GetBoolean()));

        var wieder = await Get(client, $"/api/kalkulation/{id}/arbeitsgaenge/0010/detail");
        Assert.Equal(50m, wieder.GetProperty("detail").GetProperty("aufspannungen")[0].GetProperty("elemente")[0].GetProperty("werte").GetProperty("laenge").GetDecimal());
        Assert.Equal(0.88m, wieder.GetProperty("ergebnis").GetProperty("teMin").GetDecimal());
        Assert.False(wieder.GetProperty("abweichung").GetBoolean());

        // Alte Version → 409
        using var veraltet = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}/arbeitsgaenge/0010/detail"), new DetailSpeichernDto(version, Absatz(60m), true));
        Assert.Equal(HttpStatusCode.Conflict, veraltet.StatusCode);

        // Nicht rechenbar übernehmen → 400; ohne Übernehmen speichern geht (Arbeit darf unfertig sein), Zeiten bleiben
        // Werkstückwechsel leer nimmt die Vorgabe von 2101 (25 s); unfertig ist das Element ohne Länge.
        var unfertig = Absatz(50m) with { Aufspannungen = [new Aufspannung("Futter", null, 0m, [E("laengsdrehen", ("dBis", 30m))])] };
        using var abgelehnt = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}/arbeitsgaenge/0010/detail"), new DetailSpeichernDto(version + 1, unfertig, true));
        Assert.Equal(HttpStatusCode.BadRequest, abgelehnt.StatusCode);
        Assert.Contains("Länge fehlt", (await Json(abgelehnt)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        using var entwurf = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}/arbeitsgaenge/0010/detail"), new DetailSpeichernDto(version + 1, unfertig, false));
        Assert.Equal(HttpStatusCode.OK, entwurf.StatusCode);
        Assert.Equal(0.88m, (await Json(entwurf)).GetProperty("auftrag").GetProperty("arbeitsgaenge")[0].GetProperty("stueckzeitMin").GetDecimal());

        using var fehlt = await client.GetAsync(U($"/api/kalkulation/{id}/arbeitsgaenge/0099/detail"));
        Assert.Equal(HttpStatusCode.NotFound, fehlt.StatusCode);
    }

    [DatenbankFact]
    public async Task Uebersteuerte_Zeiten_bleiben_und_Detail_rechnet_trotzdem_mit()
    {
        using var client = db.Client();
        var (id, version) = await AnlegenAsync(client, "Bolzen übersteuert");
        var auftrag = Beispielkalkulation.Konsole() with
        {
            Bezeichnung = "Bolzen übersteuert",
            Arbeitsgaenge = [new Arbeitsgang("0010", "Drehen", 40m, 1.2m, 88m, Arbeitsplatz: "2101", Detail: Absatz(50m), ZeitenUebersteuert: true)],
        };
        using var geaendert = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new { version, auftrag });
        Assert.Equal(HttpStatusCode.OK, geaendert.StatusCode);

        var detail = await Get(client, $"/api/kalkulation/{id}/arbeitsgaenge/0010/detail");
        Assert.True(detail.GetProperty("zeitenUebersteuert").GetBoolean());
        Assert.Equal((40m, 1.2m), (detail.GetProperty("ruestzeitMin").GetDecimal(), detail.GetProperty("stueckzeitMin").GetDecimal()));
        Assert.Equal(0.88m, detail.GetProperty("ergebnis").GetProperty("teMin").GetDecimal());
        Assert.False(detail.GetProperty("abweichung").GetBoolean());

        // Ohne Detail ist das Übersteuern-Kennzeichen bedeutungslos und wird nicht gespeichert
        var ohne = auftrag with { Arbeitsgaenge = [auftrag.Arbeitsgaenge[0] with { Detail = null }] };
        using var ohneDetail = await client.PutAsJsonAsync(U($"/api/kalkulation/{id}"), new { version = version + 1, auftrag = ohne });
        Assert.False((await Json(ohneDetail)).GetProperty("auftrag").GetProperty("arbeitsgaenge")[0].GetProperty("zeitenUebersteuert").GetBoolean());
    }

    [DatenbankFact]
    public async Task Eigener_Schnittwert_bekommt_Herkunft_Firma_und_wirkt_in_der_Rechnung()
    {
        using var client = db.Client();
        var zeilen = (await Get(client, "/api/kalkulation/schnittwerte")).EnumerateArray().ToList();
        Assert.Equal(Schnittwerte.Richtwerte.Count, zeilen.Count);
        Assert.All(zeilen, z => Assert.Equal("Richtwert", z.GetProperty("herkunft").GetString()));
        // HSS-Zeile, damit die anderen Tests dieser Klasse (gleiche Datenbank, HM) unberührt bleiben
        var zeile = (await Get(client, "/api/kalkulation/schnittwerte?werkstoffgruppe=p2&schneidstoff=hss")).EnumerateArray().Single(z => z.GetProperty("bearbeitung").GetString() == "schruppen");
        Assert.Equal(("Drehen Schruppen", "Drehen", "Richtwert, firmenspezifisch anpassen"), (zeile.GetProperty("bearbeitungBezeichnung").GetString(), zeile.GetProperty("technologie").GetString(), zeile.GetProperty("hinweis").GetString()));
        var id = zeile.GetProperty("id").GetGuid();
        var version = zeile.GetProperty("version").GetInt32();

        using var ungueltig = await client.PutAsJsonAsync(U($"/api/kalkulation/schnittwerte/{id}"), new { vcMMin = 0m, version });
        Assert.Equal(HttpStatusCode.BadRequest, ungueltig.StatusCode);

        // vc 100, f 0,2, ap 5 → i = 1: 52 / (904,3 · 0,2) = 0,28751 + Schlichten HSS vc 50 f 0,1: 52 / (530,5 · 0,1) = 0,98018 → 1,2677
        using var geaendert = await client.PutAsJsonAsync(U($"/api/kalkulation/schnittwerte/{id}"), new { vcMMin = 100m, fMmU = 0.2m, apMm = 5m, hinweis = "Eigene Erfahrung Maschine 2101", version });
        Assert.Equal(HttpStatusCode.OK, geaendert.StatusCode);
        var neu = await Json(geaendert);
        Assert.Equal(("Firma", version + 1), (neu.GetProperty("herkunft").GetString(), neu.GetProperty("version").GetInt32()));

        using var veraltet = await client.PutAsJsonAsync(U($"/api/kalkulation/schnittwerte/{id}"), new { vcMMin = 120m, version });
        Assert.Equal(HttpStatusCode.Conflict, veraltet.StatusCode);

        using var gerechnet = await client.PostAsJsonAsync(U("/api/kalkulation/detail/berechnen"), new { detail = Absatz(50m, "HSS") });
        var element = (await Json(gerechnet)).GetProperty("elemente")[0];
        Assert.Equal(1.2677m, element.GetProperty("thMin").GetDecimal());
        Assert.Contains(element.GetProperty("rechenweg").EnumerateArray(), z => z.GetString()!.Contains("(Firma)", StringComparison.Ordinal));

        using var richtwerte = await client.PostAsync(U("/api/kalkulation/schnittwerte/richtwerte"), null);
        var r = await Json(richtwerte);
        Assert.Equal((0, Schnittwerte.Richtwerte.Count + Richtwertbestand.Mitgeliefert(Detailtechnologien.Standard.Alle).Count()), (r.GetProperty("angelegt").GetInt32(), r.GetProperty("vorhanden").GetInt32()));
        // KA11 zeigt die Schnittwerttabelle; die Meldung nennt deren Zeilen getrennt von den weiteren Tabellen.
        Assert.Equal((await client.GetFromJsonAsync<JsonElement>(U("/api/kalkulation/schnittwerte"))).GetArrayLength(), r.GetProperty("schnittwerte").GetInt32());
    }

    [DatenbankFact]
    public async Task Bausteine_anlegen_doppelt_ablehnen_und_loeschen()
    {
        using var client = db.Client();
        var demo = (await Get(client, "/api/kalkulation/detail/vorlagen")).EnumerateArray().ToList();
        Assert.Contains(demo, b => b.GetProperty("name").GetString() == "M8 Gewindebohrung 15 tief" && b.GetProperty("elemente").GetArrayLength() == 3);

        var eingabe = new { name = "Querbohrung Ø6 durch Ø25", elemente = new[] { E("bohren", ("d", 6m), ("tiefe", 25m), ("durchgang", 1m)) } };
        using var angelegt = await client.PostAsJsonAsync(U("/api/kalkulation/detail/vorlagen"), eingabe);
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        var id = (await Json(angelegt)).GetProperty("id").GetGuid();

        using var doppelt = await client.PostAsJsonAsync(U("/api/kalkulation/detail/vorlagen"), eingabe);
        Assert.Equal(HttpStatusCode.BadRequest, doppelt.StatusCode);
        using var leer = await client.PostAsJsonAsync(U("/api/kalkulation/detail/vorlagen"), new { name = "Leer", elemente = Array.Empty<Elementeingabe>() });
        Assert.Equal(HttpStatusCode.BadRequest, leer.StatusCode);

        using var geloescht = await client.DeleteAsync(U($"/api/kalkulation/detail/vorlagen/{id}"));
        Assert.Equal(HttpStatusCode.NoContent, geloescht.StatusCode);
        using var nochmal = await client.DeleteAsync(U($"/api/kalkulation/detail/vorlagen/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, nochmal.StatusCode);
    }

    private sealed record DetailSpeichernDto(int Version, Detailauftrag? Detail, bool Uebernehmen);
}
