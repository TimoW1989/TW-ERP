using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kalkulation.Domain.Kostenbausteine;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Benannte Eingaben eines Kostenbausteins, z. B. „RAL 7016 Feinstruktur“.</summary>
public sealed record Kostenbausteinvorlage(Guid Id, string Name, Bausteineingabe Eingabe);

public sealed record KostenbausteinvorlageEingabe(string? Name, Bausteineingabe? Eingabe);

/// <summary>
/// Kostenbausteine rechnen und ihre Vorlagen führen. Vorlagen liegen in der Bausteinbibliothek der Detailkalkulation (gleiche Tabelle, gleiche Rechte) als
/// ein Element mit dem Typ des Kostenbausteins; Arbeitsgangfolgen (KA14) bleiben davon unberührt.
/// </summary>
internal static class KostenbausteinEndpunkte
{
    public static void MapKostenbausteine(this RouteGroupBuilder api)
    {
        api.MapGet("/kostenbausteine", () => Results.Ok(Kostenbausteine.Beschreibungen)).Berechtigung(KalkulationBerechtigungen.Sehen);
        api.MapPost("/kostenbausteine/berechnen", Berechnen).Berechtigung(KalkulationBerechtigungen.Sehen);

        var db = api.MapGroup("").ErfordertDatenbankUndMandant();
        db.MapGet("/kostenbausteine/vorlagen", Vorlagen).Berechtigung(KalkulationBerechtigungen.VorlagenSehen);
        db.MapPost("/kostenbausteine/vorlagen", Anlegen).Berechtigung(KalkulationBerechtigungen.VorlagenAendern);
    }

    /// <summary>Ist die Vorlage eine der Kostenbausteine und keine Elementgruppe der Detailkalkulation?</summary>
    public static bool IstVorlage(IReadOnlyList<Elementeingabe> elemente) => elemente is [var e] && Kostenbausteine.Finde(e.Typ) is not null;

    private static IResult Ungueltig(string grund) => Results.Problem(title: "Kostenbaustein ungültig", detail: grund, statusCode: StatusCodes.Status400BadRequest);

    private static IResult Berechnen(Bausteineingabe? e) =>
        e is null ? Ungueltig("Die Eingaben fehlen.")
        : Kostenbausteine.Finde(e.Typ) is null ? Ungueltig($"Den Kostenbaustein „{e.Typ}“ gibt es nicht.")
        : Results.Ok(Kostenbausteine.Berechne(e));

    private static async Task<IResult> Vorlagen(KalkulationDbContext db, CancellationToken ct) =>
        Results.Ok((await db.Bausteinvorlagen.AsNoTracking().OrderBy(b => b.Name).ToListAsync(ct))
            .Select(b => (Vorlage: b, Elemente: DetailJson.LeseElemente(b.Elemente))).Where(x => IstVorlage(x.Elemente))
            .Select(x => new Kostenbausteinvorlage(x.Vorlage.Id, x.Vorlage.Name, new(x.Elemente[0].Typ, x.Elemente[0].Werte))).ToList());

    private static async Task<IResult> Anlegen(KostenbausteinvorlageEingabe? e, KalkulationDbContext db, CancellationToken ct)
    {
        if (e?.Eingabe is not { } eingabe || Kostenbausteine.PruefeFormal(eingabe) is not null)
        {
            return Ungueltig(Kostenbausteine.PruefeFormal(e?.Eingabe) ?? "Die Eingaben fehlen.");
        }
        // Die Oberfläche gehört zum Teil, nicht zur Vorlage.
        var werte = eingabe.Werte.Where(w => w.Key != Pulverbeschichtung.Oberflaeche && w.Value is not null).ToDictionary(w => w.Key, w => w.Value);
        var (vorlage, problem) = await DetailEndpunkte.VorlageSichernAsync(e.Name, [new Elementeingabe(eingabe.Typ, null, null, werte)], db, ct);
        return problem ?? Results.Created($"/api/kalkulation/detail/vorlagen/{vorlage!.Id}", new Kostenbausteinvorlage(vorlage.Id, vorlage.Name, eingabe with { Werte = werte }));
    }
}
