using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Wer darf was, zwei Geräte am selben Auftrag, Verbindung bricht ab, ungültige Karte.</summary>
public sealed partial class FertigungMaterialDatenbankTests
{
    /// <summary>Melden: Werkstatt und Arbeitsvorbereitung. Halt: Meister und Arbeitsvorbereitung. Index: nur die Arbeitsvorbereitung. Verfolgen: wer Aufträge sieht. Ohne Recht 403, bevor irgendetwas geprüft wird.</summary>
    [DatenbankTheory]
    [InlineData(Systemrollen.Werker, true, false, false, true)]
    [InlineData(Systemrollen.Meister, true, true, false, true)]
    [InlineData(Systemrollen.Arbeitsvorbereitung, true, true, true, true)]
    [InlineData(Systemrollen.Kalkulator, false, false, false, true)]
    [InlineData(Systemrollen.Vertrieb, false, false, false, true)]
    [InlineData(Systemrollen.NurLesen, false, false, false, true)]
    public async Task Rechte_je_Rolle_am_Material(string rolle, bool melden, bool halt, bool aendern, bool sehen)
    {
        using var c = db.Factory.Als(rolle);
        var id = Guid.NewGuid();
        async Task Pruefe(bool darf, HttpMethod art, string pfad, object? inhalt = null)
        {
            using var anfrage = new HttpRequestMessage(art, U(pfad)) { Content = inhalt is null ? null : JsonContent.Create(inhalt) };
            using var antwort = await c.SendAsync(anfrage);
            Assert.True(darf == (antwort.StatusCode != HttpStatusCode.Forbidden), $"{rolle}: {art} {pfad} → {(int)antwort.StatusCode}");
        }
        var schluessel = new { schluessel = id, charge = "gibt es nicht", laengeMm = 1 };
        await Pruefe(melden, HttpMethod.Post, $"{A}/9999999/material", schluessel);
        await Pruefe(melden, HttpMethod.Post, $"{A}/9999999/rest", schluessel);
        await Pruefe(melden, HttpMethod.Post, $"{F}/materialbuchungen/{id}/storno", schluessel);
        await Pruefe(melden, HttpMethod.Get, $"{F}/materialbuchungen/{id}/aufkleber.pdf");
        await Pruefe(melden, HttpMethod.Post, $"{F}/materialbuchungen/{id}/gedruckt");
        await Pruefe(halt, HttpMethod.Get, $"{A}/9999999/sperrkarte.pdf");
        await Pruefe(aendern, HttpMethod.Post, $"{A}/9999999/index", new { version = 1, umstellen = true });
        await Pruefe(sehen, HttpMethod.Get, $"{F}/chargen/gibt-es-nicht/verfolgung");
    }

    /// <summary>Der Meister nimmt eine Charge zurück, während am zweiten Gerät weitergemeldet wird: Seine Angabe „4 daraus“ gilt nur für die 4 Stück, die er gesehen hat.</summary>
    [DatenbankFact]
    public async Task Ruecknahme_gilt_nur_fuer_den_Stand_den_das_Geraet_zeigt()
    {
        using var admin = db.Client();
        using var av = Av();
        using var meister = Meister();
        using var werker = Werker();
        await Zugang(admin, "FMG-A", 100m);
        var a = await Achsen(av, 10);
        var buchung = T(await Scan(werker, a, "FMG-A"), "buchung");
        await Melden(werker, a, "0010", "Start");
        await Melden(werker, a, "0010", "Teilmenge", Gut(4));
        var gesehen = I((await Get(meister, $"{A}/{T(a, "nummer")}")), "schonGemeldet");
        await Melden(werker, a, "0010", "Teilmenge", Gut(3));
        async Task<JsonNode> Zurueck4(int gemeldet, HttpStatusCode erwartet) => await Post(meister, $"{F}/materialbuchungen/{buchung}/storno", new { schluessel = Guid.NewGuid(), grund = "krumm", verbraucht = 4, gemeldet }, erwartet);
        Assert.Contains("Inzwischen sind 7 Stück gemeldet", T(await Zurueck4(gesehen, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        Assert.Equal([$"{T(a, "nummer")} FMG-A 28.5"], (await Wohin(av, "FMG-A")).Select(Punkt));

        // Zwei Geräte nehmen dieselbe Zuordnung gleichzeitig zurück: Es bleibt genau das Material der 7 Stück (7 × 2,85 = 19,95 kg).
        var antworten = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => meister.PostAsJsonAsync(U($"{F}/materialbuchungen/{buchung}/storno"), new { schluessel = Guid.NewGuid(), grund = "krumm", verbraucht = 7, gemeldet = 7 })));
        Assert.All(antworten, x => Assert.Equal(HttpStatusCode.OK, x.StatusCode));
        Assert.Equal([$"{T(a, "nummer")} FMG-A 19.95"], (await Wohin(av, "FMG-A")).Select(Punkt));
    }

    /// <summary>Die Verbindung bricht beim Scannen, Zurücklegen und Zurücknehmen ab, das Gerät sendet noch einmal: Jede Buchung zählt einmal, egal ob die erste ankam.</summary>
    [DatenbankFact]
    public async Task Abgebrochene_Verbindung_und_noch_einmal_senden_bucht_einmal()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FMV-A", 200m);
        var a = await Achsen(av, 10);
        var pfad = $"{A}/{T(a, "nummer")}";
        async Task<JsonNode> Zweimal(string wohin, object inhalt)
        {
            using var abbruch = new CancellationTokenSource();
            var erste = werker.PostAsJsonAsync(U(wohin), inhalt, abbruch.Token);
            await abbruch.CancelAsync();
            try
            {
                (await erste).Dispose();
            }
            catch (OperationCanceledException)
            {
                // Genau so sieht es am Gerät aus: keine Antwort.
            }
            return await Post(werker, wohin, inhalt);
        }
        var buchung = T(await Zweimal(pfad + "/material", new { schluessel = Guid.NewGuid(), charge = "FMV-A" }), "buchung");
        var rest = T(await Zweimal(pfad + "/rest", new { schluessel = Guid.NewGuid(), charge = "FMV-A", laengeMm = 1200 }), "buchung");
        Assert.Equal(["Einsatz", "Rest"], Einsaetze(await Get(av, pfad)).Select(e => T(e, "art")));
        await Zweimal($"{F}/materialbuchungen/{rest}/storno", new { schluessel = Guid.NewGuid() });
        await Zweimal($"{F}/materialbuchungen/{buchung}/storno", new { schluessel = Guid.NewGuid() });
        Assert.Empty(Einsaetze(await Get(av, pfad)));
        // Einsatz, Rest und zwei Gegenbuchungen; das zurückgenommene Reststück gibt es nicht mehr.
        Assert.Equal(4, await db.ZaehleAsync("select count(*) from \"{p}fertigung\".materialeinsatz where charge = 'FMV-A'"));
        Assert.Empty(await Wohin(av, "FMV-A"));
    }

    /// <summary>Nach dem Druck neuer Karten nimmt die alte weder Material noch Meldung an, auch wenn sie noch an der Maschine liegt.</summary>
    [DatenbankFact]
    public async Task Alte_Karte_ordnet_kein_Material_zu()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FMK-A", 100m);
        var a = await Achsen(av, 10);
        var pfad = $"{A}/{T(a, "nummer")}";
        await Post(av, pfad + "/karten", new { version = I(a, "version"), behaelter = 1 });
        var antwort = await Scan(werker, a, "FMK-A", karte: 1, erwartet: HttpStatusCode.Conflict);
        Assert.Contains("ungültig", T(antwort, "detail"), StringComparison.Ordinal);
        Assert.Empty(Einsaetze(await Get(av, pfad)));
        await Scan(werker, a, "FMK-A", karte: 2);
    }
}
