using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TwErp.Druck.Persistenz;

/// <summary>Einheitliche Fehlerantworten (ProblemDetails, deutsch) und Sichern mit Konflikterkennung.</summary>
internal static class Antworten
{
    public static IResult NichtGefunden(string was, Guid id) =>
        Results.Problem(title: $"{was} nicht gefunden", detail: $"{was} {id} gibt es für diesen Mandanten nicht.", statusCode: StatusCodes.Status404NotFound);

    public static IResult Konflikt(string was, int? aktuelleVersion) =>
        Results.Problem(
            title: $"{was} wurde inzwischen geändert",
            detail: aktuelleVersion is { } v
                ? $"{was} wurde inzwischen von jemand anderem geändert (aktuelle Version {v}). Neu laden und die Änderung erneut vornehmen."
                : $"{was} wurde gleichzeitig geändert oder gelöscht. Neu laden und die Änderung erneut vornehmen.",
            statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = aktuelleVersion });

    /// <summary>400 mit allen Feldfehlern (<c>errors</c>) und einem lesbaren Gesamttext (<c>detail</c>).</summary>
    public static IResult Ungueltig(string was, IReadOnlyDictionary<string, string> fehler) =>
        Results.ValidationProblem(
            fehler.ToDictionary(f => f.Key, f => new[] { f.Value }),
            detail: string.Join(" ", fehler.Values),
            title: $"{was} ungültig");

    /// <summary>Name des eindeutigen Index, den das Sichern verletzt hat; null bei anderen Fehlern.</summary>
    public static string? DoppelterSchluessel(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } p ? p.ConstraintName ?? "" : null;

    /// <summary>Sichert; null bei Erfolg, 409 bei veralteter Version. Ein doppelter Schlüssel geht an den Aufrufer (<see cref="DoppelterSchluessel"/>).</summary>
    public static async Task<IResult?> SichernAsync(DbContext db, string was, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt(was, null);
        }
    }

    /// <summary>Setzt die gelesene Version als Kriterium für UPDATE … WHERE version = @alt und zählt hoch.</summary>
    public static void NaechsteVersion<T>(DbContext db, T eintrag, int gelesen)
        where T : class, IVersioniert
    {
        db.Entry(eintrag).Property(e => e.Version).OriginalValue = gelesen;
        eintrag.Version = gelesen + 1;
    }
}

/// <summary>Pflegesatz mit Version für die Konflikterkennung.</summary>
internal interface IVersioniert
{
    /// <summary>Steigt mit jeder Änderung um 1.</summary>
    int Version { get; set; }
}
