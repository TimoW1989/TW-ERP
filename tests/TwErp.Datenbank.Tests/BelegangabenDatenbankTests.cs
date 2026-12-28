using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Material;
using TwErp.Material.Contracts;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Belegangaben (OMB1, Paket B1) gegen PostgreSQL: Übersteuern und Zurücksetzen je Mandant, Konflikt, Protokoll und die Auskunft für Belege.</summary>
public sealed class BelegangabenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string B = "/api/material/belegangaben";
    private const string A = "/api/material/artikel";

    private static readonly string[] NurSehen = [MaterialBerechtigungen.ArtikelSehen];

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Lies(Task<HttpResponseMessage> anfrage, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        using var antwort = await anfrage;
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.StatusCode}: {text}");
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static JsonNode Regel(JsonNode vorlage, string angabe) => vorlage["regeln"]!.AsArray().Single(r => r!["angabe"]!.ToString() == angabe)!;

    private static JsonObject Eingabe(JsonNode vorlage) => new()
    {
        ["version"] = vorlage["version"]!.DeepClone(),
        ["regeln"] = new JsonArray([.. vorlage["regeln"]!.AsArray().Select(r => new JsonObject { ["angabe"] = r!["angabe"]!.DeepClone(), ["stufen"] = r["stufen"]!.DeepClone() })]),
    };

    [DatenbankFact]
    public async Task Eigene_Stufe_gilt_im_Mandanten_steht_im_Protokoll_und_laesst_sich_zuruecksetzen()
    {
        await db.MandantAnlegenAsync("902");
        using var client = db.Client("900");
        using var anderer = db.Client("902");
        var vorgabe = await Lies(client.GetAsync(U($"{B}/drehteil")));
        Assert.Equal((false, 0), (vorgabe["angepasst"]!.GetValue<bool>(), vorgabe["version"]!.GetValue<int>()));

        // Spalte 2 = Angebot: Der Zustand soll dort entfallen.
        var neu = Eingabe(vorgabe);
        Regel(neu, "zustand")["stufen"]![2] = "Entfaellt";
        var gesichert = await Lies(client.PutAsJsonAsync(U($"{B}/drehteil"), neu));
        Assert.True(gesichert["angepasst"]!.GetValue<bool>());
        Assert.Equal("Entfaellt", Regel(await Lies(client.GetAsync(U($"{B}/drehteil"))), "zustand")["stufen"]![2]!.ToString());
        // Dieselbe Version noch einmal: Konflikt mit dem aktuellen Stand.
        Assert.Equal(1, (await Lies(client.PutAsJsonAsync(U($"{B}/drehteil"), neu), HttpStatusCode.Conflict))["aktuelleVersion"]!.GetValue<int>());
        Assert.False((await Lies(anderer.GetAsync(U($"{B}/drehteil"))))["angepasst"]!.GetValue<bool>());
        Assert.NotEmpty((await Lies(client.GetAsync(U($"{B}/drehteil/aenderungen")))).AsArray());

        var zurueck = await Lies(client.DeleteAsync(U($"{B}/drehteil?version={gesichert["version"]}")));
        Assert.False(zurueck["angepasst"]!.GetValue<bool>());
        Assert.Equal(Regel(vorgabe, "zustand")["stufen"]!.ToJsonString(), Regel(zurueck, "zustand")["stufen"]!.ToJsonString());
    }

    /// <summary>Bestand vor der Trennung: gespeicherte Zeilen des Zuschnitts ohne „Nummer unserer Platte“. Sie gelten ohne Migration weiter.</summary>
    [DatenbankFact]
    public async Task Vor_der_Trennung_gespeicherter_Zuschnitt_gilt_weiter()
    {
        await db.MandantAnlegenAsync("903");
        using var client = db.Client("903");
        var neu = Eingabe(await Lies(client.GetAsync(U($"{B}/zuschnitt"))));
        Regel(neu, "artikelnummer")["stufen"]![2] = "Sinnvoll";
        Regel(neu, "gewicht")["stufen"]![2] = "Entfaellt";
        await Lies(client.PutAsJsonAsync(U($"{B}/zuschnitt"), neu));
        // Stand wie aus v2026.12.30: eine Zeile für beide Nummern, im Angebot eingeschaltet, sonst die alte Vorgabe.
        const string zeilen = "belegvorlage_id in (select id from {p}material.belegvorlage where mandant_nummer = '903' and vorlage = 'zuschnitt')";
        await db.AusfuehrenAsync($"delete from {{p}}material.belegangabe where angabe = 'plattennummer' and {zeilen}");
        await db.AusfuehrenAsync($"update {{p}}material.belegangabe set bestellung = 'Sinnvoll' where angabe = 'artikelnummer' and {zeilen}");

        var gelesen = await Lies(client.GetAsync(U($"{B}/zuschnitt")));
        Assert.Equal(["Sinnvoll", "Pflicht", "Sinnvoll", "Pflicht", "Pflicht", "Pflicht"], Regel(gelesen, "artikelnummer")["stufen"]!.AsArray().Select(s => s!.ToString()));
        Assert.Equal(["Entfaellt", "Entfaellt", "Sinnvoll", "Entfaellt", "Entfaellt", "Entfaellt"], Regel(gelesen, "plattennummer")["stufen"]!.AsArray().Select(s => s!.ToString()));
        Assert.Equal("Entfaellt", Regel(gelesen, "gewicht")["stufen"]![2]!.ToString());
        Assert.Equal(Regel(gelesen, "plattennummer").ToJsonString(), Regel(await Lies(client.PutAsJsonAsync(U($"{B}/zuschnitt"), Eingabe(gelesen))), "plattennummer").ToJsonString());
    }

    [DatenbankFact]
    public async Task Feste_Grenze_und_fehlendes_Recht_halten_an()
    {
        using var client = db.Client("900");
        var vorlage = await Lies(client.GetAsync(U($"{B}/zuschnitt")));
        var fest = vorlage["regeln"]!.AsArray().SelectMany(r => r!["fest"]!.AsArray().Select((f, i) => (Regel: r["angabe"]!.ToString(), Spalte: i, Fest: f!.GetValue<bool>()))).First(x => x.Fest);
        var neu = Eingabe(vorlage);
        Regel(neu, fest.Regel)["stufen"]![fest.Spalte] = "Sinnvoll";
        Assert.NotNull((await Lies(client.PutAsJsonAsync(U($"{B}/zuschnitt"), neu), HttpStatusCode.BadRequest))["errors"]);
        using var leser = db.Factory.MitBerechtigungen(NurSehen);
        await Lies(leser.PutAsJsonAsync(U($"{B}/zuschnitt"), Eingabe(vorlage)), HttpStatusCode.Forbidden);
        await Lies(client.GetAsync(U($"{B}/gibtesnicht")), HttpStatusCode.NotFound);
    }

    [DatenbankFact]
    public async Task Auskunft_liest_Artikelfelder_und_nennt_das_Sprungziel()
    {
        using var client = db.Client("900");
        JsonObject Teil(string zeichnung, string? beschichtung) => new()
        {
            ["vorlage"] = "drehteil",
            ["bezeichnung"] = "Bolzen",
            ["werkstoff"] = "42CrMo4",
            ["zustand"] = "+QT",
            ["beschichtung"] = beschichtung,
            ["zeichnungsteil"] = true,
            ["zeichnungsnummer"] = zeichnung,
            ["zeichnungsindex"] = "A",
            ["basiseinheit"] = "STK",
            ["lagereinheit"] = "STK",
        };
        var mit = await Lies(client.PostAsJsonAsync(U(A), Teil("BA-1", "verzinkt")), HttpStatusCode.Created);
        var nummer = mit["nummer"]!.ToString();
        Assert.Equal(("+QT", "verzinkt"), (mit["zustand"]!.ToString(), mit["beschichtung"]!.ToString()));

        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        var auskunft = scope.ServiceProvider.GetRequiredService<IPositionsangaben>();
        var ergebnis = await auskunft.AngabenAsync([new(Belegzweck.Angebot, nummer, "A"), new(Belegzweck.Angebot, nummer, "A") { Englisch = true }, new(Belegzweck.Angebot) { Vorlage = "fertigteil-sonstig", Zeichnungsnummer = "X-1" }]);
        Assert.Contains("42CrMo4 (1.7225) +QT", ergebnis[0].Zeilen[0], StringComparison.Ordinal);
        Assert.Contains("verzinkt", ergebnis[0].Zeilen[0], StringComparison.Ordinal);
        Assert.Empty(ergebnis[0].Fehlend);
        Assert.DoesNotContain("verzinkt", string.Join(' ', ergebnis[1].Zeilen), StringComparison.Ordinal);
        Assert.Contains(ergebnis[2].Fehlend, f => f.Kennung == "werkstoff");
    }
}
