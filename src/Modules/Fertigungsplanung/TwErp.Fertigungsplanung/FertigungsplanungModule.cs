using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigungsplanung.Contracts;
using TwErp.Fertigungsplanung.Domain;
using TwErp.Fertigungsplanung.Persistenz;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Fertigungsplanung;

/// <summary>
/// Fertigungsplanung (Arbeitsvorbereitung): Arbeitsplätze und Gruppen, Schichtmodelle, Betriebskalender
/// und die daraus folgende Kapazität. Der Anwender legt seinen Maschinenpark selbst an.
/// </summary>
public sealed class FertigungsplanungModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "fertigungsplanung";

    /// <summary>Stammdaten-Schicht (künftig Modul <c>ressourcen</c>, Backlog 2d); implementiert den Kern-Betriebskalender.</summary>
    public ModuleManifest Manifest { get; } = new(Kennung, "Fertigungsplanung", "0.1.0", [], FertigungsplanungBerechtigungen.Alle, FertigungsplanungBerechtigungen.Rollen)
    {
        Schicht = Kernel.Modules.Schicht.Stammdaten,
        Transaktionscodes =
        [
            new("CR01", "Arbeitsplätze", FertigungsplanungBerechtigungen.ArbeitsplatzSehen),
            new("CR02", "Arbeitsplatz ändern", FertigungsplanungBerechtigungen.ArbeitsplatzSehen),
            new("OP4A", "Gruppen und Schichtmodelle", FertigungsplanungBerechtigungen.StammdatenSehen),
            new("SCAL", "Betriebskalender", FertigungsplanungBerechtigungen.KalenderSehen),
            new("CM01", "Kapazitätsübersicht", FertigungsplanungBerechtigungen.ArbeitsplatzSehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<FertigungsplanungDbContext>();
        services.AddScoped<IDemodaten, FertigungsplanungDemodaten>();
        // Öffentlicher Vertrag für andere Module (z. B. Kalkulation): Arbeitsplätze mit Satz.
        services.AddScoped<IArbeitsplatzAuskunft, ArbeitsplatzAuskunft>();
        // Kern-Schnittstelle für Arbeitstage (Fristen, Termine) anderer Module.
        services.AddScoped<IBetriebskalender, Betriebskalender>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/fertigungsplanung").WithTags("Fertigungsplanung");

        // Ohne Datenbank nutzbar: Bundesländer und Feiertagsvorschlag eines Jahres (optional mit Landesfeiertagen).
        api.MapGet("/feiertage/bundeslaender", () => Results.Ok(Bundeslaender.Alle)).Berechtigung(FertigungsplanungBerechtigungen.KalenderSehen);
        api.MapGet("/feiertage/vorschlag", (int? jahr, string? bundesland, bool? heiligabendSilvester) =>
            FeiertagsParameter.Lesen(jahr, bundesland) is { Fehler: { } fehler }
                ? fehler
                : Results.Ok(Feiertage.Vorschlag(jahr!.Value, FeiertagsParameter.Land(bundesland), heiligabendSilvester ?? false)))
            .Berechtigung(FertigungsplanungBerechtigungen.KalenderSehen);

        var gespeichert = api.MapGroup("").ErfordertDatenbankUndMandant();
        gespeichert.MapStammdaten();
        gespeichert.MapArbeitsplaetze();
        gespeichert.MapKapazitaet();
    }
}

/// <summary>Berechtigungen der Fertigungsplanung und ihre Verteilung auf die mitgelieferten Rollen (Konzept Benutzerverwaltung 2.3).</summary>
public static class FertigungsplanungBerechtigungen
{
    public const string ArbeitsplatzSehen = "fertigungsplanung.arbeitsplatz.sehen";
    public const string ArbeitsplatzAnlegen = "fertigungsplanung.arbeitsplatz.anlegen";
    public const string ArbeitsplatzAendern = "fertigungsplanung.arbeitsplatz.aendern";
    public const string ArbeitsplatzLoeschen = "fertigungsplanung.arbeitsplatz.loeschen";
    public const string SaetzeSehen = FertigungsplanungFeldrechte.SaetzeSehen;
    public const string StammdatenSehen = "fertigungsplanung.stammdaten.sehen";
    public const string StammdatenAendern = "fertigungsplanung.stammdaten.aendern";
    public const string KalenderSehen = "fertigungsplanung.kalender.sehen";
    public const string KalenderAendern = "fertigungsplanung.kalender.aendern";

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
