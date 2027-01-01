using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Contracts;
using TwErp.Angebot.Domain;
using TwErp.Angebot.Persistenz;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Vorgang.Contracts;

namespace TwErp.Angebot;

/// <summary>
/// Angebote: aus der Anfragemappe mit freigegebenen Kalkulationen oder aus der Preisauskunft (Zuschnitt, Lagerartikel), mit Staffeln, Nachlass, Versionen und PDF; danach Freigabe, Nachfassen, Annahme und Absage.
/// Gerechnet werden nur Nachlass, Positionswert und Summe; Kosten kennt das Modul nicht.
/// </summary>
public sealed class AngebotModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "angebot";

    public ModuleManifest Manifest { get; } = new(Kennung, "Angebot", "0.1.0", [], AngebotBerechtigungen.Alle, AngebotBerechtigungen.Rollen)
    {
        Schicht = Schicht.Abwicklung,
        Nutzt = ["dms", "druck", "kalkulation", "material", "partner", "preise", "vorgang"],
        Veroeffentlicht = [typeof(AngebotVersendet), typeof(AngebotAngenommen), typeof(AngebotAbgesagt), typeof(AngebotGeoeffnet)],
        Vorgangstypen = [Freigabeaufgabe.Vorgangstyp, Freigabeerteilung.Vorgangstyp, Freigaberueckmeldung.Vorgangstyp, Nachfassaufgabe.Vorgangstyp, Angebotsfragen.Technik],
        Automatiken = [Freigabeaufgabe.Definition, Nachfassaufgabe.Definition],
        Nummernkreise = [new(Angebotsregeln.Nummernkreis, "Angebote", Angebotsregeln.Nummernformat, Angebotsregeln.NummerVon, Angebotsregeln.NummerBis)],
        Transaktionscodes =
        [
            new("VA21", "Angebot anlegen", AngebotBerechtigungen.Anlegen),
            new("VA22", "Angebot ändern", AngebotBerechtigungen.Sehen),
            new("VA23", "Angebot anzeigen", AngebotBerechtigungen.Sehen),
            new("VA25", "Angebote nachfassen", AngebotBerechtigungen.Sehen),
            new("OVA2", "Angebote einstellen", AngebotBerechtigungen.Sehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<AngebotDbContext>();
        services.AddScoped<Angebotsdienst>();
        services.AddScoped<Angebotsangaben>();
        services.AddScoped<Angebotspreise>();
        services.AddScoped<Kopierdienst>();
        services.AddScoped<Freigabedienst>();
        services.AddScoped<Abschlussdienst>();
        services.AddScoped<IAngebotAnnahme>(sp => sp.GetRequiredService<Abschlussdienst>());
        services.AddScoped<IAngebotAuskunft, Angebotsauskunftsdienst>();
        services.AddScoped<IAufgabenquelle, Freigabeaufgabe>();
        services.AddScoped<IAufgabenquelle, Freigabeerteilung>();
        services.AddScoped<IAufgabenquelle, Freigaberueckmeldung>();
        services.AddScoped<IAufgabenquelle, Nachfassaufgabe>();
        services.AddScoped<IObjektbezugAufloeser, Angebotsaufloeser>();
        services.AddScoped<IRueckfragenobjekt, AngebotRueckfragen>();
        services.AddScoped<IFristenuebersicht, Angebotsfristen>();
        services.AddScoped<IDemodaten, AngebotDemodaten>();
        services.AddScoped<INummernkreisBestand, Angebotsnummernbestand>();
        services.AddScoped<IDokumentobjekt, AngebotDokumente>();
        services.AddScoped<IPartnerbezug, Partnerbezug>();
        services.AddScoped<INummernsuche, Angebotsnummernsuche>();
        services.AddScoped<IArtikelverwendung, Artikelverwendung>();
        services.AddScoped<IIndexverwendung, Artikelverwendung>();
        services.AddScoped<IEinheitenverwendung, Einheitenverwendung>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var gespeichert = endpoints.MapGroup("/api/angebot").WithTags("Angebot").MapGroup("").ErfordertDatenbankUndMandant();
        gespeichert.MapAngebote();
        gespeichert.MapKopie();
        gespeichert.MapFreigabe();
        gespeichert.MapAbschluss();
        gespeichert.MapEinstellung();
    }
}

/// <summary>Berechtigungen des Moduls und ihre Verteilung auf die mitgelieferten Rollen (Konzept Angebot, Abschnitt 10).</summary>
public static class AngebotBerechtigungen
{
    public const string Sehen = "angebot.angebot.sehen";
    public const string Anlegen = "angebot.angebot.anlegen";
    public const string Aendern = "angebot.angebot.aendern";
    public const string PreisAendern = "angebot.preis.aendern";
    public const string Ausgeben = "angebot.angebot.ausgeben";

    /// <summary>Zweite Person bei Überschreitung der Grenzen; ab Werk Administrator und Vertriebsleitung. In PFCG zuweisbar.</summary>
    public const string Freigeben = "angebot.angebot.freigeben";
    public const string Abschliessen = "angebot.angebot.abschliessen";
    public const string EinstellungAendern = "angebot.einstellung.aendern";

    private const string Gruppe = "Angebote";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(Sehen, "Angebote mit Preisen sehen, auch ihre PDF", Gruppe),
        new(Anlegen, "Angebot anlegen, aus einer Anfrage, einem alten Angebot oder ohne", Gruppe, Voraussetzt: [Sehen]),
        new(Aendern, "Entwürfe ändern und verwerfen, neue Version anlegen", Gruppe, Voraussetzt: [Sehen]),
        new(PreisAendern, "Nachlass und Preis von Hand, freie Positionen", Gruppe, Voraussetzt: [Sehen, Aendern]),
        new(Ausgeben, "Angebot ausgeben (PDF erzeugen) und als versendet melden", Gruppe, Voraussetzt: [Sehen]),
        new(Freigeben, "Angebote über den Grenzen freigeben oder zurückgeben", Gruppe, Voraussetzt: [Sehen]),
        new(Abschliessen, "Nachfassen, Bestellung oder Absage des Kunden erfassen", Gruppe, Voraussetzt: [Sehen]),
        new(EinstellungAendern, "Gültigkeit, Fristen, Endbetrag und Freigabegrenzen einstellen", Gruppe, Voraussetzt: [Sehen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [Sehen],
        [Systemrollen.Arbeitsvorbereitung] = [Sehen],
        [Systemrollen.Vertrieb] = [Sehen, Anlegen, Aendern, PreisAendern, Ausgeben, Abschliessen],
        [Systemrollen.Vertriebsleitung] = [Sehen, Anlegen, Aendern, PreisAendern, Ausgeben, Abschliessen, Freigeben],
    };
}
