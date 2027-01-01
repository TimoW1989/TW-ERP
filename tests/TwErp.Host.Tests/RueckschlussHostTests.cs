using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation;
using TwErp.Kalkulation.Demo;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Kosten und Zuschläge lassen sich ohne <c>kalkulation.details.sehen</c> auch nicht zurückrechnen (Konzept Benutzerverwaltung 3.2).</summary>
public sealed class RueckschlussHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    /// <summary>
    /// Jeder rechnende Endpunkt je Rolle in der Reihenfolge A K AV V VL W L: x = erlaubt, - = 403. Preise zu freien Kosten oder freiem Schema gibt es nur mit
    /// Sicht auf die Kosten; ohne sie bleiben Zeiten, Flächen, Verschnitt und die Staffel einer gesicherten Kalkulation.
    /// </summary>
    [Theory]
    [InlineData("POST", "/berechnen", "x x x - - - - - - - -")]
    [InlineData("POST", "/staffel?losgroessen=10", "x x x - - - - - - - -")]
    [InlineData("POST", "/schemata/probe", "x x - - - - - - - - -")]
    [InlineData("POST", "/materialpreise", "x x x - - - - - - - -")]
    [InlineData("POST", "/fremdleistungen/vorschlag", "x x x - - - - - - - -")]
    [InlineData("POST", "/aehnlich", "x x x - - - - - - - -")]
    [InlineData("GET", "/00000000-0000-0000-0000-000000000000/kopie", "x x x - - - - - - - -")]
    [InlineData("GET", "/wiederholteil?artikel=1", "x x x - - - - - - - -")]
    [InlineData("GET", "/00000000-0000-0000-0000-000000000000/freigabevorschau", "x x - - - - - - - - -")]
    [InlineData("GET", "/anfragen/00000000-0000-0000-0000-000000000000/positionen/00000000-0000-0000-0000-000000000000/nachkalkulation", "x x x - - - - - - - -")]
    [InlineData("POST", "/anfragen/00000000-0000-0000-0000-000000000000/positionen/sammelaenderung/vorschau", "x x x - - - - - - - -")]
    [InlineData("GET", "/00000000-0000-0000-0000-000000000000/staffel?losgroessen=10", "x x x x x - - x - - -")]
    [InlineData("GET", "/00000000-0000-0000-0000-000000000000/arbeitsgaenge/0010/detail", "x x x x x - - x - - -")]
    [InlineData("GET", "/anfragen/1/staffel", "x x x x x - - x - - -")]
    [InlineData("GET", "/anfragen/1/staffel.csv", "x x x x x - - x - - -")]
    [InlineData("GET", "/beispiel", "x x x x x - - x - - -")]
    [InlineData("GET", "/beispiel/staffel", "x x x x x - - x - - -")]
    [InlineData("POST", "/detail/berechnen", "x x x x x - - x - - -")]
    [InlineData("POST", "/kostenbausteine/berechnen", "x x x x x - - x - - -")]
    [InlineData("POST", "/oberflaeche", "x x x x x - - x - - -")]
    [InlineData("POST", "/verschnitt/berechnen", "x x x x x - - - - - -")]
    public async Task Rolle_mal_rechnender_Endpunkt(string methode, string pfad, string erwartet)
    {
        var erlaubt = erwartet.Split(' ');
        for (var i = 0; i < Systemrollen.Alle.Count; i++)
        {
            using var client = factory.Als(Systemrollen.Alle[i]);
            using var anfrage = new HttpRequestMessage(new HttpMethod(methode), new Uri("/api/kalkulation" + pfad, UriKind.Relative));
            anfrage.Headers.Add("X-TW-Anfrage", "1");
            if (methode == "POST")
            {
                anfrage.Content = new StringContent("{}", Encoding.UTF8, "application/json");
            }
            using var antwort = await client.SendAsync(anfrage);
            Assert.True(antwort.StatusCode != HttpStatusCode.Unauthorized && (antwort.StatusCode != HttpStatusCode.Forbidden) == (erlaubt[i] == "x"), $"{Systemrollen.Alle[i]} {methode} {pfad}: {antwort.StatusCode}");
        }
    }

    /// <summary>
    /// Was ohne Sicht auf die Kosten Eingaben annimmt, steht hier mit Absicht. Ein neuer Endpunkt lässt den Test scheitern, bis entschieden ist, ob seine Antwort Kosten verrät.
    /// </summary>
    [Fact]
    public void Eingaben_ohne_Sicht_auf_Kosten_nimmt_nur_an_was_hier_steht()
    {
        string[] geprueft =
        [
            // Antworten ohne Preis: Zeiten, Flächen, Verbrauch in kg, Verschnitt.
            "POST /detail/berechnen", "POST /kostenbausteine/berechnen", "POST /oberflaeche", "POST /verschnitt/berechnen",
            // Anfragemappe: Angaben des Kunden, keine Kosteneingaben.
            "DELETE /anfragen/{id:guid}", "POST /anfragen", "POST /anfragen/einlesen", "POST /anfragen/pruefen", "POST /anfragen/text", "POST /anfragen/{id:guid}/abschluss",
            "POST /anfragen/{id:guid}/nachkalkulation",
            "POST /anfragen/{id:guid}/nachkalkulation/ruecknahme", "POST /anfragen/{id:guid}/positionen", "POST /anfragen/{id:guid}/positionen/aktion", "POST /anfragen/{id:guid}/positionen/{position:guid}/index",
            "PUT /anfragen/{id:guid}", "PUT /anfragen/{id:guid}/positionen/{position:guid}",
            // Vorschau: Artikel und Grund, warum er bleibt; Zeichnung nachreichen: dieselbe Anfragemappe wie beim Index.
            "POST /anfragen/{id:guid}/positionen/entfernen/vorschau", "POST /anfragen/{id:guid}/positionen/{position:guid}/zeichnung",
            // Schnitt- und Richtwerte, Bausteine, Folgen: Zeiten und Bezeichnungen.
            "DELETE /arbeitsgangfolgen/{id:guid}", "DELETE /detail/vorlagen/{id:guid}", "POST /arbeitsgangfolgen", "POST /detail/vorlagen", "POST /kostenbausteine/vorlagen", "POST /schnittwerte/richtwerte",
            "PUT /arbeitsgangfolgen/{id:guid}", "PUT /richtwerte/{id:guid}", "PUT /schnittwerte/{id:guid}",
        ];
        using var _ = factory.CreateClient();
        var katalog = factory.Services.GetRequiredService<ModuleCatalog>().Berechtigungen;
        var offen = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => "/" + e.RoutePattern.RawText!.TrimStart('/') is var pfad && pfad.StartsWith("/api/kalkulation", StringComparison.Ordinal))
            .Select(e => (Methode: e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods[0] ?? "GET", Pfad: ("/" + e.RoutePattern.RawText!.TrimStart('/'))["/api/kalkulation".Length..].TrimEnd('/'),
                Rechte: e.Metadata.GetOrderedMetadata<BerechtigungMetadata>().Select(b => b.Schluessel)))
            .Where(e => e.Methode != "GET" && !e.Rechte.Any(r => r == KalkulationBerechtigungen.Details || katalog.Alle.Single(b => b.Schluessel == r).Voraussetzt?.Contains(KalkulationBerechtigungen.Details) == true))
            .Select(e => $"{e.Methode} {e.Pfad}").Order(StringComparer.Ordinal).ToList();
        Assert.Equal(geprueft.Order(StringComparer.Ordinal), offen);
    }

    [Theory]
    [InlineData(Systemrollen.Vertrieb, false)]
    [InlineData(Systemrollen.NurLesen, false)]
    [InlineData(Systemrollen.Arbeitsvorbereitung, true)]
    public async Task Ungerundete_Preise_nur_mit_Sicht_auf_Kosten(string rolle, bool sieht)
    {
        using var client = factory.Als(rolle);
        var eins = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/kalkulation/beispiel", UriKind.Relative));
        Assert.Equal(sieht, eins.TryGetProperty("verkaufspreisExakt", out _));
        // Positionswert minus exakter Preis: nennt den exakten Preis auf einem Umweg.
        Assert.Equal(sieht, eins.TryGetProperty("rundungPreiseinheit", out _));
        Assert.Equal(25.03m, eins.GetProperty("preisJePreiseinheit").GetDecimal());
        var staffel = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/kalkulation/beispiel/staffel", UriKind.Relative));
        Assert.All(staffel.EnumerateArray(), s =>
        {
            Assert.Equal(sieht, s.TryGetProperty("verkaufspreisExakt", out _));
            Assert.True(s.TryGetProperty("preisJePreiseinheit", out _));
        });
    }

    [Fact]
    public async Task Freie_Kosten_rechnen_nennt_das_fehlende_Recht()
    {
        using var client = factory.Als(Systemrollen.Vertrieb);
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-TW-Anfrage", "1");
        using var antwort = await client.PostAsJsonAsync(new Uri("/api/kalkulation/berechnen", UriKind.Relative), Beispielkalkulation.Konsole());
        Assert.Equal(HttpStatusCode.Forbidden, antwort.StatusCode);
        Assert.Equal(KalkulationBerechtigungen.Details, (await antwort.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("berechtigung").GetString());
    }
}
