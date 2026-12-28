using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Contracts;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang;

namespace TwErp.Datenbank.Tests;

/// <summary>Angebot Paket 3 gegen PostgreSQL: Freigabe, die sperrt, Nachfassen, Annahme, Absage, Vertrag für den Auftrag, Preisvereinbarung, Migration.</summary>
public sealed partial class AngebotDatenbankTests
{
    private const string E = "/api/angebot/einstellung";

    private static readonly int[] Zehn = [10];
    private static readonly int[] Unbekannt = [999];

    private static string Heute(int tage = 0) => DateOnly.FromDateTime(DateTime.Now).AddDays(tage).ToString("yyyy-MM-dd", null);

    private static string? Freigabestand(JsonNode a) => T(a["freigabe"], "status");

    private static List<string> Gruende(JsonNode a) => [.. Liste(a["freigabe"]!, "gruende").Select(g => g.ToString().Replace('\u00a0', ' '))];

    /// <summary>Preis von Hand in der ersten Mengenzeile (10 Stück, je 10; kalkuliert 66,77).</summary>
    private static async Task<JsonNode> Preis(HttpClient c, JsonNode a, decimal preis)
    {
        var e = Eingabe(await Get(c, Pfad(a)));
        var z = Liste(Liste(e, "positionen")[0], "mengen")[0];
        (z["nachlass"], z["preis"]) = (null, preis);
        return await Put(c, Pfad(a), e);
    }

    private static Task<JsonNode> Anfordern(HttpClient c, JsonNode a, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(c, Pfad(a) + "/freigabe/anfordern", new { version = I(a, "version"), grund = "Eilt" }, erwartet);

    private static Task<JsonNode> Entscheiden(HttpClient c, JsonNode a, bool ja, string? grund = null, HttpStatusCode erwartet = HttpStatusCode.OK) =>
        Post(c, Pfad(a) + "/freigabe/entscheiden", new { version = I(a, "version"), freigeben = ja, grund }, erwartet);

    private static Task<JsonNode> Ausgeben(HttpClient c, JsonNode a, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(c, Pfad(a) + "/ausgeben", new { version = I(a, "version") }, erwartet);

    private async Task<JsonNode> Versendet(string zeichnung, string partner = "100001")
    {
        var (a, _, _) = await Fertig(zeichnung, partner);
        using var vertrieb = await Vertrieb();
        a = await Ausgeben(vertrieb, a);
        return await Post(vertrieb, Pfad(a) + "/versendet", new { version = I(a, "version"), weg = "EMail" });
    }

    private async Task<List<JsonNode>> Aufgaben(HttpClient c, JsonNode a)
    {
        await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);
        return Liste(await Get(c, $"/api/vorgang/aufgaben?nummern={T(a, "nummer")}/{I(a, "versionsnummer")}"), "zeilen");
    }

    // ---- Freigabe ----

    /// <summary>
    /// 10 Stück: Selbstkosten (10,80 + 40) × 1,15 = 58,42 €, je Stück 5,842 → 5,84, also 58,40 je 10. Für 58,39 fehlt ein Cent; der Nachlass ist (66,77 − 58,39) ÷ 66,77 = 12,55 %.
    /// </summary>
    [DatenbankFact]
    public async Task Freigabe_sperrt_bis_eine_zweite_Person_entscheidet_und_verraet_die_Preisgrenze_nicht()
    {
        var (a, _, _) = await Fertig("FG");
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        Assert.False(a["freigabe"]!["sperrt"]!.GetValue<bool>());
        await Anfordern(vertrieb, a, HttpStatusCode.Conflict);

        // Genau die Preisgrenze ist frei; nur gerechnet, damit 58,40 nicht als eigene Eingabe im Protokoll steht.
        var genau = Eingabe(a);
        Liste(Liste(genau, "positionen")[0], "mengen")[0]["preis"] = 58.40m;
        Assert.Equal(["Nachlass 12,5 % über 5 %"], Gruende(await Post(vertrieb, Pfad(a) + "/rechnen", genau)));
        a = await Preis(vertrieb, a, 58.39m);
        // Dass auch die Preisgrenze unterschritten ist, erfährt der Vertrieb nicht: Die Freigabe ist ohnehin nötig.
        Assert.Equal(["Nachlass 12,6 % über 5 %"], Gruende(a));
        var gesperrt = await Ausgeben(vertrieb, a, HttpStatusCode.Conflict);
        Assert.Contains("zweite Person", T(gesperrt, "detail"), StringComparison.Ordinal);
        // Auch der Administrator kommt ohne Freigabe nicht vorbei; er sieht aber die Grenze.
        await Ausgeben(admin, a, HttpStatusCode.Conflict);
        Assert.Equal("Position 10, 10 Stk: 58,39 € je 10 unter der Preisgrenze 58,40 €", Gruende(await Get(admin, Pfad(a)))[1]);

        a = await Anfordern(vertrieb, a);
        Assert.Equal(("Angefordert", "demo.vertrieb", "Eilt", false), (Freigabestand(a), T(a["freigabe"], "angefordertVon"), T(a["freigabe"], "bitte"), a["freigabe"]!["darfEntscheiden"]!.GetValue<bool>()));
        await Anfordern(vertrieb, a, HttpStatusCode.Conflict);
        await Entscheiden(vertrieb, a, true, erwartet: HttpStatusCode.Forbidden);
        // Die Aufgabe geht an Personen, die freigeben dürfen; „test“ ist keine angelegte.
        using var leitung = await Angemeldet("demo.vertriebsleitung", "Demo-Vertriebsleitung-900!");
        var aufgabe = Assert.Single(await Aufgaben(leitung, a));
        Assert.Equal("angebot.freigabe.offen", T(aufgabe, "typ"));
        Assert.Equal(1, I(await Get(vertrieb, $"{V}?nachfassen=Freigabe&suche={T(a, "nummer")}"), "treffer"));

        await Entscheiden(admin, a, false, erwartet: HttpStatusCode.BadRequest);
        a = await Entscheiden(admin, a, false, "Nur mit Rahmenvertrag");
        Assert.Equal(("Abgelehnt", "Nur mit Rahmenvertrag"), (Freigabestand(a), T(a["freigabe"], "text")));
        Assert.Equal("angebot.freigabe.entschieden", T(Assert.Single(await Aufgaben(vertrieb, a)), "typ"));
        await Ausgeben(vertrieb, a, HttpStatusCode.Conflict);

        // Freigegeben, dann einen Cent billiger: Die Freigabe ist weg. Teurer stört sie nicht.
        a = await Entscheiden(admin, await Anfordern(vertrieb, a), true);
        Assert.Equal(("angebot.freigabe.erteilt", "Freigegebenes Angebot ausgeben"), (T(Assert.Single(await Aufgaben(vertrieb, a)), "typ"), T(Assert.Single(await Aufgaben(vertrieb, a)), "typBezeichnung")));
        Assert.Equal(("Erteilt", false), (Freigabestand(a), a["freigabe"]!["sperrt"]!.GetValue<bool>()));
        a = await Preis(vertrieb, a, 58.38m);
        Assert.Equal(("Keine", true), (Freigabestand(a), a["freigabe"]!["sperrt"]!.GetValue<bool>()));
        await Ausgeben(vertrieb, a, HttpStatusCode.Conflict);
        a = await Entscheiden(admin, await Anfordern(vertrieb, a), true);
        a = await Preis(vertrieb, a, 58.39m);
        Assert.Equal("Erteilt", Freigabestand(a));
        var protokoll = await Get(vertrieb, Pfad(a) + "/aenderungen");
        a = await Ausgeben(vertrieb, a);
        Assert.Equal(("Freigegeben", "test"), (T(a, "status"), T(a["freigabe"], "entschiedenVon")));
        Assert.Empty(await Aufgaben(vertrieb, a));

        Assert.All(new[] { gesperrt, a, protokoll, aufgabe }, n =>
            // 58,40 als Betrag; „12:26:58.49“ ist nur eine Uhrzeit.
            Assert.DoesNotMatch(@"(?<!:)58[.,]4", n.ToJsonString()));
        // Die nächste Version fängt ohne Freigabe an.
        var v2 = await Post(vertrieb, Pfad(a) + "/version", new { version = I(a, "version") }, HttpStatusCode.Created);
        Assert.Equal(("Keine", true), (Freigabestand(v2), v2["freigabe"]!["sperrt"]!.GetValue<bool>()));
    }

    /// <summary>
    /// Die Preisgrenze durch Probieren finden: Mit 20 % erlaubtem Nachlass entscheidet zwischen 58,40 und 58,39 nur sie. Beim Rechnen sind beide Antworten gleich; gesichert steht der Befund da,
    /// und jeder Versuch im Protokoll.
    /// </summary>
    [DatenbankFact]
    public async Task Beim_Tippen_verraet_nichts_die_Preisgrenze_und_jeder_gesicherte_Versuch_steht_im_Protokoll()
    {
        var (a, _, _) = await Fertig("PG");
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var stand = await Get(admin, E);
        try
        {
            stand = await Put(admin, E, Mit(stand, x => x["freigabeAbNachlass"] = 20m));
            async Task<string> Rechne(HttpClient c, decimal preis)
            {
                var e = Eingabe(await Get(c, Pfad(a)));
                (Liste(Liste(e, "positionen")[0], "mengen")[0]["nachlass"], Liste(Liste(e, "positionen")[0], "mengen")[0]["preis"]) = (null, preis);
                return (await Post(c, Pfad(a) + "/rechnen", e))["freigabe"]!.ToJsonString();
            }
            var frei = await Rechne(vertrieb, 58.40m);
            Assert.Equal(frei, await Rechne(vertrieb, 58.39m));
            Assert.Equal(frei, await Rechne(vertrieb, 60m));
            Assert.Contains("\"sperrt\":false", frei, StringComparison.Ordinal);
            Assert.Contains("\"erstBeimSichern\":true", frei, StringComparison.Ordinal);
            // Wer sie sehen darf, sieht sie sofort.
            Assert.Contains("58,40", await Rechne(admin, 58.39m), StringComparison.Ordinal);

            async Task<int> Vermerkt(string text) => (await Get(admin, Pfad(a) + "/aenderungen")).ToJsonString().Split(text).Length - 1;
            a = await Preis(vertrieb, a, 58.40m);
            Assert.False(a["freigabe"]!["sperrt"]!.GetValue<bool>());
            Assert.Equal(0, await Vermerkt("Freigabe n\\u00F6tig"));
            a = await Preis(vertrieb, a, 58.39m);
            Assert.Equal(["Preisabweichung"], Gruende(a));
            Assert.Equal(1, await Vermerkt("Freigabe n\\u00F6tig"));
            // Gesperrt und dann noch einmal gerechnet: wieder dieselbe Antwort.
            Assert.Equal(frei, await Rechne(vertrieb, 58.39m));
            var version = I(a, "version");
            Assert.Contains("Preisabweichung", T(await Ausgeben(vertrieb, a, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
            await Ausgeben(vertrieb, a, HttpStatusCode.Conflict);
            Assert.Equal(2, await Vermerkt("Ausgeben abgelehnt"));
            Assert.Equal(version, I(await Get(vertrieb, Pfad(a)), "version"));

            // Freigegeben zu 58,39: Auch das Rechnen danach sagt zu jedem höheren oder gleichen Preis dasselbe.
            a = await Entscheiden(admin, await Anfordern(vertrieb, a), true);
            Assert.Equal(await Rechne(vertrieb, 58.40m), await Rechne(vertrieb, 58.39m));
            Assert.DoesNotContain("reisgrenze", (await Get(vertrieb, Pfad(a) + "/aenderungen")).ToJsonString(), StringComparison.Ordinal);
        }
        finally
        {
            await Put(admin, E, Mit(stand, x => x["freigabeAbNachlass"] = 5m));
        }
    }

    /// <summary>
    /// Mit 5 % erlaubtem Nachlass brauchen 60,00 (10,1 %) und 58,39 (12,6 %) beide die Freigabe, nur 58,39 liegt unter der Preisgrenze 58,40. Stünde „Freigabe nötig“ nur dort im Protokoll, wäre die Grenze verraten.
    /// </summary>
    [DatenbankFact]
    public async Task Das_Protokoll_unterscheidet_nicht_zwischen_Nachlass_ueber_und_unter_der_Preisgrenze()
    {
        var (a, _, _) = await Fertig("PU");
        using var vertrieb = await Vertrieb();
        async Task<int> Vermerkt() => (await Get(vertrieb, Pfad(a) + "/aenderungen")).ToJsonString().Split("Freigabe n\\u00F6tig").Length - 1;
        a = await Preis(vertrieb, a, 60m);
        Assert.Equal(1, await Vermerkt());
        a = await Preis(vertrieb, a, 58.39m);
        Assert.Equal(2, await Vermerkt());
    }

    [DatenbankFact]
    public async Task Wer_mitgearbeitet_hat_gibt_nicht_frei_auch_nicht_der_Administrator()
    {
        var (a, _, _) = await Fertig("VA");
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        await Preis(vertrieb, a, 60m);
        a = await Preis(admin, a, 59m);
        a = await Anfordern(vertrieb, a);
        var sicht = await Get(admin, Pfad(a));
        Assert.False(sicht["freigabe"]!["darfEntscheiden"]!.GetValue<bool>());
        Assert.Contains("mitgearbeitet", T(sicht["freigabe"], "hindernis"), StringComparison.Ordinal);
        await Entscheiden(admin, a, true, erwartet: HttpStatusCode.Forbidden);
        var stand = await Get(admin, E);
        try
        {
            stand = await Put(admin, E, Mit(stand, x => x["vierAugen"] = false));
            Assert.Equal("Erteilt", Freigabestand(await Entscheiden(admin, a, true)));
        }
        finally
        {
            await Put(admin, E, Mit(stand, x => x["vierAugen"] = true));
        }
    }

    /// <summary>Ohne demo.system ist demo.admin der einzige Freigeber im Demomandanten: Fragt er selbst, kann ihm niemand helfen, bis es einen zweiten gibt.</summary>
    [DatenbankFact]
    public async Task Wer_die_Freigabe_anfordert_bekommt_nicht_selbst_die_Aufgabe()
    {
        var (a, _, _) = await Fertig("SF");
        using var demo = await Angemeldet("demo.admin", "Demo-Admin-900!");
        using var admin = db.Client();
        await db.AusfuehrenAsync("update \"{p}benutzer\".benutzer set aktiv = false where anmeldename in ('demo.system', 'demo.vertriebsleitung')");
        try
        {
            a = await Anfordern(demo, await Preis(demo, a, 60m));
            Assert.Contains("einem weiteren Benutzer das Recht", T(a["freigabe"], "hindernis"), StringComparison.Ordinal);
            Assert.Empty(await Aufgaben(demo, a));

            var rolle = Assert.Single((await Get(admin, "/api/system/rollen")).AsArray(), r => T(r, "name") == Systemrollen.Administrator);
            var zweiter = await Post(admin, "/api/system/benutzer", new { anmeldename = "zweiter.freigeber", name = "Zweiter Freigeber", startpasswort = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)) + "a!", mandanten = new[] { new { nummer = "900", rollen = new[] { T(rolle, "id") } } } }, HttpStatusCode.Created);
            try
            {
                Assert.Empty(await Aufgaben(demo, a));
                var aufgabe = Assert.Single(Liste(await Get(admin, $"/api/vorgang/aufgaben?sicht=Alle&nummern={T(a, "nummer")}/{I(a, "versionsnummer")}"), "zeilen"));
                Assert.Equal(("angebot.freigabe.offen", "Zweiter Freigeber"), (T(aufgabe, "typ"), T(aufgabe, "zustaendig")));
                Assert.Contains("mitgearbeitet", T((await Get(demo, Pfad(a)))["freigabe"], "hindernis"), StringComparison.Ordinal);
            }
            finally
            {
                await Put(admin, $"/api/system/benutzer/{T(zweiter, "id")}", new { name = "Zweiter Freigeber", aktiv = false, mandanten = Array.Empty<object>(), version = I(zweiter, "version") });
            }
        }
        finally
        {
            await db.AusfuehrenAsync("update \"{p}benutzer\".benutzer set aktiv = true where anmeldename in ('demo.system', 'demo.vertriebsleitung')");
        }
    }

    /// <summary>Freigabe und Änderung gleichzeitig: Nur eine kommt durch. Gewinnt die Änderung, ist nichts freigegeben; gewinnt die Freigabe, gilt sie dem gesehenen Stand.</summary>
    [DatenbankFact]
    public async Task Gleichzeitige_Freigabe_und_Aenderung()
    {
        var (a, _, _) = await Fertig("GF");
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        a = await Preis(vertrieb, a, 60m);
        for (var i = 0; i < 6; i++)
        {
            a = await Anfordern(vertrieb, a);
            var e = Eingabe(a);
            Liste(Liste(e, "positionen")[0], "mengen")[0]["preis"] = 59m - i;
            var antworten = await Task.WhenAll(admin.PostAsJsonAsync(U(Pfad(a) + "/freigabe/entscheiden"), new { version = I(a, "version"), freigeben = true }), vertrieb.PutAsJsonAsync(U(Pfad(a)), e));
            Assert.Single(antworten, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Single(antworten, r => r.StatusCode == HttpStatusCode.Conflict);
            var freigegeben = antworten[0].StatusCode == HttpStatusCode.OK;
            a = await Get(vertrieb, Pfad(a));
            Assert.Equal(freigegeben ? "Erteilt" : "Angefordert", Freigabestand(a));
            Assert.Equal(!freigegeben, a["freigabe"]!["sperrt"]!.GetValue<bool>());
            a = await Preis(vertrieb, a, 58m - i);
            if (Freigabestand(a) == "Angefordert")
            {
                a = await Entscheiden(admin, a, false, "neu");
            }
        }
    }

    /// <summary>718,20 € aus der Kalkulation (586,20 + 132,00) und 9.281,80 € von Hand sind genau 10.000,00 €.</summary>
    [DatenbankFact]
    public async Task Genau_zehntausend_Euro_sind_frei_ein_Cent_mehr_nicht()
    {
        var (a, _, _) = await Fertig("ZT");
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var stand = await Get(admin, E);
        try
        {
            Assert.Null(stand["freigabeAbFreiemPreis"]);
            foreach (var (preis, noetig) in new[] { (9281.79m, false), (9281.80m, false), (9281.81m, true) })
            {
                var e = Eingabe(a);
                var positionen = e["positionen"]!.AsArray();
                if (positionen.Count > 2)
                {
                    positionen.RemoveAt(2);
                }
                positionen.Add(new JsonObject { ["art"] = "Frei", ["bezeichnung"] = "Montage", ["preisgrund"] = "Schätzung", ["mengen"] = new JsonArray(new JsonObject { ["menge"] = 1m, ["einheit"] = "STK", ["preis"] = preis }) });
                a = await Put(vertrieb, Pfad(a), e);
                Assert.Equal(718.20m + preis, D(a["summe"]!, "angebotswert"));
                Assert.Equal(noetig ? ["Angebotswert 10.000,01 € über 10.000,00 €"] : [], Gruende(a));
            }
            // Die Grenze für freie Preise ist im Demomandanten aus; eingeschaltet greift sie sofort, auch an offenen Entwürfen.
            stand = await Put(admin, E, Mit(stand, x => x["freigabeAbFreiemPreis"] = 500m));
            Assert.Equal(2, Gruende(await Get(vertrieb, Pfad(a))).Count);
        }
        finally
        {
            await Put(admin, E, Mit(stand, x => x["freigabeAbFreiemPreis"] = null));
        }
    }

    // ---- Nachfassen ----

    [DatenbankFact]
    public async Task Nachfassen_nach_sieben_und_drei_Arbeitstage_vor_Ablauf()
    {
        var a = await Versendet("NF");
        using var vertrieb = await Vertrieb();
        await using (var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test"))
        {
            var kalender = scope.ServiceProvider.GetRequiredService<IBetriebskalender>();
            Assert.Equal((await kalender.ArbeitstagAsync(DateOnly.FromDateTime(DateTime.Now), 7)).ToString("yyyy-MM-dd", null), T(a, "nachfassenAm"));
        }
        Assert.Empty(await Aufgaben(vertrieb, a));
        var id = T(a, "id");
        await db.AusfuehrenAsync($"update \"{{p}}angebot\".angebot set nachfassen_am = '{Heute()}' where id = '{id}'");
        var aufgabe = Assert.Single(await Aufgaben(vertrieb, a));
        Assert.Equal("angebot.nachfassen.faellig", T(aufgabe, "typ"));
        var zeile = Liste(await Get(vertrieb, $"{V}?nachfassen=Faellig&suche={T(a, "nummer")}"), "zeilen").Single();
        Assert.True(zeile["faellig"]!.GetValue<bool>());

        await Post(vertrieb, Pfad(a) + "/nachfassen", new { version = I(a, "version") }, HttpStatusCode.BadRequest);
        await Post(vertrieb, Pfad(a) + "/nachfassen", new { version = I(a, "version"), text = "x", wieder = Heute() }, HttpStatusCode.BadRequest);
        using var kalkulator = await Kalkulator();
        await Post(kalkulator, Pfad(a) + "/nachfassen", new { version = I(a, "version"), text = "x" }, HttpStatusCode.Forbidden);
        a = await Post(vertrieb, Pfad(a) + "/nachfassen", new { version = I(a, "version"), text = "Entscheidet nächste Woche" });
        Assert.Equal((null, "Entscheidet nächste Woche"), (T(a, "nachfassenAm"), T(Liste(a, "nachfassungen").Single(), "text")));
        Assert.Empty(await Aufgaben(vertrieb, a));

        // Kurz vor dem Ablauf kommt die zweite Aufgabe, auch wenn gestern schon telefoniert wurde.
        await db.AusfuehrenAsync($"update \"{{p}}angebot\".angebot set erinnern_ab = '{Heute()}' where id = '{id}'; update \"{{p}}angebot\".nachfassung set tag = '{Heute(-1)}' where angebot_id = '{id}'");
        Assert.Contains("gilt nur bis", T(Assert.Single(await Aufgaben(vertrieb, a)), "text"), StringComparison.Ordinal);
        await Post(vertrieb, Pfad(a) + "/nachfassen", new { version = I(a, "version"), text = "Ruft zurück" });
        Assert.Empty(await Aufgaben(vertrieb, a));
        Assert.Equal(0, I(await Get(vertrieb, $"{V}?nachfassen=Faellig&suche={T(a, "nummer")}"), "treffer"));
    }

    // ---- Annahme und Absage ----

    /// <summary>
    /// Eigener Standardpreis 40,00 je 10 für das Teil, angeboten 66,77 / 35,22 / 29,31: Die Stufe ab 50 liegt (40,00 − 35,22) ÷ 40,00 = 11,95 % darunter. Hat eine zweite Person das Angebot freigegeben, entscheidet
    /// über dieselben Preise niemand noch einmal; sonst wartet die Vereinbarung.
    /// </summary>
    [DatenbankTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Vereinbarung_aus_freigegebenem_Angebot_braucht_keine_zweite_Freigabe(bool freigegeben)
    {
        var a = await Versendet(freigegeben ? "VF-1" : "VF-2");
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var teil = Liste(a, "positionen")[0];
        var l = await Post(admin, "/api/preise/listen", new { bezeichnung = "Standard Teile", gueltigAb = Heute(), zeilen = new[] { new { artikel = T(teil, "artikel"), index = T(teil, "artikelIndex"), basis = "STK", preismenge = 10, staffel = new[] { new { abMenge = 0m, preis = 40m } } } } }, HttpStatusCode.Created);
        await Post(admin, $"/api/preise/listen/{T(l, "id")}/freigeben", new { version = I(l, "version") });
        if (freigegeben)
        {
            await db.AusfuehrenAsync($"update \"{{p}}angebot\".angebot set freigabe = 'Erteilt', freigabe_von = 'demo.vertriebsleitung', freigabe_am = now(), freigabe_angefordert_von = 'demo.vertrieb' where nummer = '{T(a, "nummer")}'");
        }
        a = await Post(vertrieb, Pfad(a) + "/annahme", new { version = I(a, "version"), bestellnummer = $"VF-{freigegeben}", bestelldatum = Heute(), positionen = new[] { new { position = 10, menge = 100 } } });
        var zeile = Liste(await Get(vertrieb, Pfad(a) + "/vereinbarung"), "zeilen").Single();
        Assert.Equal(("Moeglich", !freigegeben), (T(zeile, "befund"), zeile["wartetAufFreigabe"]!.GetValue<bool>()));
        Assert.Equal(!freigegeben, T(zeile, "freigabehinweis")?.Contains("zweite Person", StringComparison.Ordinal) == true);
        zeile = Liste(await Post(vertrieb, Pfad(a) + "/vereinbarung", new { positionen = Zehn }), "zeilen").Single();
        Assert.Equal(("Angelegt", !freigegeben), (T(zeile, "befund"), zeile["wartetAufFreigabe"]!.GetValue<bool>()));
        var v = Liste(await Get(vertrieb, $"/api/preise/vereinbarungen?nummern={T(zeile, "vereinbarung")}"), "zeilen").Single();
        Assert.Equal(freigegeben ? ("ImBeleg", "demo.vertriebsleitung") : ("Wartet", null), (T(v, "freigabe"), T(v, "freigabeVon")));
    }

    [DatenbankFact]
    public async Task Annahme_mit_Staffelwahl_Bestellnummer_und_Preisvereinbarung()
    {
        var a = await Versendet("AN");
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        Assert.Equal("Angeboten", T(await Get(vertrieb, $"{N}/{I(a, "anfrage")}"), "status"));
        object Bestellung(string? nummer, decimal? menge, string? datum = null) => new { version = I(a, "version"), bestellnummer = nummer, bestelldatum = datum ?? Heute(), positionen = new[] { new { position = 10, menge } } };
        var fehler = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(null, 5), HttpStatusCode.BadRequest);
        Assert.NotNull(fehler["errors"]!["bestellnummer"]);
        Assert.NotNull(fehler["errors"]!["position.10"]);
        await Post(vertrieb, Pfad(a) + "/annahme", Bestellung("B-1", 50, Heute(1)), HttpStatusCode.BadRequest);
        using (var kalkulator = await Kalkulator())
        {
            await Post(kalkulator, Pfad(a) + "/annahme", Bestellung("B-1", 50), HttpStatusCode.Forbidden);
        }

        // 100 Stück liegen zwischen 50 und 200: Preis der 50er-Stufe, 100 × 35,22 ÷ 10 = 352,20; dazu das Werkzeug mit 132,00: 484,20 €.
        a = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung("4500-123", 100));
        Assert.Equal(("Angenommen", "4500-123", 484.20m), (T(a, "status"), T(a["abschluss"], "bestellnummer"), D(a["abschluss"]!, "wert")));
        Assert.Equal([(35.22m, 352.20m), (132.00m, 132.00m)], Liste(a, "positionen").Select(p => (D(p["antwort"]!, "preis"), D(p["antwort"]!, "wert"))));
        Assert.Null(a["nachfassenAm"]);

        // Der Vertrag für den Auftrag: dieselbe Bestellung ändert nichts, eine andere geht nicht mehr.
        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            var rechte = scope.ServiceProvider.GetRequiredService<Berechtigungskatalog>().Rolle(Systemrollen.Vertrieb);
            scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
            {
                RequestServices = scope.ServiceProvider,
                User = new(new ClaimsIdentity([new(TwClaims.Benutzer, TestAnmeldung.BenutzerId.ToString()), new(TwClaims.Name, "Test"), new(TwClaims.Mandant, "900"), .. rechte.Select(r => new Claim(TwClaims.Berechtigung, r))], Anmeldeschemas.Test)),
            };
            var annahme = scope.ServiceProvider.GetRequiredService<IAngebotAnnahme>();
            var auftrag = new Annahmeauftrag(T(a, "nummer")!, 1, "4500 123", DateOnly.FromDateTime(DateTime.Now), [new(10, 100)]);
            var gleich = await annahme.AnnehmenAsync(auftrag);
            Assert.Equal((Annahmeausgang.Vorhanden, 484.20m), (gleich.Ausgang, gleich.Positionen.Sum(p => p.Wert)));
            Assert.Equal((50m, 100m, "A"), (gleich.Positionen[0].AngeboteneMenge, gleich.Positionen[0].Menge, gleich.Positionen[0].Index));
            Assert.Equal(Annahmeausgang.NichtMoeglich, (await annahme.AnnehmenAsync(auftrag with { Bestellnummer = "4500124" })).Ausgang);
            Assert.Equal(Annahmeausgang.NichtMoeglich, (await annahme.AnnehmenAsync(auftrag with { Positionen = [new(10, 200)] })).Ausgang);
            Assert.Equal(Annahmeausgang.NichtGefunden, (await annahme.AnnehmenAsync(auftrag with { Version = 9 })).Ausgang);
            // Ohne angemeldeten Menschen nimmt niemand an, auch keine Automatik.
            await using var automatik = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
            automatik.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = null;
            Assert.Equal(Annahmeausgang.KeinRecht, (await automatik.ServiceProvider.GetRequiredService<IAngebotAnnahme>().AnnehmenAsync(auftrag)).Ausgang);
        }

        // Preise festschreiben: ein Vorschlag, ein Klick, beim zweiten nichts Neues. Das Werkzeug hat keinen Artikel.
        var vorschlag = await Get(vertrieb, Pfad(a) + "/vereinbarung");
        var zeile = Liste(vorschlag, "zeilen").Single();
        Assert.Equal(("Moeglich", 10), (T(zeile, "befund"), I(zeile, "position")));
        Assert.Equal([(10m, 66.77m), (50m, 35.22m), (200m, 29.31m)], Liste(zeile, "stufen").Select(s => (D(s, "abMenge"), D(s, "preis"))));
        var fest = Liste(await Post(vertrieb, Pfad(a) + "/vereinbarung", new { positionen = Zehn, gueltigBis = T(vorschlag, "gueltigBis") }), "zeilen").Single();
        Assert.Equal("Angelegt", T(fest, "befund"));
        Assert.Equal(("Vorhanden", T(fest, "vereinbarung")), (T(Liste(await Post(vertrieb, Pfad(a) + "/vereinbarung", new { positionen = Zehn }), "zeilen").Single(), "befund"), T(fest, "vereinbarung")));

        // Irrtum: wieder öffnen mit Grund.
        await Post(vertrieb, Pfad(a) + "/oeffnen", new { version = I(a, "version") }, HttpStatusCode.BadRequest);
        a = await Post(vertrieb, Pfad(a) + "/oeffnen", new { version = I(a, "version"), grund = "Falsches Angebot" });
        Assert.Equal(("Versendet", null, null), (T(a, "status"), a["abschluss"], Liste(a, "positionen")[0]["antwort"]));
        Assert.Equal(3, await db.ZaehleAsync($"select count(*) from \"{{p}}angebot\".ausgang where daten::text like '%{T(a, "nummer")}%'"));
    }

    [DatenbankFact]
    public async Task Warnungen_brauchen_eine_Entscheidung_mit_Grund()
    {
        var a = await Versendet("WA");
        using var vertrieb = await Vertrieb();
        var artikel = T(Liste(a, "positionen")[0], "artikel");
        await db.AusfuehrenAsync($"update \"{{p}}angebot\".angebot set angebotsdatum = '{Heute(-40)}', gueltig_bis = '{Heute(-1)}' where id = '{T(a, "id")}'");
        a = await Get(vertrieb, Pfad(a));
        Assert.True(a["abgelaufen"]!.GetValue<bool>());
        var vorher = Liste(await Get(vertrieb, Pfad(a) + "/annahme"), "warnungen");
        Assert.Equal(["abgelaufen"], vorher.Select(w => T(w, "schluessel")));
        // Inzwischen rechnet die Kalkulation neu: Preisstand geändert, 2 statt 1 min je Stück.
        using var kalkulator = await Kalkulator();
        var k = (await Get(kalkulator, $"{K}?suche={artikel}"))["zeilen"]![0]!;
        var v2 = await Post(kalkulator, $"{K}/{T(k, "id")}/neue-version", new { version = I(k, "version"), grund = "Zeit gemessen" }, HttpStatusCode.Created);
        var auftrag = v2["auftrag"]!.DeepClone();
        auftrag["arbeitsgaenge"]![0]!["stueckzeitMin"] = 2m;
        await Freigeben(kalkulator, await Put(kalkulator, $"{K}/{T(v2, "id")}", new { version = I(v2, "version"), auftrag }));

        object Bestellung(string? entscheidung, params string[] gesehen) => new { version = I(a, "version"), telefonisch = true, besteller = "Erika Muster", bestelldatum = Heute(), positionen = new[] { new { position = 10, menge = 50 } }, entscheidung, geseheneWarnungen = gesehen };
        var offen = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung("Kulanz", "abgelaufen"), HttpStatusCode.BadRequest);
        var schluessel = Liste(offen, "warnungen").Select(w => T(w, "schluessel")!).ToArray();
        Assert.Equal(["abgelaufen", "preis:10:2"], schluessel);
        await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(null, schluessel), HttpStatusCode.BadRequest);
        a = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung("Kulanz, Material liegt da", schluessel));
        Assert.Equal(("Angenommen", "Kulanz, Material liegt da", "Erika Muster"), (T(a, "status"), T(a["abschluss"], "entscheidung"), T(a["abschluss"], "besteller")));
        Assert.Contains("trotz Warnung", (await Get(vertrieb, Pfad(a) + "/aenderungen")).ToJsonString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Absage_ganz_oder_je_Position_und_die_Anfrage_folgt()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var mappe = await Anfrage(vertrieb, "100001", "AB", 2);
        await Kalkuliert(kalkulator, mappe);
        await Kalkuliert(kalkulator, mappe, 2);
        var a = await Ausgeben(vertrieb, await Anlegen(vertrieb, mappe));
        var teile = Liste(a, "positionen").Where(p => T(p, "art") == "Kalkulation").Select(p => I(p, "nummer")).ToList();
        await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version") }, HttpStatusCode.BadRequest);
        await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version"), grund = "Sonstiges" }, HttpStatusCode.BadRequest);
        await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version"), grund = "Preis", positionen = Unbekannt }, HttpStatusCode.BadRequest);
        a = await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version"), grund = "Preis", text = "8 % zu teuer", positionen = teile.Take(1) });
        Assert.Equal(("Freigegeben", "Abgesagt", "Preis"), (T(a, "status"), T(Liste(a, "positionen")[0]["antwort"], "antwort"), T(Liste(a, "positionen")[0]["antwort"], "grund")));

        // Der Rest wird bestellt: Der Grund zur ersten steht schon da, es fehlt keiner mehr.
        var teil = await Post(vertrieb, Pfad(a) + "/annahme", new { version = I(a, "version"), bestellnummer = "B-7", bestelldatum = Heute(), positionen = new[] { new { position = teile[1], menge = 200 } } });
        Assert.Equal("TeilweiseAngenommen", T(teil, "status"));
        a = await Post(vertrieb, Pfad(teil) + "/oeffnen", new { version = I(teil, "version"), grund = "Kunde zieht zurück" });
        await Post(vertrieb, Pfad(a) + "/annahme", new { version = I(a, "version"), bestellnummer = "B-7", bestelldatum = Heute(), positionen = new[] { new { position = teile[1], menge = 200 } } }, HttpStatusCode.BadRequest);

        // Solange ein zweites Angebot zur Anfrage läuft, ist sie nicht verloren.
        var zweites = await Anlegen(vertrieb, mappe, trotzdem: true);
        a = await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version"), grund = "Wettbewerb" });
        Assert.Equal(("Abgesagt", "An Wettbewerb vergeben"), (T(a, "status"), T(a["abschluss"], "absagegrund")));
        Assert.Equal("Angeboten", T(await Mappe(vertrieb, mappe), "status"));
        a = await Post(vertrieb, Pfad(a) + "/oeffnen", new { version = I(a, "version"), grund = "Test" });
        await Post(vertrieb, Pfad(zweites) + "/verwerfen", new { version = I(zweites, "version"), grund = "Doppelt" });
        a = await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version"), grund = "Wettbewerb" });
        Assert.Equal("Verloren", T(await Mappe(vertrieb, mappe), "status"));
        await Post(vertrieb, Pfad(a) + "/oeffnen", new { version = I(a, "version"), grund = "Kunde ruft wieder an" });
        Assert.Equal("Angeboten", T(await Mappe(vertrieb, mappe), "status"));
    }

    [DatenbankFact]
    public async Task Annahme_und_Absage_gleichzeitig_nur_eine_gilt()
    {
        var a = await Versendet("GA");
        using var vertrieb = await Vertrieb();
        var antworten = await Task.WhenAll(
            vertrieb.PostAsJsonAsync(U(Pfad(a) + "/annahme"), new { version = I(a, "version"), bestellnummer = "B-9", bestelldatum = Heute(), positionen = new[] { new { position = 10, menge = 50 } } }),
            vertrieb.PostAsJsonAsync(U(Pfad(a) + "/absage"), new { version = I(a, "version"), grund = "Preis" }),
            vertrieb.PostAsJsonAsync(U(Pfad(a) + "/nachfassen"), new { version = I(a, "version"), text = "x" }));
        Assert.Single(antworten, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(2, antworten.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    /// <summary>Dieselben Gründe in KA22 und VA22, sonst scheitert die Meldung an die Anfrage.</summary>
    [Fact]
    public void Absagegruende_stimmen_mit_der_Anfrage_ueberein()
    {
        static List<string> Gruende(string assembly, string typ, string feld, string schluessel) =>
            [.. ((System.Collections.IEnumerable)System.Reflection.Assembly.Load(assembly).GetType(typ, throwOnError: true)!.GetProperty(feld)!.GetValue(null)!).Cast<object>()
                .Select(g => $"{g.GetType().GetProperty(schluessel)!.GetValue(g)}={g.GetType().GetProperty("Text")!.GetValue(g)}")];
        Assert.Equal(Gruende("TwErp.Kalkulation", "TwErp.Kalkulation.Domain.Anfragen.Positionsregeln", "Abschlussgruende", "Kennung"), Gruende("TwErp.Angebot", "TwErp.Angebot.Domain.Abschlussregeln", "Absagegruende", "Schluessel"));
    }

    // ---- Migration ----

    [DatenbankFact]
    public async Task Migration_Abschluss_gibt_dem_Bestand_die_Vorgaben_ab_Werk()
    {
        var q = db.Praefix + "a3_";
        string S(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Administrator);
        var mappe = await Anfrage(c, "100001", "M3");
        await Kalkuliert(c, mappe);
        var a = await Anlegen(c, mappe);
        a = await Ausgeben(c, a);
        a = await Post(c, Pfad(a) + "/versendet", new { version = I(a, "version"), weg = "Post" });
        await Put(c, E, await Get(c, E));
        var typ = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == "TwErp.Angebot").GetType("TwErp.Angebot.Persistenz.AngebotDbContext", throwOnError: true)!;
        await using (var scope = Systemkontext.Beginnen(host.Services, "900", "Test"))
        {
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261223193126_Zuschnitt");
            await wanderer.MigrateAsync();
        }
        var stand = await Get(c, E);
        Assert.Equal((500m, 90, true, 7, 3), (D(stand, "freigabeAbFreiemPreis"), I(stand, "freigabeAbTagen"), stand["vierAugen"]!.GetValue<bool>(), I(stand, "nachfassenNachVersand"), I(stand, "nachfassenVorAblauf")));
        var danach = await Get(c, Pfad(a));
        Assert.Equal(("Versendet", "Keine", a["summe"]!.ToJsonString()), (T(danach, "status"), Freigabestand(danach), danach["summe"]!.ToJsonString()));
        Assert.Equal(1, await db.ZaehleAsync(S("select count(*) from \"{q}angebot\".angebot where bearbeiter = array['test'] and nachfassen_am = versendet_am::date + 9 and erinnern_ab = gueltig_bis - 5")));
    }
}
