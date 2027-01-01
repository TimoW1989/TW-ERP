using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Funde der Testrunde in VA05 und VA01: Suche, mehrere Termine, zweite Teilbestellung zum selben Angebot, Mengenhinweis.</summary>
public sealed partial class AuftragDatenbankTests
{
    private static async Task<List<string>> Finde(HttpClient c, string suche) => [.. Liste(await Get(c, $"{A}?suche={Uri.EscapeDataString(suche)}"), "zeilen").Select(z => T(z, "nummer")!)];

    private static object Frei(string bezeichnung, string? sachnummer = null, string? zeichnung = null, DateOnly? wunsch = null) => new
    {
        art = "Frei",
        bezeichnung,
        kundenSachnummer = sachnummer,
        zeichnungsnummer = zeichnung,
        menge = 5,
        einheit = "STK",
        vonHand = true,
        preis = 100m,
        preisgrund = "Telefonat",
        wunschtermin = wunsch is { } w ? Tag(w) : null,
    };

    [DatenbankFact]
    public async Task Suche_findet_Teil_Sachnummer_Besteller_und_Bestellnummer_in_jeder_Schreibweise()
    {
        using var vertrieb = await Vertrieb();
        var a = await Post(vertrieb, A, new { partner = "100001", bestellnummer = "BX-2027-002", besteller = "Wilhelmine Zausel", positionen = new[] { Frei("Umlenkrolle vernickelt", "KS-778.41", "ZQ-4711-20") } }, HttpStatusCode.Created);
        var nummer = T(a, "nummer")!;
        foreach (var suche in new[] { "ZQ-4711-20", "zq471120", "Umlenkrolle", "KS-778.41", "ks77841", "Zausel", "BX-2027-002", "BX2027002", "bx 2027/002", "BX/2027/002", "Umlenkrolle Zausel BX2027002" })
        {
            Assert.True((await Finde(vertrieb, suche)).Contains(nummer), $"„{suche}“ findet den Auftrag nicht");
        }
        Assert.Empty(await Finde(vertrieb, "Umlenkrolle gibtesnicht"));

        // Artikel aus dem Angebot, mit Nummer.
        var angebot = await Angenommen("SU-55", 50, "4500-77");
        var b = await Post(vertrieb, A, new { angebot }, HttpStatusCode.Created);
        Assert.Contains(T(b, "nummer"), await Finde(vertrieb, T(Position(b), "artikel")!));
        Assert.Contains(T(b, "nummer"), await Finde(vertrieb, "su55"));

        // Wer keine Ansprechpartner sieht, erfährt auch über die Suche nichts von ihnen; das Teil findet er.
        using var ohne = db.Factory.Als(Systemrollen.NurLesen);
        Assert.Empty(await Finde(ohne, "Zausel"));
        Assert.Equal([nummer], await Finde(ohne, "Umlenkrolle"));

        // Ein anderer Mandant sieht nichts davon.
        await db.MandantAnlegenAsync("907");
        using var fremd = db.Client("907");
        Assert.Empty(await Finde(fremd, "Umlenkrolle"));
    }

    /// <summary>Gemessen an gelesenen Seiten, nicht an der Uhr: Mit Index liest eine gezielte Suche unter 20.000 Aufträgen nur einen Bruchteil der Tabelle.</summary>
    [DatenbankFact]
    public async Task Suche_liest_auch_bei_vielen_Auftraegen_nur_wenig()
    {
        using var vertrieb = await Vertrieb();
        var a = await Post(vertrieb, A, new { partner = "100001", bestellnummer = "MASSE-1", besteller = "Ottokar Selten", positionen = new[] { Frei("Seltenes Prüfteil", "KSM-1", "ZMASSE-1") } }, HttpStatusCode.Created);
        await db.AusfuehrenAsync($$"""
            do $$
            declare kopf text; pos text;
            begin
              select string_agg(quote_ident(column_name), ',') into kopf from information_schema.columns where table_schema = '{p}auftrag' and table_name = 'auftrag' and is_generated = 'NEVER' and column_name not in ('id', 'nummer', 'bestellnummer', 'bestellschluessel', 'besteller', 'angebot');
              select string_agg(quote_ident(column_name), ',') into pos from information_schema.columns where table_schema = '{p}auftrag' and table_name = 'position' and is_generated = 'NEVER' and column_name not in ('id', 'auftrag_id', 'bezeichnung', 'zeichnungsnummer', 'kunden_sachnummer');
              execute 'insert into {p}auftrag.auftrag (id, nummer, bestellnummer, bestellschluessel, besteller, ' || kopf || ') select md5(''k'' || g)::uuid, (8000000 + g)::text, ''L-'' || g, ''L'' || g, ''Person '' || g, ' || kopf
                || ' from {p}auftrag.auftrag, generate_series(1, 20000) g where nummer = ''{{T(a, "nummer")}}''';
              execute 'insert into {p}auftrag.position (id, auftrag_id, bezeichnung, zeichnungsnummer, kunden_sachnummer, ' || pos || ') select md5(''p'' || g)::uuid, md5(''k'' || g)::uuid, ''Lagerbuchse '' || g, ''LZ-'' || g, ''LK-'' || g, ' || pos
                || ' from {p}auftrag.position p, generate_series(1, 20000) g where p.auftrag_id = (select id from {p}auftrag.auftrag where nummer = ''{{T(a, "nummer")}}'')';
            end $$;
            """);
        await db.AusfuehrenAsync("vacuum analyze {p}auftrag.auftrag");
        await db.AusfuehrenAsync("vacuum analyze {p}auftrag.position");
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from pg_indexes where schemaname = '{p}auftrag' and indexname = 'ix_auftrag_suche'"));
        try
        {
            foreach (var suche in new[] { "ZMASSE-1", "Seltenes", "KSM-1", "Ottokar", "MASSE1", "Selltenes" })
            {
                Task Anfrage(HttpClient c) => Finde(c, suche);
                Assert.Equal(T(a, "nummer"), Assert.Single(await Finde(vertrieb, suche)));
                var aufwand = await Abfragemesser.MessenAsync(db, vertrieb, Anfrage);
                Assert.All(aufwand.Plaene.Where(p => p.Sql.Contains("LIKE", StringComparison.Ordinal) || p.Sql.Contains("<%", StringComparison.Ordinal)), p =>
                {
                    Assert.DoesNotContain("Seq Scan | position", p.Plan, StringComparison.Ordinal);
                    Assert.True(p.Angefasst < 2_000, $"{suche}: {p.Angefasst} Zeilen angefasst\n{p.Plan}");
                });
            }
        }
        finally
        {
            await db.AusfuehrenAsync("delete from {p}auftrag.auftrag where nummer >= '8000000' and length(nummer) = 7; analyze {p}auftrag.auftrag; analyze {p}auftrag.position;");
        }
    }

    /// <summary>Mehrzahl und Tippfehler finden ähnlich Geschriebenes, aber nur, wenn es das Wort nirgends gibt. Nummern sind nie ähnlich.</summary>
    [DatenbankFact]
    public async Task Suche_verzeiht_Mehrzahl_und_Tippfehler_und_sagt_es()
    {
        using var vertrieb = await Vertrieb();
        var a = await Post(vertrieb, A, new { partner = "100001", bestellnummer = "AE-1", eingang = Tag(Heute.AddDays(-3)), bestelldatum = Tag(Heute.AddDays(-3)), positionen = new[] { Frei("Sensorgehäuse links", null, "8811-77") } }, HttpStatusCode.Created);
        async Task<(bool Aehnlich, bool Dabei, int Treffer)> Finden(string suche, string mehr = "")
        {
            var l = await Get(vertrieb, $"{A}?suche={Uri.EscapeDataString(suche)}{mehr}");
            return (l["aehnlich"]!.GetValue<bool>(), Liste(l, "zeilen").Any(z => T(z, "nummer") == T(a, "nummer")), I(l, "treffer"));
        }
        Assert.Equal((false, true, 1), await Finden("Sensorgehäuse"));
        Assert.Equal((true, true, 1), await Finden("Sensorgehäusen"));
        Assert.Equal((true, true, 1), await Finden("Sensrgehäuse"));
        Assert.Equal((false, false, 0), await Finden("Riemenscheibe"));
        // Ohne Trennzeichen dieselbe Zeichnung; eine Ziffer anders ist ein anderes Teil.
        Assert.Equal((false, true, 1), await Finden("881177"));
        Assert.Equal((false, false, 0), await Finden("8811-78"));
        // Der Filter verbirgt den genauen Treffer: kein Anlass, etwas Ähnliches anzubieten.
        Assert.Equal((false, false, 0), await Finden("Sensorgehäuse", "&status=Bestaetigt"));
        // Zeitraum: Eingang vor drei Tagen, beide Grenzen zählen mit.
        Assert.True((await Finden("Sensorgehäuse", $"&von={Tag(Heute.AddDays(-3))}&bis={Tag(Heute.AddDays(-3))}")).Dabei);
        Assert.Equal((false, false), ((await Finden("Sensorgehäuse", $"&von={Tag(Heute.AddDays(-2))}")).Dabei, (await Finden("Sensorgehäuse", $"&bis={Tag(Heute.AddDays(-4))}")).Dabei));
    }

    /// <summary>Kopffeld: Was keine Nummer ist, sucht in Aufträgen und Angeboten; jeder sieht nur, was er öffnen darf.</summary>
    [DatenbankFact]
    public async Task Kopffeld_findet_Auftraege_und_Angebote_nach_Bestellung_Zeichnung_und_Bezeichnung()
    {
        using var vertrieb = await Vertrieb();
        var angebot = await Angenommen("KF-4711-33", 100, "KF-B-900");
        var a = await Post(vertrieb, A, new { angebot }, HttpStatusCode.Created);
        async Task<List<string>> Suche(HttpClient c, string text) => [.. ((System.Text.Json.Nodes.JsonArray)await Get(c, $"/api/system/nummern?nummer={Uri.EscapeDataString(text)}")).Select(t => T(t, "transaktion")!)];
        Assert.Equal([$"VA02 {T(a, "nummer")}"], await Suche(vertrieb, "KF-B-900"));
        Assert.Equal([$"VA02 {T(a, "nummer")}", $"VA22 {angebot}"], (await Suche(vertrieb, "KF471133")).Order());
        Assert.Equal([$"VA02 {T(a, "nummer")}"], await Suche(vertrieb, T(a, "nummer")!));
        // Auch der Fertigungsauftrag zum Teil gehört dazu. Jede Belegart nennt höchstens ihre fünf neuesten, damit keine die anderen verdrängt.
        var jeArt = (await Suche(vertrieb, "Distanzbuchse")).GroupBy(t => t.Split(' ')[0]).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(["CO03", "VA02", "VA22"], jeArt.Keys.Order());
        Assert.All(jeArt.Values, n => Assert.InRange(n, 1, 5));
        using var niemand = db.Factory.Als(Systemrollen.Werker);
        Assert.Empty(await Suche(niemand, "KF471133"));
        Assert.Empty(await Suche(vertrieb, "KF-gibt-es-nicht"));
    }

    [DatenbankFact]
    public async Task Mehrere_Termine_stehen_als_Spanne_mit_ihren_Positionen_in_der_Liste()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var (frueh, spaet) = (Heute.AddDays(60), Heute.AddDays(74));
        var a = await Post(vertrieb, A, new { partner = "100001", bestellnummer = "ZWEI-TERMINE", positionen = new[] { Frei("Buchse Eins", wunsch: frueh), Frei("Buchse Zwei", wunsch: spaet), Frei("Buchse Drei", wunsch: spaet) } }, HttpStatusCode.Created);
        async Task<JsonNode> Zeile(HttpClient c) => Liste(await Get(c, $"{A}?suche={T(a, "nummer")}"), "zeilen").Single();
        var z = await Zeile(vertrieb);
        Assert.Equal((Tag(frueh), Tag(spaet), 2), (T(z, "wunschtermin"), T(z, "wunschterminBis"), I(z, "wunschtermine")));
        Assert.Equal((null, null, 0), (T(z, "termin"), T(z, "terminBis"), I(z, "termine")));

        await db.AusfuehrenAsync($"""
            update "{"{p}"}auftrag".einteilung e set bestaetigter_termin = case e.positionsnummer when 10 then '{Tag(frueh)}'::date when 20 then '{Tag(spaet)}'::date end
              from "{"{p}"}auftrag".auftrag a where a.id = e.auftrag_id and a.nummer = '{T(a, "nummer")}'
            """);
        z = await Zeile(av);
        Assert.Equal((Tag(frueh), Tag(spaet), 2, 1), (T(z, "termin"), T(z, "terminBis"), I(z, "termine"), I(z, "offen")));
        Assert.Equal([(10, "Buchse Eins", Tag(frueh), Tag(frueh)), (20, "Buchse Zwei", Tag(spaet), Tag(spaet)), (30, "Buchse Drei", null, Tag(spaet))],
            Liste(z, "einzeltermine").Select(t => (I(t, "position"), T(t, "bezeichnung")!, T(t, "termin"), T(t, "wunschtermin")!)));
        Assert.DoesNotContain("netto", z.ToJsonString(), StringComparison.OrdinalIgnoreCase);

        // Ein einziger Termin braucht keine Aufstellung.
        var b = await Post(vertrieb, A, new { partner = "100001", bestellnummer = "EIN-TERMIN", positionen = new[] { Frei("Buchse", wunsch: frueh) } }, HttpStatusCode.Created);
        z = Liste(await Get(vertrieb, $"{A}?suche={T(b, "nummer")}"), "zeilen").Single();
        Assert.Equal((Tag(frueh), 1, 0), (T(z, "wunschterminBis"), I(z, "wunschtermine"), Liste(z, "einzeltermine").Count));
    }

    /// <summary>
    /// Zwei Teile, je 10 Stück 66,77 / 35,22 / 29,31 €, je 132,00 € Werkzeug. Erst Teil 1 mit 50: 176,10 + 132,00 = 308,10; später Teil 2 mit 200: 586,20 + 132,00 = 718,20.
    /// </summary>
    [DatenbankFact]
    public async Task Zweite_Teilbestellung_wird_ein_eigener_Auftrag()
    {
        using var vertrieb = await Vertrieb();
        var (pfad, a, teile) = await ZweiTeile("TB");
        var nummer = T(a, "nummer")!;
        a = await Post(vertrieb, pfad + "/annahme", new { version = I(a, "version"), bestellnummer = "TB-1", bestelldatum = Tag(Heute), restOffen = true, positionen = new[] { new { position = teile[0], menge = 50 } } });
        var erster = await Post(vertrieb, A, new { angebot = nummer }, HttpStatusCode.Created);
        Assert.Equal(("TB-1", 308.10m), (T(erster, "bestellnummer"), D(erster, "warenwert")));

        // Mit der ersten Bestellung ist alles angelegt; der Rest ist noch keine.
        Assert.Equal(T(erster, "nummer"), T(await Post(vertrieb, A, new { angebot = nummer }, HttpStatusCode.Conflict), "auftrag"));
        Assert.DoesNotContain((JsonArray)await Get(vertrieb, "/api/auftrag/angebote"), x => T(x, "nummer") == nummer);

        a = await Post(vertrieb, pfad + "/annahme", new { version = I(a, "version"), bestellnummer = "TB-2", bestelldatum = Tag(Heute), positionen = new[] { new { position = teile[1], menge = 200 } } });
        var offen = Assert.Single((JsonArray)await Get(vertrieb, "/api/auftrag/angebote"), x => T(x, "nummer") == nummer)!;
        Assert.Equal((2, "TB-2"), (I(offen, "bestellung"), T(offen, "bestellnummer")));
        var stand = await Get(vertrieb, $"/api/auftrag/angebote/{nummer}");
        Assert.Equal([(1, T(erster, "nummer")), (2, null)], Liste(stand, "bestellungen").Select(b => (I(b, "nummer"), T(b, "auftrag"))));

        // Zwei Klicks gleichzeitig: ein Auftrag.
        var klicks = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => vertrieb.PostAsync(U(A), System.Net.Http.Json.JsonContent.Create(new { angebot = nummer }))));
        var zweiter = await Lies(Assert.Single(klicks, r => r.StatusCode == HttpStatusCode.Created), HttpStatusCode.Created);
        Assert.Equal(("TB-2", 718.20m), (T(zweiter, "bestellnummer"), D(zweiter, "warenwert")));
        Assert.Equal([teile[1], teile[1] + 10], Liste(zweiter, "positionen").Select(p => I(p, "angebotsposition")));

        // Die zweite Bestellung hängt am zweiten Auftrag, die erste am ersten.
        Assert.Contains(T(zweiter, "nummer")!, T(await Post(vertrieb, pfad + "/oeffnen", new { version = I(a, "version"), grund = "Test" }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Lies(await vertrieb.DeleteAsync(U($"{Pfad(zweiter)}?version={I(zweiter, "version")}")), HttpStatusCode.NoContent);
        a = await Post(vertrieb, pfad + "/oeffnen", new { version = I(a, "version"), grund = "Kunde zieht zurück" });
        Assert.Equal(("TeilweiseAngenommen", true), (T(a, "status"), a["restOffen"]!.GetValue<bool>()));
        Assert.Contains(T(erster, "nummer")!, T(await Post(vertrieb, pfad + "/oeffnen", new { version = I(a, "version"), grund = "Test" }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Der Abgleich gehört zu der Bestellung, aus der der Auftrag entstand. Teil 2 mit 200: 200 × 29,31 ÷ 10 = 586,20. Laut Bestellung 180: 180 × 35,22 ÷ 10 = 633,96, 200 wären 47,76 günstiger.
    /// Zurückgenommen gilt wieder der angenommene Preis der zweiten Bestellung; in der ersten gibt es diese Position nicht.
    /// </summary>
    [DatenbankFact]
    public async Task Abgleich_vergleicht_mit_der_eigenen_Teilbestellung()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var (pfad, a, teile) = await ZweiTeile("TA");
        a = await Post(vertrieb, pfad + "/annahme", new { version = I(a, "version"), bestellnummer = "TA-1", bestelldatum = Tag(Heute), restOffen = true, positionen = new[] { new { position = teile[0], menge = 50 } } });
        var erster = await Post(vertrieb, A, new { angebot = T(a, "nummer") }, HttpStatusCode.Created);
        await Post(vertrieb, pfad + "/annahme", new { version = I(a, "version"), bestellnummer = "TA-2", bestelldatum = Tag(Heute), positionen = new[] { new { position = teile[1], menge = 200 } } });
        var zweiter = await Post(vertrieb, A, new { angebot = T(a, "nummer") }, HttpStatusCode.Created);
        var p = Position(zweiter);
        var angenommen = (D(p, "menge"), D(p, "wert"), T(p, "preisquelle"), T(p, "herkunft"));
        Assert.Equal((200m, 586.20m, "Angebot"), (angenommen.Item1, angenommen.Item2, angenommen.Item3));
        Assert.Contains($"Position {teile[1]}", angenommen.Item4, StringComparison.Ordinal);

        zweiter = await Abweichung(vertrieb, zweiter, "Menge", "Uebernommen", zahl: 180m);
        p = Position(zweiter);
        Assert.Equal((180m, 633.96m), (D(p, "menge"), D(p, "wert")));
        Assert.Contains(Liste(p, "preishinweise"), h => h.ToString().Contains("47,76", StringComparison.Ordinal));
        // Der Hinweis zur günstigeren Menge ist ein Preis: nichts davon bei der Arbeitsvorbereitung, weder am Auftrag noch im Protokoll oder in einer Aufgabe.
        foreach (var wo in new[] { Pfad(zweiter), Pfad(zweiter) + "/aenderungen", $"{A}?suche={T(zweiter, "nummer")}" })
        {
            var text = OhneZeiten(await Get(av, wo));
            Assert.All(["47,76", "nstiger", "35.22", "633.96"], x => Assert.DoesNotContain(x, text, StringComparison.Ordinal));
        }
        Assert.All(await Soll("auftrag.klaerung.melden", T(zweiter, "nummer")!), s => Assert.DoesNotContain("günstiger", s.Text, StringComparison.Ordinal));

        zweiter = await Abweichung(vertrieb, zweiter, "Menge", "UnserWertBleibt");
        p = Position(zweiter);
        Assert.Equal(angenommen, (D(p, "menge"), D(p, "wert"), T(p, "preisquelle"), T(p, "herkunft")));

        // Der erste Auftrag weiß davon nichts.
        Assert.Equal((308.10m, 0), (D(await Get(vertrieb, Pfad(erster)), "warenwert"), Liste(await Get(vertrieb, Pfad(erster)), "abweichungen").Count));
    }

    /// <summary>180 Stück zum Preis ab 50: 180 × 35,22 ÷ 10 = 633,96; 200 Stück: 586,20. Unterschied 47,76 €.</summary>
    [DatenbankFact]
    public async Task Mengenhinweis_steht_am_Auftrag_und_nie_im_Beleg()
    {
        using var vertrieb = await Vertrieb();
        const string Hinweis = "200 Stk wären 47,76 € günstiger";
        var angebot = await Angenommen("MH", 180, "MH-1", lieferzeit: 5);
        var a = await Post(vertrieb, A, new { angebot }, HttpStatusCode.Created);
        var p = Position(a);
        Assert.Equal((180m, 633.96m), (D(p, "menge"), D(p, "wert")));
        Assert.Contains(Liste(p, "preishinweise"), h => h.ToString().Replace('\u00a0', ' ').Contains(Hinweis, StringComparison.Ordinal));
        using (var av = Av())
        {
            Assert.DoesNotContain("günstiger", (await Get(av, Pfad(a))).ToJsonString().Replace("\\u00FC", "ü", StringComparison.OrdinalIgnoreCase), StringComparison.Ordinal);
        }
        await ArtikelFreigeben(T(p, "artikel")!);
        a = await Bestaetigen(vertrieb, await Zusagen(db.Client(), await Get(vertrieb, Pfad(a))) is var z ? z : a);
        var text = await Pdftext(vertrieb, $"/api/dms/dokumente/{T(Liste(a, "bestaetigungen").Single()["beleg"], "dokument")}/versionen/1/inhalt");
        Assert.Contains("633,96", text, StringComparison.Ordinal);
        Assert.DoesNotContain("günstiger", text, StringComparison.Ordinal);
        Assert.DoesNotContain("47,76", text, StringComparison.Ordinal);

        // Wiederholteil: derselbe Hinweis, solange der Angebotspreis gilt; ein Preis von Hand macht ihn hinfällig.
        object Neu(decimal menge, decimal? hand = null) => new { partner = "100001", bestellnummer = "MH-2", positionen = new[] { new { art = "Artikel", artikel = T(p, "artikel"), menge, einheit = "STK", vonHand = hand is not null, preis = hand, preisgrund = hand is null ? null : "Zusage" } } };
        string Hinweise(JsonNode n) => Position(n)["preishinweise"]!.ToJsonString().Replace("\\u00A0", " ", StringComparison.OrdinalIgnoreCase).Replace('\u00a0', ' ').Replace("\\u20AC", "€", StringComparison.OrdinalIgnoreCase).Replace("\\u00E4", "ä", StringComparison.OrdinalIgnoreCase).Replace("\\u00FC", "ü", StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Hinweis, Hinweise(await Post(vertrieb, A + "/rechnen", Neu(180))), StringComparison.Ordinal);
        Assert.DoesNotContain("günstiger", Hinweise(await Post(vertrieb, A + "/rechnen", Neu(200))), StringComparison.Ordinal);
        // 166 × 3,522 = 584,65 liegt unter 586,20.
        Assert.DoesNotContain("günstiger", Hinweise(await Post(vertrieb, A + "/rechnen", Neu(166))), StringComparison.Ordinal);
        Assert.DoesNotContain("günstiger", Hinweise(await Post(vertrieb, A + "/rechnen", Neu(180, 20m))), StringComparison.Ordinal);
    }

    /// <summary>Was vor der Umstellung bestellt und abgesagt war, bleibt genau so: Der Rest gilt weiter als abgesagt, der Auftrag gehört zur ersten Bestellung, und die Suche findet alte Aufträge nach dem Teil.</summary>
    [DatenbankFact]
    public async Task Migration_zu_Teilbestellung_und_Suche_laesst_den_Bestand_wie_er_ist()
    {
        var q = db.Praefix + "f1_";
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Administrator);
        var (pfad, a, teile) = await ZweiTeile("MB", c);
        a = await Post(c, pfad + "/annahme", new { version = I(a, "version"), bestellnummer = "MB-2026-01", bestelldatum = Tag(Heute), restgrund = "Preis", positionen = new[] { new { position = teile[0], menge = 50 } } });
        var auftrag = await Post(c, A, new { angebot = T(a, "nummer") }, HttpStatusCode.Created);
        string S(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        Task<long> Zahl(string sql) => db.ZaehleAsync(S(sql));
        const string Stand = "select ('x' || left(md5((select string_agg(to_jsonb(x)::text, '|' order by x.id) from \"{q}{0}\" x{1})), 15))::bit(60)::bigint";
        string[] tabellen = ["angebot\".\"angebot", "angebot\".\"position", "angebot\".\"mengenzeile", "auftrag\".\"auftrag", "auftrag\".\"position", "auftrag\".\"einteilung"];
        async Task<string> Staende()
        {
            List<long> l = [];
            foreach (var t in tabellen)
            {
                // Aus dem Auftrag nur der eigene: Der bestätigte Rahmen der Demodaten füllt Spalten, die es im alten Stand noch nicht gab.
                var nur = t.StartsWith("auftrag", StringComparison.Ordinal) ? $" where x.{(t.EndsWith("\"auftrag", StringComparison.Ordinal) ? "id" : "auftrag_id")} = (select id from \"{{q}}auftrag\".auftrag where nummer = '{T(auftrag, "nummer")}')" : "";
                l.Add(await Zahl(Stand.Replace("{0}", t, StringComparison.Ordinal).Replace("{1}", nur, StringComparison.Ordinal)));
            }
            return string.Join('|', l);
        }
        var vorher = (await Staende(), (await Get(c, pfad)).ToJsonString(), (await Get(c, Pfad(auftrag))).ToJsonString());
        await using (var scope = Systemkontext.Beginnen(host.Services, "900", "Test"))
        {
            foreach (var (modul, ziel) in new[] { ("Auftrag", "20261228001757_Initial"), ("Angebot", "20261228000644_Angebotskopie") })
            {
                var typ = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == $"TwErp.{modul}").GetTypes().Single(t => t.Name == $"{modul}DbContext");
                var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
                await wanderer.MigrateAsync(ziel);
                await wanderer.MigrateAsync();
            }
        }
        Assert.Equal(vorher.Item1, await Staende());
        Assert.Equal(vorher.Item2, (await Get(c, pfad)).ToJsonString());
        Assert.Equal(vorher.Item3, (await Get(c, Pfad(auftrag))).ToJsonString());
        Assert.Equal((1L, 0L, 0L), (await Zahl("select count(*) from \"{q}angebot\".angebot where status = 'TeilweiseAngenommen' and not rest_offen"), await Zahl("select count(*) from \"{q}angebot\".bestellung"),
            await Zahl("select count(*) from \"{q}auftrag\".auftrag where angebotsbestellung <> 1")));
        // „case“: Sonst rechnet PostgreSQL indexdef auch für gleichnamige Indizes anderer Schemas, und löscht ein Test nebenan seines gerade, scheitert die Abfrage („could not open relation“).
        Assert.Equal(4, await Zahl("select count(*) from pg_indexes where case when schemaname in ('{q}auftrag', '{q}angebot') and (tablename, indexname) in (('auftrag', 'ix_auftrag_suche'), ('auftrag', 'ix_auftrag_bestellersuche'), ('position', 'ix_position_suche')) then indexdef like '%USING gin (%gin_trgm_ops)' end"));
        string[] suchen = ["MB-1", "mb202601", "Distanzbuchse"];
        foreach (var suche in suchen)
        {
            Assert.Contains(T(auftrag, "nummer"), await Finde(c, suche));
        }
        // Weiter geht es, als wäre es nie anders gewesen.
        await Post(c, pfad + "/annahme", new { version = I(a, "version"), bestellnummer = "MB-2", bestelldatum = Tag(Heute), positionen = new[] { new { position = teile[1], menge = 50 } } }, HttpStatusCode.Conflict);
        Assert.Equal(T(auftrag, "nummer"), T(await Post(c, A, new { angebot = T(a, "nummer") }, HttpStatusCode.Conflict), "auftrag"));
    }

    /// <summary>Angebot über zwei gleiche Teile mit eigenem Werkzeug, beim Kunden, noch ohne Antwort.</summary>
    /// <param name="admin">Eigener Host; ohne ihn die Demobenutzer.</param>
    private async Task<(string Pfad, JsonNode Angebot, List<int> Teile)> ZweiTeile(string zeichnung, HttpClient? admin = null)
    {
        var c = admin ?? await Vertrieb();
        var kalkulator = admin ?? await Angemeldet("demo.kalkulator", "Demo-Kalkulator-900!");
        var mappe = (await Post(c, $"{K}/anfragen", new
        {
            kopf = new { kunde = "x", partner = "100001", kundenreferenz = $"AN-{zeichnung}", staffelmengen = Staffel, hauptmenge = 50 },
            zeilen = Enumerable.Range(1, 2).Select(i => new { zeichnungsnummer = $"{zeichnung}-{i}", index = "A", bezeichnung = "Distanzbuchse", werkstoff = "C45", oberflaeche = "brüniert", gewicht = "0,150 kg" }),
        }, HttpStatusCode.Created))["anfrage"]!;
        foreach (var p in Liste(await Get(c, $"{K}/anfragen/{I(mappe, "nummer")}"), "positionen"))
        {
            var k = await Post(kalkulator, $"{K}?anfrageposition={T(p, "id")}", new
            {
                bezeichnung = "Distanzbuchse",
                losgroesse = 50,
                materialeinzelkostenJeStueck = 1m,
                arbeitsgaenge = new[] { new { nummer = "0010", bezeichnung = "Drehen", ruestzeitMin = 30m, stueckzeitMin = 1m, maschinensatzEuro = 30m, lohnsatzEuro = 30m } },
                einmalkosten = new[] { new { art = "Werkzeug", bezeichnung = "Formdrehmeißel", betragEuro = 120m, verrechnung = "Separat" } },
                saetze = Array.Empty<object>(),
                preiseinheit = 1,
                teil = new { artikel = T(p, "artikel"), index = "A", kunde = T(mappe, "kunde") },
                staffelmengen = Staffel,
            }, HttpStatusCode.Created);
            await Post(kalkulator, $"{K}/{T(k, "id")}/freigeben", new { version = I(k, "version") });
        }
        var a = await Post(c, V, new { anfrage = I(mappe, "nummer") }, HttpStatusCode.Created);
        var pfad = $"{V}/{T(a, "id")}";
        a = await Post(c, pfad + "/ausgeben", new { version = I(a, "version") });
        a = await Post(c, pfad + "/versendet", new { version = I(a, "version"), weg = "EMail" });
        return (pfad, a, [.. Liste(a, "positionen").Where(p => T(p, "art") == "Kalkulation").Select(p => I(p, "nummer"))]);
    }
}
