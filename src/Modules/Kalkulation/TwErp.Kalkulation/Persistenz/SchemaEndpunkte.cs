using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Zeile der Schemaliste (KS03).</summary>
public sealed record SchemaUebersicht(
    Guid Id, string Kennung, int SchemaVersion, string Bezeichnung, Schemastatus Status, DateOnly? GueltigAb, bool Vorgabe,
    int Zeilen, int Verwendungen, int Version, DateTimeOffset GeaendertAm);

/// <summary>Schemaversion mit Zeilen, Prüfergebnis und Verwendung (KS02/KS03); Sätze nur mit <c>kalkulation.details.sehen</c>.</summary>
public sealed record SchemaDetail(
    Guid Id, string Kennung, int SchemaVersion, string Bezeichnung, Schemastatus Status, DateOnly? GueltigAb, bool Vorgabe,
    int Version, DateTimeOffset ErstelltAm, DateTimeOffset GeaendertAm, IReadOnlyList<Schemazeilenvorgabe> Zeilen,
    IReadOnlyList<Schemafehler> Fehler, int Verwendungen, IReadOnlyList<int> Versionen);

/// <summary>Schema zur Auswahl in der Kalkulation (aktiv bzw. die Version der Kalkulation).</summary>
public sealed record SchemaAuswahl(string Kennung, int SchemaVersion, string Bezeichnung, Schemastatus Status, bool Vorgabe, IReadOnlyList<Schemazeilenvorgabe> Zeilen);

/// <summary>Neues Schema (KS01): Kennung, Bezeichnung, Zeilen; Version 1 als Entwurf.</summary>
public sealed record SchemaNeu(string Kennung, string Bezeichnung, IReadOnlyList<Schemazeilenvorgabe> Zeilen);

/// <summary>Änderung eines Entwurfs; <paramref name="Version"/> ist die zuletzt gelesene Zeilenversion.</summary>
public sealed record SchemaAenderung(int Version, string Bezeichnung, IReadOnlyList<Schemazeilenvorgabe> Zeilen);

/// <summary>Aktion an einer Schemaversion (aktivieren, neue Version, Vorgabe); <paramref name="GueltigAb"/> nur beim Aktivieren.</summary>
public sealed record SchemaAktion(int Version, DateOnly? GueltigAb = null);

/// <summary>Proberechnung eines Schemas an einer Kalkulation (gespeichert oder Beispielteil „Konsole“).</summary>
public sealed record SchemaProbe(string? Kennung, string? Bezeichnung, IReadOnlyList<Schemazeilenvorgabe> Zeilen, Guid? KalkulationId = null);

/// <summary>Ergebnis der Proberechnung mit Vergleich zum Schema der Kalkulation.</summary>
public sealed record SchemaProbeErgebnis(IReadOnlyList<Schemafehler> Fehler, string Kalkulation, Kalkulationsergebnis? Ergebnis, string VergleichSchema, decimal? VergleichPreisJePreiseinheit);

/// <summary>Schemata des Mandanten: Standardschema sicherstellen (M5), Schema für Rechnen und Sichern auflösen.</summary>
internal static class Schemabestand
{
    /// <summary>Legt STANDARD 1 als aktive Vorgabe an, wenn der Mandant noch kein Schema hat (Einrichtung, Migration M5).</summary>
    public static async Task SicherstellenAsync(KalkulationDbContext db, CancellationToken ct)
    {
        if (await db.Schemata.AnyAsync(ct))
        {
            return;
        }
        var jetzt = DateTimeOffset.UtcNow;
        var eintrag = new SchemaEintrag
        {
            Id = Guid.CreateVersion7(),
            Kennung = Standardschema.Kennung,
            SchemaVersion = 1,
            Status = Schemastatus.Aktiv,
            GueltigAb = Betriebsuhr.Tag(jetzt),
            Vorgabe = true,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        eintrag.Uebernehmen(Standardschema.Bezeichnung, Standardschema.Vorlage.Zeilen);
        db.Schemata.Add(eintrag);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Gleichzeitig angelegt: der andere Aufruf hat es geschafft.
            db.ChangeTracker.Clear();
        }
    }

    public static Task<SchemaEintrag?> LadenAsync(KalkulationDbContext db, Schemabezug bezug, CancellationToken ct) =>
        db.Schemata.AsNoTracking().Include(s => s.Zeilen).FirstOrDefaultAsync(s => s.Kennung == bezug.Kennung && s.SchemaVersion == bezug.Version, ct);

    /// <summary>Vorgabe des Mandanten: aktives Schema mit Kennzeichen, sonst das aktive STANDARD.</summary>
    public static async Task<SchemaEintrag?> VorgabeAsync(KalkulationDbContext db, CancellationToken ct)
    {
        await SicherstellenAsync(db, ct);
        var aktive = await db.Schemata.AsNoTracking().Include(s => s.Zeilen).Where(s => s.Status == Schemastatus.Aktiv).ToListAsync(ct);
        return aktive.FirstOrDefault(s => s.Vorgabe) ?? aktive.FirstOrDefault(s => s.Kennung == Standardschema.Kennung) ?? aktive.FirstOrDefault();
    }

    /// <summary>
    /// Schema zum Sichern: ohne Angabe die Vorgabe; sonst nur ein aktives Schema oder die abgelöste Version, auf der die
    /// Kalkulation schon steht (bestehende Kalkulationen bleiben auf ihrer Schemaversion, Konzept 4.2).
    /// </summary>
    public static async Task<(Kalkulationsschema? Schema, string? Fehler)> FuerSichernAsync(KalkulationDbContext db, Schemabezug? gewuenscht, Schemabezug? bisher, CancellationToken ct)
    {
        if (gewuenscht is null)
        {
            var vorgabe = await VorgabeAsync(db, ct);
            return vorgabe is null ? (null, "Es gibt kein aktives Kalkulationsschema.") : (vorgabe.ZuSchema(), null);
        }
        await SicherstellenAsync(db, ct);
        var eintrag = await LadenAsync(db, gewuenscht, ct);
        return eintrag switch
        {
            null => (null, $"Das Kalkulationsschema {gewuenscht} gibt es nicht."),
            { Status: Schemastatus.Aktiv } => (eintrag.ZuSchema(), null),
            { Status: Schemastatus.Abgeloest } when gewuenscht == bisher => (eintrag.ZuSchema(), null),
            { Status: Schemastatus.Abgeloest } => (null, $"Das Kalkulationsschema {gewuenscht} ist abgelöst; bitte die aktive Version wählen."),
            _ => (null, $"Das Kalkulationsschema {gewuenscht} ist ein Entwurf und muss erst aktiviert werden."),
        };
    }

    /// <summary>Schema zum Rechnen ohne Sichern: jede aktive oder abgelöste Version; ohne Datenbank nur STANDARD 1.</summary>
    public static async Task<(Kalkulationsschema? Schema, IResult? Problem)> FuerRechnenAsync(HttpContext http, Schemabezug? bezug, CancellationToken ct)
    {
        var ohne = bezug is null || bezug == Standardschema.Vorlage.Bezug;
        if (!http.RequestServices.GetRequiredService<DatenbankOptionen>().IstKonfiguriert)
        {
            return ohne ? (Standardschema.Vorlage, null) : (null, Problem($"Das Kalkulationsschema {bezug} gibt es ohne Datenbank nicht."));
        }
        if (await PersistenzFilter.PruefeAsync(http) is { } problem)
        {
            return (null, problem);
        }
        var db = http.RequestServices.GetRequiredService<KalkulationDbContext>();
        if (bezug is null)
        {
            return (await VorgabeAsync(db, ct))?.ZuSchema() is { } v ? (v, null) : (Standardschema.Vorlage, null);
        }
        await SicherstellenAsync(db, ct);
        var eintrag = await LadenAsync(db, bezug, ct);
        return eintrag is null || eintrag.Status == Schemastatus.Entwurf
            ? (null, Problem($"Das Kalkulationsschema {bezug} gibt es nicht oder es ist noch ein Entwurf."))
            : (eintrag.ZuSchema(), null);
    }

    /// <summary>Alle Schemaversionen des Mandanten nach Bezug (für die Liste).</summary>
    public static async Task<Dictionary<Schemabezug, Kalkulationsschema>> AlleAsync(KalkulationDbContext db, CancellationToken ct) =>
        (await db.Schemata.AsNoTracking().Include(s => s.Zeilen).ToListAsync(ct)).ToDictionary(s => new Schemabezug(s.Kennung, s.SchemaVersion), s => s.ZuSchema());

    public static IResult Problem(string detail) =>
        Results.Problem(title: "Kalkulation nicht möglich", detail: detail, statusCode: StatusCodes.Status400BadRequest);
}

/// <summary>
/// Kalkulationsschema als Daten je Mandant unter <c>/api/kalkulation/schemata</c> (KS01–KS03, Konzept 4): Entwurf anlegen
/// und ändern, aktivieren (Prüfungen, löst die aktive Version ab), neue Version, Vorgabe, Proberechnung, Änderungen.
/// </summary>
internal static class SchemaEndpunkte
{
    public static void MapSchemata(this RouteGroupBuilder api)
    {
        // Auswahl in der Kalkulation (KA01/KA02): auch ohne Datenbank (dann nur STANDARD 1).
        api.MapGet("/schemata/auswahl", Auswahl).Berechtigung(KalkulationBerechtigungen.Sehen);

        var g = api.MapGroup("/schemata").ErfordertDatenbankUndMandant();
        g.MapGet("", Liste).Berechtigung(KalkulationBerechtigungen.SchemaSehen);
        g.MapGet("/{id:guid}", Lesen).Berechtigung(KalkulationBerechtigungen.SchemaSehen);
        g.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(KalkulationBerechtigungen.SchemaSehen);
        // Nennt Preise zu frei wählbaren Zeilen: nur mit Sicht auf die Kosten.
        g.MapPost("/probe", Probe).Berechtigung(KalkulationBerechtigungen.SchemaSehen).Berechtigung(KalkulationBerechtigungen.Details);
        g.MapPost("", Anlegen).Berechtigung(KalkulationBerechtigungen.SchemaAendern);
        g.MapPut("/{id:guid}", Aendern).Berechtigung(KalkulationBerechtigungen.SchemaAendern);
        g.MapDelete("/{id:guid}", Loeschen).Berechtigung(KalkulationBerechtigungen.SchemaAendern);
        g.MapPost("/{id:guid}/aktivieren", Aktivieren).Berechtigung(KalkulationBerechtigungen.SchemaAendern);
        g.MapPost("/{id:guid}/neue-version", NeueVersion).Berechtigung(KalkulationBerechtigungen.SchemaAendern);
        g.MapPost("/{id:guid}/vorgabe", AlsVorgabe).Berechtigung(KalkulationBerechtigungen.SchemaAendern);
        g.MapPost("/{id:guid}/stilllegen", Stilllegen).Berechtigung(KalkulationBerechtigungen.SchemaAendern);
    }

    private static async Task<IResult> Auswahl(HttpContext http, string? kennung, int? version, CancellationToken ct)
    {
        if (!http.RequestServices.GetRequiredService<DatenbankOptionen>().IstKonfiguriert)
        {
            var v = Standardschema.Vorlage;
            return Results.Ok(new[] { new SchemaAuswahl(v.Kennung, v.Version, Standardschema.Bezeichnung, Schemastatus.Aktiv, true, v.Zeilen) });
        }
        if (await PersistenzFilter.PruefeAsync(http) is { } problem)
        {
            return problem;
        }
        var db = http.RequestServices.GetRequiredService<KalkulationDbContext>();
        var vorgabe = await Schemabestand.VorgabeAsync(db, ct);
        var liste = await db.Schemata.AsNoTracking().Include(s => s.Zeilen)
            .Where(s => s.Status == Schemastatus.Aktiv || (s.Kennung == kennung && s.SchemaVersion == version))
            .OrderBy(s => s.Kennung).ThenBy(s => s.SchemaVersion).ToListAsync(ct);
        return Results.Ok(liste.Select(s => new SchemaAuswahl(s.Kennung, s.SchemaVersion, s.Bezeichnung, s.Status, s.Id == vorgabe?.Id, s.ZuSchema().Zeilen)).ToList());
    }

    private static async Task<IResult> Liste(KalkulationDbContext db, CancellationToken ct)
    {
        await Schemabestand.SicherstellenAsync(db, ct);
        var verwendung = await Verwendungen(db, ct);
        var liste = await db.Schemata.AsNoTracking().Include(s => s.Zeilen).OrderBy(s => s.Kennung).ThenByDescending(s => s.SchemaVersion).ToListAsync(ct);
        return Results.Ok(liste.Select(s => new SchemaUebersicht(s.Id, s.Kennung, s.SchemaVersion, s.Bezeichnung, s.Status, s.GueltigAb, s.Vorgabe,
            s.Zeilen.Count, verwendung.GetValueOrDefault((s.Kennung, s.SchemaVersion)), s.Version, s.GeaendertAm)).ToList());
    }

    private static async Task<Dictionary<(string, int), int>> Verwendungen(KalkulationDbContext db, CancellationToken ct) =>
        (await db.Kalkulationen.AsNoTracking().GroupBy(k => new { k.SchemaKennung, k.SchemaVersion })
            .Select(g => new { g.Key.SchemaKennung, g.Key.SchemaVersion, Anzahl = g.Count() }).ToListAsync(ct))
        .ToDictionary(x => (x.SchemaKennung, x.SchemaVersion), x => x.Anzahl);

    private static Task<SchemaEintrag?> Laden(KalkulationDbContext db, Guid id, CancellationToken ct, bool verfolgen = false)
    {
        var abfrage = db.Schemata.Include(s => s.Zeilen);
        return (verfolgen ? abfrage : abfrage.AsNoTracking()).FirstOrDefaultAsync(s => s.Id == id, ct);
    }

    private static async Task<SchemaDetail> Detail(KalkulationDbContext db, SchemaEintrag s, CancellationToken ct)
    {
        var verwendungen = await db.Kalkulationen.CountAsync(k => k.SchemaKennung == s.Kennung && k.SchemaVersion == s.SchemaVersion, ct);
        var versionen = await db.Schemata.Where(x => x.Kennung == s.Kennung).OrderBy(x => x.SchemaVersion).Select(x => x.SchemaVersion).ToListAsync(ct);
        var schema = s.ZuSchema();
        return new(s.Id, s.Kennung, s.SchemaVersion, s.Bezeichnung, s.Status, s.GueltigAb, s.Vorgabe, s.Version, s.ErstelltAm, s.GeaendertAm,
            schema.Zeilen, Schemapruefung.Pruefe(schema), verwendungen, versionen);
    }

    private static async Task<IResult> Lesen(Guid id, KalkulationDbContext db, CancellationToken ct) =>
        await Laden(db, id, ct) is { } s ? Results.Ok(await Detail(db, s, ct)) : NichtGefunden(id);

    /// <summary>Formale Prüfung eines Entwurfs (Längen, Kennung, Zeilenzahl); die fachlichen Regeln erst beim Aktivieren.</summary>
    private static IResult? PruefeFormal(string? kennung, string? bezeichnung, IReadOnlyList<Schemazeilenvorgabe>? zeilen)
    {
        if (zeilen is null || zeilen.Any(z => z is null || z.Kostenarten is null || z.Basis is null))
        {
            return Ungueltig([new("zeilen", "Die Zeilen fehlen oder sind unvollständig.")]);
        }
        var schema = new Kalkulationsschema(kennung ?? "", 1, zeilen, bezeichnung);
        var formal = Schemapruefung.Pruefe(schema)
            .Where(f => f.Feld is "kennung" or "bezeichnung" || f.Feld.EndsWith(".nummer", StringComparison.Ordinal) || f.Feld.EndsWith(".bezeichnung", StringComparison.Ordinal)
                || (f.Feld == "zeilen" && f.Meldung.StartsWith("Das Schema hat mehr", StringComparison.Ordinal)))
            .ToList();
        return formal.Count == 0 ? null : Ungueltig(formal);
    }

    private static IResult Ungueltig(IReadOnlyList<Schemafehler> fehler) =>
        Results.ValidationProblem(
            fehler.GroupBy(f => f.Feld).ToDictionary(g => g.Key, g => g.Select(f => f.Meldung).ToArray()),
            detail: string.Join(" ", fehler.Select(f => f.Meldung)),
            title: "Kalkulationsschema ungültig");

    private static async Task<IResult> Anlegen(SchemaNeu? neu, KalkulationDbContext db, CancellationToken ct)
    {
        var kennung = neu?.Kennung?.Trim().ToUpperInvariant() ?? "";
        if (PruefeFormal(kennung, neu?.Bezeichnung, neu?.Zeilen) is { } fehler)
        {
            return fehler;
        }
        await Schemabestand.SicherstellenAsync(db, ct);
        if (await db.Schemata.AnyAsync(s => s.Kennung == kennung, ct))
        {
            return Ungueltig([new("kennung", $"Ein Schema {kennung} gibt es schon; für eine Änderung dort eine neue Version anlegen.")]);
        }
        var jetzt = DateTimeOffset.UtcNow;
        var eintrag = new SchemaEintrag { Id = Guid.CreateVersion7(), Kennung = kennung, SchemaVersion = 1, Status = Schemastatus.Entwurf, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
        eintrag.Uebernehmen(neu!.Bezeichnung, neu.Zeilen);
        db.Schemata.Add(eintrag);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Ungueltig([new("kennung", $"Ein Schema {kennung} gibt es schon.")]);
        }
        return Results.Created($"/api/kalkulation/schemata/{eintrag.Id}", await Detail(db, eintrag, ct));
    }

    private static async Task<IResult> Aendern(Guid id, SchemaAenderung? aenderung, KalkulationDbContext db, CancellationToken ct)
    {
        var eintrag = await Laden(db, id, ct, verfolgen: true);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        if (PruefeFormal(eintrag.Kennung, aenderung?.Bezeichnung, aenderung?.Zeilen) is { } fehler)
        {
            return fehler;
        }
        if (eintrag.Version != aenderung!.Version)
        {
            return Konflikt(eintrag.Version);
        }
        if (eintrag.Status != Schemastatus.Entwurf)
        {
            return NurEntwurf(eintrag);
        }
        eintrag.Uebernehmen(aenderung.Bezeichnung, aenderung.Zeilen);
        return await Sichern(db, eintrag, aenderung.Version, ct);
    }

    private static async Task<IResult> Sichern(KalkulationDbContext db, SchemaEintrag eintrag, int gelesen, CancellationToken ct)
    {
        db.Entry(eintrag).Property(s => s.Version).OriginalValue = gelesen;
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
        return Results.Ok(await Detail(db, eintrag, ct));
    }

    private static async Task<IResult> Aktivieren(Guid id, SchemaAktion? aktion, KalkulationDbContext db, TimeProvider zeit, CancellationToken ct)
    {
        var eintrag = await Laden(db, id, ct, verfolgen: true);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        if (aktion is null || eintrag.Version != aktion.Version)
        {
            return Konflikt(eintrag.Version);
        }
        if (eintrag.Status != Schemastatus.Entwurf)
        {
            return NurEntwurf(eintrag);
        }
        if (Schemapruefung.Pruefe(eintrag.ZuSchema()) is { Count: > 0 } fehler)
        {
            return Ungueltig(fehler);
        }
        var bisher = await db.Schemata.Where(s => s.Kennung == eintrag.Kennung && s.Status == Schemastatus.Aktiv).ToListAsync(ct);
        foreach (var alt in bisher)
        {
            alt.Status = Schemastatus.Abgeloest;
            eintrag.Vorgabe |= alt.Vorgabe;
            alt.Vorgabe = false;
            alt.Version++;
            alt.GeaendertAm = DateTimeOffset.UtcNow;
        }
        eintrag.Status = Schemastatus.Aktiv;
        eintrag.GueltigAb = aktion.GueltigAb ?? Betriebsuhr.Heute(zeit);
        return await Sichern(db, eintrag, aktion.Version, ct);
    }

    private static async Task<IResult> NeueVersion(Guid id, SchemaAktion? aktion, KalkulationDbContext db, CancellationToken ct)
    {
        var quelle = await Laden(db, id, ct);
        if (quelle is null)
        {
            return NichtGefunden(id);
        }
        if (aktion is null || quelle.Version != aktion.Version)
        {
            return Konflikt(quelle.Version);
        }
        if (await db.Schemata.FirstOrDefaultAsync(s => s.Kennung == quelle.Kennung && s.Status == Schemastatus.Entwurf, ct) is { } entwurf)
        {
            return Ungueltig([new("schemaVersion", $"Von {quelle.Kennung} gibt es schon den Entwurf Version {entwurf.SchemaVersion}; bitte dort weiterarbeiten.")]);
        }
        var naechste = await db.Schemata.Where(s => s.Kennung == quelle.Kennung).MaxAsync(s => s.SchemaVersion, ct) + 1;
        var jetzt = DateTimeOffset.UtcNow;
        var neu = new SchemaEintrag { Id = Guid.CreateVersion7(), Kennung = quelle.Kennung, SchemaVersion = naechste, Status = Schemastatus.Entwurf, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
        neu.Uebernehmen(quelle.Bezeichnung, quelle.ZuSchema().Zeilen);
        db.Schemata.Add(neu);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/kalkulation/schemata/{neu.Id}", await Detail(db, neu, ct));
    }

    private static async Task<IResult> AlsVorgabe(Guid id, SchemaAktion? aktion, KalkulationDbContext db, CancellationToken ct)
    {
        var eintrag = await Laden(db, id, ct, verfolgen: true);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        if (aktion is null || eintrag.Version != aktion.Version)
        {
            return Konflikt(eintrag.Version);
        }
        if (eintrag.Status != Schemastatus.Aktiv)
        {
            return Ungueltig([new("vorgabe", "Vorgabe für neue Kalkulationen kann nur ein aktives Schema sein.")]);
        }
        foreach (var andere in await db.Schemata.Where(s => s.Vorgabe && s.Id != id).ToListAsync(ct))
        {
            andere.Vorgabe = false;
            andere.Version++;
        }
        eintrag.Vorgabe = true;
        return await Sichern(db, eintrag, aktion.Version, ct);
    }

    /// <summary>
    /// Aktives Schema ohne Nachfolger ablösen, damit Test- und Fehlanlagen aus der Auswahl verschwinden. Nur wenn es weder
    /// Vorgabe ist noch eine Kalkulation es verwendet; zurück geht es über eine neue Version.
    /// </summary>
    private static async Task<IResult> Stilllegen(Guid id, SchemaAktion? aktion, KalkulationDbContext db, CancellationToken ct)
    {
        var eintrag = await Laden(db, id, ct, verfolgen: true);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        if (aktion is null || eintrag.Version != aktion.Version)
        {
            return Konflikt(eintrag.Version);
        }
        if (eintrag.Status != Schemastatus.Aktiv)
        {
            return NichtStilllegbar($"Schema {eintrag.Bezugstext} ist {Statustext(eintrag.Status)}; stilllegen lässt sich nur ein aktives.");
        }
        // Ohne gekennzeichnete Vorgabe gilt ein Ersatz (Schemabestand.VorgabeAsync); auch der muss aktiv bleiben.
        if (eintrag.Vorgabe || (await Schemabestand.VorgabeAsync(db, ct))?.Id == id)
        {
            return NichtStilllegbar($"Schema {eintrag.Bezugstext} ist die Vorgabe für neue Kalkulationen; bitte zuerst ein anderes Schema als Vorgabe setzen.");
        }
        var verwendungen = await db.Kalkulationen.CountAsync(k => k.SchemaKennung == eintrag.Kennung && k.SchemaVersion == eintrag.SchemaVersion, ct);
        if (verwendungen > 0)
        {
            return NichtStilllegbar($"Schema {eintrag.Bezugstext} wird in {verwendungen} {(verwendungen == 1 ? "Kalkulation" : "Kalkulationen")} verwendet; ablösen lässt es sich mit einer neuen Version.");
        }
        eintrag.Status = Schemastatus.Abgeloest;
        return await Sichern(db, eintrag, aktion.Version, ct);
    }

    private static IResult NichtStilllegbar(string detail) =>
        Results.Problem(title: "Kalkulationsschema nicht stillgelegt", detail: detail, statusCode: StatusCodes.Status409Conflict);

    private static async Task<IResult> Loeschen(Guid id, int? version, KalkulationDbContext db, CancellationToken ct)
    {
        var eintrag = await Laden(db, id, ct, verfolgen: true);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        if (version is { } v && v != eintrag.Version)
        {
            return Konflikt(eintrag.Version);
        }
        if (eintrag.Status != Schemastatus.Entwurf)
        {
            return Results.Problem(title: "Kalkulationsschema in Verwendung",
                detail: $"Schema {eintrag.Bezugstext} ist {Statustext(eintrag.Status)} und bleibt für gesicherte Kalkulationen erhalten; löschen lässt sich nur ein Entwurf, ein nicht verwendetes aktives Schema stilllegen.",
                statusCode: StatusCodes.Status409Conflict);
        }
        db.Schemata.Remove(eintrag);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Proberechnung: Schema prüfen und an einer Kalkulation (Vorgabe: Beispielteil „Konsole“, 50 Stück) rechnen.</summary>
    private static async Task<IResult> Probe(SchemaProbe? probe, KalkulationDbContext db, CancellationToken ct)
    {
        if (probe?.Zeilen is null || probe.Zeilen.Any(z => z is null || z.Kostenarten is null || z.Basis is null))
        {
            return Ungueltig([new("zeilen", "Die Zeilen fehlen oder sind unvollständig.")]);
        }
        var schema = new Kalkulationsschema(string.IsNullOrWhiteSpace(probe.Kennung) ? "PROBE" : probe.Kennung.Trim().ToUpperInvariant(), 1,
            [.. probe.Zeilen.Select(z => z with { Nummer = z.Nummer?.Trim() ?? "", Basis = [.. z.Basis.Select(b => b?.Trim() ?? "")] })],
            string.IsNullOrWhiteSpace(probe.Bezeichnung) ? "Probe" : probe.Bezeichnung);
        var auftrag = Beispielkalkulation.Konsole();
        var name = $"Beispielteil „{auftrag.Bezeichnung}“";
        Kalkulationsschema vergleich = Standardschema.Vorlage;
        if (probe.KalkulationId is { } kid)
        {
            var k = await KalkulationEndpunkte.Laden(db, kid, ct);
            if (k is null)
            {
                return KalkulationEndpunkte.NichtGefunden(kid);
            }
            auftrag = k.ZuAuftrag();
            name = $"Kalkulation {k.Nummer} „{k.Bezeichnung}“";
            vergleich = (await Schemabestand.LadenAsync(db, auftrag.Schema!, ct))?.ZuSchema() ?? Standardschema.Vorlage;
        }
        decimal? vergleichPreis = null;
        try
        {
            vergleichPreis = Kalkulationsrechnung.Berechne(auftrag, vergleich).PreisJePreiseinheit;
        }
        catch (ArgumentException)
        {
            // Vergleich nicht rechenbar: nur ohne Vergleich zeigen.
        }
        var fehler = Schemapruefung.Pruefe(schema);
        Kalkulationsergebnis? ergebnis = null;
        if (fehler.Count == 0)
        {
            try
            {
                // Übersteuerte Sätze gelten nur, wenn die Zeile im Probeschema übersteuerbar ist.
                var saetze = auftrag.Saetze.Where(s => schema.Zeilen.Any(z => z.Nummer == s.Zeile && z.HatSatz && z.Uebersteuerbar)).ToList();
                ergebnis = Kalkulationsrechnung.Berechne(auftrag with { Saetze = saetze }, schema);
            }
            catch (ArgumentException ex)
            {
                fehler = [new("zeilen", ex.Message.Split(" (Parameter")[0])];
            }
        }
        return Results.Ok(new SchemaProbeErgebnis(fehler, name, ergebnis, vergleich.Bezug.ToString(), vergleichPreis));
    }

    private static async Task<IResult> Aenderungen(Guid id, KalkulationDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var s = await db.Schemata.Where(s => s.Id == id).Select(s => new { s.Kennung, s.SchemaVersion, s.ErstelltAm }).FirstOrDefaultAsync(ct);
        return s is null
            ? NichtGefunden(id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Kalkulationsschema",
                $"{s.Kennung} {s.SchemaVersion.ToString(CultureInfo.InvariantCulture)}", Von: s.ErstelltAm), rechte, ct));
    }

    private static string Statustext(Schemastatus status) => status switch
    {
        Schemastatus.Aktiv => "aktiv",
        Schemastatus.Abgeloest => "abgelöst",
        _ => "ein Entwurf",
    };

    private static IResult NurEntwurf(SchemaEintrag s) =>
        Results.Problem(title: "Schema nicht änderbar",
            detail: $"Schema {s.Bezugstext} ist {Statustext(s.Status)}; geändert wird nur ein Entwurf. Für eine Änderung „Neue Version“ anlegen.",
            statusCode: StatusCodes.Status409Conflict);

    private static IResult NichtGefunden(Guid id) =>
        Results.Problem(title: "Kalkulationsschema nicht gefunden", detail: $"Kein Kalkulationsschema {id} für diesen Mandanten.", statusCode: StatusCodes.Status404NotFound);

    private static IResult Konflikt(int? aktuelleVersion) =>
        Results.Problem(
            title: "Kalkulationsschema wurde inzwischen geändert",
            detail: aktuelleVersion is { } v ? $"Aktuelle Version ist {v}. Bitte neu laden." : "Das Schema wurde gleichzeitig geändert. Bitte neu laden.",
            statusCode: StatusCodes.Status409Conflict,
            extensions: aktuelleVersion is { } a ? new Dictionary<string, object?> { ["aktuelleVersion"] = a } : null);
}
