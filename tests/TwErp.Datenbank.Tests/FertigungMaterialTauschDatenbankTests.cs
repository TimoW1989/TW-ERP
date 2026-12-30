using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang;

namespace TwErp.Datenbank.Tests;

/// <summary>Doppelter Scan, zu wenig Material, Tausch und neuer Index mitten im Los, gescheiterter Abgleich: Nichts davon geschieht unbemerkt.</summary>
public sealed partial class FertigungMaterialDatenbankTests
{
    private static string? Feldfehler(JsonNode problem, string feld) => problem["errors"]?[feld]?[0]?.ToString();

    private async Task<JsonNode> Stand(JsonNode a)
    {
        using var av = Av();
        return await Get(av, $"{A}/{T(a, "nummer")}");
    }

    // ---- doppelter Scan ----

    /// <summary>4 von 10 Zuschnitten sind zugeordnet. Derselbe Aufkleber noch einmal: Das Gerät fragt nach der Menge, statt die übrigen 6 zu buchen.</summary>
    [DatenbankFact]
    public async Task Doppelter_Scan_nach_einer_Teilzuordnung_bucht_nichts()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FT1-A", 100m);
        var a = await Achsen(av, 10);
        await Scan(werker, a, "FT1-A", menge: 4m);
        var frage = Feldfehler(await Scan(werker, a, "FT1-A", erwartet: HttpStatusCode.BadRequest), "menge");
        Assert.Contains("schon zugeordnet", frage, StringComparison.Ordinal);
        Assert.Contains("6 Zuschnitte", frage, StringComparison.Ordinal);
        Assert.Equal(11.4m, D(Material(await Stand(a)), "zugeordnetKg"));
        await Scan(werker, a, "FT1-A", menge: 6m);
        Assert.Equal(28.5m, D(Material(await Stand(a)), "zugeordnetKg"));
        // Gedeckt: Der dritte Scan sagt nur, dass sie schon da ist.
        Assert.Equal("true", T(await Scan(werker, a, "FT1-A"), "schongebucht"));
        Assert.Equal(28.5m, D(Material(await Stand(a)), "zugeordnetKg"));
    }

    /// <summary>Zwei Positionen brauchen denselben Stahl. Der zweite Scan derselben Stange geht nicht still in die zweite Position.</summary>
    [DatenbankFact]
    public async Task Doppelter_Scan_bucht_auch_nicht_in_die_naechste_Position()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FT2-A", 100m);
        var a = await Achsen(av, 10);
        a = await Put(av, $"{A}/{T(a, "nummer")}", new
        {
            version = I(a, "version"),
            menge = 10,
            einstellteile = 0,
            ausschussProzent = 0m,
            grund = "zweites Teil",
            arbeitsgaenge = Liste(a, "arbeitsgaenge").Select(g => new { id = T(g, "id"), bezeichnung = T(g, "bezeichnung"), arbeitsplatz = "2101", ruestzeitMin = 0m, stueckzeitMin = 2m, teileJeEinheit = 1, bedienanteil = 1m }).ToArray(),
            material = new[] { Stahl(), Stahl() },
        });
        await Scan(werker, a, "FT2-A");
        Assert.Contains("schon zugeordnet", Feldfehler(await Scan(werker, a, "FT2-A", erwartet: HttpStatusCode.BadRequest), "menge"), StringComparison.Ordinal);
        await Scan(werker, a, "FT2-A", menge: 10m);
        Assert.Equal([28.5m, 28.5m], Liste(await Stand(a), "material").Select(m => D(m, "zugeordnetKg")!.Value));
    }

    // ---- zu wenig Material ----

    /// <summary>Material für 10 von 30 Teilen: 10 gehen ohne Frage, 30 nur mit Grund. Der Grund steht an der Meldung, der Hinweis am Auftrag, und der nächste Arbeitsgang fragt nicht noch einmal.</summary>
    [DatenbankFact]
    public async Task Mehr_Stueck_als_Material_zugeordnet_ist_brauchen_einen_Grund()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FT3-A", 200m);
        var a = await Achsen(av, 30);
        await Scan(werker, a, "FT3-A", menge: 10m);
        a = await Melden(werker, a, "0010", "Start");
        a = await Melden(werker, a, "0010", "Teilmenge", Gut(10));
        var frage = Feldfehler(await Melden(werker, a, "0010", "Fertig", HttpStatusCode.BadRequest, Gut(20)), "materialgrund");
        Assert.Contains("10 von 30 Stück", frage, StringComparison.Ordinal);
        Assert.Equal(10, I(Gang(await Stand(a))["mengen"]!, "gut"));

        a = await Stand(a);
        await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a), "id"), stand = I(Gang(a), "version"), art = "Fertig", zeilen = new[] { Gut(20) }, materialgrund = "Zweite Stange ohne Aufkleber" });
        Assert.Equal("Zweite Stange ohne Aufkleber", T((await Get(av, $"{A}/{T(a, "nummer")}/meldungen")).AsArray().Single(m => T(m, "art") == "Fertig"), "materialgrund"));
        a = await Melden(werker, a, "0020", "Start");
        Assert.Contains("10 von 30", T(a, "materialhinweis"), StringComparison.Ordinal);
        await Melden(werker, a, "0020", "Fertig", Gut(30));
        // Nachgescannt ist der Hinweis weg.
        await Scan(werker, a, "FT3-A", menge: 20m);
        Assert.Null(T(await Stand(a), "materialhinweis"));
    }

    /// <summary>
    /// Die ganze Charge (85,5 kg für 30 Teile) ist zugeordnet. Ein Rest von 11,8 kg ist sparsames Sägen und keine Frage wert; sind 59,2 kg zurück (6 m), reicht das Übrige (26,3 kg) nur für 11 Teile.
    /// </summary>
    [DatenbankTheory]
    [InlineData("FT4-A", 1200, true)]
    [InlineData("FT4-B", 6000, false)]
    public async Task Nach_einem_Rest_zaehlt_was_uebrig_ist(string charge, int restMm, bool ohneFrage)
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, charge, 85.5m);
        var a = await Achsen(av, 30);
        await Scan(werker, a, charge);
        a = await Melden(werker, a, "0010", "Start");
        var rest = T(await Rest(werker, a, charge, restMm), "buchung");
        await Lies(await werker.PostAsync(U($"{F}/materialbuchungen/{rest}/gedruckt"), null), HttpStatusCode.NoContent);
        var antwort = await Melden(werker, a, "0010", "Fertig", ohneFrage ? HttpStatusCode.OK : HttpStatusCode.BadRequest, Gut(30));
        Assert.Equal(!ohneFrage, Feldfehler(antwort, "materialgrund") is not null);
    }

    /// <summary>Mehr gefertigt als geplant braucht einen Grund, nicht zwei: Für die geplante Menge war Material zugeordnet.</summary>
    [DatenbankFact]
    public async Task Ueberzaehlige_Stueck_fragen_nur_einmal()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FT5-A", 100m);
        var a = await Achsen(av, 10);
        await Scan(werker, a, "FT5-A");
        a = await Melden(werker, a, "0010", "Start");
        var fehler = await Melden(werker, a, "0010", "Fertig", HttpStatusCode.BadRequest, Gut(11));
        Assert.Equal((true, false), (Feldfehler(fehler, "mehrgrund") is not null, Feldfehler(fehler, "materialgrund") is not null));
    }

    // ---- Tausch mitten im Los ----

    /// <summary>
    /// 12 von 27 Teilen sind gemeldet, dann wird A gesperrt. Beim Tausch fragt das Gerät, wie viele daraus sind: 12 Teile zu 2,85 kg bleiben A (34,2 kg). Weil gesperrtes Material in Teilen steckt, steht der Auftrag weiter; nach dem Abbruch deckt ein neuer den Rest.
    /// </summary>
    [DatenbankFact]
    public async Task Tausch_einer_gesperrten_Charge_laesst_den_gefertigten_Teilen_ihre_Herkunft()
    {
        using var admin = db.Client();
        using var av = Av();
        using var meister = Meister();
        using var werker = Werker();
        await Zugang(admin, "FT6-A", 200m);
        await Zugang(admin, "FT6-B", 200m);
        var a = await Achsen(av);
        var buchung = T(await Scan(werker, a, "FT6-A"), "buchung");
        await Melden(werker, a, "0010", "Start");
        a = await Melden(werker, a, "0010", "Teilmenge", Gut(12));
        await Status(admin, "FT6-A", "Gesperrt", "Werkstoff falsch");
        await Zustellen();

        Assert.Contains("12", Feldfehler(await Zurueck(meister, buchung, "gesperrt", HttpStatusCode.BadRequest), "verbraucht"), StringComparison.Ordinal);
        Assert.NotNull(Feldfehler(await Zurueck(meister, buchung, "gesperrt", HttpStatusCode.BadRequest, verbraucht: 13), "verbraucht"));
        Assert.Equal([$"{T(a, "nummer")} FT6-A 76.95"], (await Wohin(admin, "FT6-A")).Select(Punkt));
        var text = T(await Zurueck(meister, buchung, "gesperrt", verbraucht: 12), "text");
        Assert.Contains("34,2 kg", text, StringComparison.Ordinal);
        Assert.Contains("CO02", text, StringComparison.Ordinal);

        Assert.Equal([$"{T(a, "nummer")} FT6-A 34.2"], (await Wohin(admin, "FT6-A")).Select(Punkt));
        Assert.Equal(["FT6-A 34.2"], (await Woraus(admin, T(a, "fertigungslos")!)).Select(Punkt));
        a = await Stand(a);
        Assert.Single(Liste(a, "halte"));
        Assert.Contains("12", T(Assert.Single(Liste(Material(a), "einsaetze")), "grund"), StringComparison.Ordinal);
        await Scan(werker, a, "FT6-B", erwartet: HttpStatusCode.Conflict);
        await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a), "id"), stand = I(Gang(a), "version"), art = "Unterbrechung", grund = "U_PAUSE" });
        a = await Stand(a);
        await Post(av, $"{A}/{T(a, "nummer")}/abbrechen", new { version = I(a, "version"), grund = "Charge gesperrt" });
        var rest = await Achsen(av, 15);
        await Scan(werker, rest, "FT6-B");
        // Beide Richtungen: aus A der alte Auftrag mit seinem Los, aus B nur der neue.
        Assert.Equal([$"{T(a, "nummer")} FT6-A 34.2"], (await Wohin(admin, "FT6-A")).Select(Punkt));
        Assert.Equal([$"{T(rest, "nummer")} FT6-B 42.75"], (await Wohin(admin, "FT6-B")).Select(Punkt));
    }

    /// <summary>Freie Charge gewechselt, weil die Stange zu Ende ist: 12 Teile aus A, 15 aus B, und das Los nennt beide. Eine falsch gescannte Charge verschwindet ganz, wenn kein Teil daraus ist.</summary>
    [DatenbankFact]
    public async Task Wechsel_mitten_im_Los_zeigt_beide_Chargen()
    {
        using var admin = db.Client();
        using var av = Av();
        using var meister = Meister();
        using var werker = Werker();
        await Zugang(admin, "FT7-A", 200m);
        await Zugang(admin, "FT7-B", 200m);
        var a = await Achsen(av);
        var buchung = T(await Scan(werker, a, "FT7-A"), "buchung");
        a = await Melden(werker, a, "0010", "Start");
        a = await Melden(werker, a, "0010", "Teilmenge", Gut(12));
        await Zurueck(meister, buchung, "Stange zu Ende", verbraucht: 12);
        Assert.Contains("15 Zuschnitte, 42,75 kg", T(await Scan(werker, a, "FT7-B"), "text"), StringComparison.Ordinal);
        Assert.Equal(["FT7-A 34.2", "FT7-B 42.75"], (await Woraus(admin, T(a, "fertigungslos")!)).Select(Punkt));
        await Melden(werker, a, "0010", "Fertig", Gut(15));
        // Für alle 27 Teile ist nichts übrig, was zurückkönnte.
        var b = Liste(Material(await Stand(a)), "einsaetze").Single(e => T(e, "charge") == "FT7-B");
        Assert.Contains("nichts", Feldfehler(await Zurueck(meister, T(b, "id"), "x", HttpStatusCode.BadRequest, verbraucht: 15), "verbraucht"), StringComparison.Ordinal);
        await Zurueck(meister, T(b, "id"), "falsch gescannt", verbraucht: 0);
        Assert.Equal(["FT7-A 34.2"], (await Woraus(admin, T(a, "fertigungslos")!)).Select(Punkt));
    }

    /// <summary>Neuer Index mitten im Los: Sind Teile nach dem alten, bleibt der Auftrag dabei; der Rest wird ein eigener Auftrag mit eigenem Los.</summary>
    [DatenbankFact]
    public async Task Umstellen_mitten_im_Los_fragt_nach_Teilen_mit_altem_Index()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        var teil = T(await Post(admin, "/api/material/artikel", new { art = "Fertigteil", vorlage = "drehteil", bezeichnung = "Welle zum Umstellen", werkstoff = "C45", form = "Teil", masse = new { }, basiseinheit = "STK", stueckgewichtKg = 1m, zeichnungsnummer = "TW-UMSTELLEN", zeichnungsindex = "A" }, HttpStatusCode.Created), "nummer")!;
        var m = $"/api/material/artikel/{T(Liste(await Get(admin, $"/api/material/artikel?suche={teil}"), "zeilen").Single(x => T(x, "nummer") == teil), "id")}";
        async Task Index(string index)
        {
            var stamm = await Get(admin, m);
            if (!Liste(stamm, "indizes").Exists(i => T(i, "index") == index))
            {
                stamm = await Post(admin, m + "/indizes", new { version = I(stamm, "version"), index, aenderungsgrund = "Test" });
                stamm = await Get(admin, m);
            }
            if (T(Liste(stamm, "indizes").Single(i => T(i, "index") == index), "status") != "Freigegeben")
            {
                await Post(admin, $"{m}/indizes/{T(Liste(stamm, "indizes").Single(i => T(i, "index") == index), "id")}/freigeben", new { version = I(stamm, "version") });
            }
            await Zustellen();
        }
        await Index("A");
        // Zweiter Auftrag: Hier verlangt der Kunde den neuen Index.
        var kunde = await Achsen(av, 10, Stahl(null, "S235JR"), teil);
        await Melden(werker, kunde, "0010", "Start");
        await Melden(werker, kunde, "0010", "Fertig", Gut(4));
        var a = await Achsen(av, 10, Stahl(null, "S235JR"), teil);
        var pfad = $"{A}/{T(a, "nummer")}";
        await Melden(werker, a, "0010", "Start");
        a = await Melden(werker, a, "0010", "Fertig", Gut(4));
        await Index("B");
        a = await Get(av, pfad);
        Assert.Equal("B", T(a, "neuerIndex"));
        async Task<JsonNode> Umstellen(int? nachAltem, HttpStatusCode erwartet) => await Post(av, pfad + "/index", new { version = I(await Get(av, pfad), "version"), umstellen = true, nachAltemIndex = nachAltem }, erwartet);
        Assert.Contains("4", Feldfehler(await Umstellen(null, HttpStatusCode.BadRequest), "nachAltemIndex"), StringComparison.Ordinal);
        Assert.NotNull(Feldfehler(await Umstellen(5, HttpStatusCode.BadRequest), "nachAltemIndex"));
        Assert.Contains("nur einen Index", T(await Umstellen(4, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        Assert.Equal(("A", "B"), (T(await Get(av, pfad), "index"), T(await Get(av, pfad), "neuerIndex")));

        // Der genannte Weg geht: bei A bleiben, die Menge auf die gefertigten Teile senken, den Rest neu anlegen.
        var k = $"{A}/{T(kunde, "nummer")}";
        await db.AusfuehrenAsync($$"""update "{p}fertigung".fertigungsauftrag set wunsch = '{"artikel":"{{teil}}","index":"B","storno":false}' where nummer = '{{T(kunde, "nummer")}}'""");
        async Task<JsonNode> Uebernehmen(bool ja, int? nachAltem, HttpStatusCode erwartet) => await Post(av, k + "/kundenaenderung", new { version = I(await Get(av, k), "version"), uebernehmen = ja, nachAltemIndex = nachAltem }, erwartet);
        Assert.NotNull(Feldfehler(await Uebernehmen(true, null, HttpStatusCode.BadRequest), "nachAltemIndex"));
        Assert.Contains("auf 4 Stück ändern", T(await Uebernehmen(true, 4, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Uebernehmen(false, null, HttpStatusCode.OK);
        await Aendern(av, await Get(av, k), e => e["menge"] = 4);
        kunde = await Melden(werker, kunde, "0020", "Start");
        kunde = await Melden(werker, kunde, "0020", "Fertig", Gut(4));
        Assert.Equal(("Fertig", "A"), (T(kunde, "status"), T(kunde, "index")));
        Assert.Equal("B", T(await Post(av, A, new { art = "Lager", artikel = teil, menge = 6 }, HttpStatusCode.Created), "index"));

        // Kein Teil muss beim alten Index bleiben: Das ganze Los trägt B, und wer es entschieden hat, steht im Protokoll.
        Assert.Equal("B", T(await Umstellen(0, HttpStatusCode.OK), "index"));
        Assert.Contains("alle 4 gemeldeten Teile entsprechen Index B", (await Get(av, pfad + "/aenderungen")).ToJsonString(System.Text.Json.JsonSerializerOptions.Web), StringComparison.Ordinal);
    }

    // ---- gescheiterter Abgleich ----

    /// <summary>
    /// Die Nummer des Loses ist schon vergeben. Der Auftrag und eine Aufgabe sagen es, und der Lauf versucht es so lange, bis das Los da ist; vorher galt der Abgleich als erledigt.
    /// </summary>
    [DatenbankFact]
    public async Task Gescheiterter_Abgleich_ist_sichtbar_und_wird_nachgeholt()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FT9-A", 100m);
        await Zugang(admin, "FT9-L", 5m);
        var a = await Achsen(av, 10);
        await Scan(werker, a, "FT9-A");
        await db.AusfuehrenAsync($$"""update "{p}fertigung".fertigungsauftrag set fertigungslos = 'FT9-L', abgleich_offen = true where nummer = '{{T(a, "nummer")}}'""");
        var lauf = db.Factory.Services.GetRequiredService<Losabgleichlauf>();
        async Task<List<JsonNode>> Aufgaben()
        {
            await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);
            return [.. Liste(await Get(av, $"/api/vorgang/aufgaben?sicht=Gruppe&nummern={T(a, "nummer")}"), "zeilen").Where(z => T(z, "typ") == "fertigung.abgleich.offen")];
        }
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(1, await lauf.NachholenAsync(CancellationToken.None));
            Assert.Contains("FT9-L ist schon vergeben", T(await Stand(a), "abgleichhindernis"), StringComparison.Ordinal);
        }
        Assert.Contains("FT9-L", T(Assert.Single(await Aufgaben()), "text"), StringComparison.Ordinal);

        await db.AusfuehrenAsync("""update "{p}material".charge set nummer = 'FT9-X' where nummer = 'FT9-L'""");
        Assert.Equal(1, await lauf.NachholenAsync(CancellationToken.None));
        Assert.Null(T(await Stand(a), "abgleichhindernis"));
        Assert.Equal(["FT9-A 28.5"], (await Woraus(admin, "FT9-L")).Select(Punkt));
        Assert.Empty(await Aufgaben());
        Assert.Equal(0, await lauf.NachholenAsync(CancellationToken.None));
    }
}
