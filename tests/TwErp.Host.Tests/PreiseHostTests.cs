using System.Net;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Modul Preise im Host ohne Datenbank: Rechte je Rolle; wer darf, bekommt 503 statt 403.</summary>
public sealed class PreiseHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private const string Id = "00000000-0000-0000-0000-000000000000";

    /// <summary>Tabelle aus Abschnitt 9 des Konzepts Preise, von Hand: A K AV V VL W L.</summary>
    [Theory]
    [InlineData("GET", "/api/preise/listen", "x x x x x - - - - - -")]
    [InlineData("GET", $"/api/preise/listen/{Id}", "x x x x x - - - - - -")]
    [InlineData("GET", "/api/preise/listen/nummer/500000", "x x x x x - - - - - -")]
    [InlineData("GET", $"/api/preise/listen/{Id}/aenderungen", "x x x x x - - - - - -")]
    [InlineData("POST", "/api/preise/listen", "x - - x x - - - - - -")]
    [InlineData("PUT", $"/api/preise/listen/{Id}", "x - - x x - - - - - -")]
    [InlineData("DELETE", $"/api/preise/listen/{Id}?version=1", "x - - x x - - - - - -")]
    [InlineData("POST", $"/api/preise/listen/{Id}/version", "x - - x x - - - - - -")]
    [InlineData("POST", $"/api/preise/listen/{Id}/freigeben", "x - - - x - - - - - -")]
    [InlineData("POST", $"/api/preise/listen/{Id}/zurueckziehen", "x - - - x - - - - - -")]
    [InlineData("POST", "/api/preise/auskunft", "x x x x x - - - - - -")]
    [InlineData("POST", "/api/preise/listen/einlesen/vorschau", "x - - x x - - - - - -")]
    [InlineData("POST", "/api/preise/listen/einlesen", "x - - x x - - - - - -")]
    [InlineData("GET", "/api/preise/kunden/100001", "x x x x x - - - - - -")]
    [InlineData("GET", "/api/preise/vereinbarungen", "x x x x x - - - - - -")]
    [InlineData("GET", $"/api/preise/vereinbarungen/{Id}/aenderungen", "x x x x x - - - - - -")]
    [InlineData("POST", "/api/preise/vereinbarungen", "x - - x x - - - - - -")]
    [InlineData("POST", "/api/preise/vereinbarungen/pruefen", "x - - x x - - - - - -")]
    [InlineData("POST", $"/api/preise/vereinbarungen/{Id}/beenden", "x - - x x - - - - - -")]
    [InlineData("PUT", $"/api/preise/vereinbarungen/{Id}", "x - - x x - - - - - -")]
    [InlineData("GET", $"/api/preise/vereinbarungen/{Id}/freigabe", "x x x x x - - - - - -")]
    [InlineData("POST", $"/api/preise/vereinbarungen/{Id}/freigeben", "x - - - x - - - - - -")]
    [InlineData("POST", $"/api/preise/vereinbarungen/{Id}/zurueckgeben", "x - - - x - - - - - -")]
    [InlineData("GET", "/api/preise/sammelaenderung/auswahl", "x - - - x - - - - - -")]
    [InlineData("GET", "/api/preise/sammelaenderung/laeufe", "x - - - x - - - - - -")]
    [InlineData("POST", "/api/preise/sammelaenderung/vorschau", "x - - - x - - - - - -")]
    [InlineData("POST", "/api/preise/sammelaenderung/vorschau/500000", "x - - - x - - - - - -")]
    [InlineData("POST", "/api/preise/sammelaenderung", "x - - - x - - - - - -")]
    [InlineData("POST", $"/api/preise/sammelaenderung/{Id}/zuruecknehmen", "x - - - x - - - - - -")]
    [InlineData("POST", $"/api/preise/sammelaenderung/{Id}/freigeben", "x - - - x - - - - - -")]
    [InlineData("GET", "/api/preise/einstellung", "x x x x x - - - - - -")]
    [InlineData("PUT", "/api/preise/einstellung", "x - - - - - - - - - -")]
    [InlineData("GET", "/api/preise/einstellung/aenderungen", "x x x x x - - - - - -")]
    [InlineData("GET", "/api/preise/regeln", "x x x x x - - - - - -")]
    [InlineData("GET", $"/api/preise/regeln/{Id}/aenderungen", "x x x x x - - - - - -")]
    [InlineData("POST", "/api/preise/regeln", "x - - - - - - - - - -")]
    [InlineData("PUT", $"/api/preise/regeln/{Id}", "x - - - - - - - - - -")]
    [InlineData("DELETE", $"/api/preise/regeln/{Id}?version=1", "x - - - - - - - - - -")]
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
