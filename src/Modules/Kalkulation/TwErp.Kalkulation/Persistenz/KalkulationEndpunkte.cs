using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Persistenz;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Zeile der Kalkulationsliste.</summary>
public sealed record KalkulationUebersicht(
    Guid Id,
    string Bezeichnung,
    int Losgroesse,
    int Version,
    DateTimeOffset ErstelltAm,
    DateTimeOffset GeaendertAm);

/// <summary>Gespeicherte Kalkulation mit dem daraus berechneten Ergebnis.</summary>
public sealed record GespeicherteKalkulation(
    Guid Id,
    string Mandant,
    int Version,
    DateTimeOffset ErstelltAm,
    DateTimeOffset GeaendertAm,
    Kalkulationsauftrag Auftrag,
    Kalkulationsergebnis Ergebnis);

/// <summary>Änderung einer gespeicherten Kalkulation; <paramref name="Version"/> ist die zuletzt gelesene.</summary>
public sealed record KalkulationAenderung(int Version, Kalkulationsauftrag Auftrag);

/// <summary>
/// CRUD für gespeicherte Kalkulationen unter <c>/api/kalkulation</c>. Mandant aus <c>X-Mandant</c>
/// (Standard 900); ohne Datenbank 503.
/// </summary>
internal static class KalkulationEndpunkte
{
    public static void MapGespeicherteKalkulationen(this RouteGroupBuilder api)
    {
        var gespeichert = api.MapGroup("").ErfordertDatenbankUndMandant();

        gespeichert.MapGet("", Liste);
        gespeichert.MapGet("/{id:guid}", Lesen);
        gespeichert.MapPost("", Anlegen);
        gespeichert.MapPut("/{id:guid}", Aendern);
        gespeichert.MapDelete("/{id:guid}", Loeschen);
    }

    private static async Task<IResult> Liste(KalkulationDbContext db, CancellationToken ct)
    {
        var liste = await db.Kalkulationen.AsNoTracking()
            .OrderBy(k => k.Bezeichnung).ThenBy(k => k.ErstelltAm)
            .Select(k => new KalkulationUebersicht(k.Id, k.Bezeichnung, k.Losgroesse, k.Version, k.ErstelltAm, k.GeaendertAm))
            .ToListAsync(ct);
        return Results.Ok(liste);
    }

    private static async Task<IResult> Lesen(Guid id, KalkulationDbContext db, CancellationToken ct)
    {
        var eintrag = await Laden(db, id, ct);
        return eintrag is null ? NichtGefunden(id) : Results.Ok(Detail(eintrag));
    }

    private static async Task<IResult> Anlegen(Kalkulationsauftrag auftrag, KalkulationDbContext db, CancellationToken ct)
    {
        if (Pruefe(auftrag) is { } fehler)
        {
            return fehler;
        }

        var jetzt = DateTimeOffset.UtcNow;
        var eintrag = new KalkulationEintrag { Id = Guid.CreateVersion7(), ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
        eintrag.Uebernehmen(auftrag);
        db.Kalkulationen.Add(eintrag);
        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/kalkulation/{eintrag.Id}", Detail(eintrag));
    }

    private static async Task<IResult> Aendern(Guid id, KalkulationAenderung aenderung, KalkulationDbContext db, CancellationToken ct)
    {
        if (Pruefe(aenderung.Auftrag) is { } fehler)
        {
            return fehler;
        }

        var eintrag = await Laden(db, id, ct, verfolgen: true);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        if (eintrag.Version != aenderung.Version)
        {
            return Konflikt(eintrag.Version);
        }

        // Die gelesene Version ist das Kriterium im UPDATE ... WHERE version = @alt.
        db.Entry(eintrag).Property(k => k.Version).OriginalValue = aenderung.Version;
        eintrag.Uebernehmen(aenderung.Auftrag);
        eintrag.Version = aenderung.Version + 1;
        eintrag.GeaendertAm = DateTimeOffset.UtcNow;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt(null);
        }
        return Results.Ok(Detail(eintrag));
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, KalkulationDbContext db, CancellationToken ct)
    {
        var eintrag = await db.Kalkulationen.FirstOrDefaultAsync(k => k.Id == id, ct);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        if (version is { } v && v != eintrag.Version)
        {
            return Konflikt(eintrag.Version);
        }

        db.Kalkulationen.Remove(eintrag);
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

    private static Task<KalkulationEintrag?> Laden(KalkulationDbContext db, Guid id, CancellationToken ct, bool verfolgen = false)
    {
        var abfrage = db.Kalkulationen.Include(k => k.Arbeitsgaenge).Include(k => k.Fremdleistungen).AsSplitQuery();
        return (verfolgen ? abfrage : abfrage.AsNoTracking()).FirstOrDefaultAsync(k => k.Id == id, ct);
    }

    private static GespeicherteKalkulation Detail(KalkulationEintrag eintrag)
    {
        var auftrag = eintrag.ZuAuftrag();
        return new(eintrag.Id, eintrag.MandantNummer, eintrag.Version, eintrag.ErstelltAm, eintrag.GeaendertAm, auftrag, Zuschlagskalkulation.Berechne(auftrag));
    }

    /// <summary>Formale Prüfung und Probeberechnung: gespeichert wird nur, was sich rechnen lässt.</summary>
    private static IResult? Pruefe(Kalkulationsauftrag? auftrag)
    {
        string? grund = auftrag switch
        {
            null => "Der Kalkulationsauftrag fehlt.",
            { Bezeichnung: null or { Length: 0 } } => "Die Bezeichnung fehlt.",
            { Bezeichnung.Length: > KalkulationEintrag.BezeichnungMaxLaenge } => $"Die Bezeichnung ist länger als {KalkulationEintrag.BezeichnungMaxLaenge} Zeichen.",
            { Arbeitsgaenge: null } or { Fremdleistungen: null } or { Zuschlaege: null } => "Arbeitsgänge, Fremdleistungen und Zuschläge müssen angegeben sein (Listen dürfen leer sein).",
            _ when auftrag.Arbeitsgaenge.Any(a => a is null || string.IsNullOrEmpty(a.Nummer) || a.Nummer.Length > 20 || string.IsNullOrEmpty(a.Bezeichnung) || a.Bezeichnung.Length > 200)
                => "Jeder Arbeitsgang braucht eine Nummer (bis 20 Zeichen) und eine Bezeichnung (bis 200 Zeichen).",
            _ when auftrag.Fremdleistungen.Any(f => f is null || string.IsNullOrEmpty(f.Bezeichnung) || f.Bezeichnung.Length > 200)
                => "Jede Fremdleistung braucht eine Bezeichnung (bis 200 Zeichen).",
            _ => null,
        };

        if (grund is null)
        {
            try
            {
                Zuschlagskalkulation.Berechne(auftrag!);
            }
            catch (ArgumentException ex)
            {
                grund = ex.Message.Split(" (Parameter")[0];
            }
        }

        return grund is null
            ? null
            : Results.Problem(title: "Kalkulation nicht möglich", detail: grund, statusCode: StatusCodes.Status400BadRequest);
    }

    private static IResult NichtGefunden(Guid id) =>
        Results.Problem(title: "Kalkulation nicht gefunden", detail: $"Keine Kalkulation {id} für diesen Mandanten.", statusCode: StatusCodes.Status404NotFound);

    private static IResult Konflikt(int? aktuelleVersion) =>
        Results.Problem(
            title: "Kalkulation wurde inzwischen geändert",
            detail: aktuelleVersion is { } v
                ? $"Aktuelle Version ist {v}. Bitte neu laden und die Änderung erneut vornehmen."
                : "Die Kalkulation wurde gleichzeitig geändert oder gelöscht. Bitte neu laden.",
            statusCode: StatusCodes.Status409Conflict);
}
