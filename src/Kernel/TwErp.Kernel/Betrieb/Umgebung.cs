using Microsoft.Extensions.Configuration;

namespace TwErp.Kernel.Betrieb;

/// <summary>
/// Betriebsumgebung einer Installation (<c>Umgebung:Kennung</c> = <c>prod</c> | <c>dev</c>), siehe
/// docs/konzepte/installation-betrieb.md 2. Ohne Kennung läuft der Host als Entwicklung bzw. Testversion:
/// keine Umgebungsmarke, Cookie- und Data-Protection-Namen wie bisher. Dev ist nicht ASP.NET <c>Development</c>.
/// </summary>
/// <param name="Kennung"><c>prod</c>, <c>dev</c> oder null (Entwicklung/Testversion).</param>
/// <param name="Name">Anzeigename in der ShellBar (<c>Umgebung:Name</c>, Standard PROD bzw. DEV).</param>
/// <param name="Partner">Die andere Umgebung derselben Installation für die Umgebungswahl der Anmeldeseite, sonst null.</param>
public sealed record UmgebungOptionen(string? Kennung, string? Name, UmgebungPartner? Partner = null)
{
    public const string Prod = "prod";

    public const string Dev = "dev";

    public static UmgebungOptionen Ohne { get; } = new(null, null);

    /// <summary>Mit Kennung ist die Installation eine Prod- oder Dev-Umgebung: Umgebungsmarke wird geprüft.</summary>
    public bool IstInstallation => Kennung is not null;

    /// <summary>Präfix der Cookies: <c>twerp</c> (Prod, Entwicklung) bzw. <c>twerp-dev</c>.</summary>
    public string CookiePraefix => Kennung is null or Prod ? "twerp" : "twerp-" + Kennung;

    /// <summary>Sitzungscookie, z. B. <c>twerp.sitzung</c> oder <c>twerp-dev.sitzung</c>.</summary>
    public string SitzungsCookie => CookiePraefix + ".sitzung";

    /// <summary>Cookie der Gerätekopplung (Werker-Terminal, später).</summary>
    public string GeraeteCookie => CookiePraefix + ".geraet";

    /// <summary>Data-Protection-<c>ApplicationName</c>: <c>TW-ERP</c> bzw. <c>TW-ERP-prod</c>/<c>TW-ERP-dev</c>.</summary>
    public string DataProtectionName => Kennung is null ? "TW-ERP" : "TW-ERP-" + Kennung;

    public static UmgebungOptionen Lesen(IConfiguration konfiguration)
    {
        ArgumentNullException.ThrowIfNull(konfiguration);
        var kennung = konfiguration["Umgebung:Kennung"]?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(kennung))
        {
            return Ohne;
        }
        if (kennung is not (Prod or Dev))
        {
            throw new InvalidOperationException($"Umgebung:Kennung '{kennung}' ist unbekannt; erlaubt sind '{Prod}' und '{Dev}'.");
        }
        var name = konfiguration["Umgebung:Name"] is { Length: > 0 } n ? n : kennung.ToUpperInvariant();
        return new UmgebungOptionen(kennung, name, UmgebungPartner.Lesen(konfiguration, kennung));
    }
}

/// <summary>
/// Andere Umgebung derselben Installation (<c>Umgebung:Partner:Adresse</c>, optional <c>Umgebung:Partner:Name</c>),
/// gesetzt von <c>twerp-betrieb</c>. Die Anmeldeseite verweist nur auf deren Anmeldeseite: keine Sitzung, kein
/// Cookie und kein Benutzername wandern über die Umgebungsgrenze.
/// </summary>
/// <param name="Kennung">Immer die jeweils andere: <c>dev</c> für Prod, <c>prod</c> für Dev.</param>
/// <param name="Name">Anzeigename, Standard DEV bzw. PROD.</param>
/// <param name="Adresse">Startadresse der anderen Umgebung im Browser (http/https, ohne Anmeldedaten, Abfrage und Anker).</param>
public sealed record UmgebungPartner(string Kennung, string Name, Uri Adresse)
{
    /// <summary>Null ohne Adresse; eine ungültige Adresse bricht den Start ab (wie eine unbekannte Kennung).</summary>
    public static UmgebungPartner? Lesen(IConfiguration konfiguration, string eigeneKennung)
    {
        ArgumentNullException.ThrowIfNull(konfiguration);
        if (konfiguration["Umgebung:Partner:Adresse"]?.Trim() is not { Length: > 0 } text)
        {
            return null;
        }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var adresse)
            || adresse.Scheme is not ("http" or "https")
            || adresse.UserInfo.Length > 0 || adresse.Query.Length > 0 || adresse.Fragment.Length > 0)
        {
            throw new InvalidOperationException($"Umgebung:Partner:Adresse '{text}' ist ungültig; erwartet z. B. 'http://dev.twerp.localhost:5200'.");
        }
        var kennung = eigeneKennung == UmgebungOptionen.Prod ? UmgebungOptionen.Dev : UmgebungOptionen.Prod;
        var name = konfiguration["Umgebung:Partner:Name"] is { Length: > 0 } n ? n.Trim() : kennung.ToUpperInvariant();
        return new UmgebungPartner(kennung, name, adresse);
    }
}
