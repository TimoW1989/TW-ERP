using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kernel.Listen;

/// <summary>Endpunkt antwortet seitenweise (<see cref="Listenseite{T}"/>); Zeilentyp und Sortierfelder für die Prüfungen.</summary>
public sealed record SeitenweiseMetadata(Type Zeile, IReadOnlyCollection<string> Sortierfelder);

/// <summary>
/// Schutz der Listenendpunkte: Grenzen der <see cref="Listenanfrage"/> (400 am Feld), kein Sortieren nach Feldern, die der
/// Feldfilter dem Benutzer verbirgt (403: schon die Reihenfolge verriete die Werte), und keine Antwort ohne Seitengrenze.
/// </summary>
public static class Listenschutz
{
    /// <summary>
    /// Kennzeichnet und prüft einen Listenendpunkt. <typeparamref name="TZeile"/>: Typ der ausgegebenen Zeile; der Endpunkt nimmt eine
    /// <see cref="Listenanfrage"/> entgegen und liefert eine <see cref="Listenseite{T}"/>.
    /// </summary>
    public static RouteHandlerBuilder Seitenweise<TZeile>(this RouteHandlerBuilder builder, IListensortierung sortierung)
    {
        ArgumentNullException.ThrowIfNull(sortierung);
        return builder.WithMetadata(new SeitenweiseMetadata(typeof(TZeile), sortierung.Felder)).AddEndpointFilter(async (kontext, next) =>
        {
            var anfrage = kontext.Arguments.OfType<Listenanfrage>().Single();
            if (await PruefeAsync(kontext.HttpContext, anfrage, typeof(TZeile), sortierung.Felder) is { } problem)
            {
                return problem;
            }
            var antwort = await next(kontext);
            var begrenzt = antwort switch
            {
                IValueHttpResult { Value: IListenseite s } => s.Anzahl <= s.Groesse && s.Groesse <= Listenanfrage.Hoechstgroesse,
                IStatusCodeHttpResult { StatusCode: >= 400 } => true,
                _ => false,
            };
            return begrenzt ? antwort : throw new InvalidOperationException($"{kontext.HttpContext.Request.Path} antwortet nicht seitenweise.");
        });
    }

    private static async Task<IResult?> PruefeAsync(HttpContext http, Listenanfrage anfrage, Type zeile, IReadOnlyCollection<string> felder)
    {
        var fehler = anfrage.Fehler(felder);
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler.ToDictionary(f => f.Key, f => new[] { f.Value }), title: "Liste nicht möglich", detail: string.Join(" ", fehler.Values));
        }
        return !string.IsNullOrEmpty(anfrage.Sortierung)
            && await Feldfilter.FehlendesFeldrechtAsync(http, zeile, Listenanfrage.Sortierfeld(anfrage.Sortierung).Feld) is { } schluessel
            ? Endpunktschutz.KeineBerechtigung(http.RequestServices, schluessel)
            : null;
    }
}
