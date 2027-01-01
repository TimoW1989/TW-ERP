using System.Net;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Modul Auftrag im Host ohne Datenbank: Rechte je Rolle; wer darf, bekommt 503 statt 403.</summary>
public sealed class AuftragHostTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private const string A = "/api/auftrag/auftraege";
    private const string Eins = $"{A}/3000001";

    /// <summary>Tabelle aus Abschnitt 10 des Konzepts Auftrag, von Hand: A K AV V VL W L.</summary>
    [Theory]
    [InlineData("GET", "/api/auftrag/stamm", "x x x x x - - x - - x")]
    [InlineData("GET", "/api/auftrag/terminlast", "x x x x x - - x - - x")]
    [InlineData("GET", "/api/auftrag/angebote", "x - - x x - - - - - -")]
    [InlineData("GET", "/api/auftrag/angebote/2000001", "x x x x x - - x - - x")]
    [InlineData("GET", "/api/auftrag/bestellnummer?partner=1&nummer=2", "x - - x x - - - - - -")]
    [InlineData("GET", A, "x x x x x - - x - - x")]
    [InlineData("GET", Eins, "x x x x x - - x - - x")]
    [InlineData("GET", $"{Eins}/aenderungen", "x x x x x - - x - - x")]
    [InlineData("GET", $"{Eins}/vorschau", "x x - x x - - - - - -")]
    [InlineData("POST", A, "x - - x x - - - - - -")]
    [InlineData("POST", $"{A}/rechnen", "x - - x x - - - - - -")]
    [InlineData("PUT", Eins, "x - - x x - - - - - -")]
    [InlineData("POST", $"{Eins}/rechnen", "x - - x x - - - - - -")]
    [InlineData("DELETE", $"{Eins}?version=1", "x - - x x - - - - - -")]
    [InlineData("POST", $"{Eins}/termine", "x - x - - - - - - - -")]
    [InlineData("POST", $"{Eins}/freigeben", "x - - - x - - - - - -")]
    [InlineData("POST", $"{Eins}/bestaetigen", "x - - x x - - - - - -")]
    [InlineData("POST", $"{Eins}/abgleich", "x - - x x - - - - - -")]
    [InlineData("POST", $"{Eins}/abweichungen", "x - - x x - - - - - -")]
    [InlineData("DELETE", $"{Eins}/abweichungen/00000000-0000-0000-0000-000000000001?version=1", "x - - x x - - - - - -")]
    [InlineData("GET", $"{Eins}/artikelvorschlaege?position=10", "x x x x x - - x - - x")]
    [InlineData("POST", $"{Eins}/klaerung", "x x x x x - - x - - x")] // je Punkt ein anderes Recht, siehe AuftragDatenbankTests
    [InlineData("POST", $"{Eins}/artikel", "x x x x x - - x - - x")] // wie eben
    [InlineData("POST", $"{Eins}/freigabe/zurueck", "x - - - x - - - - - -")]
    [InlineData("POST", $"{Eins}/freigabe/vorlegen", "x - - x x - - - - - -")]
    [InlineData("POST", $"{Eins}/versendet", "x - - x x - - - - - -")]
    [InlineData("PUT", $"{Eins}/aenderung", "x - - x x - - - - - -")]
    [InlineData("POST", $"{Eins}/aenderung/rechnen", "x - - x x - - - - - -")]
    [InlineData("POST", $"{Eins}/aenderung/verwerfen", "x - - x x - - - - - -")]
    [InlineData("POST", $"{Eins}/aenderung/stand", "x - x - - - - - - - -")]
    [InlineData("POST", $"{Eins}/aenderung/freigeben", "x - - - x - - - - - -")]
    [InlineData("POST", $"{Eins}/aenderung/bestaetigen", "x - - x x - - - - - -")] // mit Storno nur Administrator und Vertriebsleitung, siehe AuftragDatenbankTests
    [InlineData("GET", $"{Eins}/aenderung/vorschau", "x x - x x - - - - - -")]
    [InlineData("POST", $"{Eins}/halt", "x - - x x - - - - - -")]
    [InlineData("POST", $"{Eins}/lieferung", "x - x - - - - - - - -")]
    [InlineData("POST", $"{Eins}/lieferung/00000000-0000-0000-0000-000000000001/zurueck", "x - x - - - - - - - -", """{ "grund": "x" }""")]
    [InlineData("GET", "/api/auftrag/pruefliste", "x x x x x - - x - - x")]
    [InlineData("POST", "/api/auftrag/pruefliste", "x x x x x - - x - - x", """{ "anlass": "Vorgabe", "entscheidung": "Weiter" }""")] // je Anlass ein anderes Recht, siehe AuftragDatenbankTests
    [InlineData("GET", "/api/auftrag/termine", "x x x x x - - x - - x")]
    [InlineData("GET", "/api/auftrag/termine/rueckstand", "x x x x x - - x - - x")]
    [InlineData("GET", "/api/auftrag/kunden/100001", "x x x x x - - x - - x")]
    [InlineData("GET", "/api/auftrag/kunden/100001/zuletzt", "x - - x x - - - - - -")]
    [InlineData("GET", $"{Eins}/vorlage", "x - - x x - - - - - -")]
    [InlineData("GET", "/api/auftrag/einstellung", "x x x x x - - x - - x")]
    [InlineData("PUT", "/api/auftrag/einstellung", "x - - - - - - - - - -")]
    public async Task Rechte_je_Rolle(string methode, string pfad, string erwartet, string inhalt = "{}")
    {
        var spalten = erwartet.Split(' ');
        foreach (var (rolle, i) in Systemrollen.Alle.Select((r, i) => (r, i)))
        {
            using var client = factory.Als(rolle);
            using var anfrage = new HttpRequestMessage(new HttpMethod(methode), new Uri(pfad, UriKind.Relative));
            if (methode is "POST" or "PUT")
            {
                anfrage.Content = new StringContent(inhalt, System.Text.Encoding.UTF8, "application/json");
            }
            using var antwort = await client.SendAsync(anfrage);
            Assert.True(antwort.StatusCode == (spalten[i] == "x" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.Forbidden), $"{rolle} {methode} {pfad}: {antwort.StatusCode}");
        }
    }
}
