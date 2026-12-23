using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Tests;

/// <summary>Auswahl der wirksamen Vorgabe: Geltung vor Datum, nie eine Zeile einer anderen Adresse oder eines anderen Artikels.</summary>
public class VorgabenTests
{
    private static readonly DateOnly Tag = new(2026, 6, 1);

    private static Vorgabezeile Rezyklat(string wert, int? adresse = null, string? artikel = null, DateOnly? ab = null) => new(Vorgabeart.Rezyklat, wert, null, adresse, artikel, ab ?? new(2026, 1, 1), null);

    private static string? Wert(IEnumerable<Vorgabezeile> zeilen, int? adresse, string? artikel, DateOnly? tag = null) => Vorgaben.Wirksam(zeilen, adresse, artikel, tag ?? Tag).SingleOrDefault()?.Wert;

    [Fact]
    public void Engere_Geltung_gewinnt_auch_gegen_ein_juengeres_Datum()
    {
        Vorgabezeile[] zeilen = [Rezyklat("Gesperrt", ab: new(2026, 5, 1)), Rezyklat("Erlaubt", artikel: "A"), Rezyklat("Erlaubt", adresse: 2), Rezyklat("Gesperrt", artikel: "B")];

        Assert.Equal("Gesperrt", Wert(zeilen, null, null));
        Assert.Equal("Erlaubt", Wert(zeilen, 2, null));
        Assert.Equal("Erlaubt", Wert(zeilen, 1, "A"));
        Assert.Equal("Gesperrt", Wert(zeilen, 2, "B")); // Artikel vor Lieferadresse
        Assert.Equal("Gesperrt", Wert(zeilen, 3, "C"));
    }

    [Fact]
    public void Gueltig_ab_zaehlt_ab_seinem_Tag()
    {
        Vorgabezeile[] zeilen = [Rezyklat("Erlaubt"), Rezyklat("Gesperrt", ab: Tag)];

        Assert.Equal("Erlaubt", Wert(zeilen, null, null, Tag.AddDays(-1)));
        Assert.Equal("Gesperrt", Wert(zeilen, null, null, Tag));
        Assert.Null(Wert(zeilen, null, null, new(2025, 12, 31)));
    }

    private static readonly Gen<Vorgabezeile> Zeile =
        from geltung in Gen.Choose(0, 2)
        from nr in Gen.Choose(1, 3)
        from ab in Gen.Choose(-3, 3)
        from gesperrt in Gen.Elements(true, false)
        select Rezyklat(gesperrt ? "Gesperrt" : "Erlaubt", geltung == 1 ? nr : null, geltung == 2 ? $"A{nr}" : null, Tag.AddDays(ab));

    private static readonly Gen<(int? Adresse, string? Artikel)> Bezug =
        from a in Gen.Choose(0, 3)
        from b in Gen.Choose(0, 3)
        select (a == 0 ? (int?)null : a, b == 0 ? null : $"A{b}");

    /// <summary>Gegen eine unabhängig geschriebene Suche: von der engsten zur weitesten Geltung, je Stufe der jüngste Beginn.</summary>
    [Property(MaxTest = 1000)]
    public Property Wirksam_ist_immer_die_engste_passende_Zeile() =>
        Prop.ForAll(Zeile.ListOf().ToArbitrary(), Bezug.ToArbitrary(), (zeilen, bezug) =>
        {
            Vorgabezeile? erwartet = null;
            foreach (var stufe in new Func<Vorgabezeile, bool>[]
            {
                z => z.Artikel is not null && z.Artikel == bezug.Artikel,
                z => z.Lieferadresse is not null && z.Lieferadresse == bezug.Adresse,
                z => z.Artikel is null && z.Lieferadresse is null,
            })
            {
                foreach (var z in zeilen.Where(z => stufe(z) && z.GueltigAb <= Tag))
                {
                    erwartet = erwartet is null || (Vorgaben.Geltung(erwartet) == Vorgaben.Geltung(z) && z.GueltigAb > erwartet.GueltigAb) ? z : erwartet;
                }
            }
            var gefunden = Vorgaben.Wirksam(zeilen, bezug.Adresse, bezug.Artikel, Tag);
            return erwartet is null ? gefunden.Count == 0 : gefunden is [var eine] && Vorgaben.Geltung(eine) == Vorgaben.Geltung(erwartet) && eine.GueltigAb == erwartet.GueltigAb;
        });

    /// <summary>Kein Weg vorbei: gilt für eine Lieferadresse die Sperre, steht sie im Ergebnis mit dieser Adresse oder als strengere Adresse ohne.</summary>
    [Property(MaxTest = 1000)]
    public Property Sperre_einer_Lieferadresse_geht_ohne_Adresse_nicht_verloren() =>
        Prop.ForAll(Zeile.ListOf().ToArbitrary(), Bezug.ToArbitrary(), (zeilen, bezug) =>
        {
            var ohne = Wert(zeilen, null, bezug.Artikel) == "Gesperrt";
            var strenger = Vorgaben.StrengereAdressen([.. zeilen], bezug.Artikel, Tag);
            return Enumerable.Range(1, 3).All(a => Wert(zeilen, a, bezug.Artikel) != "Gesperrt" || ohne || strenger.Contains(a)) && (!ohne || strenger.Count == 0);
        });

    [Theory]
    [InlineData(Vorgabeart.Rezyklat, "Gesperrt", "Gesperrt", "kein Regenerat")]
    [InlineData(Vorgabeart.Ueberlieferung, " 2,50 ", "2.5", "2,5 %")]
    [InlineData(Vorgabeart.Ueberlieferung, "0", "0", "0 %")]
    [InlineData(Vorgabeart.Unterlieferung, "100", "100", "100 %")]
    [InlineData(Vorgabeart.Begleitpapiere, "Konformitaet, Pruefprotokoll", "Pruefprotokoll,Konformitaet", "Prüfprotokoll, Konformitätserklärung")]
    [InlineData(Vorgabeart.Zeugnis, "A31Charge", "A31Charge", "3.1 je Charge")]
    public void Werte_werden_geprueft_und_einheitlich_gespeichert(Vorgabeart art, string eingabe, string wert, string text)
    {
        Assert.Equal((wert, null), Vorgaben.Lies(art, eingabe));
        Assert.Equal(text, Vorgaben.Werttext(art, wert));
    }

    [Theory]
    [InlineData(Vorgabeart.Rezyklat, "ja")]
    [InlineData(Vorgabeart.Rezyklat, "")]
    [InlineData(Vorgabeart.Ueberlieferung, "-1")]
    [InlineData(Vorgabeart.Ueberlieferung, "100,1")]
    [InlineData(Vorgabeart.Ueberlieferung, "2,55")]
    [InlineData(Vorgabeart.Begleitpapiere, "Pruefprotokoll,Unsinn")]
    [InlineData(Vorgabeart.Begleitpapiere, ",")]
    public void Unbekannte_Werte_werden_abgelehnt(Vorgabeart art, string eingabe) => Assert.NotNull(Vorgaben.Lies(art, eingabe).Fehler);

    [Fact]
    public void Katalog_ist_vollstaendig_und_nur_Rezyklat_wirkt_heute_automatisch()
    {
        Assert.Equal(Enum.GetValues<Vorgabeart>().Order(), Vorgaben.Katalog.Select(d => d.Art).Order());
        Assert.Equal([Vorgabeart.Rezyklat], Vorgaben.Katalog.Where(d => d.Automatisch).Select(d => d.Art));
        Assert.All(Vorgaben.Katalog, d => Assert.False(string.IsNullOrWhiteSpace(d.Pruefpunkt)));
        Assert.Equal(["A31Lieferung", "A31Charge", "A32Lieferung", "A32Charge"], Vorgaben.Definition(Vorgabeart.Zeugnis).Werte.Select(w => w.Wert).Where(Vorgaben.VerlangtChargen));
    }
}
