using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace TwErp.Datenbank.Tests;

/// <summary>Materialpreis je Werkstoff ab heute setzen (VK16), wie es der Kalkulator täte.</summary>
internal static class Materialpreishilfe
{
    private const string E = "/api/preise/einsatz";

    public static async Task SetzeMaterialpreisAsync(this HttpClient c, string werkstoff, decimal preis)
    {
        var heute = DateOnly.FromDateTime(DateTime.Now);
        var zeilen = JsonNode.Parse(await c.GetStringAsync(new Uri($"{E}?suche={Uri.EscapeDataString(werkstoff)}", UriKind.Relative)))!["zeilen"]!.AsArray();
        var alt = zeilen.FirstOrDefault(z => z!["material"]!.GetValue<string>() == werkstoff && z["gueltigAb"]!.GetValue<string>() == heute.ToString("yyyy-MM-dd", null));
        using var antwort = alt is null
            ? await c.PostAsJsonAsync(new Uri(E, UriKind.Relative), new { werkstoff, einheit = "KG", preis, gueltigAb = heute })
            : await c.PutAsJsonAsync(new Uri($"{E}/{alt["id"]}", UriKind.Relative), new { einheit = "KG", preis, version = alt["version"]!.GetValue<int>() });
        Assert.True(antwort.IsSuccessStatusCode, await antwort.Content.ReadAsStringAsync());
    }
}
