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
}
