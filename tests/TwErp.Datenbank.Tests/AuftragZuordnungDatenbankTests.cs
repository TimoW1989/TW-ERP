using System.Net;
using System.Text.Json.Nodes;

namespace TwErp.Datenbank.Tests;

/// <summary>Artikel zu einem Teil ohne Artikel, nachgestellt aus der Testrunde auf v2026.12.32: falscher Artikel, liegen gebliebener Auftrag, stille Rücknahme der Zusage.</summary>
public sealed partial class AuftragDatenbankTests
{
    /// <summary>Teil nach Zeichnung ohne Artikel. 10 × 25,00 = 250,00 €.</summary>
    private static Task<JsonNode> OhneArtikel(HttpClient c, string zeichnung, string bestellnummer, int lieferzeit = 10) => Post(c, A, new
    {
        partner = "100001",
        bestellnummer,
        positionen = new object[] { new { art = "Frei", bezeichnung = "Achse", zeichnungsnummer = zeichnung, menge = 10, einheit = "STK", vonHand = true, preis = 25m, preisgrund = "Telefonisch vereinbart", lieferzeitAt = lieferzeit } },
    }, HttpStatusCode.Created);

    /// <summary>Die Zeichnung des Artikels ist eine andere als die bestellte: ohne Grund keine Zuordnung, und die bestellte Zeichnungsnummer bleibt stehen.</summary>
    [DatenbankFact]
    public async Task Artikel_mit_anderer_Zeichnung_wird_nicht_still_zugeordnet()
    {
        using var vertrieb = await Vertrieb();
        var a = await OhneArtikel(vertrieb, "HP-1002", "ZU-1");
        var e = a.DeepClone();
        Position(e)["artikel"] = "50000002";
        Assert.Contains("ist ein anderes Teil", T(await Put(vertrieb, Pfad(a), e, HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
        Position(e)["artikelgrund"] = "Kunde hat umgezeichnet";
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal(("50000002", "HP-1002", 25m), (T(Position(a), "artikel"), T(Position(a), "zeichnungsnummer"), D(Position(a), "preis")));
        // Bestätigt wird das zugeordnete Teil mit seiner Zeichnung, nicht eine Mischung aus beiden.
        var angaben = string.Join('\n', Position(a)["angaben"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Contains("Z-2041-12", angaben, StringComparison.Ordinal);
        Assert.DoesNotContain("HP-1002", angaben, StringComparison.Ordinal);
        Assert.Contains(a["abweichungen"]!.AsArray(), x => (T(x!, "merkmal"), T(x!, "lautBestellung"), T(x!, "unserWert")) == ("Zeichnung", "HP-1002", "Z-2041-12"));
    }

    /// <summary>Der Artikel trägt nur die Werkstoffnummer 1.0503; „C45“ meint denselben Werkstoff, „EN AW-6082“ nicht.</summary>
    [DatenbankTheory]
    [InlineData("C45", null)]
    [InlineData("1.0503", null)]
    [InlineData("EN AW-6082", "C45 (1.0503)")]
    public async Task Werkstoff_mit_Name_oder_Nummer_ist_derselbe(string bestellt, string? andererWerkstoff)
    {
        using var vertrieb = await Vertrieb();
        var a = await Post(vertrieb, A, new
        {
            partner = "100001",
            bestellnummer = $"ZU-W{bestellt}",
            positionen = new object[] { new { art = "Frei", bezeichnung = "Achse", zeichnungsnummer = "Z-2041-12", werkstoff = bestellt, menge = 10, einheit = "STK", vonHand = true, preis = 25m, preisgrund = "Telefonisch vereinbart" } },
        }, HttpStatusCode.Created);
        var v = (await Get(vertrieb, $"{Pfad(a)}/artikelvorschlaege?position=10&artikel=50000002")).AsArray().Single()!;
        Assert.Equal(andererWerkstoff, v["unterschiede"]!.AsArray().Select(u => T(u!, "artikel")).SingleOrDefault());
        if (andererWerkstoff is not null)
        {
            a = await Post(vertrieb, $"{Pfad(a)}/artikel", new { version = I(a, "version"), position = 10, artikel = "50000002", grund = "Kunde stellt um" });
            Assert.Equal(("EN AW-6082", andererWerkstoff), (T(a["abweichungen"]![0], "lautBestellung"), T(a["abweichungen"]![0], "unserWert")));
        }
    }

    /// <summary>Der Termin ist zugesagt, der Artikel fehlt noch: Der Auftrag liegt weiter bei der Arbeitsvorbereitung und steht in ihrer Liste.</summary>
    [DatenbankFact]
    public async Task Nach_der_Zusage_bleibt_der_Auftrag_bei_der_Arbeitsvorbereitung_solange_der_Artikel_fehlt()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await OhneArtikel(vertrieb, "HP-1003", "ZU-2");
        a = await Zusagen(av, await Get(av, Pfad(a)));
        Assert.Equal("Arbeitsvorbereitung", T(a, "wartetAuf"));
        Assert.Equal(1, I(await Get(av, $"{A}?wartetAuf=Arbeitsvorbereitung&suche={T(a, "nummer")}"), "treffer"));
        Assert.Equal(0, I(await Get(av, $"{A}?wartetAuf=Vertrieb&suche={T(a, "nummer")}"), "treffer"));
    }

    /// <summary>Der passende Artikel ist dasselbe Teil mit einer Nummer: Die Zusage bleibt.</summary>
    [DatenbankFact]
    public async Task Passender_Artikel_laesst_die_Zusage_stehen()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await OhneArtikel(vertrieb, "Z-2041-12", "ZU-3");
        var zugesagt = T(Position(await Zusagen(av, await Get(av, Pfad(a))))["einteilung"], "bestaetigterTermin");
        Assert.NotNull(zugesagt);
        var e = (await Get(vertrieb, Pfad(a))).DeepClone();
        Position(e)["artikel"] = "50000002";
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal(zugesagt, T(Position(a)["einteilung"], "bestaetigterTermin"));
    }
}
