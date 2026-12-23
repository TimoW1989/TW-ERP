using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kalkulation.Domain.Folgen;
using TwErp.Kalkulation.Persistenz.Fremdleistungen;
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Persistenz.Folgen;

/// <param name="Hinweise">Zeilen, deren Arbeitsplatz oder Fremdleistung nicht mehr wählbar ist.</param>
public sealed record Arbeitsgangfolge(Guid Id, int Version, string Bezeichnung, string? Verfahren, IReadOnlyList<Folgenzeile> Zeilen, IReadOnlyList<string> Hinweise);

public sealed record Folgenliste(IReadOnlyList<Arbeitsgangfolge> Folgen, IReadOnlyList<string> Verfahren);

public sealed record Folgenaenderung(int Version, Folgenangabe? Folge);

/// <summary>
/// Arbeitsgangfolgen (KA14) unter <c>/api/kalkulation/arbeitsgangfolgen</c>. Sie tragen keine Sätze und Preise; lesen darf sie, wer Kalkulationen sieht.
/// </summary>
internal static class FolgenEndpunkte
{
    public static void MapArbeitsgangfolgen(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/arbeitsgangfolgen");
        g.MapGet("", Liste).Berechtigung(KalkulationBerechtigungen.Sehen);
        g.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(KalkulationBerechtigungen.Sehen);
        g.MapPost("", Anlegen).Berechtigung(KalkulationBerechtigungen.FolgeAendern);
        g.MapPut("/{id:guid}", Aendern).Berechtigung(KalkulationBerechtigungen.FolgeAendern);
        g.MapDelete("/{id:guid}", Loeschen).Berechtigung(KalkulationBerechtigungen.FolgeAendern);
    }

    private static async Task<IResult> Liste(KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var folgen = await db.Arbeitsgangfolgen.AsNoTracking().Include(f => f.Zeilen).OrderBy(f => f.Bezeichnung).ToListAsync(ct);
        var stamm = await KalkulationEndpunkte.Stamm(dienste, [.. folgen.SelectMany(f => f.Zeilen).Select(z => z.Arbeitsplatz).OfType<string>().Distinct()], ct);
        var arten = await db.Fremdleistungsarten.AsNoTracking().ToDictionaryAsync(a => a.Kennung, a => a.Gesperrt, StringComparer.Ordinal, ct);
        return Results.Ok(new Folgenliste([.. folgen.Select(f =>
        {
            var zeilen = f.Zeilen.OrderBy(z => z.Position).ToList();
            return new Arbeitsgangfolge(f.Id, f.Version, f.Bezeichnung, f.Verfahren, [.. zeilen.Select(z => z.ZuDomain())],
                [.. zeilen.Select(z => z.Arbeitsplatz is { } p && (!stamm.TryGetValue(p, out var platz) || platz.Gesperrt) ? $"Arbeitsgang {z.Nummer}: Arbeitsplatz {p} ist {(platz is null ? "nicht im Stamm" : "gesperrt")}."
                    : z.FremdArt is { } art && arten.GetValueOrDefault(art, true) ? $"Arbeitsgang {z.Nummer}: Fremdleistung {art} ist gesperrt oder entfallen." : null).OfType<string>()]);
        })], Verfahrensvorschlag.Alle));
    }

    private static async Task<IResult> Aenderungen(Guid id, KalkulationDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Arbeitsgangfolge", id.ToString()), rechte, ct));

    private static async Task<IResult> Anlegen(Folgenangabe? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var f = new ArbeitsgangfolgeEintrag { Id = Guid.CreateVersion7(), Version = 1 };
        if (await UebernehmenAsync(f, e, db, dienste, ct) is { } problem)
        {
            return problem;
        }
        db.Arbeitsgangfolgen.Add(f);
        return await SichernAsync(db, f, neu: true, ct);
    }

    private static async Task<IResult> Aendern(Guid id, Folgenaenderung? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Arbeitsgangfolgen.Include(f => f.Zeilen).FirstOrDefaultAsync(f => f.Id == id, ct) is not { } f)
        {
            return NichtGefunden();
        }
        if (f.Version != e?.Version)
        {
            return Konflikt(f.Version);
        }
        if (await UebernehmenAsync(f, e.Folge, db, dienste, ct) is { } problem)
        {
            return problem;
        }
        f.Version++;
        return await SichernAsync(db, f, neu: false, ct);
    }

    private static async Task<IResult?> UebernehmenAsync(ArbeitsgangfolgeEintrag f, Folgenangabe? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var fehler = Folgenregeln.Pruefe(e);
        if (fehler.Count > 0)
        {
            return Ungueltig(fehler);
        }
        var neu = e!.Zeilen!.Select((z, i) => ArbeitsgangfolgezeileEintrag.Aus(z, i + 1)).ToList();
        // Was schon in der Folge steht, bleibt zulässig, auch wenn es inzwischen gesperrt ist.
        var (plaetze, arten) = (f.Zeilen.Select(z => z.Arbeitsplatz).ToHashSet(), f.Zeilen.Select(z => z.FremdArt).ToHashSet());
        var stamm = await KalkulationEndpunkte.Stamm(dienste, [.. neu.Select(z => z.Arbeitsplatz).OfType<string>().Distinct()], ct);
        var bekannt = await db.Fremdleistungsarten.AsNoTracking().Where(a => !a.Gesperrt).Select(a => a.Kennung).ToListAsync(ct);
        foreach (var (z, i) in neu.Select((z, i) => (z, i)))
        {
            if (z.Arbeitsplatz is { } p && !plaetze.Contains(p) && (!stamm.TryGetValue(p, out var platz) || platz.Gesperrt))
            {
                fehler[$"zeilen[{i}].arbeitsplatz"] = $"Arbeitsplatz {p} ist {(platz is null ? "nicht im Stamm" : "gesperrt")}.";
            }
            if (z.FremdArt is { } art && !arten.Contains(art) && !bekannt.Contains(art))
            {
                fehler[$"zeilen[{i}].fremdArt"] = $"Die Fremdleistung {art} gibt es in KA12 nicht.";
            }
        }
        if (fehler.Count > 0)
        {
            return Ungueltig(fehler);
        }
        (f.Bezeichnung, f.Verfahren, f.GeaendertAm) = (e.Bezeichnung!.Trim(), Materialstamm.Leer(e.Verfahren), DateTimeOffset.UtcNow);
        f.Zeilen.Clear();
        foreach (var z in neu)
        {
            f.Zeilen.Add(z);
        }
        return null;
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, KalkulationDbContext db, CancellationToken ct)
    {
        if (await db.Arbeitsgangfolgen.Include(f => f.Zeilen).FirstOrDefaultAsync(f => f.Id == id, ct) is not { } f)
        {
            return NichtGefunden();
        }
        if (version is { } v && v != f.Version)
        {
            return Konflikt(f.Version);
        }
        db.Arbeitsgangfolgen.Remove(f);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt(null);
        }
        return Results.NoContent();
    }

    private static async Task<IResult> SichernAsync(KalkulationDbContext db, ArbeitsgangfolgeEintrag f, bool neu, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt(null);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Ungueltig(new() { ["bezeichnung"] = $"Eine Arbeitsgangfolge „{f.Bezeichnung}“ gibt es schon." });
        }
        var ausgabe = new Arbeitsgangfolge(f.Id, f.Version, f.Bezeichnung, f.Verfahren, [.. f.Zeilen.OrderBy(z => z.Position).Select(z => z.ZuDomain())], []);
        return neu ? Results.Created($"/api/kalkulation/arbeitsgangfolgen/{f.Id}", ausgabe) : Results.Ok(ausgabe);
    }

    private static IResult Ungueltig(Dictionary<string, string> fehler) =>
        Results.ValidationProblem(fehler.ToDictionary(x => x.Key, x => new[] { x.Value }), title: "Arbeitsgangfolge nicht gesichert", detail: string.Join(" ", fehler.Values.Distinct().Take(5)));

    private static IResult NichtGefunden() => Results.Problem(title: "Arbeitsgangfolge nicht gefunden", detail: "Die Arbeitsgangfolge gibt es in diesem Mandanten nicht (mehr).", statusCode: StatusCodes.Status404NotFound);

    private static IResult Konflikt(int? aktuelle) => Results.Problem(title: "Arbeitsgangfolge wurde inzwischen geändert", detail: "Jemand anderes hat die Arbeitsgangfolge geändert. Bitte neu laden und erneut eingeben.",
        statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = aktuelle });
}
