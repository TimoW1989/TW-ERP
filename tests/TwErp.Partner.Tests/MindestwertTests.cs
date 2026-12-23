using System.Globalization;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;
using TwErp.Partner.Domain.Import;

namespace TwErp.Partner.Tests;

/// <summary>Mindestauftragswert des Kunden: eigener Wert vor Standard, 0 bleibt 0, und nur echte Beträge.</summary>
public sealed class MindestwertTests
{
    [Fact]
    public void Eigener_Wert_geht_vor_und_null_Euro_ist_ein_eigener_Wert()
    {
        Assert.Equal(250m, Mindestwert.Wirksam(null, Mindestwert.StandardAbWerk));
        Assert.Equal(150m, Mindestwert.Wirksam(150m, 250m));
        Assert.Equal(0m, Mindestwert.Wirksam(0m, 250m));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("250.55", true)]
    [InlineData("9999999", true)]
    [InlineData("9999999.01", false)]
    [InlineData("-0.01", false)]
    [InlineData("250.555", false)]
    public void Nur_Betraege_in_Cent_von_0_bis_zur_Grenze(string betrag, bool gueltig) => Assert.Equal(gueltig, Mindestwert.Gueltig(decimal.Parse(betrag, CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("250", "250")]
    [InlineData("0", "0")]
    [InlineData("250,5", "250.5")]
    [InlineData("250.00", "250")]
    [InlineData("1.250", "1250")]
    [InlineData("1.250,50 €", "1250.50")]
    [InlineData("EUR 300,00", "300")]
    [InlineData("-5", null)]
    [InlineData("1.25.0", null)]
    [InlineData("0.125", null)]
    [InlineData("012.500", null)]
    [InlineData("1,250.00", null)]
    [InlineData("250,555", null)]
    [InlineData("viel", null)]
    [InlineData("2,5E+3", null)]
    [InlineData("€", null)]
    public void Liest_deutsche_Betraege_und_raet_nicht(string text, string? betrag) => Assert.Equal(betrag is null ? null : decimal.Parse(betrag, CultureInfo.InvariantCulture), Mindestwert.Lesen(text));

    /// <summary>Jeder gültige Betrag kommt aus der deutschen Schreibweise mit und ohne Tausenderpunkt unverändert zurück.</summary>
    [Property]
    public Property Geschrieben_und_gelesen_ist_derselbe_Betrag() => Prop.ForAll(Gen.Choose(0, 999_999_900).ToArbitrary(), cent =>
    {
        var betrag = cent / 100m;
        var deutsch = CultureInfo.GetCultureInfo("de-DE");
        return Mindestwert.Lesen(betrag.ToString("N2", deutsch)) == betrag && Mindestwert.Lesen(betrag.ToString("F2", deutsch)) == betrag;
    });

    [Fact]
    public void Import_uebernimmt_ihn_nur_fuer_Kunden_und_leer_heisst_Standard()
    {
        static (Importsatz Satz, Dictionary<string, string> Fehler, List<string> Hinweise) Lies(string betrag, string rolle) =>
            Importleser.Lesen(new(2, ["Muster", betrag, rolle]), [Importfeld.Name, Importfeld.Mindestauftragswert, Importfeld.Rolle], Partnerrolle.Kunde);

        Assert.Equal(Importfeld.Mindestauftragswert, Importspalten.Erkennen(["Firma", "Mindestauftragswert"])[1].Feld);
        Assert.Equal(1250.5m, Lies("1.250,50", "").Satz.MindestauftragswertEuro);
        Assert.Equal(0m, Lies("0", "Kunde, Lieferant").Satz.MindestauftragswertEuro);
        var leer = Lies("", "");
        Assert.Null(leer.Satz.MindestauftragswertEuro);
        Assert.Empty(leer.Fehler);
        var lieferant = Lies("300", "Lieferant");
        Assert.Null(lieferant.Satz.MindestauftragswertEuro);
        Assert.Contains("nur für Kunden", Assert.Single(lieferant.Hinweise), StringComparison.Ordinal);
        Assert.Contains("-5", Lies("-5", "").Fehler["mindestauftragswert"], StringComparison.Ordinal);
    }
}
