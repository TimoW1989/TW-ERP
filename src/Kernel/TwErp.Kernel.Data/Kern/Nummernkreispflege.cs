using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kernel.Data.Kern;

/// <summary>Pflege eines Bereichs in SNRO; Von und Bis leer nur bei Kreisen, die auch vom Modul keinen Bereich haben.</summary>
public sealed record NummernkreisEingabe(long? Von, long? Bis, int WarnschwelleProzent, int Version);

/// <summary>Kreis in SNRO: Stand, dazu Modul und die letzte bzw. nächste Nummer im Format des Kreises (nächste null = voll).</summary>
public sealed record NummernkreisAusgabe(string Kreis, string Modul, string Bezeichnung, string Format, int? Jahr, long? Von, long? Bis,
    string? LetzteNummer, string? NaechsteNummer, long? Frei, decimal? FuellgradProzent, int WarnschwelleProzent, bool Warnung, bool Erschoepft,
    bool Uebersteuert, bool Benutzt, int Version);

/// <summary>
/// Nummernkreise des Mandanten (SNRO) unter <c>/api/system/nummernkreise</c>: Bereich und Warnschwelle pflegen. Der letzte
/// Wert ist nicht änderbar (keine Doppel, keine Lücken).
/// </summary>
public static class Nummernkreispflege
{
    private const string Was = "Nummernkreis";

    public static void Map(RouteGroupBuilder system)
    {
        ArgumentNullException.ThrowIfNull(system);
        var g = system.MapGroup("/nummernkreise").ErfordertDatenbankUndMandant();
        g.MapGet("", Liste).Berechtigung(Kernberechtigungen.NummernkreisSehen);
        g.MapPut("/{kreis}", Aendern).Berechtigung(Kernberechtigungen.NummernkreisAendern).ZweiVerbindungen();
        g.MapGet("/{kreis}/aenderungen", Aenderungen).Berechtigung(Kernberechtigungen.NummernkreisSehen);
    }

    /// <summary>Kreise mit Warnung zuerst, sonst in der Reihenfolge der Module und ihrer Manifeste.</summary>
    private static async Task<IResult> Liste(ModuleCatalog katalog, INummernkreise nummern, CancellationToken ct)
    {
        var zeilen = new List<NummernkreisAusgabe>();
        foreach (var modul in katalog.Modules.Select(m => m.Manifest))
        {
            foreach (var k in modul.Nummernkreise)
            {
                zeilen.Add(Ausgabe(modul.Name, await nummern.StandAsync(k.Kennung, ct)));
            }
        }
        return Results.Ok(zeilen.OrderByDescending(z => z.Warnung));
    }

    private static NummernkreisAusgabe Ausgabe(string modul, Nummernkreisstand s)
    {
        var jahr = s.Jahr ?? Betriebsuhr.Heute().Year;
        var naechste = Nummernbereiche.Naechste(s.LetzterWert ?? 0, s.Von, s.Bis);
        return new(s.Kreis, modul, s.Bezeichnung, s.Format, s.Jahr, s.Von, s.Bis,
            s.LetzterWert is { } l ? Nummernformat.Formatieren(s.Format, jahr, l) : null, naechste is { } n ? Nummernformat.Formatieren(s.Format, jahr, n) : null,
            s.Frei, s.FuellgradProzent, s.WarnschwelleProzent, s.Warnung, s.Erschoepft, s.Uebersteuert, s.LetzterWert is not null, s.Version);
    }

    private static async Task<IResult> Aendern(string kreis, NummernkreisEingabe? eingabe, KernDbContext db, Nummernkreisdienst dienst, ModuleCatalog katalog, CancellationToken ct)
    {
        if (!katalog.Nummernkreise.TryGetValue(kreis, out var definition))
        {
            return NichtGefunden(kreis);
        }
        eingabe ??= new(null, null, 0, -1);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Kreise desselben Nummernraums nacheinander pflegen: sonst könnten zwei gleichzeitige Änderungen sich überschneiden.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({db.Schema + "|snro|" + db.MandantNummer + "|" + definition.Objekt}, 0))", ct);
        var (_, zeile, jahr) = await dienst.SperrenAsync(kreis, ct);
        if (zeile.Version != eingabe.Version)
        {
            return Konflikt(zeile.Version);
        }
        var stand = Nummernbereiche.Stand(definition, jahr, zeile.Von, zeile.Bis, zeile.LetzterWert, zeile.WarnschwelleProzent, zeile.Version);
        var andere = new List<Nummernkreisstand>();
        foreach (var k in katalog.Nummernkreise.Values.Where(k => k.Kennung != kreis && k.GleicherNummernraum(definition)))
        {
            andere.Add(await dienst.StandAsync(k.Kennung, ct));
        }
        var neu = new Bereichsaenderung(eingabe.Von, eingabe.Bis, eingabe.WarnschwelleProzent);
        var fehler = Nummernbereiche.Pruefe(stand, neu, andere);
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler.ToDictionary(f => f.Key, f => new[] { f.Value }), detail: string.Join(" ", fehler.Values), title: $"{Was} ungültig");
        }
        // Gleich der Vorgabe des Moduls = nicht übersteuert (Herkunft „Vorgabe“).
        zeile.Von = neu.Von == definition.Von ? null : neu.Von;
        zeile.Bis = neu.Bis == definition.Bis ? null : neu.Bis;
        zeile.WarnschwelleProzent = neu.WarnschwelleProzent;
        if (stand.LetzterWert is null)
        {
            // Unbenutzt: der Zähler steht vor dem neuen Anfang.
            zeile.LetzterWert = (neu.Von ?? 1) - 1;
        }
        zeile.GeaendertAm = DateTimeOffset.UtcNow;
        zeile.Version++;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt(null);
        }
        await transaktion.CommitAsync(ct);
        var modul = katalog.Modules.First(m => m.Manifest.Nummernkreise.Any(k => k.Kennung == kreis)).Manifest.Name;
        return Results.Ok(Ausgabe(modul, Nummernbereiche.Stand(definition, jahr, zeile.Von, zeile.Bis, zeile.LetzterWert, zeile.WarnschwelleProzent, zeile.Version)));
    }

    private static async Task<IResult> Aenderungen(string kreis, KernDbContext db, ModuleCatalog katalog, IBerechtigungen rechte, CancellationToken ct) =>
        katalog.Nummernkreise.ContainsKey(kreis)
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, kreis), rechte, ct))
            : NichtGefunden(kreis);

    private static IResult NichtGefunden(string kreis) =>
        Results.Problem(title: $"{Was} nicht gefunden", detail: $"Den Nummernkreis {kreis} gibt es nicht.", statusCode: StatusCodes.Status404NotFound);

    private static IResult Konflikt(int? aktuell) => Results.Problem(
        title: $"{Was} wurde inzwischen geändert",
        detail: $"Der Nummernkreis wurde inzwischen von jemand anderem geändert{(aktuell is { } v ? $" (aktuelle Version {v.ToString(CultureInfo.InvariantCulture)})" : "")}. Neu laden und die Änderung erneut vornehmen.",
        statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = aktuell });
}

/// <summary>Verbrauchter Nummernkreis: 409 mit der Meldung des Dienstes, damit die Oberfläche sie wie jeden Konflikt zeigt.</summary>
internal sealed class NummernkreisErschoepftHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not NummernkreisErschoepftException voll)
        {
            return false;
        }
        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;
        await Results.Problem(title: "Nummernkreis ist voll", detail: voll.Message, statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["nummernkreis"] = voll.Kreis }).ExecuteAsync(httpContext);
        return true;
    }
}
