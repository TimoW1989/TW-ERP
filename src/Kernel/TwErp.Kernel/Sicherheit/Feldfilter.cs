using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace TwErp.Kernel.Sicherheit;

/// <summary>
/// Feldfilter (Konzept Benutzerverwaltung 3.2): Antworten unter <c>/api/&lt;modul&gt;</c> verlieren alle JSON-Felder
/// aus <see cref="Berechtigung.Felder"/> der Feldberechtigungen dieses Moduls, die der Benutzer nicht hat – in jeder
/// Tiefe, ganz (kein <c>null</c>, keine 0). Serverseitig an einer Stelle, damit kein Endpunkt es vergessen kann.
/// Zusätzlich modulübergreifend (Regel R8): Eigenschaften mit <see cref="FeldrechtAttribute"/> – sensible Felder in
/// Vertrags-records – fallen unter jeder Route weg, wenn dem Benutzer die Feldberechtigung des liefernden Moduls fehlt.
/// </summary>
public static class Feldfilter
{
    /// <summary>Feldberechtigungen, die dem Benutzer der laufenden Serialisierung fehlen (null = keine Typfilterung).</summary>
    private static readonly AsyncLocal<IReadOnlySet<string>?> Fehlend = new();

    private static readonly ConditionalWeakTable<JsonSerializerOptions, JsonSerializerOptions> MitFeldrechten = new();

    /// <summary>Feldfilter für alle Endpunkte dieser Gruppe (der Host legt ihn um alle Modul- und Kern-Endpunkte).</summary>
    public static TBuilder MitFeldfilter<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (kontext, next) => await FilternAsync(kontext.HttpContext, await next(kontext)));

    /// <summary>Modulkennung aus dem Pfad (<c>/api/kalkulation/…</c> → <c>kalkulation</c>), sonst null.</summary>
    public static string? Modul(PathString pfad)
    {
        var teile = (pfad.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        return teile.Length >= 2 && teile[0] == "api" ? teile[1] : null;
    }

    /// <summary>JSON-Feldnamen, die der aktuelle Benutzer in Antworten dieses Moduls nicht sehen darf.</summary>
    public static async Task<IReadOnlySet<string>> VerborgeneFelderAsync(HttpContext http, string? modul)
    {
        ArgumentNullException.ThrowIfNull(http);
        var katalog = http.RequestServices.GetService<Berechtigungskatalog>();
        var felder = katalog?.Alle.Where(b => b.IstFeld && b.Modul == modul && b.Felder is { Count: > 0 }).ToList() ?? [];
        if (felder.Count == 0)
        {
            return new HashSet<string>();
        }
        var rechte = await http.RequestServices.GetRequiredService<IBerechtigungen>().SchluesselAsync(http.RequestAborted);
        return felder.Where(b => !rechte.Contains(b.Schluessel)).SelectMany(b => b.Felder!).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Entfernt die Felder aus einem JSON-Baum (Objekte und Arrays in jeder Tiefe).</summary>
    public static void Entfernen(JsonNode? knoten, IReadOnlySet<string> felder)
    {
        ArgumentNullException.ThrowIfNull(felder);
        switch (knoten)
        {
            case JsonObject objekt:
                foreach (var name in objekt.Select(p => p.Key).Where(felder.Contains).ToList())
                {
                    objekt.Remove(name);
                }
                foreach (var (_, wert) in objekt)
                {
                    Entfernen(wert, felder);
                }
                break;
            case JsonArray liste:
                foreach (var wert in liste)
                {
                    Entfernen(wert, felder);
                }
                break;
        }
    }

    private static async Task<object?> FilternAsync(HttpContext http, object? ergebnis)
    {
        var (wert, status) = ergebnis switch
        {
            null or string or ProblemDetails => (null, 0),
            IResult r when r is IValueHttpResult { Value: { } v and not ProblemDetails and not string } => (v, (r as IStatusCodeHttpResult)?.StatusCode ?? StatusCodes.Status200OK),
            IResult => (null, 0),
            { } o => (o, StatusCodes.Status200OK),
        };
        if (wert is null)
        {
            return ergebnis;
        }
        var verborgen = await VerborgeneFelderAsync(http, Modul(http.Request.Path));
        var fehlend = await FehlendeFeldrechteAsync(http);
        if (verborgen.Count == 0 && fehlend.Count == 0)
        {
            return ergebnis;
        }

        var optionen = http.RequestServices.GetRequiredService<IOptions<HttpJsonOptions>>().Value.SerializerOptions;
        var knoten = Serialisieren(wert, optionen, fehlend);
        Entfernen(knoten, verborgen);
        if (ergebnis!.GetType().GetProperty("Location")?.GetValue(ergebnis) is string ort)
        {
            http.Response.Headers.Location = ort;
        }
        return Results.Json(knoten, optionen, statusCode: status);
    }

    /// <summary>Feldberechtigungen aller Module, die der aktuelle Benutzer nicht hat (für <see cref="FeldrechtAttribute"/>).</summary>
    public static async Task<IReadOnlySet<string>> FehlendeFeldrechteAsync(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        var felder = http.RequestServices.GetService<Berechtigungskatalog>()?.Alle.Where(b => b.IstFeld).Select(b => b.Schluessel).ToList() ?? [];
        if (felder.Count == 0)
        {
            return new HashSet<string>();
        }
        var rechte = await http.RequestServices.GetRequiredService<IBerechtigungen>().SchluesselAsync(http.RequestAborted);
        return felder.Where(f => !rechte.Contains(f)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Feldberechtigung, die dem Benutzer für dieses Feld einer Zeile fehlt; null = er darf es sehen. Dieselben zwei Regeln wie bei der
    /// Ausgabe (Feldname im Manifest des Moduls, <see cref="FeldrechtAttribute"/> am record).
    /// </summary>
    public static async Task<string?> FehlendesFeldrechtAsync(HttpContext http, Type zeile, string feld)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(zeile);
        var modul = Modul(http.Request.Path);
        var noetig = (http.RequestServices.GetService<Berechtigungskatalog>()?.Alle ?? [])
            .Where(b => b.IstFeld && b.Modul == modul && b.Felder?.Contains(feld, StringComparer.OrdinalIgnoreCase) == true)
            .Select(b => b.Schluessel)
            .Concat(zeile.GetProperty(feld, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.GetCustomAttribute<FeldrechtAttribute>() is { } recht ? [recht.Schluessel] : [])
            .ToList();
        if (noetig.Count == 0)
        {
            return null;
        }
        var rechte = await http.RequestServices.GetRequiredService<IBerechtigungen>().SchluesselAsync(http.RequestAborted);
        return noetig.FirstOrDefault(s => !rechte.Contains(s));
    }

    /// <summary>
    /// Serialisiert ohne die Eigenschaften, deren <see cref="FeldrechtAttribute"/> in <paramref name="fehlend"/> steht
    /// (ganz weggelassen, wie beim namensbasierten Filter).
    /// </summary>
    public static JsonNode? Serialisieren(object wert, JsonSerializerOptions optionen, IReadOnlySet<string> fehlend)
    {
        ArgumentNullException.ThrowIfNull(wert);
        ArgumentNullException.ThrowIfNull(optionen);
        var vorher = Fehlend.Value;
        Fehlend.Value = fehlend;
        try
        {
            return JsonSerializer.SerializeToNode(wert, wert.GetType(), MitFeldrechten.GetValue(optionen, Ableiten));
        }
        finally
        {
            Fehlend.Value = vorher;
        }
    }

    private static JsonSerializerOptions Ableiten(JsonSerializerOptions basis) =>
        new(basis) { TypeInfoResolver = (basis.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver()).WithAddedModifier(Feldrechte) };

    private static void Feldrechte(JsonTypeInfo typ)
    {
        if (typ.Kind != JsonTypeInfoKind.Object)
        {
            return;
        }
        foreach (var eigenschaft in typ.Properties)
        {
            if (eigenschaft.AttributeProvider is not MemberInfo m || m.GetCustomAttribute<FeldrechtAttribute>() is not { } recht)
            {
                continue;
            }
            var bisher = eigenschaft.ShouldSerialize;
            eigenschaft.ShouldSerialize = (o, v) => Fehlend.Value?.Contains(recht.Schluessel) != true && (bisher?.Invoke(o, v) ?? true);
        }
    }
}
