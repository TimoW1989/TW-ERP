using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>CO05, „Kundenaufträge ohne Fertigungsauftrag“: was von vor der Einführung oder ohne die Automatik liegen geblieben ist.</summary>
public sealed partial class AuftragDatenbankTests
{
    private const string OF = "/api/fertigung/ohne-auftrag";

    private static object Wahl(params JsonNode[] auftraege) => new { positionen = auftraege.Select(a => new { auftrag = T(a, "nummer"), auftragsposition = 10 }) };

    /// <summary>Zeile des Auftrags in der Liste; null, wenn er nicht darin steht.</summary>
    private static async Task<JsonNode?> Fehlend(HttpClient c, JsonNode a, bool ausgeblendet = false, bool frei = false) =>
        Liste(await Get(c, $"{OF}?suche={T(a, "nummer")}&ausgeblendet={(ausgeblendet ? "true" : "false")}&frei={(frei ? "true" : "false")}"), "zeilen").SingleOrDefault();

    private static async Task<JsonNode> Nachholen(HttpClient c, params JsonNode[] auftraege) => await Post(c, OF + "/anlegen", Wahl(auftraege));

    private static JsonNode Ergebnis(JsonNode antwort, JsonNode a) => Liste(antwort, "positionen").Single(p => T(p, "auftrag") == T(a, "nummer"));

    /// <summary>Bestätigt ohne die Automatik, wie vor der Einführung des Moduls: Die Ereignisse sind zugestellt, ein Fertigungsauftrag fehlt.</summary>
    private async Task<JsonNode[]> Altauftraege(HttpClient admin, params Func<Task<JsonNode>>[] neu)
    {
        await Automatik(admin, false);
        try
        {
            var alle = new List<JsonNode>();
            foreach (var n in neu)
            {
                alle.Add(await n());
                Assert.Empty(await Fertigungsauftraege(alle[^1]));
            }
            return [.. alle];
        }
        finally
        {
            await Automatik(admin, true);
        }
    }

    private async Task<JsonNode> AltZuschnitt(decimal menge)
    {
        using var vertrieb = await Vertrieb();
        return await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(menge)));
    }

    /// <summary>Offene stehen mit Rest und Termin da, Stornierte nicht, Gehaltene mit Hinweis. Ein Aufruf legt alle an; was nicht geht, sagt warum. Danach fehlen sie nicht mehr.</summary>
    [DatenbankFact]
    public async Task Ohne_Fertigungsauftrag_nennt_die_offenen_und_legt_sie_gemeinsam_an()
    {
        using var admin = db.Client();
        using var av = Av();
        var alle = await Altauftraege(admin, () => Bestaetigt("OF-1"), () => Bestaetigt("OF-2"), () => AltZuschnitt(4), () => AltZuschnitt(3), () => AltZuschnitt(2));
        var (ganz, geteilt, zuschnitt, storniert, gehalten) = (alle[0], alle[1], alle[2], alle[3], alle[4]);
        var menge = D(Position(ganz), "menge");
        await Liefern(av, geteilt, "LS-OF2", 40);
        await Automatik(admin, false);
        await Halten(admin, gehalten, true);
        await Aendere(admin, av, storniert, new { id = Id(storniert), storno = "BedarfEntfallen" });
        Assert.Empty(await Fertigungsauftraege(gehalten));
        Assert.Empty(await Fertigungsauftraege(storniert));
        await Automatik(admin, true);

        var z = (await Fehlend(av, ganz))!;
        Assert.Equal((10, menge, menge, T(Position(ganz), "artikel"), false), (I(z, "auftragsposition"), D(z, "menge"), D(z, "rest"), T(z, "artikel"), z["halt"]!.GetValue<bool>()));
        Assert.Equal(T(Position(ganz)["einteilung"], "bestaetigterTermin"), T(z, "termin"));
        Assert.Equal("Demokunde 10001", T(z, "kunde"));
        Assert.Equal(menge - 40, D((await Fehlend(av, geteilt))!, "rest"));
        Assert.NotNull(await Fehlend(av, zuschnitt));
        Assert.Null(await Fehlend(av, storniert));
        Assert.True((await Fehlend(av, gehalten))!["halt"]!.GetValue<bool>());

        // Älteste Termine zuerst, ohne Termin am Ende.
        var termine = Liste(await Get(av, OF + "?groesse=200"), "zeilen").ConvertAll(x => T(x, "termin") ?? "9999");
        Assert.Equal(termine.Order(StringComparer.Ordinal), termine);

        var antwort = await Nachholen(av, ganz, geteilt, zuschnitt, storniert, gehalten);
        foreach (var a in new[] { ganz, geteilt, zuschnitt, gehalten })
        {
            var f = Assert.Single(await Fertigungsauftraege(a));
            Assert.Equal((T(f, "nummer"), null), (Liste(Ergebnis(antwort, a), "angelegt").Single().ToString(), T(Ergebnis(antwort, a), "grund")));
            Assert.Null(await Fehlend(av, a));
        }
        Assert.Equal((0, "Die Position ist storniert."), (Liste(Ergebnis(antwort, storniert), "angelegt").Count, T(Ergebnis(antwort, storniert), "grund")));
        Assert.Equal((int)menge - 40, I((await Fertigungsauftraege(geteilt))[0], "menge"));
        Assert.Single(Liste((await Fertigungsauftraege(gehalten))[0], "halte"));
        Assert.Equal("Drehen", T(Liste((await Fertigungsauftraege(ganz))[0], "arbeitsgaenge").Single(), "bezeichnung"));

        // Noch einmal: nichts Neues, sondern die Nummer, die es gibt.
        var f1 = T((await Fertigungsauftraege(ganz))[0], "nummer");
        Assert.Equal($"Es gibt schon den Fertigungsauftrag {f1}.", T(Ergebnis(await Nachholen(av, ganz), ganz), "grund"));
        Assert.Single(await Fertigungsauftraege(ganz));
    }

    /// <summary>
    /// Ob ein freies Teil gefertigt oder zugekauft wird, weiß das Programm nicht: Es zählt nicht als fehlend, sondern steht für sich.
    /// Ohne Kalkulation hat es keinen Arbeitsplan: Es entsteht kein leerer Fertigungsauftrag, und die Position bleibt stehen.
    /// </summary>
    [DatenbankFact]
    public async Task Ohne_Arbeitsplan_wird_nichts_angelegt()
    {
        using var admin = db.Client();
        using var av = Av();
        var tag = Tag(await Versandtag(-20));
        var a = (await Altauftraege(admin, async () => await Bestaetigen(admin, await Zusagen(admin, await Telefon(admin, HttpStatusCode.Created, Frei("Sonderkonsole")), termin: _ => tag))))[0];
        var e = Ergebnis(await Nachholen(av, a), a);
        Assert.Empty(Liste(e, "angelegt"));
        Assert.StartsWith("Es gibt keinen Arbeitsplan", T(e, "grund"), StringComparison.Ordinal);
        Assert.Empty(await Fertigungsauftraege(a));
        Assert.Null(await Fehlend(av, a));
        Assert.NotNull(await Fehlend(av, a, frei: true));

        // Zugekauft: Nach dem Ausblenden steht es nur noch dort, und die Zahlen an den Schaltern stimmen.
        var vorher = await Get(av, OF);
        await Post(av, OF + "/ausblenden", Wahl(a), HttpStatusCode.NoContent);
        Assert.Null(await Fehlend(av, a, frei: true));
        Assert.NotNull(await Fehlend(av, a, ausgeblendet: true));
        var nachher = await Get(av, OF);
        Assert.Equal((I(vorher, "offen"), I(vorher, "frei") - 1, I(vorher, "ausgeblendet") + 1), (I(nachher, "offen"), I(nachher, "frei"), I(nachher, "ausgeblendet")));
    }

    /// <summary>
    /// 100 Stück in zwei Teillieferungen zu 60 und 40. Wird nur der Fertigungsauftrag über 40 abgebrochen, fehlen genau 40 mit ihrem Termin: Die anderen 60 verdecken das nicht.
    /// Ein Ersatz von Hand deckt sie.
    /// </summary>
    [DatenbankFact]
    public async Task Abbruch_einer_Teillieferung_laesst_nur_ihre_Menge_fehlen()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("OF-8")))[0];
        Assert.Equal(100m, D(Position(a), "menge"));
        await db.AusfuehrenAsync($$"""
            insert into "{p}auftrag".einteilung select (jsonb_populate_record(e, jsonb_build_object('id', gen_random_uuid(), 'nummer', 2, 'menge', 40, 'bestaetigter_termin', e.bestaetigter_termin + 14))).* from "{p}auftrag".einteilung e join "{p}auftrag".auftrag a on a.id = e.auftrag_id where a.nummer = '{{T(a, "nummer")}}';
            update "{p}auftrag".einteilung e set menge = 60 from "{p}auftrag".auftrag a where a.id = e.auftrag_id and a.nummer = '{{T(a, "nummer")}}' and e.nummer = 1;
            """);
        Assert.Equal(100m, D((await Fehlend(av, a))!, "rest"));
        Assert.Equal(2, Liste(Ergebnis(await Nachholen(av, a), a), "angelegt").Count);
        Assert.Null(await Fehlend(av, a));

        async Task<string> BrichVierzigAb()
        {
            var f = (await Fertigungsauftraege(a)).Single(x => T(x, "status") == "Angelegt" && I(x, "menge") == 40);
            await Post(av, $"{FA}/{T(f, "nummer")}/abbrechen", new { version = I(f, "version"), grund = "Falsche Zeichnung" });
            return T(f, "endtermin")!;
        }
        var termin = await BrichVierzigAb();
        var z = (await Fehlend(av, a))!;
        Assert.Equal((100m, 40m, termin), (D(z, "menge"), D(z, "rest"), T(z, "termin")));
        var e = Ergebnis(await Nachholen(av, a), a);
        Assert.Single(Liste(e, "angelegt"));
        Assert.Null(T(e, "grund"));
        Assert.Null(await Fehlend(av, a));
        Assert.Equal([40, 60], (await Fertigungsauftraege(a)).Where(x => T(x, "status") == "Angelegt").Select(x => I(x, "menge")).Order());

        await BrichVierzigAb();
        Assert.NotNull(await Fehlend(av, a));
        await Post(av, FA, new { art = "Kunde", auftrag = T(a, "nummer"), position = 10, menge = 40 }, HttpStatusCode.Created);
        Assert.Null(await Fehlend(av, a));
        Assert.Empty(Liste(Ergebnis(await Nachholen(av, a), a), "angelegt"));
        Assert.Empty(Liste(await Post(av, $"{FA}/aus-auftrag", new { auftrag = T(a, "nummer") }), "angelegt"));
    }

    /// <summary>Einer legt an, ein anderer blendet im selben Augenblick aus: Eines von beidem gilt, nie beides.</summary>
    [DatenbankFact]
    public async Task Zugleich_angelegt_und_ausgeblendet_gilt_nur_eines()
    {
        using var admin = db.Client();
        using var av = Av();
        var alle = await Altauftraege(admin, [.. Enumerable.Range(0, 12).Select(i => (Func<Task<JsonNode>>)(() => AltZuschnitt(3)))]);
        foreach (var a in alle)
        {
            // Wer zu spät kommt, darf abgewiesen werden; ein Serverfehler ist es nie.
            var antworten = await Task.WhenAll(av.PostAsJsonAsync(U(OF + "/anlegen"), Wahl(a)), av.PostAsJsonAsync(U(OF + "/ausblenden"), Wahl(a)), av.PostAsJsonAsync(U($"{FA}/aus-auftrag"), new { auftrag = T(a, "nummer") }));
            Assert.All(antworten, x => Assert.InRange((int)x.StatusCode, 200, 409));
        }
        foreach (var a in alle)
        {
            var p = Liste(await Get(av, $"/api/fertigung/kundenauftraege/{T(a, "nummer")}"), "positionen").Single();
            Assert.Equal(1, Liste(p, "fertigungsauftraege").Count + (p["ohne"]!.GetValue<bool>() ? 1 : 0));
        }
    }

    /// <summary>Ein Abbruch ist eine Entscheidung: Kein Ereignis legt noch einmal an, aber die Position fehlt wieder in der Fertigung und lässt sich nachholen.</summary>
    [DatenbankFact]
    public async Task Bewusst_abgebrochen_steht_wieder_da_und_laesst_sich_neu_anlegen()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = await Bestaetigt("OF-3");
        var f = Assert.Single(await Fertigungsauftraege(a));
        Assert.Null(await Fehlend(av, a));
        await Post(av, $"{FA}/{T(f, "nummer")}/abbrechen", new { version = I(f, "version"), grund = "Falsche Zeichnung" });
        Assert.NotNull(await Fehlend(av, a));

        // Von selbst kommt er nicht wieder, auch nicht mit dem nächsten Ereignis.
        await Halten(admin, a, true);
        await Fertigungsauftraege(a);
        await Halten(admin, a, false);
        Assert.Single(await Fertigungsauftraege(a));

        Assert.Single(Liste(Ergebnis(await Nachholen(av, a), a), "angelegt"));
        Assert.Equal(["Abgebrochen", "Angelegt"], (await Fertigungsauftraege(a)).Select(x => T(x, "status")).Order(StringComparer.Ordinal));
        Assert.Null(await Fehlend(av, a));

        // Ein Ersatz von Hand deckt die Position auch nach einem Abbruch.
        var b = await Bestaetigt("OF-7");
        f = Assert.Single(await Fertigungsauftraege(b));
        await Post(av, $"{FA}/{T(f, "nummer")}/abbrechen", new { version = I(f, "version"), grund = "Falsche Zeichnung" });
        await Post(av, FA, new { art = "Kunde", auftrag = T(b, "nummer"), position = 10, menge = (int)D(Position(b), "menge") }, HttpStatusCode.Created);
        Assert.Null(await Fehlend(av, b));
        Assert.Empty(Liste(await Post(av, $"{FA}/aus-auftrag", new { auftrag = T(b, "nummer") }), "angelegt"));

        // Und der neue folgt dem Kundenauftrag wie jeder andere.
        await Aendere(admin, av, a, new { id = Id(a), menge = 130, preisBleibt = true });
        Assert.Equal(130, I((await Fertigungsauftraege(a)).Single(x => T(x, "status") == "Angelegt"), "menge"));
    }

    /// <summary>Was mit Papier läuft, wird ausgeblendet: mit Name und Zeitpunkt, auch für die Automatik und „Fehlende anlegen“, und es lässt sich zurücknehmen.</summary>
    [DatenbankFact]
    public async Task Ausgeblendet_bleibt_ohne_Fertigungsauftrag_bis_es_jemand_zuruecknimmt()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("OF-4")))[0];
        await Post(av, OF + "/ausblenden", Wahl(a), HttpStatusCode.NoContent);
        await Post(av, OF + "/ausblenden", Wahl(a), HttpStatusCode.NoContent);
        Assert.Null(await Fehlend(av, a));
        var z = (await Fehlend(av, a, ausgeblendet: true))!;
        Assert.False(string.IsNullOrWhiteSpace(T(z, "ausgeblendetVon")));
        Assert.True(DateTimeOffset.UtcNow - z["ausgeblendetAm"]!.GetValue<DateTimeOffset>() < TimeSpan.FromMinutes(5));

        // Ein zweiter Mandant sieht davon nichts und hebt es nicht auf.
        await db.MandantAnlegenAsync("973");
        using var fremd = db.Client("973");
        Assert.Equal((0, 0), (I(await Get(fremd, OF), "gesamt"), I(await Get(fremd, OF + "?ausgeblendet=true"), "gesamt")));
        await Post(fremd, OF + "/einblenden", Wahl(a), HttpStatusCode.NoContent);
        Assert.NotNull(await Fehlend(av, a, ausgeblendet: true));

        await Halten(admin, a, true);
        await Fertigungsauftraege(a);
        await Halten(admin, a, false);
        Assert.Empty(await Fertigungsauftraege(a));
        Assert.Empty(Liste(await Post(av, $"{FA}/aus-auftrag", new { auftrag = T(a, "nummer") }), "angelegt"));
        Assert.StartsWith("Ausgeblendet: kein Fertigungsauftrag nötig", T(Ergebnis(await Nachholen(av, a), a), "grund"), StringComparison.Ordinal);

        await Post(av, OF + "/einblenden", Wahl(a), HttpStatusCode.NoContent);
        Assert.Null(await Fehlend(av, a, ausgeblendet: true));
        Assert.NotNull(await Fehlend(av, a));
        Assert.Single(Liste(Ergebnis(await Nachholen(av, a), a), "angelegt"));

        // Nur Positionen, die in der Liste stehen; nie mehr als eine Seite auf einmal.
        await Post(av, OF + "/ausblenden", new { positionen = new[] { new { auftrag = "9999999", auftragsposition = 10 } } }, HttpStatusCode.BadRequest);
        await Post(av, OF + "/anlegen", new { positionen = Array.Empty<object>() }, HttpStatusCode.BadRequest);
        await Post(av, OF + "/anlegen", new { positionen = Enumerable.Range(1, 201).Select(i => new { auftrag = "3000003", auftragsposition = i }) }, HttpStatusCode.BadRequest);
    }

    /// <summary>Doppelklick und mehrere Benutzer zugleich: je Position ein Fertigungsauftrag, und jeder bekommt eine Antwort.</summary>
    [DatenbankFact]
    public async Task Gleichzeitig_angelegt_entsteht_jeder_Fertigungsauftrag_einmal()
    {
        using var admin = db.Client();
        using var av = Av();
        var alle = await Altauftraege(admin, () => AltZuschnitt(5), () => AltZuschnitt(6), () => AltZuschnitt(7));
        var antworten = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Nachholen(av, i % 2 == 0 ? alle : [.. alle.Reverse()])));
        foreach (var a in alle)
        {
            var f = T(Assert.Single(await Fertigungsauftraege(a)), "nummer");
            Assert.Equal(f, Assert.Single(antworten.SelectMany(x => Liste(Ergebnis(x, a), "angelegt")))!.ToString());
            Assert.Equal(7, antworten.Count(x => T(Ergebnis(x, a), "grund") == $"Es gibt schon den Fertigungsauftrag {f}."));
        }
        // Ebenso Ausblenden: Der Zweite hat, was er wollte.
        var b = (await Altauftraege(admin, () => AltZuschnitt(8)))[0];
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Post(av, OF + "/ausblenden", Wahl(b), HttpStatusCode.NoContent)));
        Assert.NotNull(await Fehlend(av, b, ausgeblendet: true));
    }

    /// <summary>Ist eine Teillieferung mit weniger Stück abgeschlossen, fehlt für sie nichts mehr; eine Lieferung ganz erledigt die Position.</summary>
    [DatenbankFact]
    public async Task Abgeschlossene_Teillieferung_wird_nicht_nachgefertigt()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("OF-5")))[0];
        var menge = (int)D(Position(a), "menge");
        await db.AusfuehrenAsync($$"""
            insert into "{p}auftrag".einteilung select (jsonb_populate_record(e, jsonb_build_object('id', gen_random_uuid(), 'nummer', 2, 'menge', 30))).* from "{p}auftrag".einteilung e join "{p}auftrag".auftrag a on a.id = e.auftrag_id where a.nummer = '{{T(a, "nummer")}}';
            update "{p}auftrag".einteilung e set geliefert = menge - 2, erledigt = true from "{p}auftrag".auftrag a where a.id = e.auftrag_id and a.nummer = '{{T(a, "nummer")}}' and e.nummer = 1;
            """);
        Assert.Equal(30, D((await Fehlend(av, a))!, "rest"));
        await Nachholen(av, a);
        Assert.Equal(30, I(Assert.Single(await Fertigungsauftraege(a)), "menge"));
        Assert.True(menge > 30);
    }

    /// <summary>Die Werkstatt sieht Teil, Menge und Termin, aber weder Kunde noch Kundenauftrag, auch nicht über die Suche.</summary>
    [DatenbankFact]
    public async Task Ohne_Fertigungsauftrag_verraet_der_Werkstatt_keinen_Kunden()
    {
        using var admin = db.Client();
        var a = (await Altauftraege(admin, () => Bestaetigt("OF-6")))[0];
        using var werker = db.Factory.Als(Systemrollen.Werker);
        var alle = await Get(werker, OF + "?groesse=200");
        Assert.NotEmpty(Liste(alle, "zeilen"));
        Assert.All(Liste(alle, "zeilen"), z => Assert.True(z["kunde"] is null && z["auftrag"] is null && z["auftragsposition"] is null, z.ToJsonString()));
        Assert.DoesNotContain("Demokunde", alle.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(0, I(await Get(werker, $"{OF}?suche={T(a, "nummer")}"), "treffer"));
        Assert.Equal(0, I(await Get(werker, $"{OF}?suche=Demokunde"), "treffer"));
        await Post(werker, OF + "/anlegen", Wahl(a), HttpStatusCode.Forbidden);
    }

    /// <summary>
    /// 20.000 Aufträge, davon 2.000 offen, dazu 1.000 vorhandene Fertigungsaufträge: Die Liste braucht gleich viele Befehle wie bei einem Auftrag und liest nur Offenes. 100 Positionen auf einmal anzulegen bleibt eine Sache von Sekunden.
    /// </summary>
    [DatenbankFact]
    public async Task Ohne_Fertigungsauftrag_liest_bei_20000_Auftraegen_nur_die_offenen()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => AltZuschnitt(4)))[0];
        await Get(av, OF);
        var wenige = await Abfragemesser.ZaehlenAsync(db, av, c => Get(c, OF));
        const int Stapel = 2_500;
        for (var von = 1; von <= 20_000; von += Stapel)
        {
            await db.AusfuehrenAsync($$"""
                do $$
                declare kopf text; pos text; teil text; quelle uuid;
                begin
                  select id into quelle from "{p}auftrag".auftrag where nummer = '{{T(a, "nummer")}}';
                  select string_agg(quote_ident(column_name), ',') into kopf from information_schema.columns where table_schema = '{p}auftrag' and table_name = 'auftrag' and is_generated = 'NEVER' and column_name not in ('id', 'nummer', 'status');
                  select string_agg(quote_ident(column_name), ',') into pos from information_schema.columns where table_schema = '{p}auftrag' and table_name = 'position' and is_generated = 'NEVER' and column_name not in ('id', 'auftrag_id', 'status');
                  select string_agg(quote_ident(column_name), ',') into teil from information_schema.columns where table_schema = '{p}auftrag' and table_name = 'einteilung' and is_generated = 'NEVER' and column_name not in ('id', 'auftrag_id', 'position_id', 'bestaetigter_termin', 'erledigt');
                  execute 'insert into "{p}auftrag".auftrag (id, nummer, status, ' || kopf || ') select md5(''ok'' || g)::uuid, (7100000 + g)::text, case when g % 10 = 0 then ''Bestaetigt'' else ''Abgeschlossen'' end, ' || kopf || ' from "{p}auftrag".auftrag, generate_series({{von}}, {{von + Stapel - 1}}) g where id = $1' using quelle;
                  execute 'insert into "{p}auftrag".position (id, auftrag_id, status, ' || pos || ') select md5(''op'' || g)::uuid, md5(''ok'' || g)::uuid, case when g % 10 = 0 then ''Bestaetigt'' else ''Berechnet'' end, ' || pos || ' from "{p}auftrag".position, generate_series({{von}}, {{von + Stapel - 1}}) g where auftrag_id = $1' using quelle;
                  execute 'insert into "{p}auftrag".einteilung (id, auftrag_id, position_id, bestaetigter_termin, erledigt, ' || teil || ') select md5(''oe'' || g)::uuid, md5(''ok'' || g)::uuid, md5(''op'' || g)::uuid, current_date + 200 + g % 700, g % 10 <> 0, ' || teil || ' from "{p}auftrag".einteilung, generate_series({{von}}, {{von + Stapel - 1}}) g where auftrag_id = $1' using quelle;
                end $$;
                """);
        }
        await Nachholen(av, a);
        await db.AusfuehrenAsync($$"""
            do $$
            declare kopf text;
            begin
              select string_agg(quote_ident(column_name), ',') into kopf from information_schema.columns where table_schema = '{p}fertigung' and table_name = 'fertigungsauftrag' and is_generated = 'NEVER' and column_name not in ('id', 'nummer', 'auftrag');
              execute 'insert into "{p}fertigung".fertigungsauftrag (id, nummer, auftrag, ' || kopf || ') select md5(''of'' || g)::uuid, (7100000 + g)::text, (7100000 + g)::text, ' || kopf || ' from "{p}fertigung".fertigungsauftrag, generate_series(20, 20000, 20) g where auftrag = $1' using '{{T(a, "nummer")}}';
            end $$;
            """);
        foreach (var tabelle in new[] { "auftrag\".auftrag", "auftrag\".position", "auftrag\".einteilung", "fertigung\".fertigungsauftrag" })
        {
            await db.AusfuehrenAsync($$"""vacuum analyze "{p}{{tabelle}}""");
        }
        try
        {
            var seite = await Get(av, OF + "?suche=71");
            Assert.InRange(I(seite, "treffer"), 1_000, 1_100);
            var uhr = System.Diagnostics.Stopwatch.StartNew();
            await Get(av, OF);
            var liste = uhr.ElapsedMilliseconds;
            var aufwand = await Abfragemesser.MessenAsync(db, av, c => Get(c, OF));
            Assert.Equal(wenige, aufwand.Plaene.Count);
            Assert.All(aufwand.Plaene, p => Assert.True(p.Angefasst < 14_000, $"{p.Angefasst} Zeilen angefasst\n{p.Sql}\n{p.Plan}"));

            var hundert = Liste(await Get(av, OF + "?suche=71"), "zeilen").Take(100).ToList();
            uhr.Restart();
            var antwort = await Post(av, OF + "/anlegen", new { positionen = hundert.Select(z => new { auftrag = T(z, "auftrag"), auftragsposition = I(z, "auftragsposition") }) });
            ausgabe.WriteLine($"Liste {liste} ms, {aufwand.Plaene.Count} Befehle, angefasst höchstens {aufwand.Plaene.Max(p => p.Angefasst)}; 100 angelegt in {uhr.ElapsedMilliseconds} ms");
            Assert.All(Liste(antwort, "positionen"), p => Assert.Single(Liste(p, "angelegt")));
        }
        finally
        {
            await db.AusfuehrenAsync("""delete from "{p}fertigung".fertigungsauftrag where auftrag > '7100000' and length(auftrag) = 7; analyze "{p}fertigung".fertigungsauftrag;""");
            for (var bis = 7_102_500; bis <= 7_120_000; bis += 2_500)
            {
                await db.AusfuehrenAsync($$"""delete from "{p}auftrag".auftrag where nummer > '7100000' and nummer <= '{{bis}}' and length(nummer) = 7""");
            }
            await db.AusfuehrenAsync("""analyze "{p}auftrag".auftrag; analyze "{p}auftrag".position; analyze "{p}auftrag".einteilung;""");
        }
    }
}
