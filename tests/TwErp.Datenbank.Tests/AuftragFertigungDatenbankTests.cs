using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Ereignisse;

namespace TwErp.Datenbank.Tests;

/// <summary>Vom bestätigten Kundenauftrag zum Fertigungsauftrag, über die Ereignisse des Moduls Auftrag.</summary>
public sealed partial class AuftragDatenbankTests
{
    private const string FA = "/api/fertigung/auftraege";

    private async Task<List<JsonNode>> Fertigungsauftraege(JsonNode a)
    {
        // Zweimal, denn ein Behandler kann selbst wieder etwas veröffentlichen.
        await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
        await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
        using var c = db.Client();
        var alle = new List<JsonNode>();
        foreach (var status in new[] { "Angelegt", "Freigegeben", "InArbeit", "Abgebrochen" })
        {
            foreach (var z in Liste(await Get(c, $"{FA}?status={status}&suche={T(a, "nummer")}"), "zeilen"))
            {
                alle.Add(await Get(c, $"{FA}/{T(z, "nummer")}"));
            }
        }
        return alle;
    }

    /// <summary>
    /// Die Bestätigung legt den Fertigungsauftrag an, mit dem Arbeitsplan der Kalkulation und auch bei doppeltem Ereignis nur einmal. Vor der Freigabe folgt er dem Kundenauftrag, danach fragt er.
    /// </summary>
    [DatenbankFact]
    public async Task Bestaetigter_Auftrag_wird_zum_Fertigungsauftrag_und_fragt_nach_der_Freigabe()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Bestaetigt("FA-1");
        var f = Assert.Single(await Fertigungsauftraege(a));
        Assert.Equal(("Angelegt", "Kunde", (int)D(Position(a), "menge"), T(Position(a), "artikel")), (T(f, "status"), T(f, "art"), I(f, "menge"), T(f, "artikel")));
        var g = Assert.Single(Liste(f, "arbeitsgaenge"));
        Assert.Equal(("0010", "Drehen", 30m, 1m), (T(g, "nummer"), T(g, "bezeichnung"), D(g, "ruestzeitMin"), D(g, "stueckzeitMin")));

        // Dasselbe noch einmal von Hand: nichts Neues.
        Assert.Empty(Liste(await Post(av, $"{FA}/aus-auftrag", new { auftrag = T(a, "nummer") }), "angelegt"));

        var pfad = $"{FA}/{T(f, "nummer")}";
        var frei = await Post(av, $"{FA}/freigeben", new { auftraege = new[] { new { nummer = T(f, "nummer"), version = I(f, "version") } } });
        Assert.True(Liste(frei, "freigegeben").Count == 1, frei.ToJsonString());
        var bindung = Assert.Single((await Get(vertrieb, Pfad(a) + "/bindungen")).AsArray())!;
        Assert.Contains("zur Fertigung freigegeben", T(bindung, "text"), StringComparison.Ordinal);

        // Storno nach der Freigabe: Der Fertigungsauftrag läuft weiter, bis die Arbeitsvorbereitung entscheidet.
        using var admin = db.Client();
        a = await Get(admin, Pfad(a));
        a = await Beantragen(admin, a, new { id = Id(a), storno = "BedarfEntfallen" });
        a = await Post(av, Pfad(a) + "/aenderung/stand", new { version = I(a, "version"), stand = "Material liegt da" });
        a = await Aenderungsschritt(admin, a, "bestaetigen");
        f = Assert.Single(await Fertigungsauftraege(a));
        Assert.Equal(("Freigegeben", true), (T(f, "status"), f["wunsch"]!["storno"]!.GetValue<bool>()));
        await Post(av, pfad + "/kundenaenderung", new { version = I(f, "version") }, HttpStatusCode.BadRequest);
        f = await Post(av, pfad + "/kundenaenderung", new { version = I(f, "version"), uebernehmen = true });
        Assert.Equal(("Abgebrochen", null), (T(f, "status"), f["wunsch"]));
    }

    private static async Task<JsonNode> Aendere(HttpClient admin, HttpClient av, JsonNode a, params object[] positionen)
    {
        a = await Beantragen(admin, await Get(admin, Pfad(a)), positionen);
        a = await Post(av, Pfad(a) + "/aenderung/stand", new { version = I(a, "version"), stand = "Geprüft" });
        return await Aenderungsschritt(admin, a, "bestaetigen");
    }

    private static async Task<JsonNode> Halten(HttpClient c, JsonNode a, bool halt)
    {
        a = await Get(c, Pfad(a));
        return await Post(c, Pfad(a) + "/halt", new { version = I(a, "version"), halt, grund = "Zahlung offen" });
    }

    private static Task<JsonNode> PlanAendern(HttpClient av, JsonNode f, int menge, string endtermin) => Put(av, $"{FA}/{T(f, "nummer")}", new
    {
        version = I(f, "version"),
        menge,
        einstellteile = I(f, "einstellteile"),
        ausschussProzent = D(f, "ausschussProzent"),
        endtermin,
        grund = "Reserve",
    });

    private static Task<JsonNode> Freigabe(HttpClient av, JsonNode f) => Post(av, $"{FA}/freigeben", new { auftraege = new[] { new { nummer = T(f, "nummer"), version = I(f, "version") } } });

    private static Task<JsonNode> Entscheide(HttpClient av, JsonNode f, bool uebernehmen) => Post(av, $"{FA}/{T(f, "nummer")}/kundenaenderung", new { version = I(f, "version"), uebernehmen });

    /// <summary>Menge und Termin, die die Arbeitsvorbereitung in CO02 setzt, überstehen Ereignisse, mit denen der Kunde nichts daran ändert. Ändert er wirklich, entscheidet sie; vorher gibt es keine Freigabe.</summary>
    [DatenbankFact]
    public async Task Eigene_Menge_und_eigener_Termin_ueberstehen_Halt_und_Lieferung()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = await Bestaetigt("FA-2");
        var f = Assert.Single(await Fertigungsauftraege(a));
        var termin = Tag(Heute.AddDays(3));
        await PlanAendern(av, f, 110, termin);
        await Halten(admin, a, true);
        await Fertigungsauftraege(a);
        await Halten(admin, a, false);
        f = Assert.Single(await Fertigungsauftraege(a));
        Assert.Equal((110, termin, null), (I(f, "menge"), T(f, "endtermin"), f["wunsch"]));

        await Aendere(admin, av, a, new { id = Id(a), menge = 120, preisBleibt = true });
        f = Assert.Single(await Fertigungsauftraege(a));
        Assert.Equal((110, 120), (I(f, "menge"), I(f["wunsch"]!, "menge")));
        Assert.Contains("120 Stück", T(Assert.Single(Liste(await Freigabe(av, f), "abgelehnt")), "text"), StringComparison.Ordinal);
        await Entscheide(av, f, uebernehmen: true);
        f = Assert.Single(await Fertigungsauftraege(a));
        Assert.Single(Liste(await Freigabe(av, f), "freigegeben"));

        // Nach der Freigabe ebenso, und eine Ablehnung gilt nur, bis der Kunde wieder etwas anderes will.
        f = Assert.Single(await Fertigungsauftraege(a));
        await PlanAendern(av, f, 130, termin);
        await Halten(admin, a, true);
        await Fertigungsauftraege(a);
        await Halten(admin, a, false);
        f = Assert.Single(await Fertigungsauftraege(a));
        Assert.Equal((130, null), (I(f, "menge"), f["wunsch"]));
        await Aendere(admin, av, a, new { id = Id(a), menge = 100, preisBleibt = true });
        await Entscheide(av, Assert.Single(await Fertigungsauftraege(a)), uebernehmen: false);
        await Aendere(admin, av, a, new { id = Id(a), menge = 130, preisBleibt = true });
        Assert.Null(Assert.Single(await Fertigungsauftraege(a))["wunsch"]);
        await Aendere(admin, av, a, new { id = Id(a), menge = 100, preisBleibt = true });
        Assert.Equal(100, I(Assert.Single(await Fertigungsauftraege(a))["wunsch"]!, "menge"));
    }

    /// <summary>Verlangt der Kunde mehr, nachdem der erste Arbeitsgang fertig gemeldet ist, geht dieser weiter; sonst ließe sich die Mehrmenge nirgends melden.</summary>
    [DatenbankFact]
    public async Task Mehrmenge_nach_der_Fertigmeldung_laesst_sich_fertigen()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = await Bestaetigt("FA-3");
        await Freigabe(av, Assert.Single(await Fertigungsauftraege(a)));
        var f = Assert.Single(await Fertigungsauftraege(a));
        await Melde(admin, f, "Start");
        f = Assert.Single(await Fertigungsauftraege(a));
        await Melde(admin, f, "Fertig", I(f, "fertigungsmenge"));
        await Aendere(admin, av, a, new { id = Id(a), menge = 150, preisBleibt = true });
        await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
        f = await Get(admin, $"{FA}/{T(f, "nummer")}");
        f = await Entscheide(av, f, uebernehmen: true);
        var g = Assert.Single(Liste(f, "arbeitsgaenge"));
        Assert.Equal(("InArbeit", "Unterbrochen", true), (T(f, "status"), T(g, "status"), I(g, "offen") > 0));
        await Melde(admin, f, "Start");
        f = await Get(admin, $"{FA}/{T(f, "nummer")}");
        await Melde(admin, f, "Fertig", I(Liste(f, "arbeitsgaenge").Single(), "offen"));
        Assert.Equal("Fertig", T(await Get(admin, $"{FA}/{T(f, "nummer")}"), "status"));
    }

    /// <summary>Erhöht der Kunde, wenn der Fertigungsauftrag schon abgeschlossen ist, entsteht für den Rest ein neuer. Weitere Ereignisse legen nichts doppelt an.</summary>
    [DatenbankFact]
    public async Task Mehrmenge_nach_dem_Abschluss_wird_ein_neuer_Fertigungsauftrag()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = await Bestaetigt("FA-7");
        await Freigabe(av, Assert.Single(await Fertigungsauftraege(a)));
        var f = Assert.Single(await Fertigungsauftraege(a));
        var menge = I(f, "menge");
        await Melde(admin, f, "Start");
        f = Assert.Single(await Fertigungsauftraege(a));
        await Melde(admin, f, "Fertig", I(f, "fertigungsmenge"));
        f = await Get(admin, $"{FA}/{T(f, "nummer")}");
        await Post(av, $"{FA}/{T(f, "nummer")}/abschliessen", new { version = I(f, "version") });
        await Halten(admin, a, true);
        await Halten(admin, a, false);
        Assert.Empty(await Fertigungsauftraege(a));

        await Aendere(admin, av, a, new { id = Id(a), menge = menge + 50, preisBleibt = true });
        var rest = Assert.Single(await Fertigungsauftraege(a));
        Assert.Equal((50, "Angelegt", null), (I(rest, "menge"), T(rest, "status"), rest["wunsch"]));
        await Aendere(admin, av, a, new { id = Id(a), menge = menge + 70, preisBleibt = true });
        Assert.Equal(70, I(Assert.Single(await Fertigungsauftraege(a)), "menge"));
        Assert.Empty(Liste(await Post(av, $"{FA}/aus-auftrag", new { auftrag = T(a, "nummer") }), "angelegt"));
    }

    /// <summary>Solange die Arbeitsvorbereitung nicht über eine Änderung des Kunden entschieden hat, lässt sich der Auftrag nicht abschließen; sonst ginge sie wortlos verloren.</summary>
    [DatenbankFact]
    public async Task Kein_Abschluss_mit_offener_Kundenaenderung()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = await Bestaetigt("FA-8");
        await Freigabe(av, Assert.Single(await Fertigungsauftraege(a)));
        var f = Assert.Single(await Fertigungsauftraege(a));
        await Melde(admin, f, "Start");
        f = Assert.Single(await Fertigungsauftraege(a));
        await Melde(admin, f, "Fertig", I(f, "fertigungsmenge"));
        await Aendere(admin, av, a, new { id = Id(a), menge = I(f, "menge") + 50, preisBleibt = true });
        await Fertigungsauftraege(a);
        var pfad = $"{FA}/{T(f, "nummer")}";
        f = await Get(admin, pfad);
        Assert.Equal(("Fertig", I(f, "menge") + 50), (T(f, "status"), I(f["wunsch"]!, "menge")));
        await Post(av, pfad + "/abschliessen", new { version = I(f, "version") }, HttpStatusCode.Conflict);
        f = await Entscheide(av, await Get(admin, pfad), uebernehmen: false);
        Assert.Equal("Abgeschlossen", T(await Post(av, pfad + "/abschliessen", new { version = I(f, "version") }), "status"));
        await Halten(admin, a, true);
        Assert.Empty(await Fertigungsauftraege(a));
    }

    private static Task<JsonNode> Melde(HttpClient c, JsonNode f, string art, int gut = 0)
    {
        var g = Liste(f, "arbeitsgaenge").First();
        return Post(c, "/api/fertigung/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(g, "id"), stand = I(g, "version"), art, zeilen = gut == 0 ? [] : new object[] { new { topf = "Gut", menge = gut } } });
    }

    /// <summary>Von Hand angelegte Fertigungsaufträge decken ihre Position: „Fehlende anlegen“ legt keinen zweiten an, und ein Storno des Kunden erreicht auch sie. Schon Geliefertes wird nicht noch einmal gefertigt.</summary>
    [DatenbankFact]
    public async Task Von_Hand_angelegt_deckt_die_Position_und_folgt_dem_Storno()
    {
        using var admin = db.Client();
        using var av = Av();
        await Automatik(admin, false);
        try
        {
            var a = await Bestaetigt("FA-4");
            Assert.Empty(await Fertigungsauftraege(a));
            var menge = (int)D(Position(a), "menge");
            await Post(av, FA, new { art = "Kunde", auftrag = T(a, "nummer"), position = 10, menge }, HttpStatusCode.Created);
            Assert.Empty(Liste(await Post(av, $"{FA}/aus-auftrag", new { auftrag = T(a, "nummer") }), "angelegt"));
            await Aendere(admin, av, a, new { id = Id(a), storno = "BedarfEntfallen" });
            Assert.Equal("Abgebrochen", T(Assert.Single(await Fertigungsauftraege(a)), "status"));

            var b = await Bestaetigt("FA-5");
            await Liefern(av, b, "LS-FA5", 40);
            Assert.Single(Liste(await Post(av, $"{FA}/aus-auftrag", new { auftrag = T(b, "nummer") }), "angelegt"));
            Assert.Equal((int)D(Position(b), "menge") - 40, I(Assert.Single(await Fertigungsauftraege(b)), "menge"));
            await Halten(admin, b, true);
            var f = Assert.Single(await Fertigungsauftraege(b));
            Assert.Equal(((int)D(Position(b), "menge") - 40, null), (I(f, "menge"), f["wunsch"]));
        }
        finally
        {
            await Automatik(admin, true);
        }
    }

    /// <summary>
    /// Meldet die Arbeitsvorbereitung den Stand mit einem Klick, ohne etwas einzutippen, gilt, was die Werkstatt gemeldet hat: Der Vertrieb liest nicht „Noch nicht begonnen“, während die Teile laufen.
    /// </summary>
    [DatenbankFact]
    public async Task Stand_ohne_Eingabe_nennt_was_die_Werkstatt_gemeldet_hat()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = await Bestaetigt("FA-9");
        await Freigabe(av, Assert.Single(await Fertigungsauftraege(a)));
        async Task<string?> Leer(decimal menge)
        {
            var x = await Aenderungsschritt(av, await Beantragen(admin, await Get(admin, Pfad(a)), new { id = Id(a), menge, preisBleibt = true }), "stand");
            return T(x["aenderung"], "fertigungsstand");
        }
        Assert.Equal("Noch nicht begonnen", await Leer(120));

        await Melde(admin, Assert.Single(await Fertigungsauftraege(a)), "Start");
        Assert.Equal("Position 10: 0 von 100 gefertigt, in Arbeit", await Leer(130));
        await Melde(admin, Assert.Single(await Fertigungsauftraege(a)), "Teilmenge", 40);
        Assert.Equal("Position 10: 40 von 100 gefertigt", await Leer(140));
        await Liefern(av, a, "LS-FA9", 30);
        Assert.Equal("Teilweise geliefert. Position 10: 40 von 100 gefertigt", await Leer(150));
    }

    /// <summary>Schaltet „Fertigungsaufträge aus Aufträgen anlegen“.</summary>
    private static async Task Automatik(HttpClient c, bool aktiv)
    {
        const string Alle = "/api/system/automatiken";
        var stand = (await Get(c, Alle)).AsArray().Single(x => T(x!, "kennung") == "fertigung.auftrag.anlegen")!;
        await Put(c, Alle + "/fertigung.auftrag.anlegen", new { aktiv, version = I(stand, "version") });
    }

    /// <summary>Ein neuer Index mit eigenem Arbeitsplan ersetzt die Arbeitsgänge nur, solange keine Meldung daran hängt: Auch zurückgenommene Rückmeldungen bleiben stehen.</summary>
    [DatenbankFact]
    public async Task Neuer_Index_loescht_keine_Rueckmeldungen()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = await Bestaetigt("FA-6");
        await Freigabe(av, Assert.Single(await Fertigungsauftraege(a)));
        var f = Assert.Single(await Fertigungsauftraege(a));
        var pfad = $"{FA}/{T(f, "nummer")}";
        await Melde(admin, f, "Start");
        var start = Assert.Single((await Get(admin, pfad + "/meldungen")).AsArray())!;
        await Post(admin, $"/api/fertigung/rueckmeldungen/{T(start, "id")}/storno", new { schluessel = Guid.NewGuid(), grund = "Falsche Karte" });

        var artikel = T(f, "artikel")!;
        var stamm = Liste(await Get(admin, $"/api/material/artikel?nummer={artikel}"), "zeilen").Single();
        var m = $"/api/material/artikel/{T(stamm, "id")}";
        var neu = await Post(admin, m + "/indizes", new { version = I(await Get(admin, m), "version"), index = "B", aenderungsgrund = "Fase größer" });
        await Post(admin, $"{m}/indizes/{T(Liste(neu, "indizes").Single(i => T(i, "index") == "B"), "id")}/freigeben", new { version = I(neu, "version") });
        var k = await Post(admin, K, new
        {
            bezeichnung = "Distanzbuchse",
            losgroesse = 50,
            materialeinzelkostenJeStueck = 1m,
            arbeitsgaenge = new[] { new { nummer = "0010", bezeichnung = "Drehen und Fasen", ruestzeitMin = 30m, stueckzeitMin = 2m, maschinensatzEuro = 30m, lohnsatzEuro = 30m } },
            einmalkosten = Array.Empty<object>(),
            saetze = Array.Empty<object>(),
            preiseinheit = 1,
            teil = new { artikel, index = "B", kunde = T(a, "kunde") },
            staffelmengen = Staffel,
        }, HttpStatusCode.Created);
        await Post(admin, $"{K}/{T(k, "id")}/freigeben", new { version = I(k, "version") });

        await Aendere(admin, av, a, new { id = Id(a), index = "B", preisBleibt = true });
        f = Assert.Single(await Fertigungsauftraege(a));
        Assert.Equal("B", T(f["wunsch"]!, "index"));
        f = await Entscheide(av, f, uebernehmen: true);
        Assert.Equal("B", T(f, "index"));
        Assert.Equal(2, (await Get(admin, pfad + "/meldungen")).AsArray().Count);
    }
}
