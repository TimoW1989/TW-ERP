using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Ressourcen.Contracts;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kalkulation.Persistenz;
using TwErp.Kernel.Data;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation;

public sealed class KalkulationModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "kalkulation";

    /// <summary>
    /// Vorgaben-Schicht; nutzt den Vertrag des Moduls Ressourcen optional (Arbeitsplätze und Sätze, Verwendungsnachweis).
    /// </summary>
    public ModuleManifest Manifest { get; } = new(Kennung, "Kalkulation", "0.1.0", [], KalkulationBerechtigungen.Alle, KalkulationBerechtigungen.Rollen)
    {
        Schicht = Schicht.Vorgaben,
        Nutzt = ["ressourcen"],
        Nummernkreise = [new(KalkulationNummernbestand.Kreis, "Kalkulationen", "{N}")],
        Transaktionscodes =
        [
            new("KA01", "Kalkulation anlegen", KalkulationBerechtigungen.Anlegen),
            new("KA02", "Kalkulation ändern", KalkulationBerechtigungen.Sehen),
            new("KA03", "Kalkulation anzeigen", KalkulationBerechtigungen.Sehen),
            new("KA11", "Schnittwerte", KalkulationBerechtigungen.SchnittwerteSehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        // Der Rechenkern selbst ist reine Fachlogik; gespeichert wird im Schema "kalkulation".
        services.AddModulDbContext<KalkulationDbContext>();
        // Migration M4: Schnappschuss „Regelwerk 1“ für den Altbestand beim Start (abschaltbar: Kalkulation:AltbestandBeimStart).
        services.AddHostedService<AltbestandSchnappschuesse>();
        services.AddScoped<IDemodaten, KalkulationDemodaten>();
        services.AddScoped<INummernkreisBestand, KalkulationNummernbestand>();
        // Erweiterungspunkt des Moduls Ressourcen: Arbeitsplatz in Kalkulationen verwendet → nicht löschbar.
        services.AddScoped<IArbeitsplatzverwendung, KalkulationArbeitsplatzverwendung>();

        // Detailkalkulation: jeder Elementtyp ist ein Plug-in (IBearbeitungselement). Weitere Technologien
        // (Fräsen, Sägen …) registrieren hier oder in einem eigenen Modul zusätzliche Typen; der Katalog sammelt alle.
        foreach (var typ in Elementkatalog.Standardtypen())
        {
            services.AddSingleton(typ);
        }
        services.AddSingleton(sp => new Elementkatalog(sp.GetServices<IBearbeitungselement>()));
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/kalkulation").WithTags("Kalkulation");

        // Sätze, Zuschläge, Gewinn und Kosten entfernt der Feldfilter ohne details.sehen (KalkulationBerechtigungen.Details).
        api.MapPost("/berechnen", (Kalkulationsauftrag auftrag) => Ausfuehren(() => Rechenkern.Berechne(auftrag)))
            .Berechtigung(KalkulationBerechtigungen.Sehen);

        // Losgrößen kommen aus der Abfrage (?losgroessen=1&losgroessen=10), der Auftrag aus dem Body;
        // zwei Body-Parameter kann Minimal API nicht binden.
        api.MapPost("/staffel", (Kalkulationsauftrag auftrag, [FromQuery] int[] losgroessen) =>
            Ausfuehren(() => Rechenkern.Staffel(auftrag, losgroessen)))
            .Berechtigung(KalkulationBerechtigungen.Sehen);

        api.MapGet("/beispiel", (int? losgroesse) =>
            Ausfuehren(() => Rechenkern.Berechne(Beispielkalkulation.Konsole(losgroesse ?? 50))))
            .Berechtigung(KalkulationBerechtigungen.Sehen);

        // Eingaben des Beispielteils als Vorlage für die Oberfläche (ohne Datenbank).
        api.MapGet("/beispiel/auftrag", () => Results.Ok(Beispielkalkulation.Konsole()))
            .Berechtigung(KalkulationBerechtigungen.Sehen);

        api.MapGet("/beispiel/staffel", () =>
            Ausfuehren(() => Rechenkern.Staffel(Beispielkalkulation.Konsole(), [1, 10, 50, 100, 500])))
            .Berechtigung(KalkulationBerechtigungen.Sehen);

        // Gespeicherte Kalkulationen je Mandant: GET/POST /api/kalkulation, GET/PUT/DELETE /api/kalkulation/{id}.
        api.MapGespeicherteKalkulationen();

        // Detailkalkulation: /detail/stamm, /detail/berechnen, Detail je Arbeitsgang, Schnittwerte, Bausteinbibliothek.
        api.MapDetailkalkulation();
    }

    private static IResult Ausfuehren<T>(Func<T> berechnung)
    {
        try
        {
            return Results.Ok(berechnung());
        }
        catch (ArgumentException ex)
        {
            return Results.Problem(title: "Kalkulation nicht möglich", detail: ex.Message.Split(" (Parameter")[0], statusCode: StatusCodes.Status400BadRequest);
        }
    }
}

/// <summary>Berechtigungen der Kalkulation und ihre Verteilung auf die mitgelieferten Rollen (Konzept Benutzerverwaltung 2.3).</summary>
public static class KalkulationBerechtigungen
{
    public const string Sehen = "kalkulation.kalkulation.sehen";
    public const string Anlegen = "kalkulation.kalkulation.anlegen";
    public const string Aendern = "kalkulation.kalkulation.aendern";
    public const string Loeschen = "kalkulation.kalkulation.loeschen";
    public const string Details = "kalkulation.details.sehen";
    public const string SchnittwerteSehen = "kalkulation.schnittwerte.sehen";
    public const string SchnittwerteAendern = "kalkulation.schnittwerte.aendern";
    public const string VorlagenSehen = "kalkulation.vorlagen.sehen";
    public const string VorlagenAendern = "kalkulation.vorlagen.aendern";

    private const string Kalkulationen = "Kalkulationen";

    /// <summary>
    /// JSON-Felder, die nur mit <see cref="Details"/> ausgegeben werden (Feldfilter, in jeder Tiefe). Sichtbar bleiben
    /// Belegwerte: Preis je Preiseinheit, Positionswert, Verkaufspreis, Angebotswert separater Einmalkosten.
    /// </summary>
    public static IReadOnlyList<string> DetailFelder { get; } =
    [
        "stundensatzEuro", "stammsatzEuro", "zuschlaege", "schema", "materialkosten", "fertigungskosten", "herstellkosten",
        "herstellkostenJeStueck", "selbstkosten", "kostenJeStueck", "materialeinzelkostenJeStueck",
        "maschinensatzEuro", "lohnsatzEuro", "ruestlohnsatzEuro", "energieBetriebEuro", "energieBereitschaftEuro",
        "verbrauchJeStueckEuro", "preisEuro", "mindestpreisEuro", "transportEuro", "betragEuro", "zuschlagProzent",
        "zuschlagEuro", "ruestkosten", "laufkosten", "verbrauchskosten", "fremdkosten", "kostenJeLos", "kostenweg",
        "stammMaschinensatzEuro", "stammLohnsatzEuro", "stammEnergieBetriebEuro", "stammEnergieBereitschaftEuro",
    ];

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(Sehen, "Kalkulationen anzeigen und rechnen", Kalkulationen),
        new(Anlegen, "Kalkulationen anlegen", Kalkulationen, Voraussetzt: [Sehen, Details]),
        new(Aendern, "Kalkulationen ändern (auch Detailkalkulation)", Kalkulationen, Voraussetzt: [Sehen, Details]),
        new(Loeschen, "Kalkulationen löschen", Kalkulationen, Voraussetzt: [Sehen, Details]),
        new(Details, "Sätze, Zuschläge, Gewinn und Kosten sehen", Kalkulationen, IstFeld: true, Felder: DetailFelder),
        new(SchnittwerteSehen, "Schnittwerte anzeigen", "Schnittwerte"),
        new(SchnittwerteAendern, "Schnittwerte ändern, Richtwerte übernehmen", "Schnittwerte", Voraussetzt: [SchnittwerteSehen]),
        new(VorlagenSehen, "Bausteinbibliothek anzeigen", "Bausteine"),
        new(VorlagenAendern, "Bausteine anlegen und löschen", "Bausteine", Voraussetzt: [VorlagenSehen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [Sehen, Anlegen, Aendern, Loeschen, Details, SchnittwerteSehen, SchnittwerteAendern, VorlagenSehen, VorlagenAendern],
        [Systemrollen.Arbeitsvorbereitung] = [Sehen, SchnittwerteSehen, SchnittwerteAendern, VorlagenSehen],
        [Systemrollen.Vertrieb] = [Sehen],
        [Systemrollen.NurLesen] = [Sehen, SchnittwerteSehen, VorlagenSehen],
    };
}
