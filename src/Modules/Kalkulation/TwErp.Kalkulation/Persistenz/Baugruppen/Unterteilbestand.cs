using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Baugruppen;

namespace TwErp.Kalkulation.Persistenz.Baugruppen;

/// <summary>Unterteil gegen den heutigen Stand seiner Kalkulation; geändert wird nur auf Knopfdruck.</summary>
/// <param name="Position">Ab 0.</param>
/// <param name="Status">Heutiger Status der übernommenen Version; null = gelöscht.</param>
/// <param name="Geaendert">Die Version rechnet inzwischen anders als die Kopie.</param>
/// <param name="NeueVersion">Version, die statt der übernommenen gilt; null = keine andere.</param>
/// <param name="Hinweise">Was abweicht, in Klartext und ohne Beträge.</param>
public sealed record Unterteilabgleich(int Position, int Nummer, int Versionsnummer, Versionsstatus? Status, bool Geaendert, int? NeueVersion, IReadOnlyList<string> Hinweise)
{
    /// <summary>Einen anderen Stand gibt es zu übernehmen.</summary>
    public bool Uebernehmbar => Geaendert || NeueVersion is not null;
}

/// <summary>Baugruppe, in der eine Kalkulation steckt.</summary>
public sealed record Baugruppenverwendung(Guid Id, int Nummer, int Versionsnummer, Versionsstatus Status, string Bezeichnung, int Menge, int Teilversion);

/// <summary>
/// Unterteile laden, sichern und mit dem heutigen Stand vergleichen. Die Kopie führt der Server: Beim Sichern zählt nur der Verweis, eine neue Übernahme
/// liest er selbst aus der Kalkulation des Teils.
/// </summary>
internal static class Unterteilbestand
{
    private static IResult Problem(string grund, int status = StatusCodes.Status400BadRequest) =>
        status == StatusCodes.Status400BadRequest
            ? Results.ValidationProblem(new Dictionary<string, string[]> { ["unterteile"] = [grund] }, title: "Kalkulation nicht möglich", detail: grund)
            : Results.Problem(title: "Unterteil hat sich geändert", detail: grund, statusCode: status, extensions: new Dictionary<string, object?> { ["errors"] = new Dictionary<string, string[]> { ["unterteile"] = [grund] } });

    /// <summary>Heutiger Stand einer Version als Unterteil oder der Grund, warum sie keines sein kann.</summary>
    public static async Task<(Unterteil? Teil, string? Grund)> LadenAsync(KalkulationDbContext db, int nummer, int version, CancellationToken ct)
    {
        var k = await db.Kalkulationen.AsNoTracking().MitZeilen().FirstOrDefaultAsync(x => x.Nummer == nummer && x.Versionsnummer == version, ct);
        if (k is null)
        {
            return (null, $"Kalkulation {nummer}/{version} gibt es nicht mehr.");
        }
        if (k.Status is Versionsstatus.Verworfen or Versionsstatus.Abgeloest)
        {
            return (null, $"Kalkulation {k.Kennung} ist {Versionsregeln.Text(k.Status)}; eine gültige Version wählen.");
        }
        return await AusAsync(db, k, ct) is { } teil ? (teil, null) : (null, $"Kalkulation {k.Kennung} ist noch nach den alten Regeln gerechnet; sie zuerst neu sichern.");
    }

    private static async Task<Unterteil?> AusAsync(KalkulationDbContext db, KalkulationEintrag k, CancellationToken ct)
    {
        var auftrag = k.ZuAuftrag();
        return k.Regelwerk != Rechenkern.Regelwerk || (await Schemabestand.LadenAsync(db, auftrag.Schema!, ct))?.ZuSchema() is not { } schema
            ? null
            : new(k.Nummer, k.Versionsnummer, 1, k.Status, Jetzt(), Baugruppenregeln.Kopie(auftrag, schema), schema, k.Id);
    }

    /// <summary>Auf Millisekunden: So kommt der Zeitpunkt aus der Datenbank und vom Browser unverändert zurück; an ihm erkennt der Server eine neue Übernahme.</summary>
    private static DateTimeOffset Jetzt() => DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    /// <summary>Unterteile, wie sie gesichert werden: Bekannte behalten ihre gespeicherte Kopie, neu übernommene kommen aus der Datenbank. Ohne Angabe bleibt der Bestand.</summary>
    public static async Task<(Kalkulationsauftrag? Auftrag, IResult? Problem)> VorbereitenAsync(KalkulationDbContext db, Kalkulationsauftrag auftrag, Kalkulationsauftrag? bisher, int? nummer, CancellationToken ct)
    {
        if (auftrag.Unterteile is null)
        {
            return (auftrag with { Unterteile = bisher?.Unterteile }, null);
        }
        if (auftrag.Unterteile.Count > Baugruppenregeln.KnotenMax || auftrag.Unterteile.Any(u => u is null))
        {
            return (null, Problem($"Höchstens {Baugruppenregeln.KnotenMax} Unterteile, keines davon leer."));
        }
        List<Unterteil> teile = [];
        foreach (var u in auftrag.Unterteile)
        {
            if (Gespeichert(u, bisher) is { } alt)
            {
                teile.Add(alt with { Menge = u.Menge });
                continue;
            }
            var (frisch, grund) = await LadenAsync(db, u.Nummer, u.Versionsnummer, ct);
            if (grund is not null)
            {
                return (null, Problem(grund));
            }
            // Gerechnet und gezeigt war der Stand des Browsers; hat er sich seither geändert, muss ihn erst jemand sehen.
            if (u is { Auftrag: not null, Teilschema: not null } && !Baugruppenregeln.Gleich(u, frisch!))
            {
                return (null, Problem($"Kalkulation {frisch!.Name()} wurde inzwischen geändert. Den Stand neu übernehmen und erneut sichern.", StatusCodes.Status409Conflict));
            }
            teile.Add(frisch! with { Menge = u.Menge });
        }
        var fertig = auftrag with { Unterteile = teile };
        return Baugruppenregeln.Pruefe(fertig, nummer) is { } fehler ? (null, Problem(fehler)) : (fertig, null);
    }

    private static Unterteil? Gespeichert(Unterteil u, Kalkulationsauftrag? bisher) =>
        bisher?.Unterteile?.FirstOrDefault(b => b.Nummer == u.Nummer && b.Versionsnummer == u.Versionsnummer && (u.UebernommenAm is null || u.UebernommenAm == b.UebernommenAm));

    /// <summary>
    /// Transaktion zum Sichern neuer Unterteile: Unter einer Sperre je Mandant steht fest, dass keines gelöscht wird und zwei gleichzeitig gesicherte Baugruppen
    /// keinen Kreis schließen. Ohne neue Unterteile null, dann genügt das einfache Sichern.
    /// </summary>
    public static async Task<(IDbContextTransaction? Transaktion, IResult? Problem)> SperrenAsync(KalkulationDbContext db, Kalkulationsauftrag auftrag, Kalkulationsauftrag? bisher, int nummer, CancellationToken ct)
    {
        var neue = (auftrag.Unterteile ?? []).Where(u => Gespeichert(u, bisher) is null).ToList();
        if (neue.Count == 0)
        {
            return (null, null);
        }
        var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperreAsync(db, ct);
        var ueber = await DarueberAsync(db, nummer, ct);
        var grund = neue.FirstOrDefault(u => ueber.Contains(u.Nummer)) is { } kreis ? $"Kreis: Kalkulation {kreis.Name()} enthält diese Baugruppe schon." : null;
        foreach (var u in neue.TakeWhile(_ => grund is null))
        {
            (_, grund) = await LadenAsync(db, u.Nummer, u.Versionsnummer, ct);
        }
        if (grund is null)
        {
            return (transaktion, null);
        }
        await transaktion.DisposeAsync();
        return (null, Problem(grund));
    }

    public static Task SperreAsync(KalkulationDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantFuerFilter, "baugruppe")}, 0))", ct);

    /// <summary>Die Kalkulation selbst und alle, in denen sie heute steckt, auch über mehrere Ebenen; abgelöste und verworfene Versionen zählen nicht.</summary>
    public static async Task<HashSet<int>> DarueberAsync(KalkulationDbContext db, int nummer, CancellationToken ct)
    {
        HashSet<int> gefunden = [nummer];
        List<int> offen = [nummer];
        while (offen.Count > 0)
        {
            var teile = offen;
            var eltern = await db.Kalkulationen.AsNoTracking()
                .Where(k => (k.Status == Versionsstatus.InArbeit || k.Status == Versionsstatus.Freigegeben) && k.Unterteile.Any(u => teile.Contains(u.Teilnummer)))
                .Select(k => k.Nummer).Distinct().ToListAsync(ct);
            offen = [.. eltern.Where(gefunden.Add)];
        }
        return gefunden;
    }

    /// <summary>Baugruppen, in denen eine Kalkulation direkt steckt; <paramref name="version"/> null = in irgendeiner Version.</summary>
    public static async Task<IReadOnlyList<Baugruppenverwendung>> VerwendungAsync(KalkulationDbContext db, int nummer, int? version, CancellationToken ct) =>
        await db.Kalkulationen.AsNoTracking().Where(k => k.Status != Versionsstatus.Verworfen)
            .SelectMany(k => k.Unterteile.Where(u => u.Teilnummer == nummer && (version == null || u.Teilversion == version)), (k, u) => new { k, u })
            .OrderBy(x => x.k.Nummer).ThenByDescending(x => x.k.Versionsnummer)
            .Select(x => new Baugruppenverwendung(x.k.Id, x.k.Nummer, x.k.Versionsnummer, x.k.Status, x.k.Bezeichnung, x.u.Menge, x.u.Teilversion)).ToListAsync(ct);

    public static async Task<IReadOnlyList<Unterteilabgleich>> AbgleichenAsync(KalkulationDbContext db, Kalkulationsauftrag auftrag, CancellationToken ct)
    {
        var teile = auftrag.Unterteile ?? [];
        if (teile.Count == 0)
        {
            return [];
        }
        var alle = Baugruppenregeln.Alle(auftrag).Select(u => u.Nummer).Distinct().ToList();
        var staende = (await db.Kalkulationen.AsNoTracking().Where(k => alle.Contains(k.Nummer)).Select(k => new { k.Nummer, k.Versionsnummer, k.Status }).ToListAsync(ct))
            .ToLookup(k => k.Nummer, k => new Versionsstand(k.Versionsnummer, k.Status));
        var direkt = teile.Select(u => u.Kalkulation).OfType<Guid>().ToList();
        var heute = await db.Kalkulationen.AsNoTracking().Where(k => direkt.Contains(k.Id)).MitZeilen().ToListAsync(ct);
        List<Unterteilabgleich> ergebnis = [];
        foreach (var (u, i) in teile.Select((u, i) => (u, i)))
        {
            var k = heute.FirstOrDefault(x => x.Nummer == u.Nummer && x.Versionsnummer == u.Versionsnummer);
            var geaendert = k is { Status: Versionsstatus.InArbeit or Versionsstatus.Freigegeben } && await AusAsync(db, k, ct) is { } frisch && !Baugruppenregeln.Gleich(u, frisch);
            var neu = Neuere(u, k?.Status, staende[u.Nummer]);
            List<string> hinweise = [];
            if (k is null)
            {
                hinweise.Add($"Kalkulation {u.Kennung()} gibt es nicht mehr.");
            }
            else if (k.Status == Versionsstatus.InArbeit)
            {
                hinweise.Add("Arbeitsstand, noch nicht freigegeben.");
            }
            else if (k.Status == Versionsstatus.Verworfen)
            {
                hinweise.Add("Diese Version ist verworfen.");
            }
            if (geaendert)
            {
                hinweise.Add("Die Kalkulation des Teils hat sich seit der Übernahme geändert.");
            }
            if (neu is not null)
            {
                hinweise.Add($"Version {neu.Nummer} ist {Versionsregeln.Text(neu.Status)}.");
            }
            foreach (var t in Baugruppenregeln.Alle(u.Auftrag).DistinctBy(t => (t.Nummer, t.Versionsnummer)))
            {
                var status = staende[t.Nummer].FirstOrDefault(s => s.Nummer == t.Versionsnummer)?.Status;
                if (Neuere(t, status, staende[t.Nummer]) is { } neuer)
                {
                    hinweise.Add($"Darin {t.Name()}: Version {neuer.Nummer} ist {Versionsregeln.Text(neuer.Status)}; zuerst dort übernehmen.");
                }
            }
            ergebnis.Add(new(i, u.Nummer, u.Versionsnummer, k?.Status, geaendert, neu?.Nummer, hinweise));
        }
        return ergebnis;
    }

    /// <summary>Neuere freigegebene Version; ist die übernommene verworfen oder gelöscht, sonst auch die in Arbeit.</summary>
    private static Versionsstand? Neuere(Unterteil u, Versionsstatus? status, IEnumerable<Versionsstand> alle) =>
        alle.FirstOrDefault(v => v.Status == Versionsstatus.Freigegeben && v.Nummer != u.Versionsnummer && (v.Nummer > u.Versionsnummer || status is null or Versionsstatus.Verworfen))
        ?? (status is null or Versionsstatus.Verworfen ? alle.FirstOrDefault(v => v.Status == Versionsstatus.InArbeit && v.Nummer != u.Versionsnummer) : null);

    /// <summary>Alle abweichenden Unterteile auf den heutigen Stand; jede Änderung steht als Satz in der Liste.</summary>
    public static async Task<(Kalkulationsauftrag Auftrag, List<string> Abweichungen)> AufHeuteAsync(KalkulationDbContext db, Kalkulationsauftrag auftrag, CancellationToken ct)
    {
        List<string> abweichungen = [];
        var teile = (auftrag.Unterteile ?? []).ToList();
        foreach (var a in await AbgleichenAsync(db, auftrag, ct))
        {
            var u = teile[a.Position];
            var (frisch, grund) = a.Uebernehmbar ? await LadenAsync(db, a.Nummer, a.NeueVersion ?? a.Versionsnummer, ct) : (null, a.Status is null or Versionsstatus.Verworfen ? a.Hinweise[0] : null);
            if (frisch is not null)
            {
                teile[a.Position] = frisch with { Menge = u.Menge };
                abweichungen.Add($"Unterteil {u.Name()}: Stand {frisch.Kennung()} übernommen{(frisch.Status == Versionsstatus.InArbeit ? " (in Arbeit)" : "")}.");
            }
            else if (grund is not null)
            {
                abweichungen.Add($"Unterteil {u.Name()}: {grund} Ein anderes wählen.");
            }
        }
        return (auftrag.Unterteile is null ? auftrag : auftrag with { Unterteile = teile }, abweichungen);
    }

    /// <summary>Warum die Unterteile eine Freigabe verhindern, oder null: Jedes muss freigegeben sein (auch inzwischen abgelöst) und so rechnen wie seine Kalkulation.</summary>
    /// <param name="mitfreigegeben">Teile in Arbeit, die in demselben Schritt freigegeben werden.</param>
    public static string? Freigabehindernis(IReadOnlyList<Unterteil>? teile, IReadOnlyList<Unterteilabgleich> abgleich, IReadOnlySet<(int Nummer, int Versionsnummer)>? mitfreigegeben = null)
    {
        var offen = abgleich.Where(a => a.Geaendert || !(a.Status is Versionsstatus.Freigegeben or Versionsstatus.Abgeloest
                || (a.Status == Versionsstatus.InArbeit && mitfreigegeben?.Contains((a.Nummer, a.Versionsnummer)) == true)))
            .Select(a => $"{teile![a.Position].Name()} ({(a.Geaendert ? "geändert" : a.Status is { } s ? Versionsregeln.Text(s) : "gelöscht")})").ToList();
        return offen.Count == 0 ? null : $"Erst die Unterteile freigeben und ihren Stand übernehmen: {string.Join(", ", offen)}.";
    }
}
