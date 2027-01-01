using System.Net;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Modul Prüfmittel im Host ohne Datenbank: Rechte je Rolle; wer darf, bekommt 503 statt 403.</summary>
public sealed class PruefmittelHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private const string P = "/api/pruefmittel/pruefmittel";
    private const string Eins = $"{P}/PM-00001";
    private const string Vorgang = "/api/pruefmittel/kalibrierungen/KV-2026-00001";
    private const string Sendung = "/api/pruefmittel/sendungen/PS-2026-00001";

    /// <summary>Tabelle aus Abschnitt 8.2 des Konzepts Prüfmittel, von Hand: A K AV V VL M W L PB WV.</summary>
    [Theory]
    [InlineData("GET", P, "x - x - - x x x x - -")]
    [InlineData("GET", Eins, "x - x - - x x x x - -")]
    [InlineData("GET", $"{Eins}/aenderungen", "x - x - - x x x x - -")]
    [InlineData("GET", $"{P}/etiketten.pdf?nummern=PM-00001", "x - x - - x x x x - -")]
    [InlineData("GET", Vorgang, "x - x - - x x x x - -")]
    [InlineData("GET", $"{Vorgang}/aenderungen", "x - x - - x x x x - -")]
    [InlineData("GET", "/api/pruefmittel/typen", "x - x - - x x x x - -")]
    [InlineData("GET", "/api/pruefmittel/einstellung", "x - x - - x x x x - -")]
    [InlineData("POST", P, "x - x - - - - - x - -")]
    [InlineData("PUT", Eins, "x - x - - - - - x - -")]
    [InlineData("POST", $"{Eins}/ausmustern", "x - x - - - - - x - -")]
    [InlineData("POST", $"{Eins}/sperren", "x - x - - x x - x - -")]
    [InlineData("POST", $"{Eins}/freigeben", "x - - - - - - - x - -")]
    [InlineData("POST", $"{Eins}/uebersteuern", "x - - - - x - - x - -")]
    [InlineData("POST", $"{Eins}/kalibrierungen", "x - x - - x - - x - -")]
    [InlineData("PUT", Vorgang, "x - x - - x - - x - -")]
    [InlineData("POST", $"{Vorgang}/storno", "x - - - - - - - x - -")]
    [InlineData("GET", "/api/pruefmittel/protokolle", "x - x - - x x x x - -")]
    [InlineData("POST", $"{Eins}/protokoll", "x - x - - x - - x - -")]
    [InlineData("PUT", $"{Vorgang}/protokoll", "x - x - - x - - x - -")]
    [InlineData("POST", $"{Vorgang}/normale", "x - x - - x - - x - -")]
    [InlineData("DELETE", $"{Vorgang}/normale/PM-00007", "x - x - - x - - x - -")]
    [InlineData("POST", $"{Vorgang}/verwerfen", "x - x - - x - - x - -")]
    [InlineData("PUT", "/api/pruefmittel/einstellung", "x - - - - - - - x - -")]
    [InlineData("PUT", "/api/pruefmittel/typen/WAAGE", "x - - - - - - - x - -")]
    [InlineData("GET", "/api/pruefmittel/ausgaben", "x - x - - x x x x - -")]
    [InlineData("GET", "/api/pruefmittel/ausgaben/ziele", "x - x - - x x - x - -")]
    [InlineData("POST", "/api/pruefmittel/ausgaben", "x - x - - x x - x - -")]
    [InlineData("POST", "/api/pruefmittel/ausgaben/PM-00001/rueckgabe", "x - x - - x x - x - -")]
    [InlineData("GET", "/api/pruefmittel/sendungen", "x - x - - x x x x - -")]
    [InlineData("POST", "/api/pruefmittel/sendungen", "x - x - - - - - x - -")]
    [InlineData("GET", "/api/pruefmittel/sendungen/vorschlag", "x - x - - - - - x - -")]
    [InlineData("POST", "/api/pruefmittel/sendungen/ruecklauf", "x - x - - - - - x - -")]
    [InlineData("GET", Sendung, "x - x - - x x x x - -")]
    [InlineData("PUT", Sendung, "x - x - - - - - x - -")]
    [InlineData("POST", $"{Sendung}/versenden", "x - x - - - - - x - -")]
    [InlineData("POST", $"{Sendung}/storno", "x - x - - - - - x - -")]
    [InlineData("PUT", $"{Sendung}/kosten", "x - x - - - - - x - -")]
    [InlineData("GET", $"{Sendung}/begleitschein.pdf", "x - x - - x x x x - -")]
    [InlineData("GET", $"{Sendung}/aenderungen", "x - x - - x x x x - -")]
    [InlineData("GET", "/api/pruefmittel/kosten", "x - x - - - - - x - -")]
    public async Task Rechte_je_Rolle(string methode, string pfad, string erwartet)
    {
        var spalten = erwartet.Split(' ');
        foreach (var (rolle, i) in Systemrollen.Alle.Select((r, i) => (r, i)))
        {
            using var client = factory.Als(rolle);
            using var anfrage = new HttpRequestMessage(new HttpMethod(methode), new Uri(pfad, UriKind.Relative));
            if (methode is "POST" or "PUT")
            {
                anfrage.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
            }
            using var antwort = await client.SendAsync(anfrage);
            Assert.True(antwort.StatusCode == (spalten[i] == "x" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.Forbidden), $"{rolle} {methode} {pfad}: {antwort.StatusCode}");
        }
    }
}
