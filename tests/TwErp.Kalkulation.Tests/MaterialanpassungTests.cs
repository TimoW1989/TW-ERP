using FsCheck.Xunit;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Folgen;

namespace TwErp.Kalkulation.Tests;

/// <summary>Material eines Ähnlichteils auf das eigene Teil bringen: dessen Werkstoff und Maße haben Vorrang, der Preis gehört zum Werkstoff.</summary>
public class MaterialanpassungTests
{
    private static readonly DateOnly Stand = new(2026, 12, 1);
    private static readonly Zielwerkstoff Legiert = new("42CrMo4+QT", "1.7225", "42CrMo4", 7.85m, 1.90m, Stand);
    private static readonly Zielwerkstoff Gleich = new("C45", "1.0503", "C45", 7.85m, 1.35m, Stand);

    private static Materialposition Welle(string einheit = "KG", string? artikel = "30000010") => new("C45 rund 60", Artikel: artikel, Werkstoff: "1.0503", Form: "StangeRund", Mass1: 60m, Laenge: 183m, DichteGcm3: 7.85m,
        TeileJeZuschnitt: 2, Einheit: einheit, PreisEuro: 1.35m, Preisherkunft: Preisherkunft.Materialpreis, Preisstand: Stand, KgJeZuschnitt: 4.06m);

    private static (Materialposition Material, string Pruefen) Eins(Materialposition p, Zielwerkstoff? ziel, string? bezeichnung)
    {
        var (positionen, pruefen) = Materialanpassung.Anpassen([p], ziel, bezeichnung);
        return (Assert.Single(positionen), string.Join(" | ", pruefen));
    }

    [Fact]
    public void Werkstoff_und_Masse_des_Teils_ersetzen_die_fremden()
    {
        var (m, pruefen) = Eins(Welle(), Legiert, "Welle Ø50 × 140");
        Assert.Equal(("42CrMo4", null, "1.7225", "StangeRund", 50m, 140m, 1), (m.Bezeichnung, m.Artikel, m.Werkstoff, m.Form, m.Mass1, m.Laenge, m.TeileJeZuschnitt));
        Assert.Equal((1.90m, Preisherkunft.Materialpreis, Stand, (decimal?)null), (m.PreisEuro, m.Preisherkunft, m.Preisstand, m.KgJeZuschnitt));
        Assert.Contains("nicht 1.0503", pruefen, StringComparison.Ordinal);
        Assert.Contains("50 × 140 ist das Maß des Teils ohne Aufmaß", pruefen, StringComparison.Ordinal);
    }

    /// <summary>Anderes Material oder andere Maße: Der Verschnittplan des anderen Teils gilt nicht mehr, sein Prozentsatz bleibt als Wert von Hand.</summary>
    [Fact]
    public void Verschnittplan_des_anderen_Teils_gilt_nicht_mehr()
    {
        var geplant = Welle() with { VerschnittProzent = 2.65m, Verschnittnachweis = "Verschnittplan 24.12.2026", Verschnittmenge = 12 };
        foreach (var (ziel, bezeichnung) in new[] { (Legiert, "Welle Ø60 × 183"), (Gleich, "Welle Ø50 × 140"), (Gleich, "Welle") })
        {
            var m = Eins(geplant, ziel, bezeichnung).Material;
            Assert.Equal((null, null, 2.65m), (m.Verschnittnachweis, m.Verschnittmenge, m.VerschnittProzent));
        }
        Assert.Equal(geplant, Eins(geplant, Gleich, "Welle Ø60 × 183").Material);
    }

    [Fact]
    public void Ohne_Richtpreis_bleibt_der_Preis_offen_statt_fremd()
    {
        var (m, pruefen) = Eins(Welle(), Legiert with { PreisEuro = null }, "Welle Ø50 × 140");
        Assert.Null(m.PreisEuro);
        Assert.Contains("ohne Materialpreis", pruefen, StringComparison.Ordinal);
        (m, pruefen) = Eins(Welle(), new("Sonderstahl X9", null), "Welle Ø50 × 140");
        Assert.Equal((null, null, null, "Sonderstahl X9"), (m.Werkstoff, m.DichteGcm3, m.PreisEuro, m.Bezeichnung));
        Assert.Contains("im Stamm nicht gefunden", pruefen, StringComparison.Ordinal);
    }

    [Fact]
    public void Was_die_Position_nicht_sagt_bleibt_und_ist_zu_pruefen()
    {
        var (m, pruefen) = Eins(Welle(), null, "Welle");
        Assert.Equal(Welle(), m);
        Assert.Contains("nennt keinen Werkstoff", pruefen, StringComparison.Ordinal);
        Assert.Contains("Maße des Zuschnitts stammen vom anderen Teil", pruefen, StringComparison.Ordinal);
        // Gleicher Werkstoff, gleiche Maße: nichts zu prüfen.
        Assert.Equal((Welle(), ""), Eins(Welle(), Gleich, "Welle Ø60 × 183"));
    }

    [Theory]
    [InlineData("Platte", "Halteplatte 80 × 120 × 15", 15, null, 120, 80)]
    [InlineData("Flach", "Leiste 120 × 10 × 40", 40, 10, 120, null)]
    [InlineData("Rohr", "Buchse Ø60 × 40", null, null, null, null)]
    [InlineData("StangeRund", "Buchse Ø60 × Ø40 × 20", null, null, null, null)]
    [InlineData("Platte", "Platte 120 × 80", null, null, null, null)]
    [InlineData("StangeRund", "Klotz 50 × 40 × 30", null, null, null, null)]
    public void Masse_nur_wo_die_Zuordnung_eindeutig_ist(string form, string bezeichnung, int? mass1, int? mass2, int? laenge, int? breite)
    {
        var (m, pruefen) = Eins(Welle() with { Form = form, Mass2 = 5m, Breite = 7m, Endstaerke = 3m }, Gleich, bezeichnung);
        Assert.Equal(((decimal?)mass1, (decimal?)mass2, (decimal?)laenge, (decimal?)breite, (decimal?)null), (m.Mass1, m.Mass2, m.Laenge, m.Breite, m.Endstaerke));
        Assert.Contains(mass1 is null ? "nicht sicher zuordnen" : "ohne Aufmaß", pruefen, StringComparison.Ordinal);
    }

    [Fact]
    public void Preis_je_Stueck_gilt_nur_fuer_die_alten_Masse_und_Kaufteile_werden_genannt()
    {
        Assert.Null(Eins(Welle("STK"), Gleich, "Welle Ø50 × 140").Material.PreisEuro);
        Assert.Equal(1.35m, Eins(Welle(), Gleich, "Welle Ø50 × 140").Material.PreisEuro);
        var lager = new Materialposition("Kugellager", Materialart.Menge, Einheit: "STK", PreisEuro: 4m);
        var (positionen, pruefen) = Materialanpassung.Anpassen([Welle(), lager], Gleich, "Welle Ø60 × 183");
        Assert.Equal(lager, positionen[1]);
        Assert.Equal(["Material „Kugellager“ stammt vom anderen Teil."], pruefen);
    }

    /// <summary>Ein Preis steht nie neben einem Werkstoff, zu dem er nicht gehört, und jede Änderung ist genannt.</summary>
    [Property]
    public bool Preis_gehoert_immer_zum_Werkstoff(bool gleich, bool richtpreis, bool beigestellt, byte d, byte l)
    {
        var ziel = (gleich ? Gleich : Legiert) with { PreisEuro = richtpreis ? 2.22m : null };
        var alt = Welle() with { Beigestellt = beigestellt, PreisEuro = beigestellt ? null : 1.35m };
        var (m, pruefen) = Eins(alt, ziel, $"Welle Ø{d + 1} × {l + 1}");
        return m.Werkstoff == ziel.Nummer && m.Mass1 == d + 1 && m.Laenge == l + 1
            && m.PreisEuro == (beigestellt ? null : gleich ? 1.35m : ziel.PreisEuro)
            && (m == alt || pruefen.Length > 0);
    }
}
