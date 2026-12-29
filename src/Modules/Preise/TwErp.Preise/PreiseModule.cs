using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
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
using TwErp.Vorgang.Contracts;

namespace TwErp.Preise;

/// <summary>
/// Preise (Stammdaten): Standardpreislisten und Kundenpreisblätter mit Versionen, Freigabe und Staffeln, dazu die eine Auskunft, die zu Kunde, Artikel,
/// Menge und Stichtag einen Preis mit Herkunft liefert. Getrennt davon die Einkaufspreise für Einsatzmaterial, mit denen die Kalkulation rechnet.
/// </summary>
public sealed class PreiseModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "preise";

    public ModuleManifest Manifest { get; } = new(Kennung, "Preise", "0.1.0", [], PreiseBerechtigungen.Alle, PreiseBerechtigungen.Rollen)
    {
        Schicht = Schicht.Stammdaten,
        Nutzt = ["material", "partner", "dms", "druck", "vorgang"],
        Nummernkreise = [new(Listenregeln.Nummernkreis, "Preislisten", Listenregeln.Nummernformat, Listenregeln.NummerVon, Listenregeln.NummerBis),
            new(Vereinbarungsregeln.Nummernkreis, "Preisvereinbarungen", Vereinbarungsregeln.Nummernformat, Vereinbarungsregeln.NummerVon, Vereinbarungsregeln.NummerBis)],
        Veroeffentlicht = [typeof(PreislisteGueltig)],
        Vorgangstypen = [Preisblattaufgaben.Vorgangstyp, Vereinbarungsfreigabeaufgabe.Vorgangstyp, Vereinbarungsrueckgabe.Vorgangstyp],
        Automatiken = [Preisblattaufgaben.Definition, Vereinbarungsfreigabeaufgabe.Definition],
        Transaktionscodes =
        [
            new("VK11", "Preisliste anlegen", PreiseBerechtigungen.ListeAendern),
            new("VK12", "Preisliste ändern", PreiseBerechtigungen.ListeSehen),
            new("VK13", "Preisliste anzeigen", PreiseBerechtigungen.ListeSehen),
            new("VK15", "Preise gemeinsam ändern", PreiseBerechtigungen.ListeFreigeben),
            new("VK19", "Vereinbarte Preise", PreiseBerechtigungen.ListeSehen),
            new("VK33", "Preisauskunft", PreiseBerechtigungen.ListeSehen),
            new("VK16", "Materialpreise", PreiseBerechtigungen.EinsatzSehen),
            new("OVK1", "Preisregeln und Zuschläge", PreiseBerechtigungen.ListeSehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<PreiseDbContext>();
        services.AddScoped<IDemodaten, PreiseDemodaten>();
        services.AddScoped<PreisAuskunft>();
        services.AddScoped<IPreisAuskunft>(s => s.GetRequiredService<PreisAuskunft>());
        services.AddScoped<IEinsatzpreisAuskunft, EinsatzpreisAuskunft>();
        services.AddScoped<Vereinbarungsdienst>();
        services.AddScoped<IPreisvereinbarung>(s => s.GetRequiredService<Vereinbarungsdienst>());
        services.AddScoped<IAufgabenquelle, Preisblattaufgaben>();
        services.AddScoped<IAufgabenquelle, Vereinbarungsfreigabeaufgabe>();
        services.AddScoped<IAufgabenquelle, Vereinbarungsrueckgabe>();
        services.AddScoped<IObjektbezugAufloeser, Preislistenaufloeser>();
        services.AddScoped<IDokumentobjekt, PreislisteDokumente>();
        services.AddScoped<INummernkreisBestand, Listennummernbestand>();
        services.AddScoped<IPartnerbezug, Partnerbezug>();
        services.AddScoped<IArtikelverwendung, Artikelverwendung>();
        services.AddScoped<IIndexverwendung, Artikelverwendung>();
        services.AddScoped<IWerkstoffverwendung, Werkstoffverwendung>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var gespeichert = endpoints.MapGroup("/api/preise").WithTags("Preise").MapGroup("").ErfordertDatenbankUndMandant();
        gespeichert.MapListen();
        gespeichert.MapEinlesen();
        gespeichert.MapSammelaenderung();
        gespeichert.MapVereinbarungen();
        gespeichert.MapEinsatz();
        gespeichert.MapKundenpreise();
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

    /// <summary>Preislisten freigeben und zurückziehen, über vereinbarte Preise entscheiden; ab Werk Administrator und Vertriebsleitung. In PFCG zuweisbar.</summary>
    public const string ListeFreigeben = "preise.liste.freigeben";
    public const string RegelAendern = "preise.regel.aendern";
    public const string VereinbarungAendern = PreiseRechte.VereinbarungAendern;

    /// <summary>Einkaufspreise für Einsatzmaterial; Verkaufsrollen haben ihn nie.</summary>
    public const string EinsatzSehen = PreiseRechte.EinsatzSehen;
    public const string EinsatzAendern = "preise.einsatz.aendern";

    private const string Gruppe = "Verkaufspreise";
    private const string Einsatz = "Materialpreise";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(ListeSehen, "Preislisten und Preisauskunft sehen", Gruppe),
        new(ListeAendern, "Preislisten anlegen, Entwürfe ändern und löschen", Gruppe, Voraussetzt: [ListeSehen]),
        new(ListeFreigeben, "Preislisten freigeben, zurückziehen und gemeinsam ändern, vereinbarte Preise freigeben", Gruppe, Voraussetzt: [ListeSehen]),
        new(VereinbarungAendern, "Preisvereinbarungen anlegen, ändern und beenden", Gruppe, Voraussetzt: [ListeSehen]),
        new(RegelAendern, "Preisregeln und Zuschläge ändern", Gruppe, Voraussetzt: [ListeSehen]),
        new(EinsatzSehen, "Materialpreise (Einkauf) sehen", Einsatz, IstFeld: true),
        new(EinsatzAendern, "Materialpreise pflegen und übernehmen", Einsatz, Voraussetzt: [EinsatzSehen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [ListeSehen, EinsatzSehen, EinsatzAendern],
        [Systemrollen.Arbeitsvorbereitung] = [ListeSehen, EinsatzSehen],
        [Systemrollen.Vertrieb] = [ListeSehen, ListeAendern, VereinbarungAendern],
        [Systemrollen.Vertriebsleitung] = [ListeSehen, ListeAendern, VereinbarungAendern, ListeFreigeben],
    };
}
