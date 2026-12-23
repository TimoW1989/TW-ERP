using System.Globalization;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Bezeichnungsvorschlag je Vorlage (Referenzen von Hand) und seine Eigenschaften, dazu das Gewicht, das die Anlage sofort zeigt.</summary>
public class ArtikelbezeichnungTests
{
    private static string? V(string vorlage, Halbzeugform form, Masse m, string? werkstoff = null, Werkstoffart? art = null, string? farbe = null, string? sorte = null,
        Rezyklatart rezyklat = Rezyklatart.Neuware, Oberflaeche? oberflaeche = null, decimal? endstaerke = null) =>
        Artikelbezeichnung.Vorschlag(new(Artikelvorlagen.Finde(vorlage)!, form, m, werkstoff, art, sorte, farbe, rezyklat, oberflaeche, endstaerke));

    [Fact]
    public void Halbzeuge_und_Zuschnitte_wie_im_Demomandanten()
    {
        Assert.Equal("Platte PE 1000 natur REIN 20 mm, 3050 × 1250", V("pressplatte", Halbzeugform.Platte, new(20m, null, null, 3050m, 1250m), "PE 1000", Werkstoffart.Kunststoff, "natur", "REIN", oberflaeche: Oberflaeche.Gehobelt));
        Assert.Equal("Platte PE 1000 natur REIN 20 mm pressblank, 3050 × 1250", V("pressplatte", Halbzeugform.Platte, new(20m, null, null, 3050m, 1250m), "PE 1000", Werkstoffart.Kunststoff, "natur", "REIN", oberflaeche: Oberflaeche.Pressblank));
        Assert.Equal("Platte PE 1000 schwarz (Regenerat) 20 mm, 2000 × 1000", V("pressplatte", Halbzeugform.Platte, new(20m, null, null, 2000m, 1000m), "PE 1000", Werkstoffart.Kunststoff, "schwarz", "Schwarz", Rezyklatart.Rezyklat));
        Assert.Equal("Platte PE 500 Schwarz-Bunt (Regenerat) 20 mm", V("pressplatte", Halbzeugform.Platte, new(20m), "PE 500", Werkstoffart.Kunststoff, "schwarz", "Schwarz-Bunt", Rezyklatart.Rezyklat));
        Assert.Equal("Rundstahl Ø 40 C45", V("stange", Halbzeugform.StangeRund, new(40m, null, null, 6000m), "C45", Werkstoffart.Stahl));
        Assert.Equal("Rundstange Ø 40,5 POM-C natur REIN", V("stange", Halbzeugform.StangeRund, new(40.500m), "POM-C", Werkstoffart.Kunststoff, "natur", "REIN"));
        Assert.Equal("Sechskantstange SW 17 CuZn39Pb3", V("stange", Halbzeugform.StangeSechskant, new(17m), "CuZn39Pb3", Werkstoffart.Buntmetall));
        Assert.Equal("Vierkantstahl 30 × 30 S235JR", V("stange", Halbzeugform.StangeVierkant, new(30m), "S235JR", Werkstoffart.Stahl));
        Assert.Equal("Flachstahl 50 × 10 S235JR", V("stange", Halbzeugform.Flach, new(50m, 10m), "S235JR", Werkstoffart.Stahl));
        Assert.Equal("Rohr Ø 60,3 × 5 1.4301", V("rohr", Halbzeugform.Rohr, new(60.3m, 5m), "1.4301", Werkstoffart.Edelstahl));
        Assert.Equal("Rechteckrohr 40 × 20 × 2 S235JR", V("rohr", Halbzeugform.RohrRechteck, new(40m, 20m, 2m), "S235JR", Werkstoffart.Stahl));
        Assert.Equal("Blech S235JR 3 mm, Tafel 3000 × 1500", V("blech", Halbzeugform.Blech, new(3m, null, null, 3000m, 1500m), "S235JR", Werkstoffart.Stahl));
        Assert.Equal("Profil PE 1000 schwarz (Regenerat), 3000 mm", V("extrusionsprofil", Halbzeugform.Profil, new(Laenge: 3000m), "PE 1000", Werkstoffart.Kunststoff, "schwarz", "Schwarz", Rezyklatart.Rezyklat));
        Assert.Equal("Profil PP-H, 6000 mm", V("profil", Halbzeugform.Profil, new(Laenge: 6000m), "PP-H", Werkstoffart.Kunststoff));
        Assert.Equal("Zuschnitt PE 1000 schwarz (Regenerat) 500 × 300 × 20", V("zuschnitt", Halbzeugform.Platte, new(20m, null, null, 500m, 300m), "PE 1000", Werkstoffart.Kunststoff, "schwarz", "Schwarz", Rezyklatart.Rezyklat));
        Assert.Equal("Zuschnitt PE 1000 natur REIN 400 × 400 × 18", V("zuschnitt", Halbzeugform.Platte, new(20m, null, null, 400m, 400m), "PE 1000", Werkstoffart.Kunststoff, "natur", "REIN", endstaerke: 18m));
    }

    [Fact]
    public void Rohstoffe_nennen_Werkstoff_Farbe_und_Sorte_Teile_haben_keinen_Vorschlag()
    {
        Assert.Equal("Granulat PE 1000 natur REIN", V("granulat", Halbzeugform.Granulat, new(), "PE 1000", Werkstoffart.Kunststoff, "natur", "REIN"));
        Assert.Equal("Pulver PA 6 natur REIN", V("granulat", Halbzeugform.Pulver, new(), "PA 6", Werkstoffart.Kunststoff, "natur", "REIN"));
        Assert.Equal("Mahlgut PE 500 Confetti-Bunt", V("mahlgut", Halbzeugform.Granulat, new(), "PE 500", Werkstoffart.Kunststoff, "bunt", "Confetti-Bunt", Rezyklatart.Mahlgut));
        Assert.Equal("Pulverlack RAL 7016", V("pulverlack", Halbzeugform.Pulver, new(), farbe: " RAL  7016 "));
        Assert.Null(V("masterbatch", Halbzeugform.Granulat, new()));
        foreach (var teil in Artikelvorlagen.Alle.Where(v => v.Art is Artikelart.Fertigteil or Artikelart.Baugruppe or Artikelart.Handelsware or Artikelart.Hilfsstoff or Artikelart.Dienstleistung))
        {
            Assert.Null(V(teil.Kennung, Halbzeugform.Teil, new(), "C45", Werkstoffart.Stahl, "blau"));
        }
        // Ohne Werkstoff oder Maß entsteht nichts Halbes.
        Assert.Null(V("pressplatte", Halbzeugform.Platte, new(20m)));
        Assert.Null(V("pressplatte", Halbzeugform.Platte, new(null, null, null, 2000m, 1000m), "PE 1000"));
        Assert.Null(V("rohr", Halbzeugform.Rohr, new(60m), "1.4301"));
    }

    [Theory]
    [InlineData(Werkstoffart.Stahl, "1.0503", "C45", "Vergütungsstahl", "C45")]
    [InlineData(Werkstoffart.Stahl, "1.7225", "42CrMo4", null, "42CrMo4")]
    [InlineData(Werkstoffart.Edelstahl, "1.4301", "X5CrNi18-10", "V2A", "1.4301")]
    [InlineData(Werkstoffart.Aluminium, "EN AW-6082", "EN AW-AlSi1MgMn", "AlMgSi1", "EN AW-6082")]
    [InlineData(Werkstoffart.Kunststoff, "PE1000", "PE-UHMW (PE 1000)", "PE 1000", "PE 1000")]
    [InlineData(Werkstoffart.Kunststoff, "PVDF", "PVDF natur", " ", "PVDF natur")]
    public void Ueblicher_Name_des_Werkstoffs(Werkstoffart art, string nummer, string bezeichnung, string? kurzname, string erwartet) =>
        Assert.Equal(erwartet, Artikelbezeichnung.Werkstoffname(art, nummer, bezeichnung, kurzname));

    private static readonly Gen<decimal> Mass = Gen.Choose(1, 6_000_000).Select(x => x / 1000m);

    private static readonly Gen<string?> Wort = Gen.Elements<string?>(null, "", " ", "natur", "schwarz", "Schwarz", "REIN", "Schwarz-Bunt", "RAL  7016", "x;y", new string('L', 80));

    private static readonly Gen<Artikelvorlage> Vorlage = Gen.Elements(Artikelvorlagen.Alle.AsEnumerable());

    private static readonly Gen<Bezeichnungsangaben> Angaben =
        from v in Vorlage
        from form in Gen.Elements(v.Formen.AsEnumerable())
        from m in Gen.ArrayOf(Mass, 5)
        from w in Wort
        from s in Wort
        from f in Wort
        from r in Gen.Elements(Enum.GetValues<Rezyklatart>())
        from o in Gen.Elements<Oberflaeche?>(null, Oberflaeche.Gehobelt, Oberflaeche.Pressblank)
        select new Bezeichnungsangaben(v, form, Halbzeuggeometrie.Normieren(form, new(m[0], m[1], m[2], m[3], m[4])), w, Werkstoffart.Kunststoff, s, f, r, o);

    /// <summary>Für jede Vorlage und jeden Text: gleich bei gleicher Eingabe, höchstens 120 Zeichen, sauber getrennt, nie leer.</summary>
    [Property(MaxTest = 500)]
    public Property Vorschlag_ist_immer_eine_saubere_Bezeichnung() =>
        Prop.ForAll(Angaben.ToArbitrary(), a =>
        {
            var v = Artikelbezeichnung.Vorschlag(a);
            return v == Artikelbezeichnung.Vorschlag(a with { }) && (v is null || (v.Length is > 0 and <= Artikelregeln.BezeichnungMaxLaenge && v == v.Trim() && !v.Contains("  ", StringComparison.Ordinal)));
        });

    /// <summary>Zwei Platten mit verschiedenen Maßen, Oberflächen oder Einordnungen heißen nie gleich.</summary>
    [Property(MaxTest = 500)]
    public Property Verschiedene_Platten_heissen_verschieden() =>
        Prop.ForAll((from m in Gen.ArrayOf(Mass, 3) from n in Gen.ArrayOf(Mass, 3) from tausch in Gen.Choose(0, 7) from o in Gen.Elements(Enum.GetValues<Oberflaeche>()) select (m, n, tausch, o)).ToArbitrary(), x =>
        {
            decimal W(int i) => (x.tausch >> i & 1) == 1 ? x.n[i] : x.m[i];
            string B(decimal d, decimal l, decimal b, Oberflaeche o) => V("pressplatte", Halbzeugform.Platte, new(d, null, null, l, b), "PE 1000", Werkstoffart.Kunststoff, "natur", "REIN", oberflaeche: o)!;
            var gleich = (x.m[0], x.m[1], x.m[2], Oberflaeche.Gehobelt) == (W(0), W(1), W(2), x.o);
            return B(x.m[0], x.m[1], x.m[2], Oberflaeche.Gehobelt) == B(W(0), W(1), W(2), x.o) == gleich;
        });

    /// <summary>Das sofort gezeigte Gewicht: kg/Stk = kg/m² × Fläche, und der Rechenweg nennt Maße und Ergebnis.</summary>
    [Property(MaxTest = 300)]
    public Property Gewicht_der_Platte_aus_Mass_und_Dichte_mit_Rechenweg() =>
        Prop.ForAll(Gen.Choose(1, 4000).Three().ToArbitrary(), Gen.Choose(500, 9000).Select(x => x / 1000m).ToArbitrary(), (lbd, dichte) =>
        {
            var (l, b, d) = ((decimal)lbd.Item1, (decimal)lbd.Item2, (decimal)lbd.Item3);
            var (fehler, e) = Artikelregeln.Pruefe(new(null, "P", Artikelart.Eigenhalbzeug, Halbzeugform.Platte, new(d, null, null, l, b), null, dichte, "KG", "STK", null, "M2", []), _ => false);
            var stueck = Umrechner.Umrechnen(new Menge(1m, "STK"), "KG", e!.Umrechnung).Wert.Wert;
            var flaeche = Umrechner.Umrechnen(new Menge(1m, "M2"), "KG", e.Umrechnung).Wert.Wert * l * b / 1_000_000m;
            var weg = e.Bezug.Single(x => x.Einheit == "STK").Rechenweg;
            return fehler.Count == 0 && Math.Abs(stueck - l * b * d * dichte / 1_000_000m) <= 0.000000001m && Math.Abs(stueck - flaeche) <= 0.00001m
                && weg.Contains(Halbzeuggeometrie.Z(d, 3), StringComparison.Ordinal) && weg.EndsWith(" kg", StringComparison.Ordinal);
        });

    [Fact]
    public void Gewicht_der_freigegebenen_Vorlage_37_2_kg()
    {
        // 2000 × 1000 × 20 mm = 40 000 cm³ × 0,93 g/cm³ = 37,2 kg.
        var kg = Halbzeuggeometrie.Bezugsmassen(Halbzeugform.Platte, new(20m, null, null, 2000m, 1000m), 0.93m).Single(b => b.Einheit == "STK");
        Assert.Equal("37.2", kg.KgJeEinheit.ToString("0.###", CultureInfo.InvariantCulture));
        Assert.EndsWith("= 37,2 kg", kg.Rechenweg, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.5, true)]
    [InlineData(0, false)]
    [InlineData(18, false)]
    public void Dickentoleranz_groesser_null_und_kleiner_als_die_Dicke(double toleranz, bool erlaubt)
    {
        var (fehler, _) = Artikelregeln.Pruefe(new(null, "Z", Artikelart.Standardzuschnitt, Halbzeugform.Platte, new(20m, null, null, 500m, 300m), null, 0.93m, "STK", "STK", null, null, [],
            Endstaerke: 18m, DickentoleranzMm: (decimal)toleranz), _ => false);
        Assert.Equal(!erlaubt, fehler.ContainsKey("dickentoleranzMm"));
    }
}
