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
using TwErp.Ressourcen.Contracts;
using TwErp.Vorgang.Contracts;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;
using TwErp.Werkzeuge.Persistenz;

namespace TwErp.Werkzeuge;

/// <summary>Zerspanungs- und Verschleißwerkzeuge: Komponenten mit Bestand je Lagerort, Komplettwerkzeuge, Werkzeuglisten, Halter mit Magazin und Rüstliste, Bestellvorschläge. Belege anderer Module kennt das Modul nicht.</summary>
public sealed class WerkzeugeModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "werkzeuge";

    public ModuleManifest Manifest { get; } = new(Kennung, "Werkzeuge", "0.1.0", ["material", "ressourcen"], WerkzeugeBerechtigungen.Alle, WerkzeugeBerechtigungen.Rollen)
    {
        Schicht = Schicht.Stammdaten,
        Nutzt = ["dms", "druck", "vorgang"],
        Veroeffentlicht = [typeof(MeldebestandUnterschritten), typeof(WerkzeuglisteFreigegeben), typeof(ExemplarVerschlissen)],
        Vorgangstypen = [Nachbestellaufgabe.Vorgangstyp, Bruchaufgabe.Vorgangstyp, Ruestdienst.Vorschlagstyp],
        Automatiken = [Nachbestellaufgabe.Definition, Bruchaufgabe.Definition],
        Nummernkreise = [new(Werkzeugregeln.Komponentenkreis, "Werkzeugkomponenten", Werkzeugregeln.Komponentenformat), .. Werkzeugregeln.Typkreise, new(Werkzeugregeln.Listenkreis, "Werkzeuglisten", Werkzeugregeln.Listenformat),
            new(Halterregeln.Kreis, "Werkzeughalter", Halterregeln.Format)],
        Transaktionscodes =
        [
            new("WZ01", "Werkzeugkomponente anlegen", WerkzeugeBerechtigungen.StammAendern),
            new("WZ02", "Werkzeugkomponente ändern", WerkzeugeBerechtigungen.Sehen),
            new("WZ03", "Werkzeugkomponente anzeigen", WerkzeugeBerechtigungen.Sehen),
            new("WZ05", "Werkzeugbestand und Suche", WerkzeugeBerechtigungen.Sehen),
            new("WZ11", "Komplettwerkzeug anlegen", WerkzeugeBerechtigungen.StammAendern),
            new("WZ12", "Komplettwerkzeug ändern", WerkzeugeBerechtigungen.Sehen),
            new("WZ13", "Komplettwerkzeug anzeigen", WerkzeugeBerechtigungen.Sehen),
            new("WZ21", "Werkzeugliste anlegen", WerkzeugeBerechtigungen.ListeAendern),
            new("WZ22", "Werkzeugliste ändern", WerkzeugeBerechtigungen.Sehen),
            new("WZ23", "Werkzeugliste anzeigen", WerkzeugeBerechtigungen.Sehen),
            new("WZ25", "Rüstliste", WerkzeugeBerechtigungen.RuestenBuchen),
            new("WZ27", "Magazin einer Maschine", WerkzeugeBerechtigungen.Sehen),
            new("WZ31", "Werkzeuge ausgeben, zurückgeben und melden", WerkzeugeBerechtigungen.RuestenBuchen),
            new("WZ51", "Bestellvorschläge für Werkzeuge", WerkzeugeBerechtigungen.Vorschlagen),
            new("OWZ1", "Werkzeuge einstellen", WerkzeugeBerechtigungen.Sehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<WerkzeugeDbContext>();
        services.AddScoped<Werkzeugdienst>();
        services.AddScoped<Halterdienst>();
        services.AddScoped<Ruestdienst>();
        services.AddScoped<IWerkzeugAuskunft, WerkzeugAuskunft>();
        services.AddScoped<IAufgabenquelle, Nachbestellaufgabe>();
        services.AddScoped<IAufgabenquelle, Bruchaufgabe>();
        services.AddScoped<IObjektbezugAufloeser, Werkzeugaufloeser>();
        services.AddScoped<IDokumentobjekt, KomponentenDokumente>();
        services.AddScoped<IDokumentobjekt, KomplettwerkzeugDokumente>();
        services.AddScoped<INummernkreisBestand, Werkzeugnummernbestand>();
        services.AddScoped<INummernsuche, Werkzeugnummernsuche>();
        services.AddScoped<IPartnerbezug, Partnerbezug>();
        services.AddScoped<IArbeitsplatzverwendung, Arbeitsplatzverwendung>();
        services.AddScoped<IArtikelverwendung, Artikelverwendung>();
        services.AddScoped<IDemodaten, WerkzeugeDemodaten>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/werkzeuge").WithTags("Werkzeuge").MapGroup("").ErfordertDatenbankUndMandant();
        api.MapKomponenten();
        api.MapKomplettwerkzeuge();
        api.MapListen();
        api.MapHalter();
        api.MapRuesten();
        api.MapBestellvorschlaege();
        api.MapEinstellung();
    }
}

/// <summary>Berechtigungen des Moduls und ihre Verteilung auf die mitgelieferten Rollen (Konzept Werkzeuge, Abschnitt 6.2). Eine Rolle „Einkauf“ gibt es noch nicht.</summary>
public static class WerkzeugeBerechtigungen
{
    public const string Sehen = "werkzeuge.stamm.sehen";
    public const string StammAendern = "werkzeuge.stamm.aendern";
    public const string ListeAendern = "werkzeuge.liste.aendern";
    public const string ListeFreigeben = "werkzeuge.liste.freigeben";
    public const string BestandBuchen = "werkzeuge.bestand.buchen";
    public const string BestandKorrigieren = "werkzeuge.bestand.korrigieren";
    public const string RuestenBuchen = "werkzeuge.ruesten.buchen";
    public const string Vorschlagen = "werkzeuge.bestellung.vorschlagen";

    private const string Gruppe = "Werkzeuge";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(Sehen, "Werkzeuge, Bestand und Werkzeuglisten sehen", Gruppe, AmTerminal: true),
        new(WerkzeugeFeldrechte.PreisSehen, "Preise und Lieferanten der Werkzeuge sehen", Gruppe, IstFeld: true, Voraussetzt: [Sehen], Felder: ["preisEuro", "wertEuro", "lieferant", "partner"]),
        new(StammAendern, "Komponenten und Komplettwerkzeuge pflegen, Klassen und Lagerorte einstellen (OWZ1)", Gruppe, Voraussetzt: [Sehen]),
        new(ListeAendern, "Werkzeuglisten anlegen und ändern", Gruppe, Voraussetzt: [Sehen]),
        new(ListeFreigeben, "Werkzeuglisten freigeben und sperren", Gruppe, Voraussetzt: [Sehen]),
        new(BestandBuchen, "Werkzeuge entnehmen, zurückgeben, einlagern, umlagern, Bruch und Verschleiß melden", Gruppe, AmTerminal: true, Voraussetzt: [Sehen]),
        new(BestandKorrigieren, "Bestand nach dem Zählen berichtigen, fremde Buchungen zurücknehmen und sehen, wer gebucht hat", Gruppe, Voraussetzt: [Sehen, BestandBuchen]),
        new(RuestenBuchen, "Werkzeuge zusammenbauen, messen, einsetzen, entladen und am Halter melden; dazu die Arbeitsgänge der Maschine ohne Kunde sehen (WZ25, WZ31)", Gruppe, AmTerminal: true, Voraussetzt: [Sehen, BestandBuchen]),
        new(Vorschlagen, "Bestellvorschläge für Werkzeuge bearbeiten (WZ51)", Gruppe, Voraussetzt: [Sehen, WerkzeugeFeldrechte.PreisSehen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Werker] = [Sehen, BestandBuchen, RuestenBuchen],
        [Systemrollen.Meister] = [Sehen, WerkzeugeFeldrechte.PreisSehen, BestandBuchen, BestandKorrigieren, RuestenBuchen],
        [Systemrollen.Arbeitsvorbereitung] = [Sehen, WerkzeugeFeldrechte.PreisSehen, StammAendern, ListeAendern, ListeFreigeben, BestandBuchen, RuestenBuchen],
        [Systemrollen.Werkzeugverwalter] = [.. Alle.Select(b => b.Schluessel)],
        [Systemrollen.NurLesen] = [Sehen],
    };
}
