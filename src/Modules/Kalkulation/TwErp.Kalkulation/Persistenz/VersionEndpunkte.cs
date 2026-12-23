using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Kalkulation.Contracts;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Persistenz.Anfragen;
using TwErp.Kalkulation.Persistenz.Baugruppen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Zeile des Versionsvergleichs: Staffelpreise aus dem Schnappschuss der Version.</summary>
public sealed record Versionszeile(
    Guid Id, int Versionsnummer, Versionsstatus Status, string? Aenderungsgrund, string? Verwerfungsgrund, DateTimeOffset GeaendertAm,
    DateTimeOffset? FreigegebenAm, string? FreigegebenVon, string? Index, int Preiseinheit, IReadOnlyList<Staffelstufe> Staffel);

/// <summary>Versionsstand der Kalkulation; <paramref name="Freigabehindernisse"/> (Feld → Klartext) nur in Arbeit, leer = freigebbar.</summary>
public sealed record Versionsangaben(int Versionsnummer, Versionsstatus Status, IReadOnlyDictionary<string, string> Freigabehindernisse, IReadOnlyList<Versionszeile> Versionen);

/// <summary>Artikel des Teils, wie er heute im Stamm steht.</summary>
/// <param name="Indexstatus">Status des kalkulierten Index; null = am Artikel nicht (mehr) vorhanden.</param>
/// <param name="NeuererIndex">Neuerer, nicht gesperrter Index oder null.</param>
/// <param name="Zerspanungsgruppe">Aus dem Werkstoff des Artikels, für die Detailkalkulation.</param>
public sealed record Teilhinweis(string Artikel, string Bezeichnung, string Artikelstatus, bool Gesperrt, string? Indexstatus, string? NeuererIndex, string? NeuererIndexstatus, string? Zerspanungsgruppe);

/// <summary>Materialposition gegen den heutigen Stamm.</summary>
/// <param name="Position">Ab 0.</param>
/// <param name="RichtpreisEuro">Heutiger Richtpreis des Werkstoffs in €/kg.</param>
/// <param name="Abweichung">Der übernommene Richtpreis hat sich geändert.</param>
/// <param name="Alt">Der Preis ist älter als <see cref="Standregeln.PreisAltTage"/> Tage.</param>
public sealed record Materialabgleich(int Position, decimal? RichtpreisEuro, DateOnly? Richtpreisstand, bool Abweichung, bool Alt);

/// <summary>
/// Freigeben, verwerfen, neue Version: gelesene Zeilenversion und Grund. Nur für die neue Version: <paramref name="Index"/> = angefragter Index,
/// <paramref name="Heute"/> = mit heutigen Sätzen und Richtpreisen statt denen von damals, <paramref name="Anfrageposition"/> = Position, die sie bekommt (mit deren Mengen).
/// </summary>
public sealed record Versionsaktion(int Version, string? Grund = null, string? Index = null, bool Heute = false, Guid? Anfrageposition = null);

/// <summary>Versionen einer Kalkulation: freigeben, verwerfen, neue Version (Konzept 3.1).</summary>
internal static class VersionEndpunkte
{
    public static void MapVersionen(this RouteGroupBuilder api)
    {
        api.MapPost("/{id:guid}/freigeben", Freigeben).Berechtigung(KalkulationBerechtigungen.Freigeben);
        api.MapPost("/{id:guid}/verwerfen", Verwerfen).Berechtigung(KalkulationBerechtigungen.Freigeben);
        api.MapPost("/{id:guid}/neue-version", NeueVersion).Berechtigung(KalkulationBerechtigungen.Aendern);
    }

    internal static IResult Unveraenderlich(string grund) =>
        Results.Problem(title: "Version ist unveränderlich", detail: grund, statusCode: StatusCodes.Status409Conflict);

    private static IResult Ungueltig(Dictionary<string, string> fehler, string titel) =>
        Results.ValidationProblem(fehler.ToDictionary(f => f.Key, f => new[] { f.Value }), title: titel, detail: string.Join(" ", fehler.Values));

    private static async Task<IResult> Freigeben(Guid id, Versionsaktion? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (eintrag, problem) = await OffeneAsync(id, e, db, ct);
        if (problem is not null)
        {
            return problem;
        }
        var hindernisse = await HindernisseAsync(eintrag!, eintrag!.LeseSchnappschuss(), dienste, ct);
        if (hindernisse.Count > 0)
        {
            return Ungueltig(hindernisse, "Freigabe nicht möglich");
        }
        var jetzt = DateTimeOffset.UtcNow;
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Zuerst die bisherige ablösen: je Kalkulation ist höchstens eine Version freigegeben (eindeutiger Index).
            foreach (var bisherige in await db.Kalkulationen.Where(k => k.Nummer == eintrag.Nummer && k.Status == Versionsstatus.Freigegeben).ToListAsync(ct))
            {
                bisherige.Status = Versionsstatus.Abgeloest;
                bisherige.Version++;
            }
            await db.SaveChangesAsync(ct);
            eintrag.Status = Versionsstatus.Freigegeben;
            // Als Arbeitsstand übernommene Teile sind inzwischen unverändert freigegeben, sonst gäbe es ein Hindernis.
            foreach (var u in eintrag.Unterteile.Where(u => u.Teilstatus == Versionsstatus.InArbeit))
            {
                u.Teilstatus = Versionsstatus.Freigegeben;
            }
            eintrag.FreigegebenAm = jetzt;
            eintrag.FreigegebenVon = KalkulationEndpunkte.Benutzer(dienste);
            Weiter(db, eintrag, e!.Version, jetzt);
            await Kalkulationsbezug.NachziehenAsync(db, eintrag.Nummer, [Versionsstatus.Freigegeben], ct);
            db.Veroeffentlichen(new KalkulationFreigegeben(eintrag.Nummer, eintrag.Versionsnummer, eintrag.Artikel!, eintrag.Zeichnungsindex!, eintrag.Kunde));
            await db.SaveChangesAsync(ct);
            await transaktion.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return KalkulationEndpunkte.Konflikt(null);
        }
        return Results.Ok(await KalkulationEndpunkte.Detail(eintrag, dienste, ct));
    }

    private static async Task<IResult> Verwerfen(Guid id, Versionsaktion? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (eintrag, problem) = await OffeneAsync(id, e, db, ct);
        if (problem is not null)
        {
            return problem;
        }
        if (Versionsregeln.Grundfehler(e!.Grund) is { } fehler)
        {
            return Ungueltig(new() { ["grund"] = fehler }, "Verwerfen nicht möglich");
        }
        eintrag!.Status = Versionsstatus.Verworfen;
        eintrag.Verwerfungsgrund = e.Grund!.Trim();
        await Kalkulationsbezug.NachziehenAsync(db, eintrag.Nummer, [Versionsstatus.Verworfen, .. await db.Kalkulationen.Where(k => k.Nummer == eintrag.Nummer && k.Id != id).Select(k => k.Status).ToListAsync(ct)], ct);
        Weiter(db, eintrag, e.Version, DateTimeOffset.UtcNow);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return KalkulationEndpunkte.Konflikt(null);
        }
        return Results.Ok(await KalkulationEndpunkte.Detail(eintrag, dienste, ct));
    }

    /// <summary>
    /// Neue Version aus einer freigegebenen, abgelösten oder verworfenen: alle Eingaben mit ihrem Stand; gerechnet wird mit demselben
    /// Schema, der Preis bleibt also gleich, bis jemand etwas ändert.
    /// </summary>
    private static async Task<IResult> NeueVersion(Guid id, Versionsaktion? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var vorlage = await KalkulationEndpunkte.Laden(db, id, ct);
        if (vorlage is null)
        {
            return KalkulationEndpunkte.NichtGefunden(id);
        }
        if (Versionsregeln.Grundfehler(e?.Grund) is { } fehler)
        {
            return Ungueltig(new() { ["grund"] = fehler }, "Neue Version nicht möglich");
        }
        var alle = await db.Kalkulationen.AsNoTracking().Where(k => k.Nummer == vorlage.Nummer).Select(k => new { k.Versionsnummer, k.Status }).ToListAsync(ct);
        var (nummer, hindernis) = Versionsregeln.Naechste([.. alle.Select(k => new Versionsstand(k.Versionsnummer, k.Status))]);
        if (hindernis is not null)
        {
            return Unveraenderlich(hindernis);
        }
        var auftrag = vorlage.ZuAuftrag();
        AnfragepositionEintrag? position = null;
        if (e!.Anfrageposition is { } ziel)
        {
            (position, var problem) = await Kalkulationsbezug.FuerNeueAsync(db, ziel, auftrag.Teil?.Artikel, dienste, ct);
            if (problem is not null)
            {
                return problem;
            }
            if (position!.Kalkulation is { } andere && andere != vorlage.Nummer)
            {
                return AnfrageAntworten.Gesperrt($"Position {position.Position} hat schon Kalkulation {andere}.");
            }
            var mengen = position.Vorgabe(await db.Anfragen.AsNoTracking().FirstAsync(a => a.Id == position.AnfrageId, ct));
            auftrag = auftrag with { Losgroesse = mengen.Hauptmenge, Staffelmengen = mengen.Staffelmengen, Preiseinheit = mengen.Preiseinheit };
        }
        if (e.Heute)
        {
            (auftrag, _) = await TeilEndpunkte.AufHeuteAsync(auftrag, Materialstamm.Leer(e.Index), db, dienste, ct);
        }
        if (Materialstamm.Leer(e.Index) is { } index)
        {
            var (teil, fehlt) = await Materialstamm.TeilAsync(auftrag.Teil! with { Index = index }, vorlage.ZuAuftrag().Teil, dienste, ct);
            if (fehlt is not null)
            {
                return Results.ValidationProblem(fehlt, title: "Neue Version nicht möglich", detail: string.Join(" ", fehlt.Values.Select(v => v[0])));
            }
            auftrag = auftrag with { Teil = teil };
        }
        var schema = (await Schemabestand.LadenAsync(db, auftrag.Schema!, ct))?.ZuSchema();
        if (schema is null)
        {
            return Schemabestand.Problem($"Das Kalkulationsschema {auftrag.Schema} gibt es nicht mehr.");
        }
        var jetzt = DateTimeOffset.UtcNow;
        var neu = new KalkulationEintrag { Id = Guid.CreateVersion7(), Nummer = vorlage.Nummer, Versionsnummer = nummer, Aenderungsgrund = e.Grund!.Trim(), ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
        try
        {
            neu.Sichern(auftrag, schema, jetzt, KalkulationEndpunkte.Benutzer(dienste));
        }
        catch (ArgumentException ex)
        {
            return Schemabestand.Problem($"Mit heutigen Werten nicht rechenbar: {ex.Message.Split(" (Parameter")[0]}");
        }
        var ich = position is null ? default : await Kalkulationsbezug.IchAsync(dienste, ct);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (auftrag.Unterteile is { Count: > 0 } teile)
        {
            // Eine ältere Version kann ein Teil enthalten, in dem diese Kalkulation inzwischen selbst steckt.
            await Unterteilbestand.SperreAsync(db, ct);
            var ueber = await Unterteilbestand.DarueberAsync(db, vorlage.Nummer, ct);
            if (teile.FirstOrDefault(u => ueber.Contains(u.Nummer)) is { } kreis)
            {
                return Schemabestand.Problem($"Kreis: Unterteil {kreis.Name()} enthält diese Baugruppe inzwischen selbst.");
            }
        }
        db.Kalkulationen.Add(neu);
        if (position is not null)
        {
            Kalkulationsbezug.Anhaengen(db, position, neu.Nummer, ich);
        }
        await Kalkulationsbezug.NachziehenAsync(db, neu.Nummer, [.. alle.Select(k => k.Status), Versionsstatus.InArbeit], ct);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaktion.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AnfrageAntworten.Konflikt("Die Anfrageposition");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Unveraenderlich("Eine neue Version ist inzwischen angelegt. Bitte neu laden.");
        }
        return Results.Created($"/api/kalkulation/{neu.Id}", await KalkulationEndpunkte.Detail(neu, dienste, ct));
    }

    private static async Task<(KalkulationEintrag? Eintrag, IResult? Problem)> OffeneAsync(Guid id, Versionsaktion? e, KalkulationDbContext db, CancellationToken ct)
    {
        var eintrag = await KalkulationEndpunkte.Laden(db, id, ct, verfolgen: true);
        return eintrag is null ? (null, KalkulationEndpunkte.NichtGefunden(id))
            : Versionsregeln.Aenderungshindernis(eintrag.Stand) is { } fest ? (null, Unveraenderlich(fest))
            : e is null || eintrag.Version != e.Version ? (null, KalkulationEndpunkte.Konflikt(eintrag.Version))
            : (eintrag, null);
    }

    private static void Weiter(KalkulationDbContext db, KalkulationEintrag eintrag, int gelesen, DateTimeOffset jetzt)
    {
        db.Entry(eintrag).Property(k => k.Version).OriginalValue = gelesen;
        eintrag.Version = gelesen + 1;
        eintrag.GeaendertAm = jetzt;
    }

    private static async Task<Dictionary<string, string>> HindernisseAsync(KalkulationEintrag k, Schnappschuss? stand, IServiceProvider dienste, CancellationToken ct)
    {
        var mitStamm = dienste.GetService<IArtikelAuskunft>() is not null;
        var info = (await Materialstamm.ArtikelAsync(dienste, [k.Artikel], ct)).Values.FirstOrDefault();
        var teil = new Teilbezug(k.Artikel, k.Zeichnungsindex, OhneArtikel: k.OhneArtikel);
        var hindernisse = Versionsregeln.Freigabehindernisse(k.Stand, teil, mitStamm, info is not null,
            info?.Indizes?.FirstOrDefault(i => string.Equals(i.Index, k.Zeichnungsindex, StringComparison.OrdinalIgnoreCase))?.Status, stand is { Regelwerk: Rechenkern.Regelwerk, Staffel.Count: > 0 });
        var auftrag = k.ZuAuftrag();
        if (Unterteilbestand.Freigabehindernis(auftrag.Unterteile, await Unterteilbestand.AbgleichenAsync(dienste.GetRequiredService<KalkulationDbContext>(), auftrag, ct)) is { } teile)
        {
            hindernisse["unterteile"] = teile;
        }
        return hindernisse;
    }

    internal static async Task<Versionsangaben> AngabenAsync(KalkulationEintrag k, Schnappschuss? stand, IServiceProvider dienste, CancellationToken ct)
    {
        var db = dienste.GetRequiredService<KalkulationDbContext>();
        var alle = await db.Kalkulationen.AsNoTracking().Where(x => x.Nummer == k.Nummer).OrderByDescending(x => x.Versionsnummer).ToListAsync(ct);
        return new(k.Versionsnummer, k.Status, k.Status == Versionsstatus.InArbeit ? await HindernisseAsync(k, stand, dienste, ct) : new Dictionary<string, string>(),
            [.. alle.Select(x =>
            {
                var s = x.LeseSchnappschuss();
                return new Versionszeile(x.Id, x.Versionsnummer, x.Status, x.Aenderungsgrund, x.Verwerfungsgrund, x.GeaendertAm, x.FreigegebenAm, x.FreigegebenVon, x.Zeichnungsindex, x.Preiseinheit,
                    s is null ? [] : s.Staffel ?? [new Staffelstufe(s.Losgroesse, s.HerstellkostenJeStueck * s.Losgroesse, 0m, s.Preiseinheit, s.PreisJePreiseinheit, s.Positionswert, s.VerkaufspreisJeStueck * s.Losgroesse)]);
            })]);
    }

    internal static async Task<Teilhinweis?> TeilhinweisAsync(Teilbezug? teil, IServiceProvider dienste, CancellationToken ct)
    {
        if ((await Materialstamm.ArtikelAsync(dienste, [teil?.Artikel], ct)).Values.FirstOrDefault() is not { } a)
        {
            return null;
        }
        var neuerer = Standregeln.NeuererIndex(a.Indizes, teil!.Index);
        var gruppe = (await Materialstamm.WerkstoffeAsync(dienste, [a.Werkstoff], ct)).Values.FirstOrDefault()?.Zerspanungsgruppe;
        return new(a.Nummer, a.Bezeichnung, a.Status, a.Gesperrt, a.Indizes?.FirstOrDefault(i => string.Equals(i.Index, teil.Index, StringComparison.OrdinalIgnoreCase))?.Status,
            neuerer?.Index, neuerer?.Status, gruppe);
    }

    internal static async Task<IReadOnlyList<Materialabgleich>> MaterialabgleichAsync(Kalkulationsauftrag auftrag, IServiceProvider dienste, CancellationToken ct)
    {
        var positionen = auftrag.Materialpositionen ?? [];
        var preise = await Materialstamm.RichtpreiseAsync(dienste, positionen.Select(p => p.Werkstoff), ct);
        var heute = Materialstamm.Heute();
        return [.. positionen.Select((p, i) =>
        {
            var r = p.Werkstoff is { } w ? preise.GetValueOrDefault(w) : null;
            return new Materialabgleich(i, r?.PreisEuro, r?.Stand, p.Preisherkunft == Preisherkunft.Richtpreis && r is not null && r.PreisEuro != p.PreisEuro, !p.Beigestellt && Standregeln.Veraltet(p.Preisstand, heute));
        })];
    }
}
