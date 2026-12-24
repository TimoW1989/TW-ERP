using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kernel.Sicherheit;
using TwErp.Ressourcen.Contracts;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Detailkalkulation über HTTP ohne Datenbank: Stammlisten, Live-Rechnung mit Richtwerten, Fehlerantworten.</summary>
public sealed class DetailHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private readonly HttpClient _client = factory.Als(Systemrollen.Administrator);

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    [Fact]
    public async Task Stamm_liefert_Elementtypen_mit_Eingabeschema_und_Werkstoffgruppen()
    {
        var stamm = await _client.GetFromJsonAsync<JsonElement>(U("/api/kalkulation/detail/stamm"));

        var typen = stamm.GetProperty("elementtypen").EnumerateArray().ToList();
        Assert.Equal(15, typen.Count);
        var ld = typen.Single(t => t.GetProperty("typ").GetString() == "laengsdrehen");
        Assert.Equal("LD", ld.GetProperty("kuerzel").GetString());
        var dBis = ld.GetProperty("parameter").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "dBis");
        Assert.Equal(("mm", "Zahl", "Geometrie"), (dBis.GetProperty("einheit").GetString(), dBis.GetProperty("typ").GetString(), dBis.GetProperty("gruppe").GetString()));
        Assert.Equal(["P1", "P2", "P3", "P4", "M", "K", "N1", "N2", "N3", "S", "H", "KW", "KT"], stamm.GetProperty("werkstoffgruppen").EnumerateArray().Select(g => g.GetProperty("kennung").GetString()));
        Assert.Contains(stamm.GetProperty("bearbeitungen").EnumerateArray(), b => b.GetProperty("technologie").GetString() == "Fräsen");
        // Kein vorbelegter Kopf mehr (früher P2 und HM).
        Assert.False(stamm.TryGetProperty("kopfvorgabe", out _));
        Assert.Contains(typen, t => t.GetProperty("typ").GetString() == "ausdrehen");
    }

    /// <summary>Beschreibung, aus der die Oberfläche die Maske zeichnet; ohne Baustein nur der Name (Zeiten von Hand).</summary>
    [Fact]
    public async Task Technologien_beschreiben_Drehen_ohne_Vorbelegung_und_nennen_die_ohne_Baustein()
    {
        var liste = (await _client.GetFromJsonAsync<JsonElement>(U("/api/kalkulation/detail/technologien"))).EnumerateArray().ToDictionary(t => t.GetProperty("kennung").GetString()!);

        Assert.Equal(12, liste.Count);
        Assert.False(liste.ContainsKey("sonstige"));
        Assert.Equal(["drehen", "fraesen", "bohren"], liste.Where(t => t.Value.GetProperty("baustein").GetBoolean()).Select(t => t.Key));
        Assert.Equal(("Sägen", 0), (liste["saegen"].GetProperty("bezeichnung").GetString(), liste["saegen"].GetProperty("kopffelder").GetArrayLength()));
        Assert.Equal((14, 12, 2), (liste["fraesen"].GetProperty("elementtypen").GetArrayLength(), liste["fraesen"].GetProperty("kopffelder").GetArrayLength(), liste["fraesen"].GetProperty("tabellen").GetArrayLength()));
        var drehen = liste["drehen"];
        var kopf = drehen.GetProperty("kopffelder").EnumerateArray().ToList();
        Assert.Equal(["werkstoffgruppe", "schneidstoff", "ausgangsdurchmesserMm", "rohteillaengeMm"], kopf.Select(k => k.GetProperty("name").GetString()));
        Assert.All(kopf, k => Assert.Equal(JsonValueKind.Null, k.GetProperty("standard").ValueKind));
        Assert.Equal(("Auswahl", 13), (kopf[0].GetProperty("typ").GetString(), kopf[0].GetProperty("auswahlwerte").GetArrayLength()));
        Assert.Equal(["verteilzeitProzent", "grundruestzeitMin", "ruestzeitJeWerkzeugMin", "nebenzeitJeSchnittS"], drehen.GetProperty("zeitvorgaben").EnumerateArray().Select(z => z.GetProperty("name").GetString()));
        Assert.Equal((15, "Aufspannung"), (drehen.GetProperty("elementtypen").GetArrayLength(), drehen.GetProperty("gliederung").GetProperty("bezeichnung").GetString()));
    }

    /// <summary>Kennungen der Bausteine stehen im Katalog des Moduls Ressourcen (beide Module kennen sich nur über den Vertrag).</summary>
    [Fact]
    public void Jeder_Baustein_steht_im_Technologiekatalog()
    {
        var bausteine = factory.Services.GetRequiredService<Detailtechnologien>().Alle;
        Assert.NotEmpty(bausteine);
        Assert.All(bausteine, b => Assert.Equal(b.Bezeichnung, Technologie.Finde(b.Kennung)?.Bezeichnung));
        Assert.DoesNotContain(bausteine, b => b.Kennung == Technologie.Sonstige);
    }

    [Theory]
    [InlineData("saegen", "Für Sägen gibt es noch keine Detailkalkulation – Zeiten direkt im Arbeitsgang eintragen.")]
    [InlineData("raeumen", "Technologie „raeumen“ ist unbekannt.")]
    public async Task Technologie_ohne_Baustein_ist_ein_verstaendlicher_Fehler(string technologie, string meldung)
    {
        using var antwort = await _client.PostAsJsonAsync(U("/api/kalkulation/detail/berechnen"), new { detail = new { technologie, regelwerk = 1, kopf = new { }, aufspannungen = Array.Empty<object>() } });
        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        Assert.Equal(meldung, (await Json(antwort)).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Berechnen_ohne_Datenbank_rechnet_mit_Richtwerten_und_ohne_Maschine()
    {
        using var antwort = await _client.PostAsJsonAsync(U("/api/kalkulation/detail/berechnen"), new { arbeitsplatz = "2101", detail = Beispielkalkulation.WelleDetail() });

        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var e = await Json(antwort);
        Assert.True(e.GetProperty("rechenbar").GetBoolean());
        Assert.Equal(7, e.GetProperty("elemente").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, e.GetProperty("maschine").GetProperty("herkunft").ValueKind);
        // Ohne Maschine keine Drehzahlgrenze: th 0,9908; tn 0,70 + 5 Wechsel · 5 s (Vorgabe) 0,4167 + 20 s 0,3333 → te = 2,4408 · 1,1 = 2,68
        Assert.Equal(2.68m, e.GetProperty("teMin").GetDecimal());
        Assert.Equal("Stange im Dreibackenfutter", e.GetProperty("aufspannungen")[0].GetProperty("bezeichnung").GetString());
        Assert.Contains(e.GetProperty("rechenweg").EnumerateArray(), z => z.GetString()!.Contains("(Vorgabe)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Berechnen_meldet_Fehler_am_Element_ohne_400()
    {
        var detail = new Detailauftrag(Zerspanungskopf.Neu("P2", "HM"), [new Aufspannung(null, 20m, 0m, [new Elementeingabe("laengsdrehen", "Absatz", null, new Dictionary<string, decimal?> { ["dBis"] = 30m })])]);
        using var antwort = await _client.PostAsJsonAsync(U("/api/kalkulation/detail/berechnen"), new { detail });

        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        var e = await Json(antwort);
        Assert.False(e.GetProperty("rechenbar").GetBoolean());
        var fehler = e.GetProperty("meldungen").EnumerateArray().Where(m => m.GetProperty("schwere").GetString() == "Fehler").ToList();
        Assert.Contains(fehler, m => m.GetProperty("parameter").GetString() == "laenge" && m.GetProperty("position").GetInt32() == 1);
    }

    [Theory]
    [InlineData("{}", "Die Detailkalkulation fehlt.")]
    [InlineData("""{"detail":{"kopf":{},"aufspannungen":[{"werkstueckwechselS":20,"ruestzeitMin":0,"elemente":[{"typ":"raeumen","werte":{}}]}]}}""", "Elementtyp „raeumen“ ist unbekannt.")]
    [InlineData("""{"detail":{"kopf":{}}}""", "Die Detailkalkulation braucht Kopf und Aufspannungen mit Elementliste (sie darf leer sein).")]
    public async Task Berechnen_ohne_Detail_oder_mit_unbekanntem_Typ_ist_400(string body, string meldung)
    {
        using var inhalt = new StringContent(body, Encoding.UTF8, "application/json");
        using var antwort = await _client.PostAsync(U("/api/kalkulation/detail/berechnen"), inhalt);

        Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
        Assert.Equal(meldung, (await Json(antwort)).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Kalkulation_mit_Detail_am_Arbeitsgang_rechnet_mit_den_uebernommenen_Zeiten()
    {
        using var antwort = await _client.PostAsJsonAsync(U("/api/kalkulation/berechnen"), Beispielkalkulation.Welle());

        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        // Fertigungskosten je Staffelmenge, ungerundet: (50 + 50 × 2,53) min × (50 + 38) €/h / 60 = 258,8667 €
        Assert.Equal(258.8667m, Math.Round((await Json(antwort)).GetProperty("fertigungskosten").GetDecimal(), 4));
    }
}
