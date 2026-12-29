using System.Net;
using System.Text.Json.Nodes;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Funde der Testrunde zu v2026.12.25 (docs/welle9-funde.md), mit den Demopreisen von Hand gerechnet: PE 1000 REIN 20 mm 6,80 €/kg, ab 100 kg 6,20.</summary>
public sealed partial class AngebotDatenbankTests
{
    private const string Preisfrage = "/api/preise/auskunft";

    private static JsonObject Lagerplatte(decimal menge, string einheit = "STK", decimal? nachlass = null) =>
        new() { ["art"] = "Artikel", ["artikel"] = "30000001", ["mengen"] = new JsonArray(new JsonObject { ["menge"] = menge, ["einheit"] = einheit, ["nachlass"] = nachlass }) };

    private static object Bestellen(JsonNode a, string nummer, decimal menge, params string[] gesehen) =>
        new { version = I(a, "version"), bestellnummer = nummer, bestelldatum = Heute(), positionen = new[] { new { position = 10, menge } }, geseheneWarnungen = gesehen };

    private static string? Feld(JsonNode fehler, string feld) => fehler["errors"]?[feld]?[0]?.ToString();

    private static string Glatt(string? text) => text?.Replace('\u00a0', ' ') ?? "";

    /// <summary>Gemessen an angefassten Zeilen, nicht an der Uhr: Eine gezielte Suche unter 20.000 Angeboten geht in Kopf und Positionen über den Index, genau und ähnlich.</summary>
    [DatenbankFact]
    public async Task Suche_liest_auch_bei_vielen_Angeboten_nur_wenig()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, "100001", Zuschnitt([10]));
        var id = T(a, "id");
        await db.AusfuehrenAsync($$"""update "{p}angebot".position set bezeichnung = 'Raritätenplatte', zeichnungsnummer = 'QMASSE-1' where angebot_id = '{{id}}'""");
        await db.AusfuehrenAsync($$"""
            do $$
            declare kopf text; pos text;
            begin
              select string_agg(quote_ident(column_name), ',') into kopf from information_schema.columns where table_schema = '{p}angebot' and table_name = 'angebot' and is_generated = 'NEVER' and column_name not in ('id', 'nummer', 'kundenreferenz', 'kopierschluessel');
              select string_agg(quote_ident(column_name), ',') into pos from information_schema.columns where table_schema = '{p}angebot' and table_name = 'position' and is_generated = 'NEVER' and column_name not in ('id', 'angebot_id', 'bezeichnung', 'zeichnungsnummer');
              execute 'insert into {p}angebot.angebot (id, nummer, kundenreferenz, ' || kopf || ') select md5(''ak'' || g)::uuid, (8000000 + g)::text, ''L-'' || g, ' || kopf || ' from {p}angebot.angebot, generate_series(1, 20000) g where id = ''{{id}}''';
              execute 'insert into {p}angebot.position (id, angebot_id, bezeichnung, zeichnungsnummer, ' || pos || ') select md5(''ap'' || g)::uuid, md5(''ak'' || g)::uuid, ''Lagerbuchse '' || g, ''LZ-'' || g, ' || pos
                || ' from {p}angebot.position p, generate_series(1, 20000) g where p.angebot_id = ''{{id}}''';
            end $$;
            """);
        await db.AusfuehrenAsync("vacuum analyze {p}angebot.angebot");
        await db.AusfuehrenAsync("vacuum analyze {p}angebot.position");
        try
        {
            foreach (var suche in new[] { "QMASSE-1", "QMASSE1", "Raritätenplatte", "Raritätenplatten" })
            {
                async Task<string?> Finde(HttpClient c) => T(Assert.Single(Liste(await Get(c, $"{V}?suche={Uri.EscapeDataString(suche)}"), "zeilen")), "nummer");
                Assert.Equal(T(a, "nummer"), await Finde(vertrieb));
                var aufwand = await Abfragemesser.MessenAsync(db, vertrieb, Finde);
                Assert.All(aufwand.Plaene.Where(p => p.Sql.Contains("LIKE", StringComparison.Ordinal) || p.Sql.Contains("<%", StringComparison.Ordinal)), p =>
                {
                    Assert.DoesNotContain("Seq Scan | position", p.Plan, StringComparison.Ordinal);
                    Assert.True(p.Angefasst < 2_000, $"{suche}: {p.Angefasst} Zeilen angefasst\n{p.Plan}");
                });
            }
        }
        finally
        {
            await db.AusfuehrenAsync("delete from {p}angebot.angebot where nummer >= '8000000' and length(nummer) = 7; analyze {p}angebot.angebot; analyze {p}angebot.position;");
        }
    }

    [DatenbankFact]
    public async Task Pressblank_mit_engerer_Toleranz_ist_nicht_lieferbar_in_VK33_und_VA22()
    {
        using var vertrieb = await Vertrieb();
        var p = Zuschnitt([10], oberflaeche: "Pressblank");
        p["dickentoleranzMm"] = 0.1m;
        var fehler = await Post(vertrieb, V, new { partner = "100001", positionen = new[] { p } }, HttpStatusCode.BadRequest);
        Assert.Equal("Pressblank gibt es mit −0/+4 mm. Für ± 0,1 mm muss die Platte gehobelt werden: Oberfläche „gehobelt“ wählen oder die Toleranz leer lassen.", Feld(fehler, "positionen[0].dickentoleranzMm"));
        object Frage(string oberflaeche) => new { menge = 10, stichtag = Heute(), zuschnitt = new { laengeMm = 1000, breiteMm = 625, staerkeMm = 20, werkstoff = "PE1000", sorte = "REIN", oberflaeche, dickentoleranzMm = 0.1m } };
        Assert.StartsWith("Pressblank gibt es mit", Feld(await Post(vertrieb, Preisfrage, Frage("Pressblank"), HttpStatusCode.BadRequest), "zuschnitt.dickentoleranzMm"), StringComparison.Ordinal);
        Assert.NotNull((await Post(vertrieb, Preisfrage, Frage("Gehobelt")))["preis"]);

        // Weiter als die Vorgabe geht: −0/+5 enthält −0/+4.
        (p["dickentoleranzMm"], p["dickentoleranzMinusMm"]) = (5m, 0m);
        await Telefon(vertrieb, "100001", p);

        // Ein Entwurf aus der Zeit davor lässt sich nicht ausgeben.
        var alt = await Telefon(vertrieb, "100001", Zuschnitt([10]));
        await db.AusfuehrenAsync($"update \"{{p}}angebot\".position set oberflaeche = 'Pressblank', dickentoleranz_mm = 0.1 where angebot_id = '{T(alt, "id")}'");
        Assert.Contains("Pressblank gibt es mit", T(await Ausgeben(vertrieb, alt, HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Bruchteile_von_Stueck_gibt_es_weder_in_der_Bestellung_noch_in_der_Preisauskunft()
    {
        using var vertrieb = await Vertrieb();
        foreach (var (ware, menge) in new[] { (Zuschnitt([1]), 1.25m), (Lagerplatte(1), 1.5m) })
        {
            var a = await Ausgeben(vertrieb, await Telefon(vertrieb, "100001", ware));
            Assert.Equal("Nur ganze Zahlen.", Feld(await Post(vertrieb, Pfad(a) + "/annahme", Bestellen(a, "BR-1", menge), HttpStatusCode.BadRequest), "position.10"));
            Assert.Equal("Die Menge ist zu groß.", Feld(await Post(vertrieb, Pfad(a) + "/annahme", Bestellen(a, "BR-1", 99_000_000_000m), HttpStatusCode.BadRequest), "position.10"));
        }
        Assert.Equal("Nur ganze Zahlen.", Feld(await Post(vertrieb, Preisfrage, new { artikel = "30000001", menge = 9.99m, einheit = "STK", stichtag = Heute() }, HttpStatusCode.BadRequest), "menge"));
        // Quadratmeter bleiben teilbar.
        Assert.NotNull((await Post(vertrieb, Preisfrage, new { artikel = "30000001", menge = 9.99m, einheit = "M2", stichtag = Heute() }))["preis"]);
    }

    [DatenbankFact]
    public async Task Nur_eine_Version_ist_bestellbar_und_eine_doppelte_Bestellnummer_warnt()
    {
        using var vertrieb = await Vertrieb();
        var v1 = await Ausgeben(vertrieb, await Telefon(vertrieb, "100001", Zuschnitt([10])));
        var v2 = await Ausgeben(vertrieb, await Post(vertrieb, Pfad(v1) + "/version", new { version = I(v1, "version") }, HttpStatusCode.Created));
        // Die neuere ist ausgegeben, aber noch nicht versendet: Wer die alte bestellt, muss es wissen.
        var warnt = await Post(vertrieb, Pfad(v1) + "/annahme", Bestellen(v1, "DV-4711", 10), HttpStatusCode.BadRequest);
        var neuere = Assert.Single(Liste(warnt, "warnungen"));
        Assert.Contains("Version 2", T(neuere, "text"), StringComparison.Ordinal);
        v1 = await Post(vertrieb, Pfad(v1) + "/annahme", Bestellen(v1, "DV-4711", 10, T(neuere, "schluessel")!));

        var nein = await Post(vertrieb, Pfad(v2) + "/annahme", Bestellen(v2, "DV-4711", 10), HttpStatusCode.Conflict);
        Assert.Contains($"{T(v1, "nummer")}/1 ist schon bestellt", T(nein, "detail"), StringComparison.Ordinal);
        Assert.Contains("wieder öffnen", T(nein, "detail"), StringComparison.Ordinal);
        Assert.Contains("schon bestellt", T(await Get(vertrieb, Pfad(v2) + "/annahme"), "sperre"), StringComparison.Ordinal);

        // Der Ausweg: die Bestellung wieder öffnen, dann die neuere annehmen.
        v1 = await Post(vertrieb, Pfad(v1) + "/oeffnen", new { version = I(v1, "version"), grund = "Kunde meint Version 2" });
        v2 = await Post(vertrieb, Pfad(v2) + "/annahme", Bestellen(v2, "DV-4711", 10));
        Assert.Equal(("Freigegeben", "Angenommen"), (T(v1, "status"), T(v2, "status")));

        // Dieselbe Bestellung in anderer Schreibweise zu einem anderen Angebot desselben Kunden; ein anderer Kunde darf dieselbe Nummer haben.
        var anderes = await Ausgeben(vertrieb, await Telefon(vertrieb, "100001", Zuschnitt([10])));
        var doppelt = Assert.Single(Liste(await Post(vertrieb, Pfad(anderes) + "/annahme", Bestellen(anderes, "dv 4711", 10), HttpStatusCode.BadRequest), "warnungen"));
        Assert.Contains($"{T(v2, "nummer")}/2", T(doppelt, "text"), StringComparison.Ordinal);
        await Post(vertrieb, Pfad(anderes) + "/annahme", Bestellen(anderes, "dv 4711", 10, T(doppelt, "schluessel")!));
    }

    /// <summary>Gleichzeitig bestellt: Beide Versionen sind offen, nur eine wird es.</summary>
    [DatenbankFact]
    public async Task Zwei_Versionen_gleichzeitig_bestellt_nur_eine_gilt()
    {
        using var vertrieb = await Vertrieb();
        var v1 = await Ausgeben(vertrieb, await Telefon(vertrieb, "100001", Zuschnitt([10])));
        var v2 = await Ausgeben(vertrieb, await Post(vertrieb, Pfad(v1) + "/version", new { version = I(v1, "version") }, HttpStatusCode.Created));
        var schluessel = Liste(await Get(vertrieb, Pfad(v1) + "/annahme"), "warnungen").Select(w => T(w, "schluessel")!).ToArray();
        var antworten = await Task.WhenAll(
            System.Net.Http.Json.HttpClientJsonExtensions.PostAsJsonAsync(vertrieb, U(Pfad(v1) + "/annahme"), Bestellen(v1, "GV-1", 10, schluessel)),
            System.Net.Http.Json.HttpClientJsonExtensions.PostAsJsonAsync(vertrieb, U(Pfad(v2) + "/annahme"), Bestellen(v2, "GV-1", 10)));
        Assert.Single(antworten, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(antworten, r => r.StatusCode == HttpStatusCode.Conflict);
    }

    /// <summary>
    /// 500 × 300 × 20 mm sind 3 dm³ × 0,93 = 2,79 kg. 4 Stück (11,16 kg) zu 6,80: 18,972 → 18,97. 400 Stück (1.116 kg) ab 100 kg zu 6,20: 17,298 → 17,30, zusammen 6.920,00 € statt 7.588,00.
    /// </summary>
    [DatenbankFact]
    public async Task Mehr_als_angeboten_gilt_zum_Listenpreis_der_neuen_Menge_mit_Bestaetigung()
    {
        using var vertrieb = await Vertrieb();
        var a = await Ausgeben(vertrieb, await Telefon(vertrieb, "100003", Zuschnitt([4], laenge: 500, breite: 300)));
        Assert.Equal(18.97m, D(Zeile(a), "preis"));
        var v = await Post(vertrieb, Pfad(a) + "/annahme/pruefen", new { positionen = new[] { new { position = 10, menge = 400 } } });
        Assert.Equal((6920.00m, 17.30m), (D(v, "wert"), D(Liste(v, "positionen").Single(), "preis")));
        var warnung = Assert.Single(Liste(v, "warnungen"));
        Assert.Equal("400 statt 4 Stk: Der Preis ist 17,30 € statt 18,97 € je Stk.", Glatt(T(warnung, "text")));
        await Post(vertrieb, Pfad(a) + "/annahme", Bestellen(a, "M-400", 400), HttpStatusCode.BadRequest);
        a = await Post(vertrieb, Pfad(a) + "/annahme", Bestellen(a, "M-400", 400, T(warnung, "schluessel")!));
        Assert.Equal((6920.00m, 17.30m, 400m), (D(a["abschluss"]!, "wert"), D(Liste(a, "positionen")[0]["antwort"]!, "preis"), D(Liste(a, "positionen")[0]["antwort"]!, "menge")));
        Assert.Equal(18.97m, D(Zeile(a), "preis"));
        // Wieder geöffnet ist der bestätigte Preis weg.
        a = await Post(vertrieb, Pfad(a) + "/oeffnen", new { version = I(a, "version"), grund = "Test" });
        await Post(vertrieb, Pfad(a) + "/annahme", Bestellen(a, "M-400", 400), HttpStatusCode.BadRequest);

        // Zwischen zwei angebotenen Mengen gilt, was im Beleg steht: der Preis der nächstkleineren.
        a = await Ausgeben(vertrieb, await Telefon(vertrieb, "100003", Zuschnitt([4, 400], laenge: 500, breite: 300)));
        v = await Post(vertrieb, Pfad(a) + "/annahme/pruefen", new { positionen = new[] { new { position = 10, menge = 100 } } });
        Assert.Equal((1897.00m, 0), (D(v, "wert"), Liste(v, "warnungen").Count));
    }

    [DatenbankFact]
    public async Task Eine_bestehende_Vereinbarung_verdraengt_niemand_ohne_Bestaetigung()
    {
        using var vertrieb = await Vertrieb();
        async Task<JsonNode> Bestellt(decimal nachlass, string nummer)
        {
            var a = await Telefon(vertrieb, "100004", Lagerplatte(2, nachlass: nachlass));
            if (a["freigabe"]!["sperrt"]!.GetValue<bool>())
            {
                using var admin = db.Client();
                a = await Entscheiden(admin, await Anfordern(vertrieb, a), true);
            }
            a = await Ausgeben(vertrieb, a);
            return await Post(vertrieb, Pfad(a) + "/annahme", Bestellen(a, nummer, 2));
        }
        var guenstig = await Bestellt(4, "VE-1");
        var alt = T(Liste(await Post(vertrieb, Pfad(guenstig) + "/vereinbarung", new { positionen = Zehn }), "zeilen").Single(), "vereinbarung")!;

        // Von Hand: Die Vereinbarung gilt jetzt für den Kunden; ein Aufschlag von 10 % macht den neuen Preis teurer.
        var teurer = await Bestellt(-10, "VE-2");
        var zeile = Liste(await Get(vertrieb, Pfad(teurer) + "/vereinbarung"), "zeilen").Single();
        var bestehend = Assert.Single(Liste(zeile, "bestehend"));
        var stufe = Assert.Single(Liste(bestehend, "stufen"));
        var (bisher, neu) = (D(stufe, "bisher"), D(stufe, "neu"));
        Assert.Equal((alt, true, 2m, D(Zeile(guenstig), "preis"), D(Zeile(teurer), "preis")), (T(bestehend, "nummer"), bestehend["teurer"]!.GetValue<bool>(), D(stufe, "abMenge"), bisher, neu));
        Assert.True(neu > bisher);
        var nein = await Post(vertrieb, Pfad(teurer) + "/vereinbarung", new { positionen = Zehn }, HttpStatusCode.BadRequest);
        Assert.Contains(alt, Feld(nein, "positionen"), StringComparison.Ordinal);
        Assert.Contains("teurer", Feld(nein, "positionen"), StringComparison.Ordinal);
        Assert.Equal("Angelegt", T(Liste(await Post(vertrieb, Pfad(teurer) + "/vereinbarung", new { positionen = Zehn, verdraengt = new[] { alt } }), "zeilen").Single(), "befund"));
    }

    [DatenbankFact]
    public async Task Ein_Zuschnitt_groesser_als_die_Platte_haelt_das_Ausgeben_an_auch_mit_Preis_von_Hand()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, "100001", Zuschnitt([10], laenge: 5000, breite: 500));
        const string Grund = "Fehlt: Position 10: Der Zuschnitt passt nicht auf die Platte 30000001 (3.050 × 1.250 mm).";
        Assert.Contains(Hinweise(a), h => Glatt(h).StartsWith(Grund, StringComparison.Ordinal) && h.Contains("freie Position", StringComparison.Ordinal));
        Assert.Contains("passt nicht auf die Platte", T(await Ausgeben(vertrieb, a, HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
        var e = Eingabe(a);
        (Liste(e, "positionen")[0]["mengen"]![0]!["preis"], Liste(e, "positionen")[0]["preisgrund"]) = (400m, "Schätzung");
        a = await Put(vertrieb, Pfad(a), e);
        await Ausgeben(vertrieb, a, HttpStatusCode.BadRequest);

        // Bewusst frei angeboten geht es.
        var frei = await Telefon(vertrieb, "100001", new JsonObject { ["art"] = "Frei", ["bezeichnung"] = "Streifen 5000 × 500 × 20, geschweißt", ["preisgrund"] = "Schätzung", ["mengen"] = new JsonArray(new JsonObject { ["menge"] = 1, ["preis"] = 400 }) });
        Assert.DoesNotContain(Hinweise(frei), h => h.StartsWith("Fehlt", StringComparison.Ordinal));
    }

    [DatenbankFact]
    public async Task Version_2_nennt_die_ersetzte_und_der_Beleg_sagt_wie_bestellt_wird()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, "100001", Lagerplatte(1));
        var text = await Pdftext(vertrieb, a);
        Assert.DoesNotContain("REIN", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Ersetzt", text, StringComparison.Ordinal);
        Assert.Contains("Zum Bestellen genügt eine Nachricht", text, StringComparison.Ordinal);
        a = await Ausgeben(vertrieb, a);
        var v2 = await Post(vertrieb, Pfad(a) + "/version", new { version = I(a, "version") }, HttpStatusCode.Created);
        Assert.Contains($"Ersetzt Version 1 vom {DateTime.Now:dd.MM.yyyy}", await Pdftext(vertrieb, v2), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Eine_unvollstaendige_Anschrift_warnt_vor_dem_Ausgeben()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, null, Zuschnitt([10]));
        var e = Eingabe(a);
        e["anschrift"] = "Anrufer GmbH\n12345 Musterstadt";
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Contains(Hinweise(a), h => h.StartsWith("Warnung: Die Anschrift ist unvollständig", StringComparison.Ordinal));
        e = Eingabe(a);
        e["anschrift"] = "Anrufer GmbH\nBeispielweg 1\n12345 Musterstadt";
        Assert.DoesNotContain(Hinweise(await Put(vertrieb, Pfad(a), e)), h => h.Contains("unvollständig", StringComparison.Ordinal));
    }

    /// <summary>
    /// Welle 11, Fund 2: Beim Holen gab es keine Liste in CHF, danach wird eine freigegeben. 1000 × 625 × 20 mm sind 12,5 dm³ × 0,93 = 11,625 kg, je kg 7,00: 81,375 → 81,38; × 10 = 813,80.
    /// Der alte Grund gilt dann nicht mehr, und „Preise neu holen“ wird angeboten, am selben Tag und nach einem Umweg über eine andere Menge.
    /// </summary>
    [DatenbankFact]
    public async Task Eine_spaeter_freigegebene_Liste_ersetzt_den_Grund_und_bietet_den_Preis_an()
    {
        using var admin = db.Client();
        var kunde = T(await Post(admin, P, new { name = $"Beispiel Franken {Guid.NewGuid():N}", trotzdem = true }, HttpStatusCode.Created), "nummer")!;
        await db.AusfuehrenAsync($"update {{p}}partner.partner set waehrung = 'CHF' where nummer = '{kunde}'");
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, kunde, Zuschnitt([10]));
        Assert.Equal("CHF", T(a, "waehrung"));
        var damals = T(Zeile(a), "hinweis")!;
        Assert.Null(Zeile(a)["preis"]);
        Assert.DoesNotContain(Liste(a, "hinweise"), h => h["preiseNeu"]!.GetValue<bool>());

        var liste = await Post(admin, "/api/preise/listen", new
        {
            bezeichnung = "Blatt CHF",
            kunde,
            waehrung = "CHF",
            gueltigAb = Heute(),
            zeilen = new[] { new { werkstoff = "PE1000", sorte = "REIN", form = "Platte", dickeVon = 10, dickeBis = 60, basis = "KG", staffel = new[] { new { abMenge = 0m, preis = 7.00m } } } },
        }, HttpStatusCode.Created);
        await ListeFreigebenAsync(liste);

        void Angeboten(JsonNode x)
        {
            Assert.Contains(Liste(x, "hinweise"), h => h["preiseNeu"]!.GetValue<bool>() && T(h, "text")!.Contains("81,38", StringComparison.Ordinal));
            Assert.DoesNotContain(Liste(x, "hinweise"), h => T(h, "text")!.Contains(damals, StringComparison.Ordinal));
            Assert.Contains("inzwischen gibt es einen", T(Zeile(x), "hinweis"), StringComparison.Ordinal);
        }
        Angeboten(await Get(vertrieb, Pfad(a)));
        // Menge 11 und zurück auf 10: derselbe gesicherte Stand, kein alter Fehler.
        var e = Eingabe(a);
        Liste(Liste(e, "positionen")[0], "mengen")[0]["menge"] = 11;
        Assert.Equal(81.38m, D(Zeile(await Post(vertrieb, Pfad(a) + "/rechnen", e)), "preis"));
        Angeboten(await Get(vertrieb, Pfad(a)));

        a = await Post(vertrieb, Pfad(a) + "/preise", new { version = I(a, "version") });
        Assert.Equal((81.38m, 813.80m, null), (D(Zeile(a), "preis"), Netto(a)!.Value, T(Zeile(a), "hinweis")));
        Assert.DoesNotContain(Liste(a, "hinweise"), h => h["preiseNeu"]!.GetValue<bool>());

        // Welle 12: Am selben Tag wird der vorhandene Preis auf 7,50 je kg geändert: 11,625 × 7,50 = 87,1875 → 87,19; × 10 = 871,90.
        liste = await Post(admin, "/api/preise/listen", new
        {
            bezeichnung = "Blatt CHF neu",
            kunde,
            waehrung = "CHF",
            gueltigAb = Heute(),
            zeilen = new[] { new { werkstoff = "PE1000", sorte = "REIN", form = "Platte", dickeVon = 10, dickeBis = 60, basis = "KG", staffel = new[] { new { abMenge = 0m, preis = 7.50m } } } },
        }, HttpStatusCode.Created);
        await ListeFreigebenAsync(liste);
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal(81.38m, D(Zeile(a), "preis"));
        Assert.Contains(Liste(a, "hinweise"), h => h["preiseNeu"]!.GetValue<bool>() && T(h, "text")!.Contains("seit dem Holen geändert: Für 10 Stk gilt 87,19 statt 81,38", StringComparison.Ordinal));
        a = await Post(vertrieb, Pfad(a) + "/preise", new { version = I(a, "version") });
        Assert.Equal((87.19m, 871.90m), (D(Zeile(a), "preis"), Netto(a)!.Value));
        Assert.DoesNotContain(Liste(a, "hinweise"), h => h["preiseNeu"]!.GetValue<bool>());
    }

    /// <summary>In CHF gibt es keinen Vergleich mit dem Standardpreis in EUR: Eine zweite Person gibt die Liste frei.</summary>
    private async Task ListeFreigebenAsync(JsonNode liste)
    {
        using var zweite = db.Factory.AlsZweite(Systemrollen.Vertriebsleitung);
        await Post(zweite, $"/api/preise/listen/{T(liste, "id")}/freigeben", new { version = I(liste, "version") });
    }
}
