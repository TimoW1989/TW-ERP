using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Fertigung.Persistenz;
using TwErp.Kernel.Data;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Ressourcen.Contracts;
using TwErp.Vorgang.Contracts;
using TwErp.Werkzeuge.Contracts;

namespace TwErp.Fertigung;

/// <summary>
/// Fertigungsaufträge: aus dem bestätigten Kundenauftrag, für Lager oder als Muster, mit einer Kopie des Arbeitsplans, Karten für das Material und der Rückmeldung an der Maschine.
/// Das Modul kennt Zeiten und Mengen, keine Kosten.
/// </summary>
public sealed class FertigungModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "fertigung";

    public ModuleManifest Manifest { get; } = new(Kennung, "Fertigung", "0.2.0", ["material", "ressourcen"], FertigungBerechtigungen.Alle, FertigungBerechtigungen.Rollen)
    {
        Schicht = Schicht.Abwicklung,
        Nutzt = ["auftrag", "dms", "druck", "kalkulation", "partner", "vorgang", "werkzeuge"],
        Veroeffentlicht = [typeof(FertigungsauftragFreigegeben), typeof(FertigungsauftragGeaendert), typeof(FertigungsauftragAbgebrochen), typeof(FertigungsauftragFertig), typeof(ArbeitsgangGemeldet), typeof(AusschussGemeldet), typeof(MaterialZugeordnet)],
        Abonniert = [typeof(AuftragFreigegeben), typeof(AuftragGeaendert), typeof(AuftragStorniert), typeof(ChargeGesperrt), typeof(ChargeFreigegeben), typeof(ArtikelindexGesperrt), typeof(ArtikelindexFreigegeben)],
        Vorgangstypen = [Freigabeaufgabe.Vorgangstyp, Kundenaenderungsaufgabe.Vorgangstyp, Stoerungsaufgabe.Vorgangstyp, Sperraufgabe.Vorgangstyp, Indexaufgabe.Vorgangstyp, Abgleichaufgabe.Vorgangstyp, Fehlmengenaufgabe.Vorgangstyp, Uebergangsaufgabe.Vorgangstyp, .. Fertigungsfragen.Typen],
        Automatiken = [Auftragsabgleich.Definition, .. Fertigungsaufgaben.Definitionen, .. Fertigungsaufgaben.Einstellungen],
        Nummernkreise = [new(Fertigungsregeln.Nummernkreis, "Fertigungsaufträge", Fertigungsregeln.Nummernformat, Fertigungsregeln.NummerVon, Fertigungsregeln.NummerBis)],
        Transaktionscodes =
        [
            new("CO01", "Fertigungsauftrag anlegen", FertigungBerechtigungen.Anlegen),
            new("CO02", "Fertigungsauftrag ändern", FertigungBerechtigungen.Sehen),
            new("CO03", "Fertigungsauftrag anzeigen", FertigungBerechtigungen.Sehen),
            new("CO05", "Fertigungsaufträge", FertigungBerechtigungen.Sehen),
            new("CO11", "Rückmelden", FertigungBerechtigungen.Melden),
            new("OCO1", "Fertigung einstellen", FertigungBerechtigungen.Sehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<FertigungDbContext>();
        services.AddScoped<Fertigungsdienst>();
        services.AddScoped<Ausgabedienst>();
        services.AddScoped<Auftragsabgleich>();
        services.AddScoped<Rueckmeldedienst>();
        services.AddScoped<Materialdienst>();
        services.AddScoped<Losabgleich>();
        services.AddScoped<Sperrabgleich>();
        services.AddSingleton<Losabgleichlauf>();
        services.AddHostedService(d => d.GetRequiredService<Losabgleichlauf>());
        services.AddScoped<IRueckmeldung>(d => d.GetRequiredService<Rueckmeldedienst>());
        services.AddScoped<IGrundliste>(d => d.GetRequiredService<Fertigungsdienst>());
        services.AddScoped<IFertigungshalt, Haltdienst>();
        services.AddScoped<IFertigungsauftragAuskunft, FertigungsauftragAuskunft>();
        services.AddScoped<IAuftragsbindung, Auftragsbindungen>();
        services.AddScoped<IAufgabenquelle, Freigabeaufgabe>();
        services.AddScoped<IAufgabenquelle, Kundenaenderungsaufgabe>();
        services.AddScoped<IAufgabenquelle, Stoerungsaufgabe>();
        services.AddScoped<IEreignisbehandler<AuftragFreigegeben>, AuftragFreigegebenBehandler>();
        services.AddScoped<IEreignisbehandler<AuftragGeaendert>, AuftragGeaendertBehandler>();
        services.AddScoped<IEreignisbehandler<AuftragStorniert>, AuftragStorniertBehandler>();
        services.AddScoped<IAufgabenquelle, Sperraufgabe>();
        services.AddScoped<IAufgabenquelle, Indexaufgabe>();
        services.AddScoped<IAufgabenquelle, Abgleichaufgabe>();
        services.AddScoped<IAufgabenquelle, Fehlmengenaufgabe>();
        services.AddScoped<IAufgabenquelle, Uebergangsaufgabe>();
        services.AddScoped<IEreignisbehandler<ChargeGesperrt>, ChargeGesperrtBehandler>();
        services.AddScoped<IEreignisbehandler<ChargeFreigegeben>, ChargeFreigegebenBehandler>();
        services.AddScoped<IEreignisbehandler<ArtikelindexGesperrt>, ArtikelindexGesperrtBehandler>();
        services.AddScoped<IEreignisbehandler<ArtikelindexFreigegeben>, ArtikelindexFreigegebenBehandler>();
        services.AddScoped<IObjektbezugAufloeser, Fertigungsaufloeser>();
        services.AddScoped<IRueckfragenobjekt, FertigungRueckfragen>();
        services.AddScoped<INummernkreisBestand, Fertigungsnummernbestand>();
        services.AddScoped<INummernsuche, Fertigungsnummernsuche>();
        services.AddScoped<IPartnerbezug, Partnerbezug>();
        services.AddScoped<IArtikelverwendung, Artikelverwendung>();
        services.AddScoped<IIndexverwendung, Artikelverwendung>();
        services.AddScoped<IWerkzeuglistenverwendung, Listenverwendung>();
        services.AddScoped<IRuestauftraege, Ruestauftraege>();
        services.AddScoped<IChargenverwendung, Chargenverwendungen>();
        services.AddScoped<IArbeitsplatzverwendung, Arbeitsplatzverwendung>();
        services.AddScoped<IDemodaten, FertigungDemodaten>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/fertigung").WithTags("Fertigung").MapGroup("").ErfordertDatenbankUndMandant();
        api.MapFertigungsauftraege();
        api.MapOhneAuftrag();
        api.MapRueckmeldungen();
        api.MapMaterial();
        api.MapEinstellung();
    }
}

/// <summary>Berechtigungen des Moduls und ihre Verteilung auf die mitgelieferten Rollen (Konzept Fertigung, Abschnitt 11).</summary>
public static class FertigungBerechtigungen
{
    public const string Sehen = "fertigung.auftrag.sehen";
    public const string Anlegen = "fertigung.auftrag.anlegen";
    public const string Aendern = "fertigung.auftrag.aendern";
    public const string Freigeben = "fertigung.auftrag.freigeben";
    public const string Melden = "fertigung.rueckmeldung.melden";
    public const string Korrigieren = "fertigung.rueckmeldung.korrigieren";
    public const string HaltSetzen = "fertigung.halt.setzen";
    public const string EinstellungAendern = "fertigung.einstellung.aendern";

    private const string Gruppe = "Fertigungsaufträge";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(Sehen, "Fertigungsaufträge mit Arbeitsgängen, Material und Mengen sehen", Gruppe, AmTerminal: true),
        new(FertigungFeldrechte.VorgabezeitSehen, "Vorgabezeiten und die Abweichung davon sehen", Gruppe, IstFeld: true, AmTerminal: true, Voraussetzt: [Sehen],
            Felder: ["ruestzeitMin", "stueckzeitMin", "sollMin", "sollGemeldetMin", "sollGesamtMin", "abweichungMin", "abweichungProzent"]),
        new(FertigungFeldrechte.KundeSehen, "Kunde, Kundenauftrag und Bestellnummer am Fertigungsauftrag sehen", Gruppe, IstFeld: true, Voraussetzt: [Sehen],
            Felder: ["kunde", "partner", "bestellnummer", "auftrag", "auftragsposition", "einteilung"]),
        new(FertigungFeldrechte.MelderSehen, "Sehen, wer eine Rückmeldung abgegeben hat", Gruppe, IstFeld: true, Voraussetzt: [Sehen], Felder: ["melder", "person"]),
        new(Anlegen, "Fertigungsauftrag anlegen, aus einem Kundenauftrag, für Lager oder als Muster", Gruppe, Voraussetzt: [Sehen, FertigungFeldrechte.VorgabezeitSehen, FertigungFeldrechte.KundeSehen]),
        new(Aendern, "Fertigungsauftrag ändern, abbrechen und abschließen, Kundenänderung und neuen Zeichnungsindex entscheiden", Gruppe, Voraussetzt: [Sehen, FertigungFeldrechte.VorgabezeitSehen]),
        new(Freigeben, "Fertigungsauftrag freigeben und Karten drucken", Gruppe, Voraussetzt: [Sehen]),
        new(Melden, "Rückmelden: Start, Ende, Mengen, Unterbrechung und Störung; Material zuordnen und Reste zurücklegen", Gruppe, AmTerminal: true, Voraussetzt: [Sehen]),
        new(Korrigieren, "Rückmeldung oder Materialzuordnung zurücknehmen oder berichtigen, Stück in Klärung entscheiden", Gruppe, Voraussetzt: [Sehen, Melden]),
        new(HaltSetzen, "Fertigungsauftrag anhalten und weiterlaufen lassen, Sperrkarte drucken", Gruppe, Voraussetzt: [Sehen]),
        new(EinstellungAendern, "Betriebsart je Arbeitsplatzgruppe und Gründe pflegen (OCO1)", Gruppe, Voraussetzt: [Sehen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Werker] = [Sehen, FertigungFeldrechte.VorgabezeitSehen, Melden],
        [Systemrollen.Meister] = [Sehen, FertigungFeldrechte.VorgabezeitSehen, FertigungFeldrechte.KundeSehen, FertigungFeldrechte.MelderSehen, Freigeben, Melden, Korrigieren, HaltSetzen],
        [Systemrollen.Arbeitsvorbereitung] = [.. Alle.Select(b => b.Schluessel)],
        [Systemrollen.Kalkulator] = [Sehen, FertigungFeldrechte.VorgabezeitSehen, FertigungFeldrechte.KundeSehen],
        [Systemrollen.Vertrieb] = [Sehen, FertigungFeldrechte.KundeSehen],
        [Systemrollen.Vertriebsleitung] = [Sehen, FertigungFeldrechte.KundeSehen],
        [Systemrollen.Qualitaet] = [Sehen, FertigungFeldrechte.KundeSehen],
        [Systemrollen.NurLesen] = [Sehen],
    };
}
