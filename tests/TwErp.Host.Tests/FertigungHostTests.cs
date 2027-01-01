using System.Net;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Modul Fertigung im Host ohne Datenbank: Rechte je Rolle; wer darf, bekommt 503 statt 403.</summary>
public sealed class FertigungHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private const string A = "/api/fertigung/auftraege";
    private const string Eins = $"{A}/4000001";
    private const string Id = "00000000-0000-0000-0000-000000000001";

    /// <summary>Tabelle aus Abschnitt 11 des Konzepts Fertigung, von Hand: A K AV V VL M W L PB WV.</summary>
    [Theory]
    [InlineData("GET", A, "x x x x x x x x - - x")]
    [InlineData("GET", Eins, "x x x x x x x x - - x")]
    [InlineData("GET", $"{Eins}/meldungen", "x x x x x x x x - - x")]
    [InlineData("GET", $"{Eins}/aenderungen", "x x x x x x x x - - x")]
    [InlineData("GET", "/api/fertigung/einstellung", "x x x x x x x x - - x")]
    [InlineData("GET", "/api/fertigung/gruende", "x x x x x x x x - - x")]
    [InlineData("POST", A, "x - x - - - - - - - -")]
    [InlineData("POST", $"{A}/aus-auftrag", "x - x - - - - - - - -")]
    [InlineData("GET", "/api/fertigung/kundenauftraege/3000003", "x - x - - - - - - - -")]
    [InlineData("GET", "/api/fertigung/ohne-auftrag", "x x x x x x x x - - x")]
    [InlineData("POST", "/api/fertigung/ohne-auftrag/anlegen", "x - x - - - - - - - -")]
    [InlineData("POST", "/api/fertigung/ohne-auftrag/ausblenden", "x - x - - - - - - - -")]
    [InlineData("POST", "/api/fertigung/ohne-auftrag/einblenden", "x - x - - - - - - - -")]
    [InlineData("PUT", Eins, "x - x - - - - - - - -")]
    [InlineData("POST", $"{Eins}/abbrechen", "x - x - - - - - - - -")]
    [InlineData("POST", $"{Eins}/abschliessen", "x - x - - - - - - - -")]
    [InlineData("POST", $"{Eins}/kundenaenderung", "x - x - - - - - - - -")]
    [InlineData("POST", $"{A}/freigeben", "x - x - - x - - - - -")]
    [InlineData("POST", $"{Eins}/karten", "x - x - - x - - - - -")]
    [InlineData("GET", $"{A}/karten.pdf?nummern=4000001", "x - x - - x - - - - -")]
    [InlineData("POST", $"{Eins}/halt", "x - x - - x - - - - -")]
    [InlineData("POST", $"{Eins}/halt/aufheben", "x - x - - x - - - - -")]
    [InlineData("GET", "/api/fertigung/scan/FA4000001-01", "x - x - - x x - - - -")]
    [InlineData("GET", "/api/fertigung/vorrat", "x - x - - x x - - - -")]
    [InlineData("POST", "/api/fertigung/rueckmeldungen", "x - x - - x x - - - -")]
    [InlineData("POST", $"/api/fertigung/rueckmeldungen/{Id}/storno", "x - x - - x - - - - -")]
    [InlineData("POST", $"/api/fertigung/arbeitsgaenge/{Id}/klaerung", "x - x - - x - - - - -")]
    [InlineData("POST", $"{Eins}/index", "x - x - - - - - - - -")]
    [InlineData("POST", $"{Eins}/material", "x - x - - x x - - - -")]
    [InlineData("POST", $"{Eins}/rest", "x - x - - x x - - - -")]
    [InlineData("GET", $"{Eins}/sperrkarte.pdf", "x - x - - x - - - - -")]
    [InlineData("POST", $"/api/fertigung/materialbuchungen/{Id}/storno", "x - x - - x x - - - -")]
    [InlineData("POST", $"/api/fertigung/materialbuchungen/{Id}/gedruckt", "x - x - - x x - - - -")]
    [InlineData("GET", $"/api/fertigung/materialbuchungen/{Id}/aufkleber.pdf", "x - x - - x x - - - -")]
    [InlineData("GET", "/api/fertigung/chargen/26-000013/verfolgung", "x x x x x x x x - - x")]
    [InlineData("PUT", "/api/fertigung/einstellung", "x - x - - - - - - - -")]
    [InlineData("PUT", "/api/fertigung/gruende/MASS", "x - x - - - - - - - -")]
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
