using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Auslesen;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain;
using TwErp.Dms.Persistenz;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Data;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Dms;

/// <summary>
/// Dokumente mit Versionen an einem Objekt (docs/konzepte/dokumente.md). Plattformmodul: Es kennt kein Fachmodul; welche Objekte es gibt und wer
/// sie sehen darf, melden die Fachmodule über <see cref="IDokumentobjekt"/>.
/// </summary>
public sealed class DmsModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "dms";

    public ModuleManifest Manifest { get; } = new(Kennung, "Dokumente", "0.1.0", [], DmsBerechtigungen.Alle, DmsBerechtigungen.Rollen)
    {
        Schicht = Schicht.Plattform,
        Automatiken = [DmsAutomatiken.Auslesen],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<DmsDbContext>();
        services.AddSingleton(sp => DmsOptionen.Lesen(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped<IDemodaten, DmsDemodaten>();
        services.AddScoped<Dokumentzugriff>();
        services.AddScoped<IDokumente, Dokumentauskunft>();
        services.AddScoped<Dokumentablage>();
        services.AddScoped<IDokumentablage>(sp => sp.GetRequiredService<Dokumentablage>());
        services.AddSingleton(sp => Ausleseoptionen.Lesen(sp.GetRequiredService<IConfiguration>()));
        services.AddSingleton<ILeseprozess, Leseprozess>();
        services.AddSingleton<Lesespeicher>();
        services.AddScoped<Schriftfeldvorlagen>();
        services.AddScoped<Zeichnungsauslesung>();
        services.AddScoped<IZeichnungsauslesung>(sp => sp.GetRequiredService<Zeichnungsauslesung>());
        services.AddScoped<IMailauslesung>(sp => sp.GetRequiredService<Zeichnungsauslesung>());
        services.AddScoped<Dokumenteingang>();
        services.AddScoped<IDokumenteingang>(sp => sp.GetRequiredService<Dokumenteingang>());
        services.AddHostedService<Eingangsputz>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/dms").WithTags("Dokumente");
        // Ohne Datenbank: was angenommen wird, damit die Oberfläche es vor dem Übertragen sagen kann.
        api.MapGet("/stamm", (DmsOptionen optionen) => Results.Ok(new { optionen.MaxMegabyte, Dateitypen.Endungen, Arten = Ablageregeln.Waehlbar.Select(a => a.ToString()) })).Berechtigung(DmsBerechtigungen.Sehen);
        api.MapGroup("").ErfordertDatenbankUndMandant().MapDokumente();
    }
}

/// <summary>Automatiken des Moduls, je Mandant abschaltbar (SM36).</summary>
internal static class DmsAutomatiken
{
    public static AutomatikDefinition Auslesen { get; } = new("dms.zeichnung.auslesen", "Zeichnungen auslesen",
        "Liest Zeichnungsnummer, Index, Benennung, Werkstoff und weitere Angaben aus PDF, Scan und STEP und schlägt sie vor. Übernommen wird nur, was jemand bestätigt; aus Bestätigungen merkt sich das System die Lage des Schriftfelds je Kunde.",
        Automatikstufe.Vorschlagen);
}

/// <summary>Berechtigungen des Moduls. Sie wirken immer nur zusammen mit dem Recht am Objekt, an dem das Dokument hängt.</summary>
public static class DmsBerechtigungen
{
    public const string Sehen = "dms.dokument.sehen";
    public const string Ablegen = "dms.dokument.ablegen";

    /// <summary>Entfernen (Kennzeichen mit Grund) und entfernte Dokumente ansehen.</summary>
    public const string Entfernen = "dms.dokument.entfernen";

    private const string Gruppe = "Dokumente";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(Sehen, "Dokumente ansehen und herunterladen (nur an Objekten, die man sehen darf)", Gruppe, AmTerminal: true),
        new(Ablegen, "Dokumente und neue Versionen ablegen, Dokumentart ändern", Gruppe, Voraussetzt: [Sehen]),
        new(Entfernen, "Dokumente mit Grund entfernen, entfernte ansehen", Gruppe, Voraussetzt: [Sehen, Ablegen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [Sehen, Ablegen, Entfernen],
        [Systemrollen.Arbeitsvorbereitung] = [Sehen, Ablegen, Entfernen],
        [Systemrollen.Vertrieb] = [Sehen, Ablegen],
        [Systemrollen.Vertriebsleitung] = [Sehen, Ablegen],
        [Systemrollen.Meister] = [Sehen, Ablegen],
        [Systemrollen.Werker] = [Sehen],
        [Systemrollen.Pruefmittelbeauftragter] = [Sehen, Ablegen],
        [Systemrollen.Werkzeugverwalter] = [Sehen, Ablegen],
        [Systemrollen.Qualitaet] = [Sehen, Ablegen],
        [Systemrollen.NurLesen] = [Sehen],
    };
}
