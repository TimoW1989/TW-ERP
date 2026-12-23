using System.Text.Json;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Sortenstamm: das Kennzeichen gilt, ohne Stammsatz der Name (REIN); Pflege widerspricht nie einem Artikel.</summary>
public class SortenTests
{
    private static readonly Guid Rein = Guid.NewGuid();
    private static readonly Guid Schwarz = Guid.NewGuid();

    private static readonly Sortenwerte[] Stamm = [new(Rein, "REIN", true, ["natur"]), new(Schwarz, "Schwarz", false, ["schwarz"])];

    [Theory]
    [InlineData("pressplatte", true, "REIN", true, Rezyklatart.Neuware)]
    // Das Kennzeichen im Stamm geht vor; ohne Stammsatz entscheidet der Name.
    [InlineData("pressplatte", true, "REIN", false, Rezyklatart.Rezyklat)]
    [InlineData("pressplatte", true, "REIN", null, Rezyklatart.Neuware)]
    [InlineData("pressplatte", true, "Reinweiß", null, Rezyklatart.Rezyklat)]
    [InlineData("pressplatte", true, "Schwarz", null, Rezyklatart.Rezyklat)]
    [InlineData("pressplatte", true, "Schwarz", false, Rezyklatart.Rezyklat)]
    [InlineData("pressplatte", true, "Schwarz", true, Rezyklatart.Neuware)]
    [InlineData("pressplatte", true, null, null, Rezyklatart.Neuware)]
    [InlineData("stange", false, "gezogen", null, Rezyklatart.Neuware)]
    [InlineData("mahlgut", true, "REIN", true, Rezyklatart.Mahlgut)]
    public void Einordnung_folgt_aus_Vorlage_und_Kennzeichen(string vorlage, bool kunststoff, string? sorte, bool? neuware, Rezyklatart erwartet) =>
        Assert.Equal(erwartet, Sortenregeln.Vorschlag(Artikelvorlagen.Finde(vorlage), kunststoff, sorte, neuware));

    [Theory]
    [InlineData("pressplatte", true, Rezyklatart.Neuware, null)]
    [InlineData("pressplatte", true, Rezyklatart.Rezyklat, "rezyklat")]
    [InlineData("pressplatte", false, Rezyklatart.Neuware, "rezyklat")]
    [InlineData("pressplatte", null, Rezyklatart.Neuware, "rezyklat")]
    [InlineData("pressplatte", null, Rezyklatart.Rezyklat, null)]
    [InlineData("mahlgut", true, Rezyklatart.Mahlgut, "sorte")]
    [InlineData("mahlgut", false, Rezyklatart.Mahlgut, null)]
    public void Widerspruch_zwischen_Sorte_und_Kennzeichen(string vorlage, bool? neuware, Rezyklatart rezyklat, string? feld) =>
        Assert.Equal(feld, Sortenregeln.Widerspruch(Artikelvorlagen.Finde(vorlage), "X", neuware, rezyklat)?.Feld);

    [Fact]
    public void Ohne_Stammsatz_ist_REIN_Neuware_und_widerspricht_dem_Kennzeichen_Rezyklat()
    {
        Assert.Null(Sortenregeln.Widerspruch(Artikelvorlagen.Finde("pressplatte"), "REIN", null, Rezyklatart.Neuware));
        Assert.Equal("rezyklat", Sortenregeln.Widerspruch(Artikelvorlagen.Finde("pressplatte"), "REIN", null, Rezyklatart.Rezyklat)?.Feld);
        Assert.Equal("sorte", Sortenregeln.Widerspruch(Artikelvorlagen.Finde("mahlgut"), "REIN", null, Rezyklatart.Mahlgut)?.Feld);
    }

    /// <summary>Gemeinsame Fälle mit dem Browser (<c>material.test.ts</c>) und der Migration (<c>SortenDatenbankTests</c>).</summary>
    [Fact]
    public void Namensregel_wie_im_Browser_und_in_der_Migration()
    {
        using var faelle = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sortenfaelle.json")));
        Assert.All(faelle.RootElement.EnumerateArray(), f => Assert.Equal(f.GetProperty("neuware").GetBoolean(), Sortenregeln.IstRein(f.GetProperty("sorte").GetString())));
        Assert.False(Sortenregeln.IstRein(null));
    }

    [Fact]
    public void Schreibweisen_und_Farben()
    {
        Assert.True(Sortenregeln.Gleich("Schwarz-Bunt", " schwarz bunt"));
        Assert.False(Sortenregeln.Gleich("Schwarz", "Schwarz-Bunt"));
        Assert.False(Sortenregeln.Gleich("", null));
        Assert.Equal(["natur", "RAL 7016"], Sortenregeln.Farben(["natur; RAL 7016", " ", "Natur", null]));
    }

    [Fact]
    public void Doppelte_leere_und_zu_lange_Zeilen_melden_ihr_Feld()
    {
        var fehler = Sortenregeln.Pruefe([.. Stamm, new(null, "rein", false, []), new(null, " ", false, []), new(null, "--", false, []), new(null, "Lang", false, [new string('x', 41)])], Stamm, []);
        Assert.Equal(["sorten[2].bezeichnung", "sorten[3].bezeichnung", "sorten[4].bezeichnung", "sorten[5].farben"], fehler.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("doppelt", fehler["sorten[2].bezeichnung"], StringComparison.Ordinal);
    }

    [Fact]
    public void Verwendete_Sorten_bleiben_und_die_Einordnung_widerspricht_keinem_Artikel()
    {
        Sortenverwendung[] artikel = [new("30000001", "rein", Rezyklatart.Neuware), new("30000003", "Schwarz", Rezyklatart.Rezyklat)];
        Assert.Empty(Sortenregeln.Pruefe(Stamm, Stamm, artikel));
        Assert.Contains("sperren statt löschen", Sortenregeln.Pruefe([Stamm[0]], Stamm, artikel)["sorten"], StringComparison.Ordinal);
        Assert.Contains("30000001", Sortenregeln.Pruefe([Stamm[0] with { Bezeichnung = "Natur" }, Stamm[1]], Stamm, artikel)["sorten[0].bezeichnung"], StringComparison.Ordinal);
        Assert.Contains("Neuware", Sortenregeln.Pruefe([Stamm[0] with { Neuware = false }, Stamm[1]], Stamm, artikel)["sorten[0].neuware"], StringComparison.Ordinal);
        Assert.Contains("Regenerat", Sortenregeln.Pruefe([Stamm[0], Stamm[1] with { Neuware = true }], Stamm, artikel)["sorten[1].neuware"], StringComparison.Ordinal);
        // Auch ein neuer Stammsatz widerspricht den Artikeln nicht, die die Sorte schon als Text tragen.
        Assert.Contains("30000001", Sortenregeln.Pruefe([new(null, "REIN", false, [])], [], artikel)["sorten[0].neuware"], StringComparison.Ordinal);
        Assert.Empty(Sortenregeln.Pruefe([new(null, "REIN", true, [])], [], artikel));
        // Unbenutzt, anders geschrieben, gesperrt: erlaubt.
        Assert.Empty(Sortenregeln.Pruefe([Stamm[0] with { Bezeichnung = "Rein", Gesperrt = true }, Stamm[1]], Stamm, artikel));
        Assert.Empty(Sortenregeln.Pruefe([], Stamm, []));
        // Altbestand: der Artikel gilt als Neuware, die Sorte ist noch nicht gekennzeichnet. Kennzeichnen geht, unverändert sichern auch.
        Sortenverwendung[] alt = [new("ALT", "Schwarz", Rezyklatart.Neuware)];
        Assert.Empty(Sortenregeln.Pruefe(Stamm, Stamm, alt));
        Assert.Empty(Sortenregeln.Pruefe([Stamm[0], Stamm[1] with { Neuware = true }], Stamm, alt));
    }
}
