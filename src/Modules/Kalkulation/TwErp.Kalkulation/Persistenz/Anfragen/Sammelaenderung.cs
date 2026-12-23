using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <param name="Kalkulationsversion">Zeilenversion der Kalkulation in der Vorschau; beim Ausführen Pflicht, wenn die Position eine hat.</param>
public sealed record Sammelposition(Guid Id, int Version, int? Kalkulationsversion = null);

/// <summary>Eine Änderung für mehrere Positionen; null bzw. false = bleibt, wie es ist.</summary>
/// <param name="Hauptmenge">Nur zusammen mit oder statt der Staffel; fehlt sie, gilt die Regel der Anfrage.</param>
/// <param name="Richtpreise">Material- und Fremdleistungspreise auf den heutigen Stand (KA12, KA13).</param>
public sealed record Sammelauftrag(IReadOnlyList<Sammelposition>? Positionen, IReadOnlyList<int>? Staffelmengen = null, int? Hauptmenge = null, Schemabezug? Kalkulationsschema = null, bool Richtpreise = false);

/// <summary>Preis der Position bei ihrer Hauptmenge.</summary>
public sealed record Sammelpreis(int Menge, int Preiseinheit, decimal PreisJePreiseinheit);

/// <param name="Vorher">Gesicherter Preis; null ohne Kalkulation.</param>
/// <param name="Aenderungen">Was sich ändert, in Klartext; leer = nichts.</param>
/// <param name="Hindernis">Warum die Position nicht mitgeht; sie bleibt dann unverändert.</param>
public sealed record Sammelzeile(Guid Id, int Position, int Version, int? Kalkulation, int? Kalkulationsversion, string Zeichnungsnummer, string Bezeichnung, Sammelpreis? Vorher, Sammelpreis? Nachher,
    IReadOnlyList<string> Aenderungen, string? Hindernis);

public sealed record Sammelvorschau(IReadOnlyList<Sammelzeile> Zeilen, int Aenderbar);

/// <summary>
/// Staffel, Schema oder Preisstand für mehrere Positionen ändern. Die Vorschau rechnet jede Position mit denselben Regeln wie das Sichern und ändert nichts;
/// ausgeführt wird genau das Gezeigte, ganz oder gar nicht: Hat inzwischen jemand eine der Positionen oder Kalkulationen geändert, bleibt alles stehen (409).
/// </summary>
internal static class Sammelaenderung
{
    public const int Hoechstens = 200;

    public static void MapSammelaenderung(this RouteGroupBuilder g)
    {
        g.MapPost("/{id:guid}/positionen/sammelaenderung/vorschau", Vorschau).Berechtigung(KalkulationBerechtigungen.Aendern);
        g.MapPost("/{id:guid}/positionen/sammelaenderung", Ausfuehren).Berechtigung(KalkulationBerechtigungen.Aendern);
    }

    private sealed record Plan(AnfragepositionEintrag Position, KalkulationEintrag? Kalkulation, Kalkulationsauftrag? Auftrag, Kalkulationsschema? Schema, Sammelzeile Zeile);

    private static async Task<IResult> Vorschau(Guid id, Sammelauftrag? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (plan, problem) = await PlanenAsync(id, e, db, dienste, ct);
        db.ChangeTracker.Clear();
        return problem ?? Results.Ok(new Sammelvorschau([.. plan!.Select(p => p.Zeile)], plan!.Count(p => p.Zeile is { Hindernis: null, Aenderungen.Count: > 0 })));
    }

    private static async Task<IResult> Ausfuehren(Guid id, Sammelauftrag? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (plan, problem) = await PlanenAsync(id, e, db, dienste, ct);
        if (problem is not null)
        {
            return problem;
        }
        foreach (var p in plan!)
        {
            var gelesen = e!.Positionen!.First(x => x.Id == p.Position.Id);
            if (p.Zeile.Hindernis is { } hindernis)
            {
                return AnfrageAntworten.Gesperrt($"Position {p.Position.Position}: {hindernis} Nichts ist geändert.");
            }
            if (p.Kalkulation?.Version != gelesen.Kalkulationsversion)
            {
                return AnfrageAntworten.Konflikt($"Die Kalkulation zu Position {p.Position.Position}");
            }
            if (p.Zeile.Aenderungen.Count == 0)
            {
                // Nichts zu ändern: die Position behält ihren Stand und ihre Version.
                db.Entry(p.Position).State = EntityState.Unchanged;
                continue;
            }
            if (p.Kalkulation is { } k)
            {
                KalkulationEndpunkte.Uebernehmen(db, k, k.Version, p.Auftrag!, p.Schema!, dienste);
            }
            p.Position.Geaendert(db, gelesen.Version);
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AnfrageAntworten.Konflikt("Eine der Positionen");
        }
        return await AnfrageLeser.MappeAsync(db, a => a.Id == id, dienste, ct) is { } m ? Results.Ok(m) : AnfrageAntworten.NichtGefunden("Die Anfrage");
    }

    /// <summary>Jede Position mit ihrem neuen Stand; die Vorgaben stehen danach schon an den (verfolgten) Positionen, gesichert ist nichts.</summary>
    private static async Task<(List<Plan>? Plan, IResult? Problem)> PlanenAsync(Guid id, Sammelauftrag? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (a, offen) = await AnfrageEndpunkte.OffeneAsync(db, id, ct);
        if (offen is not null)
        {
            return (null, offen);
        }
        var gewaehlt = (e?.Positionen ?? []).Where(p => p is not null).DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Version);
        if (gewaehlt.Count is 0 or > Hoechstens)
        {
            return (null, AnfrageAntworten.Ungueltig("positionen", $"1 bis {Hoechstens} Positionen wählen."));
        }
        var mengen = e!.Staffelmengen is { Count: > 0 } || e.Hauptmenge is not null;
        if (!mengen && e.Kalkulationsschema is null && !e.Richtpreise)
        {
            return (null, AnfrageAntworten.Ungueltig("staffelmengen", "Angeben, was sich ändern soll."));
        }
        var fehler = new Dictionary<string, string>();
        await AnfrageEndpunkte.MengenAsync(new(e.Staffelmengen, e.Hauptmenge, null, e.Kalkulationsschema), null, fehler, db, ct);
        if (fehler.Count > 0)
        {
            return (null, AnfrageAntworten.Ungueltig(fehler, "Sammeländerung nicht möglich"));
        }
        var ids = gewaehlt.Keys.ToList();
        var positionen = await db.Anfragepositionen.Where(p => p.AnfrageId == id && ids.Contains(p.Id)).OrderBy(p => p.Position).ToListAsync(ct);
        if (positionen.Count != gewaehlt.Count)
        {
            return (null, AnfrageAntworten.Konflikt("Die Anfrage"));
        }
        if (positionen.FirstOrDefault(p => p.Version != gewaehlt[p.Id]) is { } geaendert)
        {
            return (null, AnfrageAntworten.Konflikt($"Position {geaendert.Position}"));
        }
        List<Plan> plan = [];
        foreach (var p in positionen)
        {
            plan.Add(await PositionAsync(a!, p, e, mengen, db, dienste, ct));
        }
        return (plan, null);
    }

    private static async Task<Plan> PositionAsync(AnfrageEintrag a, AnfragepositionEintrag p, Sammelauftrag e, bool mengen, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var k = p.Kalkulation is { } nummer
            ? await db.Kalkulationen.Include(x => x.Arbeitsgaenge).Include(x => x.Einmalkosten).Include(x => x.Materialpositionen).AsSplitQuery().FirstOrDefaultAsync(x => x.Nummer == nummer && x.Status == Versionsstatus.InArbeit, ct)
            : null;
        var vorher = k is { PreisJePreiseinheit: { } preis } ? new Sammelpreis(k.Losgroesse, k.Preiseinheit, preis) : null;
        Plan Ergebnis(string? hindernis, IReadOnlyList<string> aenderungen, Sammelpreis? nachher = null, Kalkulationsauftrag? auftrag = null, Kalkulationsschema? schema = null) =>
            new(p, k, auftrag, schema, new(p.Id, p.Position, p.Version, p.Kalkulation, k?.Version, p.Zeichnungsnummer, p.Bezeichnung, vorher, nachher, aenderungen, hindernis));

        if (Kalkulationsbezug.Fremd(p, dienste))
        {
            return Ergebnis($"{p.Bearbeiter ?? "Jemand anderes"} bearbeitet sie.", []);
        }
        if (p.Stand is Positionsstand.NichtMachbar or Positionsstand.Freigegeben)
        {
            return Ergebnis(p.Stand == Positionsstand.Freigegeben ? "Sie ist freigegeben; erst eine neue Version beginnen." : "Sie ist als nicht machbar gekennzeichnet.", []);
        }
        List<string> aenderungen = [];
        var (alt, kalkuliert) = (p.Vorgabe(a), k?.ZuAuftrag());
        if (mengen)
        {
            var staffel = e.Staffelmengen is { Count: > 0 } s ? AnfrageEintrag.MengenText(s) : p.Staffelmengen;
            var haupt = e.Hauptmenge ?? (e.Staffelmengen is { Count: > 0 } ? null : p.Hauptmenge);
            // Was der Anfrage gleicht, ist keine Abweichung: spätere Änderungen am Kopf gelten dann auch hier.
            (p.Staffelmengen, p.Hauptmenge) = (staffel == a.Staffelmengen ? null : staffel, haupt == a.Hauptmenge ? null : haupt);
        }
        if (e.Kalkulationsschema is { } neuesSchema)
        {
            (p.SchemaKennung, p.SchemaVersion) = neuesSchema == a.Schema ? ((string?)null, (int?)null) : (neuesSchema.Kennung, neuesSchema.Version);
        }
        var v = p.Vorgabe(a);
        var (altMengen, altHaupt) = kalkuliert is null ? (alt.Staffelmengen, alt.Hauptmenge) : (Staffelregeln.Mengen(kalkuliert.Losgroesse, kalkuliert.Staffelmengen), kalkuliert.Losgroesse);
        if (mengen && (!altMengen.SequenceEqual(v.Staffelmengen) || altHaupt != v.Hauptmenge))
        {
            aenderungen.Add($"Mengen {string.Join(" / ", altMengen)} (Hauptmenge {altHaupt}) → {string.Join(" / ", v.Staffelmengen)} (Hauptmenge {v.Hauptmenge})");
        }
        var altSchema = kalkuliert?.Schema ?? alt.Schema;
        if (e.Kalkulationsschema is { } ziel && ziel != altSchema)
        {
            aenderungen.Add($"Schema {altSchema?.ToString() ?? "Vorgabe"} → {ziel}");
        }
        if (k is null)
        {
            return p.Kalkulation is not null ? Ergebnis("Ihre Kalkulation ist nicht in Arbeit.", []) : Ergebnis(aenderungen.Count == 0 && e.Richtpreise ? "Sie hat noch keine Kalkulation." : null, aenderungen);
        }

        var auftrag = mengen ? kalkuliert! with { Losgroesse = v.Hauptmenge, Staffelmengen = v.Staffelmengen } : kalkuliert!;
        if (e.Kalkulationsschema is { } schemawechsel && schemawechsel != auftrag.Schema)
        {
            if (!await dienste.GetRequiredService<IBerechtigungen>().HatAsync(KalkulationBerechtigungen.ZuschlaegeAendern, ct))
            {
                return Ergebnis("Für den Schemawechsel einer Kalkulation fehlt das Recht „Zuschläge und Gewinn ändern“.", []);
            }
            var erlaubt = (await Schemabestand.LadenAsync(db, schemawechsel, ct))!.ZuSchema().Zeilen.Where(z => z.HatSatz && z.Uebersteuerbar).Select(z => z.Nummer).ToHashSet(StringComparer.Ordinal);
            var weg = auftrag.Saetze.Where(s => !erlaubt.Contains(s.Zeile)).Select(s => s.Zeile).ToList();
            if (weg.Count > 0)
            {
                aenderungen.Add($"Übersteuerte Sätze der Zeilen {string.Join(", ", weg)} entfallen, das neue Schema hat sie nicht");
            }
            auftrag = auftrag with { Schema = schemawechsel, Saetze = [.. auftrag.Saetze.Where(s => erlaubt.Contains(s.Zeile))] };
        }
        if (e.Richtpreise)
        {
            (auftrag, var preise) = await TeilEndpunkte.PreiseAufHeuteAsync(auftrag, db, dienste, ct);
            // Hinweise zum Prüfen ändern keinen Preis und gehören nicht in die Vorschau.
            aenderungen.AddRange(preise.Where(x => x.Geaendert).Select(x => x.Text));
        }
        if (aenderungen.Count == 0)
        {
            return Ergebnis(null, [], vorher);
        }
        var (vorbereitet, schema, problem) = await KalkulationEndpunkte.VorbereitenAsync(k, auftrag, db, dienste, ct);
        if (problem is not null)
        {
            return Ergebnis((problem as IValueHttpResult)?.Value is ProblemDetails { Detail: { } grund } ? grund : "Sie lässt sich so nicht rechnen.", []);
        }
        var ergebnis = Kalkulationsrechnung.Berechne(vorbereitet!, schema);
        return Ergebnis(null, aenderungen, new(ergebnis.Losgroesse, ergebnis.Preiseinheit, ergebnis.PreisJePreiseinheit), vorbereitet, schema);
    }
}
