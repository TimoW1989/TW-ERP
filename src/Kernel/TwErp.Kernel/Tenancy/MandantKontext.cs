using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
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

/// <summary>Kennzeichen eines Systemlaufs im Scope (Hintergrundarbeit ohne Sitzung): Name für Protokoll und Ereignisse.</summary>
public sealed class Systemlauf
{
    /// <summary>„system“ bzw. „system (Zweck)“; null außerhalb eines Systemkontexts.</summary>
    public string? Name { get; internal set; }
}

/// <summary>
/// Systemkontext für Hintergrundarbeit (Ereigniszusteller, Fristenwächter, später Importe): eigener Scope mit gesetztem
/// Mandanten und Benutzer „system“, ohne HTTP-Sitzung. Der Mandant stammt aus dem Auftrag bzw. Ereignis und ist nie leer –
/// ohne gültigen Mandanten gibt es keinen Systemkontext (Zielmodell „Hintergrund ohne Mandant“).
/// </summary>
public static class Systemkontext
{
    public const string Benutzername = "system";

    private const string Automatikanfang = Benutzername + " (Automatik ";

    /// <summary>
    /// Neuer Scope, in dem die Automatik <paramref name="automatik"/> handelt (Leitplanke F16). Ihre Kennung steht im Benutzernamen
    /// „system (Automatik …)“ und damit an jeder Protokollzeile; <see cref="AutomatikAus"/> liest sie zurück.
    /// </summary>
    public static AsyncServiceScope AlsAutomatik(IServiceProvider dienste, string mandant, string automatik)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(automatik);
        return Beginnen(dienste, mandant, $"Automatik {automatik}");
    }

    /// <summary>Kennung der Automatik aus dem Benutzernamen einer Protokollzeile; null, wenn keine Automatik gehandelt hat.</summary>
    public static string? AutomatikAus(string? benutzername) =>
        benutzername is not null && benutzername.StartsWith(Automatikanfang, StringComparison.Ordinal) && benutzername.EndsWith(')')
            ? benutzername[Automatikanfang.Length..^1]
            : null;

    /// <summary>Neuer Scope im Namen des Mandanten; der Aufrufer gibt ihn frei.</summary>
    public static AsyncServiceScope Beginnen(IServiceProvider dienste, string mandant, string? zweck = null)
    {
        ArgumentNullException.ThrowIfNull(dienste);
        if (!MandantKontext.IstGueltig(mandant))
        {
            throw new ArgumentException($"Hintergrundarbeit braucht einen gültigen Mandanten (erhalten: '{mandant}').", nameof(mandant));
        }
        var scope = dienste.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<MandantKontext>().Setze(mandant);
        if (scope.ServiceProvider.GetService<Systemlauf>() is { } lauf)
        {
            lauf.Name = zweck is null ? Benutzername : $"{Benutzername} ({zweck})";
        }
        return scope;
    }
}
