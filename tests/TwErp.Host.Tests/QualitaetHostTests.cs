using System.Net;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Modul Qualität im Host ohne Datenbank: Rechte je Rolle; wer darf, bekommt 503 statt 403.</summary>
public sealed class QualitaetHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private const string B = "/api/qualitaet/befunde";
    private const string Befund = $"{B}/QB-2027-00001";
    private const string Entscheid = $"{Befund}/entscheide/00000000-0000-0000-0000-000000000001";
    private const string R = "/api/qualitaet/reklamationen";
    private const string Reklamation = $"{R}/QR-2027-00001";

    /// <summary>Tabelle aus Abschnitt 6.3 des Konzepts Qualität, von Hand: A K AV V VL M W L PB WV Q.</summary>
    [Theory]
    [InlineData("GET", B, "x - x x x x - x - - x")]
    [InlineData("GET", Befund, "x - x x x x - x - - x")]
    [InlineData("GET", $"{Befund}/aenderungen", "x - x x x x - x - - x")]
    [InlineData("GET", $"{Befund}/sperrkarte.pdf", "x - x x x x - x - - x")]
    [InlineData("POST", B, "x - x x x x x - - - x")]
    [InlineData("GET", "/api/qualitaet/fehlerwahl", "x - x x x x x - - - x")]
    [InlineData("GET", "/api/qualitaet/fertigungsauftraege/4000001", "x - x x x x x - - - x")]
    [InlineData("PUT", Befund, "x - - - - x - - - - x")]
    [InlineData("POST", $"{Befund}/entscheide", "x - - - - x - - - - x")]
    [InlineData("POST", $"{Entscheid}/buchen", "x - - - - x - - - - x")]
    [InlineData("POST", $"{Entscheid}/freigabe", "x - - - - - - - - - x")]
    [InlineData("PUT", $"{Befund}/sperre", "x - - - - x - - - - x")]
    [InlineData("POST", $"{Befund}/sperrmenge", "x - - - - x - - - - x")]
    [InlineData("POST", $"{Befund}/reklamation", "x - - x x - - - - - x")]
    [InlineData("GET", R, "x - x x x x - x - - x")]
    [InlineData("GET", Reklamation, "x - x x x x - x - - x")]
    [InlineData("GET", $"{Reklamation}/aenderungen", "x - x x x x - x - - x")]
    [InlineData("PUT", Reklamation, "x - - x x - - - - - x")]
    [InlineData("POST", $"{Reklamation}/abschluss", "x - - x x - - - - - x")]
    [InlineData("POST", $"{Reklamation}/oeffnen", "x - - x x - - - - - x")]
    [InlineData("GET", $"{Reklamation}/bericht.pdf", "x - x x x - - - - - x")]
    [InlineData("POST", $"{Reklamation}/bericht", "x - x x x - - - - - x")]
    [InlineData("POST", $"{Reklamation}/massnahmen", "x - - x x - - - - - x")]
    [InlineData("PUT", $"{Reklamation}/massnahmen/1", "x - - x x - - - - - x")]
    [InlineData("POST", $"{Reklamation}/massnahmen/1/erledigt", "x - x x x x - x - - x")] // sonst nur die eigene, siehe QualitaetDatenbankTests
    [InlineData("POST", $"{Reklamation}/massnahmen/1/wirksamkeit", "x - - x x - - - - - x")]
    [InlineData("POST", $"{Reklamation}/massnahmen/1/entfallen", "x - - x x - - - - - x")]
    [InlineData("GET", "/api/qualitaet/massnahmen", "x - x x x x - x - - x")]
    [InlineData("GET", "/api/qualitaet/personen", "x - - x x - - - - - x")]
    [InlineData("GET", "/api/qualitaet/einstellung", "x - x x x x - x - - x")]
    [InlineData("PUT", "/api/qualitaet/einstellung", "x - - - - - - - - - x")]
    [InlineData("GET", "/api/qualitaet/fehlerarten", "x - x x x x - x - - x")]
    [InlineData("PUT", "/api/qualitaet/fehlerarten/MASS", "x - - - - - - - - - x")]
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
