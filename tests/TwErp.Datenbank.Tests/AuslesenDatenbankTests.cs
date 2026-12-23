using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Zeichnungen auslesen über den Vertrag: abgelegtes Dokument, echter Leseprozess, Rechte, Schalter, gelernte Lagen je Kunde und Mandant.
/// Der Vertrag hat noch keine Endpunkte; die Rechte des Benutzers setzt der Test.
/// </summary>
public sealed class AuslesenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private static int _zaehler;

    private sealed class Rechte : IBerechtigungen
    {
        public HashSet<string> Schluessel { get; } = [];

        public Task<IReadOnlySet<string>> SchluesselAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(Schluessel);

        public Task<bool> HatAsync(string schluessel, CancellationToken ct = default) => Task.FromResult(Schluessel.Contains(schluessel));

        public Task<bool> MandantZugeordnetAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private static readonly string[] Lesend = ["dms.dokument.sehen", "material.artikel.sehen"];

    private WebApplicationFactory<Program> Host(Rechte rechte) =>
        db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IBerechtigungen>(_ => rechte)));

    private static byte[] Pdf(params (int X, int Y, string Text)[] zeilen)
    {
        var inhalt = string.Concat(zeilen.Select(z => $"BT /F 11 Tf {z.X} {z.Y} Td ({z.Text}) Tj ET\n"));
        return Encoding.Latin1.GetBytes($"""
            %PDF-1.4
            1 0 obj
            << /Type /Catalog /Pages 2 0 R >>
            endobj
            2 0 obj
            << /Type /Pages /Kids [3 0 R] /Count 1 >>
            endobj
            3 0 obj
            << /Type /Page /Parent 2 0 R /MediaBox [0 0 842 595] /Contents 4 0 R /Resources << /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> >>
            endobj
            4 0 obj
            << /Length {inhalt.Length} >>
            stream
            {inhalt}
            endstream
            endobj
            trailer
            << /Size 5 /Root 1 0 R >>
            %%EOF
            """.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    /// <summary>Datei an einem neuen Vorartikel ablegen.</summary>
    private async Task<Dokumentverweis> Abgelegt(string dateiname, byte[] inhalt)
    {
        using var client = db.Client();
        using var artikel = await client.PostAsJsonAsync(new Uri("/api/material/vorartikel", UriKind.Relative),
            new { kunde = "Muster GmbH", zeichnungsnummer = $"LES-{Interlocked.Increment(ref _zaehler)}", index = "A", bezeichnung = "Halter", vorlage = "fraesteil" });
        artikel.EnsureSuccessStatusCode();
        var nummer = (await artikel.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("artikel").GetString();
        using var antwort = await client.PostAsJsonAsync(new Uri("/api/dms/dokumente", UriKind.Relative),
            new { modul = "material", objektart = "Artikelindex", schluessel = $"{nummer}/A", dateiname, bloecke = new[] { Convert.ToBase64String(inhalt) } });
        antwort.EnsureSuccessStatusCode();
        return new((await antwort.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetGuid(), 1);
    }

    private static async Task<T> Mit<T>(WebApplicationFactory<Program> host, Func<IZeichnungsauslesung, Task<T>> tun, string mandant = "900")
    {
        await using var scope = Systemkontext.Beginnen(host.Services, mandant, "Test");
        return await tun(scope.ServiceProvider.GetRequiredService<IZeichnungsauslesung>());
    }

    private static Task<Ausleseergebnis> Lesen(WebApplicationFactory<Program> host, Dokumentverweis d, string? kunde = null, string mandant = "900") => Mit(host, a => a.AuslesenAsync(d, kunde), mandant);

    private static string? Wert(Ausleseergebnis e, Zeichnungsfeld feld) => e.Felder.Single(f => f.Feld == feld).Vorschlag?.Wert;

    [DatenbankFact]
    public async Task Abgelegte_Zeichnung_wird_gelesen_nur_mit_Rechten_und_nur_im_eigenen_Mandanten()
    {
        await db.MandantAnlegenAsync("972");
        var rechte = new Rechte();
        await using var host = Host(rechte);
        var zeichnung = await Abgelegt("MA-4711-01.pdf", Pdf((400, 120, "Zeichnungsnummer: MA-4711-01"), (400, 100, "Werkstoff: C45"), (400, 80, "Gewicht: 1,5 kg")));

        Assert.Equal(Auslesestand.NichtGefunden, (await Lesen(host, zeichnung)).Stand);
        rechte.Schluessel.UnionWith(Lesend);
        var gelesen = await Lesen(host, zeichnung);
        Assert.Equal((Auslesestand.Gelesen, 1, 1.5m), (gelesen.Stand, gelesen.Seiten, gelesen.GewichtKg));
        Assert.Equal(("MA-4711-01", "C45"), (Wert(gelesen, Zeichnungsfeld.Zeichnungsnummer), Wert(gelesen, Zeichnungsfeld.Werkstoff)));

        Assert.Equal(Auslesestand.NichtGefunden, (await Lesen(host, zeichnung, mandant: "972")).Stand);
        Assert.Equal(Auslesestand.NichtGefunden, (await Lesen(host, zeichnung with { Version = 2 })).Stand);
        Assert.Equal(Auslesestand.NichtUnterstuetzt, (await Lesen(host, await Abgelegt("liste.txt", "Teil"u8.ToArray()))).Stand);
        Assert.Equal(Auslesestand.Beschaedigt, (await Lesen(host, await Abgelegt("kaputt.pdf", "%PDF-1.7\nkaputt"u8.ToArray()))).Stand);

        // Abschaltbar je Mandant (Leitplanke F16).
        using var admin = db.Client();
        async Task Schalten(bool aktiv)
        {
            var stand = (await admin.GetFromJsonAsync<System.Text.Json.JsonElement>(new Uri("/api/system/automatiken", UriKind.Relative))).EnumerateArray().Single(a => a.GetProperty("kennung").GetString() == "dms.zeichnung.auslesen");
            using var antwort = await admin.PutAsJsonAsync(new Uri("/api/system/automatiken/dms.zeichnung.auslesen", UriKind.Relative), new { aktiv, version = stand.GetProperty("version").GetInt32() });
            antwort.EnsureSuccessStatusCode();
        }
        await Schalten(false);
        Assert.Equal(Auslesestand.NichtVerfuegbar, (await Lesen(host, zeichnung)).Stand);
        await Schalten(true);
        Assert.Equal(Auslesestand.Gelesen, (await Lesen(host, zeichnung)).Stand);
    }

    [DatenbankFact]
    public async Task Bestaetigte_Lage_wird_je_Kunde_gelernt_zaehlt_je_Dokument_einmal_und_laesst_sich_vergessen()
    {
        var rechte = new Rechte();
        rechte.Schluessel.UnionWith(Lesend);
        await using var host = Host(rechte);
        // Kein Schriftfeld mit Beschriftung: Die Nummer steht nur da.
        async Task<Dokumentverweis> Zeichnung(string nummer) => await Abgelegt("scan.pdf", Pdf((600, 60, nummer), (100, 400, $"Hinweis {Guid.NewGuid():N}")));
        Task Bestaetigt(Dokumentverweis d, string nummer) => Mit(host, async a =>
        {
            await a.BestaetigtAsync(d, "Lernkunde GmbH", new Dictionary<Zeichnungsfeld, string> { [Zeichnungsfeld.Zeichnungsnummer] = nummer });
            return 0;
        });
        var (eins, zwei, drei) = (await Zeichnung("LK-1001-01"), await Zeichnung("LK-1002-01"), await Zeichnung("LK-1003-01"));

        await Bestaetigt(eins, "LK-1001-01");
        await Bestaetigt(eins, "LK-1001-01");
        Assert.Null(Wert(await Lesen(host, drei, "Lernkunde GmbH"), Zeichnungsfeld.Zeichnungsnummer));

        await Task.WhenAll(Bestaetigt(zwei, "LK-1002-01"), Bestaetigt(zwei, "LK-1002-01"));
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}dms\".schriftfeldvorlage where kunde = 'LERNKUNDE GMBH' and bestaetigt = 2"));
        var gelernt = await Lesen(host, drei, " lernkunde  gmbh");
        Assert.Equal(("LK-1003-01", Verlaesslichkeit.Wahrscheinlich), (Wert(gelernt, Zeichnungsfeld.Zeichnungsnummer), gelernt.Felder[0].Vorschlag!.Verlaesslichkeit));
        Assert.Null(Wert(await Lesen(host, drei, "Anderer Kunde"), Zeichnungsfeld.Zeichnungsnummer));

        await Mit(host, async a =>
        {
            await a.VergessenAsync("Lernkunde GmbH");
            return 0;
        });
        Assert.Null(Wert(await Lesen(host, drei, "Lernkunde GmbH"), Zeichnungsfeld.Zeichnungsnummer));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}dms\".schriftfeldbestaetigung where kunde = 'LERNKUNDE GMBH'"));
    }
}
