using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Domain;
using TwErp.Ressourcen.Persistenz;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Ressourcen;

/// <summary>
/// Ressourcen (Stammdaten): Arbeitsplätze und Gruppen, Schichtmodelle, Betriebskalender und das daraus folgende
/// Kapazitätsangebot. Der Anwender legt seinen Maschinenpark selbst an. Bis Release v2026.12.1 hieß das Modul
/// <c>fertigungsplanung</c> (<see cref="FruehereKennung"/>); Fertigungsaufträge und Plantafel kommen in eigene Module.
/// </summary>
public sealed class RessourcenModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "ressourcen";

    /// <summary>Frühere Kennung (Schema und Rechtepräfix bis v2026.12.1); bestehende Installationen ziehen beim Migrieren um.</summary>
    public const string FruehereKennung = "fertigungsplanung";

    /// <summary>Stammdaten-Schicht; implementiert den Kern-Betriebskalender.</summary>
    public ModuleManifest Manifest { get; } = new(Kennung, "Ressourcen", "0.1.0", [], RessourcenBerechtigungen.Alle, RessourcenBerechtigungen.Rollen)
    {
        Schicht = Kernel.Modules.Schicht.Stammdaten,
        FruehereKennungen = [FruehereKennung],
        Transaktionscodes =
        [
            new("CR01", "Arbeitsplätze", RessourcenBerechtigungen.ArbeitsplatzSehen),
            new("CR02", "Arbeitsplatz ändern", RessourcenBerechtigungen.ArbeitsplatzSehen),
            new("OP4A", "Gruppen und Schichtmodelle", RessourcenBerechtigungen.StammdatenSehen),
            new("SCAL", "Betriebskalender", RessourcenBerechtigungen.KalenderSehen),
            new("CM01", "Kapazitätsübersicht", RessourcenBerechtigungen.ArbeitsplatzSehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<RessourcenDbContext>();
        services.AddScoped<IDemodaten, RessourcenDemodaten>();
        // Öffentlicher Vertrag für andere Module (z. B. Kalkulation): Arbeitsplätze mit Satz.
        services.AddScoped<IArbeitsplatzAuskunft, ArbeitsplatzAuskunft>();
        // Kern-Schnittstelle für Arbeitstage (Fristen, Termine) anderer Module.
        services.AddScoped<IBetriebskalender, Betriebskalender>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/ressourcen").WithTags("Ressourcen");

        // Ohne Datenbank nutzbar: Bundesländer und Feiertagsvorschlag eines Jahres (optional mit Landesfeiertagen).
        api.MapGet("/feiertage/bundeslaender", () => Results.Ok(Bundeslaender.Alle)).Berechtigung(RessourcenBerechtigungen.KalenderSehen);
        api.MapGet("/feiertage/vorschlag", (int? jahr, string? bundesland, bool? heiligabendSilvester) =>
            FeiertagsParameter.Lesen(jahr, bundesland) is { Fehler: { } fehler }
                ? fehler
                : Results.Ok(Feiertage.Vorschlag(jahr!.Value, FeiertagsParameter.Land(bundesland), heiligabendSilvester ?? false)))
            .Berechtigung(RessourcenBerechtigungen.KalenderSehen);

        var gespeichert = api.MapGroup("").ErfordertDatenbankUndMandant();
        gespeichert.MapStammdaten();
        gespeichert.MapArbeitsplaetze();
        gespeichert.MapKapazitaet();
    }
}

/// <summary>Berechtigungen des Moduls Ressourcen und ihre Verteilung auf die mitgelieferten Rollen (Konzept Benutzerverwaltung 2.3).</summary>
public static class RessourcenBerechtigungen
{
    public const string ArbeitsplatzSehen = "ressourcen.arbeitsplatz.sehen";
    public const string ArbeitsplatzAnlegen = "ressourcen.arbeitsplatz.anlegen";
    public const string ArbeitsplatzAendern = "ressourcen.arbeitsplatz.aendern";
    public const string ArbeitsplatzLoeschen = "ressourcen.arbeitsplatz.loeschen";
    public const string SaetzeSehen = RessourcenFeldrechte.SaetzeSehen;
    public const string StammdatenSehen = "ressourcen.stammdaten.sehen";
    public const string StammdatenAendern = "ressourcen.stammdaten.aendern";
    public const string KalenderSehen = "ressourcen.kalender.sehen";
    public const string KalenderAendern = "ressourcen.kalender.aendern";

    private const string Arbeitsplaetze = "Arbeitsplätze";

    /// <summary>JSON-Felder, die nur mit <see cref="SaetzeSehen"/> ausgegeben werden (Feldfilter).</summary>
    public static IReadOnlyList<string> SatzFelder { get; } = ["kostenstelle", "maschinenstundensatzEuro", "lohnstundensatzEuro", "stundensatzEuro"];

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(ArbeitsplatzSehen, "Arbeitsplätze und Kapazität anzeigen", Arbeitsplaetze, AmTerminal: true),
        new(ArbeitsplatzAnlegen, "Arbeitsplätze anlegen", Arbeitsplaetze, Voraussetzt: [ArbeitsplatzSehen]),
        new(ArbeitsplatzAendern, "Arbeitsplätze ändern", Arbeitsplaetze, Voraussetzt: [ArbeitsplatzSehen]),
        new(ArbeitsplatzLoeschen, "Arbeitsplätze löschen", Arbeitsplaetze, Voraussetzt: [ArbeitsplatzSehen]),
        new(SaetzeSehen, "Maschinen-, Lohn- und Gesamtstundensatz, Kostenstelle sehen", Arbeitsplaetze, IstFeld: true, Felder: SatzFelder),
        new(StammdatenSehen, "Gruppen und Schichtmodelle anzeigen", "Gruppen und Schichtmodelle"),
        new(StammdatenAendern, "Gruppen und Schichtmodelle pflegen", "Gruppen und Schichtmodelle", Voraussetzt: [StammdatenSehen]),
        new(KalenderSehen, "Betriebskalender und Feiertagsvorschlag anzeigen", "Betriebskalender", AmTerminal: true),
        new(KalenderAendern, "Betriebskalender pflegen", "Betriebskalender", Voraussetzt: [KalenderSehen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [ArbeitsplatzSehen, SaetzeSehen, StammdatenSehen, KalenderSehen],
        [Systemrollen.Arbeitsvorbereitung] = [ArbeitsplatzSehen, ArbeitsplatzAnlegen, ArbeitsplatzAendern, ArbeitsplatzLoeschen, SaetzeSehen, StammdatenSehen, StammdatenAendern, KalenderSehen, KalenderAendern],
        [Systemrollen.Werker] = [ArbeitsplatzSehen, KalenderSehen],
        [Systemrollen.NurLesen] = [ArbeitsplatzSehen, StammdatenSehen, KalenderSehen],
    };
}
