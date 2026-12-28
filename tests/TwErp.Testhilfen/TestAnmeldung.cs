using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

namespace TwErp.Testhilfen;

/// <summary>
/// Anmeldeschema „Test“: <c>X-Test-Rolle: Kalkulator</c> (Schlüssel der mitgelieferten Rolle aus den Manifesten, ohne Datenbank)
/// oder <c>X-Test-Berechtigungen: a,b</c>; Mandant aus <c>X-Mandant</c> (Standard 900); feste Benutzer-Id.
/// Ohne X-Test-* reicht es an das Cookie-Schema weiter (so bleibt 401 testbar und die echte Anmeldung nutzbar).
/// </summary>
public sealed class TestAnmeldung(IOptionsMonitor<AuthenticationSchemeOptions> optionen, ILoggerFactory log, UrlEncoder encoder, Berechtigungskatalog katalog)
    : AuthenticationHandler<AuthenticationSchemeOptions>(optionen, log, encoder)
{
    public const string RolleKopf = "X-Test-Rolle";
    public const string BerechtigungenKopf = "X-Test-Berechtigungen";
    public const string MandantKopf = "X-Mandant";

    /// <summary>Anmeldename statt „test“, für Regeln, die eine zweite Person verlangen; dazu gehört eine eigene Benutzer-Id.</summary>
    public const string NameKopf = "X-Test-Name";

    /// <summary>Benutzer-Id des Testbenutzers (gibt es nicht in der Datenbank).</summary>
    public static readonly Guid BenutzerId = new("7e570000-0000-4000-8000-000000000001");

    public static bool HatTestkopf(Microsoft.AspNetCore.Http.HttpRequest anfrage) =>
        anfrage.Headers.ContainsKey(RolleKopf) || anfrage.Headers.ContainsKey(BerechtigungenKopf);

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        IEnumerable<string> schluessel;
        var rolle = Request.Headers[RolleKopf].ToString();
        if (rolle.Length > 0)
        {
            if (!Systemrollen.Alle.Contains(rolle))
            {
                return Task.FromResult(AuthenticateResult.Fail($"Unbekannte Rolle {rolle}"));
            }
            schluessel = katalog.Rolle(rolle);
        }
        else
        {
            schluessel = Request.Headers[BerechtigungenKopf].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        var mandant = Request.Headers[MandantKopf].ToString() is { Length: > 0 } m ? m.Trim() : Mandant.DemoNummer;
        var claims = new List<Claim>
        {
            new(TwClaims.Benutzer, (Request.Headers[NameKopf].ToString() is { Length: > 0 } name ? new Guid(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)).AsSpan(0, 16)) : BenutzerId).ToString()),
            new(TwClaims.Anmeldename, Request.Headers[NameKopf].ToString() is { Length: > 0 } anmeldename ? anmeldename : "test"),
            new(TwClaims.Name, rolle.Length > 0 ? $"Test {rolle}" : "Test"),
            new(TwClaims.Mandant, mandant),
            new(TwClaims.Art, Sitzungsarten.Buero),
        };
        claims.AddRange(schluessel.Select(s => new Claim(TwClaims.Berechtigung, s)));
        if (rolle.Length > 0)
        {
            claims.Add(new Claim(TwClaims.Rolle, rolle));
        }
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Anmeldeschemas.Test, TwClaims.Anmeldename, null));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Anmeldeschemas.Test)));
    }
}

/// <summary>Einbau des Test-Schemas in eine <see cref="WebApplicationFactory{TEntryPoint}"/> und Clients je Rolle.</summary>
public static class TestAnmeldungErweiterungen
{
    /// <summary>Schema „Test“ als Standard; ohne X-Test-* weiter an das Cookie-Schema.</summary>
    public static IWebHostBuilder MitTestAnmeldung(this IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestAnmeldung>(Anmeldeschemas.Test, o =>
                o.ForwardDefaultSelector = http => TestAnmeldung.HatTestkopf(http.Request) ? null : Anmeldeschemas.Cookie);
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = Anmeldeschemas.Test;
                o.DefaultAuthenticateScheme = Anmeldeschemas.Test;
                o.DefaultChallengeScheme = Anmeldeschemas.Test;
                o.DefaultForbidScheme = Anmeldeschemas.Test;
            });
        });
    }

    /// <summary>Client als mitgelieferte Rolle (z. B. <see cref="Systemrollen.Administrator"/>), optional in einem anderen Mandanten.</summary>
    public static HttpClient Als<T>(this WebApplicationFactory<T> factory, string rolle, string? mandant = null)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAnmeldung.RolleKopf, rolle);
        if (mandant is not null)
        {
            client.DefaultRequestHeaders.Add(TestAnmeldung.MandantKopf, mandant);
        }
        return client;
    }

    /// <summary>Wie <see cref="Als"/>, aber als eine andere Person als alle übrigen Testclients.</summary>
    public static HttpClient AlsZweite<T>(this WebApplicationFactory<T> factory, string rolle, string name = "zweite")
        where T : class
    {
        var client = factory.Als(rolle, "900");
        client.DefaultRequestHeaders.Add(TestAnmeldung.NameKopf, name);
        return client;
    }

    /// <summary>Client mit genau diesen Berechtigungen (leer = angemeldet ohne Berechtigung).</summary>
    public static HttpClient MitBerechtigungen<T>(this WebApplicationFactory<T> factory, params string[] schluessel)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAnmeldung.BerechtigungenKopf, schluessel.Length == 0 ? "," : string.Join(',', schluessel));
        return client;
    }
}

/// <summary>
/// Host ohne Datenbank, unabhängig von lokalen User Secrets: so laufen die Tests auch in der CI. Anmeldung über das
/// Test-Schema; <c>Anmeldung:OhneDatenbank = Gesperrt</c>, damit nicht der Gast die Tests grün macht.
/// </summary>
public class OhneDatenbankFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ConfigureAppConfiguration((_, konfiguration) => konfiguration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:TwErp"] = "",
            ["Anmeldung:OhneDatenbank"] = "Gesperrt",
            ["Anmeldung:AnmeldungenJeMinute"] = "0",
        }));
        builder.MitTestAnmeldung();
    }
}
