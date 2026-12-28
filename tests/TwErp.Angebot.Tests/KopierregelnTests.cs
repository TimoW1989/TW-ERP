using TwErp.Angebot.Domain;

namespace TwErp.Angebot.Tests;

/// <summary>Welche Positionen ein neues Angebot übernimmt; die Fälle sind von Hand aus dem Konzept abgeleitet.</summary>
public sealed class KopierregelnTests
{
    private static readonly Guid[] Ids = [.. Enumerable.Range(0, 12).Select(_ => Guid.NewGuid())];

    /// <summary>Position „10“ hat die Id 1, „20“ die Id 2 und so weiter.</summary>
    private static Guid Id(int nummer) => Ids[nummer / 10];

    private static Kopierposten P(int nummer, Positionsantwort? antwort = null, decimal? bestellt = null, decimal[]? mengen = null, bool einmal = false, Zaehlweise weise = Zaehlweise.Normal, int? zu = null) =>
        new(Id(nummer), nummer, einmal, weise, zu is { } n ? Id(n) : null, antwort, bestellt, mengen ?? [10m]);

    private static string Text(IReadOnlyList<Kopierposten> posten, Kopierart art = Kopierart.Offene) =>
        string.Join(" | ", Kopierregeln.Vorschlag(art, posten).Zip(posten, (v, p) => $"{p.Nummer} {(v.Uebernehmen ? "ja" : "nein")}{(v.Restmenge is { } r ? $" Rest {r:0.###}" : "")}{(v.Grund is null ? "" : $" ({v.Grund})")}"));

    [Fact]
    public void Nach_der_Teilabsage_bleibt_wozu_nichts_gesagt_ist()
    {
        Kopierposten[] posten = [P(10, Positionsantwort.Abgesagt), P(20, zu: 10, einmal: true), P(30), P(40, zu: 30, einmal: true), P(50, mengen: [])];
        Assert.Equal("10 nein (abgesagt) | 20 nein (gehört zu Position 10) | 30 ja | 40 ja | 50 nein (Text)", Text(posten));
        Assert.True(Kopierregeln.HatOffene(posten));
        Assert.Equal("10 ja | 20 ja | 30 ja | 40 ja | 50 ja", Text(posten, Kopierart.Alles));
    }

    /// <summary>Mit der Bestellung steht der Rest als abgesagt da; genau der ist dann offen.</summary>
    [Fact]
    public void Nach_der_Teilbestellung_bleibt_der_Rest_und_die_Teilmenge_nur_als_Vorschlag()
    {
        Kopierposten[] posten =
        [
            P(10, Positionsantwort.Bestellt, 4m), P(20, Positionsantwort.Bestellt, 1m, [1m], einmal: true, zu: 10), P(30, Positionsantwort.Abgesagt), P(40, weise: Zaehlweise.Optional),
            P(50, Positionsantwort.Bestellt, 50m, [10m, 50m, 200m]), P(60, Positionsantwort.Bestellt, 12m),
        ];
        Assert.Equal("10 nein Rest 6 (4 von 10 sind bestellt) | 20 nein (mit Position 10 bestellt) | 30 ja | 40 nein (war nur auf Wunsch angeboten) | 50 nein (bestellt) | 60 nein (bestellt)", Text(posten));
    }

    [Fact]
    public void Von_einer_Gruppe_geht_nur_eine_deshalb_ist_sie_mit_der_Bestellung_erledigt()
    {
        Assert.Equal("10 nein (stattdessen ist Position 20 bestellt) | 20 nein (bestellt) | 30 nein (stattdessen ist Position 20 bestellt) | 40 ja",
            Text([P(10), P(20, Positionsantwort.Bestellt, 10m, weise: Zaehlweise.Alternative, zu: 10), P(30, weise: Zaehlweise.Alternative, zu: 10), P(40, Positionsantwort.Abgesagt)]));
        // Nur die Hauptposition ist abgesagt: Die Alternativen sind noch im Gespräch.
        Assert.Equal("10 nein (abgesagt) | 20 ja", Text([P(10, Positionsantwort.Abgesagt), P(20, weise: Zaehlweise.Alternative, zu: 10)]));
    }

    [Fact]
    public void Ohne_Antwort_und_nach_ganzer_Bestellung_oder_Absage_ist_nichts_offen()
    {
        Assert.False(Kopierregeln.HatOffene([P(10), P(20)]));
        Assert.False(Kopierregeln.HatOffene([P(10, Positionsantwort.Bestellt, 10m), P(20, Positionsantwort.Bestellt, 25m)]));
        Assert.False(Kopierregeln.HatOffene([P(10, Positionsantwort.Abgesagt), P(20, Positionsantwort.Abgesagt)]));
        // Alles bestellt, aber eine Position nur zum Teil.
        Assert.True(Kopierregeln.HatOffene([P(10, Positionsantwort.Bestellt, 3m), P(20, Positionsantwort.Bestellt, 25m)]));
    }

    [Fact]
    public void Ohne_Hauptposition_rueckt_die_erste_Alternative_nach()
    {
        Kopierposten[] posten = [P(10), P(20, weise: Zaehlweise.Alternative, zu: 10), P(30, weise: Zaehlweise.Alternative, zu: 10), P(40, weise: Zaehlweise.Optional, zu: 10), P(50, einmal: true, zu: 10), P(60, einmal: true, zu: 20)];
        var gewaehlt = Kopierregeln.Auswahl(posten, new HashSet<Guid> { Id(20), Id(30), Id(40), Id(50), Id(60) });
        Assert.DoesNotContain(Id(50), gewaehlt);
        var b = Kopierregeln.Bezuege(posten, gewaehlt);
        Assert.Equal((Zaehlweise.Normal, null), b[Id(20)]);
        Assert.Equal((Zaehlweise.Alternative, Id(20)), b[Id(30)]);
        Assert.Equal((Zaehlweise.Optional, Id(20)), b[Id(40)]);
        Assert.Equal((Zaehlweise.Normal, Id(20)), b[Id(60)]);
        var alle = Kopierregeln.Bezuege(posten, posten.Select(p => p.Id).ToHashSet());
        Assert.All(posten, p => Assert.Equal((p.Zaehlweise, p.Bezug), alle[p.Id]));
    }

    /// <summary>Von Hand: 35,22 je 10 sind 3,522 je Stück; 3,70 ÷ 3,522 = 1,0505. 66,77 → 79,91: 13,14 ÷ 66,77 = 19,68 %.</summary>
    [Fact]
    public void Aenderung_rechnet_ueber_verschiedene_Preiseinheiten()
    {
        Assert.Equal(5.1m, Kopierregeln.Aenderung(35.22m, 10, 3.70m, 1));
        Assert.Equal(19.7m, Kopierregeln.Aenderung(66.77m, 10, 79.91m, 10));
        Assert.Equal(-50m, Kopierregeln.Aenderung(2m, 1, 1m, 1));
        Assert.Equal(0m, Kopierregeln.Aenderung(35.22m, 10, 352.20m, 100));
        Assert.Null(Kopierregeln.Aenderung(null, 1, 1m, 1));
        Assert.Null(Kopierregeln.Aenderung(0m, 1, 1m, 1));
        Assert.Null(Kopierregeln.Aenderung(1m, 1, null, 1));
    }
}
