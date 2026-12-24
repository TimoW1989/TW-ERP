using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;
using UglyToad.PdfPig;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Angebot (Paket 2) gegen PostgreSQL: ohne Anfrage, Zuschnitt und Lagerartikel aus der Preisauskunft, Zuschläge und Mindestauftragswert, Alternativen, Mengenhinweis, Rezyklatvorgabe,
/// Nachkalkulation und Fristen. Alle Beträge sind mit den Demopreisen von Hand gerechnet: PE 1000 REIN 20 mm 6,80 €/kg, ab 100 kg 6,20; Kunde 100001 6,50; PE 500 3,60 und 0,15 €/kg Teuerung.
/// </summary>
public sealed partial class AngebotDatenbankTests
{
    /// <summary>1000 × 625 × 20 mm sind 12,5 dm³: PE 1000 mit 0,93 g/cm³ 11,625 kg, PE 500 mit 0,95 g/cm³ 11,875 kg.</summary>
    private static JsonObject Zuschnitt(int[] mengen, string sorte = "REIN", string werkstoff = "PE1000", string? oberflaeche = "Gehobelt", int laenge = 1000, int breite = 625) => new()
    {
        ["art"] = "Zuschnitt",
        ["werkstoff"] = werkstoff,
        ["sorte"] = sorte,
        ["oberflaeche"] = oberflaeche,
        ["laengeMm"] = laenge,
        ["breiteMm"] = breite,
        ["staerkeMm"] = 20,
        ["mengen"] = Stueck(mengen),
    };

    private static JsonArray Stueck(params int[] mengen) => [.. mengen.Select(m => (JsonNode)new JsonObject { ["menge"] = m })];

    private static Task<JsonNode> Telefon(HttpClient c, string? partner, params JsonObject[] positionen) =>
        Post(c, V, new { partner, kunde = partner is null ? "Anrufer GmbH" : null, positionen }, HttpStatusCode.Created);

    private static readonly System.Globalization.CultureInfo Deutsch = System.Globalization.CultureInfo.GetCultureInfo("de-DE");

    private static decimal? Netto(JsonNode a) => a["summe"]!["netto"]?.GetValue<decimal>();

    private static List<string> Zuschlaege(JsonNode a) => [.. Liste(a, "zuschlaege").Select(z => $"{T(z, "ort")}: {T(z, "text")}{(z["betrag"] is { } b ? $" = {b.GetValue<decimal>().ToString("0.00", Deutsch)}" : "")}".Replace('\u00a0', ' '))];

    private static JsonNode Zeile(JsonNode a, int position = 0, int zeile = 0) => Liste(Liste(a, "positionen")[position], "mengen")[zeile];

    private static async Task<string> Pdftext(HttpClient c, JsonNode a)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(U(Pfad(a) + "/vorschau")));
        return string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text)).Replace('\u00a0', ' ');
    }

    [DatenbankFact]
    public async Task Zuschnitt_am_Telefon_mit_Auffuellen_Toleranz_und_demselben_Betrag_im_PDF()
    {
        using var vertrieb = await Vertrieb();
        await Post(vertrieb, V, new { }, HttpStatusCode.BadRequest);
        await Post(vertrieb, V, new { partner = "199999" }, HttpStatusCode.BadRequest);
        var p = Zuschnitt([1]);
        (p["masstoleranzMm"], p["kante"]) = (2, "Gefast");
        var a = await Telefon(vertrieb, "100002", p);

        // 11,625 kg × 6,80 = 79,05; Mindestauftragswert dieses Kunden 150,00: 70,95 dazu.
        Assert.Equal((79.05m, 150.00m, 150.00m), (D(Zeile(a), "wert"), Netto(a)!.Value, D(a["summe"]!, "angebotswert")));
        Assert.Equal(["Summe: Mindermengenzuschlag (Mindestauftragswert 150,00 €) = 70,95"], Zuschlaege(a));
        Assert.Equal(("Demo Vertrieb", null, "30000001", "Zuschnitt aus Platte"), (T(a, "betreuer"), a["anfrage"], T(Liste(a, "positionen")[0], "artikel"), T(Liste(a, "positionen")[0], "bezeichnung")));
        Assert.StartsWith("Preisliste 500000/1", T(Zeile(a), "herkunft"), StringComparison.Ordinal);
        Assert.Contains("1000 × 625 (± 2) × 20 mm", string.Join('|', Liste(Liste(a, "positionen")[0], "belegzeilen")), StringComparison.Ordinal);

        // 4 Stück: 316,20, kein Zuschlag mehr. Nachlass 3 %: 79,05 × 0,97 = 76,6785 → 76,68 × 4 = 306,72.
        var e = Eingabe(a);
        Liste(e, "positionen")[0]["mengen"]![0]!["menge"] = 4;
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal((316.20m, 0), (Netto(a)!.Value, Zuschlaege(a).Count));
        e = Eingabe(a);
        Liste(e, "positionen")[0]["mengen"]![0]!["nachlass"] = 3;
        Assert.Equal(306.72m, Netto(await Post(vertrieb, Pfad(a) + "/rechnen", e)));

        // Zurück auf 1 Stück: Was am Bildschirm steht, steht im PDF, und Ausgeben friert es ein.
        Liste(e, "positionen")[0]["mengen"]![0]!["menge"] = 1;
        Liste(e, "positionen")[0]["mengen"]![0]!["nachlass"] = null;
        a = await Put(vertrieb, Pfad(a), e);
        var text = await Pdftext(vertrieb, a);
        Assert.All(["79,05 €", "70,95 €", "150,00 €", "Summe der Positionen", "Mindermengenzuschlag", "(± 2)", "Neuware", "Kanten gefast"], x => Assert.Contains(x, text, StringComparison.Ordinal));
        Assert.DoesNotContain("500000", text, StringComparison.Ordinal);
        a = await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") });
        Assert.Equal(150.00m, Netto(a));
        var v2 = await Post(vertrieb, Pfad(a) + "/version", new { version = I(a, "version") }, HttpStatusCode.Created);
        Assert.Equal((150.00m, "30000001", 2m, 79.05m), (Netto(v2)!.Value, T(Liste(v2, "positionen")[0], "artikel"), D(Liste(v2, "positionen")[0], "masstoleranzMm"), D(Zeile(v2), "preis")));
    }

    /// <summary>
    /// 10 Stück sind 116,25 kg, ab 100 kg 6,20 €/kg: 11,625 × 6,20 = 72,075 → 72,08, zusammen 720,80. 6 Stück sind 69,75 kg zu 6,80 €/kg: 79,05, zusammen 474,30.
    /// Ein Stück kostet 79,05; dem Kunden 100002 fehlen 70,95 am Mindestauftragswert von 150,00.
    /// </summary>
    [DatenbankFact]
    public async Task Weniger_Zuschnitte_als_angeboten_gelten_zum_Listenpreis_mit_Bestaetigung()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, "100002", Zuschnitt([10]));
        Assert.Equal((72.08m, 720.80m), (D(Zeile(a), "preis"), D(Zeile(a), "wert")));
        a = await Ausgeben(vertrieb, a);
        Task<JsonNode> Pruefe(decimal menge) => Post(vertrieb, Pfad(a) + "/annahme/pruefen", new { positionen = new[] { new { position = 10, menge } } });
        object Bestellung(string? grund, params string[] gesehen) => new { version = I(a, "version"), bestellnummer = "T-6", bestelldatum = Heute(), positionen = new[] { new { position = 10, menge = 6 } }, geseheneWarnungen = gesehen, entscheidung = grund };

        var ganz = await Pruefe(10);
        Assert.Equal((720.80m, 0, null), (D(ganz, "wert"), Liste(ganz, "warnungen").Count, T(ganz, "mindermenge")));
        var eins = await Pruefe(1);
        Assert.Equal("Der Warenwert 79,05 € liegt unter dem Mindestauftragswert 150,00 € des Kunden. Dazu kommen 70,95 € Mindermengenzuschlag.", T(eins, "mindermenge")!.Replace('\u00a0', ' '));
        var sechs = await Pruefe(6);
        Assert.Equal((474.30m, 79.05m, null), (D(sechs, "wert"), D(Liste(sechs, "positionen").Single(), "preis"), T(sechs, "mindermenge")));
        var warnung = Assert.Single(Liste(sechs, "warnungen"));
        Assert.Equal(("6 statt 10 Stk: Der Preis ist 79,05 € statt 72,08 € je Stk.", true), (T(warnung, "text")!.Replace('\u00a0', ' '), warnung["nurBestaetigen"]!.GetValue<bool>()));

        // Der Demokunde hat eine Auftragssperre: Die verlangt einen Grund, der Preis nur die Bestätigung (docs/konzepte/angebot.md, Abschnitt 7).
        var teil = T(warnung, "schluessel")!;
        var offen = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung("Rücksprache", "sperre"), HttpStatusCode.BadRequest);
        Assert.Equal(["sperre", teil], Liste(offen, "warnungen").Select(w => T(w, "schluessel")));
        await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(null, "sperre", teil), HttpStatusCode.BadRequest);
        a = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung("Rücksprache", "sperre", teil));
        Assert.Equal(("Angenommen", 474.30m, 79.05m, 6m), (T(a, "status"), D(a["abschluss"]!, "wert"), D(Liste(a, "positionen")[0]["antwort"]!, "preis"), D(Liste(a, "positionen")[0]["antwort"]!, "menge")));
        // Das Angebot selbst bleibt, wie es beim Kunden liegt; wieder geöffnet, ist der Preis für 6 Stück weg.
        Assert.Equal((720.80m, 1), (D(Zeile(a), "wert"), Liste(Liste(a, "positionen")[0], "mengen").Count));
        a = await Post(vertrieb, Pfad(a) + "/oeffnen", new { version = I(a, "version"), grund = "Test" });
        await Post(vertrieb, Pfad(a) + "/annahme", Bestellung("Rücksprache", "sperre"), HttpStatusCode.BadRequest);

        // Ohne Sperre genügt die Bestätigung.
        a = await Telefon(vertrieb, null, Zuschnitt([10]));
        var mitAnschrift = Eingabe(a);
        (mitAnschrift["anschrift"], mitAnschrift["zahlungsbedingung"], mitAnschrift["lieferbedingung"]) = ("Beispielweg 1\n12345 Musterstadt", "30 Tage netto", "ab Werk");
        a = await Ausgeben(vertrieb, await Put(vertrieb, Pfad(a), mitAnschrift));
        await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(null), HttpStatusCode.BadRequest);
        a = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(null, teil));
        Assert.Equal((474.30m, null), (D(a["abschluss"]!, "wert"), T(a["abschluss"], "entscheidung")));
        Assert.Contains((await Get(vertrieb, Pfad(a) + "/aenderungen")).AsArray(), x => Liste(x!, "felder").Any(f => T(f, "neu")?.Contains("Angenommen, bestätigt", StringComparison.Ordinal) == true));
    }

    /// <summary>72,08 € mit 6 % sind 67,7552 → 67,76 €; zurückgerechnet wären es 5,99 %.</summary>
    [DatenbankFact]
    public async Task Meldungen_nennen_den_Grund_und_den_eingegebenen_Nachlass()
    {
        using var vertrieb = await Vertrieb();
        var p = Zuschnitt([10]);
        p["mengen"]![0]!["nachlass"] = 6;
        var a = await Telefon(vertrieb, "100002", p);
        if (D(Zeile(a), "preis") != 67.76m)
        {
            var e = Eingabe(a);
            Liste(e, "positionen")[0]["mengen"]![0]!["nachlass"] = 6;
            a = await Put(vertrieb, Pfad(a), e);
        }
        Assert.Equal((67.76m, 6m), (D(Zeile(a), "preis"), D(a["abweichung"]!, "groesste")));

        a = await Telefon(vertrieb, "100002", Zuschnitt([1], oberflaeche: null));
        var fehlt = string.Join('|', Hinweise(a).Where(h => h.StartsWith("Fehlt", StringComparison.Ordinal)));
        Assert.Contains("Oberfläche", fehlt, StringComparison.Ordinal);
        Assert.DoesNotContain("nachkalkulieren", fehlt, StringComparison.Ordinal);
    }

    /// <summary>
    /// 1000 × 625 mm: aus 20 mm 11,625 kg × 6,80 = 79,05 €, aus 25 mm 10 × 6,25 × 0,25 dm = 15,625 dm³ × 0,93 = 14,53125 kg × 6,80 = 98,8125 → 98,81 €. Kunde 100002 ergänzt auf 150,00 €.
    /// </summary>
    [DatenbankFact]
    public async Task Andere_Dickentoleranz_verlangt_die_Wahl_der_Platte_und_rechnet_mit_ihr()
    {
        using var vertrieb = await Vertrieb();
        static string Zeilen(JsonNode x) => string.Join('|', Liste(Liste(x, "positionen")[0], "belegzeilen"));
        static string Wahl(JsonNode x) => Liste(x, "positionen")[0]["dickenwahl"] is { } w
            ? $"{(w["offen"]!.GetValue<bool>() ? "offen" : "gewählt")}: {string.Join(", ", Liste(w, "dicken").Select(d => $"{D(d, "dickeMm").ToString("0.##", Deutsch)} = {D(d, "preis").ToString("0.00", Deutsch)}{(d["gewaehlt"]!.GetValue<bool>() ? "*" : "")}"))}" : "";

        // Die nächste vorhandene Dicke über 20 mm.
        using var admin = db.Client();
        await Post(admin, "/api/material/artikel", new { vorlage = "pressplatte", bezeichnung = "Platte PE 1000 25 mm", werkstoff = "PE1000", sorte = "REIN", farbe = "natur", mass1 = 25, laenge = 2000, breite = 1000, basiseinheit = "KG", lagereinheit = "STK" }, HttpStatusCode.Created);

        // Ohne eigene Toleranz gilt die Vorgabe, und niemand wird gefragt; auch dann nicht, wenn jemand sie ausschreibt.
        var a = await Telefon(vertrieb, "100002", Zuschnitt([1]));
        Assert.Contains("1000 × 625 (DIN ISO 2768-m) × 20 mm ± 0,2", Zeilen(a), StringComparison.Ordinal);
        Assert.Equal("", Wahl(a));
        async Task<JsonNode> Aendere(JsonNode x, params (string Feld, JsonNode? Wert)[] felder)
        {
            var e = Eingabe(x);
            foreach (var (feld, wert) in felder)
            {
                Liste(e, "positionen")[0][feld] = wert;
            }
            return await Put(vertrieb, Pfad(x), e);
        }
        a = await Aendere(a, ("dickentoleranzMm", 0.2m));
        Assert.Equal("", Wahl(a));

        // −0/+0,5: Beide Preise stehen da, das Ausgeben wartet auf die Wahl.
        a = await Aendere(a, ("dickentoleranzMm", 0.5m), ("dickentoleranzMinusMm", 0m));
        Assert.Contains("× 20 mm −0/+0,5", Zeilen(a), StringComparison.Ordinal);
        Assert.Equal(("offen: 20 = 79,05, 25 = 98,81", 79.05m), (Wahl(a), D(Zeile(a), "wert")));
        Assert.Contains(Hinweise(a), h => h.StartsWith("Fehlt", StringComparison.Ordinal) && h.Contains("Dicke der Platte", StringComparison.Ordinal));
        await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") }, HttpStatusCode.BadRequest);

        // Auch die übliche Platte ist eine Wahl; mit der dickeren bleibt das Endmaß 20 mm, nur der Preis ist ein anderer.
        a = await Aendere(a, ("ausgangsdickeMm", 20));
        Assert.Equal(("gewählt: 20 = 79,05*, 25 = 98,81", 79.05m), (Wahl(a), D(Zeile(a), "wert")));
        a = await Aendere(a, ("ausgangsdickeMm", 25));
        Assert.Equal(("gewählt: 20 = 79,05, 25 = 98,81*", 98.81m, 150.00m), (Wahl(a), D(Zeile(a), "wert"), Netto(a)!.Value));
        Assert.Contains("× 20 mm −0/+0,5", Zeilen(a), StringComparison.Ordinal);
        Assert.DoesNotContain(Hinweise(a), h => h.Contains("Dicke der Platte", StringComparison.Ordinal));
        var text = await Pdftext(vertrieb, a);
        Assert.All(["98,81 €", "−0/+0,5", "2768-m"], x => Assert.Contains(x, text, StringComparison.Ordinal));
        Assert.DoesNotContain("79,05", text, StringComparison.Ordinal);

        // Die Vorgabe ist pflegbar; Ausgegebenes bleibt, eine neue Version nimmt beide Seiten der Toleranz mit.
        a = await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") });
        var offen = await Telefon(vertrieb, "100002", Zuschnitt([1]));
        const string Vorgaben = "/api/material/toleranzen";
        var alt = await Get(admin, Vorgaben);
        await Put(admin, Vorgaben, new { gehobelt = new { minusMm = 0, plusMm = 0 }, version = I(alt, "version") }, HttpStatusCode.BadRequest);
        await Put(vertrieb, Vorgaben, new { version = I(alt, "version") }, HttpStatusCode.Forbidden);
        var neu = await Put(admin, Vorgaben, new { gehobelt = new { minusMm = 0, plusMm = 0.5m }, laengeBreite = "DIN ISO 2768-f", version = I(alt, "version") });
        try
        {
            await Put(admin, Vorgaben, new { version = I(alt, "version") }, HttpStatusCode.Conflict);
            Assert.Contains("1000 × 625 (DIN ISO 2768-m) × 20 mm −0/+0,5", Zeilen(await Get(vertrieb, Pfad(a))), StringComparison.Ordinal);
            Assert.Contains("1000 × 625 (DIN ISO 2768-f) × 20 mm −0/+0,5", Zeilen(await Get(vertrieb, Pfad(offen))), StringComparison.Ordinal);
            var v2 = await Post(vertrieb, Pfad(a) + "/version", new { version = I(a, "version") }, HttpStatusCode.Created);
            Assert.Equal((0.5m, 0m, 25m, ""), (D(Liste(v2, "positionen")[0], "dickentoleranzMm"), D(Liste(v2, "positionen")[0], "dickentoleranzMinusMm"), D(Liste(v2, "positionen")[0], "ausgangsdickeMm"), Wahl(v2)));
        }
        finally
        {
            neu = await Put(admin, Vorgaben, new { version = I(neu, "version") });
        }
        Assert.Equal((0.2m, 4m, "DIN ISO 2768-m"), (D(neu["gehobelt"]!, "plusMm"), D(neu["pressblank"]!, "plusMm"), T(neu, "laengeBreite")));
    }

    /// <summary>Ganze gehobelte Platten: die Toleranz richtet sich nach der Dicke, je Position lässt sie sich ändern, und gedruckt wird, was gilt.</summary>
    [DatenbankFact]
    public async Task Ganze_gehobelte_Platte_nennt_die_Toleranz_ihrer_Dicke()
    {
        const string Vorgaben = "/api/material/toleranzen";
        using var admin = db.Client();
        using var vertrieb = await Vertrieb();
        static string Zeilen(JsonNode x, int i) => string.Join('|', Liste(Liste(x, "positionen")[i], "belegzeilen"));
        async Task<JsonObject> Platte(decimal dicke, string oberflaeche)
        {
            var p = await Post(admin, "/api/material/artikel", new { vorlage = "pressplatte", bezeichnung = $"Staffelplatte {oberflaeche} {dicke.ToString(Deutsch)} mm", werkstoff = "PE1000", sorte = "REIN", farbe = "blau", oberflaeche, mass1 = dicke, laenge = 1990, breite = 990, basiseinheit = "KG", lagereinheit = "STK" }, HttpStatusCode.Created);
            return new() { ["art"] = "Artikel", ["artikel"] = T(p, "nummer"), ["mengen"] = Stueck(1) };
        }
        // Alle ohne eigenen Preis je Stück: Es geht um die Angaben, nicht um Beträge.
        var a = await Telefon(vertrieb, "100002", await Platte(30, "Gehobelt"), await Platte(30.1m, "Gehobelt"), await Platte(120, "Gehobelt"), await Platte(120.1m, "Gehobelt"), await Platte(30, "Pressblank"));
        string[] erwartet = ["30 mm ± 0,2", "30,1 mm ± 0,3", "120 mm ± 0,3", "120,1 mm ± 0,5", "30 mm −0/+4"];
        Assert.All(erwartet.Index(), x => Assert.Contains(x.Item, Zeilen(a, x.Index), StringComparison.Ordinal));
        Assert.Equal((0.3m, 0.3m), (D(Liste(a, "positionen")[2]["dickenvorgabe"]!, "minusMm"), D(Liste(a, "positionen")[2]["dickenvorgabe"]!, "plusMm")));

        // Eine Position anders vereinbart; die Vorgabe bleibt daneben sichtbar, und die neue Version nimmt den Wert mit.
        var e = Eingabe(a);
        (Liste(e, "positionen")[2]["dickentoleranzMm"], Liste(e, "positionen")[2]["dickentoleranzMinusMm"]) = (1, 0);
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Contains("120 mm −0/+1", Zeilen(a, 2), StringComparison.Ordinal);
        Assert.Equal(0.3m, D(Liste(a, "positionen")[2]["dickenvorgabe"]!, "plusMm"));
        var text = await Pdftext(vertrieb, a);
        Assert.All(["± 0,2", "± 0,5", "−0/+1", "−0/+4"], x => Assert.Contains(x, text, StringComparison.Ordinal));

        // Andere Artikel haben keine Dickentoleranz.
        var b = await Telefon(vertrieb, "100002", new JsonObject { ["art"] = "Artikel", ["artikel"] = "70000001", ["mengen"] = Stueck(10) });
        e = Eingabe(b);
        Liste(e, "positionen")[0]["dickentoleranzMm"] = 0.2m;
        Assert.Contains("nur bei Platten", (await Put(vertrieb, Pfad(b), e, HttpStatusCode.BadRequest)).ToString(), StringComparison.Ordinal);

        // OMB1: Grenzen und Werte pflegt, wer es darf; eine verdrehte Grenze nennt ihr Feld.
        static object Staffel(int duennBis, decimal mittel) => new { duenn = new { minusMm = 0.2m, plusMm = 0.2m }, mittel = new { minusMm = mittel, plusMm = mittel }, dick = new { minusMm = 0.5m, plusMm = 0.5m }, duennBisMm = duennBis, mittelBisMm = 120 };
        var alt = await Get(admin, Vorgaben);
        await Put(vertrieb, Vorgaben, new { platte = Staffel(30, 0.4m), version = I(alt, "version") }, HttpStatusCode.Forbidden);
        Assert.NotNull((await Put(admin, Vorgaben, new { platte = Staffel(120, 0.4m), version = I(alt, "version") }, HttpStatusCode.BadRequest))["errors"]!["platte.mittelBisMm"]);
        var neu = await Put(admin, Vorgaben, new { platte = Staffel(29, 0.4m), version = I(alt, "version") });
        try
        {
            await Put(admin, Vorgaben, new { platte = Staffel(29, 0.4m), version = I(alt, "version") }, HttpStatusCode.Conflict);
            Assert.Contains("30 mm ± 0,4", Zeilen(await Get(vertrieb, Pfad(a)), 0), StringComparison.Ordinal);
        }
        finally
        {
            neu = await Put(admin, Vorgaben, new { version = I(neu, "version") });
        }
        Assert.Equal((30m, 120m, 0.3m), (D(neu["platte"]!, "duennBisMm"), D(neu["platte"]!, "mittelBisMm"), D(neu["platte"]!["mittel"]!, "plusMm")));
    }

    [DatenbankFact]
    public async Task Teuerung_Staffel_Artikel_und_Kunde_ohne_Stammsatz()
    {
        using var vertrieb = await Vertrieb();
        // PE 500: 11,875 kg × 3,60 = 42,75; 10 Stk 427,50; 118,75 kg × 0,15 = 17,8125 → 17,81; netto 445,31.
        var a = await Telefon(vertrieb, "100002", Zuschnitt([10], "Schwarz-Bunt", "PE500", null));
        Assert.Equal((427.50m, 445.31m), (D(a, "positionssumme"), Netto(a)!.Value));
        Assert.Equal(["Summe: Materialteuerungszuschlag 0,15 € je kg zu Position 10 = 17,81"], Zuschlaege(a));

        // Staffel 1 und 10 Stk: 79,05 und (116,25 kg ab 100 kg) 11,625 × 6,20 = 72,075 → 72,08 × 10 = 720,80. Keine Summe, die Regel steht als Satz da.
        a = await Telefon(vertrieb, "100002", Zuschnitt([1, 10]));
        Assert.Equal([79.05m, 720.80m], Liste(Liste(a, "positionen")[0], "mengen").Select(z => D(z, "wert")));
        Assert.Equal((null, 720.80m), (Netto(a), D(a["summe"]!, "angebotswert")));
        Assert.Equal("Text: Mindestauftragswert 150,00 € netto: Liegt der Warenwert darunter, berechnen wir die Differenz als Mindermengenzuschlag.", Assert.Single(Zuschlaege(a)));
        Assert.Contains("Mindestauftragswert 150,00 € netto", await Pdftext(vertrieb, a), StringComparison.Ordinal);

        // Lagerartikel: 10 × 14,50 = 145,00; 500 Stk zu 11,80 je 100 = 59,00; Summe 204,00.
        a = await Telefon(vertrieb, "100002", new() { ["art"] = "Artikel", ["artikel"] = "40000001", ["mengen"] = Stueck(10) }, new() { ["art"] = "Artikel", ["artikel"] = "70000001", ["mengen"] = Stueck(500) });
        Assert.Equal([(14.50m, 1, 145.00m), (11.80m, 100, 59.00m)], Liste(a, "positionen").Select(p => Liste(p, "mengen")[0]).Select(z => (D(z, "preis"), I(z, "preiseinheit"), D(z, "wert"))));
        Assert.Equal(204.00m, Netto(a));

        // Ohne Stammsatz gilt der Standardpreis und kein Mindestauftragswert. Mit dem Kunden 100001 gelten seine Preise: 11,625 × 6,50 = 75,5625 → 75,56; auf 250,00 fehlen 174,44.
        a = await Telefon(vertrieb, null, Zuschnitt([1]));
        Assert.Equal((79.05m, "Anrufer GmbH", null), (Netto(a)!.Value, T(a, "kunde"), a["partner"]));
        a = await Post(vertrieb, Pfad(a) + "/kundendaten", new { version = I(a, "version"), partner = "100001" });
        Assert.Equal(("100001", 75.56m, 250.00m), (T(a, "partner"), D(Zeile(a), "wert"), Netto(a)!.Value));
        Assert.Equal("Summe: Mindermengenzuschlag (Mindestauftragswert 250,00 €) = 174,44", Assert.Single(Zuschlaege(a)));
    }

    [DatenbankFact]
    public async Task Zeichnungsteil_mit_Zuschnitt_und_Alternative_zaehlt_die_Alternative_nicht()
    {
        var (a, _, _) = await Fertig("ZA");
        using var vertrieb = await Vertrieb();
        var e = Eingabe(a);
        var positionen = e["positionen"]!.AsArray();
        // Teil: nur 50 Stk mit 3 %: 34,16 × 5 = 170,80; Werkzeug 132,00.
        positionen[0]!["mengen"]!.AsArray().RemoveAt(2);
        positionen[0]!["mengen"]!.AsArray().RemoveAt(0);
        positionen[0]!["mengen"]![0]!["nachlass"] = 3;
        // Zuschnitt 4 × 75,56 = 302,24; als Alternative dazu pressblank zum selben Preis.
        positionen.Add(Zuschnitt([4]));
        var alternative = Zuschnitt([4], oberflaeche: "Pressblank");
        (alternative["zaehlweise"], alternative["zu"]) = ("Alternative", 2);
        positionen.Add(alternative);
        a = await Put(vertrieb, Pfad(a), e);
        // 170,80 + 132,00 + 302,24 = 605,04.
        Assert.Equal((605.04m, 605.04m), (Netto(a)!.Value, D(a["summe"]!, "angebotswert")));
        var p = Liste(a, "positionen");
        Assert.Equal((T(p[2], "id"), "Alternative", false, "30000005"), (T(p[3], "bezug"), T(p[3], "zaehlweise"), p[3]["zaehlt"]!.GetValue<bool>(), T(p[3], "artikel")));
        var text = await Pdftext(vertrieb, a);
        Assert.All(["Alternative zu Pos. 30", "605,04 €", "(302,24 €)", "nicht in der Summe", "pressblank"], x => Assert.Contains(x, text, StringComparison.Ordinal));

        // Ohne oder mit falscher Hauptposition gibt es keine Alternative.
        foreach (var zu in new int?[] { null, 1, 3, 9 })
        {
            e = Eingabe(a);
            e["positionen"]![3]!["zu"] = zu;
            Assert.NotNull((await Put(vertrieb, Pfad(a), e, HttpStatusCode.BadRequest))["errors"]!["positionen[3].zaehlweise"]);
        }
        // Auf Wunsch geht auch ohne Hauptposition.
        e["positionen"]![3]!["zaehlweise"] = "Optional";
        e["positionen"]![3]!["zu"] = null;
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal((605.04m, null), (Netto(a)!.Value, Liste(a, "positionen")[3]["bezug"]));
        a = await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") });
        var v2 = await Post(vertrieb, Pfad(a) + "/version", new { version = I(a, "version") }, HttpStatusCode.Created);
        Assert.Equal((605.04m, "Optional"), (Netto(v2)!.Value, T(Liste(v2, "positionen")[3], "zaehlweise")));
    }

    [DatenbankFact]
    public async Task Mengenhinweis_nur_fuer_den_Vertrieb_nie_im_Beleg_und_mit_Nachlass()
    {
        using var vertrieb = await Vertrieb();
        // 500 × 300 × 20: 2,79 kg. 35 Stk = 97,65 kg zu 18,97 = 663,95; 36 Stk = 100,44 kg zu 17,30 = 622,80: 41,15 weniger.
        var a = await Telefon(vertrieb, "100002", Zuschnitt([35], laenge: 500, breite: 300));
        Assert.Equal((663.95m, 36m), (D(Zeile(a), "wert"), D(Zeile(a)["vorschlag"]!, "menge")));
        Assert.Equal("36 statt 35 Stk kosten insgesamt 41,15 EUR weniger.", T(Zeile(a)["vorschlag"], "text"));
        // Mit 5 %: 18,02 × 35 = 630,70; 16,44 × 36 = 591,84: 38,86 weniger. Bei einem Preis von Hand weiß es niemand.
        var e = Eingabe(a);
        Liste(e, "positionen")[0]["mengen"]![0]!["nachlass"] = 5;
        var gerechnet = await Post(vertrieb, Pfad(a) + "/rechnen", e);
        Assert.Contains("38,86", T(Zeile(gerechnet)["vorschlag"], "text"), StringComparison.Ordinal);
        (Liste(e, "positionen")[0]["mengen"]![0]!["nachlass"], Liste(e, "positionen")[0]["mengen"]![0]!["preis"]) = (null, 18m);
        Assert.Null(Zeile(await Post(vertrieb, Pfad(a) + "/rechnen", e))["vorschlag"]);

        var text = await Pdftext(vertrieb, a);
        Assert.All(["41,15", "weniger", "36 statt"], x => Assert.DoesNotContain(x, text, StringComparison.Ordinal));
        // Der Kalkulator ändert keine Angebote, ohne Recht auf Preislisten fehlt auch die Herkunft.
        using var kalkulator = await Kalkulator();
        Assert.Null(Zeile(await Get(kalkulator, Pfad(a)))["vorschlag"]);
        using var ohne = db.Factory.MitBerechtigungen("angebot.angebot.sehen", "angebot.angebot.aendern", "angebot.preis.aendern");
        var blind = await Get(ohne, Pfad(a));
        Assert.Equal((null, null, 663.95m), (Zeile(blind)["vorschlag"], Zeile(blind)["herkunft"], D(Zeile(blind), "wert")));
        // Und wer sie nicht sehen darf, bekommt über das Angebot keinen neuen Listenpreis; der vorhandene bleibt.
        e = Eingabe(blind);
        Assert.Equal(663.95m, D(Zeile(await Post(ohne, Pfad(a) + "/rechnen", e)), "wert"));
        Liste(e, "positionen")[0]["mengen"]![0]!["menge"] = 36;
        Assert.Null(Zeile(await Post(ohne, Pfad(a) + "/rechnen", e))["preis"]);
        // Übernommen: 622,80.
        e = Eingabe(a);
        Liste(e, "positionen")[0]["mengen"]![0]!["menge"] = 36;
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal((622.80m, null), (Netto(a)!.Value, Zeile(a)["vorschlag"]));
    }

    [DatenbankFact]
    public async Task Mindestauftragswert_sieht_nur_wer_Konditionen_sehen_darf()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, "100002", Zuschnitt([1]));
        using var ohne = db.Factory.MitBerechtigungen("angebot.angebot.sehen", "preise.liste.sehen");
        var blind = await Get(ohne, Pfad(a));
        Assert.Equal((0, true, 150.00m), (Zuschlaege(blind).Count, blind["zuschlagVerdeckt"]!.GetValue<bool>(), Netto(blind)!.Value));
        Assert.False(a["zuschlagVerdeckt"]!.GetValue<bool>());
    }

    [DatenbankFact]
    public async Task Rezyklat_warnt_den_Kunden_der_keines_will_und_sperrt_nicht()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, "100001", Zuschnitt([10], "Schwarz", oberflaeche: null), Zuschnitt([4]), new() { ["art"] = "Artikel", ["artikel"] = "30000002", ["mengen"] = Stueck(20) });
        var warnungen = Hinweise(a).Where(h => h.Contains("Regenerat", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, warnungen.Count);
        Assert.StartsWith("Warnung: Position 10: Vorgabe", warnungen[0], StringComparison.Ordinal);
        Assert.Contains("Neuware", warnungen[0], StringComparison.Ordinal);
        Assert.StartsWith("Warnung: Position 30: Vorgabe", warnungen[1], StringComparison.Ordinal);
        Assert.DoesNotContain(Hinweise(await Telefon(vertrieb, "100002", Zuschnitt([10], "Schwarz", oberflaeche: null))), h => h.Contains("Vorgabe", StringComparison.Ordinal));
        // Vorgegebene Dicke ohne Platte: Ob es Neuware ist, muss jemand sagen, sonst gibt es keinen Beleg.
        var dick = Zuschnitt([4]);
        dick["ausgangsdickeMm"] = 25;
        a = await Telefon(vertrieb, "100001", dick);
        Assert.Contains(Hinweise(a), h => h.StartsWith("Fehlt:", StringComparison.Ordinal) && h.Contains("Neuware oder Regenerat", StringComparison.Ordinal));
        Assert.Contains(Hinweise(a), h => h.StartsWith("Warnung: Position 10: Vorgabe", StringComparison.Ordinal));
    }

    /// <summary>„Neuware“ ist bindend: Aus der Sorte Schwarz (Regenerat) gibt es dafür keine Platte, also keinen Preis und keinen Beleg, auch nicht mit einem Preis von Hand.</summary>
    [DatenbankFact]
    public async Task Verlangte_Neuware_nimmt_nie_Regenerat_und_bietet_die_passende_Platte_an()
    {
        using var vertrieb = await Vertrieb();
        var schwarz = Zuschnitt([4], "Schwarz");
        schwarz["rezyklat"] = "Neuware";
        var a = await Telefon(vertrieb, "100002", schwarz);
        var p = Liste(a, "positionen")[0];
        Assert.Equal((null, null), (Zeile(a)["preis"], p["artikel"]));
        Assert.Contains(Hinweise(a), h => h == "Fehlt: Preis fehlt bei Position 10: Die Sorte Schwarz ist Regenerat, verlangt ist Neuware.");
        Assert.DoesNotContain("Regenerat ·", string.Join('|', Liste(p, "belegzeilen")), StringComparison.Ordinal);
        var v = p["plattenvorschlag"]!;
        Assert.Equal(("30000001", "REIN", "Neuware"), (T(v, "platte"), T(v, "sorte"), T(v, "rezyklat")));

        // Ein Preis von Hand hebt den Widerspruch nicht auf.
        var e = Eingabe(a);
        (Liste(e, "positionen")[0]["mengen"]![0]!["preis"], Liste(e, "positionen")[0]["preisgrund"]) = (50, "Telefon");
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Contains("Neuware (verlangt, die Sorte Schwarz ist Regenerat)", (await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") }, HttpStatusCode.BadRequest)).ToString(), StringComparison.Ordinal);

        // Der Vorschlag trägt: 11,625 kg × 6,80 = 79,05; × 4 = 316,20.
        e = Eingabe(a);
        (Liste(e, "positionen")[0]["sorte"], Liste(e, "positionen")[0]["farbe"], Liste(e, "positionen")[0]["mengen"]![0]!["preis"]) = (T(v, "sorte"), T(v, "farbe"), null);
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal((316.20m, "30000001", null), (Netto(a)!.Value, T(Liste(a, "positionen")[0], "artikel"), Liste(a, "positionen")[0]["plattenvorschlag"]));
        await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") });

        // Umgekehrt genauso; ohne Vorgabe bleibt alles wie bisher.
        var rein = Zuschnitt([4]);
        rein["rezyklat"] = "Rezyklat";
        a = await Telefon(vertrieb, "100002", rein);
        Assert.Equal((null, "30000003"), (Zeile(a)["preis"], T(Liste(a, "positionen")[0]["plattenvorschlag"], "platte")));
        Assert.Equal("30000003", T(Liste(await Telefon(vertrieb, "100002", Zuschnitt([4], "Schwarz")), "positionen")[0], "artikel"));

        // Aus der Zeit davor: Neuware verlangt, Regeneratplatte mit Preis gespeichert. Ausgeben lässt sich das nicht mehr.
        a = await Telefon(vertrieb, "100002", Zuschnitt([4], "Schwarz"));
        await db.AusfuehrenAsync($"update {{p}}angebot.position set rezyklat = 'Neuware' where angebot_id = '{T(a, "id")}'");
        Assert.Contains("Neuware (verlangt, die Platte 30000003 ist Regenerat)", (await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") }, HttpStatusCode.BadRequest)).ToString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Preis_bleibt_stehen_bis_ihn_jemand_neu_holt()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, "100002", Zuschnitt([4]));
        // Als wäre der Preis gestern zu 70,00 geholt worden.
        await db.AusfuehrenAsync($$"""
            update {p}angebot.mengenzeile set grundpreis = 70, ausgangspreis = 70, preis = 70, wert = 280, preisstand = jsonb_set(preisstand, '{stichtag}', '"2026-01-02"') where angebot_id = '{{T(a, "id")}}'
            """);
        await db.AusfuehrenAsync($"update {{p}}angebot.angebot set netto = 280 where id = '{T(a, "id")}'");
        a = await Get(vertrieb, Pfad(a));
        Assert.Contains(Liste(a, "hinweise"), h => h["preiseNeu"]!.GetValue<bool>() && T(h, "text")!.EndsWith("gilt für 4 Stk 79,05 statt 70,00.", StringComparison.Ordinal));
        a = await Put(vertrieb, Pfad(a), Eingabe(a));
        Assert.Equal(280.00m, Netto(a));
        a = await Post(vertrieb, Pfad(a) + "/preise", new { version = I(a, "version") });
        Assert.Equal((316.20m, 0), (Netto(a)!.Value, Liste(a, "hinweise").Count(h => h["preiseNeu"]!.GetValue<bool>())));
    }

    [DatenbankFact]
    public async Task Neue_Mengen_der_Anfrage_kommen_mit_einer_neuen_Version_und_behalten_den_Nachlass()
    {
        var (a, mappe, k) = await Fertig("NM");
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var e = Eingabe(a);
        foreach (var z in Liste(Liste(e, "positionen")[0], "mengen"))
        {
            z["nachlass"] = 10;
        }
        a = await Put(vertrieb, Pfad(a), e);
        // 10 % liegen über der Grenze von 5 %: erst die Freigabe.
        using (var freigeber = db.Client())
        {
            a = await Entscheiden(freigeber, await Anfordern(vertrieb, a), true);
        }
        a = await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") });

        // Der Kunde will 80 und 200 statt 10, 50 und 200.
        mappe = await Mappe(vertrieb, mappe);
        int[] neu = [80, 200];
        await Put(vertrieb, $"{N}/{T(mappe, "id")}", new { version = I(mappe, "version"), kopf = new { kunde = T(mappe, "kunde"), partner = "100001", kundenreferenz = T(mappe, "kundenreferenz"), staffelmengen = neu, hauptmenge = 80 } });
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal("In der Anfrage geändert, noch nicht nachkalkuliert: Mengen 10 / 50 / 200 Stk → 80 / 200 Stk.", T(Liste(a, "positionen")[0], "nachkalkulation"));

        var v2 = await Post(kalkulator, $"{K}/{T(k, "id")}/neue-version", new { version = I(k, "version"), grund = "Neue Mengen" }, HttpStatusCode.Created);
        var auftrag = v2["auftrag"]!.DeepClone();
        auftrag["staffelmengen"] = new JsonArray(80, 200);
        v2 = await Put(kalkulator, $"{K}/{T(v2, "id")}", new { version = I(v2, "version"), auftrag });
        await Freigeben(kalkulator, v2);

        // Das ausgegebene Angebot bleibt, meldet aber die neue Fassung.
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal(("Freigegeben", 1), (T(a, "status"), I(Liste(a, "positionen")[0], "kalkulationsversion")));
        Assert.StartsWith("neuere Version 2 verfügbar", T(Liste(a, "positionen")[0]["neuer"], "text"), StringComparison.Ordinal);
        var b = await Post(vertrieb, Pfad(a) + "/version", new { version = I(a, "version"), grund = "Neue Mengen", neueKalkulation = true }, HttpStatusCode.Created);
        var zeilen = Liste(Liste(b, "positionen")[0], "mengen");
        // 80 Stk: (86,40 + 30 + 80) × 1,15 × 1,12 ÷ 0,98 = 258,1257 €, je 10 32,27; 200 Stk: 586,1714, je 10 29,31. − 10 %: 29,043 → 29,04 und 26,379 → 26,38. × 8 = 232,32; × 20 = 527,60.
        Assert.Equal([(80m, 232.32m), (200m, 527.60m)], zeilen.Select(z => (D(z, "menge"), D(z, "wert"))));
        Assert.All(zeilen, z => Assert.Equal(10m, D(z, "nachlass")));
        Assert.All(Liste(b, "positionen"), p => Assert.Equal((2, null, null), (I(p, "kalkulationsversion"), p["neuer"], p["nachkalkulation"])));
        Assert.Equal(1, I(Liste(await Get(vertrieb, Pfad(a)), "positionen")[0], "kalkulationsversion"));
    }

    [DatenbankFact]
    public async Task Fristen_zaehlen_in_der_Leitungsuebersicht_was_die_Liste_zeigt()
    {
        await db.MandantAnlegenAsync("953");
        using var admin = db.Factory.Als(Systemrollen.Administrator, "953");
        var heute = DateOnly.FromDateTime(DateTime.Now);
        async Task Neu(string status, int tage, string? betreuer)
        {
            var a = await Post(admin, V, new { kunde = "Frist GmbH" }, HttpStatusCode.Created);
            var bei = betreuer is null ? "null" : $"'{betreuer}'";
            await db.AusfuehrenAsync($"update {{p}}angebot.angebot set status = '{status}', gueltig_bis = '{heute.AddDays(tage):yyyy-MM-dd}', betreuer = {bei} where id = '{T(a, "id")}'");
        }
        await Neu("Versendet", -3, "Vera Vertrieb");
        await Neu("Freigegeben", 0, "Vera Vertrieb");
        await Neu("Versendet", -1, null);
        await Neu("Entwurf", -1, "Vera Vertrieb");
        await Neu("Abgeloest", -1, "Vera Vertrieb");
        await Neu("Versendet", 30, "Vera Vertrieb");
        var zeile = (await Get(admin, "/api/vorgang/leitung"))["zeilen"]!.AsArray().Single(z => T(z, "bezeichnung") == "Angebote")!;
        Assert.Equal("VA22", T(zeile, "transaktion"));
        Assert.Equal(["-: 1/0/0", "Vera Vertrieb: 1/1/1"], Liste(zeile, "bei").Select(b => $"{T(b, "bei") ?? "-"}: {b["ueberfaellig"]}/{b["heute"]}/{b["woche"]}").Order(StringComparer.Ordinal));
        foreach (var (bei, faellig, anzahl) in new[] { ("-", "Ueberfaellig", 1), ("Vera Vertrieb", "Ueberfaellig", 1), ("Vera Vertrieb", "Heute", 1), ("Vera Vertrieb", "Woche", 1) })
        {
            Assert.Equal((bei, faellig, anzahl), (bei, faellig, I(await Get(admin, $"{V}?faellig={faellig}&bei={Uri.EscapeDataString(bei)}"), "treffer")));
        }
    }
}
