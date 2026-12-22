using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Unverändertes Drehen (Paket 5a): <c>Referenz/drehen-regelwerk2.json</c> entstand vor dem Umbau mit dem alten Rechner aus allen
/// Detailkalkulationen der Demo, der Unit-, Host- und Datenbanktests, den Eingaben der E2E-Tests, einer Matrix aller Elemente ×
/// Werkstoffgruppen und einer Stichprobe der Eigenschaftstests. Eingaben stehen im Altformat; jedes Feld des Ergebnisses (te, tr,
/// Rechenweg, Meldungen, Schnittwerte) muss zeichengleich herauskommen. Die Datei wird nie neu erzeugt, solange Regelwerk 2 gilt.
/// </summary>
public class DrehenReferenzTests
{
    private static readonly JsonSerializerOptions Optionen = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly Lazy<(List<Schnittwert?> Werte, List<JsonNode> Faelle)> Referenz = new(() =>
    {
        var datei = JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Hier())!, "Referenz", "drehen-regelwerk2.json")))!;
        return ([.. datei["schnittwerte"]!.AsArray().Select(z => z.Deserialize<Schnittwert>(Optionen))], [.. datei["faelle"]!.AsArray().Select(f => f!)]);
    });

    private static string Hier([CallerFilePath] string pfad = "") => pfad;

    /// <summary>Antwortet genau wie die Tabelle beim Aufzeichnen; eine neue Frage wäre eine geänderte Rechnung.</summary>
    private sealed class Aufzeichnung(JsonObject antworten, List<Schnittwert?> werte) : ISchnittwertquelle
    {
        public Schnittwert? Finde(string werkstoffgruppe, string bearbeitung, string schneidstoff) =>
            antworten.TryGetPropertyValue($"{werkstoffgruppe}/{bearbeitung}/{schneidstoff}", out var index)
                ? index is null ? null : werte[index.GetValue<int>()]
                : throw new InvalidOperationException($"Nicht aufgezeichnet: {werkstoffgruppe}/{bearbeitung}/{schneidstoff}");
    }

    /// <summary>Alle Felder von damals müssen mit gleichem Text wiederkommen; neue Felder sind erlaubt.</summary>
    private static void Vergleiche(JsonNode? alt, JsonNode? neu, string pfad)
    {
        switch (alt)
        {
            case JsonObject o:
                foreach (var (name, wert) in o)
                {
                    Assert.True(neu is JsonObject n && n.ContainsKey(name), $"{pfad}.{name} fehlt");
                    Vergleiche(wert, neu![name], $"{pfad}.{name}");
                }
                break;
            case JsonArray a:
                Assert.True(neu is JsonArray b && a.Count == b.Count, $"{pfad}: andere Anzahl\nalt {alt.ToJsonString(Optionen)}\nneu {neu?.ToJsonString(Optionen)}");
                for (var i = 0; i < a.Count; i++)
                {
                    Vergleiche(a[i], neu![i], $"{pfad}[{i}]");
                }
                break;
            default:
                Assert.True((alt?.ToJsonString(Optionen) ?? "null") == (neu?.ToJsonString(Optionen) ?? "null"), $"{pfad}: alt {alt?.ToJsonString(Optionen) ?? "null"}, neu {neu?.ToJsonString(Optionen) ?? "null"}");
                break;
        }
    }

    private static Detailergebnis Rechne(JsonNode fall, Detailauftrag auftrag) =>
        Detailrechner.Berechne(auftrag, fall["maschine"].Deserialize<Maschinendaten>(Optionen), new Aufzeichnung(fall["quelle"]!.AsObject(), Referenz.Value.Werte));

    [Fact]
    public void Referenzsatz_ist_vollstaendig_und_deckt_alle_Elemente_und_Werkstoffgruppen_ab()
    {
        var faelle = Referenz.Value.Faelle;
        Assert.Equal(126, faelle.Count);
        var typen = faelle.SelectMany(f => f["ergebnis"]!["elemente"]!.AsArray()).Select(e => e!["typ"]!.GetValue<string>()).ToHashSet();
        Assert.All(new Drehtechnologie().Elemente.Typen, t => Assert.Contains(t.Typ, typen));
        var gruppen = faelle.Select(f => f["auftrag"]!["kopf"]!["werkstoffgruppe"]!.GetValue<string>()).ToHashSet();
        Assert.All(Schnittwerte.Werkstoffgruppen, g => Assert.Contains(g.Kennung, gruppen));
    }

    [Fact]
    public void Alte_Details_rechnen_zeichengleich()
    {
        foreach (var (fall, i) in Referenz.Value.Faelle.Select((f, i) => (f, i)))
        {
            var erwartet = fall["ergebnis"]!.DeepClone();
            erwartet["verwendeteSchnittwerte"] = new JsonArray([.. erwartet["verwendeteSchnittwerte"]!.AsArray().Select(n => JsonSerializer.SerializeToNode(Referenz.Value.Werte[n!.GetValue<int>()], Optionen))]);
            var auftrag = fall["auftrag"].Deserialize<Detailauftrag>(Optionen)!;

            var ergebnis = Rechne(fall, auftrag);
            Vergleiche(erwartet, JsonSerializer.SerializeToNode(ergebnis, Optionen), $"Fall {i} ({fall["herkunft"]})");
            // Neu: Drehen trennt Maschine und Person nicht, der Bedienanteil des Arbeitsgangs bleibt.
            Assert.Equal((ergebnis.TeMin, ergebnis.TeMin, (decimal?)null, "drehen"), (ergebnis.MaschinenzeitMin, ergebnis.PersonenzeitMin, ergebnis.Bedienanteil, ergebnis.Technologie));

            // Neues Format schreiben und wieder lesen ändert nichts.
            var geschrieben = JsonSerializer.Serialize(auftrag, Optionen);
            var gelesen = JsonSerializer.Deserialize<Detailauftrag>(geschrieben, Optionen)!;
            Assert.Equal(geschrieben, JsonSerializer.Serialize(gelesen, Optionen));
            Assert.Equal(JsonSerializer.Serialize(ergebnis, Optionen), JsonSerializer.Serialize(Rechne(fall, gelesen), Optionen));
        }
    }

    [Fact]
    public void Altformat_wird_Drehen_mit_benannten_Werten()
    {
        var alt = JsonSerializer.Deserialize<Detailauftrag>("""{"kopf":{"werkstoffgruppe":"P3","schneidstoff":"HSS","ausgangsdurchmesserMm":42.5,"verteilzeitProzent":12,"grundruestzeitMin":null},"aufspannungen":[]}""", Optionen)!;

        Assert.Equal(("drehen", 2), (alt.Technologie, alt.Regelwerk));
        Assert.Equal(
            """{"kopf":{"werte":{"ausgangsdurchmesserMm":42.5},"auswahl":{"werkstoffgruppe":"P3","schneidstoff":"HSS"},"verteilzeitProzent":12,"grundruestzeitMin":null,"ruestzeitJeWerkzeugMin":null,"nebenzeitJeSchnittS":null},"aufspannungen":[],"schnittwertstand":null,"technologie":"drehen","regelwerk":2,"richtwertstand":null}""",
            JsonSerializer.Serialize(alt, Optionen));
        // Zahl als Text wie in der übrigen API; falsche Typen sind ein Formatfehler, keine stille Null.
        Assert.Equal(40m, JsonSerializer.Deserialize<Detailkopf>("""{"werte":{"ausgangsdurchmesserMm":"40"}}""", Optionen)!.Wert("ausgangsdurchmesserMm"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Detailkopf>("""{"werte":{"ausgangsdurchmesserMm":true}}""", Optionen));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Detailkopf>("""{"auswahl":{"schneidstoff":1}}""", Optionen));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Detailkopf>("""{"werte":[1]}""", Optionen));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Detailkopf>("[]", Optionen));
    }
}
