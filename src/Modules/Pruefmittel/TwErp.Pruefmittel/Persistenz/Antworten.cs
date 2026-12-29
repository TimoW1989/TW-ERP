using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Einheitliche Fehlerantworten (ProblemDetails, deutsch) und Sichern mit Konflikterkennung.</summary>
internal static class Antworten
{
    public static IResult NichtGefunden(string was, string schluessel) =>
        Results.Problem(title: $"{was} nicht gefunden", detail: $"{was} {schluessel} gibt es für diesen Mandanten nicht.", statusCode: StatusCodes.Status404NotFound);

    public static IResult Konflikt(string was, int? aktuelleVersion) =>
        Results.Problem(
            title: $"{was} wurde inzwischen geändert",
            detail: aktuelleVersion is { }
                ? $"{was} wurde inzwischen von jemand anderem geändert. Neu laden und die Änderung erneut vornehmen."
                : $"{was} wurde gleichzeitig geändert oder gelöscht. Neu laden und die Änderung erneut vornehmen.",
            statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = aktuelleVersion });

    public static IResult InVerwendung(string was, string grund, string titel = "wird noch verwendet") =>
        Results.Problem(title: $"{was} {titel}", detail: grund, statusCode: StatusCodes.Status409Conflict);

    /// <summary>400 mit allen Feldfehlern (<c>errors</c>) und einem lesbaren Gesamttext (<c>detail</c>).</summary>
    public static IResult Ungueltig(string was, IReadOnlyDictionary<string, string> fehler) =>
        Results.ValidationProblem(
            fehler.ToDictionary(f => f.Key, f => new[] { f.Value }),
            detail: string.Join(" ", fehler.Values),
            title: $"{was} ungültig");

    public static IResult Ungueltig(string was, string feld, string meldung) =>
        Ungueltig(was, new Dictionary<string, string> { [feld] = meldung });

    /// <summary>
    /// Sichert; liefert null bei Erfolg, sonst 409 (Version veraltet oder noch verwendet) bzw. 400
    /// (eindeutiger Schlüssel schon vergeben, falls die Vorprüfung ein gleichzeitiges Anlegen nicht sah).
    /// </summary>
    public static async Task<IResult?> SichernAsync(DbContext db, string was, string schluesselfeld, string schluesselMeldung, CancellationToken ct)
    {
        try
        {
            return await SichernAsync(db, was, ct);
        }
        catch (DbUpdateException ex) when (DoppelterSchluessel(ex) is not null)
        {
            return Ungueltig(was, schluesselfeld, schluesselMeldung);
        }
    }

    /// <summary>Name des eindeutigen Index, den das Sichern verletzt hat; null bei anderen Fehlern.</summary>
    public static string? DoppelterSchluessel(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } p ? p.ConstraintName ?? "" : null;

    /// <summary>Sichert wie oben, reicht einen doppelten Schlüssel aber an den Aufrufer weiter.</summary>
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
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            return InVerwendung(was, $"{was} wird noch verwendet.");
        }
    }

    /// <summary>Wie eben; zwei, die denselben Satz zugleich anlegen, bekommen denselben Konflikt wie zwei, die ihn zugleich ändern.</summary>
    public static async Task<IResult?> SichernOderKonfliktAsync(DbContext db, string was, CancellationToken ct)
    {
        try
        {
            return await SichernAsync(db, was, ct);
        }
        catch (DbUpdateException ex) when (DoppelterSchluessel(ex) is not null)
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
