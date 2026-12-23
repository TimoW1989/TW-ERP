using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;
using TwErp.Preise.Persistenz;

namespace TwErp.Preise;

/// <summary>
/// Verkaufspreise (Stammdaten): Standardpreislisten und Kundenpreisblätter mit Versionen, Freigabe und Staffeln, dazu die eine Auskunft, die zu Kunde, Artikel,
/// Menge und Stichtag einen Preis mit Herkunft liefert.
/// </summary>
public sealed class PreiseModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "preise";

    public ModuleManifest Manifest { get; } = new(Kennung, "Preise", "0.1.0", [], PreiseBerechtigungen.Alle, PreiseBerechtigungen.Rollen)
    {
        Schicht = Schicht.Stammdaten,
        Nutzt = ["material", "partner"],
        Nummernkreise = [new(Listenregeln.Nummernkreis, "Preislisten", Listenregeln.Nummernformat, Listenregeln.NummerVon, Listenregeln.NummerBis)],
        Transaktionscodes =
        [
            new("VK11", "Preisliste anlegen", PreiseBerechtigungen.ListeAendern),
            new("VK12", "Preisliste ändern", PreiseBerechtigungen.ListeSehen),
            new("VK13", "Preisliste anzeigen", PreiseBerechtigungen.ListeSehen),
            new("VK33", "Preisauskunft", PreiseBerechtigungen.ListeSehen),
            new("OVK1", "Preisregeln und Zuschläge", PreiseBerechtigungen.ListeSehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<PreiseDbContext>();
        services.AddScoped<IDemodaten, PreiseDemodaten>();
        services.AddScoped<IPreisAuskunft, PreisAuskunft>();
        services.AddScoped<INummernkreisBestand, Listennummernbestand>();
        services.AddScoped<IPartnerbezug, Partnerbezug>();
        services.AddScoped<IArtikelverwendung, Artikelverwendung>();
        services.AddScoped<IWerkstoffverwendung, Werkstoffverwendung>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var gespeichert = endpoints.MapGroup("/api/preise").WithTags("Preise").MapGroup("").ErfordertDatenbankUndMandant();
        gespeichert.MapListen();
        gespeichert.MapAuskunft();
        gespeichert.MapRegeln();
        gespeichert.MapEinstellung();
    }
}

/// <summary>Berechtigungen des Moduls und ihre Verteilung auf die mitgelieferten Rollen (Konzept Preise, Abschnitt 9).</summary>
public static class PreiseBerechtigungen
{
    public const string ListeSehen = PreiseRechte.ListeSehen;
    public const string ListeAendern = "preise.liste.aendern";

    /// <summary>Freigeben und zurückziehen; ab Werk nur der Administrator, bis es eine Vertriebsleitung gibt. In PFCG zuweisbar.</summary>
    public const string ListeFreigeben = "preise.liste.freigeben";
    public const string RegelAendern = "preise.regel.aendern";

    private const string Gruppe = "Verkaufspreise";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(ListeSehen, "Preislisten und Preisauskunft sehen", Gruppe),
        new(ListeAendern, "Preislisten anlegen, Entwürfe ändern und löschen", Gruppe, Voraussetzt: [ListeSehen]),
        new(ListeFreigeben, "Preislisten freigeben und zurückziehen", Gruppe, Voraussetzt: [ListeSehen]),
        new(RegelAendern, "Preisregeln und Zuschläge ändern", Gruppe, Voraussetzt: [ListeSehen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [ListeSehen],
        [Systemrollen.Arbeitsvorbereitung] = [ListeSehen],
        [Systemrollen.Vertrieb] = [ListeSehen, ListeAendern],
    };
}
