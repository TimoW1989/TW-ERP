using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;
using TwErp.Vorgang.Persistenz;

namespace TwErp.Vorgang;

/// <summary>
/// Vorgang (Plattform): Aufgaben mit Objektbezug, Zuständigkeit, Frist und Verlauf, Arbeitsvorrat je Person und Rolle und der
/// Fristenwächter. Die Typen und Automatiken gehören den Fachmodulen; dieses Modul kennt keines von ihnen und ändert nie ihre Daten.
/// Rückfragen und Entscheidungen zwischen Abteilungen (Konzept Vorgangskommunikation) kommen mit dem Ausbau.
/// </summary>
public sealed class VorgangModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "vorgang";

    public ModuleManifest Manifest { get; } = new(Kennung, "Aufgaben", "0.1.0", [], VorgangBerechtigungen.Alle, VorgangBerechtigungen.Rollen)
    {
        Schicht = Schicht.Plattform,
        Transaktionscodes = [new("SBWP", "Meine Aufgaben", VorgangBerechtigungen.AufgabeSehen)],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddModulDbContext<VorgangDbContext>();
        services.AddScoped<IDemodaten, VorgangDemodaten>();
        services.AddScoped<Vorgangsvorgaben>();
        services.AddScoped<Aufgabendienst>();
        services.AddScoped<IAufgaben>(d => d.GetRequiredService<Aufgabendienst>());
        services.AddScoped<AufgabenEndpunkte.Zugriff>();
        services.AddScoped<IFristenuebersicht, Aufgabenfristen>();
        services.AddSingleton<Aufgabenanstoss>();
        services.AddSingleton<IAufgabenanstoss>(d => d.GetRequiredService<Aufgabenanstoss>());
        services.AddSingleton<IAutomatikbeobachter>(d => d.GetRequiredService<Aufgabenanstoss>());
        services.AddSingleton(d => WaechterOptionen.Lesen(d.GetRequiredService<IConfiguration>()));
        services.AddSingleton<Fristenwaechter>();
        services.AddHostedService<Waechterdienst>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/vorgang").WithTags("Vorgang").ErfordertDatenbankUndMandant();
        api.MapAufgaben();
        api.MapEinstellungen();
        api.MapLeitung();
    }
}

/// <summary>Berechtigungen des Moduls Vorgang. Was jemand über eine Aufgabe erfährt, begrenzt zusätzlich das Leserecht am Objekt.</summary>
public static class VorgangBerechtigungen
{
    public const string AufgabeSehen = "vorgang.aufgabe.sehen";
    public const string AufgabeBearbeiten = "vorgang.aufgabe.bearbeiten";
    public const string AlleSehen = "vorgang.alle.sehen";
    public const string LeitungSehen = "vorgang.leitung.sehen";
    public const string EinstellungAendern = "vorgang.einstellung.aendern";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(AufgabeSehen, "Eigene Aufgaben und die der eigenen Rollen anzeigen (SBWP)", "Aufgaben"),
        new(AufgabeBearbeiten, "Aufgaben annehmen, weitergeben, zurückstellen und erledigen", "Aufgaben", Voraussetzt: [AufgabeSehen]),
        new(AlleSehen, "Aufgaben aller Rollen anzeigen und mit dem Recht „bearbeiten“ führen", "Aufgaben", Voraussetzt: [AufgabeSehen]),
        new(LeitungSehen, "Leitungsübersicht auf der Startseite: überfällig, heute und diese Woche fällig, bei wem", "Aufgaben", Voraussetzt: [AlleSehen]),
        new(EinstellungAendern, "Zuständige Rollen, Fristen und Eskalation pflegen (in SM36)", "Aufgaben"),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [AufgabeSehen, AufgabeBearbeiten],
        [Systemrollen.Arbeitsvorbereitung] = [AufgabeSehen, AufgabeBearbeiten],
        [Systemrollen.Vertrieb] = [AufgabeSehen, AufgabeBearbeiten],
        [Systemrollen.Vertriebsleitung] = [AufgabeSehen, AufgabeBearbeiten],
        [Systemrollen.Meister] = [AufgabeSehen, AufgabeBearbeiten],
        [Systemrollen.Pruefmittelbeauftragter] = [AufgabeSehen, AufgabeBearbeiten],
        [Systemrollen.Werkzeugverwalter] = [AufgabeSehen, AufgabeBearbeiten],
    };
}
