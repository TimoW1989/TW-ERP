using System.Net;
using System.Text.Json;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Modul Partner im Host ohne Datenbank: Rechte je Rolle, feste Kataloge, 503 für gespeicherte Daten.</summary>
public sealed class PartnerHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private const string Id = "00000000-0000-0000-0000-000000000000";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    /// <summary>Tabelle aus Abschnitt 7 des Konzepts Partner, von Hand: A K AV V VL W L.</summary>
    [Theory]
    [InlineData("GET", "/api/partner", "x x x x x x x x x x x")]
    [InlineData("GET", $"/api/partner/{Id}", "x x x x x x x x x x x")]
    [InlineData("POST", "/api/partner", "x - - x x - - - - - -")]
    [InlineData("PUT", $"/api/partner/{Id}", "x - - x x - - - - - -")]
    [InlineData("DELETE", $"/api/partner/{Id}", "x - - - - - - - - - -")]
    [InlineData("POST", $"/api/partner/{Id}/ansprechpartner", "x - - x x - - - - - -")]
    [InlineData("POST", $"/api/partner/{Id}/ansprechpartner/{Id}/anonymisieren", "x - - - - - - - - - -")]
    [InlineData("POST", $"/api/partner/{Id}/vorgaben", "x - - x x - - - - - -")]
    [InlineData("POST", $"/api/partner/{Id}/sperren", "x - - - - - - - - - -")]
    [InlineData("POST", $"/api/partner/{Id}/sperren/{Id}/aufheben", "x - - - - - - - - - -")]
    [InlineData("GET", "/api/partner/bedingungen", "x x - x x - - - - - -")]
    [InlineData("POST", "/api/partner/bedingungen", "x - - - - - - - - - -")]
    [InlineData("GET", "/api/partner/hinweise?nummer=100001", "x x x x x x x x x x x")]
    [InlineData("GET", "/api/partner/zuordnung", "x - - - - - - - - - -")]
    [InlineData("POST", "/api/partner/zuordnung/vorschau", "x - - - - - - - - - -")]
    [InlineData("POST", "/api/partner/zuordnung", "x - - - - - - - - - -")]
    [InlineData("GET", "/api/partner/zuordnung/laeufe", "x - - - - - - - - - -")]
    [InlineData("POST", $"/api/partner/zuordnung/laeufe/{Id}/zuruecknehmen", "x - - - - - - - - - -")]
    [InlineData("POST", "/api/partner/import/vorschau", "x - - - - - - - - - -")]
    [InlineData("POST", "/api/partner/import", "x - - - - - - - - - -")]
    [InlineData("GET", "/api/partner/import/laeufe", "x - - - - - - - - - -")]
    [InlineData("PUT", "/api/kalkulation/partnerbezug/1", "x x x - - - - - - - -")]
    [InlineData("GET", "/api/kalkulation/partnerbezug?nummern=1", "x x x x x - - x - - -")]
    [InlineData("POST", $"/api/material/artikel/{Id}/ersetzen", "x x x - - - - - - - -")]
    public async Task Rechte_je_Rolle(string methode, string pfad, string erwartet)
    {
        var spalten = erwartet.Split(' ');
        foreach (var (rolle, i) in Systemrollen.Alle.Select((r, i) => (r, i)))
        {
            using var client = factory.Als(rolle);
            using var anfrage = new HttpRequestMessage(new HttpMethod(methode), U(pfad));
            if (methode is "POST" or "PUT")
            {
                anfrage.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
            }
            using var antwort = await client.SendAsync(anfrage);
            Assert.True(antwort.StatusCode == (spalten[i] == "x" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.Forbidden), $"{rolle} {methode} {pfad}: {antwort.StatusCode}");
        }
    }

    [Fact]
    public async Task Stamm_nennt_die_festen_Auswahllisten_ohne_Datenbank()
    {
        using var client = factory.Als(Systemrollen.Werker);
        using var stamm = JsonDocument.Parse(await client.GetStringAsync(U("/api/partner/stamm")));
        var w = stamm.RootElement;

        Assert.Equal("DE", w.GetProperty("laender")[0].GetProperty("wert").GetString());
        Assert.Equal(["Auftragssperre", "Liefersperre", "Bestellsperre", "Stammsatz gesperrt"], w.GetProperty("sperren").EnumerateArray().Select(s => s.GetProperty("text").GetString()));
        var rezyklat = w.GetProperty("vorgaben")[0];
        Assert.Equal(("Rezyklat", "Wahl", true), (rezyklat.GetProperty("wert").GetString(), rezyklat.GetProperty("eingabe").GetString(), rezyklat.GetProperty("automatisch").GetBoolean()));
        Assert.All(w.GetProperty("vorgaben").EnumerateArray().Skip(1), v => Assert.False(v.GetProperty("automatisch").GetBoolean()));
    }

    [Fact]
    public async Task Importvorlage_ist_eine_CSV_Datei_ohne_Personen_und_ohne_Datenbank()
    {
        using var client = factory.Als(Systemrollen.Administrator);
        using var antwort = await client.GetAsync(U("/api/partner/import/vorlage"));
        Assert.Equal(("text/csv", "Partner-Vorlage.csv"), (antwort.Content.Headers.ContentType!.MediaType, antwort.Content.Headers.ContentDisposition!.FileName));
        var bytes = await antwort.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var kopf = System.Text.Encoding.UTF8.GetString(bytes[3..]);
        Assert.StartsWith("Name;Name 2;Kurzname;Straße;PLZ;Ort;Land;", kopf, StringComparison.Ordinal);
        Assert.DoesNotContain("Ansprechpartner", kopf, StringComparison.Ordinal);
        using var fremd = factory.Als(Systemrollen.Kalkulator);
        Assert.Equal(HttpStatusCode.Forbidden, (await fremd.GetAsync(U("/api/partner/import/stamm"))).StatusCode);
    }
}
