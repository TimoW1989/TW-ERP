using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Baugruppen;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Baugruppen und Kostenbausteine über HTTP ohne Datenbank: Live-Rechnung, Feldrechte, Fehlerantworten.</summary>
public sealed class BaugruppenHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private const string K = "/api/kalkulation";

    private static async Task<(HttpStatusCode Status, string Text)> Post(HttpClient c, string pfad, object? inhalt)
    {
        using var antwort = await c.PostAsJsonAsync(new Uri(pfad, UriKind.Relative), inhalt, Json);
        return (antwort.StatusCode, await antwort.Content.ReadAsStringAsync());
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static Kalkulationsauftrag Teil() => new("Rippe", 1, 4m, null, [new("0010", "Sägen", 10m, 2m, 60m)], [], []);

    private static Kalkulationsauftrag Gestell(int menge = 2) =>
        new("Gestell", 10, 0m, null, [new("0010", "Schweißen", 20m, 5m, 60m)], [], [], Unterteile: [new Unterteil(7, 1, menge, Auftrag: Teil(), Teilschema: Standardschema.Vorlage)]);

    [Fact]
    public async Task Pulverbeschichtung_rechnet_das_Beispiel_des_Konzepts_und_nennt_Kosten_nur_mit_Recht()
    {
        // 0,12 m² × 80 µm × 1,5 g/cm³ / 1000 / 0,60 = 0,024 kg × 6,50 €/kg = 0,156 €; 4 min / 6 Stk = 0,6667 min.
        var eingabe = new { typ = "pulverbeschichtung", werte = new { oberflaecheM2 = 0.12m, preisEuro = 6.5m, taktMin = 4m, teileJeGehaenge = 6m, farbwechselMin = 20m } };
        using var kalkulator = factory.Als(Systemrollen.Kalkulator);
        var (status, text) = await Post(kalkulator, $"{K}/kostenbausteine/berechnen", eingabe);
        Assert.Equal(HttpStatusCode.OK, status);
        var e = JsonDocument.Parse(text).RootElement;
        Assert.Equal((20m, 0.6667m, 0.156m, true), (e.GetProperty("trMin").GetDecimal(), e.GetProperty("teMin").GetDecimal(), e.GetProperty("verbrauchJeStueckEuro").GetDecimal(), e.GetProperty("rechenbar").GetBoolean()));

        using var lesen = factory.Als(Systemrollen.NurLesen);
        var ohne = JsonDocument.Parse((await Post(lesen, $"{K}/kostenbausteine/berechnen", eingabe)).Text).RootElement;
        Assert.Equal(0.6667m, ohne.GetProperty("teMin").GetDecimal());
        Assert.False(ohne.TryGetProperty("verbrauchJeStueckEuro", out _));
        Assert.False(ohne.TryGetProperty("kostenweg", out _));
    }

    [Fact]
    public async Task Unbekannter_oder_leerer_Kostenbaustein_ist_400_und_ohne_Recht_403()
    {
        using var c = factory.Als(Systemrollen.Kalkulator);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(c, $"{K}/kostenbausteine/berechnen", new { typ = "kleben", werte = new { } })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(c, $"{K}/kostenbausteine/berechnen", null)).Status);
        using var werker = factory.Als(Systemrollen.Werker);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(werker, $"{K}/kostenbausteine/berechnen", new { typ = "pulverbeschichtung", werte = new { } })).Status);
        using var liste = await werker.GetAsync(new Uri($"{K}/unterteile", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Forbidden, liste.StatusCode);
    }

    [Fact]
    public async Task Baugruppe_rechnet_live_und_verbirgt_die_Kosten_der_Teile_ohne_Recht()
    {
        using var c = factory.Als(Systemrollen.Kalkulator);
        var (status, text) = await Post(c, $"{K}/berechnen", Gestell());
        Assert.True(status == HttpStatusCode.OK, text);
        var teil = JsonDocument.Parse(text).RootElement.GetProperty("unterteile")[0];
        // 20 Stk: Material 80 € + 8 % = 86,40; Sägen (10 + 40) min × 60 €/h = 50 € → 136,40 €.
        Assert.Equal((20, 136.40m), (teil.GetProperty("bedarf").GetInt32(), Math.Round(teil.GetProperty("herstellkosten").GetDecimal(), 4)));

        using var lesen = factory.Als(Systemrollen.NurLesen);
        var ohne = JsonDocument.Parse((await Post(lesen, $"{K}/berechnen", Gestell())).Text).RootElement.GetProperty("unterteile")[0];
        Assert.Equal(20, ohne.GetProperty("bedarf").GetInt32());
        Assert.DoesNotContain(ohne.EnumerateObject(), p => p.Name.Contains("kosten", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Unmoegliche_Baugruppen_sind_400_mit_Klartext()
    {
        using var c = factory.Als(Systemrollen.Kalkulator);
        var kreis = Gestell() with { Unterteile = [new Unterteil(7, 1, 1, Auftrag: Teil() with { Unterteile = [new Unterteil(7, 2, 1, Auftrag: Teil(), Teilschema: Standardschema.Vorlage)] }, Teilschema: Standardschema.Vorlage)] };
        foreach (var (auftrag, grund) in new[] { (kreis, "enthält sich selbst"), (Gestell(0), "Menge je Baugruppe"), (Gestell() with { Unterteile = [new Unterteil(7, 1)] }, "Kalkulation des Teils fehlt") })
        {
            var (status, text) = await Post(c, $"{K}/berechnen", auftrag);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Contains(grund, JsonDocument.Parse(text).RootElement.GetProperty("detail").GetString(), StringComparison.Ordinal);
        }
    }
}
