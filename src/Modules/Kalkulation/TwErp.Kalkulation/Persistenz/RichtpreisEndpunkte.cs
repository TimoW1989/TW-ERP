using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Preise.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Zeile der Pflegeseite KA13: Werkstoff mit Richtpreis; ohne Preis sind <paramref name="Stand"/> und Version leer bzw. 0.</summary>
/// <param name="Alt">Älter als <see cref="Standregeln.PreisAltTage"/> Tage.</param>
/// <param name="Gesperrt">Der Wert gilt nicht mehr und ist nur noch lesbar: Materialpreise führt das Modul Preise (VK16).</param>
public sealed record Richtpreiszeile(string Werkstoff, string? Bezeichnung, decimal? DichteGcm3, decimal? RichtpreisEuro, DateOnly? Stand, bool Alt, int Version, DateTimeOffset? GeaendertAm, bool Gesperrt = false);

/// <summary>Richtpreis setzen; <paramref name="PreisEuro"/> null entfernt ihn. Ohne <paramref name="Stand"/> gilt heute.</summary>
public sealed record RichtpreisEingabe(decimal? PreisEuro, DateOnly? Stand, int Version);

/// <summary>
/// Richtpreise je Werkstoff (KA13): Altwerte, die gelten, bis sie in VK16 übernommen sind. Danach nur noch lesbar, damit es eine Quelle gibt. Lesen und Pflegen brauchen das Recht auf Kosten.
/// </summary>
internal static class RichtpreisEndpunkte
{
    public const decimal PreisMax = 100_000m;

    public static void MapRichtpreise(this RouteGroupBuilder api)
    {
        api.MapGet("/richtpreise", Liste).Berechtigung(KalkulationBerechtigungen.RichtpreisSehen);
        api.MapPut("/richtpreise/{werkstoff}", Setzen).Berechtigung(KalkulationBerechtigungen.RichtpreisAendern).ZweiVerbindungen();
        api.MapGet("/richtpreise/{werkstoff}/aenderungen", Aenderungen).Berechtigung(KalkulationBerechtigungen.RichtpreisSehen);
    }

    private static async Task<IResult> Liste(KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var preise = await db.Richtpreise.AsNoTracking().ToDictionaryAsync(r => r.Werkstoff, StringComparer.Ordinal, ct);
        var werkstoffe = dienste.GetService<IWerkstoffAuskunft>() is { } auskunft ? await auskunft.AlleAsync(ct) : [];
        var gesperrt = await GesperrtAsync(dienste, ct) is not null;
        var bekannt = werkstoffe.Select(w => w.Nummer).ToHashSet(StringComparer.Ordinal);
        return Results.Ok(werkstoffe.Where(w => !w.Gesperrt || preise.ContainsKey(w.Nummer)).Select(w => Zeile(w.Nummer, w.Bezeichnung, w.DichteGcm3, preise.GetValueOrDefault(w.Nummer)))
            .Concat(preise.Values.Where(p => !bekannt.Contains(p.Werkstoff)).OrderBy(p => p.Werkstoff, StringComparer.Ordinal).Select(p => Zeile(p.Werkstoff, null, null, p))).Select(z => z with { Gesperrt = gesperrt }).ToList());
    }

    /// <summary>Warum hier niemand mehr pflegt; null, solange die Altwerte gelten.</summary>
    private static async Task<string?> GesperrtAsync(IServiceProvider dienste, CancellationToken ct) => dienste.GetService<IEinsatzpreisAuskunft>() is not { } auskunft
        ? "Ohne das Modul Preise kommen Materialpreise in der Kalkulation von Hand; die alten Richtpreise sind nur noch lesbar."
        : await auskunft.FuehrtAsync(ct) ? "Materialpreise werden in VK16 gepflegt; die alten Richtpreise sind nur noch lesbar." : null;

    private static IResult Abgeloest(string grund) => Results.Problem(title: "Richtpreise sind abgelöst", detail: grund, statusCode: StatusCodes.Status409Conflict);

    private static Richtpreiszeile Zeile(string werkstoff, string? bezeichnung, decimal? dichte, RichtpreisEintrag? r) =>
        new(werkstoff, bezeichnung, dichte, r?.PreisEuro, r?.Stand, Standregeln.Veraltet(r?.Stand, Materialstamm.Heute()), r?.Version ?? 0, r?.GeaendertAm);

    private static async Task<IResult> Setzen(string werkstoff, RichtpreisEingabe? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await GesperrtAsync(dienste, ct) is { } abgeloest)
        {
            return Abgeloest(abgeloest);
        }
        var stoff = (await Materialstamm.WerkstoffeAsync(dienste, [werkstoff], ct)).GetValueOrDefault(werkstoff);
        var r = await db.Richtpreise.FirstOrDefaultAsync(x => x.Werkstoff == werkstoff, ct);
        if (stoff is null && r is null)
        {
            return Results.Problem(title: "Werkstoff nicht gefunden", detail: $"Den Werkstoff {werkstoff} gibt es nicht.", statusCode: StatusCodes.Status404NotFound);
        }
        if ((r?.Version ?? 0) != (e?.Version ?? 0))
        {
            return Konflikt(r?.Version);
        }
        var heute = Materialstamm.Heute();
        var fehler = new Dictionary<string, string[]>();
        if (e?.PreisEuro is <= 0 or > PreisMax)
        {
            fehler["preisEuro"] = [$"Der Richtpreis muss größer 0 und höchstens {PreisMax.ToString("N0", CultureInfo.GetCultureInfo("de-DE"))} €/kg sein; leer entfernt ihn."];
        }
        if (e?.Stand > heute)
        {
            fehler["stand"] = ["Der Stand liegt in der Zukunft."];
        }
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler, title: "Richtpreis ungültig", detail: string.Join(" ", fehler.Values.Select(f => f[0])));
        }
        if (e?.PreisEuro is not { } preis)
        {
            if (r is not null)
            {
                db.Richtpreise.Remove(r);
            }
            r = null;
        }
        else
        {
            if (r is null)
            {
                r = new RichtpreisEintrag { Id = Guid.CreateVersion7(), Werkstoff = werkstoff };
                db.Richtpreise.Add(r);
            }
            r.PreisEuro = preis;
            r.Stand = e.Stand ?? heute;
            r.GeaendertAm = DateTimeOffset.UtcNow;
            r.Version++;
        }
        try
        {
            await using var transaktion = await db.Database.BeginTransactionAsync(ct);
            await db.SaveChangesAsync(ct);
            // Hat gerade jemand übernommen, kam die Änderung dort nicht mehr an.
            if (r is not null && await GesperrtAsync(dienste, ct) is { } inzwischen)
            {
                return Abgeloest(inzwischen);
            }
            await transaktion.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Konflikt(null);
        }
        return Results.Ok(Zeile(werkstoff, stoff?.Bezeichnung, stoff?.DichteGcm3, r));
    }

    private static async Task<IResult> Aenderungen(string werkstoff, KalkulationDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Richtpreis", werkstoff), rechte, ct));

    private static IResult Konflikt(int? aktuelle) => Results.Problem(title: "Richtpreis wurde inzwischen geändert",
        detail: "Jemand anderes hat den Richtpreis geändert. Bitte neu laden und erneut eingeben.", statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = aktuelle });
}
