using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Ereignisse;

namespace TwErp.Kernel.Data.Ereignisse;

/// <summary>
/// Zeile im Ausgangsbuch <c>&lt;schema&gt;.ausgang</c> (Outbox): geschrieben in derselben Transaktion wie die fachliche
/// Änderung, zugestellt vom <see cref="Ereigniszusteller"/>. Nicht mandantengefiltert (der Zusteller liest alle Mandanten),
/// der Mandant steht in der Zeile und wird zum Systemkontext des Behandlers.
/// </summary>
public sealed class Ausgangsereignis
{
    public Guid Id { get; set; }

    public string Art { get; set; } = "";

    public int Version { get; set; }

    public string MandantNummer { get; set; } = "";

    public DateTimeOffset Zeit { get; set; }

    public string Ausloeser { get; set; } = "";

    /// <summary>Ereignis-record als JSON (camelCase, Enums als Text).</summary>
    public string Daten { get; set; } = "{}";

    public DateTimeOffset? ZugestelltAm { get; set; }

    public int Versuche { get; set; }

    public DateTimeOffset NaechsterVersuch { get; set; }

    /// <summary>Letzter Fehler (Typ und Meldung, ohne Ereignisdaten).</summary>
    public string? Fehler { get; set; }

    /// <summary>Nach <c>Ereignisse:MaxVersuche</c> Fehlversuchen: Totliste, keine weitere Zustellung.</summary>
    public bool Tot { get; set; }
}

/// <summary>Eingangsbuch <c>&lt;schema&gt;.eingang</c>: welcher Behandler welches Ereignis schon verarbeitet hat (Idempotenz).</summary>
public sealed class Eingangsereignis
{
    public Guid EreignisId { get; set; }

    public string Behandler { get; set; } = "";

    public string MandantNummer { get; set; } = "";

    public DateTimeOffset Zeit { get; set; }
}

/// <summary>Serialisierung der Ereignisdaten im Ausgangsbuch.</summary>
public static class Ereignisjson
{
    public static JsonSerializerOptions Optionen { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };
}

/// <summary>Ausgangsbuch eines Schemas für den Zusteller (je <see cref="ModulDbContext"/> eines, registriert mit dem Kontext).</summary>
public interface IAusgangsbuch
{
    string Schema { get; }

    /// <summary>
    /// Fällige Zeilen in einer Transaktion gesperrt (<c>FOR UPDATE SKIP LOCKED</c>, damit ein zweiter Zusteller sie überspringt);
    /// <paramref name="zustellen"/> liefert je Zeile null (zugestellt) oder den Fehler. Ergebnis: Zahl der zugestellten Zeilen.
    /// </summary>
    Task<(int Zugestellt, int Fehlgeschlagen)> BearbeitenAsync(DateTimeOffset jetzt, int hoechstens, int maxVersuche, Func<Ausgangsereignis, Task<string?>> zustellen, CancellationToken ct);

    /// <summary>Löscht zugestellte Zeilen vor <paramref name="ausgangBis"/> und Eingangszeilen vor <paramref name="eingangBis"/>.</summary>
    Task AufraeumenAsync(DateTimeOffset ausgangBis, DateTimeOffset eingangBis, CancellationToken ct);
}

internal sealed class Ausgangsbuch<TContext>(TContext db) : IAusgangsbuch
    where TContext : ModulDbContext
{
    public string Schema => db.Schema;

    public async Task<(int Zugestellt, int Fehlgeschlagen)> BearbeitenAsync(
        DateTimeOffset jetzt, int hoechstens, int maxVersuche, Func<Ausgangsereignis, Task<string?>> zustellen, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Schemaname aus Modulkennung und geprüftem Präfix (a-z, 0-9, _), Werte als Parameter.
        var sql = "SELECT * FROM \"" + db.Schema + "\".ausgang WHERE zugestellt_am IS NULL AND NOT tot AND naechster_versuch <= {0} "
            + "ORDER BY zeit, id LIMIT {1} FOR UPDATE SKIP LOCKED";
        var faellig = await db.Ausgang
            .FromSqlRaw(sql, jetzt, hoechstens)
            .AsNoTracking()
            .ToListAsync(ct);
        var (gut, schlecht) = (0, 0);
        foreach (var e in faellig)
        {
            var fehler = await zustellen(e);
            if (fehler is null)
            {
                await db.Ausgang.Where(x => x.Id == e.Id).ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.ZugestelltAm, jetzt)
                    .SetProperty(x => x.Versuche, e.Versuche + 1)
                    .SetProperty(x => x.Fehler, (string?)null), ct);
                gut++;
                continue;
            }
            var versuche = e.Versuche + 1;
            var warten = TimeSpan.FromSeconds(Math.Min(Math.Pow(2, versuche), 3600));
            await db.Ausgang.Where(x => x.Id == e.Id).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Versuche, versuche)
                .SetProperty(x => x.Fehler, fehler.Length > 2000 ? fehler[..2000] : fehler)
                .SetProperty(x => x.NaechsterVersuch, jetzt + warten)
                .SetProperty(x => x.Tot, versuche >= maxVersuche), ct);
            schlecht++;
        }
        await transaktion.CommitAsync(ct);
        return (gut, schlecht);
    }

    public async Task AufraeumenAsync(DateTimeOffset ausgangBis, DateTimeOffset eingangBis, CancellationToken ct)
    {
        await db.Ausgang.Where(x => x.ZugestelltAm != null && x.ZugestelltAm < ausgangBis).ExecuteDeleteAsync(ct);
        await db.Eingang.Where(x => x.Zeit < eingangBis).ExecuteDeleteAsync(ct);
    }
}

/// <summary>
/// Basis für idempotente Ereignisbehandler mit Eingangsbuch im eigenen Schema: <see cref="VerarbeitenAsync"/> ändert nur
/// über <see cref="Db"/> (ohne <c>SaveChangesAsync</c>); Änderungen und Eingangszeile werden gemeinsam gespeichert. Ein
/// zweites Zustellen desselben Ereignisses bleibt ohne Wirkung.
/// </summary>
public abstract class Ereignisbehandler<T, TDb>(TDb db) : IEreignisbehandler<T>
    where T : IEreignis
    where TDb : ModulDbContext
{
    protected TDb Db => db;

    /// <summary>Kennung im Eingangsbuch; Standard der Typname (stabil halten, sonst wird erneut verarbeitet).</summary>
    protected virtual string Name => GetType().FullName is { Length: <= 200 } n ? n : GetType().Name;

    public async Task BehandelnAsync(T ereignis, Ereigniskontext kontext, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(kontext);
        if (await db.Eingang.AnyAsync(x => x.EreignisId == kontext.Id && x.Behandler == Name, ct))
        {
            return;
        }
        await VerarbeitenAsync(ereignis, kontext, ct);
        db.Eingang.Add(new Eingangsereignis { EreignisId = kontext.Id, Behandler = Name, MandantNummer = kontext.Mandant, Zeit = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
    }

    protected abstract Task VerarbeitenAsync(T ereignis, Ereigniskontext kontext, CancellationToken ct);
}
