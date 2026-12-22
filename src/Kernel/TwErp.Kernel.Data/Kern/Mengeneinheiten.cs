using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kernel.Data.Kern;

/// <summary>Eingabe einer eigenen Zähleinheit; die Kennung zählt nur beim Anlegen.</summary>
public sealed record MengeneinheitEingabe(string? Kennung, string? Bezeichnung, bool Gesperrt = false, int Version = 0);

/// <summary>Eigene Zähleinheit mit Verwendung (Artikel, die sie nutzen).</summary>
public sealed record MengeneinheitAusgabe(Guid Id, string Kennung, string Bezeichnung, bool Gesperrt, int Version, IReadOnlyList<string> Verwendung);

/// <summary>Feste Einheit des Katalogs für die Anzeige (CUNI, nur lesend).</summary>
public sealed record FesteEinheitAusgabe(string Kennung, string Anzeige, string Dimension, long Faktor, string Kleinste, int Nachkommastellen);

/// <summary>Einheitenstamm CUNI: feste Einheiten (Katalog im Code) und eigene Zähleinheiten des Mandanten.</summary>
public static partial class Mengeneinheiten
{
    public const int KennungMaxLaenge = 8;
    public const int BezeichnungMaxLaenge = 50;
    private const string Was = "Mengeneinheit";

    /// <summary>Demo-Zähleinheiten des Mandanten 900.</summary>
    public static IReadOnlyList<(string Kennung, string Bezeichnung)> Demo { get; } =
    [
        ("PLATTE", "Platte"), ("TAFEL", "Tafel"), ("STANGE", "Stange"), ("KARTON", "Karton"),
        ("GBOX", "Gitterbox"), ("KLT", "Kleinladungsträger"), ("SACK", "Sack"),
    ];

    public static IReadOnlyList<FesteEinheitAusgabe> Feste { get; } =
        [.. Einheiten.Alle.Select(e => new FesteEinheitAusgabe(e.Kennung, e.Anzeige, e.Dimension.ToString(), e.Faktor,
            Einheiten.Alle.First(k => k.Dimension == e.Dimension && k.Faktor == 1).Anzeige, e.Nachkommastellen))];

    /// <summary>Feldregeln: Kennung A–Z/0–9, höchstens 8 Zeichen, keine Katalogkennung; Bezeichnung Pflicht.</summary>
    public static Dictionary<string, string> Pruefe(string? kennung, string? bezeichnung)
    {
        var fehler = new Dictionary<string, string>();
        var k = kennung?.Trim().ToUpperInvariant() ?? "";
        if (!Kennungsformat().IsMatch(k))
        {
            fehler["kennung"] = $"Die Kennung besteht aus 1 bis {KennungMaxLaenge} Zeichen A–Z oder 0–9 (z. B. PLATTE).";
        }
        else if (Einheiten.IstFest(k))
        {
            fehler["kennung"] = $"{k} ist eine feste Einheit ({Einheiten.Anzeige(k)}) und kann nicht überdeckt werden.";
        }
        if (string.IsNullOrWhiteSpace(bezeichnung))
        {
            fehler["bezeichnung"] = "Die Bezeichnung fehlt.";
        }
        else if (bezeichnung.Trim().Length > BezeichnungMaxLaenge)
        {
            fehler["bezeichnung"] = $"Die Bezeichnung darf höchstens {BezeichnungMaxLaenge} Zeichen haben.";
        }
        return fehler;
    }

    [GeneratedRegex("^[A-Z0-9]{1,8}$")]
    private static partial Regex Kennungsformat();

    public static void Map(RouteGroupBuilder system)
    {
        ArgumentNullException.ThrowIfNull(system);
        var g = system.MapGroup("/mengeneinheiten").ErfordertDatenbankUndMandant();
        g.MapGet("", Liste).Berechtigung(Kernberechtigungen.MengeneinheitSehen);
        g.MapPost("", Anlegen).Berechtigung(Kernberechtigungen.MengeneinheitAendern);
        g.MapPut("/{id:guid}", Aendern).Berechtigung(Kernberechtigungen.MengeneinheitAendern);
        g.MapDelete("/{id:guid}", Loeschen).Berechtigung(Kernberechtigungen.MengeneinheitAendern);
        g.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(Kernberechtigungen.MengeneinheitSehen);
    }

    private static async Task<IResult> Liste(KernDbContext db, IEnumerable<IEinheitenverwendung> verwendung, CancellationToken ct)
    {
        var eigene = new List<MengeneinheitAusgabe>();
        foreach (var e in await db.Mengeneinheiten.AsNoTracking().OrderBy(e => e.Kennung).ToListAsync(ct))
        {
            eigene.Add(await AusgabeAsync(e, verwendung, ct));
        }
        return Results.Ok(new { Feste, Eigene = eigene });
    }

    private static async Task<MengeneinheitAusgabe> AusgabeAsync(MengeneinheitEintrag e, IEnumerable<IEinheitenverwendung> verwendung, CancellationToken ct)
    {
        var wo = new List<string>();
        foreach (var v in verwendung)
        {
            wo.AddRange(await v.VerwendungAsync(e.Kennung, ct));
        }
        return new MengeneinheitAusgabe(e.Id, e.Kennung, e.Bezeichnung, e.Gesperrt, e.Version, wo);
    }

    private static async Task<IResult> Anlegen(MengeneinheitEingabe? eingabe, KernDbContext db, IEnumerable<IEinheitenverwendung> verwendung, CancellationToken ct)
    {
        eingabe ??= new(null, null);
        var fehler = Pruefe(eingabe.Kennung, eingabe.Bezeichnung);
        var kennung = eingabe.Kennung?.Trim().ToUpperInvariant() ?? "";
        if (fehler.Count == 0 && await db.Mengeneinheiten.AnyAsync(e => e.Kennung == kennung, ct))
        {
            fehler["kennung"] = Doppelt(kennung);
        }
        if (fehler.Count > 0)
        {
            return Ungueltig(fehler);
        }
        var e = new MengeneinheitEintrag
        {
            Id = Guid.CreateVersion7(),
            Kennung = kennung,
            Bezeichnung = eingabe.Bezeichnung!.Trim(),
            Gesperrt = eingabe.Gesperrt,
            ErstelltAm = DateTimeOffset.UtcNow,
            Version = 1,
        };
        db.Mengeneinheiten.Add(e);
        return await SichernAsync(db, kennung, ct) ?? Results.Created($"/api/system/mengeneinheiten/{e.Id}", await AusgabeAsync(e, verwendung, ct));
    }

    private static async Task<IResult> Aendern(Guid id, MengeneinheitEingabe? eingabe, KernDbContext db, IEnumerable<IEinheitenverwendung> verwendung, CancellationToken ct)
    {
        var e = await db.Mengeneinheiten.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null)
        {
            return NichtGefunden(id);
        }
        eingabe ??= new(null, null);
        if (e.Version != eingabe.Version)
        {
            return Konflikt(e.Version);
        }
        var fehler = Pruefe(e.Kennung, eingabe.Bezeichnung);
        if (!string.IsNullOrWhiteSpace(eingabe.Kennung) && !string.Equals(eingabe.Kennung.Trim(), e.Kennung, StringComparison.OrdinalIgnoreCase))
        {
            fehler["kennung"] = $"Die Kennung einer Einheit lässt sich nicht ändern ({e.Kennung}); sie steht in Artikeln und Belegen.";
        }
        if (fehler.Count > 0)
        {
            return Ungueltig(fehler);
        }
        e.Bezeichnung = eingabe.Bezeichnung!.Trim();
        e.Gesperrt = eingabe.Gesperrt;
        db.Entry(e).Property(x => x.Version).OriginalValue = eingabe.Version;
        e.Version = eingabe.Version + 1;
        return await SichernAsync(db, e.Kennung, ct) ?? Results.Ok(await AusgabeAsync(e, verwendung, ct));
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, KernDbContext db, IEnumerable<IEinheitenverwendung> verwendung, CancellationToken ct)
    {
        var e = await db.Mengeneinheiten.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null)
        {
            return NichtGefunden(id);
        }
        if (version is { } v && v != e.Version)
        {
            return Konflikt(e.Version);
        }
        var wo = (await AusgabeAsync(e, verwendung, ct)).Verwendung;
        if (wo.Count > 0)
        {
            return Results.Problem(
                title: "Mengeneinheit wird noch verwendet",
                detail: $"{e.Kennung} wird noch verwendet: {string.Join(", ", wo.Take(5))}{(wo.Count > 5 ? $" und {wo.Count - 5} weitere" : "")}. Stattdessen sperren.",
                statusCode: StatusCodes.Status409Conflict);
        }
        db.Mengeneinheiten.Remove(e);
        return await SichernAsync(db, e.Kennung, ct) ?? Results.NoContent();
    }

    private static async Task<IResult> Aenderungen(Guid id, KernDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var e = await db.Mengeneinheiten.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return e is null
            ? NichtGefunden(id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Mengeneinheit", e.Kennung, Von: e.ErstelltAm), rechte, ct));
    }

    private static string Doppelt(string kennung) => $"Die Einheit {kennung} gibt es schon.";

    private static IResult NichtGefunden(Guid id) =>
        Results.Problem(title: $"{Was} nicht gefunden", detail: $"{Was} {id} gibt es für diesen Mandanten nicht.", statusCode: StatusCodes.Status404NotFound);

    private static IResult Konflikt(int? aktuell) => Results.Problem(
        title: $"{Was} wurde inzwischen geändert",
        detail: $"{Was} wurde inzwischen von jemand anderem geändert{(aktuell is { } v ? $" (aktuelle Version {v})" : "")}. Neu laden und die Änderung erneut vornehmen.",
        statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = aktuell });

    private static IResult Ungueltig(Dictionary<string, string> fehler) =>
        Results.ValidationProblem(fehler.ToDictionary(f => f.Key, f => new[] { f.Value }), detail: string.Join(" ", fehler.Values), title: $"{Was} ungültig");

    private static async Task<IResult?> SichernAsync(KernDbContext db, string kennung, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt(null);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Ungueltig(new() { ["kennung"] = Doppelt(kennung) });
        }
    }
}

/// <summary>Zähleinheiten des aktiven Mandanten für Module (ohne Datenbank leer).</summary>
internal sealed class ZaehleinheitVerzeichnis(KernDbContext db, DatenbankOptionen datenbank) : IZaehleinheiten
{
    public async Task<IReadOnlyList<Zaehleinheit>> AlleAsync(CancellationToken ct = default) =>
        !datenbank.IstKonfiguriert
            ? []
            : await db.Mengeneinheiten.AsNoTracking().OrderBy(e => e.Kennung).Select(e => new Zaehleinheit(e.Kennung, e.Bezeichnung, e.Gesperrt)).ToListAsync(ct);
}

/// <summary>Demo-Zähleinheiten im Mandanten 900 (idempotent nach Kennung).</summary>
internal sealed class KernDemodaten(KernDbContext db) : IDemodaten
{
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var vorhanden = await db.Mengeneinheiten.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).Select(e => e.Kennung).ToListAsync(ct);
        var jetzt = DateTimeOffset.UtcNow;
        foreach (var (kennung, bezeichnung) in Mengeneinheiten.Demo.Where(d => !vorhanden.Contains(d.Kennung)))
        {
            db.Mengeneinheiten.Add(new MengeneinheitEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Kennung = kennung,
                Bezeichnung = bezeichnung,
                ErstelltAm = jetzt,
                Version = 1,
            });
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await db.Mengeneinheiten.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        // Nummernkreise beginnen neu: der nächste Zug liest den Bestand der Module (nach deren Zurücksetzen).
        await db.Nummernkreise.IgnoreQueryFilters().Where(n => n.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        // Automatiken wieder nach Vorgabe, Vorschläge zu den gelöschten Objekten weg.
        await db.Automatiken.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Vorschlaege.IgnoreQueryFilters().Where(v => v.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
    }
}
