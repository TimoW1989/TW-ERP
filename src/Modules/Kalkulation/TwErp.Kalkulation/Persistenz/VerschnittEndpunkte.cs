using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain.Zuschnitt;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Auswahl für den Kopf des Verschnittplans.</summary>
public sealed record Verschnittstamm(Zuschnittvorgaben Vorgaben, IReadOnlyList<Verschnittwerkstoff> Werkstoffe, IReadOnlyList<Saegeangabe> Saegen, IReadOnlyList<Pressformat> Pressformate);

public sealed record Verschnittwerkstoff(string Nummer, string Bezeichnung);

/// <summary>Format einer verfügbaren Pressform auf einer nicht gesperrten Presse; ohne Dickenbereich fehlt die Angabe an der Presse.</summary>
/// <param name="BesaeumrandMm">Je Seite: der Pressform, sonst die Vorgabe aus OMB2.</param>
public sealed record Pressformat(string Form, string Bezeichnung, int LaengeMm, int BreiteMm, string Presse, decimal? DickeVonMm, decimal? DickeBisMm, decimal BesaeumrandMm);

/// <summary>Verschnittplan (KA31) unter <c>/api/kalkulation/verschnitt</c>: liest Stammdaten, rechnet, speichert nichts.</summary>
internal static class VerschnittEndpunkte
{
    internal const string Kunststoff = "Kunststoff";

    /// <summary>Die Rechnung lastet Kerne aus: höchstens zwei zugleich, damit die übrigen Anwendungen flüssig bleiben.</summary>
    private static readonly SemaphoreSlim Rechenplatz = new(2);

    public static void MapVerschnitt(this RouteGroupBuilder api)
    {
        var verschnitt = api.MapGroup("/verschnitt").ErfordertDatenbankUndMandant();
        verschnitt.MapGet("/stamm", Stamm).Berechtigung(KalkulationBerechtigungen.VerschnittRechnen);
        verschnitt.MapGet("/platten", Platten).Berechtigung(KalkulationBerechtigungen.VerschnittRechnen);
        verschnitt.MapPost("/berechnen", Berechnen).Berechtigung(KalkulationBerechtigungen.VerschnittRechnen);
    }

    private static async Task<IResult> Stamm(IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IZuschnittvorgaben>() is not { } vorgaben || dienste.GetService<IWerkstoffAuskunft>() is not { } werkstoffe)
        {
            return OhneMaterial();
        }
        var wirksam = await vorgaben.LesenAsync(ct);
        return Results.Ok(new Verschnittstamm(
            wirksam,
            [.. (await werkstoffe.AlleAsync(ct)).Where(w => w.Art == Kunststoff && !w.Gesperrt).Select(w => new Verschnittwerkstoff(w.Nummer, w.Bezeichnung))],
            await SaegenAsync(dienste, ct),
            await PressformateAsync(dienste, wirksam.PressrandMm, ct)));
    }

    private static async Task<IResult> Platten(string? werkstoff, IServiceProvider dienste, CancellationToken ct) =>
        dienste.GetService<IArtikelAuskunft>() is { } artikel
            ? Results.Ok(string.IsNullOrWhiteSpace(werkstoff) ? [] : (await artikel.PlattenAsync(werkstoff, ct)).Select(Angebot).OfType<Plattenangebot>())
            : OhneMaterial();

    private static async Task<IResult> Berechnen(Zuschnittanforderung anforderung, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IZuschnittvorgaben>() is not { } vorgaben || dienste.GetService<IVerschnittrechner>() is not { } rechner)
        {
            return OhneMaterial();
        }
        var a = anforderung with { Werkstoff = Leer(anforderung.Werkstoff), Saege = Leer(anforderung.Saege) };
        IReadOnlyList<Plattenangebot> platten = [];
        var dichte = 0m;
        if (a.Werkstoff is { } nummer)
        {
            var werkstoff = dienste.GetService<IWerkstoffAuskunft>() is { } auskunft ? (await auskunft.LesenAsync([nummer], ct)) is [var w, ..] ? w : null : null;
            if (werkstoff is null)
            {
                return Ungueltig(new Dictionary<string, string> { ["werkstoff"] = $"Den Werkstoff {nummer} gibt es nicht." });
            }
            dichte = werkstoff.DichteGcm3;
            platten = dienste.GetService<IArtikelAuskunft>() is { } artikel ? [.. (await artikel.PlattenAsync(nummer, ct)).Select(Angebot).OfType<Plattenangebot>()] : [];
        }
        Saegeangabe? saege = null;
        if (a.Saege is { } s && (saege = (await SaegenAsync(dienste, ct)).FirstOrDefault(x => x.Nummer == s)) is null)
        {
            return Ungueltig(new Dictionary<string, string> { ["saege"] = $"Die Säge {s} gibt es nicht oder sie ist gesperrt." });
        }
        var stamm = new Zuschnittstamm(await vorgaben.LesenAsync(ct), platten, saege, dichte, await HobelspanAsync(dienste, ct));
        await Rechenplatz.WaitAsync(ct);
        try
        {
            var (plan, fehler) = await Task.Run(() => Zuschnittplanung.Planen(a, stamm, rechner, dienste.GetService<IHalbzeugrechner>(), ct), ct);
            return plan is null ? Ungueltig(fehler) : Results.Ok(plan);
        }
        finally
        {
            Rechenplatz.Release();
        }
    }

    private static Plattenangebot? Angebot(ArtikelInfo a) => a is { NenndickeMm: { } dicke, Masse: { Laenge: { } l, Breite: { } b } }
        ? new(a.Nummer, a.Bezeichnung, a.Sorte, a.Farbe, a.Oberflaeche, dicke, l, b, a.Rezyklat) : null;

    private static async Task<IReadOnlyList<Saegeangabe>> SaegenAsync(IServiceProvider dienste, CancellationToken ct) =>
        [.. (await MitTechnologieAsync(dienste, "saegen", ct)).Select(p => new Saegeangabe(p.Nummer, p.Bezeichnung, p.Saege?.SchnitthoeheMm, p.Saege?.PlattenmasseKg,
            new Verschnittgrenzen(p.Saege?.SchnittlaengeMm, p.Saege?.AnschlagMm, p.Saege?.TeilMinMm, p.Saege?.Schnittstufen, p.Saege?.KlemmrandMm), p.Saege is not null))];

    /// <summary>Pressformate, die sich gerade pressen lassen, das größte zuerst.</summary>
    private static async Task<IReadOnlyList<Pressformat>> PressformateAsync(IServiceProvider dienste, decimal rand, CancellationToken ct)
    {
        if (dienste.GetService<IBetriebsmittelAuskunft>() is not { } betriebsmittel)
        {
            return [];
        }
        var pressen = (await MitTechnologieAsync(dienste, "plattenpressen", ct)).ToDictionary(p => p.Nummer);
        return [.. (await betriebsmittel.AlleAsync(Betriebsmittelart.Pressform, ct))
            .Where(f => f is { Einsetzbar: true, Arbeitsplatz: not null, FormatLaengeMm: not null, FormatBreiteMm: not null } && pressen.ContainsKey(f.Arbeitsplatz))
            .Select(f => new Pressformat(f.Nummer, f.Bezeichnung, f.FormatLaengeMm!.Value, f.FormatBreiteMm!.Value, pressen[f.Arbeitsplatz!].Bezeichnung,
                pressen[f.Arbeitsplatz!].Presse?.DickeVonMm, pressen[f.Arbeitsplatz!].Presse?.DickeBisMm, f.BesaeumrandMm ?? rand))
            .OrderByDescending(f => (long)f.LaengeMm * f.BreiteMm).ThenBy(f => f.Form, StringComparer.Ordinal)];
    }

    /// <summary>Größter Span der Hobelmaschine; bei mehreren der kleinste, damit die Zahl der Durchgänge auf jeder reicht.</summary>
    private static async Task<decimal?> HobelspanAsync(IServiceProvider dienste, CancellationToken ct) =>
        (await MitTechnologieAsync(dienste, "hobeln", ct)).Min(p => p.HobelSpanMm);

    private static async Task<IEnumerable<ArbeitsplatzInfo>> MitTechnologieAsync(IServiceProvider dienste, string technologie, CancellationToken ct) =>
        dienste.GetService<IArbeitsplatzAuskunft>() is { } auskunft
            ? (await auskunft.AlleAsync(ct)).Where(p => !p.Gesperrt && p.Technologien?.Contains(technologie) == true)
            : [];

    private static IResult Ungueltig(IReadOnlyDictionary<string, string> fehler) => Results.ValidationProblem(
        fehler.ToDictionary(f => f.Key, f => new[] { f.Value }), detail: string.Join(" ", fehler.Values.Distinct()), title: "Verschnittplan nicht möglich");

    private static IResult OhneMaterial() =>
        Results.Problem(title: "Verschnittplan nicht möglich", detail: "Das Modul Material ist nicht installiert.", statusCode: StatusCodes.Status409Conflict);

    private static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
