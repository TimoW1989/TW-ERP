using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Vertrag <see cref="IToleranzvorgaben"/>: die Werte des Mandanten, ohne eigene die der Auslieferung (<see cref="Toleranzvorgaben"/>).</summary>
internal sealed class Toleranzdienst(MaterialDbContext db) : IToleranzvorgaben
{
    private Toleranzvorgaben? gelesen;

    public async Task<Toleranzvorgaben> AlleAsync(CancellationToken ct) => gelesen ??= Wirksam(await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct));

    public async Task<Dickentoleranz?> DickeAsync(string? oberflaeche, CancellationToken ct = default) =>
        Enum.TryParse<Oberflaeche>(oberflaeche, out var o) ? (await AlleAsync(ct)).Dicke(o) : null;

    public async Task<string> LaengeBreiteAsync(CancellationToken ct = default) => (await AlleAsync(ct)).LaengeBreite;

    public async Task<bool> AusgangsdickePruefenAsync(Dickentoleranz? vereinbart, string? oberflaeche, CancellationToken ct = default) =>
        vereinbart is not null && oberflaeche == nameof(Oberflaeche.Gehobelt) && vereinbart != await DickeAsync(oberflaeche, ct);

    public async Task<string?> NichtLieferbarAsync(Dickentoleranz? vereinbart, string? oberflaeche, CancellationToken ct = default) =>
        vereinbart is not null && oberflaeche == nameof(Oberflaeche.Pressblank) ? Toleranzvorgaben.Pressbar(vereinbart, (await AlleAsync(ct)).Pressblank) : null;

    internal static Toleranzvorgaben Wirksam(EinstellungEintrag? e) => new(
        Dickentoleranz.Aus(e?.GehobeltPlusMm, e?.GehobeltMinusMm) ?? Toleranzvorgaben.Auslieferung.Gehobelt,
        Dickentoleranz.Aus(e?.PressblankPlusMm, e?.PressblankMinusMm) ?? Toleranzvorgaben.Auslieferung.Pressblank,
        e?.LaengeBreiteNorm ?? Toleranzvorgaben.Auslieferung.LaengeBreite)
    { Platte = Platte(e) };

    private static Plattentoleranzen Platte(EinstellungEintrag? e)
    {
        var a = Plattentoleranzen.Auslieferung;
        return new(Dickentoleranz.Aus(e?.PlatteDuennPlusMm, e?.PlatteDuennMinusMm) ?? a.Duenn, Dickentoleranz.Aus(e?.PlatteMittelPlusMm, e?.PlatteMittelMinusMm) ?? a.Mittel,
            Dickentoleranz.Aus(e?.PlatteDickPlusMm, e?.PlatteDickMinusMm) ?? a.Dick, e?.PlatteDuennBisMm ?? a.DuennBisMm, e?.PlatteMittelBisMm ?? a.MittelBisMm);
    }
}

/// <summary>Was fehlt, folgt wieder der Auslieferung.</summary>
internal sealed record ToleranzEingabe(Dickentoleranz? Gehobelt = null, Dickentoleranz? Pressblank = null, string? LaengeBreite = null, int Version = 0, Plattentoleranzen? Platte = null);

internal sealed record ToleranzAusgabe(Dickentoleranz Gehobelt, Dickentoleranz Pressblank, string LaengeBreite, int Version, Plattentoleranzen Platte);

/// <summary>Pflege in OMB1 unter <c>/api/material/toleranzen</c>.</summary>
internal static class ToleranzEndpunkte
{
    private const string Was = "Toleranzvorgabe";

    public static void MapToleranzen(this RouteGroupBuilder api)
    {
        api.MapGet("/toleranzen", async (MaterialDbContext db, CancellationToken ct) => Results.Ok(Ausgabe(await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct))))
            .Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapPut("/toleranzen", Aendern).Berechtigung(MaterialBerechtigungen.BelegangabeAendern);
    }

    private static async Task<IResult> Aendern(ToleranzEingabe e, MaterialDbContext db, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        foreach (var (feld, wert) in new[] { ("gehobelt", e.Gehobelt), ("pressblank", e.Pressblank) })
        {
            if (wert is not null && Toleranzvorgaben.Pruefe(wert) is { } meldung)
            {
                fehler[feld] = meldung;
            }
        }
        foreach (var (feld, meldung) in e.Platte?.Pruefe() ?? new Dictionary<string, string>())
        {
            fehler[$"platte.{feld}"] = meldung;
        }
        var norm = string.IsNullOrWhiteSpace(e.LaengeBreite) ? null : e.LaengeBreite.Trim();
        if (norm?.Length > Toleranzvorgaben.NormMaxLaenge)
        {
            fehler["laengeBreite"] = $"Höchstens {Toleranzvorgaben.NormMaxLaenge} Zeichen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var zeile = await db.Einstellungen.FirstOrDefaultAsync(ct);
        if ((zeile?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Was, zeile?.Version ?? 0);
        }
        if (zeile is null)
        {
            zeile = new EinstellungEintrag { MandantNummer = db.MandantFuerFilter };
            db.Einstellungen.Add(zeile);
        }
        (zeile.GehobeltMinusMm, zeile.GehobeltPlusMm) = (e.Gehobelt?.MinusMm, e.Gehobelt?.PlusMm);
        (zeile.PressblankMinusMm, zeile.PressblankPlusMm) = (e.Pressblank?.MinusMm, e.Pressblank?.PlusMm);
        (zeile.PlatteDuennBisMm, zeile.PlatteMittelBisMm) = (e.Platte?.DuennBisMm, e.Platte?.MittelBisMm);
        (zeile.PlatteDuennMinusMm, zeile.PlatteDuennPlusMm) = (e.Platte?.Duenn.MinusMm, e.Platte?.Duenn.PlusMm);
        (zeile.PlatteMittelMinusMm, zeile.PlatteMittelPlusMm) = (e.Platte?.Mittel.MinusMm, e.Platte?.Mittel.PlusMm);
        (zeile.PlatteDickMinusMm, zeile.PlatteDickPlusMm) = (e.Platte?.Dick.MinusMm, e.Platte?.Dick.PlusMm);
        zeile.LaengeBreiteNorm = norm;
        zeile.GeaendertAm = DateTimeOffset.UtcNow;
        zeile.Version = e.Version + 1;
        return await Antworten.SichernAsync(db, Was, "gehobelt", "Die Einstellung wurde gleichzeitig angelegt; neu laden.", ct) ?? Results.Ok(Ausgabe(zeile));
    }

    private static ToleranzAusgabe Ausgabe(EinstellungEintrag? e)
    {
        var w = Toleranzdienst.Wirksam(e);
        return new(w.Gehobelt, w.Pressblank, w.LaengeBreite, e?.Version ?? 0, w.Platte);
    }
}
