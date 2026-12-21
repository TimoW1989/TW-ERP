using Microsoft.Extensions.Configuration;

namespace TwErp.Kernel.Betrieb;

/// <summary>
/// Betriebsumgebung einer Installation (<c>Umgebung:Kennung</c> = <c>prod</c> | <c>dev</c>), siehe
/// docs/konzepte/installation-betrieb.md 2. Ohne Kennung läuft der Host als Entwicklung bzw. Testversion:
/// keine Umgebungsmarke, Cookie- und Data-Protection-Namen wie bisher. Dev ist nicht ASP.NET <c>Development</c>.
/// </summary>
/// <param name="Kennung"><c>prod</c>, <c>dev</c> oder null (Entwicklung/Testversion).</param>
/// <param name="Name">Anzeigename in der ShellBar (<c>Umgebung:Name</c>, Standard PROD bzw. DEV).</param>
public sealed record UmgebungOptionen(string? Kennung, string? Name)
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
        return new UmgebungOptionen(kennung, name);
    }
}
