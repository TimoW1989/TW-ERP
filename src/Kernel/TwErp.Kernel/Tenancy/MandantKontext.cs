using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kernel.Tenancy;

/// <summary>Der Mandant, in dessen Namen die aktuelle Anfrage arbeitet.</summary>
public interface IMandantKontext
{
    /// <summary>Mandantennummer, z. B. "900"; leer, wenn niemand angemeldet ist und nichts gesetzt wurde.</summary>
    string Nummer { get; }
}

/// <summary>
/// Mandant je Anfrage (scoped): der aktive Mandant der Sitzung (Claim <c>mandant</c> im Cookie).
/// Der Client kann ihn nicht frei wählen; Wechsel nur über <c>POST /api/system/ich/mandant</c>.
/// Hintergrundarbeiten (Seeder) setzen den Mandanten ausdrücklich mit <see cref="Setze"/>.
/// </summary>
public sealed partial class MandantKontext(IHttpContextAccessor? http = null) : IMandantKontext
{
    private string? _gesetzt;

    public string Nummer => _gesetzt ?? AusSitzung ?? "";

    /// <summary>Mandant aus der Sitzung, auch wenn er ungültig ist (nur das Test-Schema kann das erzeugen).</summary>
    public string? AusSitzung => http?.HttpContext?.User.FindFirst(TwClaims.Mandant)?.Value;

    /// <summary>Setzt den Mandanten für diesen Scope, unabhängig von der Sitzung.</summary>
    public void Setze(string nummer)
    {
        if (!IstGueltig(nummer))
        {
            throw new ArgumentException($"Ungültige Mandantennummer '{nummer}'.", nameof(nummer));
        }
        _gesetzt = nummer;
    }

    /// <summary>1 bis 10 Ziffern oder Buchstaben.</summary>
    public static bool IstGueltig(string? nummer) => nummer is not null && Nummernformat().IsMatch(nummer);

    [GeneratedRegex("^[0-9A-Za-z]{1,10}$")]
    private static partial Regex Nummernformat();
}

/// <summary>Liest Mandanten aus dem Mandantenstamm (Schema <c>kern</c>).</summary>
public interface IMandantVerzeichnis
{
    Task<Mandant?> FindeAsync(string nummer, CancellationToken ct = default);

    Task<IReadOnlyList<Mandant>> AlleAsync(CancellationToken ct = default);
}
