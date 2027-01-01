using System.Net;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Modul Angebot im Host ohne Datenbank: Rechte je Rolle; wer darf, bekommt 503 statt 403.</summary>
public sealed class AngebotHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private const string Id = "00000000-0000-0000-0000-000000000000";
    private const string A = "/api/angebot/angebote";

    /// <summary>Tabelle aus Abschnitt 10 des Konzepts Angebot, von Hand: A K AV V VL W L.</summary>
    [Theory]
    [InlineData("GET", "/api/angebot/stamm", "x x x x x - - - - - -")]
    [InlineData("GET", A, "x x x x x - - - - - -")]
    [InlineData("GET", "/api/angebot/kalkulationen/1000001/ziele", "x x x x x - - - - - -")]
    [InlineData("GET", $"{A}/{Id}", "x x x x x - - - - - -")]
    [InlineData("GET", $"{A}/nummer/2000001", "x x x x x - - - - - -")]
    [InlineData("GET", $"{A}/{Id}/aenderungen", "x x x x x - - - - - -")]
    [InlineData("GET", $"{A}/{Id}/vorschau", "x x x x x - - - - - -")]
    [InlineData("POST", A, "x - - x x - - - - - -")]
    [InlineData("PUT", $"{A}/{Id}", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/rechnen", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/preise", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/kundendaten", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/anfrageposition", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/kalkulation", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/positionen/{Id}/neue-kalkulation", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/version", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/kopie/vorschau", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/kopie", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/verwerfen", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/ausgeben", "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/{Id}/versendet", "x - - x x - - - - - -")]
    [InlineData("GET", "/api/angebot/einstellung", "x x x x x - - - - - -")]
    [InlineData("PUT", "/api/angebot/einstellung", "x - - - - - - - - - -")]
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
