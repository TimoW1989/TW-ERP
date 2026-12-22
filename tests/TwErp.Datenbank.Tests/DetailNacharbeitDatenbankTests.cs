using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kernel.Persistenz;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Nacharbeit Detailkalkulation mit Datenbank: Migration der Werkstoffgruppen (P → P2, N → N1), Vorgaben des Arbeitsplatzes
/// über den Vertrag des Moduls Ressourcen, Schnittwertstand gespeichert und mit Hinweis bei geänderter Tabelle.
/// Eigene Fixture, weil der Migrationstest die Migration erneut ausführt.
/// </summary>
public sealed class DetailNacharbeitDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static Elementeingabe E(string typ, params (string Name, decimal Wert)[] werte) =>
        new(typ, null, null, werte.ToDictionary(w => w.Name, w => (decimal?)w.Wert));

    private static Detailauftrag Absatz(IReadOnlyList<Schnittwert>? stand = null, decimal? wechselS = 20m) =>
        new(Zerspanungskopf.Neu("P2", "HM", 40m), [new Aufspannung("Futter", wechselS, 0m, [E("laengsdrehen", ("dBis", 30m), ("laenge", 50m))])], stand);

    private static async Task<(Guid Id, int Version)> AnlegenAsync(HttpClient client, string bezeichnung, Detailauftrag? detail = null, string? arbeitsplatz = "2101")
    {
        var auftrag = Beispielkalkulation.Konsole() with
        {
            Bezeichnung = bezeichnung,
            Arbeitsgaenge = [new Arbeitsgang("0010", "Drehen", 10m, 1m, 88m, Arbeitsplatz: arbeitsplatz, Detail: detail)],
        };
        using var antwort = await client.PostAsJsonAsync(U("/api/kalkulation"), auftrag);
        Assert.Equal(HttpStatusCode.Created, antwort.StatusCode);
        var k = await Json(antwort);
        return (k.GetProperty("id").GetGuid(), k.GetProperty("version").GetInt32());
    }

    [DatenbankFact]
    public async Task Migration_ueberfuehrt_P_und_N_samt_eigener_Werte_und_Detail()
    {
        await db.MandantAnlegenAsync("771");
        using var client = db.Client("771");
        var (id, _) = await AnlegenAsync(client, "Migration P", Absatz(), arbeitsplatz: null);
        // Stand vor der Migration nachstellen: Hauptgruppen in Tabelle (eigener Wert) und gespeichertem Detail
        await db.AusfuehrenAsync("""
            insert into "{p}kalkulation".schnittwert (id, mandant_nummer, werkstoffgruppe, bearbeitung, schneidstoff, vc_m_min, f_mm_u, ap_mm, herkunft, hinweis, geaendert_am, version)
            values (gen_random_uuid(), '771', 'P', 'schruppen', 'HM', 180, 0.28, 2.0, 'Firma', 'Eigener Wert', now(), 3),
                   (gen_random_uuid(), '771', 'N', 'schruppen', 'HM', 500, 0.3, 3.0, 'Richtwert', null, now(), 1);
            update "{p}kalkulation".arbeitsgang set detail = '{"kopf": {"werkstoffgruppe": "P", "schneidstoff": "HM", "ausgangsdurchmesserMm": 40, "verteilzeitProzent": null, "grundruestzeitMin": 35.5, "ruestzeitJeWerkzeugMin": null, "nebenzeitJeSchnittS": null},
                "aufspannungen": [{"bezeichnung": "Futter", "werkstueckwechselS": 20, "ruestzeitMin": 0, "elemente": [{"typ": "laengsdrehen", "bezeichnung": null, "werkzeug": null, "werte": {"dBis": 30, "laenge": 50}}]}], "schnittwertstand": null}' where kalkulation_id = '
            """ + id + "';");
        // Beide Umstellungen des Details laufen erneut: erst die Gruppen im Altformat, dann das Format mit Technologie.
        await db.AusfuehrenAsync("""
            drop table "{p}kalkulation".richtwert;
            delete from "{p}kalkulation".__ef_migrations_history where "MigrationId" like '%_Werkstoffgruppen' or "MigrationId" like '%_Detailtechnologien';
            """);

        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetServices<IModulDatenbank>().Single(d => d.Schema.EndsWith("_kalkulation", StringComparison.Ordinal)).MigrierenAsync();
        }

        var zeilen = (await Json(await client.GetAsync(U("/api/kalkulation/schnittwerte")))).EnumerateArray().ToList();
        Assert.Equal(["N1", "P2"], zeilen.Select(z => z.GetProperty("werkstoffgruppe").GetString()).Order());
        var p2 = zeilen.Single(z => z.GetProperty("werkstoffgruppe").GetString() == "P2");
        Assert.Equal((180m, "Firma", "Eigener Wert"), (p2.GetProperty("vcMMin").GetDecimal(), p2.GetProperty("herkunft").GetString(), p2.GetProperty("hinweis").GetString()));
        var detail = await Json(await client.GetAsync(U($"/api/kalkulation/{id}/arbeitsgaenge/0010/detail")));
        Assert.Equal(("drehen", 2), (detail.GetProperty("detail").GetProperty("technologie").GetString(), detail.GetProperty("detail").GetProperty("regelwerk").GetInt32()));
        var kopf = detail.GetProperty("detail").GetProperty("kopf");
        Assert.Equal(("P2", "HM", 40m, 35.5m), (kopf.GetProperty("auswahl").GetProperty("werkstoffgruppe").GetString(), kopf.GetProperty("auswahl").GetProperty("schneidstoff").GetString(),
            kopf.GetProperty("werte").GetProperty("ausgangsdurchmesserMm").GetDecimal(), kopf.GetProperty("grundruestzeitMin").GetDecimal()));
        Assert.True(detail.GetProperty("ergebnis").GetProperty("rechenbar").GetBoolean());
        // Eigener Wert vc 180, f 0,28, ap 2: Schruppen 3 · 52 / (1.628 · 0,28) = 0,3423, Schlichten 0,1571; tn 4 · 2 s + 20 s = 0,4667 → te 0,9661 · 1,1 = 1,06; tr = 35,5 + 5
        Assert.Equal((1.06m, 40.5m), (detail.GetProperty("ergebnis").GetProperty("teMin").GetDecimal(), detail.GetProperty("ergebnis").GetProperty("trMin").GetDecimal()));
        // In der Datenbank steht nur noch das neue Format.
        Assert.Equal(0, await db.ZaehleAsync("""select count(*) from "{p}kalkulation".arbeitsgang where detail is not null and (detail->'technologie' is null or detail->'kopf'->'werkstoffgruppe' is not null)"""));

        // „Fehlende Richtwerte ergänzen“ legt die übrigen Gruppen an, der eigene P2-Wert bleibt
        using var ergaenzt = await client.PostAsync(U("/api/kalkulation/schnittwerte/richtwerte"), null);
        var r = await Json(ergaenzt);
        Assert.Equal((Schnittwerte.Richtwerte.Count - 2 + Richtwertbestand.Mitgeliefert(Detailtechnologien.Standard.Alle).Count(), 2), (r.GetProperty("angelegt").GetInt32(), r.GetProperty("vorhanden").GetInt32()));
    }

    /// <summary>Technologie im Bestand nur, wo die Gruppe genau so heißt; alles andere bleibt leer und fällt in CR01 auf.</summary>
    [DatenbankFact]
    public async Task Migration_setzt_die_Technologie_nur_an_eindeutig_benannten_Gruppen()
    {
        await db.MandantAnlegenAsync("772");
        await db.AusfuehrenAsync("""
            alter table "{p}ressourcen".arbeitsplatzgruppe drop column technologie;
            alter table "{p}ressourcen".arbeitsplatz drop column technologien;
            insert into "{p}ressourcen".arbeitsplatzgruppe (id, mandant_nummer, nummer, bezeichnung, version)
            values (gen_random_uuid(), '772', 'A', ' FRÄSEN ', 1), (gen_random_uuid(), '772', 'B', 'Drehen CNC', 1), (gen_random_uuid(), '772', 'C', 'Schweißen', 1), (gen_random_uuid(), '772', 'D', 'Sonstige', 1);
            delete from "{p}ressourcen".__ef_migrations_history where "MigrationId" like '%_Technologien';
            """);
        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetServices<IModulDatenbank>().Single(d => d.Schema.EndsWith("_ressourcen", StringComparison.Ordinal)).MigrierenAsync();
        }

        using var client = db.Client("772");
        var gruppen = (await Json(await client.GetAsync(U("/api/ressourcen/gruppen")))).EnumerateArray().Select(g => $"{g.GetProperty("nummer").GetString()}={g.GetProperty("technologie").GetString()}");
        Assert.Equal(["A=fraesen", "B=", "C=schweissen", "D="], gruppen);
    }

    [DatenbankFact]
    public async Task Vorgaben_der_Demo_Drehmaschine_kommen_in_die_Rechnung()
    {
        using var client = db.Client();
        // 2101: zv 12 %, Grundrüsten 40, 5 je Werkzeug, Werkstückwechsel 25 s, 2 s je Schnitt, Faktor 1,0
        // th 0,3488; tn 3 · 2 s + 25 s = 0,1 + 0,4167 = 0,5167; te = 0,8655 · 1,12 = 0,97; tr = 40 + 5 = 45
        var leer = new Detailauftrag(Zerspanungskopf.Neu("P2", "HM", 40m), [new Aufspannung(null, null, 0m, [E("laengsdrehen", ("dBis", 30m), ("laenge", 50m))])]);

        using var antwort = await client.PostAsJsonAsync(U("/api/kalkulation/detail/berechnen"), new { arbeitsplatz = "2101", detail = leer });
        var e = await Json(antwort);

        Assert.True(e.GetProperty("rechenbar").GetBoolean(), e.GetProperty("meldungen").ToString());
        Assert.Equal((0.97m, 45m), (e.GetProperty("teMin").GetDecimal(), e.GetProperty("trMin").GetDecimal()));
        var vorgaben = e.GetProperty("vorgaben").EnumerateArray().ToDictionary(v => v.GetProperty("feld").GetString()!, v => (v.GetProperty("wert").GetDecimal(), v.GetProperty("herkunft").GetString()));
        Assert.Equal((12m, "Arbeitsplatz 2101"), vorgaben["verteilzeitProzent"]);
        Assert.Equal((25m, "Arbeitsplatz 2101"), vorgaben["werkstueckwechselS"]);
        Assert.Equal(25m, e.GetProperty("maschine").GetProperty("vorgaben").GetProperty("werkstueckwechselS").GetDecimal());
    }

    [DatenbankFact]
    public async Task Schnittwertstand_bleibt_gespeichert_und_meldet_Aenderungen_der_Tabelle()
    {
        using var client = db.Client();
        var alt = Schnittwerte.Richtwertquelle.Finde("P2", "schruppen", "HM")! with { VcMMin = 250m };
        var (id, _) = await AnlegenAsync(client, $"Stand {Guid.NewGuid():N}", Absatz([alt]));

        var detail = await Json(await client.GetAsync(U($"/api/kalkulation/{id}/arbeitsgaenge/0010/detail")));

        var stand = detail.GetProperty("detail").GetProperty("schnittwertstand").EnumerateArray().Single();
        Assert.Equal(250m, stand.GetProperty("vcMMin").GetDecimal());
        var ergebnis = detail.GetProperty("ergebnis");
        Assert.Equal("P2/HM Drehen Schruppen: vc 250 → 200 m/min", ergebnis.GetProperty("geaenderteSchnittwerte")[0].GetProperty("text").GetString());
        Assert.Equal(2, ergebnis.GetProperty("verwendeteSchnittwerte").GetArrayLength());

        using var ungueltig = await client.PostAsJsonAsync(U("/api/kalkulation/detail/berechnen"), new { detail = Absatz([alt, alt]) });
        Assert.Equal(HttpStatusCode.BadRequest, ungueltig.StatusCode);
    }
}
