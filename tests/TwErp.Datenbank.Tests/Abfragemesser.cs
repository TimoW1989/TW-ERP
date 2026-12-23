using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit.Abstractions;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Misst den Aufwand einer Anfrage an der Datenbank statt an der Uhr: wie viele Befehle sie schickt, wie viele Seiten PostgreSQL dafür liest und wie
/// viele Zeilen es anfasst und liefert. Diese Zahlen hängen nur von Abfrage, Index, Statistik und Datenmenge ab, nicht davon, was der Rechner nebenher tut.
/// </summary>
internal sealed class Abfragemesser(IHttpContextAccessor http) : DbCommandInterceptor
{
    public const string Kopf = "X-Messung";

    private readonly ConcurrentDictionary<string, ConcurrentQueue<(string Sql, NpgsqlParameter[] Parameter)>> _laeufe = new();

    private void Merke(DbCommand befehl)
    {
        if (http.HttpContext?.Request.Headers[Kopf].ToString() is { Length: > 0 } lauf && _laeufe.TryGetValue(lauf, out var befehle))
        {
            befehle.Enqueue((befehl.CommandText, [.. befehl.Parameters.Cast<NpgsqlParameter>().Select(p => p.Clone())]));
        }
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Merke(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Merke(command);
        return new(result);
    }

    /// <summary>
    /// Schickt die lesende Anfrage, sammelt ihre Befehle und führt jeden danach mit <c>EXPLAIN (ANALYZE, BUFFERS)</c> noch einmal aus. Vorher einmal warm laufen lassen,
    /// sonst zählt <see cref="Aufwand.Uebersetzt"/> die erste Übersetzung mit.
    /// </summary>
    public static async Task<Aufwand> MessenAsync(DatenbankFixture db, HttpClient client, Func<HttpClient, Task> anfrage)
    {
        var (befehle, uebersetzt) = await SammelnAsync(db, client, anfrage);
        await using var verbindung = new NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        var plaene = new List<Abfrageplan>();
        foreach (var (sql, parameter) in befehle)
        {
            await using var befehl = new NpgsqlCommand($"EXPLAIN (ANALYZE, BUFFERS, TIMING OFF, FORMAT JSON) {sql}", verbindung);
            befehl.Parameters.AddRange(parameter);
            using var plan = JsonDocument.Parse((string)(await befehl.ExecuteScalarAsync())!);
            var wurzel = plan.RootElement[0].GetProperty("Plan");
            plaene.Add(new(sql, Zahl(wurzel, "Shared Hit Blocks") + Zahl(wurzel, "Shared Read Blocks"), Zahl(wurzel, "Actual Rows"), Angefasst(wurzel), Knoten(wurzel, 0)));
        }
        return new(plaene, uebersetzt);
    }

    /// <summary>Nur die Zahl der Befehle, auch für schreibende Anfragen; ein Stapel von Änderungen zählt einmal.</summary>
    public static async Task<int> ZaehlenAsync(DatenbankFixture db, HttpClient client, Func<HttpClient, Task> anfrage) => (await SammelnAsync(db, client, anfrage)).Befehle.Count;

    private static async Task<(IReadOnlyCollection<(string Sql, NpgsqlParameter[] Parameter)> Befehle, int Uebersetzt)> SammelnAsync(DatenbankFixture db, HttpClient client, Func<HttpClient, Task> anfrage)
    {
        var messer = db.Factory.Services.GetRequiredService<Abfragemesser>();
        var lauf = Guid.NewGuid().ToString("N");
        var befehle = messer._laeufe[lauf] = new();
        client.DefaultRequestHeaders.Add(Kopf, lauf);
        try
        {
            await anfrage(client);
        }
        finally
        {
            client.DefaultRequestHeaders.Remove(Kopf);
            messer._laeufe.TryRemove(lauf, out _);
        }
        return (befehle, Uebersetzungszaehler.Einziger.Je.TryRemove(lauf, out var n) ? n : 0);
    }

    private static long Zahl(JsonElement knoten, string name) => knoten.TryGetProperty(name, out var wert) ? (long)Math.Ceiling(wert.GetDouble()) : 0;

    private static JsonElement.ArrayEnumerator Kinder(JsonElement knoten) => knoten.TryGetProperty("Plans", out var kinder) ? kinder.EnumerateArray() : default;

    /// <summary>Zeilen, die der Plan liest und wieder verwirft oder weitergibt, an den Blättern gezählt.</summary>
    private static long Angefasst(JsonElement knoten) =>
        Kinder(knoten).Any() ? Kinder(knoten).Sum(Angefasst)
            : (Zahl(knoten, "Actual Rows") + Zahl(knoten, "Rows Removed by Filter") + Zahl(knoten, "Rows Removed by Index Recheck")) * Math.Max(1, Zahl(knoten, "Actual Loops"));

    private static string Knoten(JsonElement knoten, int tiefe)
    {
        var text = new StringBuilder().Append(' ', tiefe * 2).Append(knoten.GetProperty("Node Type").GetString());
        foreach (var name in (string[])["Index Name", "Relation Name", "Index Cond", "Filter"])
        {
            if (knoten.TryGetProperty(name, out var wert))
            {
                text.Append(CultureInfo.InvariantCulture, $" | {(wert.ToString() is { Length: > 200 } lang ? lang[..200] + "…" : wert)}");
            }
        }
        text.Append(CultureInfo.InvariantCulture, $" | {Zahl(knoten, "Actual Rows")} Zeilen, {Zahl(knoten, "Rows Removed by Filter")} verworfen, {Zahl(knoten, "Shared Hit Blocks") + Zahl(knoten, "Shared Read Blocks")} Seiten");
        foreach (var kind in Kinder(knoten))
        {
            text.Append('\n').Append(Knoten(kind, tiefe + 1));
        }
        return text.ToString();
    }
}

internal sealed record Abfrageplan(string Sql, long Seiten, long Geliefert, long Angefasst, string Plan);

internal sealed record Aufwand(IReadOnlyList<Abfrageplan> Plaene, int Uebersetzt)
{
    public int Befehle => Plaene.Count;

    public long Seiten => Plaene.Sum(p => p.Seiten);

    public long Geliefert => Plaene.Sum(p => p.Geliefert);

    public long Angefasst => Plaene.Sum(p => p.Angefasst);

    /// <summary>Die teuersten Abfragen zuerst, damit ein roter Test gleich sagt, woran es liegt.</summary>
    public override string ToString() =>
        $"{Befehle} Befehle, {Seiten} Seiten, {Angefasst} Zeilen angefasst, {Geliefert} geliefert, {Uebersetzt} neu übersetzt\n" + string.Join("\n", Plaene.OrderByDescending(p => p.Seiten).Take(3).Select(p => p.Plan));
}

/// <summary>Vergleicht zwei Anfragen im Wechsel: Was der Rechner nebenher tut, trifft beide gleich.</summary>
internal static class Zeitvergleich
{
    /// <summary>
    /// Verhältnis der kürzesten Zeiten von <paramref name="gemessen"/> zu <paramref name="bezug"/>. Die kürzeste von vielen ist die mit der wenigsten Störung;
    /// der Median wandert unter Last.
    /// </summary>
    public static async Task<double> VerhaeltnisAsync(Func<Task> gemessen, Func<Task> bezug, ITestOutputHelper ausgabe, int runden = 25)
    {
        var (a, b) = (new List<double>(), new List<double>());
        for (var i = 0; i < runden; i++)
        {
            a.Add(await ZeitAsync(gemessen));
            b.Add(await ZeitAsync(bezug));
        }
        ausgabe.WriteLine($"Gemessen: kürzeste {a.Min():0.0} ms, Median {a.Order().ElementAt(runden / 2):0.0} ms; Bezug: kürzeste {b.Min():0.0} ms, Median {b.Order().ElementAt(runden / 2):0.0} ms; Verhältnis {a.Min() / b.Min():0.00}");
        return a.Min() / b.Min();
    }

    private static async Task<double> ZeitAsync(Func<Task> tu)
    {
        var uhr = Stopwatch.StartNew();
        await tu();
        return uhr.Elapsed.TotalMilliseconds;
    }
}

/// <summary>
/// Zählt, wie oft EF für eine gemessene Anfrage eine Abfrage neu übersetzt. Einer für den ganzen Prozess: EF legt sonst je Zähler einen eigenen Dienstsatz an.
/// </summary>
internal sealed class Uebersetzungszaehler : IQueryExpressionInterceptor
{
    public static readonly Uebersetzungszaehler Einziger = new();

    private readonly HttpContextAccessor _http = new();

    public ConcurrentDictionary<string, int> Je { get; } = new();

    public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
    {
        if (_http.HttpContext?.Request.Headers[Abfragemesser.Kopf].ToString() is { Length: > 0 } lauf)
        {
            Je.AddOrUpdate(lauf, 1, (_, n) => n + 1);
        }
        return queryExpression;
    }
}
