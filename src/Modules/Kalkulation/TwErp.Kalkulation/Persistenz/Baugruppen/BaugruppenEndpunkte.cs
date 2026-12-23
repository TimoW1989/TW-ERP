using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Baugruppen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;

namespace TwErp.Kalkulation.Persistenz.Baugruppen;

/// <summary>Kalkulation zur Auswahl als Unterteil; je Nummer höchstens die freigegebene Version und die in Arbeit.</summary>
public sealed record Unterteilauswahl(
    int Nummer, int Versionsnummer, Versionsstatus Status, string Bezeichnung, string? Artikel, string? Index, string? Zeichnungsnummer, string? Kunde, int Losgroesse, decimal? HerstellkostenJeStueck);

internal static class BaugruppenEndpunkte
{
    private const int Hoechstens = 50;

    public static void MapBaugruppen(this RouteGroupBuilder api)
    {
        api.MapGet("/unterteile", Auswahl).Berechtigung(KalkulationBerechtigungen.Sehen);
        api.MapGet("/unterteile/{nummer:int}/{version:int}", Stand).Berechtigung(KalkulationBerechtigungen.Sehen);
    }

    /// <param name="baugruppe">Nummer der Baugruppe: Sie selbst und alles, worin sie steckt, fehlt in der Auswahl.</param>
    private static async Task<IResult> Auswahl(string? suche, int? baugruppe, KalkulationDbContext db, CancellationToken ct)
    {
        List<int> gesperrt = baugruppe is { } b ? [.. await Unterteilbestand.DarueberAsync(db, b, ct)] : [];
        var alle = db.Kalkulationen.AsNoTracking().Where(k => (k.Status == Versionsstatus.InArbeit || k.Status == Versionsstatus.Freigegeben) && k.Regelwerk == Rechenkern.Regelwerk && !gesperrt.Contains(k.Nummer));
        // Die getippte Nummer steht zuerst: Tab übernimmt den ersten Treffer, und unter den neuesten 50 mit „10“ irgendwo im Text wäre Kalkulation 10 oft nicht dabei.
        var (nummer, version) = Kennung(suche);
        return Results.Ok(await Suchtext.Woerter(nummer > 0 ? nummer.ToString(CultureInfo.InvariantCulture) : suche).Aggregate(alle, (q, wort) => q.Where(Suchfilter.InSpalte<KalkulationEintrag>(wort, k => k.Suche)))
            .OrderByDescending(k => k.Nummer == nummer).ThenByDescending(k => k.Nummer).ThenByDescending(k => k.Versionsnummer == version).ThenByDescending(k => k.Status == Versionsstatus.Freigegeben).Take(Hoechstens)
            .Select(k => new Unterteilauswahl(k.Nummer, k.Versionsnummer, k.Status, k.Bezeichnung, k.Artikel, k.Zeichnungsindex, k.Zeichnungsnummer, k.Kunde, k.Losgroesse, k.HerstellkostenJeStueck)).ToListAsync(ct));
    }

    /// <summary>„12“ oder „12/2“; 0, was fehlt.</summary>
    private static (int Nummer, int Version) Kennung(string? suche)
    {
        var teile = (suche ?? "").Trim().Split('/');
        return teile.Length <= 2 && int.TryParse(teile[0], NumberStyles.None, CultureInfo.InvariantCulture, out var nummer)
            ? (nummer, teile.Length == 2 && int.TryParse(teile[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) ? version : 0)
            : (0, 0);
    }

    private static async Task<IResult> Stand(int nummer, int version, KalkulationDbContext db, CancellationToken ct)
    {
        var (teil, grund) = await Unterteilbestand.LadenAsync(db, nummer, version, ct);
        return teil is not null ? Results.Ok(teil) : Results.Problem(title: "Als Unterteil nicht möglich", detail: grund, statusCode: StatusCodes.Status409Conflict);
    }
}
