using TwErp.Kernel.Betrieb;
using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data.Benutzer;

/// <summary>Einstellungen der Anmeldung (Abschnitt <c>Anmeldung</c>), beim Auflösen gelesen, damit Tests sie überschreiben können.</summary>
/// <param name="GastAktiv">Ohne Datenbank und nur in Development: künstlicher Benutzer „gast“ mit allen Berechtigungen.</param>
/// <param name="Modus"><c>normal</c>, <c>gast</c> oder <c>gesperrt</c> (ohne Datenbank, nicht Gast).</param>
/// <param name="AnmeldungenJeMinute">Ratenbegrenzung der Anmelde-Endpunkte je IP; 0 = aus (Tests).</param>
/// <param name="StempelPruefung">Abstand, in dem Sicherheitsstempel und Aktiv-Kennzeichen geprüft werden.</param>
/// <param name="Einrichtungsdatei">Datei mit dem Einrichtungscode (neben <c>appsettings.Local.json</c>).</param>
/// <param name="EntwicklerPasswort">Nur Development: legt den Systemverwalter <c>entwickler</c> an.</param>
public sealed record AnmeldeOptionen(
    bool GastAktiv,
    string Modus,
    int AnmeldungenJeMinute,
    TimeSpan StempelPruefung,
    string Einrichtungsdatei,
    string? EntwicklerPasswort)
{
    public static readonly TimeSpan SitzungGleitend = TimeSpan.FromHours(8);

    public static readonly TimeSpan SitzungHoechstens = TimeSpan.FromHours(12);

    public static AnmeldeOptionen Lesen(IConfiguration konfiguration, IHostEnvironment umgebung, DatenbankOptionen datenbank)
    {
        ArgumentNullException.ThrowIfNull(konfiguration);
        ArgumentNullException.ThrowIfNull(umgebung);
        ArgumentNullException.ThrowIfNull(datenbank);
        var ohne = konfiguration["Anmeldung:OhneDatenbank"] ?? (umgebung.IsDevelopment() ? "Gast" : "Gesperrt");
        // Gast greift nur ohne Datenbank und nur in Development, egal was konfiguriert ist.
        var gast = !datenbank.IstKonfiguriert && umgebung.IsDevelopment() && string.Equals(ohne, "Gast", StringComparison.OrdinalIgnoreCase);
        return new AnmeldeOptionen(
            gast,
            datenbank.IstKonfiguriert ? "normal" : gast ? "gast" : "gesperrt",
            konfiguration.GetValue("Anmeldung:AnmeldungenJeMinute", 10),
            TimeSpan.FromSeconds(konfiguration.GetValue("Anmeldung:StempelPruefungSekunden", 300)),
            konfiguration["Anmeldung:Einrichtungsdatei"] is { Length: > 0 } datei ? datei : Path.Combine(AppContext.BaseDirectory, "einrichtung.txt"),
            umgebung.IsDevelopment() && konfiguration.GetValue("Anmeldung:Entwickler", true) ? konfiguration["Anmeldung:EntwicklerPasswort"] : null);
    }
}

/// <summary>Registrierung von Anmeldung, Sitzung, Berechtigungen und Benutzerverwaltung.</summary>
public static class BenutzerDienste
{
    public const string AutoSchema = "twerp.auto";

    public const string Ratenpolitik = "anmeldung";

    /// <summary>Sitzungscookie ohne Umgebungskennung (Entwicklung, Prod); Dev: <c>twerp-dev.sitzung</c> (<see cref="UmgebungOptionen"/>).</summary>
    public const string CookieName = "twerp.sitzung";

    public const string CsrfKopf = "X-TW-Anfrage";

    /// <summary>Nach <c>AddKernDatenbank</c> aufrufen: Migrationen laufen kern → benutzer → Module.</summary>
    public static IServiceCollection AddBenutzerverwaltung(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddMemoryCache();
        services.AddSingleton(sp => AnmeldeOptionen.Lesen(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<IHostEnvironment>(), sp.GetRequiredService<DatenbankOptionen>()));
        services.AddSingleton(sp => sp.GetRequiredService<ModuleCatalog>().Berechtigungen);
        services.AddModulDbContext<BenutzerDbContext>();
        services.AddScoped<IDemodaten, BenutzerDemodaten>();
        services.AddScoped<BenutzerStart>();
        services.AddScoped<Anmeldedienst>();
        services.AddScoped<Benutzerverwaltung>();
        services.AddScoped<Mandantenverwaltung>();
        services.AddSingleton<BerechtigungsCache>();
        services.AddSingleton<Sitzungsaenderungen>();
        services.AddScoped<IBerechtigungen, Berechtigungen>();
        services.AddScoped<IBenutzerverzeichnis, Benutzerverzeichnis>();
        services.AddEndpunktschutz();

        services.AddIdentityCore<BenutzerEintrag>(o =>
            {
                o.Password.RequiredLength = 12;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequiredUniqueChars = 1;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                o.Lockout.AllowedForNewUsers = true;
                o.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@";
            })
            .AddUserStore<UserOnlyStore<BenutzerEintrag, BenutzerDbContext, Guid>>()
            .AddSignInManager()
            .AddErrorDescriber<DeutscheIdentityFehler>()
            .AddPasswordValidator<PasswortRegel>();
        services.AddOptions<PasswordHasherOptions>().Configure<IConfiguration>((o, k) =>
        {
            if (k.GetValue<int?>("Anmeldung:HashIterationen") is { } n and > 0)
            {
                o.IterationCount = n;
            }
        });

        // Data-Protection-Schlüssel (Cookie-Verschlüsselung) in benutzer.schluessel, damit Sitzungen einen Neustart überleben.
        // ApplicationName je Umgebung (TW-ERP-prod/TW-ERP-dev), ohne Kennung wie bisher "TW-ERP".
        services.AddDataProtection();
        services.AddOptions<DataProtectionOptions>().Configure<UmgebungOptionen>((o, u) => o.ApplicationDiscriminator = u.DataProtectionName);
        services.AddOptions<KeyManagementOptions>().Configure<IServiceProvider>((o, sp) =>
        {
            if (sp.GetRequiredService<DatenbankOptionen>().IstKonfiguriert)
            {
                o.XmlRepository = new EntityFrameworkCoreXmlRepository<BenutzerDbContext>(sp, sp.GetRequiredService<ILoggerFactory>());
            }
        });

        services.AddAuthentication(AutoSchema)
            .AddPolicyScheme(AutoSchema, "Sitzung oder Gast", o => o.ForwardDefaultSelector = http =>
                http.RequestServices.GetRequiredService<AnmeldeOptionen>().GastAktiv ? Anmeldeschemas.Gast : Anmeldeschemas.Cookie)
            .AddScheme<AuthenticationSchemeOptions, GastHandler>(Anmeldeschemas.Gast, null)
            .AddCookie(Anmeldeschemas.Cookie, o =>
            {
                o.Cookie.Name = CookieName;
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Strict;
                o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                o.ExpireTimeSpan = AnmeldeOptionen.SitzungGleitend;
                o.SlidingExpiration = true;
                o.Events.OnRedirectToLogin = c => Endpunktschutz.NichtAngemeldetAsync(c.HttpContext);
                o.Events.OnRedirectToAccessDenied = c => Endpunktschutz.KeineBerechtigungAsync(c.HttpContext);
                o.Events.OnValidatePrincipal = Sitzung.PruefeAsync;
                o.Events.OnCheckSlidingExpiration = c =>
                {
                    c.ShouldRenew &= !Sitzung.OhneVerlaengerung(c.HttpContext);
                    return Task.CompletedTask;
                };
            });
        // Cookie-Name je Umgebung: Browser trennen Cookies nach Hostname, nicht nach Port – zweite Sicherung neben dem Hostnamen.
        services.AddOptions<CookieAuthenticationOptions>(Anmeldeschemas.Cookie).Configure<UmgebungOptionen>((o, u) => o.Cookie.Name = u.SitzungsCookie);

        services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = (c, _) => new ValueTask(Results.Problem(
                title: "Zu viele Anmeldeversuche", detail: "Bitte eine Minute warten und erneut versuchen.",
                statusCode: StatusCodes.Status429TooManyRequests).ExecuteAsync(c.HttpContext));
            o.AddPolicy(Ratenpolitik, http =>
            {
                var jeMinute = http.RequestServices.GetRequiredService<AnmeldeOptionen>().AnmeldungenJeMinute;
                return jeMinute <= 0
                    ? RateLimitPartition.GetNoLimiter("aus")
                    : RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "?", _ =>
                        new FixedWindowRateLimiterOptions { PermitLimit = jeMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
            });
        });
        return services;
    }

    /// <summary>
    /// Schutz gegen fremde Seiten (CSRF) für alle Nicht-GET unter <c>/api</c>: Kopf <c>X-TW-Anfrage: 1</c>,
    /// <c>Sec-Fetch-Site</c> (falls gesendet) nur same-origin/none, Body nur JSON. Gilt für anonyme Anfragen und
    /// Cookie-/Gast-Sitzungen; andere Schemas (Test) bringen keine Umgebungsanmeldung mit.
    /// </summary>
    public static IApplicationBuilder UseCsrfPruefung(this IApplicationBuilder app) => app.Use(async (http, next) =>
    {
        var anfrage = http.Request;
        if (!HttpMethods.IsGet(anfrage.Method) && !HttpMethods.IsHead(anfrage.Method) && !HttpMethods.IsOptions(anfrage.Method)
            && anfrage.Path.StartsWithSegments("/api")
            && (http.User.Identity is not { IsAuthenticated: true } identitaet || identitaet.AuthenticationType is Anmeldeschemas.Cookie or Anmeldeschemas.Gast))
        {
            var herkunft = anfrage.Headers["Sec-Fetch-Site"].ToString();
            if (anfrage.Headers[CsrfKopf] != "1" || (herkunft.Length > 0 && herkunft is not ("same-origin" or "none")))
            {
                await Results.Problem(
                    title: "Anfrage abgelehnt",
                    detail: $"Schreibende Anfragen brauchen den Kopf {CsrfKopf}: 1 und dieselbe Herkunft.",
                    statusCode: StatusCodes.Status403Forbidden).ExecuteAsync(http);
                return;
            }
            if ((anfrage.ContentLength > 0 || anfrage.Headers.TransferEncoding.Count > 0) && !anfrage.HasJsonContentType())
            {
                await Results.Problem(title: "Nur JSON", detail: "Der Inhalt muss application/json sein.", statusCode: StatusCodes.Status415UnsupportedMediaType).ExecuteAsync(http);
                return;
            }
        }
        await next(http);
    });
}

/// <summary>Claims der Sitzung und ihre Prüfung (Höchstdauer, Sicherheitsstempel, aktiv).</summary>
public static class Sitzung
{
    public static ClaimsPrincipal Erzeuge(BenutzerEintrag benutzer, string mandant, DateTimeOffset beginn, DateTimeOffset jetzt)
    {
        ArgumentNullException.ThrowIfNull(benutzer);
        var identitaet = new ClaimsIdentity(
        [
            new Claim(TwClaims.Benutzer, benutzer.Id.ToString()),
            new Claim(TwClaims.Anmeldename, benutzer.UserName ?? ""),
            new Claim(TwClaims.Name, benutzer.Name),
            new Claim(TwClaims.Mandant, mandant),
            new Claim(TwClaims.Art, Sitzungsarten.Buero),
            new Claim(TwClaims.Beginn, beginn.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
            new Claim(TwClaims.Stempel, benutzer.SecurityStamp ?? ""),
            new Claim(TwClaims.Geprueft, jetzt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        ], Anmeldeschemas.Cookie, TwClaims.Anmeldename, null);
        return new ClaimsPrincipal(identitaet);
    }

    public static DateTimeOffset? Beginn(ClaimsPrincipal principal) => Zeit(principal, TwClaims.Beginn);

    private static DateTimeOffset? Zeit(ClaimsPrincipal principal, string claim) =>
        long.TryParse(principal.FindFirst(claim)?.Value, CultureInfo.InvariantCulture, out var s) ? DateTimeOffset.FromUnixTimeSeconds(s) : null;

    /// <summary>Cookie-Ereignis: Höchstdauer 12 h ab Anmeldung, Stempel und Aktiv-Kennzeichen spätestens alle 5 min, nach einer Änderung am Konto sofort.</summary>
    public static async Task PruefeAsync(CookieValidatePrincipalContext kontext)
    {
        ArgumentNullException.ThrowIfNull(kontext);
        var principal = kontext.Principal;
        if (principal is null)
        {
            return;
        }
        var dienste = kontext.HttpContext.RequestServices;
        var jetzt = dienste.GetRequiredService<TimeProvider>().GetUtcNow();
        var optionen = dienste.GetRequiredService<AnmeldeOptionen>();

        if (Beginn(principal) is not { } beginn || jetzt - beginn > AnmeldeOptionen.SitzungHoechstens)
        {
            await AblehnenAsync(kontext);
            return;
        }
        var id = principal.FindFirst(TwClaims.Benutzer)?.Value;
        if (Zeit(principal, TwClaims.Geprueft) is { } geprueft && jetzt - geprueft < optionen.StempelPruefung && !dienste.GetRequiredService<Sitzungsaenderungen>().NeuPruefen(id, geprueft))
        {
            return;
        }

        var benutzer = await dienste.GetRequiredService<UserManager<BenutzerEintrag>>().FindByIdAsync(id ?? "");
        if (benutzer is null || !benutzer.Aktiv || benutzer.SecurityStamp != principal.FindFirst(TwClaims.Stempel)?.Value)
        {
            await AblehnenAsync(kontext);
            return;
        }
        if (OhneVerlaengerung(kontext.HttpContext))
        {
            return;
        }
        var neu = Erzeuge(benutzer, principal.FindFirst(TwClaims.Mandant)?.Value ?? "", beginn, jetzt);
        kontext.ReplacePrincipal(neu);
        kontext.ShouldRenew = true;
    }

    /// <summary>
    /// Update-Hinweis und <c>.Hintergrundabfrage()</c> (Aufgabenzähler) fragt jeder offene Browser regelmäßig ab. Das gilt nicht als Tätigkeit des Benutzers, sonst liefe
    /// die gleitende Sitzungsdauer an einem verlassenen Arbeitsplatz nie ab. Geprüft wird die Sitzung trotzdem.
    /// </summary>
    internal static bool OhneVerlaengerung(HttpContext http) =>
        http.GetEndpoint()?.Metadata.GetMetadata<HintergrundabfrageMetadata>() is not null
        || http.Request.Path.Equals(Betrieb.Updateendpunkte.Hinweispfad, StringComparison.OrdinalIgnoreCase);

    private static async Task AblehnenAsync(CookieValidatePrincipalContext kontext)
    {
        kontext.RejectPrincipal();
        await kontext.HttpContext.SignOutAsync(Anmeldeschemas.Cookie);
    }
}

/// <summary>Ohne Datenbank in Development: künstlicher Benutzer „gast“, Mandant 900, alle Berechtigungen.</summary>
internal sealed class GastHandler(IOptionsMonitor<AuthenticationSchemeOptions> optionen, ILoggerFactory log, UrlEncoder encoder, Berechtigungskatalog katalog)
    : AuthenticationHandler<AuthenticationSchemeOptions>(optionen, log, encoder)
{
    public const string Anmeldename = "gast";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var claims = new List<Claim>
        {
            new(TwClaims.Benutzer, Guid.Empty.ToString()),
            new(TwClaims.Anmeldename, Anmeldename),
            new(TwClaims.Name, "Gast"),
            new(TwClaims.Mandant, Mandant.DemoNummer),
            new(TwClaims.Art, Sitzungsarten.Gast),
            new(TwClaims.Rolle, Systemrollen.Administrator),
        };
        claims.AddRange(katalog.Rolle(Systemrollen.Administrator).Select(s => new Claim(TwClaims.Berechtigung, s)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Anmeldeschemas.Gast, TwClaims.Anmeldename, null));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Anmeldeschemas.Gast)));
    }
}

/// <summary>Wirksame Berechtigungen einer Anfrage.</summary>
public sealed record WirksameRechte(IReadOnlySet<string> Schluessel, bool Zugeordnet)
{
    public static WirksameRechte Keine { get; } = new(new HashSet<string>(), false);
}

/// <summary>Berechtigungen je (Benutzer, Mandant, Art), höchstens 60 s; jede Änderung an Benutzer oder Rolle leert den Cache.</summary>
public sealed class BerechtigungsCache(IMemoryCache cache) : IDisposable
{
    private CancellationTokenSource _generation = new();

    public async Task<WirksameRechte> HoleAsync(object schluessel, Func<Task<WirksameRechte>> laden)
    {
        ArgumentNullException.ThrowIfNull(laden);
        if (cache.TryGetValue(schluessel, out WirksameRechte? vorhanden) && vorhanden is not null)
        {
            return vorhanden;
        }
        var token = _generation.Token;
        var rechte = await laden();
        using var eintrag = cache.CreateEntry(schluessel);
        eintrag.Value = rechte;
        eintrag.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60);
        eintrag.ExpirationTokens.Add(new CancellationChangeToken(token));
        return rechte;
    }

    public void Leeren()
    {
        var alt = Interlocked.Exchange(ref _generation, new CancellationTokenSource());
        alt.Cancel();
        alt.Dispose();
    }

    public void Dispose() => _generation.Dispose();
}

internal sealed class Berechtigungen(IHttpContextAccessor http, IServiceProvider dienste, Berechtigungskatalog katalog, BerechtigungsCache cache) : IBerechtigungen
{
    private static readonly string[] Systemverwaltung =
        [Kernberechtigungen.BenutzerSehen, Kernberechtigungen.BenutzerAnlegen, Kernberechtigungen.BenutzerAendern,
         Kernberechtigungen.BenutzerLoeschen, Kernberechtigungen.RollenSehen, Kernberechtigungen.RollenAendern];

    private WirksameRechte? _rechte;

    public async Task<IReadOnlySet<string>> SchluesselAsync(CancellationToken ct = default) => (await LadeAsync(ct)).Schluessel;

    public async Task<bool> HatAsync(string schluessel, CancellationToken ct = default) => (await LadeAsync(ct)).Schluessel.Contains(schluessel);

    public async Task<bool> MandantZugeordnetAsync(CancellationToken ct = default) => (await LadeAsync(ct)).Zugeordnet;

    private async Task<WirksameRechte> LadeAsync(CancellationToken ct)
    {
        if (_rechte is not null)
        {
            return _rechte;
        }
        var principal = http.HttpContext?.User;
        if (principal?.Identity is not { IsAuthenticated: true } identitaet)
        {
            return _rechte = WirksameRechte.Keine;
        }
        if (Anmeldeschemas.BringtBerechtigungenMit(identitaet.AuthenticationType))
        {
            return _rechte = new WirksameRechte(principal.FindAll(TwClaims.Berechtigung).Select(c => c.Value).ToHashSet(StringComparer.Ordinal), true);
        }
        if (identitaet.AuthenticationType != Anmeldeschemas.Cookie
            || !Guid.TryParse(principal.FindFirst(TwClaims.Benutzer)?.Value, out var benutzer)
            || principal.FindFirst(TwClaims.Mandant)?.Value is not { Length: > 0 } mandant)
        {
            return _rechte = WirksameRechte.Keine;
        }
        var art = principal.FindFirst(TwClaims.Art)?.Value ?? Sitzungsarten.Buero;
        return _rechte = await cache.HoleAsync((benutzer, mandant, art), () => AusDatenbankAsync(benutzer, mandant, art, ct));
    }

    private async Task<WirksameRechte> AusDatenbankAsync(Guid benutzer, string mandant, string art, CancellationToken ct)
    {
        var db = dienste.GetRequiredService<BenutzerDbContext>();
        var b = await db.Benutzer.AsNoTracking().Where(x => x.Id == benutzer)
            .Select(x => new { x.Aktiv, x.Systemverwalter, x.PasswortWechselNoetig, Zugeordnet = x.Mandanten.Any(m => m.MandantNummer == mandant) })
            .FirstOrDefaultAsync(ct);
        if (b is null || !b.Aktiv || !b.Zugeordnet)
        {
            return WirksameRechte.Keine;
        }
        if (b.PasswortWechselNoetig)
        {
            // Erst das vom Administrator gesetzte Passwort ändern (POST /api/system/ich/passwort), dann wirken die Rollen.
            return new WirksameRechte(new HashSet<string>(), true);
        }

        var rollen = await db.BenutzerRollen.AsNoTracking().Where(r => r.BenutzerId == benutzer && r.MandantNummer == mandant)
            .Select(r => new { r.Rolle!.Name, r.Rolle.Mitgeliefert, Schluessel = r.Rolle.Berechtigungen.Select(x => x.Schluessel).ToList() })
            .ToListAsync(ct);
        // Der Administrator hat alles, was nicht gezielt zu vergeben ist; weitere Rollen kommen immer dazu.
        var schluessel = rollen.SelectMany(r => r.Schluessel).Where(katalog.Enthaelt).ToHashSet(StringComparer.Ordinal);
        if (rollen.Any(r => r.Mitgeliefert && r.Name == Systemrollen.Administrator))
        {
            schluessel.UnionWith(katalog.Rolle(Systemrollen.Administrator));
        }
        if (b.Systemverwalter)
        {
            schluessel.UnionWith(Systemverwaltung);
        }
        if (art == Sitzungsarten.Werker)
        {
            schluessel.RemoveWhere(s => katalog.Finde(s) is not { AmTerminal: true } || s.StartsWith(Kernberechtigungen.Kennung + ".", StringComparison.Ordinal));
        }
        return new WirksameRechte(schluessel, true);
    }
}

/// <summary>Meldungen von Identity auf Deutsch (Feldfehler in SU01 und beim Passwortwechsel).</summary>
internal sealed class DeutscheIdentityFehler : IdentityErrorDescriber
{
    public override IdentityError DefaultError() => new() { Code = nameof(DefaultError), Description = "Unbekannter Fehler." };

    public override IdentityError ConcurrencyFailure() => new() { Code = nameof(ConcurrencyFailure), Description = "Der Benutzer wurde inzwischen geändert. Bitte neu laden." };

    public override IdentityError PasswordMismatch() => new() { Code = nameof(PasswordMismatch), Description = "Das bisherige Passwort ist falsch." };

    public override IdentityError InvalidUserName(string? userName) =>
        new() { Code = nameof(InvalidUserName), Description = "Anmeldename nur aus Buchstaben a–z, Ziffern und - . _ @ (ohne Leerzeichen und Umlaute)." };

    public override IdentityError DuplicateUserName(string userName) => new() { Code = nameof(DuplicateUserName), Description = $"Anmeldename {userName} ist schon vergeben." };

    public override IdentityError PasswordTooShort(int length) => new() { Code = nameof(PasswordTooShort), Description = $"Das Passwort braucht mindestens {length} Zeichen." };

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        new() { Code = nameof(PasswordRequiresUniqueChars), Description = $"Das Passwort braucht mindestens {uniqueChars} verschiedene Zeichen." };
}

/// <summary>Länge statt Komplexität (BSI/NIST): Anmeldename und Produktname dürfen nicht im Passwort stehen.</summary>
internal sealed class PasswortRegel : IPasswordValidator<BenutzerEintrag>
{
    private static readonly string[] Produkt = ["tw-erp", "twerp", "tw erp"];

    public Task<IdentityResult> ValidateAsync(UserManager<BenutzerEintrag> manager, BenutzerEintrag user, string? password)
    {
        var klein = (password ?? "").ToLowerInvariant();
        var name = (user?.UserName ?? "").ToLowerInvariant();
        if ((name.Length >= 3 && klein.Contains(name, StringComparison.Ordinal)) || Produkt.Any(p => klein.Contains(p, StringComparison.Ordinal)))
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswortZuNaheliegend", Description = "Das Passwort darf weder den Anmeldenamen noch „TW-ERP“ enthalten." }));
        }
        return Task.FromResult(IdentityResult.Success);
    }
}
