using System.Net;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Modul Werkzeuge im Host ohne Datenbank: Rechte je Rolle; wer darf, bekommt 503 statt 403.</summary>
public sealed class WerkzeugeHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private const string W = "/api/werkzeuge";
    private const string K = $"{W}/komponenten/WK-000001";
    private const string T = $"{W}/komplettwerkzeuge/T-10001";
    private const string L = $"{W}/listen/WL-00001";
    private const string H = $"{W}/exemplare/H-00001";

    /// <summary>Tabelle aus Abschnitt 6.2 des Konzepts Werkzeuge, von Hand: A K AV V VL M W L PB WV.</summary>
    [Theory]
    [InlineData("GET", $"{W}/komponenten", "x - x - - x x x - x -")]
    [InlineData("GET", K, "x - x - - x x x - x -")]
    [InlineData("GET", $"{K}/buchungen", "x - x - - x x x - x -")]
    [InlineData("GET", $"{K}/aenderungen", "x - x - - x x x - x -")]
    [InlineData("GET", $"{W}/komponenten/etiketten.pdf?nummern=WK-000001", "x - x - - x x x - x -")]
    [InlineData("GET", $"{W}/komplettwerkzeuge", "x - x - - x x x - x -")]
    [InlineData("GET", T, "x - x - - x x x - x -")]
    [InlineData("GET", $"{W}/listen", "x - x - - x x x - x -")]
    [InlineData("GET", L, "x - x - - x x x - x -")]
    [InlineData("GET", $"{W}/klassen", "x - x - - x x x - x -")]
    [InlineData("GET", $"{W}/lagerorte", "x - x - - x x x - x -")]
    [InlineData("GET", $"{W}/einstellung", "x - x - - x x x - x -")]
    [InlineData("GET", $"{W}/bestellvorschlaege", "x - - - - - - - - x -")]
    [InlineData("POST", $"{W}/bestellvorschlaege/bestellt", "x - - - - - - - - x -")]
    [InlineData("POST", $"{W}/komponenten", "x - x - - - - - - x -")]
    [InlineData("POST", $"{W}/komponenten/einlesen", "x - x - - - - - - x -")]
    [InlineData("POST", $"{W}/komponenten/uebernehmen", "x - x - - - - - - x -")]
    [InlineData("PUT", K, "x - x - - - - - - x -")]
    [InlineData("DELETE", $"{K}?version=1", "x - x - - - - - - x -")]
    [InlineData("POST", $"{K}/buchungen", "x - x - - x x - - x -")]
    [InlineData("POST", $"{K}/buchungen/00000000-0000-0000-0000-000000000001/zuruecknehmen", "x - x - - x x - - x -")]
    [InlineData("POST", $"{W}/komplettwerkzeuge", "x - x - - - - - - x -")]
    [InlineData("PUT", T, "x - x - - - - - - x -")]
    [InlineData("DELETE", $"{T}?version=1", "x - x - - - - - - x -")]
    [InlineData("POST", $"{W}/listen", "x - x - - - - - - x -")]
    [InlineData("PUT", $"{L}/1", "x - x - - - - - - x -")]
    [InlineData("DELETE", $"{L}/1?stand=1", "x - x - - - - - - x -")]
    [InlineData("POST", $"{L}/versionen", "x - x - - - - - - x -")]
    [InlineData("POST", $"{L}/1/freigeben", "x - x - - - - - - x -")]
    [InlineData("PUT", $"{L}/gesperrt", "x - x - - - - - - x -")]
    [InlineData("PUT", $"{W}/einstellung", "x - x - - - - - - x -")]
    [InlineData("PUT", $"{W}/klassen/BOHRER", "x - x - - - - - - x -")]
    [InlineData("POST", $"{W}/lagerorte", "x - x - - - - - - x -")]
    [InlineData("GET", $"{W}/exemplare", "x - x - - x x x - x -")]
    [InlineData("GET", H, "x - x - - x x x - x -")]
    [InlineData("GET", $"{W}/exemplare/etiketten.pdf?nummern=H-00001", "x - x - - x x x - x -")]
    [InlineData("GET", $"{W}/magazine", "x - x - - x x x - x -")]
    [InlineData("GET", $"{W}/magazine/2201", "x - x - - x x x - x -")]
    [InlineData("PUT", $"{W}/magazine/2201", "x - x - - - - - - x -")]
    [InlineData("POST", $"{W}/exemplare", "x - x - - x x - - x -")]
    [InlineData("POST", $"{H}/messen", "x - x - - x x - - x -")]
    [InlineData("POST", $"{H}/laden", "x - x - - x x - - x -")]
    [InlineData("POST", $"{H}/eingetragen", "x - x - - x x - - x -")]
    [InlineData("POST", $"{H}/entladen", "x - x - - x x - - x -")]
    [InlineData("POST", $"{H}/melden", "x - x - - x x - - x -")]
    [InlineData("POST", $"{H}/zuruecknehmen", "x - x - - x x - - x -")]
    [InlineData("PUT", $"{H}/fest", "x - x - - x x - - x -")]
    [InlineData("GET", $"{W}/ruestliste?liste=WL-00001&stueck=5", "x - x - - x x - - x -")]
    [InlineData("GET", $"{W}/ruestliste/vorrat?arbeitsplatz=2101", "x - x - - x x - - x -")]
    [InlineData("POST", $"{W}/ruestliste/fertig", "x - x - - x x - - x -")]
    public async Task Rechte_je_Rolle(string methode, string pfad, string erwartet)
    {
        var spalten = erwartet.Split(' ');
        Assert.Equal(Systemrollen.Alle.Count, spalten.Length);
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
