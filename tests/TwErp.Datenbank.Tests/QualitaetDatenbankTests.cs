using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;
using TwErp.Vorgang;
using UglyToad.PdfPig;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Befund und Reklamation gegen PostgreSQL: vom Ausschuss in der Rückmeldung bis zum 8D-Bericht. Nach jedem Entscheid steht die Mengenbilanz in der Fertigung daneben, denn dort liegen die Stück.
/// </summary>
public sealed class QualitaetDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Q = "/api/qualitaet";
    private const string B = Q + "/befunde";
    private const string R = Q + "/reklamationen";
    private const string F = "/api/fertigung";
    private const string A = F + "/auftraege";
    private const string C = "/api/material/chargen";

    private static DateOnly Heute => Betriebsuhr.Heute();

    private static string Tag(DateOnly tag) => tag.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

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

    private static int I(JsonNode n, string feld) => n[feld]!.GetValue<int>();

    private static bool Ja(JsonNode n, string feld) => n[feld]!.GetValue<bool>();

    private static List<JsonNode> Liste(JsonNode n, string feld) => [.. n[feld]!.AsArray().Select(x => x!)];

    private static JsonNode Gang(JsonNode a, string nummer = "0010") => Liste(a, "arbeitsgaenge").Single(g => T(g, "nummer") == nummer);

    private static (int Gut, int Ausschuss, int Nacharbeit, int Klaerung) Mengen(JsonNode a) => (I(Gang(a)["mengen"]!, "gut"), I(Gang(a)["mengen"]!, "ausschuss"), I(Gang(a)["mengen"]!, "nacharbeit"), I(Gang(a)["mengen"]!, "klaerung"));

    private static object Zeile(string topf, int menge, string? grund = null) => new { topf, menge, grund };

    private HttpClient Meister() => db.Factory.Als(Systemrollen.Meister);

    /// <summary>Eine andere Person als alle übrigen Clients: Sie darf erteilen, was ein anderer beantragt hat.</summary>
    private HttpClient Pruefer() => db.Factory.AlsZweite(Systemrollen.Qualitaet);

    /// <summary>Ereignisse kommen mindestens einmal an; zweimal zugestellt darf nichts ändern.</summary>
    private async Task ZustellenAsync()
    {
        for (var i = 0; i < 2; i++)
        {
            await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
        }
    }

    private async Task<JsonNode> Laufend(int menge = 10)
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var a = await Post(av, A, new { art = "Lager", bezeichnung = "Prüfbolzen", menge }, HttpStatusCode.Created);
        a = await Put(av, $"{A}/{T(a, "nummer")}", new { version = I(a, "version"), menge, einstellteile = 0, ausschussProzent = 0m, arbeitsgaenge = new[] { new { bezeichnung = "Drehen", arbeitsplatz = "2101", ruestzeitMin = 10m, stueckzeitMin = 2m, teileJeEinheit = 1, bedienanteil = 1m }, new { bezeichnung = "Entgraten", arbeitsplatz = "2101", ruestzeitMin = 0m, stueckzeitMin = 2m, teileJeEinheit = 1, bedienanteil = 1m } } });
        await Post(av, $"{A}/freigeben", new { auftraege = new[] { new { nummer = T(a, "nummer"), version = I(a, "version") } } });
        return await Melden(await Get(av, $"{A}/{T(a, "nummer")}"), "Start");
    }

    private async Task<JsonNode> Melden(JsonNode a, string art, params object[] zeilen)
    {
        using var werker = db.Factory.Als(Systemrollen.Werker);
        await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a), "id"), stand = I(Gang(a), "version"), art, zeilen });
        await ZustellenAsync();
        return await Auftrag(T(a, "nummer")!);
    }

    private async Task<JsonNode> Auftrag(string nummer)
    {
        using var admin = db.Client();
        return await Get(admin, $"{A}/{nummer}");
    }

    private async Task<List<JsonNode>> Befunde(JsonNode a, string zustand = "Alle")
    {
        using var admin = db.Client();
        var zeilen = Liste(await Get(admin, $"{B}?zustand={zustand}&fertigungsauftrag={T(a, "nummer")}&sortierung=nummer"), "zeilen");
        return [.. await Task.WhenAll(zeilen.Select(z => Get(admin, $"{B}/{T(z, "nummer")}")))];
    }

    private static object Entscheid(JsonNode b, string art, int? menge, string? grund = null, string? auflage = null, Guid? schluessel = null) =>
        new { schluessel = schluessel ?? Guid.NewGuid(), version = I(b, "version"), art, menge, grund, auflage };

    private static Task<JsonNode> Entscheiden(HttpClient c, JsonNode b, string art, int? menge, string? grund = null, string? auflage = null, HttpStatusCode erwartet = HttpStatusCode.OK) =>
        Post(c, $"{B}/{T(b, "nummer")}/entscheide", Entscheid(b, art, menge, grund, auflage), erwartet);

    private async Task<List<JsonNode>> Aufgaben(string objekt)
    {
        await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);
        using var admin = db.Client();
        return [.. Liste(await Get(admin, $"/api/vorgang/aufgaben?sicht=Alle&nummern={objekt}&groesse=200"), "zeilen").Where(z => T(z, "typ")!.StartsWith("qualitaet.", StringComparison.Ordinal))];
    }

    private static async Task<string> Text(HttpClient c, string pfad)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(U(pfad)));
        return string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
    }

    // ---- Aus der Rückmeldung ----

    /// <summary>10 Stück: 5 gut, 1 Ausschuss (Maß), 1 Einrichtteil, 1 Nacharbeit, 2 in Klärung. Befunde gibt es drei; offen ist nur der zur Klärung, und das Einrichtteil macht keinen.</summary>
    [DatenbankFact]
    public async Task Rueckmeldung_legt_Befunde_an_und_fragt_nur_wo_etwas_zu_entscheiden_ist()
    {
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 5), Zeile("Ausschuss", 1, "MASS"), Zeile("Ausschuss", 1, "EINRICHTEN"), Zeile("Nacharbeit", 1, "N_ENTGRATEN"), Zeile("Klaerung", 2, "K_PRUEFEN"));
        var befunde = await Befunde(a);
        Assert.Equal([("K_PRUEFEN", 2, "Offen"), ("MASS", 1, "Entschieden"), ("N_ENTGRATEN", 1, "Entschieden")],
            befunde.Select(b => (T(b, "fehlerart")!, I(b, "menge"), T(b, "status")!)).OrderBy(x => x.Item1, StringComparer.Ordinal));
        Assert.All(befunde, b => Assert.Equal(("Rueckmeldung", "0010", "2101", null), (T(b, "herkunft"), T(b, "arbeitsgang"), T(b, "arbeitsplatz"), T(b, "gemeldetVon"))));
        var offen = Assert.Single(befunde, b => T(b, "status") == "Offen");
        var aufgabe = Assert.Single(await Aufgaben(T(offen, "nummer")!));
        Assert.Equal(("qualitaet.befund.entscheiden", "Meister"), (T(aufgabe, "typ"), T(aufgabe, "rolle")));
        Assert.Contains("2 Stück", T(aufgabe, "text"), StringComparison.Ordinal);
        Assert.Empty(await Aufgaben(T(befunde.Single(b => T(b, "fehlerart") == "MASS"), "nummer")!));
    }

    /// <summary>6 in Klärung: 2 in Ordnung, 1 Nacharbeit, 1 Ausschuss, 2 mit Sonderfreigabe. Die Stück bleiben immer zehn, und nichts ist doppelt.</summary>
    [DatenbankFact]
    public async Task Entscheide_verteilen_die_Stueck_und_die_Mengenbilanz_stimmt()
    {
        using var meister = Meister();
        using var pruefer = Pruefer();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 4), Zeile("Klaerung", 6, "K_PRUEFEN"));
        Assert.Equal((4, 0, 0, 6), Mengen(a));
        var b = Assert.Single(await Befunde(a));

        await Entscheiden(meister, b, "InOrdnung", 7, erwartet: HttpStatusCode.BadRequest);
        await Entscheiden(meister, b, "Ausschuss", 1, erwartet: HttpStatusCode.BadRequest);
        await Entscheiden(meister, b, "Ausschuss", 1, "N_ENTGRATEN", erwartet: HttpStatusCode.BadRequest);
        b = await Entscheiden(meister, b, "InOrdnung", 2);
        b = await Entscheiden(meister, b, "Nacharbeit", 1, "N_ENTGRATEN");
        b = await Entscheiden(meister, b, "Ausschuss", 1, "MASS");
        Assert.Equal((6, 1, 1, 2), Mengen(await Auftrag(T(a, "nummer")!)));
        Assert.Equal(("Offen", 2), (T(b, "status"), I(b, "offen")));

        await Entscheiden(meister, b, "Sonderfreigabe", 2, erwartet: HttpStatusCode.BadRequest);
        b = await Entscheiden(meister, b, "Sonderfreigabe", 2, auflage: "0,1 mm zu lang, nur für die Montage im Haus");
        Assert.Equal(("Beantragt", 0), (T(b, "status"), I(b, "offen")));
        // Bis zur Freigabe bleiben die Stück gesperrt.
        Assert.Equal((6, 1, 1, 2), Mengen(await Auftrag(T(a, "nummer")!)));
        var antrag = Assert.Single(await Aufgaben(T(b, "nummer")!));
        Assert.Equal(("qualitaet.sonderfreigabe.pruefen", Systemrollen.Qualitaet), (T(antrag, "typ"), T(antrag, "rolle")));

        var freigabe = $"{B}/{T(b, "nummer")}/entscheide/{T(Liste(b, "entscheide")[^1], "id")}/freigabe";
        await Post(meister, freigabe, new { version = I(b, "version"), erteilt = true }, HttpStatusCode.Forbidden);
        b = await Post(pruefer, freigabe, new { version = I(b, "version"), erteilt = true });
        Assert.Equal(("Entschieden", "test", "zweite"), (T(b, "status"), T(Liste(b, "entscheide")[^1], "beantragtVon"), T(Liste(b, "entscheide")[^1], "entschiedenVon")));
        await ZustellenAsync();
        Assert.Equal((8, 1, 1, 0), Mengen(await Auftrag(T(a, "nummer")!)));
        // Die Buchungen der Entscheide haben keine weiteren Befunde ausgelöst.
        Assert.Equal(4, Liste(Assert.Single(await Befunde(a)), "entscheide").Count);
        Assert.Empty(await Aufgaben(T(b, "nummer")!));
    }

    /// <summary>Wer beantragt, erteilt nicht selbst; mit „allein freigeben“ in OQM1 schon, und dann steht es dabei. Abgelehnt sind die Stück wieder offen.</summary>
    [DatenbankFact]
    public async Task Sonderfreigabe_braucht_zwei_Personen_oder_die_Einstellung()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        using var pruefer = Pruefer();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 7), Zeile("Klaerung", 3, "K_PRUEFEN"));
        var b = await Entscheiden(qualitaet, Assert.Single(await Befunde(a)), "Sonderfreigabe", 3, auflage: "Kratzer innen");
        string Pfad() => $"{B}/{T(b, "nummer")}/entscheide/{T(Liste(b, "entscheide")[^1], "id")}/freigabe";
        Assert.False(Ja(Liste(b, "entscheide")[0], "darfErteilen"));
        Assert.Equal("Zweite Person nötig", T(await Post(qualitaet, Pfad(), new { version = I(b, "version"), erteilt = true }, HttpStatusCode.Forbidden), "title"));
        await Post(pruefer, Pfad(), new { version = I(b, "version"), erteilt = false }, HttpStatusCode.BadRequest);
        b = await Post(pruefer, Pfad(), new { version = I(b, "version"), erteilt = false, bemerkung = "Dichtfläche" });
        Assert.Equal(("Offen", 3, "Abgelehnt", "Dichtfläche"), (T(b, "status"), I(b, "offen"), T(Liste(b, "entscheide")[0], "stand"), T(Liste(b, "entscheide")[0], "bemerkung")));
        Assert.Equal((7, 0, 0, 3), Mengen(await Auftrag(T(a, "nummer")!)));

        var e = await Get(qualitaet, $"{Q}/einstellung");
        e = await Put(qualitaet, $"{Q}/einstellung", new { version = I(e, "version"), alleinFreigeben = true, fristTage = 14, wirksamkeitTage = 30 });
        try
        {
            b = await Entscheiden(qualitaet, await Get(qualitaet, $"{B}/{T(b, "nummer")}"), "Sonderfreigabe", 3, auflage: "Kratzer innen, Dichtfläche geprüft");
            Assert.Equal(("Entschieden", "Gebucht", true), (T(b, "status"), T(Liste(b, "entscheide")[^1], "stand"), Ja(Liste(b, "entscheide")[^1], "allein")));
            Assert.Equal((10, 0, 0, 0), Mengen(await Auftrag(T(a, "nummer")!)));
        }
        finally
        {
            await Put(qualitaet, $"{Q}/einstellung", new { version = I(e, "version"), alleinFreigeben = false, fristTage = 14, wirksamkeitTage = 30 });
        }
    }

    /// <summary>Netzabbruch: Derselbe Entscheid kommt achtmal zugleich. Gebucht wird er einmal. Zwei verschiedene zum selben Stand: einer gewinnt, der andere sieht den Konflikt.</summary>
    [DatenbankFact]
    public async Task Gleichzeitige_Entscheide_buchen_kein_Stueck_doppelt()
    {
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 4), Zeile("Klaerung", 6, "K_PRUEFEN"));
        var b = Assert.Single(await Befunde(a));
        var pfad = $"{B}/{T(b, "nummer")}/entscheide";
        var derselbe = Entscheid(b, "InOrdnung", 2);
        foreach (var antwort in await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => meister.PostAsJsonAsync(U(pfad), derselbe))))
        {
            await Lies(antwort, HttpStatusCode.OK);
        }
        Assert.Equal((6, 0, 0, 4), Mengen(await Auftrag(T(a, "nummer")!)));

        b = await Get(meister, $"{B}/{T(b, "nummer")}");
        Assert.Single(Liste(b, "entscheide"));
        var zwei = await Task.WhenAll(meister.PostAsJsonAsync(U(pfad), Entscheid(b, "InOrdnung", 4)), meister.PostAsJsonAsync(U(pfad), Entscheid(b, "Ausschuss", 4, "MASS")));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], zwei.Select(x => x.StatusCode).Order());
        await ZustellenAsync();
        var (gut, ausschuss, _, klaerung) = Mengen(await Auftrag(T(a, "nummer")!));
        Assert.Equal((10, 0), (gut + ausschuss, klaerung));
        Assert.Equal("Entschieden", T(await Get(meister, $"{B}/{T(b, "nummer")}"), "status"));
    }

    /// <summary>Jemand klärt direkt am Auftrag (CO02): Der Befund zieht nach, und ein Antrag auf dieselben Stück hat sich erledigt.</summary>
    [DatenbankFact]
    public async Task Klaerung_am_Auftrag_entscheidet_den_Befund_mit()
    {
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 5), Zeile("Klaerung", 5, "K_PRUEFEN"));
        var b = await Entscheiden(meister, Assert.Single(await Befunde(a)), "Sonderfreigabe", 4, auflage: "Abweichung");
        async Task Klaeren(string topf, int menge, string? grund = null)
        {
            await Post(meister, $"{F}/arbeitsgaenge/{T(Gang(a), "id")}/klaerung", new { schluessel = Guid.NewGuid(), topf, menge, grund, stand = I(Gang(await Auftrag(T(a, "nummer")!)), "version") });
            await ZustellenAsync();
            b = await Get(meister, $"{B}/{T(b, "nummer")}");
        }
        await Klaeren("Gut", 1);
        Assert.Equal(("Beantragt", 0), (T(b, "status"), I(b, "offen")));
        await Klaeren("Ausschuss", 4, "MASS");
        Assert.Equal("Entschieden", T(b, "status"));
        Assert.Equal([("Sonderfreigabe", "Zurueckgenommen", 4), ("InOrdnung", "Gebucht", 1), ("Ausschuss", "Gebucht", 4)], Liste(b, "entscheide").Select(e => (T(e, "art")!, T(e, "stand")!, I(e, "menge"))));
        Assert.Equal((6, 4, 0, 0), Mengen(await Auftrag(T(a, "nummer")!)));
        Assert.Empty(await Aufgaben(T(b, "nummer")!));
    }

    /// <summary>Die Meldung war vertippt: Mit ihr verschwindet der Befund aus den offenen, und entscheiden lässt sich nichts mehr.</summary>
    [DatenbankFact]
    public async Task Storno_der_Meldung_nimmt_den_Befund_zurueck()
    {
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 8), Zeile("Klaerung", 2, "K_PRUEFEN"));
        var b = Assert.Single(await Befunde(a));
        var meldung = Liste(new JsonObject { ["m"] = (await Get(meister, $"{A}/{T(a, "nummer")}/meldungen")).DeepClone() }, "m").First(m => T(m, "art") == "Fertig");
        await Post(meister, $"{F}/rueckmeldungen/{T(meldung, "id")}/storno", new { schluessel = Guid.NewGuid(), grund = "Vertippt" });
        await ZustellenAsync();
        b = await Get(meister, $"{B}/{T(b, "nummer")}");
        Assert.Equal(("Zurueckgenommen", 0), (T(b, "status"), I(b, "offen")));
        await Entscheiden(meister, b, "InOrdnung", 1, erwartet: HttpStatusCode.Conflict);
        Assert.Empty(await Befunde(a, "Offen"));
        Assert.Empty(await Aufgaben(T(b, "nummer")!));
    }

    /// <summary>Der Störknopf am Gerät: ein Tipp, und der Meister hat den Befund. Eine stehende Maschine ist keiner.</summary>
    [DatenbankFact]
    public async Task Stoerknopf_meldet_ein_schlechtes_Teil()
    {
        using var werker = db.Factory.Als(Systemrollen.Werker);
        using var meister = Meister();
        var a = await Laufend();
        async Task Stoerung(string grund)
        {
            a = await Auftrag(T(a, "nummer")!);
            await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a), "id"), stand = I(Gang(a), "version"), art = "Stoerung", grund });
            await ZustellenAsync();
            a = await Melden(await Auftrag(T(a, "nummer")!), "Start");
        }
        await Stoerung("S_MASCHINE");
        Assert.Empty(await Befunde(a));
        await Stoerung("S_QUALITAET");
        var b = Assert.Single(await Befunde(a));
        Assert.Equal(("Stoerung", "Offen", null, "Teil oder Material nicht in Ordnung"), (T(b, "herkunft"), T(b, "status"), T(b, "menge"), T(b, "fehler")));
        Assert.Single(await Aufgaben(T(b, "nummer")!));
        // Ohne bekannte Menge entscheidet ein Klick.
        await Entscheiden(meister, b, "InOrdnung", 1, erwartet: HttpStatusCode.BadRequest);
        b = await Entscheiden(meister, b, "InOrdnung", null);
        Assert.Equal("Entschieden", T(b, "status"));

        await Stoerung("S_QUALITAET");
        var zweiter = Assert.Single(await Befunde(a, "Offen"));
        Assert.NotEqual(T(b, "nummer"), T(zweiter, "nummer"));
    }

    // ---- Von Hand melden und sperren ----

    /// <summary>10 gut gemeldet, 3 davon zu kurz: Der Werker meldet, die drei gehen in die Klärung, und der Folgearbeitsgang bekommt nur noch 7. Doppelt gesendet bleibt es ein Befund.</summary>
    [DatenbankFact]
    public async Task Melden_sperrt_gutgemeldete_Stueck()
    {
        using var werker = db.Factory.Als(Systemrollen.Werker);
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 10));
        var vorschlag = await Get(werker, $"{Q}/fertigungsauftraege/{T(a, "nummer")}");
        Assert.Equal(("0010", 10), (T(Assert.Single(Liste(vorschlag, "arbeitsgaenge")), "nummer"), I(Liste(vorschlag, "arbeitsgaenge")[0], "gut")));
        object Meldung(Guid schluessel, int menge) => new { schluessel, fehlerart = "MASS", menge, fertigungsauftrag = T(a, "nummer"), arbeitsgang = T(Gang(a), "id") };
        await Post(werker, B, Meldung(Guid.NewGuid(), 11), HttpStatusCode.BadRequest);
        var schluessel = Guid.NewGuid();
        var antworten = new List<string>();
        foreach (var x in await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => werker.PostAsJsonAsync(U(B), Meldung(schluessel, 3)))))
        {
            antworten.Add(T(await Lies(x, HttpStatusCode.Created), "nummer")!);
        }
        await ZustellenAsync();
        var nummer = Assert.Single(antworten.Distinct());
        Assert.StartsWith($"QB-{Heute.Year}-", nummer, StringComparison.Ordinal);
        Assert.Equal((7, 0, 0, 3), Mengen(await Auftrag(T(a, "nummer")!)));
        var b = Assert.Single(await Befunde(a));
        Assert.Equal((nummer, "Intern", 3, 3, "test"), (T(b, "nummer"), T(b, "herkunft"), I(b, "menge"), I(b, "offen"), T(b, "gemeldetVon")));
        await Get(werker, $"{B}/{nummer}", HttpStatusCode.Forbidden);

        await Entscheiden(meister, b, "Ausschuss", 3, "MASS");
        await ZustellenAsync();
        Assert.Equal((7, 3, 0, 0), Mengen(await Auftrag(T(a, "nummer")!)));
        Assert.Single(await Befunde(a));
    }

    [DatenbankFact]
    public async Task Sperrmenge_laesst_sich_nachtragen_und_der_Halt_endet_mit_dem_letzten_Entscheid()
    {
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 10));
        var nummer = T(await Post(meister, B, new { schluessel = Guid.NewGuid(), fehlerart = "OBERFLAECHE", fertigungsauftrag = T(a, "nummer"), beschreibung = "Riefen" }, HttpStatusCode.Created), "nummer")!;
        var b = await Get(meister, $"{B}/{nummer}");
        Assert.Single(Liste(b, "arbeitsgaenge"));

        b = await Put(meister, $"{B}/{nummer}/sperre", new { version = I(b, "version"), auftrag = true, charge = false });
        Assert.True(Ja(b, "auftragGesperrt"));
        Assert.Contains(nummer, (await Auftrag(T(a, "nummer")!)).ToJsonString(), StringComparison.Ordinal);
        using (var werker = db.Factory.Als(Systemrollen.Werker))
        {
            var jetzt = Gang(await Auftrag(T(a, "nummer")!), "0020");
            await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(jetzt, "id"), stand = I(jetzt, "version"), art = "Start" }, HttpStatusCode.Conflict);
        }
        Assert.Contains(nummer, (await Get(meister, $"{B}?zustand=Gesperrt")).ToJsonString(), StringComparison.Ordinal);

        var eingabe = new { schluessel = Guid.NewGuid(), version = I(b, "version"), arbeitsgang = T(Gang(a), "id"), menge = 2 };
        b = await Post(meister, $"{B}/{nummer}/sperrmenge", eingabe);
        Assert.Equal((null, 2), (T(b, "hinweis"), I(b, "menge")));
        b = await Post(meister, $"{B}/{nummer}/sperrmenge", eingabe);
        Assert.Equal((8, 0, 0, 2), Mengen(await Auftrag(T(a, "nummer")!)));

        b = await Entscheiden(meister, b, "InOrdnung", 1);
        Assert.True(Ja(b, "auftragGesperrt"));
        b = await Entscheiden(meister, b, "InOrdnung", 1);
        Assert.Equal(("Entschieden", false), (T(b, "status"), Ja(b, "auftragGesperrt")));
        Assert.Equal((10, 0, 0, 0), Mengen(await Auftrag(T(a, "nummer")!)));
        using (var werker = db.Factory.Als(Systemrollen.Werker))
        {
            var jetzt = Gang(await Auftrag(T(a, "nummer")!), "0020");
            await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(jetzt, "id"), stand = I(jetzt, "version"), art = "Start" });
        }
        await Put(meister, $"{B}/{nummer}/sperre", new { version = I(b, "version"), auftrag = true, charge = false }, HttpStatusCode.Conflict);
    }

    /// <summary>Die Charge bleibt gesperrt, auch wenn über die Stück entschieden ist, und eine Sperre von Hand nimmt der Befund nicht weg.</summary>
    [DatenbankFact]
    public async Task Charge_sperren_und_freigeben()
    {
        using var meister = Meister();
        using var admin = db.Client();
        var ids = new Dictionary<string, string>();
        async Task<string> Charge()
        {
            var c = await Post(admin, C, new { artikel = "50000001", artikelIndex = "A", stufe = "Fertigungslos", menge = 5m, einheit = "STK" }, HttpStatusCode.Created);
            ids[T(c, "nummer")!] = T(c, "id")!;
            return T(c, "nummer")!;
        }
        async Task<JsonNode> Stand(string charge) => await Get(admin, $"{C}/{ids[charge]}");
        async Task<JsonNode> Befund(string charge) => await Get(meister, $"{B}/{T(await Post(meister, B, new { schluessel = Guid.NewGuid(), fehlerart = "MATERIAL", artikel = "50000001", index = "A", charge, menge = 5 }, HttpStatusCode.Created), "nummer")}");
        await Post(meister, B, new { schluessel = Guid.NewGuid(), fehlerart = "MATERIAL", charge = "GIBT-ES-NICHT" }, HttpStatusCode.BadRequest);

        var erste = await Charge();
        var b = await Befund(erste);
        b = await Put(meister, $"{B}/{T(b, "nummer")}/sperre", new { version = I(b, "version"), auftrag = false, charge = true });
        Assert.Equal("Gesperrt", T(await Stand(erste), "status"));
        Assert.Contains(T(b, "nummer")!, T(await Stand(erste), "sperrgrund"), StringComparison.Ordinal);
        var zweiter = await Befund(erste);
        await Put(meister, $"{B}/{T(zweiter, "nummer")}/sperre", new { version = I(zweiter, "version"), auftrag = false, charge = true }, HttpStatusCode.Conflict);
        b = await Entscheiden(meister, b, "InOrdnung", 5);
        Assert.Equal(("Entschieden", true), (T(b, "status"), Ja(b, "chargeGesperrt")));
        await Put(meister, $"{B}/{T(b, "nummer")}/sperre", new { version = I(b, "version"), auftrag = false, charge = false });
        Assert.Equal("Frei", T(await Stand(erste), "status"));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}qualitaet\".ausgang where art like 'qualitaet.sperre%aufgehoben' and daten::text like '%{T(b, "nummer")}%'"));

        var vonHand = await Charge();
        var c = (await Stand(vonHand)).AsObject();
        (c["status"], c["sperrgrund"]) = ("Gesperrt", "Nass geworden");
        await Put(admin, $"{C}/{ids[vonHand]}", c);
        b = await Befund(vonHand);
        await Put(meister, $"{B}/{T(b, "nummer")}/sperre", new { version = I(b, "version"), auftrag = false, charge = true }, HttpStatusCode.Conflict);
        Assert.Equal(("Gesperrt", "Nass geworden"), (T(await Stand(vonHand), "status"), T(await Stand(vonHand), "sperrgrund")));
    }

    // ---- Reklamation ----

    private static object Beanstandung(string? partner, string richtung = "Kunde", Guid? schluessel = null) =>
        new { schluessel = schluessel ?? Guid.NewGuid(), richtung, fehlerart = "MASS", menge = 4, beschreibung = "Passt nicht", artikel = "50000001", index = "A", partner, fremdreferenz = "REK 7" };

    /// <summary>Vom Anruf bis zum Abschluss: Maßnahme mit Frist, Wirksamkeit, 8D-Bericht. Der Bericht entsteht nur neu, wenn sich etwas geändert hat.</summary>
    [DatenbankFact]
    public async Task Kundenreklamation_bis_zum_Abschluss_mit_Bericht()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        await Post(vertrieb, B, Beanstandung(null), HttpStatusCode.BadRequest);
        var schluessel = Guid.NewGuid();
        var nummern = new List<string>();
        foreach (var x in await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => vertrieb.PostAsJsonAsync(U(B), Beanstandung("100001", schluessel: schluessel)))))
        {
            nummern.Add(T(await Lies(x, HttpStatusCode.Created), "nummer")!);
        }
        var nummer = Assert.Single(nummern.Distinct());
        var r = await Get(qualitaet, $"{R}/{nummer}");
        Assert.Equal(("Kunde", "100001", "REK 7", Tag(Heute.AddDays(14))), (T(r, "richtung"), T(r, "partner"), T(r, "fremdreferenz"), T(r, "frist")));
        Assert.Equal(("Kunde", "Offen"), (T(await Get(qualitaet, $"{B}/{T(Assert.Single(Liste(r, "befunde")), "nummer")}"), "herkunft"), T(Liste(r, "befunde")[0], "status")));
        Assert.Equal("qualitaet.reklamation.bearbeiten", T(Assert.Single(await Aufgaben(nummer)), "typ"));
        Assert.Empty(await Aufgaben(T(Liste(r, "befunde")[0], "nummer")!));

        async Task<JsonNode> Jetzt() => await Get(qualitaet, $"{R}/{nummer}");
        var abgelehnt = await Post(qualitaet, $"{R}/{nummer}/abschluss", new { version = I(r, "version"), berechtigt = true }, HttpStatusCode.Conflict);
        Assert.Contains("Die Ursache fehlt.", T(abgelehnt, "detail"), StringComparison.Ordinal);
        r = await Put(qualitaet, $"{R}/{nummer}", new { version = I(r, "version"), fremdreferenz = "REK 7", ursache = "Warm gemessen", team = "Qualität", kostenEuro = 86.405m });
        Assert.Equal(86.41m, r["kostenEuro"]!.GetValue<decimal>());
        var meister = (await Get(qualitaet, $"{Q}/personen")).AsArray().Single(p => T(p, "name") == "Demo Meister");
        object Massnahme(JsonNode stand, string? person, DateOnly frist) => new { version = I(stand, "version"), art = "Abstellen", text = "Erst abkühlen lassen", person, frist = Tag(frist), pruefenAm = Tag(frist) };
        await Post(qualitaet, $"{R}/{nummer}/massnahmen", Massnahme(r, null, Heute), HttpStatusCode.BadRequest);
        await Post(qualitaet, $"{R}/{nummer}/massnahmen", Massnahme(r, T(meister, "id"), Heute.AddDays(-1)), HttpStatusCode.BadRequest);
        r = await Post(qualitaet, $"{R}/{nummer}/massnahmen", Massnahme(r, T(meister, "id"), Heute));
        Assert.Contains(await Aufgaben(nummer), x => (T(x, "typ"), T(x, "zustaendig")) == ("qualitaet.massnahme.erledigen", "Demo Meister"));

        // Erledigt meldet, wer verantwortlich ist: der Meister selbst, sonst niemand ohne das Recht.
        using var fremd = db.Factory.Als(Systemrollen.NurLesen);
        await Post(fremd, $"{R}/{nummer}/massnahmen/1/erledigt", new { version = I(r, "version") }, HttpStatusCode.Forbidden);
        using var demo = db.Anonym();
        using (var anmeldung = await demo.PostAsJsonAsync(U("/api/system/anmeldung"), new { anmeldename = "demo.meister", passwort = Demobenutzer.Alle.Single(d => d.Anmeldename == "demo.meister").Passwort }))
        {
            Assert.True(anmeldung.IsSuccessStatusCode);
        }
        r = await Post(demo, $"{R}/{nummer}/massnahmen/1/erledigt", new { version = I(r, "version") });
        Assert.Equal(("Pruefen", "demo.meister"), (T(Liste(r, "massnahmen")[0], "status"), T(Liste(r, "massnahmen")[0], "erledigtVon")));
        Assert.Contains(await Aufgaben(nummer), x => T(x, "typ") == "qualitaet.massnahme.pruefen");
        r = await Post(qualitaet, $"{R}/{nummer}/massnahmen/1/wirksamkeit", new { version = I(r, "version"), wirksam = true, ergebnis = "40 Teile gut" });
        Assert.Empty(Liste(r, "hindernisse"));

        var entwurf = await Text(qualitaet, $"{R}/{nummer}/bericht.pdf");
        Assert.Contains("Warm gemessen", entwurf, StringComparison.Ordinal);
        Assert.DoesNotContain("86,4", entwurf, StringComparison.Ordinal);
        r = await Post(qualitaet, $"{R}/{nummer}/bericht", new { version = I(r, "version") });
        Assert.Equal(1, I(r, "berichtversion"));
        r = await Post(qualitaet, $"{R}/{nummer}/bericht", new { version = I(r, "version") });
        Assert.Equal(1, I(r, "berichtversion"));
        r = await Post(qualitaet, $"{R}/{nummer}/abschluss", new { version = I(r, "version"), berechtigt = true, abschluss = "Ersatz ist geliefert." });
        Assert.Equal("Abgeschlossen", T(r, "status"));
        Assert.Equal("Entschieden", T(Liste(r, "befunde")[0], "status"));
        r = await Post(qualitaet, $"{R}/{nummer}/bericht", new { version = I(r, "version") });
        Assert.Equal(2, I(r, "berichtversion"));
        Assert.Contains("Ersatz ist geliefert", await Text(qualitaet, $"/api/dms/dokumente/{T(r, "dokument")}/versionen/{I(r, "dokumentversion")}/inhalt"), StringComparison.Ordinal);
        Assert.Empty(await Aufgaben(nummer));
        await Put(qualitaet, $"{R}/{nummer}", new { version = I(r, "version"), ursache = "anders" }, HttpStatusCode.Conflict);
        r = await Post(qualitaet, $"{R}/{nummer}/oeffnen", new { version = I(r, "version") });
        Assert.Equal("Offen", T(await Jetzt(), "status"));
    }

    /// <summary>Ein Befund aus dem Haus wird zur Reklamation an den Lieferanten oder intern; zweimal geht es nicht.</summary>
    [DatenbankFact]
    public async Task Befund_wird_zur_Reklamation_in_jeder_Richtung()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        using var admin = db.Client();
        var lieferant = T(Liste(await Get(admin, "/api/partner?rolle=Lieferant"), "zeilen")[0], "nummer")!;
        async Task<JsonNode> Befund() => await Get(qualitaet, $"{B}/{T(await Post(qualitaet, B, new { schluessel = Guid.NewGuid(), fehlerart = "MATERIAL", artikel = "50000001", index = "A", menge = 5 }, HttpStatusCode.Created), "nummer")}");
        var b = await Befund();
        var pfad = $"{B}/{T(b, "nummer")}/reklamation";
        await Post(qualitaet, pfad, new { schluessel = Guid.NewGuid(), version = I(b, "version"), richtung = "Lieferant" }, HttpStatusCode.BadRequest);
        var eingabe = new { schluessel = Guid.NewGuid(), version = I(b, "version"), richtung = "Lieferant", partner = lieferant };
        var antworten = await Task.WhenAll(qualitaet.PostAsJsonAsync(U(pfad), eingabe), qualitaet.PostAsJsonAsync(U(pfad), eingabe));
        var nummern = new[] { T(await Lies(antworten[0], HttpStatusCode.Created), "nummer"), T(await Lies(antworten[1], HttpStatusCode.Created), "nummer") };
        var r = await Get(qualitaet, $"{R}/{Assert.Single(nummern.Distinct())}");
        Assert.Equal(("Lieferant", lieferant), (T(r, "richtung"), T(r, "partner")));
        b = await Get(qualitaet, $"{B}/{T(b, "nummer")}");
        await Post(qualitaet, pfad, new { schluessel = Guid.NewGuid(), version = I(b, "version"), richtung = "Intern" }, HttpStatusCode.Conflict);

        var zweiter = await Befund();
        await Post(qualitaet, $"{B}/{T(zweiter, "nummer")}/reklamation", new { schluessel = Guid.NewGuid(), version = I(zweiter, "version"), nummer = T(r, "nummer") }, HttpStatusCode.Created);
        Assert.Equal(2, Liste(await Get(qualitaet, $"{R}/{T(r, "nummer")}"), "befunde").Count);

        var dritter = await Befund();
        var intern = T(await Post(qualitaet, $"{B}/{T(dritter, "nummer")}/reklamation", new { schluessel = Guid.NewGuid(), version = I(dritter, "version"), richtung = "Intern" }, HttpStatusCode.Created), "nummer");
        r = await Get(qualitaet, $"{R}/{intern}");
        Assert.Equal(("Intern", null), (T(r, "richtung"), T(r, "partner")));
        // Unberechtigt schließt ohne Maßnahmen, aber mit Begründung.
        await Post(qualitaet, $"{R}/{intern}/abschluss", new { version = I(r, "version"), berechtigt = false }, HttpStatusCode.Conflict);
        r = await Post(qualitaet, $"{R}/{intern}/abschluss", new { version = I(r, "version"), berechtigt = false, abschluss = "Liegt in der Toleranz." });
        Assert.False(Ja(r, "berechtigt"));
    }

    /// <summary>Solange Stück in der Fertigung in Klärung liegen, schließt die Reklamation dazu nicht.</summary>
    [DatenbankFact]
    public async Task Reklamation_schliesst_nicht_ueber_gesperrte_Stueck_hinweg()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 8), Zeile("Klaerung", 2, "K_KUNDE"));
        var b = Assert.Single(await Befunde(a));
        var nummer = T(await Post(qualitaet, $"{B}/{T(b, "nummer")}/reklamation", new { schluessel = Guid.NewGuid(), version = I(b, "version"), richtung = "Intern" }, HttpStatusCode.Created), "nummer");
        var r = await Get(qualitaet, $"{R}/{nummer}");
        var abgelehnt = await Post(qualitaet, $"{R}/{nummer}/abschluss", new { version = I(r, "version"), berechtigt = false, abschluss = "Nichts gefunden" }, HttpStatusCode.Conflict);
        Assert.Contains(T(b, "nummer")!, T(abgelehnt, "detail"), StringComparison.Ordinal);
        await Entscheiden(qualitaet, await Get(qualitaet, $"{B}/{T(b, "nummer")}"), "InOrdnung", 2);
        await Post(qualitaet, $"{R}/{nummer}/abschluss", new { version = I(await Get(qualitaet, $"{R}/{nummer}"), "version"), berechtigt = false, abschluss = "Nichts gefunden" });
    }

    // ---- Katalog ----

    /// <summary>Der Katalog ist die eine Quelle: Was hier neu oder gesperrt ist, gilt am Gerät sofort. Gelöscht wird nichts, und von jeder Art bleibt ein Grund.</summary>
    [DatenbankFact]
    public async Task Fehlerkatalog_ist_die_Quelle_der_Gruende_in_der_Rueckmeldung()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        using var werker = db.Factory.Als(Systemrollen.Werker);
        object Zeile(string bezeichnung, int version = 0, string art = "Ausschuss", bool gesperrt = false, bool mitBefund = true) => new { version, art, bezeichnung, gesperrt, mitBefund };
        var pfad = $"{Q}/fehlerarten/VERZOGEN";
        await Put(qualitaet, $"{Q}/fehlerarten/klein", Zeile("x"), HttpStatusCode.BadRequest);
        await Put(qualitaet, pfad, Zeile("Materialfehler"), HttpStatusCode.BadRequest);
        await Put(qualitaet, pfad, Zeile("Verzogen", mitBefund: false));
        await Put(qualitaet, pfad, Zeile("Verzogen"), HttpStatusCode.Conflict);
        await Put(qualitaet, pfad, Zeile("Verzogen", 1, "Stoerung"), HttpStatusCode.BadRequest);
        Assert.Contains((await Get(werker, $"{F}/gruende")).AsArray(), g => T(g, "schluessel") == "VERZOGEN");

        // Ohne „mit Befund“ zählt die Fertigung nur.
        var a = await Melden(await Laufend(), "Teilmenge", new { topf = "Gut", menge = 1 }, new { topf = "Ausschuss", menge = 1, grund = "VERZOGEN" });
        Assert.Empty(await Befunde(a));
        await Put(qualitaet, pfad, Zeile("Verzogen", 1));
        a = await Melden(a, "Teilmenge", new { topf = "Gut", menge = 1 }, new { topf = "Ausschuss", menge = 1, grund = "VERZOGEN" });
        Assert.Equal("Verzogen", T(Assert.Single(await Befunde(a)), "fehler"));

        await Put(qualitaet, pfad, Zeile("Verzogen", 2, gesperrt: true));
        await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a), "id"), stand = I(Gang(a), "version"), art = "Teilmenge", zeilen = new object[] { new { topf = "Ausschuss", menge = 1, grund = "VERZOGEN" } } }, HttpStatusCode.BadRequest);
        // Der alte Befund behält seinen Klartext.
        Assert.Equal("Verzogen", T(Assert.Single(await Befunde(a)), "fehler"));

        var k = Zeile("Rückfrage beim Kunden", 0, "Klaerung", gesperrt: true);
        await Put(qualitaet, $"{Q}/fehlerarten/K_KUNDE", k);
        try
        {
            await Put(qualitaet, $"{Q}/fehlerarten/K_PRUEFEN", Zeile("Prüfung offen", 0, "Klaerung", gesperrt: true), HttpStatusCode.BadRequest);
        }
        finally
        {
            await Put(qualitaet, $"{Q}/fehlerarten/K_KUNDE", Zeile("Rückfrage beim Kunden", 1, "Klaerung"));
        }
    }

    // ---- Rechte, Mandanten, Liste, Demodaten ----

    /// <summary>Partner, Kundennummern und Kosten fehlen in Blatt, Liste, Suche und Protokoll für alle, die sie nicht sehen dürfen.</summary>
    [DatenbankFact]
    public async Task Partner_und_Kosten_sieht_nur_wer_darf()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var meister = Meister();
        var nummer = T(await Post(vertrieb, B, Beanstandung("100001"), HttpStatusCode.Created), "nummer")!;
        var r = await Get(qualitaet, $"{R}/{nummer}");
        r = await Put(qualitaet, $"{R}/{nummer}", new { version = I(r, "version"), fremdreferenz = "GEHEIM-77", kostenEuro = 4321.5m });
        var name = T(r, "partnername")!;

        foreach (var pfad in new[] { $"{R}/{nummer}", $"{R}?zustand=Alle", $"{R}/{nummer}/aenderungen" })
        {
            var text = (await Get(meister, pfad)).ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            Assert.DoesNotContain("GEHEIM-77", text, StringComparison.Ordinal);
            Assert.DoesNotContain("4321", text, StringComparison.Ordinal);
            Assert.DoesNotContain("100001", text, StringComparison.Ordinal);
            Assert.DoesNotContain(name, text, StringComparison.Ordinal);
            Assert.DoesNotContain("4321", (await Get(vertrieb, pfad)).ToJsonString(), StringComparison.Ordinal);
        }
        Assert.Empty(Liste(await Get(meister, $"{R}?zustand=Alle&suche=GEHEIM-77"), "zeilen"));
        Assert.Single(Liste(await Get(vertrieb, $"{R}?zustand=Alle&suche=GEHEIM-77"), "zeilen"));
        // Der Vertrieb ändert, was er sieht; die Kosten, die er nicht kennt, bleiben stehen.
        r = await Put(vertrieb, $"{R}/{nummer}", new { version = I(r, "version"), fremdreferenz = "GEHEIM-78", ursache = "Werkzeug stumpf", kostenEuro = (decimal?)null });
        Assert.Null(r["kostenEuro"]);
        Assert.Equal((4321.5m, "GEHEIM-78"), ((await Get(qualitaet, $"{R}/{nummer}"))["kostenEuro"]!.GetValue<decimal>(), T(await Get(qualitaet, $"{R}/{nummer}"), "fremdreferenz")));
    }

    [DatenbankFact]
    public async Task Andere_Mandanten_sehen_nichts_und_aendern_nichts()
    {
        using var admin = db.Client();
        await db.MandantAnlegenAsync("973");
        using var fremd = db.Client("973");
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 8), Zeile("Klaerung", 2, "K_PRUEFEN"));
        var b = await Entscheiden(admin, Assert.Single(await Befunde(a)), "Sonderfreigabe", 2, auflage: "Abweichung");
        var befund = $"{B}/{T(b, "nummer")}";
        var reklamation = $"{R}/{T(await Post(admin, B, Beanstandung("100001"), HttpStatusCode.Created), "nummer")}";
        var vorher = ((await Get(admin, befund)).ToJsonString(), (await Get(admin, reklamation)).ToJsonString(), (await Get(admin, $"{Q}/fehlerarten")).ToJsonString(), (await Get(admin, $"{Q}/einstellung")).ToJsonString());

        foreach (var liste in new[] { $"{B}?zustand=Alle", $"{R}?zustand=Alle", $"{Q}/massnahmen?zustand=Alle", $"{B}?nummern={T(b, "nummer")}" })
        {
            Assert.Empty(Liste(await Get(fremd, liste), "zeilen"));
        }
        const HttpStatusCode Fehlt = HttpStatusCode.NotFound;
        foreach (var pfad in new[] { befund, $"{befund}/aenderungen", $"{befund}/sperrkarte.pdf", reklamation, $"{reklamation}/aenderungen", $"{reklamation}/bericht.pdf", $"{Q}/fertigungsauftraege/{T(a, "nummer")}" })
        {
            await Get(fremd, pfad, Fehlt);
        }
        var version = I(b, "version");
        await Put(fremd, befund, new { version, verursacher = "Kunde" }, Fehlt);
        await Post(fremd, $"{befund}/entscheide", Entscheid(b, "InOrdnung", 1), Fehlt);
        // Auch mit dem Schlüssel eines fremden Entscheids.
        await Post(fremd, $"{befund}/entscheide/{T(Liste(b, "entscheide")[0], "id")}/freigabe", new { version, erteilt = true }, Fehlt);
        await Post(fremd, $"{befund}/entscheide/{T(Liste(b, "entscheide")[0], "id")}/buchen", new { }, Fehlt);
        await Put(fremd, $"{befund}/sperre", new { version, auftrag = true, charge = false }, Fehlt);
        await Post(fremd, $"{befund}/sperrmenge", new { schluessel = Guid.NewGuid(), version, arbeitsgang = T(Gang(a), "id"), menge = 1 }, Fehlt);
        await Post(fremd, $"{befund}/reklamation", new { schluessel = Guid.NewGuid(), version, richtung = "Intern" }, Fehlt);
        await Put(fremd, reklamation, new { version = 1, ursache = "x" }, Fehlt);
        await Post(fremd, $"{reklamation}/abschluss", new { version = 1, berechtigt = false, abschluss = "x" }, Fehlt);
        await Post(fremd, $"{reklamation}/bericht", new { version = 1 }, Fehlt);
        await Post(fremd, B, new { schluessel = Guid.NewGuid(), fehlerart = "MASS", menge = 1, fertigungsauftrag = T(a, "nummer"), arbeitsgang = T(Gang(a), "id") }, HttpStatusCode.BadRequest);

        // Was der andere Betrieb bei sich anlegt, zählt von vorn und bleibt dort.
        var eigen = T(await Post(fremd, B, new { schluessel = Guid.NewGuid(), fehlerart = "MASS" }, HttpStatusCode.Created), "nummer");
        Assert.Equal($"QB-{Heute.Year}-00001", eigen);
        await Put(fremd, $"{Q}/fehlerarten/NURHIER", new { version = 0, art = "Ausschuss", bezeichnung = "Nur hier", gesperrt = false, mitBefund = false });
        await Put(fremd, $"{Q}/einstellung", new { version = 0, alleinFreigeben = true, fristTage = 3, wirksamkeitTage = 5 });
        Assert.Equal(vorher, ((await Get(admin, befund)).ToJsonString(), (await Get(admin, reklamation)).ToJsonString(), (await Get(admin, $"{Q}/fehlerarten")).ToJsonString(), (await Get(admin, $"{Q}/einstellung")).ToJsonString()));
    }

    /// <summary>Die Demodaten zeigen jeden Zustand, den QM05 kennt; Suche findet auch mit Tippfehler, und das Befehlsfeld öffnet die Sperrkarte.</summary>
    [DatenbankFact]
    public async Task Demodaten_Liste_Suche_und_Befehlsfeld()
    {
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        string Nr(int n) => $"QB-{Heute.Year}-0000{n}";
        var demo = Liste(await Get(qualitaet, $"{B}?nummern={Nr(1)}&nummern={Nr(2)}&nummern={Nr(3)}&nummern={Nr(4)}&sortierung=nummer"), "zeilen");
        Assert.Equal([("Rueckmeldung", "Entschieden"), ("Intern", "Offen"), ("Intern", "Beantragt"), ("Kunde", "Offen")], demo.Select(z => (T(z, "herkunft")!, T(z, "status")!)));
        Assert.Equal($"QR-{Heute.Year}-00001", T(demo[3], "reklamation"));
        Assert.Contains(Liste(await Get(qualitaet, $"{B}?suche=50000001"), "zeilen"), z => T(z, "nummer") == Nr(2));
        Assert.Contains(Liste(await Get(qualitaet, $"{B}?zustand=Beantragt"), "zeilen"), z => T(z, "nummer") == Nr(3));
        Assert.Equal([Nr(4)], Liste(await Get(qualitaet, $"{B}?herkunft=Kunde&nummern={Nr(4)}&nummern={Nr(2)}"), "zeilen").Select(z => T(z, "nummer")));
        Assert.Contains(Liste(await Get(qualitaet, $"{R}?richtung=Kunde&suche=demo-reklamation"), "zeilen"), z => T(z, "nummer") == $"QR-{Heute.Year}-00001");
        Assert.Equal(["Offen", "Offen"], Liste(await Get(qualitaet, $"{Q}/massnahmen?suche=QR-{Heute.Year}-00001"), "zeilen").Select(z => T(z, "status")));
        Assert.Contains($"QM02 {Nr(2)}", (await Get(qualitaet, $"/api/system/nummern?nummer={Nr(2)}")).ToJsonString(), StringComparison.Ordinal);

        var karte = await Text(qualitaet, $"{B}/{Nr(2)}/sperrkarte.pdf");
        Assert.Contains(Nr(2), karte, StringComparison.Ordinal);
        Assert.Contains("6 Stück", karte, StringComparison.Ordinal);
        await Get(qualitaet, $"{B}/{Nr(1)}/sperrkarte.pdf", HttpStatusCode.Conflict);
    }

    /// <summary>Kopfdaten: veralteter Stand ist ein Konflikt, und was aus der Rückmeldung kommt, berichtigt man dort.</summary>
    [DatenbankFact]
    public async Task Kopfdaten_aendern()
    {
        using var meister = Meister();
        var a = await Melden(await Laufend(), "Fertig", Zeile("Gut", 9), Zeile("Ausschuss", 1, "MASS"));
        var b = Assert.Single(await Befunde(a));
        var pfad = $"{B}/{T(b, "nummer")}";
        await Put(meister, pfad, new { version = I(b, "version"), fehlerart = "OBERFLAECHE", verursacher = "Eigen" }, HttpStatusCode.BadRequest);
        await Put(meister, pfad, new { version = I(b, "version"), artikel = "50000001", index = "A" }, HttpStatusCode.BadRequest);
        b = await Put(meister, pfad, new { version = I(b, "version"), verursacher = "Lieferant", beschreibung = "Lunker" });
        Assert.Equal(("Lieferant", "Lunker", "MASS"), (T(b, "verursacher"), T(b, "beschreibung"), T(b, "fehlerart")));
        Assert.Equal(I(b, "version"), I(await Put(meister, pfad, new { version = I(b, "version") - 1, beschreibung = "x" }, HttpStatusCode.Conflict), "aktuelleVersion"));
        Assert.Contains("Lunker", (await Get(meister, $"{pfad}/aenderungen")).ToJsonString(), StringComparison.Ordinal);
    }
}
