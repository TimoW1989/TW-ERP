using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Fertigungsplanung.Contracts;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kernel.Data;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Zeile der Kalkulationsliste mit Herstellkosten und Verkaufspreis je Stück zur gespeicherten Losgröße.</summary>
public sealed record KalkulationUebersicht(
    Guid Id,
    int Nummer,
    string Bezeichnung,
    int Losgroesse,
    decimal HerstellkostenJeStueck,
    decimal VerkaufspreisJeStueck,
    int Version,
    DateTimeOffset ErstelltAm,
    DateTimeOffset GeaendertAm);

/// <summary>Gespeicherte Kalkulation mit dem daraus berechneten Ergebnis und dem Abgleich mit dem Arbeitsplatzstamm.</summary>
public sealed record GespeicherteKalkulation(
    Guid Id,
    int Nummer,
    string Mandant,
    int Version,
    DateTimeOffset ErstelltAm,
    DateTimeOffset GeaendertAm,
    Kalkulationsauftrag Auftrag,
    Kalkulationsergebnis Ergebnis,
    IReadOnlyList<ArbeitsgangAbgleich> Abgleich);

/// <summary>Änderung einer gespeicherten Kalkulation; <paramref name="Version"/> ist die zuletzt gelesene.</summary>
public sealed record KalkulationAenderung(int Version, Kalkulationsauftrag Auftrag);

/// <summary>
/// CRUD für gespeicherte Kalkulationen unter <c>/api/kalkulation</c>. Mandant aus der Sitzung;
/// ohne Datenbank 503.
/// </summary>
internal static class KalkulationEndpunkte
{
    public static void MapGespeicherteKalkulationen(this RouteGroupBuilder api)
    {
        // Ohne Datenbank liefert die Auswahl eine leere Liste (Kalkulieren geht weiter, Sätze von Hand).
        api.MapGet("/arbeitsplaetze", Arbeitsplaetze).Berechtigung(KalkulationBerechtigungen.Sehen);

        var gespeichert = api.MapGroup("").ErfordertDatenbankUndMandant();

        gespeichert.MapGet("", Liste).Berechtigung(KalkulationBerechtigungen.Sehen);
        gespeichert.MapGet("/{id:guid}", Lesen).Berechtigung(KalkulationBerechtigungen.Sehen);
        gespeichert.MapPost("", Anlegen).Berechtigung(KalkulationBerechtigungen.Anlegen);
        gespeichert.MapPut("/{id:guid}", Aendern).Berechtigung(KalkulationBerechtigungen.Aendern);
        gespeichert.MapDelete("/{id:guid}", Loeschen).Berechtigung(KalkulationBerechtigungen.Loeschen);
        // Änderungen am Einzelsatz: wer die Kalkulation sehen darf; Sätze/Zuschläge nur mit details.sehen.
        gespeichert.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(KalkulationBerechtigungen.Sehen);
        // Staffel einer gesicherten Kalkulation: auch ohne Sätze im Browser (Vertrieb); Herstellkosten filtert der Feldfilter.
        gespeichert.MapGet("/{id:guid}/staffel", Staffel).Berechtigung(KalkulationBerechtigungen.Sehen);
    }

    /// <summary>Kalkulationsliste (optional genau eine Nummer), neueste zuerst; Kennzahlen werden aus den gespeicherten Daten gerechnet.</summary>
    private static async Task<IResult> Liste(int? nummer, KalkulationDbContext db, CancellationToken ct)
    {
        var eintraege = await db.Kalkulationen.AsNoTracking()
            .Where(k => nummer == null || k.Nummer == nummer)
            .Include(k => k.Arbeitsgaenge).Include(k => k.Fremdleistungen).AsSplitQuery()
            .OrderByDescending(k => k.Nummer)
            .ToListAsync(ct);
        var liste = eintraege.Select(k =>
        {
            var ergebnis = Zuschlagskalkulation.Berechne(k.ZuAuftrag());
            return new KalkulationUebersicht(k.Id, k.Nummer, k.Bezeichnung, k.Losgroesse, ergebnis.Herstellkosten, ergebnis.VerkaufspreisJeStueck, k.Version, k.ErstelltAm, k.GeaendertAm);
        });
        return Results.Ok(liste.ToList());
    }

    /// <summary>Auswahl für Arbeitsgänge: nicht gesperrte Arbeitsplätze mit Stundensatz; ohne Fertigungsplanung oder Datenbank leer.</summary>
    private static async Task<IResult> Arbeitsplaetze(HttpContext http, CancellationToken ct)
    {
        var dienste = http.RequestServices;
        if (dienste.GetService<IArbeitsplatzAuskunft>() is not { } auskunft || !dienste.GetRequiredService<DatenbankOptionen>().IstKonfiguriert)
        {
            return Results.Ok(Array.Empty<ArbeitsplatzInfo>());
        }
        if (await PersistenzFilter.PruefeAsync(http) is { } problem)
        {
            return problem;
        }
        var alle = await auskunft.AlleAsync(ct);
        return Results.Ok(alle.Where(a => !a.Gesperrt).ToList());
    }

    private static async Task<IResult> Lesen(Guid id, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var eintrag = await Laden(db, id, ct);
        return eintrag is null ? NichtGefunden(id) : Results.Ok(await Detail(eintrag, dienste, ct));
    }

    private static async Task<IResult> Anlegen(Kalkulationsauftrag auftrag, KalkulationDbContext db, IServiceProvider dienste, Elementkatalog katalog, CancellationToken ct)
    {
        if (Pruefe(auftrag, katalog) is { } fehler)
        {
            return fehler;
        }
        var (vorbereitet, problem) = await Zuordnen(auftrag, null, dienste, ct);
        if (problem is not null)
        {
            return problem;
        }

        // Laufende Nummer je Mandant aus dem Nummernkreis; der eindeutige Index bleibt als Sicherung (z. B. Kreis zurückgesetzt).
        var nummern = dienste.GetRequiredService<INummernkreise>();
        for (var versuch = 1; ; versuch++)
        {
            var jetzt = DateTimeOffset.UtcNow;
            var naechste = checked((int)(await nummern.NaechsteAsync(KalkulationNummernbestand.Kreis, ct)).Laufnummer);
            var eintrag = new KalkulationEintrag { Id = Guid.CreateVersion7(), Nummer = naechste, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
            eintrag.Uebernehmen(vorbereitet!);
            db.Kalkulationen.Add(eintrag);
            try
            {
                await db.SaveChangesAsync(ct);
                return Results.Created($"/api/kalkulation/{eintrag.Id}", await Detail(eintrag, dienste, ct));
            }
            catch (DbUpdateException ex) when (versuch < 5 && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Nummer schon vergeben (Kreis zurückgesetzt oder Nummer außerhalb des Kreises entstanden): Kreis auf den Bestand ziehen.
                db.ChangeTracker.Clear();
                var hoechste = await db.Kalkulationen.MaxAsync(k => (int?)k.Nummer, ct) ?? 0;
                await nummern.NachziehenAsync(KalkulationNummernbestand.Kreis, hoechste.ToString(CultureInfo.InvariantCulture), ct);
            }
        }
    }

    private static async Task<IResult> Aendern(Guid id, KalkulationAenderung aenderung, KalkulationDbContext db, IServiceProvider dienste, Elementkatalog katalog, CancellationToken ct)
    {
        if (Pruefe(aenderung?.Auftrag, katalog) is { } fehler)
        {
            return fehler;
        }

        var eintrag = await Laden(db, id, ct, verfolgen: true);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        if (eintrag.Version != aenderung!.Version)
        {
            return Konflikt(eintrag.Version);
        }
        return await Speichern(eintrag, aenderung.Version, aenderung.Auftrag, db, dienste, ct);
    }

    /// <summary>Gemeinsamer Teil von PUT und „Detail speichern“: Arbeitsplatzzuordnung, neue Version, Konflikterkennung.</summary>
    internal static async Task<IResult> Speichern(KalkulationEintrag eintrag, int gelesen, Kalkulationsauftrag auftrag, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (vorbereitet, problem) = await Zuordnen(auftrag, eintrag.ZuAuftrag(), dienste, ct);
        if (problem is not null)
        {
            return problem;
        }

        // Die gelesene Version ist das Kriterium im UPDATE ... WHERE version = @alt.
        db.Entry(eintrag).Property(k => k.Version).OriginalValue = gelesen;
        eintrag.Uebernehmen(vorbereitet!);
        eintrag.Version = gelesen + 1;
        eintrag.GeaendertAm = DateTimeOffset.UtcNow;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt(null);
        }
        return Results.Ok(await Detail(eintrag, dienste, ct));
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

    private static async Task<IResult> Staffel(Guid id, [FromQuery] int[] losgroessen, KalkulationDbContext db, CancellationToken ct)
    {
        var eintrag = await Laden(db, id, ct);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        try
        {
            return Results.Ok(Zuschlagskalkulation.Staffel(eintrag.ZuAuftrag(), losgroessen));
        }
        catch (ArgumentException ex)
        {
            return Results.Problem(title: "Kalkulation nicht möglich", detail: ex.Message.Split(" (Parameter")[0], statusCode: StatusCodes.Status400BadRequest);
        }
    }

    private static async Task<IResult> Aenderungen(Guid id, KalkulationDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        // Nummern werden nach dem Löschen wieder vergeben: nur Einträge ab dem Anlegen dieses Satzes.
        var k = await db.Kalkulationen.Where(k => k.Id == id).Select(k => new { k.Nummer, k.ErstelltAm }).FirstOrDefaultAsync(ct);
        return k is null
            ? NichtGefunden(id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Kalkulation", k.Nummer.ToString(CultureInfo.InvariantCulture), Von: k.ErstelltAm), rechte, ct));
    }

    internal static Task<KalkulationEintrag?> Laden(KalkulationDbContext db, Guid id, CancellationToken ct, bool verfolgen = false)
    {
        var abfrage = db.Kalkulationen.Include(k => k.Arbeitsgaenge).Include(k => k.Fremdleistungen).AsSplitQuery();
        return (verfolgen ? abfrage : abfrage.AsNoTracking()).FirstOrDefaultAsync(k => k.Id == id, ct);
    }

    private static async Task<GespeicherteKalkulation> Detail(KalkulationEintrag eintrag, IServiceProvider dienste, CancellationToken ct)
    {
        var auftrag = eintrag.ZuAuftrag();
        var stamm = await Stamm(dienste, Arbeitsplatzzuordnung.Nummern(auftrag), ct);
        return new(
            eintrag.Id, eintrag.Nummer, eintrag.MandantNummer, eintrag.Version, eintrag.ErstelltAm, eintrag.GeaendertAm,
            auftrag, Zuschlagskalkulation.Berechne(auftrag), Arbeitsplatzzuordnung.Abgleichen(auftrag, stamm));
    }

    private static async Task<IReadOnlyDictionary<string, ArbeitsplatzInfo>> Stamm(IServiceProvider dienste, IReadOnlyList<string> nummern, CancellationToken ct) =>
        nummern.Count == 0 || dienste.GetService<IArbeitsplatzAuskunft>() is not { } auskunft
            ? new Dictionary<string, ArbeitsplatzInfo>()
            : await auskunft.LesenAsync(nummern, ct);

    /// <summary>Satzübernahme und Prüfung gegen den Arbeitsplatzstamm (siehe <see cref="Arbeitsplatzzuordnung.FuerSichern"/>).</summary>
    private static async Task<(Kalkulationsauftrag? Auftrag, IResult? Problem)> Zuordnen(Kalkulationsauftrag auftrag, Kalkulationsauftrag? bisher, IServiceProvider dienste, CancellationToken ct)
    {
        var stamm = await Stamm(dienste, Arbeitsplatzzuordnung.Nummern(auftrag, bisher), ct);
        var (vorbereitet, grund) = Arbeitsplatzzuordnung.FuerSichern(auftrag, bisher, stamm);
        return grund is null
            ? (vorbereitet, null)
            : (null, Results.Problem(title: "Kalkulation nicht möglich", detail: grund, statusCode: StatusCodes.Status400BadRequest));
    }

    /// <summary>Formale Prüfung und Probeberechnung: gespeichert wird nur, was sich rechnen lässt.</summary>
    internal static IResult? Pruefe(Kalkulationsauftrag? auftrag, Elementkatalog katalog)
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
            _ when auftrag.Arbeitsgaenge.Select(a => Detailrechner.PruefeFormal(a.Detail, katalog)).FirstOrDefault(g => g is not null) is { } detail
                => detail,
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

    internal static IResult NichtGefunden(Guid id) =>
        Results.Problem(title: "Kalkulation nicht gefunden", detail: $"Keine Kalkulation {id} für diesen Mandanten.", statusCode: StatusCodes.Status404NotFound);

    internal static IResult Konflikt(int? aktuelleVersion) =>
        Results.Problem(
            title: "Kalkulation wurde inzwischen geändert",
            detail: aktuelleVersion is { } v
                ? $"Aktuelle Version ist {v}. Bitte neu laden und die Änderung erneut vornehmen."
                : "Die Kalkulation wurde gleichzeitig geändert oder gelöscht. Bitte neu laden.",
            statusCode: StatusCodes.Status409Conflict);
}
