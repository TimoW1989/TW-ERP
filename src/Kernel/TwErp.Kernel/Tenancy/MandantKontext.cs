using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace TwErp.Kernel.Tenancy;

/// <summary>Der Mandant, in dessen Namen die aktuelle Anfrage arbeitet.</summary>
public interface IMandantKontext
{
    /// <summary>Mandantennummer, z. B. "900".</summary>
    string Nummer { get; }
}

/// <summary>
/// Mandant je Anfrage (scoped). Vorerst aus dem Header <c>X-Mandant</c>, Standard ist der
/// Demomandant 900. Hintergrundarbeiten (Seeder) setzen den Mandanten ausdrücklich.
/// Später kommt der Mandant aus der Anmeldung.
/// </summary>
public sealed partial class MandantKontext(IHttpContextAccessor? http = null) : IMandantKontext
{
    public const string Header = "X-Mandant";

    private string? _gesetzt;

    public string Nummer => _gesetzt ?? AusHeader() ?? Mandant.DemoNummer;

    /// <summary>Der Header-Wert, falls vorhanden, auch wenn er ungültig ist.</summary>
    public string? HeaderWert
    {
        get
        {
            var werte = http?.HttpContext?.Request.Headers[Header];
            return werte is { Count: > 0 } w ? w.ToString().Trim() : null;
        }
    }

    /// <summary>Setzt den Mandanten für diesen Scope, unabhängig vom Header.</summary>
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

    private string? AusHeader() => HeaderWert is { Length: > 0 } wert ? wert : null;

    [GeneratedRegex("^[0-9A-Za-z]{1,10}$")]
    private static partial Regex Nummernformat();
}

/// <summary>Liest Mandanten aus dem Mandantenstamm (Schema <c>kern</c>).</summary>
public interface IMandantVerzeichnis
{
    Task<Mandant?> FindeAsync(string nummer, CancellationToken ct = default);
}
