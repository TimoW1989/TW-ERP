using System.Text.Json;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Suche;

namespace TwErp.Kernel.Tests;

/// <summary>Gemeinsame Suchlogik; <c>tests/suchfaelle.json</c> prüfen auch der Browser (suche.test.ts) und die Datenbank.</summary>
public class SuchtextTests
{
    public sealed record Fall(string Suche, string?[] Felder, bool Trifft);

    public static TheoryData<string, string?[], bool> Faelle
    {
        get
        {
            var daten = new TheoryData<string, string?[], bool>();
            foreach (var f in JsonSerializer.Deserialize<List<Fall>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "suchfaelle.json")), JsonSerializerOptions.Web)!)
            {
                daten.Add(f.Suche, f.Felder, f.Trifft);
            }
            return daten;
        }
    }

    [Theory]
    [MemberData(nameof(Faelle))]
    public void Suchfaelle(string suche, string?[] felder, bool trifft) => Assert.Equal(trifft, Suchtext.Trifft(suche, felder));

    [Fact]
    public void Woerter_ohne_Durchmesserzeichen_Masse_bleiben_zusammen()
    {
        Assert.Equal(["rund", "40x60.3", "c45"], Suchtext.Woerter("Rund  Ø 40 x 60,3; C45, rund"));
        Assert.Empty(Suchtext.Woerter(" Ø "));
        Assert.Empty(Suchtext.Woerter(null));
    }

    [Theory]
    [InlineData("c45", "C45", true)]
    [InlineData("PE 1000", "PE1000", true)]
    [InlineData("C45", "C45E", false)]
    [InlineData("", "", false)]
    [InlineData(" ", null, false)]
    public void Gleich_in_Vergleichsform(string? a, string? b, bool gleich) => Assert.Equal(gleich, Suchtext.Gleich(a, b));

    [Theory]
    [InlineData("b-2027-002", "b2027002")]
    [InlineData("b2027002", "b2027002")]
    [InlineData("zq-4711-20", "zq471120")]
    [InlineData("4500/123", "4500123")]
    [InlineData("4500", null)] // zu kurz: fände jede Nummer mit 4500
    [InlineData("2.5", null)]
    [InlineData("60.3x5", null)]
    [InlineData("10mm", null)]
    [InlineData("a-", null)]
    public void Ohne_Trennzeichen_nur_bei_Nummern(string wort, string? erwartet) => Assert.Equal(erwartet, Suchtext.OhneTrennzeichen(wort));

    [Fact]
    public void Umlaut_und_Umschrift_sind_dasselbe_Wort()
    {
        Assert.Equal(["fraeser", "fräser"], Umlaute.Schreibweisen("fraeser"));
        Assert.Equal(["müllerstrasse", "muellerstrasse", "muellerstraße", "müllerstraße"], Umlaute.Schreibweisen("müllerstrasse"));
        Assert.Equal(["stahl"], Umlaute.Schreibweisen("stahl"));
        Assert.Equal(["bauer"], Umlaute.Schreibweisen("bauer"));
        // Viele Fundstellen: höchstens acht Muster, je Art einheitlich.
        Assert.Equal(["schluesselfuehrungsgehaeuse", "schlueßelfuehrungsgehaeuse", "schlüsselführungsgehäuse", "schlüßelführungsgehäuse"], Umlaute.Schreibweisen("schluesselfuehrungsgehaeuse").Order(StringComparer.Ordinal));
        // Mehrere ss: Das ß steht oft nur an einer Stelle; die wahrscheinlichsten Formen zuerst.
        Assert.Equal(["schluesselgroesse", "schlüßelgrösse", "schlüsselgröße", "schlüsselgrösse", "schlüßelgröße", "schlueßelgroeße", "schlueßelgroesse", "schluesselgroeße"], Umlaute.Schreibweisen("schluesselgroesse"));
        Assert.Equal(["schlüsselgroesse", "schlüßelgrösse", "schlüsselgröße", "schlüsselgrösse", "schlüßelgröße", "schluesselgroesse", "schlueßelgroeße", "schlueßelgroesse"], Umlaute.Schreibweisen("schlüsselgroesse"));
        Assert.Equal(["fra\u0308ser", "fraeser", "fräser"], Umlaute.Schreibweisen("fra\u0308ser"));
        Assert.Equal(["regenerat", "rezyklat"], Fachbegriffe.Suchformen("regenerat"));
    }

    [Fact]
    public void Muster_maskiert_LIKE_Sonderzeichen() => Assert.Equal("%50\\%\\_a\\\\b%", Suchtext.Muster("50%_a\\b"));

    [Theory]
    [InlineData("sg118", "sg118|sg-118|sg.118")]
    [InlineData("sg-118", "sg-118|sg118|sg.118")]
    [InlineData("sg.118", "sg.118|sg118|sg-118")]
    [InlineData("4711-220", "4711-220|4711220|4711.220")]
    [InlineData("z2041-07", "z2041-07|z204107|z2041.07|z-204107|z-2041-07|z-2041.07|z.204107|z.2041-07|z.2041.07")]
    [InlineData("a1b2c3", "a1b2c3|a-1-b-2-c-3|a.1.b.2.c.3")]
    [InlineData("2.5", "2.5")] // Maße: Der Punkt ist ein Komma
    [InlineData("10mm", "10mm")]
    [InlineData("60.3x5", "60.3x5")]
    [InlineData("m12x1.5", "m12x1.5")]
    [InlineData("1.4301", "1.4301")]
    [InlineData("c4", "c4")]
    [InlineData("1000", "1000")]
    [InlineData("platte", "platte")]
    [InlineData("a(b)1*", "a(b)1*")]
    public void Kennungen_mit_allen_Trennzeichen_Masse_unveraendert(string wort, string formen) => Assert.Equal(formen.Split('|'), Suchtext.Kennungen(wort));

    [Property]
    public Property Jeder_Text_findet_sich_selbst_und_jedes_weitere_Wort_schraenkt_nur_ein() =>
        Prop.ForAll(ArbMap.Default.ArbFor<NonNull<string>>(), ArbMap.Default.ArbFor<NonNull<string>>(), (a, b) =>
            Suchtext.Normalisieren(Suchtext.Normalisieren(a.Get)) == Suchtext.Normalisieren(a.Get)
            && Suchtext.TrifftWoerter([Suchtext.Normalisieren(a.Get)], a.Get)
            && (!Suchtext.Trifft($"{a.Get} {b.Get}", "Rundstahl Ø 40 C45") || Suchtext.Trifft(a.Get, "Rundstahl Ø 40 C45") || Suchtext.Woerter($"{a.Get} {b.Get}").Count < Suchtext.Woerter(a.Get).Count + Suchtext.Woerter(b.Get).Count));
}
