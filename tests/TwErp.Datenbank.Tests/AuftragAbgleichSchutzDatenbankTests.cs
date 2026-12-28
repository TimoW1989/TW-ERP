using System.Net;
using System.Text.Json.Nodes;

namespace TwErp.Datenbank.Tests;

/// <summary>Abnahme von Welle 14: Wege, auf denen eine Abweichung oder eine Freigabe still verschwand.</summary>
public sealed partial class AuftragDatenbankTests
{
    private static async Task<JsonNode> OhneZeile(HttpClient c, JsonNode a, JsonNode zeile, HttpStatusCode erwartet = HttpStatusCode.OK) =>
        await Lies(await c.DeleteAsync(U($"{Pfad(a)}/abweichungen/{T(zeile, "id")}?version={I(a, "version")}")), erwartet);

    /// <summary>Bestellt ist HP-1010, geliefert wird mit Grund der Artikel mit Z-2041-12. Solange er zugeordnet ist, erfährt es der Kunde: Die Zeile lässt sich weder entfernen noch umschreiben, nur entscheiden.</summary>
    [DatenbankFact]
    public async Task Abweichung_eines_anders_zugeordneten_Artikels_bleibt_stehen()
    {
        using var vertrieb = await Vertrieb();
        var a = await OhneArtikel(vertrieb, "HP-1010", "ZU-S1");
        a = await Post(vertrieb, Pfad(a) + "/artikel", new { version = I(a, "version"), position = 10, artikel = "50000002", grund = "Kunde hat umgezeichnet" });
        Assert.Contains("zugeordnet", T(await OhneZeile(vertrieb, a, Zeile(a, "Zeichnung"), HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
        await Abweichung(vertrieb, a, "Zeichnung", "UnserWertBleibt", laut: "Z-2041-12", erwartet: HttpStatusCode.BadRequest);
        await Abweichung(vertrieb, a, "Zeichnung", "UnserWertBleibt", laut: "HP-9999", erwartet: HttpStatusCode.BadRequest);
        a = await Abweichung(vertrieb, a, "Zeichnung", "Rueckfrage");
        a = await Abweichung(vertrieb, a, "Zeichnung", "UnserWertBleibt");
        Assert.Equal(("HP-1010", "Z-2041-12", "UnserWertBleibt"), (T(Zeile(a, "Zeichnung"), "lautBestellung"), T(Zeile(a, "Zeichnung"), "unserWert"), T(Zeile(a, "Zeichnung"), "entscheidung")));

        // Was jemand selbst eingetragen hat, entfernt er auch wieder.
        a = await Abweichung(vertrieb, a, "Oberflaeche", "Offen", laut: "verzinkt");
        a = await OhneZeile(vertrieb, a, Zeile(a, "Oberflaeche"));

        // Ein anderer Artikel an der Position ist eine neue Wahl: Der alte Grund gilt für ihn nicht.
        var e = a.DeepClone();
        (Position(e)["artikel"], Position(e)["index"]) = ("50000001", null);
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Null(T(Position(a), "artikelgrund"));
        Assert.DoesNotContain(Liste(a, "hinweise"), x => x.ToString().Contains("umgezeichnet", StringComparison.Ordinal));
        Assert.Equal("Z-2041-07", T(Zeile(a, "Zeichnung"), "unserWert"));
    }

    /// <summary>Die Lieferbedingung der Bestellung ist als Abweichung eingetragen und wird dann im Kopf abgetippt: Das ist dieselbe Übernahme und braucht dieselbe zweite Person.</summary>
    [DatenbankFact]
    public async Task Abgetippte_Lieferbedingung_der_Bestellung_ist_uebernommen()
    {
        using var vertrieb = await Vertrieb();
        var a = await Bestaetigbar("AB-S2", "4500-ABS2");
        var unsere = T(a, "lieferbedingung");
        a = await Abweichung(vertrieb, a, "Lieferbedingung", "Offen", position: null, laut: "frei Haus, ohne Mehrkosten");
        var e = a.DeepClone();
        e["lieferbedingung"] = "frei Haus, ohne Mehrkosten";
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal(("Uebernommen", unsere), (T(Zeile(a, "Lieferbedingung"), "entscheidung"), T(Zeile(a, "Lieferbedingung"), "unserWert")));
        Assert.Equal((true, "Freigabe", false), (a["freigabepflichtig"]!.GetValue<bool>(), T(a, "wartetAuf"), a["darfFreigeben"]!.GetValue<bool>()));
        await Bestaetigen(vertrieb, a, HttpStatusCode.BadRequest);
        a = await OhneZeile(vertrieb, a, Zeile(a, "Lieferbedingung"));
        Assert.Equal((unsere, false), (T(a, "lieferbedingung"), a["freigabepflichtig"]!.GetValue<bool>()));
    }
}
