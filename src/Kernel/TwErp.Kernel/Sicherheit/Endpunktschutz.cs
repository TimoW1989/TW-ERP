using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Sicherheit;

/// <summary>Namen der Claims im Sitzungscookie. Berechtigungen stehen nie im Cookie.</summary>
public static class TwClaims
{
    public const string Benutzer = "benutzer";
    public const string Anmeldename = "anmeldename";
    public const string Name = "name";
    public const string Mandant = "mandant";
    public const string Art = "art";
    public const string Beginn = "beginn";
    public const string Stempel = "stempel";
    public const string Geprueft = "geprueft";

    /// <summary>Rollenname, nur von den Schemas Test und Gast angenommen; sonst stehen Rollen in der Datenbank.</summary>
    public const string Rolle = "rolle";

    /// <summary>Nur von den Schemas Test und Gast angenommen (siehe <see cref="IBerechtigungen"/>).</summary>
    public const string Berechtigung = "berechtigung";
}

/// <summary>Anmeldeschemas. Test liegt ausschließlich in <c>tests/</c>; der Name steht hier, weil der Kern ihn erkennen muss.</summary>
public static class Anmeldeschemas
{
    public const string Cookie = "twerp";
    public const string Gast = "Gast";
    public const string Test = "Test";

    /// <summary>Schemas, deren Principal seine Berechtigungen selbst mitbringt (ohne Datenbank).</summary>
    public static bool BringtBerechtigungenMit(string? schema) => schema is Gast or Test;
}

/// <summary>Sitzungsarten.</summary>
public static class Sitzungsarten
{
    public const string Buero = "buero";
    public const string Werker = "werker";
    public const string Gast = "gast";
}

/// <summary>Endpunkt verlangt diese Berechtigung (mehrere Einträge: alle nötig).</summary>
public sealed record BerechtigungMetadata(string Schluessel);

/// <summary>
/// Endpunkt prüft diese Berechtigung selbst, abhängig vom Inhalt der Anfrage (z. B. nur, wenn Zuschläge geändert werden);
/// fehlt sie dann, antwortet er mit <see cref="Endpunktschutz.KeineBerechtigung"/>. Ersetzt keine der drei Schutzarten.
/// </summary>
public sealed record InhaltsberechtigungMetadata(string Schluessel);

/// <summary>Endpunkt ist ohne Anmeldung erreichbar.</summary>
public sealed class AnonymMetadata
{
    public static AnonymMetadata Instanz { get; } = new();
}

/// <summary>Endpunkt verlangt nur eine Anmeldung, keine bestimmte Berechtigung.</summary>
public sealed class NurAngemeldetMetadata
{
    public static NurAngemeldetMetadata Instanz { get; } = new();
}

/// <summary>
/// Endpunkt, den jeder offene Browser regelmäßig von selbst abfragt (Zähler, Hinweise). Das ist keine Tätigkeit des Benutzers: die
/// gleitende Sitzungsdauer läuft weiter ab, sonst endete die Sitzung an einem verlassenen Arbeitsplatz nie.
/// </summary>
public sealed class HintergrundabfrageMetadata
{
    public static HintergrundabfrageMetadata Instanz { get; } = new();
}

/// <summary>Anforderung „Berechtigung vorhanden“; geprüft von <see cref="BerechtigungsHandler"/>.</summary>
public sealed class BerechtigungAnforderung(string schluessel) : IAuthorizationRequirement
{
    public string Schluessel { get; } = schluessel;
}

/// <summary>Wirksame Berechtigungen der aktuellen Anfrage (scoped).</summary>
public interface IBerechtigungen
{
    /// <summary>Alle wirksamen Schlüssel im aktiven Mandanten; leer ohne Anmeldung.</summary>
    Task<IReadOnlySet<string>> SchluesselAsync(CancellationToken ct = default);

    Task<bool> HatAsync(string schluessel, CancellationToken ct = default);

    /// <summary>Der angemeldete Benutzer ist dem aktiven Mandanten zugeordnet (Test und Gast: immer).</summary>
    Task<bool> MandantZugeordnetAsync(CancellationToken ct = default);
}

/// <summary>Der angemeldete Benutzer, z. B. für Protokolle. Ohne HTTP-Kontext (Seeder, Start): „system“.</summary>
public interface IAktuellerBenutzer
{
    Guid? Id { get; }

    string Name { get; }
}

/// <summary>Rolle mit ihren wirksamen Schlüsseln.</summary>
public sealed record Rolleninfo(string Name, IReadOnlySet<string> Schluessel);

/// <summary>Aktiver Benutzer des Mandanten mit seinen Rollen (keine Anmeldedaten).</summary>
public sealed record Personeninfo(Guid Id, string Name, IReadOnlyList<string> Rollen)
{
    /// <summary>Womit Protokolle die Person nennen (<see cref="IAktuellerBenutzer.Name"/>).</summary>
    public string Anmeldename { get; init; } = "";

    /// <summary>Durchwahl für Belege.</summary>
    public string? Telefon { get; init; }

    public string? EMail { get; init; }
}

/// <summary>Rollen und Personen des aktiven Mandanten, damit Module Zuständige wählen können, ohne die Benutzerverwaltung zu kennen.</summary>
public interface IBenutzerverzeichnis
{
    /// <summary>Rollennamen des angemeldeten Benutzers; leer ohne Sitzung.</summary>
    Task<IReadOnlyList<string>> MeineRollenAsync(CancellationToken ct = default);

    /// <summary>Alle Rollen der Installation nach Name.</summary>
    Task<IReadOnlyList<Rolleninfo>> RollenAsync(CancellationToken ct = default);

    /// <summary>Aktive Benutzer des Mandanten nach Name.</summary>
    Task<IReadOnlyList<Personeninfo>> PersonenAsync(CancellationToken ct = default);
}

/// <summary>Schutz an Endpunkt oder Gruppe: genau eines von Berechtigung, Anonym, NurAngemeldet (Architekturtest).</summary>
public static class Endpunktschutz
{
    /// <summary>Verlangt die Berechtigung; mehrere Aufrufe verlangen alle.</summary>
    public static TBuilder Berechtigung<TBuilder>(this TBuilder builder, string schluessel)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schluessel);
        return builder
            .RequireAuthorization(p => p.RequireAuthenticatedUser().AddRequirements(new BerechtigungAnforderung(schluessel)))
            .WithMetadata(new BerechtigungMetadata(schluessel));
    }

    /// <summary>Zusätzlich zur Schutzart: der Endpunkt prüft diese Berechtigung selbst, je nach Inhalt der Anfrage.</summary>
    public static TBuilder PrueftSelbst<TBuilder>(this TBuilder builder, string schluessel)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schluessel);
        return builder.WithMetadata(new InhaltsberechtigungMetadata(schluessel));
    }

    /// <summary>Ohne Anmeldung erreichbar.</summary>
    public static TBuilder Anonym<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AllowAnonymous().WithMetadata(AnonymMetadata.Instanz);

    /// <summary>Jeder angemeldete Benutzer.</summary>
    public static TBuilder NurAngemeldet<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization().WithMetadata(NurAngemeldetMetadata.Instanz);

    /// <summary>Regelmäßige Abfrage im Hintergrund: verlängert die Sitzung nicht (zusätzlich zur Schutzart).</summary>
    public static TBuilder Hintergrundabfrage<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(HintergrundabfrageMetadata.Instanz);

    /// <summary>Handler und Antwortformen (401/403 als ProblemDetails) registrieren.</summary>
    public static IServiceCollection AddEndpunktschutz(this IServiceCollection services)
    {
        services.AddScoped<IAuthorizationHandler, BerechtigungsHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemAntwortHandler>();
        services.AddScoped<IAktuellerBenutzer, AktuellerBenutzer>();
        return services;
    }

    /// <summary>401 als ProblemDetails.</summary>
    public static Task NichtAngemeldetAsync(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        return Results.Problem(title: "Nicht angemeldet", detail: "Bitte anmelden.", statusCode: StatusCodes.Status401Unauthorized).ExecuteAsync(http);
    }

    /// <summary>403 als ProblemDetails; mit Schlüssel samt Bezeichnung, falls bekannt.</summary>
    public static Task KeineBerechtigungAsync(HttpContext http, string? schluessel = null, string? detail = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        return KeineBerechtigung(http.RequestServices, schluessel, detail).ExecuteAsync(http);
    }

    /// <summary>403 als Ergebnis eines Endpunkts, der eine Berechtigung selbst prüft (<see cref="PrueftSelbst"/>).</summary>
    public static IResult KeineBerechtigung(IServiceProvider dienste, string? schluessel, string? detail = null)
    {
        ArgumentNullException.ThrowIfNull(dienste);
        var katalog = dienste.GetService<Berechtigungskatalog>();
        var bezeichnung = schluessel is null ? null : katalog?.Finde(schluessel)?.Bezeichnung ?? schluessel;
        return Results.Problem(
            title: "Keine Berechtigung",
            detail: detail ?? (bezeichnung is null ? "Für diese Aktion fehlt die Berechtigung." : $"Für „{bezeichnung}“ fehlt die Berechtigung ({schluessel})."),
            statusCode: StatusCodes.Status403Forbidden,
            extensions: schluessel is null ? null : new Dictionary<string, object?> { ["berechtigung"] = schluessel });
    }
}

internal sealed class BerechtigungsHandler(IBerechtigungen berechtigungen) : AuthorizationHandler<BerechtigungAnforderung>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, BerechtigungAnforderung requirement)
    {
        if (context.User.Identity?.IsAuthenticated == true && await berechtigungen.HatAsync(requirement.Schluessel))
        {
            context.Succeed(requirement);
        }
    }
}

/// <summary>Keine Umleitungen: 401 „Nicht angemeldet“, 403 „Keine Berechtigung“ mit dem fehlenden Schlüssel.</summary>
internal sealed class ProblemAntwortHandler : IAuthorizationMiddlewareResultHandler
{
    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Succeeded)
        {
            await next(context);
            return;
        }
        if (authorizeResult.Challenged || context.User.Identity?.IsAuthenticated != true)
        {
            await Endpunktschutz.NichtAngemeldetAsync(context);
            return;
        }
        var fehlend = authorizeResult.AuthorizationFailure?.FailedRequirements.OfType<BerechtigungAnforderung>().FirstOrDefault()?.Schluessel;
        await Endpunktschutz.KeineBerechtigungAsync(context, fehlend);
    }
}

internal sealed class AktuellerBenutzer(IHttpContextAccessor http, Systemlauf? lauf = null) : IAktuellerBenutzer
{
    private ClaimsPrincipal? Principal => http.HttpContext?.User is { Identity.IsAuthenticated: true } p ? p : null;

    public Guid? Id => Guid.TryParse(Principal?.FindFirst(TwClaims.Benutzer)?.Value, out var id) ? id : null;

    public string Name => Principal?.FindFirst(TwClaims.Anmeldename)?.Value ?? lauf?.Name ?? Systemkontext.Benutzername;
}
