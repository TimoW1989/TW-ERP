using System.IO.Compression;
using System.Net;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Hosting.WindowsServices;
using TwErp.Host;
using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Data.Betrieb;
using TwErp.Angebot;
using TwErp.Auftrag;
using TwErp.Dms;
using TwErp.Druck;
using TwErp.Fertigung;
using TwErp.Ressourcen;
using TwErp.Kalkulation;
using TwErp.Material;
using TwErp.Partner;
using TwErp.Pruefmittel;
using TwErp.Qualitaet;
using TwErp.Preise;
using TwErp.Vorgang;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Werkzeuge;

// Befehle (docs/konzepte/installation-betrieb.md 4.4): ohne Befehl Webhost, sonst `--version` oder `migrieren [--marke-setzen]`.
var befehl = Befehlszeile.Lesen(args);
if (befehl.Art == Befehlsart.Version)
{
    Console.WriteLine(Befehlszeile.Version);
    return 0;
}

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = befehl.Rest,
    // Als Windows-Dienst ist das Arbeitsverzeichnis System32: Inhalte (wwwroot) neben der exe suchen.
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
});
// Optionale lokale Konfiguration neben der exe (z. B. Testversion: Verbindung zur mitgelieferten Datenbank); nie im Repository.
builder.Configuration.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json"), optional: true, reloadOnChange: false);
// Installation (Prod/Dev): Konfiguration außerhalb des Programmordners per --konfig <pfad> bzw. TWERP_KONFIG.
var konfigdatei = befehl.KonfigurationLaden(builder.Configuration, Environment.GetEnvironmentVariable("TWERP_KONFIG"));
// Betriebsdienst (Update über die Oberfläche): sein Ordner liegt neben den Umgebungen derselben Installation.
if (builder.Configuration["Betrieb:Ordner"] is null && BetriebsdienstOptionen.OrdnerAus(konfigdatei, builder.Configuration["Umgebung:Kennung"]) is { } betrieb)
{
    builder.Configuration.AddInMemoryCollection([new("Betrieb:Ordner", betrieb)]);
}
// Dienstbetrieb: ohne Wirkung, wenn der Host nicht als Windows-Dienst bzw. unter systemd läuft.
var dienstname = "TwErp-" + (builder.Configuration["Umgebung:Kennung"] ?? "host");
builder.Services.AddWindowsService(o => o.ServiceName = dienstname);
// Ereignisanzeige: Quelle wie der Dienst (twerp-betrieb registriert sie bei der Einrichtung als Administrator).
if (OperatingSystem.IsWindows())
{
    Befehlszeile.EreignisquelleSetzen(builder.Services, dienstname);
}
builder.Services.AddSystemd();

// Installierte Module. Neue Fachmodule werden hier eingetragen; später liest der
// Host diese Liste aus der Lizenz bzw. Installation.
// Material zuerst (Konzept Kern-Datenmodell 7: Migrationen kern → benutzer → material → übrige); der Katalog ordnet
// zusätzlich nach DependsOn und Nutzt (Kalkulation nach Ressourcen).
var catalog = new ModuleCatalog([
    new VorgangModule(),
    new DmsModule(),
    new DruckModule(),
    new MaterialModule(),
    new KalkulationModule(),
    new RessourcenModule(),
    new PartnerModule(),
    new PreiseModule(),
    new AngebotModule(),
    new AuftragModule(),
    new FertigungModule(),
    new PruefmittelModule(),
    new QualitaetModule(),
    new WerkzeugeModule(),
]);

builder.Services.AddSingleton(catalog);
// Unerwarteter Fehler: deutsche Meldung mit Kennung, unter der er im Protokoll steht; Einzelheiten nie in der Antwort.
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
{
    if (c.ProblemDetails.Status == StatusCodes.Status500InternalServerError)
    {
        c.ProblemDetails.Title = "Unerwarteter Fehler";
        c.ProblemDetails.Detail = $"Der Server konnte die Anfrage nicht ausführen. Bitte noch einmal versuchen; bleibt es dabei, dem Systemverwalter diese Kennung nennen: {System.Diagnostics.Activity.Current?.TraceId.ToString() ?? c.HttpContext.TraceIdentifier}";
    }
});
// Unlesbare Eingaben beantwortet Eingabefehler, in jeder Umgebung gleich.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
builder.Services.AddExceptionHandler<Eingabefehler>();
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Antworten komprimieren (Listen schrumpfen auf rund ein Zehntel); schnellste Stufe, weil jede Antwort neu entsteht.
builder.Services.AddResponseCompression(o => o.EnableForHttps = true);
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

// Persistenz des Kerns vor den Modulen: Migrationen laufen in Registrierungsreihenfolge (kern zuerst).
// Ohne ConnectionStrings:TwErp startet der Host trotzdem; Persistenz-Endpunkte antworten dann 503.
builder.Services.AddKernDatenbank();
// Anmeldung (Cookie), Benutzer und Rollen im Schema benutzer, Berechtigungen aus den Manifesten.
builder.Services.AddBenutzerverwaltung();
// Ereignisse (Zielmodell „Ereignisse“): Zusteller als Hintergrunddienst liest die Ausgangsbücher aller Schemas.
builder.Services.AddEreigniszustellung();
// Update über die Oberfläche: planen, Auftrag ablegen, Ergebnis eintragen (ohne Installation wirkungslos).
builder.Services.AddUpdatesteuerung(Befehlszeile.Version);

foreach (var module in catalog.Modules)
{
    module.RegisterServices(builder.Services, builder.Configuration);
}

var app = builder.Build();

// Ungültige Umgebung:Kennung bricht den Start sofort ab, nicht erst bei der ersten Anfrage.
_ = app.Services.GetRequiredService<UmgebungOptionen>();

if (befehl.Art == Befehlsart.Migrieren)
{
    return await Befehlszeile.MigrierenAsync(app.Services, befehl.MarkeSetzen);
}

// Migrationen (Datenbank:MigrationBeimStart, Standard nur in Development) und Demomandant 900.
await app.Services.BereiteDatenbankVorAsync();

// Hinter einem Reverse Proxy (Paket 3): Client-IP und Schema nur von 127.0.0.1/::1 übernehmen. Standard aus.
if (app.Configuration.GetValue("Betrieb:ForwardedHeaders", false))
{
    var weiterleitung = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };
    weiterleitung.KnownProxies.Clear();
    weiterleitung.KnownProxies.Add(IPAddress.Loopback);
    weiterleitung.KnownProxies.Add(IPAddress.IPv6Loopback);
    app.UseForwardedHeaders(weiterleitung);
}

// Reihenfolge laut docs/konzepte/benutzerverwaltung.md 3.1: statische Dateien (SPA) bleiben öffentlich.
app.UseExceptionHandler();
// Anmeldung, Benutzer und System (/api/system) bleiben unkomprimiert: Stehen Geheimnis und fremde Eingabe in derselben komprimierten
// Antwort, verrät ihre Länge das Geheimnis (BREACH). Fachantworten enthalten keine Geheimnisse: Die Sitzung steht nur im Cookie-Kopf
// (Köpfe werden nicht komprimiert, SameSite=Strict), der CSRF-Schutz ist ein fester Kopf ohne Token.
app.UseWhen(http => !http.Request.Path.StartsWithSegments("/api/system"), zweig => zweig.UseResponseCompression());
app.UseDefaultFiles();
app.UseStaticFiles(); // gebaute Oberfläche aus web/dist (wwwroot), siehe README
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseCsrfPruefung();
app.UseAuthorization();

// Anonym: Produkt, Version, Anmeldeart und ob die Ersteinrichtung aussteht – ohne Mandant und Module.
// Feldfilter (Konzept 3.2) um alle Endpunkte: sensible Felder fehlen in Antworten ohne die Feldberechtigung.
var endpunkte = app.MapGroup("").MitFeldfilter();

endpunkte.MapGet("/api/system", async (AnmeldeOptionen anmeldung, DatenbankOptionen datenbank, UmgebungOptionen umgebung, IServiceProvider dienste, CancellationToken ct) =>
{
    var einrichtung = datenbank.IstKonfiguriert && await BenutzerStart.EinrichtungNoetigAsync(dienste.GetRequiredService<BenutzerDbContext>(), ct);
    return new
    {
        Produkt = "TW-ERP",
        Version = Befehlszeile.Version,
        // prod | dev | null (Entwicklung, Testversion); die Oberfläche zeigt danach Chip bzw. Band.
        Umgebung = umgebung.Kennung,
        UmgebungName = umgebung.Name,
        // Andere Umgebung für die Umgebungswahl der Anmeldeseite (nur wenn twerp-betrieb sie eingetragen hat).
        Partner = umgebung.Partner is { } partner ? new { partner.Kennung, partner.Name, Adresse = partner.Adresse.AbsoluteUri } : null,
        Anmeldung = anmeldung.Modus,
        EinrichtungNoetig = einrichtung,
        // Nur während der Einrichtung: Gibt es noch keinen Mandanten, legt die Einrichtung den ersten an.
        ErsterMandantNoetig = einrichtung && !await dienste.GetRequiredService<KernDbContext>().Mandanten.AnyAsync(ct),
    };
}).Anonym();
// Health-Check für Update und Überwachung: 200 nur mit erreichbarer Datenbank ohne ausstehende Migrationen
// (ohne konfigurierte Datenbank ebenfalls 200, z. B. Rauchtest der Freigabe), sonst 503.
endpunkte.MapGet("/health", async (UmgebungOptionen umgebung, IServiceProvider dienste, CancellationToken ct) =>
{
    var gesundheit = await dienste.GesundheitAsync(ct);
    var antwort = new
    {
        Status = gesundheit.Gesund ? "ok" : "fehler",
        Version = Befehlszeile.Version,
        Umgebung = umgebung.Kennung,
        gesundheit.Datenbank,
        gesundheit.AusstehendeMigrationen,
    };
    return gesundheit.Gesund ? Results.Ok(antwort) : Results.Json(antwort, statusCode: StatusCodes.Status503ServiceUnavailable);
}).Anonym();

// Demomandant zurücksetzen: löscht alle Daten des aktiven Mandanten und legt die Demodaten neu an.
endpunkte.MapPost("/api/system/demo/zuruecksetzen", async (MandantKontext mandant, DemoMandant demo, CancellationToken ct) =>
    await demo.ZuruecksetzenAsync(mandant.Nummer, ct) switch
    {
        DemoErgebnis.Zurueckgesetzt => Results.Ok(new { Mandant = mandant.Nummer, Zurueckgesetzt = true }),
        DemoErgebnis.KeinDemomandant => Results.Problem(
            title: "Kein Demomandant",
            detail: $"Mandant {mandant.Nummer} ist kein Demomandant; nur Demomandanten lassen sich zurücksetzen.",
            statusCode: StatusCodes.Status403Forbidden),
        _ => Results.Problem(title: "Mandant unbekannt", detail: $"Mandant {mandant.Nummer} ist nicht angelegt.", statusCode: StatusCodes.Status404NotFound),
    }).ErfordertDatenbankUndMandant().Berechtigung(Kernberechtigungen.DemoZuruecksetzen).ZweiVerbindungen(eigeneGrenze: true);

// Zusätzliche Testdaten (z. B. Lagerplatten): nur im Demomandanten und nie in Prod, nur auf Knopfdruck.
endpunkte.MapGet("/api/system/demo/zusatz", async (MandantKontext mandant, DemoMandant demo, CancellationToken ct) =>
    Results.Ok((await demo.ZusaetzeAsync(mandant.Nummer, ct)).Select(z => new { z.Kennung, z.Bezeichnung, z.Beschreibung })))
    .ErfordertDatenbankUndMandant().Berechtigung(Kernberechtigungen.DemoZuruecksetzen);
endpunkte.MapPost("/api/system/demo/zusatz/{kennung}", async (string kennung, MandantKontext mandant, DemoMandant demo, CancellationToken ct) =>
    await demo.ZusatzAnlegenAsync(mandant.Nummer, kennung, ct) is { } ergebnis
        ? Results.Ok(ergebnis)
        : Results.Problem(
            title: "Testdaten nicht verfügbar",
            detail: $"Diese Testdaten gibt es im Mandanten {mandant.Nummer} nicht. Sie lassen sich nur im Demomandanten und nicht in der Produktivumgebung ergänzen.",
            statusCode: StatusCodes.Status403Forbidden))
    .ErfordertDatenbankUndMandant().Berechtigung(Kernberechtigungen.DemoZuruecksetzen).ZweiVerbindungen(eigeneGrenze: true);

endpunkte.MapBenutzerverwaltung();
endpunkte.MapUpdate();

foreach (var module in catalog.Modules)
{
    module.MapEndpoints(endpunkte);
}

await app.RunAsync();
return 0;

/// <summary>Für Integrationstests (WebApplicationFactory).</summary>
public partial class Program;
