using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Auftrag, Paket 5: Rahmen und Abruf. Beträge von Hand: Zuschnitt 1000 × 625 × 20 mm 75,56 €, 500 × 625 mm 37,78 €; Mindestauftragswert des Kunden 250,00 €. Referenzbeispiel 13: 1.200 − 850 = 350, ein Abruf über 400 liegt 50 darüber.
/// </summary>
public sealed partial class AuftragDatenbankTests
{
    private static async Task<JsonNode> Rahmen(HttpClient c, string bestellnummer, decimal menge = 1200, decimal? mindestens = null, bool bestaetigt = true, DateOnly? von = null, DateOnly? bis = null, bool jeAbruf = false, params object[] weitere)
    {
        var ware = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(Zuschnitt(menge)))!;
        ware["mindestabruf"] = mindestens;
        // Eine Laufzeit, die schon begonnen hat, braucht einen früheren Eingang.
        var a = await Post(c, A, new { art = "Rahmen", partner = "100001", bestellnummer, eingang = von, laufzeitVon = von, laufzeitBis = bis, mindermengeJeAbruf = jeAbruf, positionen = weitere.Prepend(ware) }, HttpStatusCode.Created);
        return bestaetigt ? await Bestaetigen(c, a) : a;
    }

    private static object Abrufeingabe(JsonNode rahmen, decimal? menge, string? nummer = null, string? grund = null, DateOnly? wunsch = null, int? position = null) => new
    {
        rahmen = T(rahmen, "nummer"),
        rahmenposition = position,
        abrufnummer = nummer,
        abrufgrund = grund,
        positionen = new[] { new { menge, wunschtermin = wunsch } },
    };

    private static Task<JsonNode> Abruf(HttpClient c, JsonNode rahmen, decimal menge, string? nummer = null, string? grund = null, HttpStatusCode erwartet = HttpStatusCode.Created, DateOnly? wunsch = null, int? position = null) =>
        Post(c, A, Abrufeingabe(rahmen, menge, nummer, grund, wunsch, position), erwartet);

    private static async Task<decimal> Rest(HttpClient c, JsonNode rahmen, int position = 10) => D(Liste((await Get(c, Pfad(rahmen)))["rahmen"]!, "positionen").Single(p => I(p, "position") == position), "rest");

    private static string Feldfehler(JsonNode antwort, string feld) => antwort["errors"]![feld]![0]!.ToString().Replace('\u00a0', ' ');

    /// <summary>
    /// 1.200 × 75,56 = 90.672,00. Abrufe 850 und 400: der zweite 50 über dem Rest von 350, erst mit Grund. 850 × 75,56 = 64.226,00; 400 × 75,56 = 30.224,00. Danach ist der Rest −50 und der Rahmen ausgeschöpft.
    /// </summary>
    [DatenbankFact]
    public async Task Rahmen_mit_Abrufen_Rest_und_Rueckfrage_nach_Beispiel_13()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var r = await Rahmen(vertrieb, "RA-13", mindestens: 100, bestaetigt: false);
        Assert.Equal(("Rahmen", "Erfasst", 90672.00m, 0), (T(r, "art"), T(r, "status"), D(r, "netto"), Liste(Position(r), "einteilungen").Count));
        Assert.Equal((Tag(Heute), Tag(Heute.AddYears(1).AddDays(-1)), "Erfasst"), (T(r["rahmen"], "von"), T(r["rahmen"], "bis"), T(r["rahmen"], "status")));
        // Vor der Bestätigung lässt sich nichts abrufen.
        Assert.Contains("noch nicht bestätigt", T(await Abruf(vertrieb, r, 100, erwartet: HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        r = await Bestaetigen(vertrieb, r);
        Assert.Equal(("Bestaetigt", "Bestaetigt", 1200m), (T(r, "status"), T(r["rahmen"], "status"), D(Liste(r["rahmen"]!, "positionen").Single(), "rest")));

        var eins = await Abruf(vertrieb, r, 850, "1", wunsch: Heute.AddDays(40));
        Assert.Equal(("Abruf", T(r, "nummer"), "RA-13", "1", "Rahmen"), (T(eins, "art"), T(eins["abruf"], "rahmen"), T(eins, "bestellnummer"), T(eins["abruf"], "abrufnummer"), T(Position(eins), "preisquelle")));
        Assert.Equal((75.56m, 64226.00m, $"Rahmen {T(r, "nummer")}, Position 10"), (D(Position(eins), "preis"), D(eins, "netto"), T(Position(eins), "herkunft")));
        Assert.Equal(350m, await Rest(vertrieb, r));

        // Rechnen ohne Menge nennt schon Preis und Rest; 400 fragt nach, sichert aber nicht ohne Grund.
        var probe = await Post(vertrieb, A + "/rechnen", Abrufeingabe(r, null));
        Assert.Equal((350m, 0, 75.56m), (D(probe["abruf"]!, "rest"), Liste(probe["abruf"]!, "fragen").Count, D(Position(probe), "preis")));
        probe = await Post(vertrieb, A + "/rechnen", Abrufeingabe(r, 400));
        const string Frage = "50 Stk mehr, als im Rahmen übrig sind (noch 350 von 1.200).";
        Assert.Equal(Frage, Assert.Single(Liste(probe["abruf"]!, "fragen")).ToString());
        Assert.StartsWith(Frage, Feldfehler(await Abruf(vertrieb, r, 400, "2", erwartet: HttpStatusCode.BadRequest), "abrufgrund"), StringComparison.Ordinal);
        Assert.Equal(350m, await Rest(vertrieb, r));
        var zwei = await Abruf(vertrieb, r, 400, "2", "Mit Einkauf besprochen");
        Assert.Equal((30224.00m, "Mit Einkauf besprochen"), (D(zwei, "netto"), T(zwei["abruf"], "abrufgrund")));
        r = await Get(vertrieb, Pfad(r));
        Assert.Equal((-50m, "Ausgeschoepft"), (D(Liste(r["rahmen"]!, "positionen").Single(), "rest"), T(r["rahmen"], "status")));
        Assert.Equal([(T(zwei, "nummer"), 400m), (T(eins, "nummer"), 850m)], Liste(r["rahmen"]!, "abrufe").Select(x => (T(x, "auftrag"), D(x, "menge"))));

        // Die Entscheidung steht im Protokoll, der Grund ist wie ein Preis geschützt.
        Assert.Contains("mit Grund: 50 Stk mehr", (await Get(vertrieb, Pfad(zwei) + "/aenderungen")).ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Replace('\u00a0', ' '), StringComparison.Ordinal);
        foreach (var n in new[] { r, zwei })
        {
            var ohne = await Get(av, Pfad(n));
            Assert.All(Preisworte, w => Assert.DoesNotContain($"\"{w}", ohne.ToJsonString(), StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain("Einkauf", ohne.ToJsonString(), StringComparison.Ordinal);
            Assert.DoesNotContain("75.56", OhneZeiten(ohne), StringComparison.Ordinal);
        }
        // Wer nachträglich nichts an der Menge ändert, wird nicht noch einmal gefragt.
        zwei = await Put(vertrieb, Pfad(zwei), Eingabe(zwei, x => x["besteller"] = "Erika Beispiel"));
        Assert.Empty(Liste(zwei["abruf"]!, "fragen"));
    }

    /// <summary>Die Eingabe zum gelesenen Auftrag mit einer Änderung.</summary>
    private static JsonNode Eingabe(JsonNode a, Action<JsonNode> aendern)
    {
        var e = a.DeepClone();
        (e["laufzeitVon"], e["laufzeitBis"]) = (a["rahmen"]?["von"]?.DeepClone(), a["rahmen"]?["bis"]?.DeepClone());
        (e["abrufnummer"], e["abrufgrund"]) = (a["abruf"]?["abrufnummer"]?.DeepClone(), a["abruf"]?["abrufgrund"]?.DeepClone());
        // Beide Namen tragen in der Antwort mehr als in der Eingabe.
        (e["rahmen"], e["abruf"]) = (null, null);
        aendern(e);
        return e;
    }

    /// <summary>Fünf gleichzeitige Abrufe über je 100 bei einem Rest von 250: genau zwei gelingen, die übrigen fragen nach. Bei gleichzeitiger Änderung zweier erfasster Abrufe ebenso.</summary>
    [DatenbankFact]
    public async Task Gleichzeitige_Abrufe_vergeben_den_Rest_nicht_doppelt()
    {
        using var vertrieb = await Vertrieb();
        var r = await Rahmen(vertrieb, "RA-W", 250);
        var antworten = await Task.WhenAll(Enumerable.Range(1, 5).Select(i => vertrieb.PostAsJsonAsync(U(A), Abrufeingabe(r, 100, $"W{i}"))));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.BadRequest], antworten.Select(x => x.StatusCode).OrderBy(s => s == HttpStatusCode.Created ? 0 : 1));
        Assert.Equal(50m, await Rest(vertrieb, r));

        // Beide wollen die letzten 50: Einer bekommt sie, der andere erfährt es.
        var abrufe = new List<JsonNode>();
        foreach (var x in antworten.Where(x => x.StatusCode == HttpStatusCode.Created))
        {
            abrufe.Add(await Lies(x, HttpStatusCode.Created));
        }
        var geaendert = await Task.WhenAll(abrufe.Select(x => vertrieb.PutAsJsonAsync(U(Pfad(x)), Eingabe(x, e => Position(e)["menge"] = 150))));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.BadRequest], geaendert.Select(x => x.StatusCode).Order());
        Assert.Equal(0m, await Rest(vertrieb, r));

        // Ein Storno des ganzen Rahmens und ein neuer Abruf: Nie steht ein Abruf an einem stornierten Rahmen.
        using var admin = db.Client();
        var s = await Rahmen(admin, "RA-WS", 100);
        s = await Beantragen(admin, s, new { id = Id(s), storno = "BedarfEntfallen" });
        var rennen = await Task.WhenAll(admin.PostAsJsonAsync(U($"{Pfad(s)}/aenderung/bestaetigen"), new { version = I(s, "version") }), admin.PostAsJsonAsync(U(A), Abrufeingabe(s, 40)));
        Assert.Single(rennen, x => x.IsSuccessStatusCode);
        s = await Get(admin, Pfad(s));
        Assert.Equal(T(s, "status") == "Storniert" ? 0 : 1, Liste(s["rahmen"]!, "abrufe").Count);
    }

    /// <summary>Kürzen, Stornieren und Löschen eines Abrufs geben die Menge zurück; eine Erhöhung über den Rest braucht auch nach der Bestätigung einen Grund. 1.000 − 600 − 300 = 100.</summary>
    [DatenbankFact]
    public async Task Kuerzung_Storno_und_Loeschen_geben_die_Menge_an_den_Rahmen_zurueck()
    {
        using var admin = db.Client();
        using var av = Av();
        var r = await Rahmen(admin, "RA-Z", 1000);
        var a = await Bestaetigen(admin, await Abruf(admin, r, 600, "Z1"));
        var b = await Bestaetigen(admin, await Abruf(admin, r, 300, "Z2"));
        var c = await Abruf(admin, r, 100, "Z3");
        Assert.Equal(0m, await Rest(admin, r));
        using (var weg = await admin.DeleteAsync(U($"{Pfad(c)}?version={I(c, "version")}")))
        {
            Assert.Equal(HttpStatusCode.NoContent, weg.StatusCode);
        }
        Assert.Equal(100m, await Rest(admin, r));

        a = await Beantragen(admin, a, new { id = Id(a), menge = 500 });
        // Bis zur Bestätigung gehört die Menge noch dem Abruf.
        Assert.Equal(100m, await Rest(admin, r));
        a = await Aenderungsschritt(admin, a, "bestaetigen");
        Assert.Equal((200m, 37780.00m, "Rahmen"), (await Rest(admin, r), D(a, "netto"), T(Position(a), "preisquelle")));

        b = await Beantragen(admin, b, new { id = Id(b), storno = "BedarfEntfallen" });
        b = await Post(av, Pfad(b) + "/aenderung/stand", new { version = I(b, "version"), stand = "Noch nicht begonnen" });
        b = await Aenderungsschritt(admin, b, "bestaetigen");
        Assert.Equal(("Storniert", 500m), (T(b, "status"), await Rest(admin, r)));

        // 500 abgerufen, 500 übrig. Auf 1.100 fehlen 100: ohne Grund nicht zu sichern.
        var ueber = new { version = I(a, "version"), positionen = new[] { new { id = Id(a), menge = 1100 } } };
        Assert.Contains("100 Stk mehr, als im Rahmen übrig sind (noch 1.000 von 1.000).", Hinweise(await Post(admin, Pfad(a) + "/aenderung/rechnen", ueber))[0], StringComparison.Ordinal);
        Assert.StartsWith("100 Stk mehr", Feldfehler(await Put(admin, Pfad(a) + "/aenderung", ueber, HttpStatusCode.BadRequest), "grund"), StringComparison.Ordinal);
        // Preis, Artikel und Index kommen aus dem Rahmen.
        Assert.Contains("aus dem Rahmen", Feldfehler(await Beantragen(admin, a, HttpStatusCode.BadRequest, new { id = Id(a), vonHand = true, preis = 70m }), "positionen[0].preis"), StringComparison.Ordinal);
        a = await Beantragen(admin, a, new { id = Id(a), menge = 1100 });
        // Während der Antrag offen ist, ruft jemand 200 ab: Jetzt wären es 300 zu viel, darüber hat niemand entschieden.
        var d = await Abruf(admin, r, 200, "Z4");
        Assert.Contains("300 Stk mehr", T(await Aenderungsschritt(admin, a, "bestaetigen", HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        a = await Beantragen(admin, await Get(admin, Pfad(a)), new { id = Id(a), menge = 1100 });
        a = await Aenderungsschritt(admin, a, "bestaetigen");
        Assert.Equal((-300m, "Anruf", 1100m), (await Rest(admin, r), T(a["abruf"], "abrufgrund"), D(Position(a), "menge")));
        Assert.Equal("Erfasst", T(d, "status"));
    }

    /// <summary>Der Rahmen löst keine Fertigung aus und taucht dort nirgends auf; der bestätigte Abruf bekommt seinen Fertigungsauftrag wie jeder Kundenauftrag.</summary>
    [DatenbankFact]
    public async Task Nur_der_Abruf_geht_in_die_Fertigung()
    {
        using var admin = db.Client();
        using var av = Av();
        var angebot = await Angenommen("RA-F", 200, "RA-F", lieferzeit: 10);
        var r = await Post(admin, A, new { angebot, art = "Rahmen" }, HttpStatusCode.Created);
        // Vereinbaren geht, bevor der Artikel freigegeben ist. 200 × 29,31 ÷ 10 = 586,20; Werkzeug 132,00.
        Assert.Equal(("Rahmen", 718.20m, "Vertrieb", 0), (T(r, "art"), D(r, "netto"), T(r, "wartetAuf"), Offen(r).Count));
        r = await Bestaetigen(admin, r);
        Assert.Equal((0L, 0L), (await Ereignisse("freigegeben", r), await Ereignisse("geaendert", r)));
        Assert.Empty(await Fertigungsauftraege(r));
        Assert.DoesNotContain(Liste(await Get(av, "/api/fertigung/ohne-auftrag"), "zeilen"), z => T(z, "auftrag") == T(r, "nummer"));
        Assert.Contains("gibt es nicht", Feldfehler(await Post(av, $"{FA}/aus-auftrag", new { auftrag = T(r, "nummer") }, HttpStatusCode.BadRequest), "auftrag"), StringComparison.Ordinal);
        Assert.Contains("Rahmen", T(await Liefern(admin, r, "RA-L", 10, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        // Der erste Abruf fragt nach dem Artikel. 60 × 29,31 ÷ 10 = 175,86: Der Staffelpreis des Rahmens gilt, obwohl 60 allein 35,22 kostete.
        var a = await Abruf(admin, r, 60);
        Assert.Equal((29.31m, 175.86m, 175.86m, "Arbeitsvorbereitung"), (D(Position(a), "preis"), D(a, "netto"), D(a, "warenwert"), T(a, "wartetAuf")));
        await ArtikelFreigeben(T(Position(a), "artikel")!);
        await Zusagen(av, await Get(av, Pfad(a)));
        a = await Bestaetigen(admin, await Get(admin, Pfad(a)));
        var f = Assert.Single(await Fertigungsauftraege(a));
        Assert.Equal((60, T(Position(a), "artikel")), (I(f, "menge"), T(f, "artikel")));
        Assert.Empty(await Fertigungsauftraege(r));

        // Halt am Rahmen verhindert neue Abrufe und meldet der Fertigung nichts.
        r = await Halten(admin, r, true);
        Assert.Contains("steht auf Halt", T(await Abruf(admin, r, 10, erwartet: HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        Assert.Equal(0L, await Ereignisse("geaendert", r));
    }

    /// <summary>Kein Mindermengenzuschlag je Abruf, solange der Rahmen ihn nicht vorsieht: 1 × 75,56 bleibt 75,56. Mit Vorsehen 250,00 − 75,56 = 174,44 Zuschlag. Unter der Mindestabrufmenge wird gefragt, der ganze Rest geht immer.</summary>
    [DatenbankFact]
    public async Task Mindestabrufmenge_statt_Mindestauftragswert()
    {
        using var vertrieb = await Vertrieb();
        var r = await Rahmen(vertrieb, "RA-M", 25, mindestens: 10);
        Assert.StartsWith("Weniger als die Mindestabrufmenge von 10 Stk.", Feldfehler(await Abruf(vertrieb, r, 1, erwartet: HttpStatusCode.BadRequest), "abrufgrund"), StringComparison.Ordinal);
        var a = await Abruf(vertrieb, r, 1, "M1", "Muster");
        Assert.Equal((75.56m, 0), (D(a, "netto"), Liste(a, "zuschlaege").Count));
        // 24 übrig: 20, dann der ganze Rest von 4.
        await Abruf(vertrieb, r, 20, "M2");
        await Abruf(vertrieb, r, 4, "M3");
        Assert.Equal(0m, await Rest(vertrieb, r));

        var mit = await Rahmen(vertrieb, "RA-MJ", 25, jeAbruf: true);
        a = await Abruf(vertrieb, mit, 1);
        Assert.Equal((174.44m, 250.00m), (D(Assert.Single(Liste(a, "zuschlaege")), "betrag"), D(a, "netto")));
    }

    /// <summary>Unter einem Rahmen kommt die Bestellnummer bei jedem Abruf wieder. Gefragt wird nur bei gleicher Abrufnummer, ohne sie bei gleicher Menge zum selben Tag; ein gewöhnlicher Auftrag mit der Nummer fragt weiter.</summary>
    [DatenbankFact]
    public async Task Verschiedene_Abrufe_desselben_Rahmens_sind_keine_doppelte_Bestellung()
    {
        using var vertrieb = await Vertrieb();
        var r = await Rahmen(vertrieb, "RA-D", 1000);
        await Abruf(vertrieb, r, 100, "D1");
        await Abruf(vertrieb, r, 100, "D2");
        Assert.Contains("schon ein Abruf mit der Nummer d-1", Feldfehler(await Abruf(vertrieb, r, 50, "d-1", erwartet: HttpStatusCode.BadRequest), "doppelgrund"), StringComparison.Ordinal);
        var tag = Heute.AddDays(30);
        await Abruf(vertrieb, r, 70, wunsch: tag);
        await Abruf(vertrieb, r, 70, wunsch: tag.AddDays(7));
        await Abruf(vertrieb, r, 80, wunsch: tag);
        Assert.Contains("über dieselbe Menge zum selben Tag", Feldfehler(await Abruf(vertrieb, r, 70, wunsch: tag, erwartet: HttpStatusCode.BadRequest), "doppelgrund"), StringComparison.Ordinal);
        Assert.Equal("MengeUndTermin", T(Assert.Single((await Get(vertrieb, $"/api/auftrag/bestellnummer?partner=100001&nummer=RA-D&rahmen={T(r, "nummer")}&rahmenposition=10&menge=70&tag={Tag(tag)}")).AsArray()), "gleich"));
        Assert.Empty((await Get(vertrieb, $"/api/auftrag/bestellnummer?partner=100001&nummer=RA-D&rahmen={T(r, "nummer")}&rahmenposition=10&abrufnummer=D9&menge=70&tag={Tag(tag)}")).AsArray());
        await Post(vertrieb, A, new { partner = "100001", bestellnummer = "RA-D", positionen = new[] { Zuschnitt(4) } }, HttpStatusCode.BadRequest);
    }

    /// <summary>Verlängern in einem Schritt: neue Fassung der Auftragsbestätigung, Rest und Preis bleiben. Vorher erinnert die Aufgabe, danach nicht mehr. Ein Abruf nach Ablauf braucht einen Grund.</summary>
    [DatenbankFact]
    public async Task Auslaufender_Rahmen_wird_gemeldet_und_verlaengert()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var (von, bis) = (Heute.AddDays(-300), Heute.AddDays(10));
        var r = await Rahmen(vertrieb, "RA-V", 500, von: von, bis: bis);
        await Abruf(vertrieb, r, 100);
        r = await Get(vertrieb, Pfad(r));
        Assert.Equal((true, Tag(bis.AddYears(1))), (r["rahmen"]!["laeuftAus"]!.GetValue<bool>(), T(r["rahmen"], "verlaengern")));
        var aufgabe = await Aufgabe("auftrag.rahmen.melden", r);
        Assert.Contains($"läuft am {bis:dd.MM.yyyy} aus. Noch übrig: 400 von 500 Stk", aufgabe!.Text.Replace('\u00a0', ' '), StringComparison.Ordinal);
        Assert.Equal(bis, aufgabe.Bedarf);

        var neu = bis.AddDays(200);
        await Post(av, Pfad(r) + "/verlaengern", new { version = I(r, "version"), bis = Tag(neu) }, HttpStatusCode.Forbidden);
        await Post(vertrieb, Pfad(r) + "/verlaengern", new { version = I(r, "version"), bis = Tag(bis) }, HttpStatusCode.BadRequest);
        await Post(vertrieb, Pfad(r) + "/verlaengern", new { version = I(r, "version"), bis = Tag(von.AddYears(6)) }, HttpStatusCode.BadRequest);
        r = await Post(vertrieb, Pfad(r) + "/verlaengern", new { version = I(r, "version"), bis = Tag(neu) });
        Assert.Equal((Tag(neu), 400m, 2, null), (T(r["rahmen"], "bis"), D(Liste(r["rahmen"]!, "positionen").Single(), "rest"), Liste(r, "bestaetigungen").Count, r["aenderung"]));
        Assert.Equal([(null, "Laufzeit", Tag(bis), Tag(neu))], Vergleich(Liste(r, "bestaetigungen")[0], "aenderungen"));
        Assert.Null(await Aufgabe("auftrag.rahmen.melden", r));

        // Seit fünf Tagen vorbei: Der Status sagt es, ein Abruf geht mit Grund.
        var alt = await Rahmen(vertrieb, "RA-VA", 500, von: von, bis: Heute.AddDays(-5));
        Assert.Equal("Abgelaufen", T(alt["rahmen"], "status"));
        Assert.Contains("ausgelaufen", (await Aufgabe("auftrag.rahmen.melden", alt))!.Text, StringComparison.Ordinal);
        Assert.Contains($"Der Rahmen läuft vom {von:dd.MM.yyyy} bis {Heute.AddDays(-5):dd.MM.yyyy}.", Feldfehler(await Abruf(vertrieb, alt, 100, erwartet: HttpStatusCode.BadRequest), "abrufgrund"), StringComparison.Ordinal);
        await Abruf(vertrieb, alt, 100, grund: "Kunde verlängert gerade");
        // Die laufende Liste zeigt ihn nicht mehr, die Liste der Rahmen schon.
        await Post(vertrieb, Pfad(alt) + "/versendet", new { version = I(alt, "version"), weg = "EMail" });
        Assert.DoesNotContain(Liste(await Get(vertrieb, A + "?suche=RA-VA"), "zeilen"), z => T(z, "art") == "Rahmen");
        var zeile = Assert.Single(Liste(await Get(vertrieb, A + "?suche=RA-VA&art=Rahmen"), "zeilen"));
        Assert.Equal(("Abgelaufen", 400m), (T(zeile, "rahmenstatus"), D(Assert.Single(Liste(zeile, "reste")), "rest")));
    }

    /// <summary>Was abgerufen ist, bleibt vereinbart: 300 von 500. Weniger geht nicht, genau 300 beendet den Rahmen. Der neue Preis gilt für neue Abrufe und für erfasste erst nach dem Sichern.</summary>
    [DatenbankFact]
    public async Task Rahmen_aendern_haelt_das_Abgerufene_ein()
    {
        using var admin = db.Client();
        var r = await Rahmen(admin, "RA-A", 500);
        var a = await Abruf(admin, r, 300);
        Assert.Contains("Abgerufen sind schon 300 Stk; weniger geht nicht.", Feldfehler(await Beantragen(admin, r, HttpStatusCode.BadRequest, new { id = Id(r), menge = 299 }), "positionen[0].menge"), StringComparison.Ordinal);
        Assert.Contains("schon 300 Stk abgerufen", Feldfehler(await Beantragen(admin, r, HttpStatusCode.BadRequest, new { id = Id(r), storno = "BedarfEntfallen" }), "positionen[0].storno"), StringComparison.Ordinal);

        r = await Beantragen(admin, r, new { id = Id(r), vonHand = true, preis = 80m });
        Assert.False(r["aenderung"]!["brauchtStand"]!.GetValue<bool>());
        r = await Aenderungsschritt(admin, r, "bestaetigen");
        Assert.Equal(80m, D(Position(r), "preis"));
        a = await Get(admin, Pfad(a));
        Assert.Equal((75.56m, $"Der Preis im Rahmen {T(r, "nummer")} hat sich geändert. Den Abruf noch einmal sichern, dann gilt er auch hier."), (D(Position(a), "preis"), Assert.Single(Offen(a))));
        a = await Put(admin, Pfad(a), Eingabe(a, _ => { }));
        // 300 × 80,00 = 24.000,00.
        Assert.Equal((80m, 24000.00m, 0), (D(Position(a), "preis"), D(a, "netto"), Offen(a).Count));

        r = await Beantragen(admin, r, new { id = Id(r), menge = 300, vonHand = true, preis = 80m });
        r = await Aenderungsschritt(admin, r, "bestaetigen");
        Assert.Equal(("Ausgeschoepft", 0m), (T(r["rahmen"], "status"), await Rest(admin, r)));
    }

    /// <summary>Beleg, Liste, Suche, Kundenblatt und Auswahl zeigen Rahmen und Abruf; ein fremder Mandant sieht und ruft nichts ab.</summary>
    [DatenbankFact]
    public async Task Rahmen_in_Beleg_Listen_und_nur_im_eigenen_Mandanten()
    {
        using var vertrieb = await Vertrieb();
        var vorher = I(await Get(vertrieb, "/api/auftrag/kunden/100001"), "auftraege");
        var r = await Rahmen(vertrieb, "RA-L", 40, mindestens: 5, weitere: Zuschnitt(20, 500));
        var beleg = Liste(r, "bestaetigungen").Single()["beleg"]!;
        var text = await Pdftext(vertrieb, $"/api/dms/dokumente/{T(beleg, "dokument")}/versionen/{I(beleg, "version")}/inhalt");
        Assert.Contains($"gültig vom {Heute:dd.MM.yyyy} bis {Heute.AddYears(1).AddDays(-1):dd.MM.yyyy}", text, StringComparison.Ordinal);
        Assert.Contains("Mindestabrufmenge 5 Stk", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Versand am", text, StringComparison.Ordinal);

        // Zwei Waren: Die Position muss dabei sein.
        Assert.Contains("mehrere Waren", Feldfehler(await Abruf(vertrieb, r, 5, erwartet: HttpStatusCode.BadRequest), "rahmenposition"), StringComparison.Ordinal);
        var a = await Bestaetigen(vertrieb, await Abruf(vertrieb, r, 15, "Abruf-77", position: 20));
        // 15 × 37,78 = 566,70.
        Assert.Equal((566.70m, 40m, 5m), (D(a, "netto"), await Rest(vertrieb, r), await Rest(vertrieb, r, 20)));
        beleg = Liste(a, "bestaetigungen").Single()["beleg"]!;
        text = await Pdftext(vertrieb, $"/api/dms/dokumente/{T(beleg, "dokument")}/versionen/{I(beleg, "version")}/inhalt");
        Assert.Contains("Abruf-77", text, StringComparison.Ordinal);
        Assert.Contains(T(r, "nummer")!, text, StringComparison.Ordinal);

        Assert.Equal([T(a, "nummer")], Liste(await Get(vertrieb, A + "?suche=abruf77"), "zeilen").Select(z => T(z, "nummer")));
        Assert.Equal([T(a, "nummer"), T(r, "nummer")], Liste(await Get(vertrieb, $"{A}?suche={T(r, "nummer")}"), "zeilen").Select(z => T(z, "nummer")));
        var kunde = await Get(vertrieb, "/api/auftrag/kunden/100001");
        Assert.Equal(vorher + 1, I(kunde, "auftraege"));
        Assert.Equal([(10, 40m), (20, 5m)], Liste(kunde, "rahmen").Where(z => T(z, "rahmen") == T(r, "nummer")).Select(z => (I(z, "position"), D(z, "rest"))));

        await db.MandantAnlegenAsync("981");
        using var fremd = db.Client("981");
        Assert.Empty((await Get(fremd, "/api/auftrag/rahmen")).AsArray());
        await Get(fremd, Pfad(r), HttpStatusCode.NotFound);
        Assert.Contains("gibt es nicht", Feldfehler(await Abruf(fremd, r, 5, position: 10, erwartet: HttpStatusCode.BadRequest), "rahmen"), StringComparison.Ordinal);
        await Post(fremd, Pfad(r) + "/verlaengern", new { version = 1, bis = Tag(Heute.AddYears(2)) }, HttpStatusCode.NotFound);
    }
}
