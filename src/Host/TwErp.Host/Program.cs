using System.Text.Json.Serialization;
using TwErp.Fertigungsplanung;
using TwErp.Kalkulation;
using TwErp.Kernel.Data;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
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

foreach (var module in catalog.Modules)
{
    module.RegisterServices(builder.Services, builder.Configuration);
}

var app = builder.Build();

// Migrationen (Datenbank:MigrationBeimStart, Standard nur in Development) und Demomandant 900.
await app.Services.BereiteDatenbankVorAsync();

app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles(); // gebaute Oberfläche aus web/dist (wwwroot), siehe README

app.MapGet("/api/system", (ModuleCatalog c) => new
{
    Produkt = "TW-ERP",
    Version = typeof(Program).Assembly.GetName().Version?.ToString(3),
    Mandant = Mandant.Demo,
    Module = c.Modules.Select(m => m.Manifest),
});
app.MapGet("/health", () => Results.Ok("ok"));

// Demomandant zurücksetzen: löscht alle Daten des Mandanten (X-Mandant, Standard 900) und legt die Demodaten neu an.
app.MapPost("/api/system/demo/zuruecksetzen", async (MandantKontext mandant, DemoMandant demo, CancellationToken ct) =>
    await demo.ZuruecksetzenAsync(mandant.Nummer, ct) switch
    {
        DemoErgebnis.Zurueckgesetzt => Results.Ok(new { Mandant = mandant.Nummer, Zurueckgesetzt = true }),
        DemoErgebnis.KeinDemomandant => Results.Problem(
            title: "Kein Demomandant",
            detail: $"Mandant {mandant.Nummer} ist kein Demomandant; nur Demomandanten lassen sich zurücksetzen.",
            statusCode: StatusCodes.Status403Forbidden),
        _ => Results.Problem(title: "Mandant unbekannt", detail: $"Mandant {mandant.Nummer} ist nicht angelegt.", statusCode: StatusCodes.Status404NotFound),
    }).ErfordertDatenbankUndMandant();

foreach (var module in catalog.Modules)
{
    module.MapEndpoints(app);
}

await app.RunAsync();

/// <summary>Für Integrationstests (WebApplicationFactory).</summary>
public partial class Program;
