using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Tests;

public class SperrregelTests
{
    /// <summary>Tabelle aus Abschnitt 4 des Konzepts: F frei, W Warnung, G gesperrt für Angebot, Auftrag, Lieferschein, Bestellung, Wareneingang.</summary>
    [Theory]
    [InlineData("", "F F F F F")]
    [InlineData("Auftragssperre", "W G F F F")]
    [InlineData("Liefersperre", "F W G F F")]
    [InlineData("Auftragssperre,Liefersperre", "W G G F F")]
    [InlineData("Bestellsperre", "F F F G F")]
    [InlineData("Stammsatzsperre", "G G G G F")]
    [InlineData("Auftragssperre,Stammsatzsperre", "G G G G F")]
    public void Wirkung_je_Vorhaben(string sperren, string erwartet)
    {
        Sperrart[] gesetzt = [.. sperren.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<Sperrart>)];
        var befunde = Enum.GetValues<Vorhaben>().Select(v => Sperrregel.Pruefe(v, gesetzt)).ToList();

        Assert.Equal(erwartet, string.Join(' ', befunde.Select(b => b.Zulaessigkeit.ToString()[..1])));
        Assert.All(befunde, b => Assert.Equal(b.Zulaessigkeit == Zulaessigkeit.Frei, b.Meldung is null));
    }

    [Property]
    public Property Eine_weitere_Sperre_lockert_nie() =>
        Prop.ForAll(Gen.Elements(Enum.GetValues<Sperrart>()).ListOf().ToArbitrary(), Gen.Elements(Enum.GetValues<Sperrart>()).ToArbitrary(), Gen.Elements(Enum.GetValues<Vorhaben>()).ToArbitrary(), (sperren, weitere, vorhaben) =>
            Sperrregel.Pruefe(vorhaben, [.. sperren, weitere]).Zulaessigkeit >= Sperrregel.Pruefe(vorhaben, [.. sperren]).Zulaessigkeit);

    [Fact]
    public void Frist_gilt_bis_einschliesslich_letztem_Tag()
    {
        var bis = new DateOnly(2026, 12, 31);
        Assert.True(Sperrregel.Wirksam(bis, false, bis));
        Assert.False(Sperrregel.Wirksam(bis, false, bis.AddDays(1)));
        Assert.False(Sperrregel.Wirksam(null, true, bis));
        Assert.True(Sperrregel.Wirksam(null, false, bis));
    }

    [Fact]
    public void Sperren_passen_zur_Rolle()
    {
        Assert.True(Sperrregel.Passt(Sperrart.Liefersperre, [Partnerrolle.Kunde, Partnerrolle.Lieferant]));
        Assert.False(Sperrregel.Passt(Sperrart.Auftragssperre, [Partnerrolle.Lieferant]));
        Assert.False(Sperrregel.Passt(Sperrart.Bestellsperre, [Partnerrolle.Kunde]));
        Assert.True(Sperrregel.Passt(Sperrart.Bestellsperre, [Partnerrolle.Fremdbearbeiter]));
        Assert.True(Sperrregel.Passt(Sperrart.Stammsatzsperre, [Partnerrolle.Spediteur]));
    }
}

public class DublettenregelTests
{
    private static Dublettenmerkmale M(string name, string? plz = null, string? ort = null, string? ust = null, string? domaene = null, string? telefon = null) =>
        new(Namensform.Schluessel(name), plz, ort, ust, domaene is null ? [] : [domaene], telefon is null ? [] : [telefon]);

    [Fact]
    public void Einstufung_nach_Merkmal()
    {
        var alt = M("Demokunde 10001 GmbH", "00001", "musterstadt", "DE1", "kunde1.example.com", "4900010001");

        Assert.Equal(Dublettenstufe.Sicher, Dublettenregel.Vergleiche(M("Ganz anders", ust: "DE1"), alt, 0)!.Stufe);
        Assert.Equal(Dublettenstufe.Wahrscheinlich, Dublettenregel.Vergleiche(M("DEMOKUNDE 10001"), alt, 1)!.Stufe);
        Assert.Equal(["gleicher Name und Ort"], Dublettenregel.Vergleiche(M("Demokunde 10001 AG", ort: "musterstadt"), alt, 1)!.Gruende);
        // Gleicher Name an anderem Ort: ein zweites Werk ist möglich.
        Assert.Equal(Dublettenstufe.Moeglich, Dublettenregel.Vergleiche(M("Demokunde 10001", "00009", "woanders"), alt, 1)!.Stufe);
        Assert.Equal(["gleiche E-Mail-Domäne", "gleiche Telefonnummer"], Dublettenregel.Vergleiche(M("Neu", domaene: "kunde1.example.com", telefon: "4900010001"), alt, 0)!.Gruende);
        Assert.Equal(["ähnlicher Name, gleicher Ort"], Dublettenregel.Vergleiche(M("Demokunde", "00001"), alt, 0.4)!.Gruende);
        Assert.Equal(["ähnlicher Name"], Dublettenregel.Vergleiche(M("Demokunde 10011", ort: "woanders"), alt, 0.7)!.Gruende);
    }

    [Fact]
    public void Gleicher_Ort_allein_oder_leere_Angaben_sind_kein_Hinweis()
    {
        var alt = M("Demokunde 10001 GmbH", "00001", "musterstadt");
        Assert.Null(Dublettenregel.Vergleiche(M("Beispiel Nord", "00001", "musterstadt"), alt, 0.1));
        Assert.Null(Dublettenregel.Vergleiche(M(""), M(""), 0));
        Assert.Null(Dublettenregel.Vergleiche(M("Dem", "00001"), alt, 0.2)); // zu kurz
    }
}

public class PartnerregelnTests
{
    [Fact]
    public void Fehlt_nennt_je_Rolle_nur_was_der_erste_Beleg_braucht()
    {
        Assert.Equal(4, Partnerregeln.Fehlt(Partnerrolle.Kunde, false, false, false, false).Count);
        Assert.Empty(Partnerregeln.Fehlt(Partnerrolle.Kunde, true, true, true, true));
        Assert.Equal(["Lieferbedingung"], Partnerregeln.Fehlt(Partnerrolle.Kunde, true, true, false, true));
        Assert.Equal(["Zahlungsbedingung"], Partnerregeln.Fehlt(Partnerrolle.Lieferant, true, false, false, false));
        Assert.Empty(Partnerregeln.Fehlt(Partnerrolle.Spediteur, true, false, false, false));
    }

    [Theory]
    [InlineData("Beispiel Fördertechnik e. K.", "Beispiel Fördertechnik")]
    [InlineData("Muster & Söhne GmbH & Co. KG", "Muster & Söhne")]
    [InlineData("AG", "AG")]
    [InlineData("Beispielgesellschaft für sehr lange Firmennamen mbH", "Beispielgesellschaft für sehr")]
    [InlineData("Beispielgesellschaftfürsehrlangenamen", "Beispielgesellschaftfürsehrlan")]
    public void Kurzname_ohne_Rechtsform_am_Wortende_gekuerzt(string name, string kurz)
    {
        Assert.Equal(kurz, Partnerregeln.Kurznamevorschlag(name));
        Assert.True(kurz.Length <= Partnerregeln.KurznameMaxLaenge);
    }

    [Theory]
    [InlineData(null, "12345 Musterstadt", "12345", "Musterstadt")]
    [InlineData(null, "1234 Eksempelby Nord", "1234", "Eksempelby Nord")]
    [InlineData("00001", "12345 Musterstadt", "00001", "12345 Musterstadt")]
    [InlineData("", " Musterstadt ", null, "Musterstadt")]
    [InlineData(null, "12345", null, "12345")]
    [InlineData(null, null, null, null)]
    public void Plz_im_Ortsfeld_wird_getrennt(string? plz, string? ort, string? erwartetePlz, string? erwarteterOrt) =>
        Assert.Equal((erwartetePlz, erwarteterOrt), Partnerregeln.TrennePlz(plz, ort));

    [Fact]
    public void Anfangsstatus_und_Texte()
    {
        Assert.Equal(Rollenstatus.Interessent, Partnerregeln.Anfangsstatus(Partnerrolle.Kunde));
        Assert.Equal(Rollenstatus.Angefragt, Partnerregeln.Anfangsstatus(Partnerrolle.Spediteur));
        Assert.Equal("Qualität", Partnerregeln.Text(Kontaktaufgabe.Qualitaet));
        Assert.Equal("Auftragsbestätigung", Partnerregeln.Text(Empfangsbeleg.Auftragsbestaetigung));
    }
}
