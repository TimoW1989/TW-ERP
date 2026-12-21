using System.Text.Json.Serialization;
using TwErp.Fertigungsplanung;
using TwErp.Kalkulation;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

var builder = WebApplication.CreateBuilder(args);
// Optionale lokale Konfiguration neben der exe (z. B. Testversion: Verbindung zur mitgelieferten Datenbank); nie im Repository.
builder.Configuration.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json"), optional: true, reloadOnChange: false);

// Installierte Module. Neue Fachmodule werden hier eingetragen; später liest der
// Host diese Liste aus der Lizenz bzw. Installation.
var catalog = new ModuleCatalog([
    new KalkulationModule(),
    new FertigungsplanungModule(),
]);

builder.Services.AddSingleton(catalog);
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Persistenz des Kerns vor den Modulen: Migrationen laufen in Registrierungsreihenfolge (kern zuerst).
// Ohne ConnectionStrings:TwErp startet der Host trotzdem; Persistenz-Endpunkte antworten dann 503.
builder.Services.AddKernDatenbank();
// Anmeldung (Cookie), Benutzer und Rollen im Schema benutzer, Berechtigungen aus den Manifesten.
builder.Services.AddBenutzerverwaltung();

foreach (var module in catalog.Modules)
{
    module.RegisterServices(builder.Services, builder.Configuration);
}

var app = builder.Build();

// Migrationen (Datenbank:MigrationBeimStart, Standard nur in Development) und Demomandant 900.
await app.Services.BereiteDatenbankVorAsync();

// Reihenfolge laut docs/konzepte/benutzerverwaltung.md 3.1: statische Dateien (SPA) bleiben öffentlich.
app.UseExceptionHandler();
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

endpunkte.MapGet("/api/system", async (AnmeldeOptionen anmeldung, DatenbankOptionen datenbank, IServiceProvider dienste, CancellationToken ct) =>
{
    var einrichtung = datenbank.IstKonfiguriert && await BenutzerStart.EinrichtungNoetigAsync(dienste.GetRequiredService<BenutzerDbContext>(), ct);
    return new
    {
        Produkt = "TW-ERP",
        Version = typeof(Program).Assembly.GetName().Version?.ToString(3),
        Anmeldung = anmeldung.Modus,
        EinrichtungNoetig = einrichtung,
        // Nur während der Einrichtung: Gibt es noch keinen Mandanten, legt die Einrichtung den ersten an.
        ErsterMandantNoetig = einrichtung && !await dienste.GetRequiredService<KernDbContext>().Mandanten.AnyAsync(ct),
    };
}).Anonym();
endpunkte.MapGet("/health", () => Results.Ok("ok")).Anonym();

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
    }).ErfordertDatenbankUndMandant().Berechtigung(Kernberechtigungen.DemoZuruecksetzen);

endpunkte.MapBenutzerverwaltung();

foreach (var module in catalog.Modules)
{
    module.MapEndpoints(endpunkte);
}

await app.RunAsync();

/// <summary>Für Integrationstests (WebApplicationFactory).</summary>
public partial class Program;
