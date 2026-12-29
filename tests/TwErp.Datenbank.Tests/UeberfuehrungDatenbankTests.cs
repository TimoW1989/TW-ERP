using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Material;
using TwErp.Material.Contracts;
using TwErp.Partner;
using TwErp.Ressourcen;
using TwErp.Testhilfen;
using Xunit.Abstractions;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Überführung (Konzept Partner, Paket 3) gegen PostgreSQL: Kundennamen aus allen Modulen zuordnen und zurücknehmen, Konflikte Kunde + Zeichnung,
/// Partnernummer bei neuen Erfassungen, CSV-Import ganz oder gar nicht, gleichzeitige Zugriffe, Migration vom Stand v2026.12.19.
/// Jeder Test arbeitet in seinem eigenen Mandanten.
/// </summary>
public sealed class UeberfuehrungDatenbankTests(DatenbankFixture db, ITestOutputHelper ausgabe) : IClassFixture<DatenbankFixture>
{
    private const string P = "/api/partner";
    private const string Z = P + "/zuordnung";
    private const string I = P + "/import";
    private const string A = "/api/material/artikel";
    private const string V = "/api/material/vorartikel";
    private const string K = "/api/kalkulation";
    private const string B = "/api/ressourcen/betriebsmittel";

    private static readonly string[] NurLieferant = ["Lieferant"];
    private static readonly string[] NurFremdbearbeiter = ["Fremdbearbeiter"];
    private static readonly string[] Suchbegriffe = ["verzinkt"];
    private static readonly string[] ZweimalName = ["Name", "Name"];
    private static readonly int[] Zeile5 = [5];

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

    private static string? T(JsonNode? n, string feld) => n?[feld]?.ToString();

    private static int N(JsonNode n, string feld) => n[feld]!.GetValue<int>();

    private async Task<HttpClient> Mandant(string nummer, string rolle = Systemrollen.Administrator)
    {
        await db.MandantAnlegenAsync(nummer);
        return db.Factory.Als(rolle, nummer);
    }

    private static async Task<string> Partner(HttpClient c, string name, object? mehr = null)
    {
        var e = mehr is null ? [] : JsonSerializer.SerializeToNode(mehr)!.AsObject();
        e["name"] = name;
        return T(await Post(c, P, e, HttpStatusCode.Created), "nummer")!;
    }

    private static async Task<JsonNode> Vorartikel(HttpClient c, string kunde, string zeichnung, string? partner = null, string index = "A") =>
        await Lies(await c.PostAsJsonAsync(U(V), new { kunde, zeichnungsnummer = zeichnung, index, bezeichnung = "Muster " + zeichnung, vorlage = "drehteil", partner }), HttpStatusCode.Created);

    private static async Task<JsonNode> Artikel(HttpClient c, string nummer) => (await Get(c, $"{A}?nummer={nummer}"))["zeilen"]![0]!;

    private static Kalkulationsauftrag Ueberschlag(string? kunde) => new("Überschlag", 10, 0m, null, [new("0010", "Drehen", 10m, 2m, 60m)], [], [], Teil: new Teilbezug(Kunde: kunde, OhneArtikel: true));

    private static object Wahl(params (string Text, string Partner)[] zeilen) => new { zeilen = zeilen.Select(z => new { text = z.Text, bezug = "Kunde", partner = z.Partner }) };

    /// <summary>Tabelleninhalt als Text, ohne die Spalten, die sich beim Zuordnen ändern dürfen.</summary>
    private async Task<string> Stand(string mandant, string tabelle, string ohne = "")
    {
        await using var verbindung = new Npgsql.NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        await using var befehl = new Npgsql.NpgsqlCommand($"select coalesce(string_agg((to_jsonb(t) - '{{version{ohne}}}'::text[])::text, chr(10) order by t.id), '') from \"{db.Praefix}{tabelle.Replace(".", "\".", StringComparison.Ordinal)} t where mandant_nummer = '{mandant}'", verbindung);
        return (string)(await befehl.ExecuteScalarAsync())!;
    }

    [DatenbankFact]
    public async Task Zuordnen_ueber_alle_Module_und_zuruecknehmen_ergibt_den_Ausgangsstand()
    {
        const string m = "971";
        using var c = await Mandant(m);
        var muster = await Partner(c, "Muster Apparatebau GmbH", new { ort = "00001 Musterstadt" });
        var lieferant = await Partner(c, "Beispiel Stahl", new { rollen = NurLieferant });
        var artikel = T(await Vorartikel(c, "Muster-Apparatebau", "ZA-1", partner: ""), "artikel")!;
        await Vorartikel(c, "Muster-Apparatebau", "ZA-2", partner: "");
        await Vorartikel(c, "Ganz Anderer", "ZA-1", partner: "");
        await Post(c, B, new { bezeichnung = "Form", art = "Form", status = "Verfuegbar", eigentum = "Kunde", kunde = "MUSTER APPARATEBAU" }, HttpStatusCode.Created);
        var frei = await Post(c, K, Ueberschlag("Muster-Apparatebau"), HttpStatusCode.Created);
        await Post(c, K, Ueberschlag(null), HttpStatusCode.Created);
        await Post(c, $"{K}/anfragen", new { kopf = new { kunde = "MUSTER APPARATEBAU" }, zeilen = Array.Empty<object>() }, HttpStatusCode.Created);
        await db.AusfuehrenAsync($"update \"{{p}}kalkulation\".kalkulation set status = 'Freigegeben', freigegeben_am = now(), freigegeben_von = 'Test' where id = '{T(frei, "id")}'");

        var liste = await Get(c, Z);
        Assert.Equal((3, 6), (N(liste, "schreibweisen"), N(liste, "objekte")));
        var gruppe = liste["gruppen"]![0]!;
        Assert.Equal(["Muster-Apparatebau", "MUSTER APPARATEBAU"], gruppe["texte"]!.AsArray().Select(t => T(t, "text")));
        Assert.Equal(["Kalkulation 1", "Vorartikel 2"], gruppe["texte"]![0]!["fundstellen"]!.AsArray().Select(f => $"{T(f, "objektart")} {T(f, "anzahl")}"));
        var vorschlag = Assert.Single(gruppe["vorschlaege"]!.AsArray())!;
        Assert.Equal((muster, true, "gleicher Name ohne Rechtsform"), (T(vorschlag, "nummer"), vorschlag["eindeutig"]!.GetValue<bool>(), T(vorschlag, "grund")));
        Assert.Empty(liste["gruppen"]![1]!["vorschlaege"]!.AsArray());

        string[] vorher = [await Stand(m, "material.artikel"), await Stand(m, "ressourcen.betriebsmittel"), await Stand(m, "kalkulation.kalkulation"), await Stand(m, "kalkulation.anfrage")];
        var kalkulationVorher = await Get(c, $"{K}/{T(frei, "id")}");
        var auftrag = Wahl(("Muster-Apparatebau", muster), ("MUSTER APPARATEBAU", muster));
        var vorschau = await Post(c, $"{Z}/vorschau", auftrag);
        Assert.Equal((2, 5), (N(vorschau, "ausfuehrbar"), N(vorschau, "objekte")));
        Assert.Equal(vorher[0], await Stand(m, "material.artikel"));

        var lauf = await Post(c, Z, auftrag);
        Assert.Equal((5, 2), (N(lauf, "objekte"), N(lauf, "schreibweisen")));
        var danach = await Artikel(c, artikel);
        Assert.Equal((muster, "Muster-Apparatebau"), (T(danach, "partner"), T(danach, "kunde")));
        Assert.Equal(1, N(await Get(c, Z), "schreibweisen"));
        // Die freigegebene Kalkulation ist Zeile für Zeile dieselbe, die Nummer steht daneben.
        Assert.Equal(vorher[2], await Stand(m, "kalkulation.kalkulation"));
        Assert.Equal(kalkulationVorher.ToJsonString(), (await Get(c, $"{K}/{T(frei, "id")}")).ToJsonString());
        Assert.Equal(muster, T((await Get(c, $"{K}/partnerbezug?nummern={N(frei, "nummer")}"))[0], "partner"));
        // Protokoll am Artikel, Löschschutz am Partner.
        var protokoll = (await Get(c, $"{A}/{T(danach, "id")}/aenderungen"))[0]!;
        Assert.Equal(("Partner", muster), (T(protokoll["felder"]![0], "feld"), T(protokoll["felder"]![0], "neu")));
        var partner = await Get(c, $"{P}/nummer/{muster}");
        var problem = await Lies(await c.DeleteAsync(U($"{P}/{T(partner, "id")}")), HttpStatusCode.Conflict);
        Assert.Contains("2 Artikel", T(problem, "detail"), StringComparison.Ordinal);
        Assert.Contains("1 Betriebsmittel", T(problem, "detail"), StringComparison.Ordinal);
        Assert.Contains("1 Kalkulation, 1 Anfrage", T(problem, "detail"), StringComparison.Ordinal);

        // Zurücknehmen: überall der Ausgangsstand, der Partner ist wieder frei.
        var gelesen = (await Get(c, $"{Z}/laeufe"))[0]!;
        Assert.Equal(("Ausgefuehrt", true), (T(gelesen, "status"), gelesen["ruecknehmbar"]!.GetValue<bool>()));
        await Post(c, $"{Z}/laeufe/{T(gelesen, "id")}/zuruecknehmen", new { version = 99 }, HttpStatusCode.Conflict);
        await Post(c, $"{Z}/laeufe/{T(gelesen, "id")}/zuruecknehmen", new { version = N(gelesen, "version") }, HttpStatusCode.NoContent);
        string[] zurueck = [await Stand(m, "material.artikel"), await Stand(m, "ressourcen.betriebsmittel"), await Stand(m, "kalkulation.kalkulation"), await Stand(m, "kalkulation.anfrage")];
        Assert.Equal(vorher, zurueck);
        Assert.Equal(6, N(await Get(c, Z), "objekte"));
        Assert.Null(T((await Get(c, $"{K}/partnerbezug?nummern={N(frei, "nummer")}"))[0], "partner"));
        gelesen = (await Get(c, $"{Z}/laeufe"))[0]!;
        Assert.Equal(("Zurueckgenommen", false), (T(gelesen, "status"), gelesen["ruecknehmbar"]!.GetValue<bool>()));
        await Post(c, $"{Z}/laeufe/{T(gelesen, "id")}/zuruecknehmen", new { version = N(gelesen, "version") }, HttpStatusCode.Conflict);
        await Lies(await c.DeleteAsync(U($"{P}/{T(partner, "id")}")), HttpStatusCode.NoContent);

        // Falsche Eingaben: kein Partner, falsche Rolle, dieselbe Schreibweise zweimal, nichts gewählt.
        await Post(c, Z, Wahl(("Ganz Anderer", "999999")), HttpStatusCode.BadRequest);
        Assert.Contains("nicht mit der Rolle Kunde", T(await Post(c, Z, Wahl(("Ganz Anderer", lieferant)), HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
        await Post(c, Z, Wahl(("Ganz Anderer", lieferant), ("Ganz Anderer", muster)), HttpStatusCode.BadRequest);
        await Post(c, Z, new { }, HttpStatusCode.BadRequest);
    }

    [DatenbankFact]
    public async Task Gleiche_Zeichnung_in_zwei_Schreibweisen_ist_ein_Konflikt_den_ein_Mensch_loest()
    {
        using var c = await Mandant("972");
        var nummer = await Partner(c, "Beispiel Fördertechnik e. K.");
        var a = T(await Vorartikel(c, "Beispiel Fördertechnik KG alt", "FT-100", partner: ""), "artikel")!;
        var b = T(await Vorartikel(c, "Beispiel Foerdertechnik", "ft 100", partner: ""), "artikel")!;
        await Vorartikel(c, "Beispiel Foerdertechnik", "FT-200", partner: "");
        await Post(c, B, new { bezeichnung = "Form", art = "Form", status = "Verfuegbar", eigentum = "Kunde", kunde = "Beispiel Foerdertechnik" }, HttpStatusCode.Created);

        var beide = Wahl(("Beispiel Fördertechnik KG alt", nummer), ("Beispiel Foerdertechnik", nummer));
        var vorschau = await Post(c, $"{Z}/vorschau", beide);
        Assert.Equal(0, N(vorschau, "ausfuehrbar"));
        foreach (var z in vorschau["zeilen"]!.AsArray())
        {
            var k = Assert.Single(z!["konflikte"]!.AsArray())!;
            Assert.Equal(new[] { a, b }.Order(), k["objekte"]!.AsArray().Select(o => o!.ToString()));
        }
        Assert.Contains("nicht ausgeführt", T(await Post(c, Z, beide, HttpStatusCode.Conflict), "title"), StringComparison.Ordinal);

        // Eine Schreibweise allein geht; die zweite kollidiert dann mit dem Bestand, in keinem Modul geschieht etwas.
        await Post(c, Z, Wahl(("Beispiel Fördertechnik KG alt", nummer)));
        await Post(c, Z, Wahl(("Beispiel Foerdertechnik", nummer)), HttpStatusCode.Conflict);
        Assert.Null(T((await Get(c, B))[0], "partner"));

        // Klären: b wird durch a ersetzt und gesperrt. Falsche Ziele lehnt der Server ab.
        var artikelB = await Artikel(c, b);
        string Ersetzen(JsonNode x) => $"{A}/{T(x, "id")}/ersetzen";
        await Post(c, Ersetzen(artikelB), new { durch = b, version = N(artikelB, "version") }, HttpStatusCode.BadRequest);
        await Post(c, Ersetzen(artikelB), new { durch = "99999999", version = N(artikelB, "version") }, HttpStatusCode.BadRequest);
        await Post(c, Ersetzen(artikelB), new { durch = a, version = 99 }, HttpStatusCode.Conflict);
        var andere = (await Get(c, $"{A}?auswahl=Vorartikel&suche=FT-200"))["zeilen"]![0]!;
        Assert.Contains("andere Zeichnung", T(await Post(c, Ersetzen(artikelB), new { durch = T(andere, "nummer"), version = N(artikelB, "version") }, HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
        await Post(c, Ersetzen(artikelB), new { durch = a, version = N(artikelB, "version") }, HttpStatusCode.NoContent);
        artikelB = await Artikel(c, b);
        Assert.Equal((a, $"Doppelt angelegt, es gilt Artikel {a}"), (T(artikelB, "ersetztDurch"), T(artikelB, "sperrgrund")));

        Assert.Equal(3, N(await Post(c, Z, Wahl(("Beispiel Foerdertechnik", nummer))), "objekte"));
        Assert.Equal(0, N(await Get(c, Z), "objekte"));
        Assert.Equal(nummer, T(await Artikel(c, b), "partner"));
        // Jeder Weg zur Zeichnung führt zum gültigen Artikel: alter Name, zweiter Name, Partnernummer.
        foreach (var (kunde, partner) in new[] { ("Beispiel Foerdertechnik", (string?)null), ("Beispiel Fördertechnik KG alt", ""), ("egal", nummer) })
        {
            var r = await Post(c, V, new { kunde, zeichnungsnummer = "FT 100", index = "A", bezeichnung = "x", vorlage = "drehteil", partner });
            Assert.Equal(("Gefunden", a), (T(r, "befund"), T(r, "artikel")));
        }
        // Die Sperre lässt sich nicht einfach aufheben: dann gäbe es das Teil wieder zweimal.
        var eingabe = (await Artikel(c, b)).AsObject();
        eingabe["gesperrt"] = false;
        eingabe["ersetztDurch"] = null;
        Assert.Contains("schon", T((await Put(c, $"{A}/{T(artikelB, "id")}", eingabe, HttpStatusCode.BadRequest))["errors"], "zeichnungsnummer"), StringComparison.Ordinal);
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}material\".artikel where mandant_nummer = '972' and zeichnung_schluessel = 'FT100' and not gesperrt"));
    }

    [DatenbankFact]
    public async Task Gleichzeitig_zuordnen_ersetzen_und_erfassen_ergibt_nie_zwei_Artikel_fuer_ein_Teil()
    {
        using var c = await Mandant("973");
        var nummer = await Partner(c, "Demo Wellenbau GmbH");
        var andere = await Partner(c, "Demo Zahnrad GmbH");
        for (var i = 0; i < 20; i++)
        {
            await Vorartikel(c, "Wellenbau alt", $"WB-{i}", partner: "");
        }
        // Zwei Personen ordnen dieselbe Schreibweise verschiedenen Partnern zu: Eine gewinnt ganz.
        var antworten = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => c.PostAsJsonAsync(U(Z), Wahl(("Wellenbau alt", i % 2 == 0 ? nummer : andere)))));
        Assert.Equal(1, antworten.Count(a => a.StatusCode == HttpStatusCode.OK));
        Assert.All(antworten.Where(a => a.StatusCode != HttpStatusCode.OK), a => Assert.Equal(HttpStatusCode.Conflict, a.StatusCode));
        Assert.Equal(1, await db.ZaehleAsync("select count(distinct coalesce(partner, '-')) from \"{p}material\".artikel where mandant_nummer = '973'"));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}partner\".zuordnungslauf where mandant_nummer = '973' and status not in ('Ausgefuehrt', 'Zurueckgenommen')"));

        // Dieselbe neue Zeichnung über Nummer, Kurznamen und eigenen Text: ein Artikel, eine Nummer.
        var teile = await Task.WhenAll(Enumerable.Range(0, 24).Select(async i =>
        {
            using var a = await c.PostAsJsonAsync(U(V), new { kunde = "Demo Wellenbau", zeichnungsnummer = "NEU-1", index = "A", bezeichnung = "x", vorlage = "drehteil", partner = (i % 3) switch { 0 => nummer, 1 => null, _ => "" } });
            Assert.True(a.IsSuccessStatusCode, await a.Content.ReadAsStringAsync());
            return T(JsonNode.Parse(await a.Content.ReadAsStringAsync()), "artikel");
        }));
        Assert.Single(teile.Distinct());

        // A durch B und B durch A ersetzen, gleichzeitig: genau einer ist danach gesperrt.
        var x = await Artikel(c, T(await Vorartikel(c, "Name Eins", "K-9", partner: ""), "artikel")!);
        var y = await Artikel(c, T(await Vorartikel(c, "Name Zwei", "K-9", partner: ""), "artikel")!);
        var ersetzt = await Task.WhenAll(c.PostAsJsonAsync(U($"{A}/{T(x, "id")}/ersetzen"), new { durch = T(y, "nummer"), version = 1 }), c.PostAsJsonAsync(U($"{A}/{T(y, "id")}/ersetzen"), new { durch = T(x, "nummer"), version = 1 }));
        Assert.Equal(1, ersetzt.Count(a => a.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}material\".artikel where mandant_nummer = '973' and zeichnung_schluessel = 'K9' and gesperrt"));
    }

    private sealed class Scheitert : IPartnerbezug
    {
        public string Modul => "test";

        public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) => Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(new Dictionary<string, IReadOnlyList<string>>());

        public Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerfreitext>>([]);

        public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

        public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => throw new PartnerkonfliktException("Testmodul sagt nein.");

        public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => Task.FromResult(0);
    }

    [DatenbankFact]
    public async Task Scheitert_ein_Modul_sind_auch_die_anderen_unveraendert()
    {
        const string m = "974";
        using var c = await Mandant(m);
        var nummer = await Partner(c, "Muster Guss GmbH");
        await Vorartikel(c, "Guss alt", "G-1", partner: "");
        await Post(c, $"{K}/anfragen", new { kopf = new { kunde = "Guss alt" }, zeilen = Array.Empty<object>() }, HttpStatusCode.Created);
        string[] vorher = [await Stand(m, "material.artikel"), await Stand(m, "kalkulation.anfrage")];
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IPartnerbezug, Scheitert>()));
        using var mit = host.Als(Systemrollen.Administrator, m);
        var problem = await Post(mit, Z, Wahl(("Guss alt", nummer)), HttpStatusCode.Conflict);
        Assert.Contains("Testmodul sagt nein. Es ist nichts zugeordnet.", T(problem, "detail"), StringComparison.Ordinal);
        string[] nachher = [await Stand(m, "material.artikel"), await Stand(m, "kalkulation.anfrage")];
        Assert.Equal(vorher, nachher);
        Assert.Equal("Zurueckgenommen", T((await Get(c, $"{Z}/laeufe"))[0], "status"));
        Assert.Equal(2, N(await Post(c, Z, Wahl(("Guss alt", nummer))), "objekte"));
    }

    [DatenbankFact]
    public async Task Neue_Erfassungen_tragen_die_Partnernummer_Freitext_bleibt_moeglich()
    {
        using var c = await Mandant("975");
        var muster = await Partner(c, "Muster Kunststoff GmbH");
        var zweiter = await Partner(c, "Muster Zweiter GmbH");
        var gesperrt = await Partner(c, "Muster Gesperrt GmbH");
        var id = T(await Get(c, $"{P}/nummer/{gesperrt}"), "id");
        await Post(c, $"{P}/{id}/sperren", new { art = "Stammsatzsperre", sperrgrund = "GeschaeftBeendet" });

        // Vorartikel: gewählte Nummer schreibt den Kurznamen; ein bekannter Name wird zugeordnet und gemeldet; leer bleibt Text.
        var a = await Artikel(c, T(await Vorartikel(c, "getippt", "N-1", muster), "artikel")!);
        Assert.Equal((muster, "Muster Kunststoff"), (T(a, "partner"), T(a, "kunde")));
        var bekannt = await Vorartikel(c, "MUSTER  Kunststoff", "N-2");
        Assert.Contains(bekannt["hinweise"]!.AsArray(), h => h!.ToString() == $"Kunde zugeordnet: Partner {muster} Muster Kunststoff.");
        Assert.Equal(muster, T(await Artikel(c, T(bekannt, "artikel")!), "partner"));
        Assert.Null(T(await Artikel(c, T(await Vorartikel(c, "Muster Kunststoff", "N-3", ""), "artikel")!), "partner"));
        Assert.Null(T(await Artikel(c, T(await Vorartikel(c, "Muster Kunststoffe", "N-4"), "artikel")!), "partner"));
        Assert.Contains("gesperrt", T((await Post(c, V, new { kunde = "x", zeichnungsnummer = "N-5", index = "A", bezeichnung = "x", vorlage = "drehteil", partner = gesperrt }, HttpStatusCode.BadRequest))["errors"], "kunde"), StringComparison.Ordinal);
        await Post(c, V, new { kunde = "x", zeichnungsnummer = "N-5", index = "A", bezeichnung = "x", vorlage = "drehteil", partner = "999999" }, HttpStatusCode.BadRequest);
        // Abgeschaltet: Der Name bleibt Text.
        await Put(c, "/api/system/automatiken/material.kunde.zuordnen", new { aktiv = false, version = 0 });
        Assert.Null(T(await Artikel(c, T(await Vorartikel(c, "Muster Kunststoff", "N-6"), "artikel")!), "partner"));

        // MM02: ohne Angabe bleibt die Nummer am gleichen Namen; anderer Name löst sie; Wahl setzt sie neu.
        async Task<JsonNode> Aendern(string kunde, string? partner)
        {
            var e = a.AsObject().DeepClone().AsObject();
            e["kunde"] = kunde;
            e.Remove("partner");
            if (partner is not null)
            {
                e["partner"] = partner;
            }
            return a = await Put(c, $"{A}/{T(a, "id")}", e);
        }
        Assert.Equal(muster, T(await Aendern("Muster Kunststoff", null), "partner"));
        Assert.Null(T(await Aendern("Frei getippt", null), "partner"));
        Assert.Equal((zweiter, "Muster Zweiter"), (T(await Aendern("Frei getippt", zweiter), "partner"), T(a, "kunde")));
        // Danach gesperrt: Der Artikel bleibt änderbar.
        await Post(c, $"{P}/{T(await Get(c, $"{P}/nummer/{zweiter}"), "id")}/sperren", new { art = "Stammsatzsperre", sperrgrund = "GeschaeftBeendet" });
        Assert.Equal(zweiter, T(await Aendern("Muster Zweiter", zweiter), "partner"));

        // Betriebsmittel; eigenes Eigentum hat keinen Kunden.
        var b = await Post(c, B, new { bezeichnung = "Form", art = "Form", status = "Verfuegbar", eigentum = "Kunde", kunde = "", partner = muster }, HttpStatusCode.Created);
        Assert.Equal((muster, "Muster Kunststoff"), (T(b, "partner"), T(b, "kunde")));
        b = await Put(c, $"{B}/{T(b, "id")}", new { bezeichnung = "Form", art = "Form", status = "Verfuegbar", eigentum = "Eigen", kunde = "x", partner = muster, version = 1 });
        Assert.Equal((null, null), (T(b, "partner"), T(b, "kunde")));

        // Kalkulation: gewählt, aus der Anfrage oder dem Artikel übernommen, wieder gelöst.
        var k = N(await Post(c, K, Ueberschlag("Muster Kunststoff"), HttpStatusCode.Created), "nummer");
        Assert.Null(T(await Put(c, $"{K}/partnerbezug/{k}", new { }), "partner"));
        Assert.Equal(muster, T(await Put(c, $"{K}/partnerbezug/{k}", new { partner = muster }), "partner"));
        Assert.Equal(muster, T(await Put(c, $"{K}/partnerbezug/{k}", new { }), "partner"));
        await Put(c, $"{K}/partnerbezug/{k}", new { partner = gesperrt }, HttpStatusCode.BadRequest);
        Assert.Null(T(await Put(c, $"{K}/partnerbezug/{k}", new { partner = "" }), "partner"));
        await Put(c, $"{K}/partnerbezug/9999", new { }, HttpStatusCode.NotFound);
        var zumTeil = await Artikel(c, T(bekannt, "artikel")!);
        var ausArtikel = N(await Post(c, K, new Kalkulationsauftrag("Teil", 10, 0m, null, [new("0010", "Drehen", 10m, 2m, 60m)], [], [], Teil: new Teilbezug(T(zumTeil, "nummer"), "A")), HttpStatusCode.Created), "nummer");
        Assert.Equal(muster, T(await Put(c, $"{K}/partnerbezug/{ausArtikel}", new { }), "partner"));

        // Hinweise am Beleg: kein Rezyklat und Auftragssperre wirken über die Nummer.
        var pid = T(await Get(c, $"{P}/nummer/{muster}"), "id");
        await Post(c, $"{P}/{pid}/vorgaben", new { art = "Rezyklat", wert = "Gesperrt" });
        await Post(c, $"{P}/{pid}/sperren", new { art = "Auftragssperre", sperrgrund = "Zahlungsverzug" });
        await db.AusfuehrenAsync($"update \"{{p}}material\".artikel set rezyklat = 'Rezyklat' where nummer = '{T(zumTeil, "nummer")}' and mandant_nummer = '975'");
        var hinweise = (await Get(c, $"{P}/hinweise?nummer={muster}&artikel={T(zumTeil, "nummer")}"))["meldungen"]!.AsArray();
        Assert.Equal(2, hinweise.Count(h => h!["warnung"]!.GetValue<bool>()));
        Assert.Contains("Auftragssperre", T(hinweise[0], "text"), StringComparison.Ordinal);
        Assert.StartsWith("Der Kunde nimmt kein Regenerat (vom Kunden): ", T(hinweise[1], "text"), StringComparison.Ordinal);
        // Ein Metallteil enthält nie Rezyklat: Der Hinweis entfällt, die Sperre bleibt.
        await Post(c, "/api/material/werkstoffe", new { nummer = "C45-U", bezeichnung = "C45 Überführung", art = "Stahl", dichteGcm3 = 7.85m }, HttpStatusCode.Created);
        await db.AusfuehrenAsync($"update \"{{p}}material\".artikel set werkstoff_id = (select id from \"{{p}}material\".werkstoff where nummer = 'C45-U' and mandant_nummer = '975') where nummer = '{T(zumTeil, "nummer")}' and mandant_nummer = '975'");
        Assert.Equal(["Sperre"], (await Get(c, $"{P}/hinweise?nummer={muster}&artikel={T(zumTeil, "nummer")}"))["meldungen"]!.AsArray().Select(h => T(h, "art")));
        await Get(c, $"{P}/hinweise?nummer=999999", HttpStatusCode.NoContent);
    }

    /// <summary>Lieferanten aus KA12 und an Fremdarbeitsgängen: eigener Bezug neben dem Kunden, freigegebene Kalkulation unberührt, Löschschutz, Rücknahme.</summary>
    [DatenbankFact]
    public async Task Lieferanten_von_Fremdleistungen_zuordnen_schuetzen_und_zuruecknehmen()
    {
        const string m = "986";
        using var c = await Mandant(m);
        var galvanik = await Partner(c, "Muster Galvanik GmbH", new { rollen = NurFremdbearbeiter });
        var kunde = await Partner(c, "Muster Kunde GmbH");
        var art = T(await Post(c, $"{K}/fremdleistungen", new { bezeichnung = "Verzinken", suchbegriffe = Suchbegriffe }, HttpStatusCode.Created), "kennung");
        object Preis(string? lieferant, string? nummer = null, int version = 0) => new { lieferant, lieferantennummer = nummer, version, basis = "JeKg", staffel = new[] { new { abMenge = 0, preisEuro = 1.2 } } };
        await Post(c, $"{K}/fremdleistungen/{art}/preise", Preis("Muster-Galvanik"), HttpStatusCode.Created);
        await Post(c, $"{K}/fremdleistungen/{art}/preise", Preis(null), HttpStatusCode.Created);
        Kalkulationsauftrag Fremd(string? nummer) => new("Teil", 10, 0m, null,
            [new("0010", "Drehen", 10m, 2m, 60m), new("0020", "Verzinken", 0m, 0m, 0m, Fremd: new(Abrechnungsbasis.Pauschal, 50m, 0m, 0m, 5, "Muster-Galvanik", nummer)), new("0030", "Nachverzinken", 0m, 0m, 0m, Fremd: new(Abrechnungsbasis.Pauschal, 5m, 0m, 0m, 5, "Muster-Galvanik", nummer))],
            [], [], Teil: new Teilbezug(Kunde: "Muster-Galvanik", OhneArtikel: true));
        var frei = await Post(c, K, Fremd(null), HttpStatusCode.Created);
        await Post(c, K, Fremd(galvanik), HttpStatusCode.Created);
        await db.AusfuehrenAsync($"update \"{{p}}kalkulation\".kalkulation set status = 'Freigegeben', freigegeben_am = now(), freigegeben_von = 'Test' where id = '{T(frei, "id")}'");

        // Derselbe Text als Kunde und als Lieferant sind zwei Zeilen mit eigenen Vorschlägen.
        var gruppen = (await Get(c, Z))["gruppen"]!.AsArray();
        Assert.Equal(["Kunde 2 Kalkulation 2", "Lieferant 2 Fremdarbeitsgang 1, Fremdleistungspreis 1"],
            gruppen.OrderBy(g => T(g, "bezug"), StringComparer.Ordinal).Select(g => $"{T(g, "bezug")} {T(g, "anzahl")} {string.Join(", ", g!["texte"]![0]!["fundstellen"]!.AsArray().Select(f => $"{T(f, "objektart")} {T(f, "anzahl")}"))}"));
        Assert.Equal(galvanik, T(Assert.Single(gruppen.Single(g => T(g, "bezug") == "Lieferant")!["vorschlaege"]!.AsArray()), "nummer"));
        object Lieferant(string partner) => new { zeilen = new[] { new { text = "Muster-Galvanik", bezug = "Lieferant", partner } } };
        await Post(c, Z, Lieferant(kunde), HttpStatusCode.BadRequest);

        string[] vorher = [await Stand(m, "kalkulation.kalkulation"), await Stand(m, "kalkulation.fremdleistungspreis")];
        Assert.Equal(2, N(await Post(c, Z, Lieferant(galvanik)), "objekte"));
        Assert.Equal(vorher[0], await Stand(m, "kalkulation.kalkulation"));
        async Task<JsonNode> Zugeordnet() => (await Get(c, $"{K}/fremdleistungen"))[0]!["preise"]!.AsArray().Single(p => T(p, "lieferant") is not null)!;
        Assert.Equal(("Muster-Galvanik", galvanik, 2), (T(await Zugeordnet(), "lieferant"), T(await Zugeordnet(), "lieferantennummer"), N(await Zugeordnet(), "version")));
        Assert.Equal(["Kunde"], (await Get(c, Z))["gruppen"]!.AsArray().Select(g => T(g, "bezug")));
        var id = T(await Get(c, $"{P}/nummer/{galvanik}"), "id");
        Assert.Contains("2 Kalkulationen mit Fremdarbeitsgang, 1 Fremdleistungspreis", T(await Lies(await c.DeleteAsync(U($"{P}/{id}")), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        async Task ZurueckAsync()
        {
            var l = (await Get(c, $"{Z}/laeufe"))[0]!;
            await Post(c, $"{Z}/laeufe/{T(l, "id")}/zuruecknehmen", new { version = N(l, "version") }, HttpStatusCode.NoContent);
        }
        await ZurueckAsync();
        string[] zurueck = [await Stand(m, "kalkulation.kalkulation"), await Stand(m, "kalkulation.fremdleistungspreis")];
        Assert.Equal(vorher, zurueck);
        // Nach dem Lauf von Hand anders gewählt: Die Rücknahme lässt den Preis stehen.
        var andere = await Partner(c, "Muster Andere GmbH", new { rollen = NurLieferant });
        await Post(c, Z, Lieferant(galvanik));
        await Put(c, $"{K}/fremdleistungen/preise/{T(await Zugeordnet(), "id")}", Preis("x", andere, N(await Zugeordnet(), "version")));
        await ZurueckAsync();
        Assert.Equal(andere, T(await Zugeordnet(), "lieferantennummer"));
    }

    /// <summary>Zwei Kunden mit demselben Kurznamen: Vorschau und Übernahme einer Liste halten sich an die Partnernummer der Anfrage.</summary>
    [DatenbankFact]
    public async Task Teileliste_nimmt_den_Partner_der_Anfrage_auch_bei_gleichem_Namen()
    {
        using var c = await Mandant("987");
        var (eins, zwei) = (await Partner(c, "Muster Doppel GmbH"), await Partner(c, "Muster Doppel AG", new { ort = "00002 Anderswo" }));
        var zeilen = new[] { new { zeichnungsnummer = "DP-1", index = "A", bezeichnung = "Buchse", menge = "10", verfahren = "drehteil" } };
        async Task<JsonNode> Anfrage(string partner) => (await Post(c, $"{K}/anfragen", new { kopf = new { kunde = "Muster Doppel", partner, hauptmenge = 10 }, zeilen }, HttpStatusCode.Created))["anfrage"]!;
        var a = await Anfrage(eins);
        var artikel = T(a["positionen"]![0], "artikel")!;
        Assert.Equal(eins, T(await Artikel(c, artikel), "partner"));

        async Task<string?> Bekannt(object frage) => T((await Post(c, $"{K}/anfragen/pruefen", frage))["zeilen"]![0], "artikel");
        Assert.Equal(artikel, await Bekannt(new { kunde = "Muster Doppel", partner = eins, zeilen }));
        Assert.Null(await Bekannt(new { kunde = "Muster Doppel", partner = zwei, zeilen }));
        Assert.Equal(artikel, await Bekannt(new { anfrage = T(a, "id"), zeilen }));
        var andererArtikel = T((await Anfrage(zwei))["positionen"]![0], "artikel")!;
        Assert.NotEqual(artikel, andererArtikel);
        Assert.Equal(zwei, T(await Artikel(c, andererArtikel), "partner"));
        Assert.Equal(andererArtikel, T(await Get(c, $"{V}/bekannt?kunde=x&zeichnungsnummer=dp1&partner={zwei}"), "artikel"));
    }

    /// <summary>
    /// 10.000 Artikel und 3.000 Kalkulationen eines Namens: ein Lauf hin und zurück ist vollständig und dauert etwa zehnmal so lange
    /// wie einer über ein Zehntel; jede Zeile mit jeder verglichen, wäre es das Hundertfache.
    /// </summary>
    [DatenbankFact]
    public async Task Grosse_Bestaende_lassen_sich_in_einem_Lauf_zuordnen_und_zuruecknehmen()
    {
        var klein = await Bestand("981", 1_000, 300);
        var gross = await Bestand("980", 10_000, 3_000);
        await klein(1);
        // Vier kleine Läufe statt zehn, sonst dauerte der Bezug eine Minute; die Grenze ist deshalb 10 statt 4.
        await Laufzeitvergleich.HoechstensAsync(["10.000 Artikel und 3.000 Kalkulationen"], 10, async _ => [(await klein(4), await gross(1))], ausgabe);

        async Task<Func<int, Task<TimeSpan>>> Bestand(string mandant, int artikel, int kalkulationen)
        {
            var c = await Mandant(mandant);
            c.Timeout = TimeSpan.FromMinutes(10); // Der Vergleich soll entscheiden, nicht die Vorgabe von 100 s.
            var nummer = await Partner(c, "Muster Gross GmbH");
            await Vorartikel(c, "Gross alt", "GR-0", partner: "");
            await Post(c, K, Ueberschlag("Gross alt"), HttpStatusCode.Created);
            await Vervielfachen("material", "artikel", mandant, artikel - 1, "'id', gen_random_uuid(), 'nummer', 'G' || i, 'zeichnungsnummer', 'GR-' || i, 'zeichnung_schluessel', 'GR' || i");
            await Vervielfachen("kalkulation", "kalkulation", mandant, kalkulationen - 1, "'id', gen_random_uuid(), 'nummer', 1000 + i");
            var laeufe = 0;
            // Jeder Lauf endet, wo er begann; deshalb geht es beliebig oft.
            return async anzahl =>
            {
                var uhr = Stopwatch.StartNew();
                for (var i = 0; i < anzahl; i++)
                {
                    Assert.Equal(artikel + kalkulationen, N(await Get(c, Z), "objekte"));
                    Assert.Equal(artikel + kalkulationen, N(await Post(c, Z, Wahl(("Gross alt", nummer))), "objekte"));
                    var l = (await Get(c, $"{Z}/laeufe"))[0]!;
                    await Post(c, $"{Z}/laeufe/{T(l, "id")}/zuruecknehmen", new { version = N(l, "version") }, HttpStatusCode.NoContent);
                    Assert.Equal(artikel + kalkulationen, N(await Get(c, Z), "objekte"));
                }
                uhr.Stop();
                laeufe += anzahl;
                Assert.Equal(2 * artikel * laeufe, await db.ZaehleAsync($"select count(*) from \"{{p}}material\".aenderung where mandant_nummer = '{mandant}' and aktion = 'Geändert'"));
                return uhr.Elapsed;
            };
        }
    }

    /// <summary>Kopien der einen Zeile des Mandanten; berechnete Spalten füllt die Datenbank.</summary>
    private async Task Vervielfachen(string schema, string tabelle, string mandant, int anzahl, string abweichend)
    {
        await using var verbindung = new Npgsql.NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        await using var spalten = new Npgsql.NpgsqlCommand($"select string_agg(quote_ident(column_name), ', ') from information_schema.columns where table_schema = '{db.Praefix}{schema}' and table_name = '{tabelle}' and is_generated = 'NEVER'", verbindung);
        var liste = (string)(await spalten.ExecuteScalarAsync())!;
        await using var kopie = new Npgsql.NpgsqlCommand($"insert into \"{db.Praefix}{schema}\".{tabelle} ({liste}) select {liste} from (select (jsonb_populate_record(a, jsonb_build_object({abweichend}))).* from \"{db.Praefix}{schema}\".{tabelle} a, generate_series(1, {anzahl}) i where a.mandant_nummer = '{mandant}') x", verbindung);
        Assert.Equal(anzahl, await kopie.ExecuteNonQueryAsync());
    }

    [DatenbankFact]
    public async Task Ruecknahme_laesst_spaetere_Entscheidungen_stehen()
    {
        using var c = await Mandant("976");
        var (eins, zwei) = (await Partner(c, "Muster Eins"), await Partner(c, "Muster Zwei"));
        var artikel = T(await Vorartikel(c, "Alter Name", "R-1", ""), "artikel")!;
        await Vorartikel(c, "Alter Name", "R-2", "");
        var anfrage = (await Post(c, $"{K}/anfragen", new { kopf = new { kunde = "Alter Name" }, zeilen = Array.Empty<object>() }, HttpStatusCode.Created))["anfrage"]!;
        var lauf = T(await Post(c, Z, Wahl(("Alter Name", eins))), "lauf");
        var a = (await Artikel(c, artikel)).AsObject();
        a["partner"] = zwei;
        await Put(c, $"{A}/{T(a, "id")}", a);
        var kopf = await Get(c, $"{K}/anfragen/{N(anfrage, "nummer")}");
        await Put(c, $"{K}/anfragen/{T(kopf, "id")}", new { kopf = new { kunde = "x", partner = zwei }, version = N(kopf, "version") });

        var gelesen = (await Get(c, $"{Z}/laeufe"))[0]!;
        await Post(c, $"{Z}/laeufe/{lauf}/zuruecknehmen", new { version = N(gelesen, "version") }, HttpStatusCode.NoContent);
        Assert.Equal(zwei, T(await Artikel(c, artikel), "partner"));
        Assert.Equal(zwei, T(await Get(c, $"{K}/anfragen/{N(anfrage, "nummer")}"), "partner"));
        Assert.Equal(1, N(await Get(c, Z), "objekte"));
    }

    // ---------- Import ----------

    private static JsonObject Datei(string text, object? mehr = null, Encoding? satz = null)
    {
        var e = mehr is null ? [] : JsonSerializer.SerializeToNode(mehr)!.AsObject();
        e["dateiname"] = "C:\\Export\\kunden.csv";
        e["inhalt"] = Convert.ToBase64String((satz ?? Encoding.UTF8).GetBytes(text));
        return e;
    }

    [DatenbankFact]
    public async Task Import_ganz_oder_gar_nicht_wiederholbar_mit_Entscheidung_je_Prueffall()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var c = await Mandant("977");
        var vorhanden = await Partner(c, "Muster Bestand GmbH", new { ort = "00001 Musterstadt" });
        const string kopf = "Kundennr;Firma;Straße;PLZ;Ort;Land;USt-IdNr;Telefon;Ansprechpartner\r\n";
        const string gut = "D1;Müller Größe GmbH;Musterweg 1;1;Musterstadt;AT;;+43 000 1;Erika Beispiel\r\nD2;Beispiel Nord;Allee 2;00002;Beispielhausen;;DE000000100;;\r\n;Muster Bestand;;00001;Musterstadt;;;;\r\n;Muster Bestand;;00009;Woanders;;;;\r\n";
        const string schlecht = "D3;;;00003;Demoheim;;;;\r\nD4;Beispiel Süd;;12;Demoheim;;DE123;;\r\n";

        // Ein Fehler verhindert den ganzen Lauf.
        var w1252 = Encoding.GetEncoding(1252);
        var v = await Post(c, $"{I}/vorschau", Datei(kopf + gut + schlecht, satz: w1252));
        Assert.Equal(("Windows", ";", true, 6), (T(v, "zeichensatz"), T(v, "trennzeichen"), v["mitKopf"]!.GetValue<bool>(), N(v, "gesamt")));
        Assert.Equal((2, 1, 1, 2), (N(v, "neu"), N(v, "vorhanden"), N(v, "pruefen"), N(v, "fehler")));
        Assert.Equal("Müller Größe GmbH", T(v["zeilen"]![0], "name"));
        var spalte = v["spalten"]!.AsArray()[^1]!;
        Assert.Equal(("Ansprechpartner", "Ignorieren", true), (T(spalte, "kopf"), T(spalte, "feld"), spalte["person"]!.GetValue<bool>()));
        var fehler = v["zeilen"]!.AsArray().Where(z => T(z, "befund") == "Fehler").ToList();
        Assert.Equal([6, 7], fehler.Select(z => N(z!, "zeile")));
        Assert.Contains("Der Name fehlt.", fehler[0]!["meldungen"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(2, fehler[1]!["meldungen"]!.AsArray().Count);
        Assert.Contains("2 Zeilen sind fehlerhaft", T(await Post(c, I, Datei(kopf + gut + schlecht), HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}partner\".partner where mandant_nummer = '977'"));

        // Veraltete Vorschau: nichts. Mit Entscheidung für Zeile 5 entstehen genau drei.
        await Post(c, I, Datei(kopf + gut, new { erwartet = 7 }), HttpStatusCode.Conflict);
        var spalten = v["spalten"]!.AsArray().Select(s => T(s, "feld")).ToArray();
        var r = await Post(c, I, Datei(kopf + gut, new { spalten, anlegen = Zeile5, erwartet = 3, aktivWennVollstaendig = true }));
        Assert.Equal((3, 1, 0), (N(r, "angelegt"), N(r, "vorhanden"), N(r, "ausgelassen")));
        Assert.Equal((int.Parse(vorhanden, System.Globalization.CultureInfo.InvariantCulture) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), T(r, "ersteNummer"));
        var neu = await Get(c, $"{P}/nummer/{T(r, "ersteNummer")}");
        Assert.Equal(("Müller Größe GmbH", "D1", "1", "AT"), (T(neu, "name"), T(neu, "debitorennummer"), T(neu["adressen"]![0], "plz"), T(neu, "land")));
        Assert.Empty(neu["ansprechpartner"]!.AsArray());
        Assert.Equal("Angelegt", T((await Get(c, $"{P}/{T(neu, "id")}/aenderungen")).AsArray()[^1], "aktion"));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}partner\".ansprechpartner where mandant_nummer = '977'"));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}partner\".aenderung where mandant_nummer = '977' and aenderungen::text like '%Erika%'"));

        // Dieselbe Datei noch einmal: alles vorhanden, die Zuordnung ist gemerkt.
        v = await Post(c, $"{I}/vorschau", Datei(kopf + gut));
        Assert.Equal((0, 4, 0, true), (N(v, "neu"), N(v, "vorhanden"), N(v, "pruefen"), v["gemerkt"]!.GetValue<bool>()));
        await Post(c, I, Datei(kopf + gut), HttpStatusCode.Conflict);
        // Der nächste von Hand angelegte Partner bekommt die Nummer dahinter.
        Assert.Equal((int.Parse(T(r, "letzteNummer")!, System.Globalization.CultureInfo.InvariantCulture) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), await Partner(c, "Beispiel Danach"));

        // Ansprechpartner nur mit ausdrücklicher Zuordnung; gemerkt wird sie nicht.
        spalten[^1] = "Ansprechpartner";
        r = await Post(c, I, Datei(kopf + "D9;Beispiel Person;;;;;;;Erika Beispiel\r\n", new { spalten }));
        Assert.Equal("Erika Beispiel", T((await Get(c, $"{P}/nummer/{T(r, "ersteNummer")}"))["ansprechpartner"]![0], "name"));
        v = await Post(c, $"{I}/vorschau", Datei(kopf + gut));
        Assert.Equal("Ignorieren", T(v["spalten"]!.AsArray()[^1], "feld"));
        Assert.Equal([1, 3], (await Get(c, $"{I}/laeufe")).AsArray().Select(l => N(l!, "angelegt")));
        Assert.Equal("kunden.csv", T((await Get(c, $"{I}/laeufe"))[0], "dateiname"));

        // Was keine Partnerliste ist, sagt es.
        Assert.Contains("Der Name fehlt", T(await Post(c, $"{I}/vorschau", Datei("PLZ;Ort\n00001;Musterstadt")), "problem"), StringComparison.Ordinal);
        Assert.Contains("zwei Spalten", T(await Post(c, $"{I}/vorschau", Datei("a;b\n1;2", new { mitKopf = true, spalten = ZweimalName })), "problem"), StringComparison.Ordinal);
        Assert.Equal("Die Datei ist leer.", T(await Post(c, $"{I}/vorschau", new { }), "problem"));
    }

    [DatenbankFact]
    public async Task Import_von_5000_Zeilen_ist_flott_und_gleichzeitig_nur_einmal_wirksam()
    {
        // Verglichen wird mit zehn Dateien über je ein Zehntel. Jede geht in einen eigenen, leeren Mandanten: Sonst wüchse der Bestand auch beim Bezug.
        await Lauf("982", 500);
        await Laufzeitvergleich.HoechstensAsync(["Vorschau", "Import", "Zweite Vorschau"], 4, async versuch =>
        {
            var klein = new List<(TimeSpan Vorschau, TimeSpan Import, TimeSpan Zweite)>();
            for (var i = 0; i < 10; i++)
            {
                klein.Add(await Lauf($"8{versuch}{i}", 500));
            }
            var gross = await Lauf($"83{versuch}", 5000);
            TimeSpan Summe(Func<(TimeSpan Vorschau, TimeSpan Import, TimeSpan Zweite), TimeSpan> teil) => klein.Aggregate(TimeSpan.Zero, (s, k) => s + teil(k));
            return [(Summe(k => k.Vorschau), gross.Vorschau), (Summe(k => k.Import), gross.Import), (Summe(k => k.Zweite), gross.Zweite)];
        }, ausgabe);

        async Task<(TimeSpan Vorschau, TimeSpan Import, TimeSpan Zweite)> Lauf(string mandant, int zeilen)
        {
            using var c = await Mandant(mandant);
            c.Timeout = TimeSpan.FromMinutes(10);
            // Ziffern unterscheiden die Namen: lauter verschiedene Firmen.
            var text = "Name;Straße;PLZ;Ort;Telefon;E-Mail;Debitorennummer\r\n" + string.Concat(Enumerable.Range(1, zeilen).Select(i => $"Muster Firma {i} GmbH;Musterweg {i};{i % 90:00000};Musterstadt;+49 000 {70000 + i};info@firma{i}.example.com;D{i}\r\n"));
            var uhr = Stopwatch.StartNew();
            var v = await Post(c, $"{I}/vorschau", Datei(text));
            var vorschau = uhr.Elapsed;
            Assert.Equal((zeilen, zeilen, 50), (N(v, "gesamt"), N(v, "neu"), v["zeilen"]!.AsArray().Count));
            uhr.Restart();
            var antworten = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => c.PostAsJsonAsync(U(I), Datei(text, new { erwartet = zeilen, aktivWennVollstaendig = true }))));
            var lauf = uhr.Elapsed;
            Assert.Equal(1, antworten.Count(a => a.StatusCode == HttpStatusCode.OK));
            Assert.All(antworten.Where(a => a.StatusCode != HttpStatusCode.OK), a => Assert.Equal(HttpStatusCode.Conflict, a.StatusCode));
            Assert.Equal(zeilen, await db.ZaehleAsync($"select count(distinct nummer) from \"{{p}}partner\".partner where mandant_nummer = '{mandant}'"));
            Assert.Equal(zeilen, await db.ZaehleAsync($"select count(*) from \"{{p}}partner\".adresse where mandant_nummer = '{mandant}'"));
            uhr.Restart();
            v = await Post(c, $"{I}/vorschau", Datei(text));
            Assert.Equal((0, zeilen), (N(v, "neu"), N(v, "vorhanden")));
            return (vorschau, lauf, uhr.Elapsed);
        }
    }

    [DatenbankFact]
    public async Task Import_ohne_Platz_im_Nummernkreis_legt_nichts_an()
    {
        using var c = await Mandant("979");
        var kreis = (await Get(c, "/api/system/nummernkreise")).AsArray().Single(k => T(k, "kreis") == "partner.stamm")!;
        await Put(c, "/api/system/nummernkreise/partner.stamm", new { von = 100000, bis = 100001, warnschwelleProzent = 90, version = N(kreis, "version") });
        var problem = await Post(c, I, Datei("Name\nMuster A\nBeispiel B\nDemo C\n"), HttpStatusCode.Conflict);
        Assert.Contains("SNRO", T(problem, "detail"), StringComparison.Ordinal);
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}partner\".partner where mandant_nummer = '979'"));
        Assert.Equal(2, N(await Post(c, I, Datei("Name\nMuster A\nBeispiel B\n")), "angelegt"));
    }

    // ---------- Migration ----------

    private static readonly (Type Modul, string Kontext, string Vorher)[] Schritte =
    [
        (typeof(MaterialModule), "TwErp.Material.Persistenz.MaterialDbContext", "20261223003222_Zeichnungsangaben"),
        (typeof(RessourcenModule), "TwErp.Ressourcen.Persistenz.RessourcenDbContext", "20261222201642_Arbeitsraum"),
        (typeof(PartnerModule), "TwErp.Partner.Persistenz.PartnerDbContext", "20261222221415_Anfang"),
        (typeof(KalkulationModule), "TwErp.Kalkulation.Persistenz.KalkulationDbContext", "20261223004312_Anfragemappe"),
    ];

    /// <summary>Stand v2026.12.19 mit Daten, dann vor, zurück und wieder vor: Die Kundennamen bleiben, nichts ist von selbst zugeordnet.</summary>
    [DatenbankFact]
    public async Task Migration_vom_Stand_v2026_12_19_behaelt_die_Kundennamen_und_ordnet_nichts_zu()
    {
        var q = db.Praefix + "u1_";
        string S(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Administrator);
        var texte = await db.ZaehleAsync(S("select count(*) from \"{q}material\".artikel where kunde is not null"));
        Assert.Equal(7, texte);
        async Task Wandern(bool vor)
        {
            await using var scope = host.Services.CreateAsyncScope();
            foreach (var (modul, kontext, vorher) in Schritte)
            {
                await ((DbContext)scope.ServiceProvider.GetRequiredService(modul.Assembly.GetType(kontext)!)).GetService<IMigrator>().MigrateAsync(vor ? null : vorher);
            }
        }
        await Wandern(false);
        Assert.Equal(0, await db.ZaehleAsync(S("select count(*) from information_schema.columns where table_schema in ('{q}material', '{q}ressourcen') and column_name in ('partner', 'partner_lauf')")));
        // Im alten Stand: dieselbe Zeichnung in zwei Schreibweisen, das ließ der alte Index zu.
        await db.AusfuehrenAsync(S("""
            update "{q}material".artikel set kunde = 'DEMOKUNDE 10001 GmbH', kunde_schluessel = 'DEMOKUNDE 10001 GMBH', zeichnungsnummer = 'Z-2041-07', zeichnung_schluessel = 'Z204107' where nummer = '50000004' and mandant_nummer = '900'
            """));
        await Wandern(true);
        Assert.Equal(texte, await db.ZaehleAsync(S("select count(*) from \"{q}material\".artikel where kunde is not null and partner is null and partner_lauf is null")));

        var liste = await Get(c, Z);
        Assert.Contains("DEMOKUNDE 10001 GmbH", liste.ToJsonString(), StringComparison.Ordinal);
        var alle = Wahl(("Demokunde 10001", "100001"), ("DEMOKUNDE 10001 GmbH", "100001"), ("Demokunde 10002", "100002"));
        var r = await Post(c, Z, alle);
        Assert.Equal(["DEMOKUNDE 10001 GmbH", "Demokunde 10001"], r["offen"]!.AsArray().Select(o => T(o, "text")).Order(StringComparer.Ordinal));
        // Ein dritter Artikel dieses Namens trägt seit eben den anderen.
        Assert.Equal(2, N(r, "objekte"));

        // Rückwärts geht auch mit Zuordnungen: Der Name steht noch da.
        await Wandern(false);
        await Wandern(true);
        Assert.Equal(texte, await db.ZaehleAsync(S("select count(*) from \"{q}material\".artikel where kunde is not null")));
    }
}
