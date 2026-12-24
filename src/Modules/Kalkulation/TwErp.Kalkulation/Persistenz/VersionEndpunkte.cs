using System.Globalization;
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
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Zeile des Versionsvergleichs: Staffelpreise aus dem Schnappschuss der Version.</summary>
/// <param name="Separat">Separat ausgewiesene Einmalkosten: Ohne sie sind die Stückpreise zweier Versionen nicht vergleichbar.</param>
/// <param name="ImPreis">Bezeichnungen der Einmalkosten, die im Stückpreis stecken (umgelegt oder amortisiert).</param>
public sealed record Versionszeile(
    Guid Id, int Versionsnummer, Versionsstatus Status, string? Aenderungsgrund, string? Verwerfungsgrund, DateTimeOffset GeaendertAm,
    DateTimeOffset? FreigegebenAm, string? FreigegebenVon, string? Index, int Preiseinheit, IReadOnlyList<Staffelstufe> Staffel,
    IReadOnlyList<Separatkosten> Separat, IReadOnlyList<string> ImPreis);

/// <summary>Einmalkosten außerhalb des Stückpreises einer Version, mit dem Betrag, der im Angebot steht.</summary>
public sealed record Separatkosten(string Bezeichnung, decimal Angebotswert);

/// <summary>Versionsstand der Kalkulation; <paramref name="Freigabehindernisse"/> (Feld → Klartext) nur in Arbeit, leer = freigebbar.</summary>
/// <param name="Freigabewarnungen">Steht der Freigabe nicht entgegen, verlangt aber einen Grund (abweichender Werkstoff, geänderte Anfrage); nur in Arbeit.</param>
/// <param name="Freigabehinweise">Was sich nicht prüfen ließ; die Freigabe verlangt eine Bestätigung; nur in Arbeit.</param>
public sealed record Versionsangaben(int Versionsnummer, Versionsstatus Status, IReadOnlyDictionary<string, string> Freigabehindernisse, IReadOnlyList<Versionszeile> Versionen, IReadOnlyList<string> Freigabewarnungen,
    IReadOnlyList<Werkstoffhinweis> Freigabehinweise);

/// <summary>Artikel des Teils, wie er heute im Stamm steht.</summary>
/// <param name="Indexstatus">Status des kalkulierten Index; null = am Artikel nicht (mehr) vorhanden.</param>
/// <param name="NeuererIndex">Neuerer, nicht gesperrter Index oder null.</param>
/// <param name="Zerspanungsgruppe">Aus dem Werkstoff des Artikels, für die Detailkalkulation.</param>
public sealed record Teilhinweis(string Artikel, string Bezeichnung, string Artikelstatus, bool Gesperrt, string? Indexstatus, string? NeuererIndex, string? NeuererIndexstatus, string? Zerspanungsgruppe);

/// <summary>Materialposition gegen den heutigen Stamm.</summary>
/// <param name="Position">Ab 0.</param>
/// <param name="Preis">Heutiger Materialpreis in der Einheit der Position; null bei Preis von Hand oder ohne Kostenrecht.</param>
/// <param name="Abweichung">Der übernommene Materialpreis hat sich geändert.</param>
/// <param name="Alt">Der Preis ist älter als <see cref="Standregeln.PreisAltTage"/> Tage.</param>
/// <param name="Meldung">Der übernommene Materialpreis gilt heute nicht mehr, und es gibt keinen neuen.</param>
public sealed record Materialabgleich(int Position, Materialpreis? Preis, bool Abweichung, bool Alt, string? Meldung = null);

/// <summary>
/// Freigeben, verwerfen, neue Version: gelesene Zeilenversion und Grund (beim Freigeben nur bei Warnungen Pflicht). Nur für die neue Version: <paramref name="Index"/> = angefragter Index,
/// <paramref name="Heute"/> = mit heutigen Sätzen und Materialpreisen statt denen von damals, <paramref name="Anfrageposition"/> = Position, die sie bekommt (mit deren Mengen).
/// </summary>
/// <param name="Teile">Nur beim Freigeben: Unterteile in Arbeit, die mit freigegeben werden, genau wie die Vorschau sie gezeigt hat; null = nur diese Kalkulation.</param>
/// <param name="Bestaetigt">Nur beim Freigeben: Der Benutzer hat gesehen, was sich nicht prüfen ließ (<see cref="Versionsangaben.Freigabehinweise"/>).</param>
public sealed record Versionsaktion(int Version, string? Grund = null, string? Index = null, bool Heute = false, Guid? Anfrageposition = null, IReadOnlyList<Teilfreigabe>? Teile = null, bool Bestaetigt = false);

/// <summary>Unterteil, das mit freigegeben wird; <paramref name="Version"/> = gelesene Zeilenversion.</summary>
public sealed record Teilfreigabe(int Nummer, int Versionsnummer, int Version);

/// <summary>Zeile der Vorschau „Teile mit freigeben“.</summary>
/// <param name="Loest">Bisher freigegebene Version, die dadurch abgelöst wird.</param>
/// <param name="Hindernisse">Was der einzelnen Freigabe entgegensteht (Feld → Klartext); offene Unterteile, die selbst in der Vorschau stehen, zählen nicht.</param>
public sealed record Freigabezeile(int Nummer, int Versionsnummer, int Version, string Bezeichnung, string? Artikel, string? Index, int? Loest, IReadOnlyDictionary<string, string> Hindernisse, IReadOnlyList<string> Warnungen,
    IReadOnlyList<Werkstoffhinweis> Hinweise);

/// <summary>Freigabe einer Baugruppe samt Teilen: jedes Teil vor der Baugruppe, in der es steckt. Freigeben lässt sich nur alles zusammen.</summary>
/// <param name="Hindernisse">An der Baugruppe selbst.</param>
/// <param name="Warnungen">An der Baugruppe selbst; mit Warnungen, auch an einem Teil, verlangt die Freigabe einen Grund.</param>
/// <param name="Hinweise">An der Baugruppe selbst; mit Hinweisen, auch an einem Teil, verlangt die Freigabe eine Bestätigung.</param>
public sealed record Freigabevorschau(IReadOnlyList<Freigabezeile> Teile, IReadOnlyDictionary<string, string> Hindernisse, IReadOnlyList<string> Warnungen, IReadOnlyList<Werkstoffhinweis> Hinweise);

/// <summary>Versionen einer Kalkulation: freigeben, verwerfen, neue Version (Konzept 3.1).</summary>
internal static class VersionEndpunkte
{
    public static void MapVersionen(this RouteGroupBuilder api)
    {
        api.MapGet("/{id:guid}/freigabevorschau", Vorschau).Berechtigung(KalkulationBerechtigungen.Freigeben);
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
        List<KalkulationEintrag> teile = e!.Teile is null ? [] : await OffeneTeileAsync(db, eintrag!, ct);
        if (e.Teile is { } gezeigt && !gezeigt.ToHashSet().SetEquals(teile.Select(t => new Teilfreigabe(t.Nummer, t.Versionsnummer, t.Version))))
        {
            return Results.Problem(title: "Die Teile haben sich geändert", detail: "Seit der Vorschau hat jemand ein Teil geändert oder freigegeben. Die Freigabe noch einmal aufrufen.", statusCode: StatusCodes.Status409Conflict);
        }
        var stand = await VorschauAsync(db, eintrag!, teile, dienste, ct);
        var hindernisse = stand.Hindernisse.ToDictionary();
        if (stand.Teile.Where(t => t.Hindernisse.Count > 0).Select(t => $"{t.Nummer}/{t.Versionsnummer} {t.Bezeichnung}: {string.Join(" ", t.Hindernisse.Values)}").ToList() is { Count: > 0 } offen)
        {
            hindernisse["unterteile"] = string.Join(" ", offen);
        }
        if (hindernisse.Count > 0)
        {
            return Ungueltig(hindernisse, "Freigabe nicht möglich");
        }
        // Warnungen sperren nicht; wer trotzdem freigibt, nennt den Grund, und der steht im Protokoll.
        var warnungen = stand.Teile.Select(t => (t.Nummer, t.Warnungen)).Append((eintrag!.Nummer, stand.Warnungen)).Where(w => w.Item2.Count > 0).ToDictionary(w => w.Item1, w => string.Join(" ", w.Item2));
        if (warnungen.Count > 0 && Versionsregeln.Grundfehler(e.Grund) is { } grundfehler)
        {
            return Ungueltig(new() { ["grund"] = $"{string.Join(" ", warnungen.Values)} {grundfehler}" }, "Freigabe nur mit Grund");
        }
        // Was sich nicht prüfen ließ, sieht der Kalkulator vorher; ohne Bestätigung gäbe er im Glauben frei, der Werkstoff stimme.
        var ungeprueft = stand.Teile.Select(t => (t.Nummer, t.Hinweise)).Append((eintrag!.Nummer, stand.Hinweise)).Where(h => h.Item2.Count > 0).ToDictionary(h => h.Item1, h => string.Join(" ", h.Item2.Select(x => x.Text)));
        if (ungeprueft.Count > 0 && !e.Bestaetigt)
        {
            return Ungueltig(new() { ["bestaetigt"] = $"{string.Join(" ", ungeprueft.Values.Distinct())} Bitte bestätigen, dass das Material stimmt." }, "Freigabe nur mit Bestätigung");
        }
        var jetzt = DateTimeOffset.UtcNow;
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Geprüft ist vorher; ändert sich dazwischen etwas, passt eine Zeilenversion nicht mehr und nichts wird freigegeben.
            foreach (var t in teile.Append(eintrag!).Where(t => warnungen.ContainsKey(t.Nummer)))
            {
                Aenderungsprotokoll.Hinweis(db, "Kalkulation", t.Nummer.ToString(CultureInfo.InvariantCulture), $"Version {t.Versionsnummer} freigegeben trotz Warnung. {warnungen[t.Nummer]} Grund: {e.Grund!.Trim()}");
            }
            foreach (var t in teile.Append(eintrag!).Where(t => ungeprueft.ContainsKey(t.Nummer)))
            {
                Aenderungsprotokoll.Hinweis(db, "Kalkulation", t.Nummer.ToString(CultureInfo.InvariantCulture), $"Version {t.Versionsnummer} freigegeben, Material bestätigt. {ungeprueft[t.Nummer]}");
            }
            foreach (var t in teile)
            {
                await FreigebenAsync(db, t, t.Version, jetzt, dienste, ct);
            }
            await FreigebenAsync(db, eintrag!, e.Version, jetzt, dienste, ct);
            await transaktion.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return KalkulationEndpunkte.Konflikt(null);
        }
        return Results.Ok(await KalkulationEndpunkte.Detail(eintrag!, dienste, ct));
    }

    /// <summary>Statuswechsel einer geprüften Version, in der Transaktion des Aufrufers.</summary>
    private static async Task FreigebenAsync(KalkulationDbContext db, KalkulationEintrag eintrag, int gelesen, DateTimeOffset jetzt, IServiceProvider dienste, CancellationToken ct)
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
        Weiter(db, eintrag, gelesen, jetzt);
        await Kalkulationsbezug.NachziehenAsync(db, eintrag.Nummer, [Versionsstatus.Freigegeben], ct, eintrag.Versionsnummer);
        db.Veroeffentlichen(new KalkulationFreigegeben(eintrag.Nummer, eintrag.Versionsnummer, eintrag.Artikel!, eintrag.Zeichnungsindex!, eintrag.Kunde));
        await db.SaveChangesAsync(ct);
    }

    private static async Task<IResult> Vorschau(Guid id, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct) =>
        await KalkulationEndpunkte.Laden(db, id, ct) is { } k
            ? Results.Ok(await VorschauAsync(db, k, await OffeneTeileAsync(db, k, ct), dienste, ct))
            : KalkulationEndpunkte.NichtGefunden(id);

    private static async Task<Freigabevorschau> VorschauAsync(KalkulationDbContext db, KalkulationEintrag baugruppe, List<KalkulationEintrag> teile, IServiceProvider dienste, CancellationToken ct)
    {
        var mit = teile.Select(t => (t.Nummer, t.Versionsnummer)).ToHashSet();
        var nummern = teile.ConvertAll(t => t.Nummer);
        var bisher = await db.Kalkulationen.AsNoTracking().Where(k => nummern.Contains(k.Nummer) && k.Status == Versionsstatus.Freigegeben).ToDictionaryAsync(k => k.Nummer, k => k.Versionsnummer, ct);
        List<Freigabezeile> zeilen = [];
        foreach (var t in teile)
        {
            zeilen.Add(new(t.Nummer, t.Versionsnummer, t.Version, t.Bezeichnung, t.Artikel, t.Zeichnungsindex, bisher.TryGetValue(t.Nummer, out var v) ? v : null,
                await HindernisseAsync(t, t.LeseSchnappschuss(), dienste, ct, mit), await WarnungenAsync(t, dienste, ct), await Teilwerkstoff.HinweiseAsync(t, dienste, ct)));
        }
        return new(zeilen, await HindernisseAsync(baugruppe, baugruppe.LeseSchnappschuss(), dienste, ct, mit), await WarnungenAsync(baugruppe, dienste, ct), await Teilwerkstoff.HinweiseAsync(baugruppe, dienste, ct));
    }

    private static async Task<IReadOnlyList<string>> WarnungenAsync(KalkulationEintrag k, IServiceProvider dienste, CancellationToken ct) =>
        [.. await Nachkalkulationen.WarnungenAsync(k, dienste.GetRequiredService<KalkulationDbContext>(), ct), .. await Teilwerkstoff.WarnungenAsync(k, dienste, ct), .. Materialpassung.Warnungen(k.ZuAuftrag()), .. await PreiswarnungenAsync(k, dienste, ct)];

    /// <summary>Unterteile in Arbeit aller Ebenen, jedes einmal und vor der Baugruppe, in der es steckt. Unter einem freigegebenen Teil ist nichts mehr offen.</summary>
    private static async Task<List<KalkulationEintrag>> OffeneTeileAsync(KalkulationDbContext db, KalkulationEintrag baugruppe, CancellationToken ct)
    {
        List<KalkulationEintrag> gefunden = [];
        HashSet<(int, int)> gesehen = [(baugruppe.Nummer, baugruppe.Versionsnummer)];
        await Ebene(baugruppe);
        return gefunden;

        async Task Ebene(KalkulationEintrag k)
        {
            foreach (var u in k.Unterteile.OrderBy(u => u.Position).ToList())
            {
                if (gesehen.Add((u.Teilnummer, u.Teilversion))
                    && await db.Kalkulationen.MitZeilen().FirstOrDefaultAsync(x => x.Nummer == u.Teilnummer && x.Versionsnummer == u.Teilversion && x.Status == Versionsstatus.InArbeit, ct) is { } t)
                {
                    await Ebene(t);
                    gefunden.Add(t);
                }
            }
        }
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
    /// Schema, der Preis bleibt also gleich, bis jemand etwas ändert. Hat der Vertrieb die Position seither geändert, gelten ihre neuen Angaben.
    /// </summary>
    internal static async Task<IResult> NeueVersion(Guid id, Versionsaktion? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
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
            var kopf = await db.Anfragen.FirstAsync(a => a.Id == position.AnfrageId, ct);
            if (position.Kalkulation is not null)
            {
                auftrag = await NachkalkulierenAsync(auftrag, position, kopf, vorlage, dienste, ct);
            }
            var mengen = position.Vorgabe(kopf);
            auftrag = auftrag with { Losgroesse = mengen.Hauptmenge, Staffelmengen = mengen.Staffelmengen, Preiseinheit = mengen.Preiseinheit };
        }
        else if ((await Kalkulationsbezug.OffeneAsync(db, vorlage.Nummer, ct)) is [var einzige] && await db.Anfragen.FirstAsync(a => a.Id == einzige.AnfrageId, ct) is var kopf
            && Nachkalkulationen.Offen(einzige, kopf, Nachkalkulationen.Vergleich(vorlage)).Count > 0)
        {
            // Aus KA02 statt aus der Anfrage begonnen: Mit den alten Mengen fiele erst beim Anbieten auf, dass Preise fehlen.
            auftrag = await NachkalkulierenAsync(auftrag, einzige, kopf, vorlage, dienste, ct);
        }
        var neuerIndex = Materialstamm.Leer(e.Index) ?? (auftrag.Teil?.Index == vorlage.Zeichnungsindex ? null : auftrag.Teil?.Index);
        if (e.Heute)
        {
            (auftrag, _) = await TeilEndpunkte.AufHeuteAsync(auftrag, neuerIndex, db, dienste, ct);
        }
        if (neuerIndex is { } index)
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
            await Kalkulationsbezug.AnhaengenAsync(db, position, neu.Nummer, ich, ct);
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

    /// <summary>Neue Angaben der Position in den Auftrag; die Position gilt damit als nachkalkuliert, sobald gesichert ist.</summary>
    private static async Task<Kalkulationsauftrag> NachkalkulierenAsync(Kalkulationsauftrag auftrag, AnfragepositionEintrag p, AnfrageEintrag kopf, KalkulationEintrag vorlage, IServiceProvider dienste, CancellationToken ct)
    {
        var bisher = Nachkalkulationen.Vergleich(vorlage);
        var offen = Nachkalkulationen.Offen(p, kopf, bisher);
        if (offen.Count == 0)
        {
            return auftrag;
        }
        var (neu, _) = await NachkalkulationEndpunkte.UebertragenAsync(auftrag, offen, p.Angefragt(kopf), p.Artikel, dienste, ct);
        Nachkalkulationen.Uebernehmen(p, kopf, bisher);
        return neu;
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

    private static async Task<Dictionary<string, string>> HindernisseAsync(KalkulationEintrag k, Schnappschuss? stand, IServiceProvider dienste, CancellationToken ct,
        IReadOnlySet<(int Nummer, int Versionsnummer)>? mitfreigegeben = null)
    {
        var mitStamm = dienste.GetService<IArtikelAuskunft>() is not null;
        var info = (await Materialstamm.ArtikelAsync(dienste, [k.Artikel], ct)).Values.FirstOrDefault();
        var teil = new Teilbezug(k.Artikel, k.Zeichnungsindex, OhneArtikel: k.OhneArtikel);
        var hindernisse = Versionsregeln.Freigabehindernisse(k.Stand, teil, mitStamm, info is not null,
            info?.Indizes?.FirstOrDefault(i => string.Equals(i.Index, k.Zeichnungsindex, StringComparison.OrdinalIgnoreCase))?.Status, stand is { Regelwerk: Rechenkern.Regelwerk, Staffel.Count: > 0 });
        var auftrag = k.ZuAuftrag();
        if (Unterteilbestand.Freigabehindernis(auftrag.Unterteile, await Unterteilbestand.AbgleichenAsync(dienste.GetRequiredService<KalkulationDbContext>(), auftrag, ct), mitfreigegeben) is { } teile)
        {
            hindernisse["unterteile"] = teile;
        }
        return hindernisse;
    }

    internal static async Task<Versionsangaben> AngabenAsync(KalkulationEintrag k, Schnappschuss? stand, IServiceProvider dienste, CancellationToken ct)
    {
        var db = dienste.GetRequiredService<KalkulationDbContext>();
        var alle = await db.Kalkulationen.AsNoTracking().Include(x => x.Einmalkosten).Where(x => x.Nummer == k.Nummer).OrderByDescending(x => x.Versionsnummer).ToListAsync(ct);
        return new(k.Versionsnummer, k.Status, k.Status == Versionsstatus.InArbeit ? await HindernisseAsync(k, stand, dienste, ct) : new Dictionary<string, string>(),
            [.. alle.Select(x =>
            {
                var s = x.LeseSchnappschuss();
                return new Versionszeile(x.Id, x.Versionsnummer, x.Status, x.Aenderungsgrund, x.Verwerfungsgrund, x.GeaendertAm, x.FreigegebenAm, x.FreigegebenVon, x.Zeichnungsindex, x.Preiseinheit,
                    s is null ? [] : s.Staffel ?? [new Staffelstufe(s.Losgroesse, s.HerstellkostenJeStueck * s.Losgroesse, 0m, s.Preiseinheit, s.PreisJePreiseinheit, s.Positionswert, s.VerkaufspreisJeStueck * s.Losgroesse)],
                    [.. (s?.Ergebnis?.EinmalkostenSeparat ?? []).Select(e => new Separatkosten(e.Bezeichnung, e.Angebotswert))],
                    [.. x.Einmalkosten.Where(e => e.Verrechnung != Verrechnung.Separat).OrderBy(e => e.Position).Select(e => e.Bezeichnung)]);
            })],
            k.Status == Versionsstatus.InArbeit ? await WarnungenAsync(k, dienste, ct) : [], k.Status == Versionsstatus.InArbeit ? await Teilwerkstoff.HinweiseAsync(k, dienste, ct) : []);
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

    internal static async Task<IReadOnlyList<Materialabgleich>> MaterialabgleichAsync(Kalkulationsauftrag auftrag, IServiceProvider dienste, CancellationToken ct, bool nurBefund = false)
    {
        var positionen = auftrag.Materialpositionen ?? [];
        var preise = await Materialpreise.FindenAsync(positionen, dienste, ct, nurBefund: nurBefund);
        var heute = Materialstamm.Heute();
        return [.. positionen.Select((p, i) =>
        {
            var preis = p.Preisherkunft == Preisherkunft.Manuell ? null : preise[i];
            return new Materialabgleich(i, preis?.PreisEuro is null ? null : preis, preis?.PreisEuro is { } betrag && betrag != p.PreisEuro, !p.Beigestellt && Standregeln.Veraltet(p.Preisstand, heute), preis?.Meldung);
        })];
    }

    /// <summary>Vor der Freigabe: Materialpreise, die sich geändert haben oder nicht mehr gelten. Ohne Beträge, denn die Warnungen sieht auch, wer keine Kosten sehen darf.</summary>
    private static async Task<IReadOnlyList<string>> PreiswarnungenAsync(KalkulationEintrag k, IServiceProvider dienste, CancellationToken ct) =>
        [.. (await MaterialabgleichAsync(k.ZuAuftrag(), dienste, ct, nurBefund: true)).Where(m => m.Abweichung || m.Meldung is not null).Select(m =>
            $"Material {k.Materialpositionen.OrderBy(p => p.Position).ElementAt(m.Position).Bezeichnung}: {m.Meldung ?? "Der Materialpreis hat sich seit der Übernahme geändert."}")];
}
