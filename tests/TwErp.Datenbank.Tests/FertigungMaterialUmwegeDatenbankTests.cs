using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Persistenz;

namespace TwErp.Datenbank.Tests;

/// <summary>Umwege aus der Abnahme: Folgen, die niemand plant und bei denen Masse, Los oder Sperre verloren gingen. Erwartungen von Hand gerechnet.</summary>
public sealed partial class FertigungMaterialDatenbankTests
{
    private static async Task<JsonNode> Aendern(HttpClient av, JsonNode a, Action<JsonObject> wie, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        var x = await Get(av, $"{A}/{T(a, "nummer")}");
        var e = new JsonObject { ["version"] = I(x, "version"), ["menge"] = I(x, "menge"), ["einstellteile"] = 0, ["ausschussProzent"] = 0m, ["grund"] = "Abnahme", ["arbeitsgaenge"] = x["arbeitsgaenge"]!.DeepClone(), ["material"] = x["material"]!.DeepClone() };
        foreach (var g in e["arbeitsgaenge"]!.AsArray())
        {
            g!["entfaellt"] = T(g, "status") == "Entfallen";
        }
        wie(e);
        return await Put(av, $"{A}/{T(a, "nummer")}", e, erwartet);
    }

    private static List<JsonNode> Einsaetze(JsonNode a) => [.. Liste(a, "material").SelectMany(m => Liste(m, "einsaetze"))];

    private static async Task<List<string>> Haltgruende(HttpClient c, JsonNode a) => [.. Liste(await Get(c, $"{A}/{T(a, "nummer")}"), "halte").Select(h => T(h, "grund")!)];

    /// <summary>100 kg, zwei Positionen aus derselben Stange (28,5 + 57 = 85,5 kg, frei 14,5). Rest 6000 mm = 59,1876 kg nimmt 44,6876 kg vom Einsatz. Nähme jemand danach eine der beiden Zuordnungen zurück, stünden Rest und freie Masse über den 100 kg.</summary>
    [DatenbankFact]
    public async Task Einsatz_bleibt_solange_ein_Rest_derselben_Charge_liegt_auch_aus_einer_anderen_Position()
    {
        using var admin = db.Client();
        using var av = Av();
        await Zugang(admin, "FU1-A", 100m);
        var a = await Achsen(av, 10);
        a = await Aendern(av, a, e => e["material"]!.AsArray().Add(JsonNode.Parse("""{"bezeichnung":"Rundstahl Gegenstück","artikel":"20000001","werkstoff":"1.0503","masse":"Ø 40 × 123","teileJeZuschnitt":1,"kgJeZuschnitt":5.7,"mengeJeTeil":0,"einheit":"STK","verschnittProzent":0}""")));
        await Scan(admin, a, "FU1-A");
        await Scan(admin, a, "FU1-A", menge: 10m);
        await Rest(admin, a, "FU1-A", 6000m);
        a = await Get(av, $"{A}/{T(a, "nummer")}");
        Assert.Equal(["28.5", "57", "59.1876"], Einsaetze(a).Select(e => Punkt($"{D(e, "masseKg"):0.####}")).Order(StringComparer.Ordinal));
        foreach (var e in Einsaetze(a).Where(e => T(e, "art") == "Einsatz"))
        {
            Assert.Contains("zuerst den Rest", T(await Zurueck(admin, T(e, "id"), "x", HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        }
    }

    /// <summary>Der zweite Arbeitsgang meldet zuerst, mit Mehrgrund: Auch dann muss feststehen, woraus die Stück sind.</summary>
    [DatenbankFact]
    public async Task Kein_Arbeitsgang_meldet_Stueck_ohne_Charge()
    {
        using var av = Av();
        using var werker = Werker();
        var a = await Achsen(av, 10);
        a = await Melden(werker, a, "0020", "Start");
        var antwort = await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a, "0020"), "id"), stand = I(Gang(a, "0020"), "version"), art = "Fertig", mehrgrund = "0010 vergessen", zeilen = new[] { Gut(10) } }, HttpStatusCode.Conflict);
        Assert.Contains("Welche Charge ist im Einsatz?", T(antwort, "detail"), StringComparison.Ordinal);
    }

    /// <summary>Falsche Charge nach den Stückmeldungen zurückgenommen und keine neue gescannt: Der Auftrag darf nicht ohne Herkunft abgeschlossen werden.</summary>
    [DatenbankFact]
    public async Task Abschliessen_braucht_wieder_eine_Charge_wenn_die_falsche_zurueckgenommen_ist()
    {
        using var admin = db.Client();
        using var av = Av();
        await Zugang(admin, "FU3-A", 100m);
        await Zugang(admin, "FU3-B", 100m);
        var a = await Achsen(av, 10);
        var falsch = T(await Scan(admin, a, "FU3-A"), "buchung");
        a = await Melden(admin, a, "0010", "Start");
        a = await Melden(admin, a, "0010", "Fertig", Gut(10));
        a = await Melden(admin, a, "0020", "Start");
        a = await Melden(admin, a, "0020", "Fertig", Gut(10));
        await Zurueck(admin, falsch, "falsch gescannt", verbraucht: 0);
        async Task<JsonNode> Abschliessen(HttpStatusCode erwartet) => await Post(av, $"{A}/{T(a, "nummer")}/abschliessen", new { version = I(await Get(av, $"{A}/{T(a, "nummer")}"), "version") }, erwartet);
        Assert.Contains("Rundstahl", T(await Abschliessen(HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Scan(admin, a, "FU3-B");
        await Abschliessen(HttpStatusCode.OK);
        Assert.Equal(["FU3-B 28.5"], (await Woraus(admin, T(a, "fertigungslos")!)).Select(Punkt));
    }

    /// <summary>10 Achsen gedreht, das Entgraten entfällt: Der letzte Arbeitsgang ist jetzt das Drehen, das Los hat 10 Stück.</summary>
    [DatenbankFact]
    public async Task Los_folgt_wenn_der_letzte_Arbeitsgang_entfaellt()
    {
        using var admin = db.Client();
        using var av = Av();
        await Zugang(admin, "FU4-A", 100m);
        var a = await Achsen(av, 10);
        await Scan(admin, a, "FU4-A");
        a = await Melden(admin, a, "0010", "Start");
        a = await Melden(admin, a, "0010", "Fertig", Gut(10));
        a = await Aendern(av, a, e => e["arbeitsgaenge"]![1]!["entfaellt"] = true);
        Assert.Equal("Fertig", T(a, "status"));
        Assert.Equal(10m, D(await Charge(admin, T(a, "fertigungslos")!), "menge"));
    }

    /// <summary>Die Charge wird gesperrt, der Server stirbt nach dem Buchen und vor dem Nachlesen: Der Nachholer setzt den Halt.</summary>
    [DatenbankFact]
    public async Task Nachholer_setzt_auch_den_Halt()
    {
        using var admin = db.Client();
        using var av = Av();
        await Zugang(admin, "FU5-A", 100m);
        var a = await Achsen(av, 10);
        await Scan(admin, a, "FU5-A");
        // Sperre ohne Ereignis und ein offener Abgleich: der Stand, den der Absturz hinterlässt.
        await db.AusfuehrenAsync("""update "{p}material".charge set status = 'Gesperrt', sperrgrund = 'Riss' where nummer = 'FU5-A'""");
        await db.AusfuehrenAsync($$"""update "{p}fertigung".fertigungsauftrag set abgleich_offen = true where nummer = '{{T(a, "nummer")}}'""");
        await db.Factory.Services.GetRequiredService<Losabgleichlauf>().NachholenAsync(CancellationToken.None);
        Assert.Equal(["Charge FU5-A ist gesperrt: Riss"], await Haltgruende(av, a));
    }

    /// <summary>Kunde stellt mitten im Auftrag auf einen Index um, den die Konstruktion gesperrt hat: Der Auftrag steht, auch mit neuer Karte.</summary>
    [DatenbankFact]
    public async Task Umstellung_auf_einen_gesperrten_Index_haelt_an()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = await Achsen(av, 10, Stahl(null, "S235JR"), "50000001");
        var artikel = T(Liste(await Get(admin, "/api/material/artikel?suche=50000001"), "zeilen").Single(x => T(x, "nummer") == "50000001"), "id");
        var m = $"/api/material/artikel/{artikel}";
        async Task Aktion(string aktion, string? grund = null, string index = "X")
        {
            var stamm = await Get(admin, m);
            await Post(admin, $"{m}/indizes/{T(Liste(stamm, "indizes").Single(i => T(i, "index") == index), "id")}/{aktion}", new { version = I(stamm, "version"), grund });
            await Zustellen();
        }
        await Post(admin, m + "/indizes", new { version = I(await Get(admin, m), "version"), index = "X", aenderungsgrund = "Probe" });
        await Aktion("freigeben");
        await Aktion("aktuell", index: "B");
        await Aktion("sperren", "Maßfehler");
        await db.AusfuehrenAsync($$"""update "{p}fertigung".fertigungsauftrag set wunsch = '{"artikel":"50000001","index":"X","storno":false}' where nummer = '{{T(a, "nummer")}}'""");
        await Post(av, $"{A}/{T(a, "nummer")}/kundenaenderung", new { version = I(await Get(av, $"{A}/{T(a, "nummer")}"), "version"), uebernehmen = true });
        Assert.Contains("Zeichnungsindex X ist gesperrt.", await Haltgruende(av, a));
        await Post(av, $"{A}/{T(a, "nummer")}/karten", new { version = I(await Get(av, $"{A}/{T(a, "nummer")}"), "version"), behaelter = 1 });
        Assert.Equal(["Zeichnungsindex X ist gesperrt."], await Haltgruende(av, a));
    }

    /// <summary>Los aus Neuware steckt schon in einem Auftrag, der nur Neuware nimmt; dann bekommt das Los Material mit 20 % Regenerat. Der Folgeauftrag steht, bis die Zuordnung dort zurückgenommen ist.</summary>
    [DatenbankFact]
    public async Task Regenerat_das_spaeter_ins_Los_kommt_haelt_den_Folgeauftrag_an()
    {
        using var admin = db.Client();
        using var av = Av();
        await Zugang(admin, "FU8-A", 100m);
        await Zugang(admin, "FU8-R", 100m);
        await db.AusfuehrenAsync("""update "{p}material".charge set rezyklat_anteil_prozent = 20, rezyklat_eingabe = 20 where nummer = 'FU8-R'""");
        var teil = await Achsen(av, 10);
        await Scan(admin, teil, "FU8-A");
        teil = await Melden(admin, teil, "0010", "Start");
        teil = await Melden(admin, teil, "0010", "Fertig", Gut(10));
        teil = await Melden(admin, teil, "0020", "Start");
        teil = await Melden(admin, teil, "0020", "Fertig", Gut(10));
        var gruppe = await Achsen(av, 5, new { bezeichnung = "Achse", artikel = "50000002", werkstoff = "1.0503", masse = "", teileJeZuschnitt = 1, kgJeZuschnitt = 1.05m, mengeJeTeil = 0m, einheit = "STK", verschnittProzent = 0m }, "50000001");
        await db.AusfuehrenAsync($$"""update "{p}fertigung".fertigungsauftrag set forderungen = '[{"art":"Rezyklat","wert":"Gesperrt","text":"nur Neuware"}]' where nummer = '{{T(gruppe, "nummer")}}'""");
        await Scan(admin, gruppe, T(teil, "fertigungslos")!);
        Assert.Empty(await Haltgruende(av, gruppe));
        // Das Teil selbst darf Regenerat enthalten, erst die Baugruppe nicht.
        await db.AusfuehrenAsync("""update "{p}material".artikel set rezyklat = 'Rezyklat' where nummer = '50000002'""");
        try
        {
            await Scan(admin, teil, "FU8-R", 5m, "Zuschnitte vertauscht");
        }
        finally
        {
            await db.AusfuehrenAsync("""update "{p}material".artikel set rezyklat = 'Neuware' where nummer = '50000002'""");
        }
        Assert.Contains("nur Neuware erlaubt", Assert.Single(await Haltgruende(av, gruppe)), StringComparison.Ordinal);
    }

    /// <summary>Material ohne Chargenpflicht wird ohne Aufkleber zugeordnet. Ist es Regenerat, darf es trotzdem nicht in ein Teil aus Neuware.</summary>
    [DatenbankFact]
    public async Task Regenerat_ohne_Charge_kommt_nicht_in_ein_Teil_aus_Neuware()
    {
        using var av = Av();
        using var werker = Werker();
        var a = await Achsen(av, 10, new { bezeichnung = "Blech", artikel = "20000004", werkstoff = "1.0038", masse = "", mengeJeTeil = 1m, einheit = "KG", verschnittProzent = 0m });
        var id = T(Liste(a, "material").Single(), "id");
        foreach (var art in new[] { "Rezyklat", "Mahlgut" })
        {
            await db.AusfuehrenAsync($$"""update "{p}material".artikel set rezyklat = '{{art}}' where nummer = '20000004'""");
            try
            {
                Assert.Contains("Blech ist Regenerat", T(await Scan(werker, a, null, material: id, erwartet: HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
            }
            finally
            {
                await db.AusfuehrenAsync("""update "{p}material".artikel set rezyklat = 'Neuware' where nummer = '20000004'""");
            }
        }
        Assert.Equal("false", T(await Scan(werker, a, null, material: id), "schongebucht"));
    }

    /// <summary>
    /// 50 kg: A nimmt 28,5 kg, B 19,95 kg, frei sind 1,55 kg. A legt 8,8781 kg zurück; davon gehen 7,3281 kg von seinem Einsatz ab, frei ist nichts mehr. Gibt B alles zurück, sind genau dessen 19,95 kg frei: sieben Zuschnitte, kein achter.
    /// </summary>
    [DatenbankFact]
    public async Task Was_ein_Rest_vom_Einsatz_abzieht_ist_nicht_doppelt_weg()
    {
        using var admin = db.Client();
        using var av = Av();
        await Zugang(admin, "FMA-A", 50m);
        var (a, b) = (await Achsen(av, 10), await Achsen(av, 7));
        await Scan(admin, a, "FMA-A");
        var zuordnung = T(await Scan(admin, b, "FMA-A"), "buchung");
        await Rest(admin, a, "FMA-A", 900m);
        await Zurueck(admin, zuordnung);
        Assert.Equal([$"{T(a, "nummer")} FMA-A 21.1719"], (await Wohin(av, "FMA-A")).Select(Punkt));
        await Scan(admin, b, "FMA-A", 8m, erwartet: HttpStatusCode.BadRequest);
        await Scan(admin, b, "FMA-A", 7m);
    }

    /// <summary>Einführung: Noch klebt kein Aufkleber. Mit der Frist aus OCO1 wird ohne Charge gemeldet und abgeschlossen, sichtbar vermerkt; ohne Frist nicht.</summary>
    [DatenbankFact]
    public async Task Uebergang_laesst_befristet_ohne_Charge_melden_und_vermerkt_es()
    {
        using var av = Av();
        using var werker = Werker();
        async Task Frist(int? tage, HttpStatusCode erwartet = HttpStatusCode.OK)
        {
            var e = await Get(av, $"{F}/einstellung");
            await Put(av, $"{F}/einstellung", new { version = I(e, "version"), nurFertig = Array.Empty<string>(), mitPerson = Array.Empty<string>(), ohneChargeBis = tage is { } t ? DateTime.Today.AddDays(t).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : null }, erwartet);
        }
        var a = await Achsen(av, 10);
        var streng = await Achsen(av, 10);
        a = await Melden(werker, a, "0010", "Start");
        try
        {
            await Frist(-1, HttpStatusCode.BadRequest);
            await Frist(181, HttpStatusCode.BadRequest);
            await Frist(28);
            Assert.Contains("auch ohne", T(await Get(werker, $"{A}/{T(a, "nummer")}"), "materialhinweis"), StringComparison.Ordinal);
            a = await Melden(werker, a, "0010", "Teilmenge", Gut(4));
        }
        finally
        {
            await Frist(null);
        }
        // Begonnen ist begonnen: Die restlichen Stück gehen auch nach der Frist.
        a = await Melden(werker, a, "0010", "Fertig", Gut(6));
        a = await Melden(werker, a, "0020", "Start");
        a = await Melden(werker, a, "0020", "Fertig", Gut(10));
        Assert.Contains("ohne Charge gemeldet", T(a, "materialhinweis"), StringComparison.Ordinal);
        streng = await Melden(werker, streng, "0010", "Start");
        var nein = await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(streng, "0010"), "id"), stand = I(Gang(streng, "0010"), "version"), art = "Teilmenge", zeilen = new[] { Gut(1) } }, HttpStatusCode.Conflict);
        Assert.Contains("OCO1", T(nein, "detail"), StringComparison.Ordinal);
    }

    /// <summary>Material aus einem abgebrochenen Auftrag: Das Gerät nennt ihn, statt eine Überbuchung zu verlangen.</summary>
    [DatenbankFact]
    public async Task Aufgebrauchte_Charge_nennt_den_abgebrochenen_Auftrag_der_sie_noch_haelt()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FU7-A", 28.5m);
        var a = await Achsen(av, 10);
        await Scan(werker, a, "FU7-A");
        await Post(av, $"{A}/{T(a, "nummer")}/abbrechen", new { version = I(await Get(av, $"{A}/{T(a, "nummer")}"), "version"), grund = "gedeckt" });
        var neu = await Achsen(av, 10);
        Assert.Contains($"abgebrochenen Auftrag {T(a, "nummer")}", T((await Scan(werker, neu, "FU7-A", erwartet: HttpStatusCode.BadRequest))["errors"], "menge"), StringComparison.Ordinal);
    }

    /// <summary>Charge gesperrt, 3 Stück in Klärung: Gut werden sie erst nach der Freigabe, Ausschuss sofort. Auch eine Korrektur nach oben geht nicht.</summary>
    [DatenbankFact]
    public async Task Im_Halt_wird_ueber_Klaerung_und_Korrektur_nichts_gut()
    {
        using var admin = db.Client();
        using var av = Av();
        await Zugang(admin, "FU9-A", 100m);
        var a = await Achsen(av, 10);
        await Scan(admin, a, "FU9-A");
        a = await Melden(admin, a, "0010", "Start");
        var grund = T((await Get(admin, $"{F}/gruende")).AsArray().First(g => T(g, "art") == "Klaerung"), "schluessel");
        a = await Melden(admin, a, "0010", "Teilmenge", Gut(4), new { topf = "Klaerung", menge = 3, grund });
        await Status(admin, "FU9-A", "Gesperrt", "Riss");
        await Zustellen();
        var gang = T(Gang(a, "0010"), "id");
        Assert.Contains("angehalten", T(await Post(admin, $"{F}/arbeitsgaenge/{gang}/klaerung", new { schluessel = Guid.NewGuid(), topf = "Gut", menge = 3 }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        var meldung = T((await Get(admin, $"{A}/{T(a, "nummer")}/meldungen"))[0], "id");
        await Post(admin, $"{F}/rueckmeldungen/{meldung}/storno", new { schluessel = Guid.NewGuid(), grund = "vertippt", zeilen = new[] { Gut(7) } }, HttpStatusCode.Conflict);
        await Post(admin, $"{F}/rueckmeldungen/{meldung}/storno", new { schluessel = Guid.NewGuid(), grund = "vertippt", zeilen = new[] { Gut(2) } });
    }

    // ---- Zufallsfolgen gegen eine eigene, einfache Nachrechnung ----

    private sealed record Probe(string Id, string Auftrag, string Charge, decimal Einsatz, decimal Abzug, string? Rest);

    /// <summary>
    /// Zuordnen, Rest zurücklegen (auch Rest vom Rest), zurücknehmen und tauschen, Gutes und Ausschuss melden, abbrechen und den Rest neu anlegen: in zufälliger, aber fester Reihenfolge an drei und mehr Aufträgen aus zwei Chargen. Die Nachrechnung kennt nur fünf Sätze:
    /// frei = Masse − eingesetzt − als Rest abgetrennt; ein Rest kommt zuerst aus dem Freien, dann vom Einsatz; wovon noch etwas abhängt, das bleibt; was in gemeldeten Stück steckt, bleibt beim Zurücknehmen zugeordnet; ein Abbruch ändert an der Herkunft nichts.
    /// Nach jedem Schritt stimmen Antwort und Verfolgung in beide Richtungen, und aus keiner Charge kommt mehr, als sie wog.
    /// </summary>
    /// <param name="startwert">Gewählt, weil die Folge alles davon wirklich tut; der Schluss prüft es.</param>
    /// <param name="nebenRest">Die Folge gibt auch eine Charge zurück, von der ein anderer Auftrag einen Rest zu Lasten seines Einsatzes weggelegt hat.</param>
    [DatenbankTheory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public async Task Zufallsfolge_haelt_Masse_und_Herkunft(int startwert, bool nebenRest)
    {
        const decimal Zuschnitt = 2.85m;
        // Ø 40 × 300, 900, 2100 mm bei 7,85 g/cm³: 0,00986460 kg je mm.
        (decimal Laenge, decimal Kg)[] laengen = [(300m, 2.9594m), (900m, 8.8781m), (2100m, 20.7157m)];
#pragma warning disable CA5394 // Feste Folge, kein Geheimnis.
        var zufall = new Random(startwert);
        int Wuerfel(int bis) => zufall.Next(bis);
#pragma warning restore CA5394
        using var admin = db.Client();
        using var av = Av();
        Dictionary<string, (decimal Masse, string? Von, decimal Laenge)> chargen = new() { [$"ZF{startwert}-A"] = (50m, null, 6000m), [$"ZF{startwert}-B"] = (35m, null, 6000m) };
        foreach (var (nummer, c) in chargen)
        {
            await Zugang(admin, nummer, c.Masse);
        }
        var ausschuss = T((await Get(admin, $"{F}/gruende")).AsArray().First(g => T(g, "art") == "Ausschuss"), "schluessel");
        Dictionary<string, (int Menge, int Stueck, bool Ab)> stand = [];
        List<JsonNode> auftraege = [await Achsen(av, 20), await Achsen(av, 20), await Achsen(av, 20)];
        var fuehler = await Achsen(av, 200);
        List<Probe> gebucht = [];
        List<string> folge = [];
        decimal Netto(string auftrag, string charge) => gebucht.Where(b => b.Auftrag == auftrag && b.Charge == charge).Sum(b => b.Einsatz - b.Abzug);
        decimal Frei(string charge) => chargen[charge].Masse - gebucht.Where(b => b.Charge == charge).Sum(b => b.Rest is null ? b.Einsatz : chargen[b.Rest].Masse - b.Abzug);
        IEnumerable<string> Samt(string charge) => chargen.Where(c => c.Value.Von == charge).SelectMany(c => Samt(c.Key)).Prepend(charge);
        static string Zeile(string text, decimal kg) => $"{text} {Math.Round(kg, 2, MidpointRounding.AwayFromZero):0.00}";
        var (erlaubt, abgelehnt, lose, getauscht, abgebrochen, freigegeben) = (0, 0, 0, 0, 0, 0);
        foreach (var neu in auftraege)
        {
            stand[T(neu, "nummer")!] = (20, 0, false);
        }

        for (var schritt = 0; schritt < 70; schritt++)
        {
            var a = auftraege[Wuerfel(auftraege.Count)];
            var nummer = T(a, "nummer")!;
            var (geplant, stueckDa, ab) = stand[nummer];
            var charge = chargen.Keys.ElementAt(Wuerfel(chargen.Count));
            var was = Wuerfel(16);
            bool gut;
            if (was < 4)
            {
                var stueck = 1 + Wuerfel(7);
                gut = !ab && stueck * Zuschnitt <= Frei(charge) + 0.001m;
                folge.Add($"{nummer}: {stueck} Zuschnitte aus {charge}, frei {Frei(charge)}");
                var antwort = await Scan(admin, a, charge, stueck, erwartet: gut ? HttpStatusCode.OK : ab ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest);
                if (gut)
                {
                    gebucht.Add(new(T(antwort, "buchung")!, nummer, charge, stueck * Zuschnitt, 0m, null));
                }
            }
            else if (was < 7)
            {
                var (laenge, kg) = laengen[Wuerfel(3)];
                if (gebucht.Count > 0 && Wuerfel(2) == 0)
                {
                    // Jeder zweite Rest kommt von einer Charge, die in diesem Auftrag wirklich steckt.
                    var woher = gebucht[Wuerfel(gebucht.Count)];
                    (nummer, charge, a) = (woher.Auftrag, woher.Charge, auftraege.Single(x => T(x, "nummer") == woher.Auftrag));
                }
                if (laenge > chargen[charge].Laenge)
                {
                    continue;
                }
                var abzug = Math.Max(0m, kg - Math.Max(0m, Frei(charge)));
                gut = Netto(nummer, charge) > 0.001m && abzug <= Netto(nummer, charge) + 0.001m;
                folge.Add($"{nummer}: Rest {laenge} mm von {charge}, frei {Frei(charge)}, eingesetzt {Netto(nummer, charge)}");
                var antwort = await Rest(admin, a, charge, laenge, gut ? HttpStatusCode.OK : HttpStatusCode.BadRequest);
                if (gut)
                {
                    var id = T(antwort, "buchung")!;
                    var rest = T(Einsaetze(await Get(av, $"{A}/{nummer}")).Single(e => T(e, "id") == id), "restcharge")!;
                    chargen[rest] = (kg, charge, laenge);
                    gebucht.Add(new(id, nummer, charge, 0m, abzug, rest));
                }
            }
            else if (was < 10 && gebucht.Count > 0)
            {
                // Jede zweite Rücknahme trifft eine Zuordnung, aus der schon gemeldet sein kann: der Tausch mitten im Los.
                var reif = gebucht.FindAll(x => x.Rest is null && stand[x.Auftrag].Stueck > 0 && !gebucht.Exists(y => y.Auftrag == x.Auftrag && y.Charge == x.Charge && y.Rest is not null));
                // Jede vierte gibt eine Charge zurück, von der ein anderer Auftrag einen Rest zu Lasten seines Einsatzes weggelegt hat.
                var geteilt = gebucht.FindAll(x => x.Rest is null && gebucht.Exists(y => y.Charge == x.Charge && y.Abzug > 0.001m && y.Auftrag != x.Auftrag));
                var auswahl = Wuerfel(4) switch { 0 or 1 when reif.Count > 0 => reif, 2 when geteilt.Count > 0 => geteilt, _ => gebucht };
                var b = auswahl[Wuerfel(auswahl.Count)];
                var gemeldet = stand[b.Auftrag].Stueck;
                var daraus = Wuerfel(2) == 0 ? gemeldet : Wuerfel(gemeldet + 1);
                // Was die anderen Zuordnungen derselben Charge nicht tragen, bleibt an dieser hängen.
                var bleibt = b.Rest is not null ? 0m : Math.Max(0m, (daraus * Zuschnitt) - gebucht.Where(x => x != b && x.Auftrag == b.Auftrag && x.Charge == b.Charge).Sum(x => x.Einsatz));
                var haengt = b.Rest is { } rest ? gebucht.Exists(x => x.Charge == rest) : gebucht.Exists(x => x.Auftrag == b.Auftrag && x.Charge == b.Charge && x.Rest is not null);
                gut = !haengt && (b.Rest is not null || bleibt < b.Einsatz - 0.001m);
                folge.Add($"{b.Auftrag}: zurück {(b.Rest is null ? $"{b.Einsatz} kg" : $"Rest {b.Rest}")} von {b.Charge}, {daraus} von {gemeldet} Stück daraus");
                await Zurueck(admin, b.Id, "Probe", gut ? HttpStatusCode.OK : haengt ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest, daraus);
                if (gut)
                {
                    gebucht.Remove(b);
                    freigegeben += geteilt.Contains(b) ? 1 : 0;
                    if (b.Rest is { } weg)
                    {
                        chargen.Remove(weg);
                    }
                    if (bleibt > 0m)
                    {
                        var neu = Einsaetze(await Get(av, $"{A}/{b.Auftrag}")).Single(e => !gebucht.Exists(x => x.Id == T(e, "id")) && T(e, "charge") == b.Charge);
                        gebucht.Add(new(T(neu, "id")!, b.Auftrag, b.Charge, bleibt, 0m, null));
                        getauscht++;
                    }
                }
            }
            else if (was < 15)
            {
                a = await Get(av, $"{A}/{nummer}");
                var n = Math.Min(1 + Wuerfel(3), geplant - stueckDa);
                if (n == 0)
                {
                    continue;
                }
                var schlecht = Wuerfel(3) == 0;
                gut = !ab && gebucht.Exists(b => b.Auftrag == nummer && Netto(nummer, b.Charge) > 0.001m);
                if (T(Gang(a, "0010"), "status") == "Offen" && !ab)
                {
                    a = await Melden(admin, a, "0010", "Start");
                }
                var (einsatz, zurueck) = (gebucht.Where(b => b.Auftrag == nummer).Sum(b => b.Einsatz), gebucht.Where(b => b.Auftrag == nummer).Sum(b => b.Abzug));
                var noetig = (stueckDa + n) * Zuschnitt;
                var knapp = gut && (einsatz + 0.001m < noetig || ((einsatz - zurueck) * 1.2m) + 0.001m < noetig);
                folge.Add($"{nummer}: {n} Stück {(schlecht ? "Ausschuss" : "gut")} gemeldet{(knapp ? ", Material fehlt" : "")}");
                async Task Melde(string? grund, HttpStatusCode erwartet) => await Post(admin, $"{F}/rueckmeldungen", new
                {
                    schluessel = Guid.NewGuid(),
                    arbeitsgang = T(Gang(a, "0010"), "id"),
                    stand = I(Gang(a, "0010"), "version"),
                    art = "Teilmenge",
                    materialgrund = grund,
                    zeilen = new[] { schlecht ? new { topf = "Ausschuss", menge = n, grund = ausschuss } : Gut(n) },
                }, erwartet);
                if (knapp)
                {
                    await Melde(null, HttpStatusCode.BadRequest);
                }
                await Melde("ohne Aufkleber", gut ? HttpStatusCode.OK : HttpStatusCode.Conflict);
                stand[nummer] = (geplant, gut ? stueckDa + n : stueckDa, ab);
            }
            else
            {
                gut = !ab;
                folge.Add($"{nummer}: abgebrochen nach {stueckDa} Stück");
                a = await Get(av, $"{A}/{nummer}");
                if (T(Gang(a, "0010"), "status") == "Laeuft" && gut)
                {
                    await Post(admin, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a, "0010"), "id"), stand = I(Gang(a, "0010"), "version"), art = "Unterbrechung", grund = "U_PAUSE" });
                    a = await Get(av, $"{A}/{nummer}");
                }
                await Post(av, $"{A}/{nummer}/abbrechen", new { version = I(a, "version"), grund = "Probe" }, gut ? HttpStatusCode.OK : HttpStatusCode.Conflict);
                stand[nummer] = (geplant, stueckDa, true);
                if (gut && geplant > stueckDa)
                {
                    var neu = await Achsen(av, geplant - stueckDa);
                    auftraege.Add(neu);
                    stand[T(neu, "nummer")!] = (geplant - stueckDa, 0, false);
                    abgebrochen++;
                }
            }
            (erlaubt, abgelehnt) = gut ? (erlaubt + 1, abgelehnt) : (erlaubt, abgelehnt + 1);

            var weg2 = string.Join("\n", folge);
            Assert.True(stand[nummer].Stueck == I(await Get(av, $"{A}/{nummer}"), "schonGemeldet"), $"{weg2}\n{nummer}: Ausschuss zählt wie Gutes als gefertigt, erwartet {stand[nummer].Stueck}");
            foreach (var c in chargen.Where(x => x.Value.Von is null).Select(x => x.Key).Append(charge).Where(chargen.ContainsKey).Distinct())
            {
                // Ein eigener Auftrag greift nach viel zu viel: Die Ablehnung nennt, was frei ist.
                var text = (await Scan(admin, fuehler, c, 99m, erwartet: HttpStatusCode.BadRequest))["errors"]!["grund"]![0]!.ToString();
                var frei = decimal.Parse(Regex.Match(text, @"noch ([\d.,]+) kg frei").Groups[1].Value, CultureInfo.GetCultureInfo("de-DE"));
                Assert.True(Math.Abs(frei - Math.Max(0m, Frei(c))) < 0.006m, $"{weg2}\n{c}: frei {frei}, erwartet {Frei(c)}");
            }
            foreach (var wurzel in chargen.Where(c => c.Value.Von is null).Select(c => c.Key))
            {
                var soll = Samt(wurzel).SelectMany(c => auftraege.Select(x => T(x, "nummer")!).Where(n => Netto(n, c) > 0.001m).Select(n => Zeile($"{n} {c}", Netto(n, c)))).Order(StringComparer.Ordinal).ToList();
                var zeilen = Liste(await Get(admin, $"{F}/chargen/{wurzel}/verfolgung"), "auftraege");
                var ist = zeilen.Select(z => Zeile($"{T(z, "nummer")} {T(z, "charge")}", D(z, "masseKg")!.Value)).Order(StringComparer.Ordinal).ToList();
                Assert.True(soll.SequenceEqual(ist), $"{weg2}\nWohin {wurzel}\nsoll {string.Join("; ", soll)}\nist {string.Join("; ", ist)}");
                Assert.True(zeilen.Sum(z => D(z, "masseKg")) <= chargen[wurzel].Masse + 0.01m, $"{weg2}\naus {wurzel} kommt mehr, als sie wog");
            }
            if (T(await Get(av, $"{A}/{nummer}"), "fertigungslos") is { } los && await GibtEs(admin, los))
            {
                lose++;
                var soll = chargen.Keys.Where(c => Netto(nummer, c) > 0.001m).Select(c => Zeile(c, Netto(nummer, c))).Order(StringComparer.Ordinal).ToList();
                var ist = Liste(await Charge(admin, los), "eltern").Select(e => Zeile(T(e["charge"], "nummer")!, D(e, "masseKg")!.Value)).Order(StringComparer.Ordinal).ToList();
                Assert.True(soll.SequenceEqual(ist), $"{weg2}\nWoraus {nummer}\nsoll {string.Join("; ", soll)}\nist {string.Join("; ", ist)}");
            }
        }
        Assert.All([erlaubt, abgelehnt, lose, getauscht, abgebrochen, nebenRest ? freigegeben : 1], z => Assert.True(z > 0, $"{erlaubt} gebucht, {abgelehnt} abgelehnt, {lose} Lose verglichen, {getauscht} getauscht, {abgebrochen} abgebrochen, {freigegeben} neben einem Rest zurückgegeben: Die Folge prüft zu wenig."));
    }
}
