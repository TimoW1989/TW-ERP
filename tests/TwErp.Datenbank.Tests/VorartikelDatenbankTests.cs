using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Material.Contracts;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Vorartikel (Paket A1): Kommando idempotent und nebenläufig, Sichtbarkeit, Freigabe durch die AV, Archiv. Eigene Fixture.</summary>
public sealed class VorartikelDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string A = "/api/material/artikel";
    private const string V = "/api/material/vorartikel";

    private static readonly string[] Schreibweisen = ["Z-2041-07", "z 2041 07", "Z2041.07", "z-2041–07"];

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static string? T(JsonElement e, string feld) => e.GetProperty(feld).ValueKind == JsonValueKind.Null ? null : e.GetProperty(feld).ToString();

    private static async Task<List<string?>> Nummern(HttpClient client, string pfad) => [.. (await Json(await client.GetAsync(U(pfad)))).Zeilen().Select(a => T(a, "nummer"))];

    private static async Task<JsonElement> Artikel(HttpClient client, string nummer) => (await Json(await client.GetAsync(U($"{A}?nummer={nummer}")))).Zeilen().Single();

    private async Task<TErgebnis> ImMandantAsync<TErgebnis>(string mandant, Func<IServiceProvider, Task<TErgebnis>> arbeit)
    {
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, mandant, "Test");
        return await arbeit(scope.ServiceProvider);
    }

    private Task<Vorartikelergebnis> Kommando(string mandant, string kunde, string zeichnung, string index, string vorlage = "drehteil", string bezeichnung = "Buchse") =>
        ImMandantAsync(mandant, sp => sp.GetRequiredService<IVorartikel>().AnlegenOderFindenAsync(new(kunde, zeichnung, index, bezeichnung, vorlage)));

    private static async Task<JsonElement> Erfassen(HttpClient client, HttpStatusCode erwartet, string kunde, string zeichnungsnummer, string index, string vorlage = "drehteil")
    {
        using var antwort = await client.PostAsJsonAsync(U(V), new { kunde, zeichnungsnummer, index, bezeichnung = "Flansch", vorlage });
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.StatusCode}: {await antwort.Content.ReadAsStringAsync()}");
        return await Json(antwort);
    }

    [DatenbankFact]
    public async Task Hundert_gleichzeitige_Aufrufe_ein_Artikel_eine_Nummer()
    {
        await db.MandantAnlegenAsync("961");
        var ergebnisse = await Task.WhenAll(Enumerable.Range(0, 100).Select(i => Kommando("961", i % 2 == 0 ? "Muster GmbH" : "MUSTER  gmbh", Schreibweisen[i % 4], "A")));

        Assert.Equal(["50000001"], ergebnisse.Select(r => r.Artikel).Distinct());
        Assert.Single(ergebnisse, r => r.Befund == Vorartikelbefund.Angelegt);
        Assert.Equal(99, ergebnisse.Count(r => r.Befund == Vorartikelbefund.Gefunden));
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}material\".artikel where mandant_nummer = '961'"));
        Assert.Equal(50_000_001, await db.ZaehleAsync("select letzter_wert from \"{p}kern\".nummernkreis where mandant_nummer = '961' and kreis = 'material.artikel.fertigteil'"));

        // Verschiedene Indizes gleichzeitig: jeder einmal am selben Artikel; verschiedene Zeichnungen: je ein Artikel.
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Kommando("961", "Muster GmbH", "Z-2041-07", $"B{i % 5}")));
        Assert.Equal(6, await db.ZaehleAsync("select count(*) from \"{p}material\".artikel_index i join \"{p}material\".artikel a on a.id = i.artikel_id where a.mandant_nummer = '961'"));
        var viele = await Task.WhenAll(Enumerable.Range(0, 30).Select(i => Kommando("961", "Muster GmbH", $"N-{i}", "A")));
        Assert.Equal(30, viele.Select(r => r.Artikel).Distinct().Count());
    }

    /// <summary>Aus dem Auftrag kommt nur dazu, was am Vorartikel fehlt; Gepflegtes bleibt, und freigegeben wird nichts.</summary>
    [DatenbankFact]
    public async Task Freigabe_vorbereiten_ergaenzt_nur_Luecken()
    {
        await db.MandantAnlegenAsync("967", demo: true);
        var nummer = (await Kommando("967", "Muster GmbH", "FV-1", "A")).Artikel!;
        Task<bool> Vorbereiten(Freigabevorschlag v) => ImMandantAsync("967", sp => sp.GetRequiredService<IVorartikel>().FreigabeVorbereitenAsync(v));
        Assert.True(await Vorbereiten(new(nummer, "Auftrag 1", "B", "C45", "brüniert", 0.15m, "77-1")));
        Assert.False(await Vorbereiten(new(nummer, "Auftrag 2", "b", "S235", "verzinkt", 9m, "88-2")));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}material\".artikel where mandant_nummer = '967' and nummer = '{nummer}' and status = 'Vorartikel' and oberflaeche_text = 'brüniert' and kunden_sachnummer = '77-1' and gewicht_zeichnung_kg = 0.15"));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}material\".artikel_index i join \"{{p}}material\".artikel a on a.id = i.artikel_id where a.mandant_nummer = '967' and a.nummer = '{nummer}' and i.index = 'B' and i.status = 'InArbeit' and i.aenderungsgrund = 'Auftrag 1'"));
        Assert.False(await Vorbereiten(new("99999999", "Auftrag 3", "B")));
    }

    [DatenbankFact]
    public async Task Neuer_Index_andere_Kunden_und_Feldfehler()
    {
        await db.MandantAnlegenAsync("962");
        var erster = await Kommando("962", "Kunde A", "FL 100", "A");
        var index = await Kommando("962", "Kunde A", "fl-100", "B", bezeichnung: "Buchse neu");
        Assert.Equal((Vorartikelbefund.IndexErgaenzt, erster.Artikel, "B", "Vorartikel"), (index.Befund, index.Artikel, index.Index, index.Status));
        Assert.Equal([new("bezeichnung", "Buchse", "Buchse neu", "Buchse neu", true)], index.Abweichungen);
        var nochmal = await Kommando("962", "Kunde A", "FL100", "b");
        Assert.Equal((Vorartikelbefund.Gefunden, "B"), (nochmal.Befund, nochmal.Index));
        // Gleiche Nummer bei einem anderen Kunden: eigener Artikel mit Hinweis, kein Treffer. Den Namen nennt er nur, wer Kunden sehen darf.
        var fremd = await Kommando("962", "Kunde B", "FL-100", "A");
        Assert.Equal(Vorartikelbefund.Angelegt, fremd.Befund);
        Assert.NotEqual(erster.Artikel, fremd.Artikel);
        Assert.Contains($"bei einem anderen Kunden: Artikel {erster.Artikel}", Assert.Single(fremd.Hinweise), StringComparison.Ordinal);

        var falsch = await ImMandantAsync("962", sp => sp.GetRequiredService<IVorartikel>().AnlegenOderFindenAsync(new(" ", "--", "", "", "pressplatte")));
        Assert.Equal((Vorartikelbefund.Abgelehnt, null), (falsch.Befund, falsch.Artikel));
        Assert.Equal(["bezeichnung", "index", "kunde", "vorlage", "zeichnungsnummer"], falsch.Fehler.Keys.Order());
        // Baugruppen bekommen ihre Nummer aus Kreis 6.
        Assert.StartsWith("6", (await Kommando("962", "Kunde B", "BG-1", "A", "schweissbaugruppe")).Artikel, StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Vorartikel_ist_ueberall_ausgeblendet_und_nicht_verwendbar_bis_die_AV_freigibt()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        var nr = T(await Erfassen(vertrieb, HttpStatusCode.Created, "Demokunde 10044", "FG-44", "A", "fraesteil"), "artikel")!;

        Assert.DoesNotContain(nr, await Nummern(av, A));
        Assert.Empty(await Nummern(av, $"{A}?suche=FG-44"));
        Assert.Contains(nr, await Nummern(av, $"{A}?auswahl=MitVorartikeln&suche=FG-44"));
        Assert.Contains(nr, await Nummern(av, $"{A}?auswahl=Vorartikel"));
        Assert.Equal([nr], await Nummern(av, $"{A}?nummer={nr}"));
        var (ohne, mit, gelesen) = await ImMandantAsync("900", async sp =>
        {
            var auskunft = sp.GetRequiredService<IArtikelAuskunft>();
            return (await auskunft.SucheAsync("FG-44", 10), await auskunft.SucheAsync("FG-44", 10, mitVorartikeln: true), await auskunft.LesenAsync([nr]));
        });
        Assert.Empty(ohne);
        Assert.Equal((nr, "Vorartikel", "fraesteil"), mit.Select(a => (a.Nummer, a.Status, a.Vorlage)).Single());
        Assert.Equal("Vorartikel", gelesen.Single().Status);
        var neueCharge = new { artikel = nr, stufe = "Fertigungslos", menge = 1m, einheit = "STK" };
        using var charge = await av.PostAsJsonAsync(U("/api/material/chargen"), neueCharge);
        Assert.Contains("Vorartikel", (await Json(charge)).GetProperty("errors").GetProperty("artikel")[0].GetString(), StringComparison.Ordinal);

        // Freigabe: nur mit Recht und erst, wenn alles da ist.
        var a = await Artikel(av, nr);
        var pfad = $"{A}/{T(a, "id")}";
        Assert.Equal(HttpStatusCode.Forbidden, (await vertrieb.PostAsJsonAsync(U($"{pfad}/freigeben"), new { version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kalkulator.PostAsJsonAsync(U($"{pfad}/freigeben"), new { version = 1 })).StatusCode);
        using var zuFrueh = await av.PostAsJsonAsync(U($"{pfad}/freigeben"), new { version = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, zuFrueh.StatusCode);
        Assert.Equal(["index", "stueckgewichtKg", "werkstoff"], (await Json(zuFrueh)).GetProperty("errors").EnumerateObject().Select(f => f.Name).Order());

        // Ergänzen (Verfahren am Vorartikel noch änderbar), Index freigeben, Artikel freigeben.
        var e = JsonNode.Parse(a.GetRawText())!.AsObject();
        (e["vorlage"], e["werkstoff"], e["stueckgewichtKg"], e["einheiten"]) = ("drehteil", "C45", 1.2m, new JsonArray());
        using var put = await av.PutAsJsonAsync(U(pfad), e);
        Assert.True(put.StatusCode == HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        var indexId = T((await Json(put)).GetProperty("indizes")[0], "id");
        Assert.Equal(["index"], (await Json(await av.GetAsync(U($"{pfad}/freigabe")))).GetProperty("fehlend").EnumerateObject().Select(f => f.Name));
        Assert.Equal(HttpStatusCode.OK, (await av.PostAsJsonAsync(U($"{pfad}/indizes/{indexId}/freigeben"), new { version = 2 })).StatusCode);
        Assert.False((await Json(await av.GetAsync(U($"{pfad}/freigabe?index=B")))).GetProperty("freigebbar").GetBoolean());
        Assert.True((await Json(await av.GetAsync(U($"{pfad}/freigabe?index=a")))).GetProperty("freigebbar").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await av.PostAsJsonAsync(U($"{pfad}/freigeben"), new { version = 2 })).StatusCode);
        using var frei = await av.PostAsJsonAsync(U($"{pfad}/freigeben"), new { version = 3, index = "a" });
        var freigegeben = await Json(frei);
        Assert.Equal((nr, "Freigegeben", 4), (T(freigegeben, "nummer"), T(freigegeben, "status"), freigegeben.GetProperty("version").GetInt32()));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}material\".ausgang where art = 'material.artikel.freigegeben' and daten->>'artikel' = '{nr}' and daten->>'index' = 'A'"));

        // Danach: sichtbar, verwendbar, zweite Freigabe abgelehnt, Wiederholanfrage findet den freigegebenen Artikel.
        Assert.Contains(nr, await Nummern(av, A));
        using var geht = await av.PostAsJsonAsync(U("/api/material/chargen"), neueCharge);
        Assert.Contains("nicht chargenpflichtig", await geht.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await av.PostAsJsonAsync(U($"{pfad}/freigeben"), new { version = 4 })).StatusCode);
        var wieder = await Erfassen(vertrieb, HttpStatusCode.OK, "demokunde 10044", "fg 44", "A");
        Assert.Equal(("Gefunden", "Freigegeben", nr), (T(wieder, "befund"), T(wieder, "status"), T(wieder, "artikel")));
        Assert.Contains("\"Status\"", (await Json(await av.GetAsync(U($"{pfad}/aenderungen")))).GetRawText(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Archiv_schlaegt_nach_der_Frist_vor_und_Wiederholanfrage_holt_zurueck()
    {
        await db.MandantAnlegenAsync("963");
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung, "963");
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb, "963");
        var alt = T(await Erfassen(av, HttpStatusCode.Created, "K", "ALT-1", "A"), "artikel")!;
        var neu = T(await Erfassen(av, HttpStatusCode.Created, "K", "NEU-1", "A"), "artikel")!;
        var wieder = T(await Erfassen(av, HttpStatusCode.Created, "K", "WDH-1", "A"), "artikel")!;
        await db.AusfuehrenAsync("update \"{p}material\".artikel set angefragt_am = now() - interval '25 months', geaendert_am = now() - interval '25 months' "
            + $"where mandant_nummer = '963' and nummer in ('{alt}', '{wieder}')");
        // Eine Wiederholanfrage zählt als Bedarf, ohne den Artikel zu ändern (gleiche Version).
        await Erfassen(vertrieb, HttpStatusCode.OK, "K", "WDH 1", "A");
        Assert.Equal(1, (await Artikel(av, wieder)).GetProperty("version").GetInt32());

        async Task<(List<string?> Zeilen, JsonElement Liste)> Ansicht(string ansicht)
        {
            var l = await Json(await av.GetAsync(U($"{V}?ansicht={ansicht}")));
            return ([.. l.GetProperty("zeilen").EnumerateArray().Select(z => T(z, "nummer"))], l);
        }
        var (vorschlag, liste) = await Ansicht("Archivvorschlag");
        Assert.Equal([alt], vorschlag);
        Assert.Equal((3, 1, 0, 24), (liste.GetProperty("offen").GetInt32(), liste.GetProperty("archivvorschlag").GetInt32(), liste.GetProperty("archiviert").GetInt32(),
            liste.GetProperty("archivfristMonate").GetInt32()));

        // Frist je Mandant: 30 Monate schlagen nichts vor; nur die AV darf sie ändern.
        Task<HttpResponseMessage> Frist(HttpClient client, int archivfristMonate, int version) => client.PutAsJsonAsync(U($"{V}/einstellung"), new { archivfristMonate, version });
        Assert.Equal(HttpStatusCode.Forbidden, (await Frist(vertrieb, 30, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Frist(av, 0, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Frist(av, 30, 0)).StatusCode);
        Assert.Empty((await Ansicht("Archivvorschlag")).Zeilen);
        Assert.Equal(HttpStatusCode.Conflict, (await Frist(av, 24, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Frist(av, 24, 1)).StatusCode);

        // Nichts passiert von selbst; erst die Bestätigung archiviert.
        var zeile = (await Ansicht("Archivvorschlag")).Liste.GetProperty("zeilen")[0];
        var auftrag = new { artikel = new[] { new { id = T(zeile, "id"), version = zeile.GetProperty("version").GetInt32() } } };
        Assert.Equal(HttpStatusCode.Forbidden, (await vertrieb.PostAsJsonAsync(U($"{V}/archivieren"), auftrag)).StatusCode);
        using var archiviert = await av.PostAsJsonAsync(U($"{V}/archivieren"), auftrag);
        Assert.Equal([alt], (await Json(archiviert)).GetProperty("archiviert").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal([alt], (await Ansicht("Archiviert")).Zeilen);
        Assert.DoesNotContain(alt, await Nummern(av, $"{A}?auswahl=MitVorartikeln"));
        var a = await Artikel(av, alt);
        using var aendern = await av.PutAsJsonAsync(U($"{A}/{T(a, "id")}"), a);
        Assert.Equal(HttpStatusCode.Conflict, aendern.StatusCode);

        // Dieselbe Zeichnung kommt wieder: gefunden, wieder Vorartikel, neuer Index ergänzt, keine zweite Nummer.
        var zurueck = await Erfassen(vertrieb, HttpStatusCode.OK, "k", "alt.1", "B");
        Assert.Equal(("Reaktiviert", alt, "B", "Vorartikel"), (T(zurueck, "befund"), T(zurueck, "artikel"), T(zurueck, "index"), T(zurueck, "status")));
        Assert.Equal([alt, wieder, neu], (await Ansicht("Offen")).Zeilen);
    }

    [DatenbankFact]
    public async Task Archivieren_laesst_verwendete_Artikel_stehen_und_Wiederaufnehmen_geht_nur_aus_dem_Archiv()
    {
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IArtikelverwendung, Testverwendung>()));
        using var av = host.Als(Systemrollen.Arbeitsvorbereitung);
        var liste = await Json(await av.GetAsync(U($"{V}?ansicht=Archivvorschlag")));
        // Demo-Vorartikel 50000006 wäre fällig, steht aber in einem offenen Beleg.
        Assert.DoesNotContain("50000006", liste.GetProperty("zeilen").EnumerateArray().Select(z => T(z, "nummer")));

        var belegt = await Artikel(av, "50000006");
        var frei = await Artikel(av, "50000004");
        var mitChargen = await Artikel(av, "50000002");
        JsonElement[] auswahl = [belegt, frei, mitChargen];
        using var antwort = await av.PostAsJsonAsync(U($"{V}/archivieren"), new { artikel = auswahl.Select(x => new { id = T(x, "id"), version = x.GetProperty("version").GetInt32() }) });
        var e = await Json(antwort);
        Assert.Equal(["50000004"], e.GetProperty("archiviert").EnumerateArray().Select(x => x.GetString()));
        var uebersprungen = e.GetProperty("uebersprungen").EnumerateArray().Select(x => x.GetString()).ToList();
        Assert.Contains(uebersprungen, x => x!.Contains("Anfrage 1000012", StringComparison.Ordinal));
        Assert.Contains("50000002 hat Chargen; sperren statt archivieren.", uebersprungen);
        using var loeschen = await av.DeleteAsync(U($"{A}/{T(belegt, "id")}"));
        Assert.Equal(HttpStatusCode.Conflict, loeschen.StatusCode);
        // Der Erweiterungspunkt schützt auch einen frisch angelegten Artikel; die Meldung nennt den Beleg.
        Assert.Contains("Anfrage 1000012", (await Json(loeschen)).GetProperty("detail").GetString(), StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.BadRequest, (await av.PostAsJsonAsync(U($"{A}/{T(belegt, "id")}/wiederaufnehmen"), new { version = 1 })).StatusCode);
        using var zurueck = await av.PostAsJsonAsync(U($"{A}/{T(frei, "id")}/wiederaufnehmen"), new { version = frei.GetProperty("version").GetInt32() + 1 });
        Assert.Equal("Vorartikel", T(await Json(zurueck), "status"));
    }

    private sealed class Testverwendung : IArtikelverwendung
    {
        public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(
                artikelnummern.Where(n => n == "50000006").ToDictionary(n => n, _ => (IReadOnlyList<string>)["Anfrage 1000012"]));

        public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> BelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
            VerwendungAsync(artikelnummern, ct);

        public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> RechnendeBelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
            VerwendungAsync(artikelnummern, ct);
    }
}
