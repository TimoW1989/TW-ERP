using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kalkulation.Domain.Folgen;
using TwErp.Kalkulation.Domain.Fremdleistungen;

namespace TwErp.Kalkulation.Tests;

/// <summary>Vertrieb ändert Mengen, Kalkulator rechnet nach: was eine Nachkalkulation auslöst und was in die neue Fassung übergeht.</summary>
public class NachkalkulationTests
{
    private static readonly int[] Alt = [10, 50, 200];

    private static Rechengrundlage G(string index = "A", string? werkstoff = "C45", string? oberflaeche = null, bool beigestellt = false, int haupt = 50, params int[] mengen) =>
        new(index, werkstoff, oberflaeche, beigestellt, mengen.Length == 0 ? Alt : mengen, haupt);

    private static IReadOnlyList<string> Texte(Rechengrundlage? grundlage, Rechengrundlage angefragt, string? index = "A") =>
        [.. Nachkalkulationsregeln.Abweichungen(grundlage, index, Alt, angefragt).Select(a => a.Text)];

    /// <summary>Drehteil: 30 min rüsten, 1 min je Stück zu 60 €/h, C45 0,5 kg je Stück zu 2 €/kg.</summary>
    private static Kalkulationsauftrag Auftrag(Materialposition? material = null, Fremdbezug? fremd = null) => new("Buchse", 50, 0m, null,
        [new Arbeitsgang("0010", "Drehen", 30m, 1m, 30m, 30m), .. fremd is null ? Array.Empty<Arbeitsgang>() : [new Arbeitsgang("0020", "Brünieren", 0m, 0m, 0m, Fremd: fremd)]], [], [],
        Materialpositionen: [material ?? new Materialposition("C45", Werkstoff: "1.0503", Form: "StangeRund", Mass1: 40m, Laenge: 50m, KgJeZuschnitt: 0.5m, PreisEuro: 2m, Preisherkunft: Preisherkunft.Materialpreis)],
        Teil: new Teilbezug("100001", "A"), Staffelmengen: Alt);

    [Fact]
    public void Neue_Mengen_loesen_aus_vorhandene_nicht()
    {
        Assert.Equal(["Mengen 10 / 50 / 200 Stk → 80 / 1.000 Stk"], Texte(G(), G(haupt: 80, mengen: [80, 1000])));
        // Eine Menge weniger oder eine andere Hauptmenge aus derselben Staffel: Der Preis steht schon da.
        Assert.Empty(Texte(G(), G(haupt: 200, mengen: [10, 200])));
        // Ohne Grundlage (Kalkulation von früher) zählt allein die Kalkulation.
        Assert.Equal(["Mengen 10 / 50 / 200 Stk → 10 / 75 Stk"], Texte(null, G(haupt: 10, mengen: [10, 75])));
        // Schon beim Kalkulieren angefragt, der Kalkulator hat sie bewusst weggelassen.
        Assert.Empty(Texte(G(mengen: [10, 50, 200, 500]), G(mengen: [10, 50, 500])));
    }

    [Fact]
    public void Index_Werkstoff_Oberflaeche_und_Beistellung_loesen_aus_Schreibweisen_nicht()
    {
        Assert.Equal(["Index A → B", "Werkstoff C45 → 42CrMo4", "Oberfläche ohne Angabe → brüniert", "Material von uns beschafft → vom Kunden beigestellt"],
            Texte(G(), G("B", "42CrMo4", "brüniert", true)));
        Assert.Empty(Texte(G(oberflaeche: "Brüniert"), G("a", " c 45", "brüniert ")));
        Assert.Empty(Texte(G(), G("offen")));
        // Texte von früher sind unbekannt: nichts behaupten.
        Assert.Empty(Texte(null, G(werkstoff: "42CrMo4", oberflaeche: "brüniert")));
    }

    [Property]
    public Property Unveraenderte_Angaben_loesen_nie_aus() => Prop.ForAll(ArbMap.Default.ArbFor<PositiveInt[]>().Filter(m => m.Length > 0), m =>
    {
        var g = G(haupt: m[0].Get, mengen: [.. m.Select(x => x.Get)]);
        return Nachkalkulationsregeln.Abweichungen(g, "A", Alt, g).Count == 0;
    });

    [Fact]
    public void Frist_liegt_nie_nach_der_Angebotsfrist_und_nie_in_der_Vergangenheit()
    {
        var (heute, vorschlag) = (new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 23));
        Assert.Equal(vorschlag, Nachkalkulationsregeln.Frist(heute, vorschlag, null));
        Assert.Equal(vorschlag, Nachkalkulationsregeln.Frist(heute, vorschlag, new(2027, 1, 8)));
        Assert.Equal(new DateOnly(2026, 12, 22), Nachkalkulationsregeln.Frist(heute, vorschlag, new(2026, 12, 22)));
        Assert.Equal(heute, Nachkalkulationsregeln.Frist(heute, vorschlag, new(2026, 12, 18)));
    }

    [Fact]
    public void Neue_Staffel_von_Hand_nachgerechnet_alles_andere_bleibt()
    {
        var angefragt = G(haupt: 80, mengen: [80, 200]);
        var (neu, offen) = Nachkalkulationsregeln.Uebertragen(Auftrag(), Nachkalkulationsregeln.Abweichungen(G(), "A", Alt, angefragt), angefragt, null);
        Assert.Empty(offen);
        Assert.Equal((80, "80 200"), (neu.Losgroesse, string.Join(' ', neu.Staffelmengen!)));
        Assert.Equal(Auftrag().Arbeitsgaenge, neu.Arbeitsgaenge);
        Assert.Equal(Auftrag().Materialpositionen, neu.Materialpositionen);
        // Fertigung = 30 + m € (60 €/h = 1 €/min), Material = m × 0,5 kg × 2 €/kg × 1,08 (MGK); darauf × 1,15 (VwVt) × 1,12 (Gewinn) / 0,98 (Skonto) = × 1,3142857.
        //  50 Stk: ( 80 +  54,0) × 1,3142857 /  50 = 3,5223 → 3,52
        //  80 Stk: (110 +  86,4) × 1,3142857 /  80 = 3,2266 → 3,23
        // 200 Stk: (230 + 216,0) × 1,3142857 / 200 = 2,9309 → 2,93
        decimal[] Preise(Kalkulationsauftrag a, params int[] mengen) => [.. Kalkulationsrechnung.Staffel(a, mengen, null).Select(s => s.PreisJePreiseinheit)];
        Assert.Equal([3.52m, 2.93m], Preise(Auftrag(), 50, 200));
        Assert.Equal([3.23m, 2.93m], Preise(neu, 80, 200));
    }

    [Fact]
    public void Nur_Mengen_innerhalb_der_Staffel_brauchen_keine_Pruefung()
    {
        IReadOnlyList<string> Punkte(Kalkulationsauftrag a, params int[] mengen)
        {
            var g = G(haupt: mengen[0], mengen: mengen);
            return Nachkalkulationsregeln.Pruefpunkte(a, Nachkalkulationsregeln.Abweichungen(G(), "A", Alt, g), Alt, mengen);
        }
        Assert.Empty(Punkte(Auftrag(), 80, 120));
        Assert.Equal(["Angefragt sind Mengen außerhalb von 10 / 200 Stk: Verfahren, Vorrichtung und Zeiten prüfen."], Punkte(Auftrag(), 80, 1000));
        var fremd = new Fremdbezug(Abrechnungsbasis.JeStueck, 1m);
        Assert.Equal(["Arbeitsgang 0020 Brünieren: Der Fremdpreis hat keine Staffel und gilt für jede Menge gleich."], Punkte(Auftrag(fremd: fremd), 80));
        Assert.Empty(Punkte(Auftrag(fremd: fremd with { Staffel = [new(0m, 1m), new(100m, 0.8m)] }), 80));
    }

    [Fact]
    public void Werkstoff_wechselt_nur_mit_Preis_aus_dem_Stamm()
    {
        var angefragt = G(werkstoff: "42CrMo4");
        var aenderungen = Nachkalkulationsregeln.Abweichungen(G(), "A", Alt, angefragt);
        var (neu, offen) = Nachkalkulationsregeln.Uebertragen(Auftrag(), aenderungen, angefragt, new Zielwerkstoff("42CrMo4", "1.7225", "42CrMo4", 7.8m, 2.6m, new(2026, 12, 1)));
        Assert.Empty(offen);
        Assert.Equal(("1.7225", 2.6m, 40m), (neu.Materialpositionen![0].Werkstoff, neu.Materialpositionen[0].PreisEuro, neu.Materialpositionen[0].Mass1));

        foreach (var ziel in new[] { new Zielwerkstoff("42CrMo4", null), new Zielwerkstoff("42CrMo4", "1.7225", "42CrMo4", 7.8m) })
        {
            var (bleibt, hinweis) = Nachkalkulationsregeln.Uebertragen(Auftrag(), aenderungen, angefragt, ziel);
            Assert.Equal(Auftrag().Materialpositionen, bleibt.Materialpositionen);
            Assert.Contains("gerechnet ist weiter mit C45", Assert.Single(hinweis), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Beistellung_nimmt_den_Preis_heraus_und_bringt_ihn_zurueck()
    {
        var bei = G(beigestellt: true);
        var (ohne, _) = Nachkalkulationsregeln.Uebertragen(Auftrag(), Nachkalkulationsregeln.Abweichungen(G(), "A", Alt, bei), bei, null);
        Assert.Equal((true, null), (ohne.Materialpositionen![0].Beigestellt, ohne.Materialpositionen[0].PreisEuro));
        // 50 Stk ohne Material: 80 × 1,3142857 / 50 = 2,1029 → 2,10
        Assert.Equal(2.10m, Kalkulationsrechnung.Berechne(ohne).PreisJePreiseinheit);

        var zurueck = Nachkalkulationsregeln.Abweichungen(bei, "A", Alt, G());
        var (mit, offen) = Nachkalkulationsregeln.Uebertragen(ohne, zurueck, G(), new Zielwerkstoff("C45", "1.0503", "C45", 7.85m, 2m, new(2026, 12, 1)));
        Assert.Empty(offen);
        Assert.Equal((false, 2m, Preisherkunft.Materialpreis), (mit.Materialpositionen![0].Beigestellt, mit.Materialpositionen[0].PreisEuro, mit.Materialpositionen[0].Preisherkunft));
        // Ohne Richtpreis bleibt die Beistellung stehen und steht als offen da, statt mit 0 € zu rechnen.
        Assert.Single(Nachkalkulationsregeln.Uebertragen(ohne, zurueck, G(), null).Offen);
    }
}
