using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <param name="Rahmen">Nur gelesen.</param>
/// <param name="Menge">Vereinbart und von anderen abgerufen.</param>
/// <param name="Anlaesse">Warum der Abruf eine Entscheidung braucht; leer = passt.</param>
/// <param name="Ueberzug">So viel dieses Abrufs ist im Rahmen nicht vereinbart. Was ein anderer Abruf überzieht, zählt dort.</param>
/// <param name="Bisher">Davon schon gesichert.</param>
internal sealed record Abruflage(AuftragEintrag Rahmen, PositionEintrag Position, Rahmenmenge Menge, decimal Abruf, IReadOnlyList<Abrufanlass> Anlaesse, decimal Ueberzug, decimal Bisher)
{
    public IReadOnlyList<string> Fragen => [.. Anlaesse.Select(x => Rahmenregel.Text(x, Menge, Abruf, Position.Mindestabruf, Rahmen.LaufzeitVon!.Value, Rahmen.LaufzeitBis!.Value, Einheiten.Anzeige(Position.Einheit)))];
}

/// <param name="Abgerufen">Alle nicht stornierten Abrufe, auch noch nicht bestätigte.</param>
internal sealed record Rahmenpositionsstand(int Position, string? Artikel, string? Index, string? Zeichnungsnummer, string Bezeichnung, decimal Menge, decimal Abgerufen, decimal Geliefert, string EinheitText, decimal? Mindestabruf, bool Storniert)
{
    public decimal Rest => Menge - Abgerufen;
}

internal sealed record Rahmenstand(string Nummer, Rahmenstatus Status, DateOnly Von, DateOnly Bis, IReadOnlyList<Rahmenpositionsstand> Positionen);

/// <summary>
/// Rahmen und seine Abrufe. Die Restmenge steht nirgends: Sie ist immer die vereinbarte Menge ohne die nicht stornierten Abrufe. Wer sie verändert, hält vorher die Sperre des Rahmens (<see cref="SperreAsync"/>);
/// sonst vergäben zwei gleichzeitige Abrufe denselben Rest.
/// </summary>
internal sealed class Rahmendienst(AuftragDbContext db)
{
    private static readonly Expression<Func<PositionEintrag, bool>> Ware = p => p.Art != Auftragspositionsart.Text && p.Art != Auftragspositionsart.Einmalkosten;

    /// <summary>Nur in einer Transaktion und immer als letzte Sperre.</summary>
    public Task SperreAsync(string rahmen, CancellationToken ct) => AuftragEndpunkte.SperreAsync(db, "rahmen", rahmen, ct);

    private IQueryable<AuftragEintrag> Abrufe(IReadOnlyCollection<string> rahmen) => db.Auftraege.AsNoTracking().Where(a => a.Rahmen != null && rahmen.Contains(a.Rahmen) && a.Status != Auftragsstatus.Storniert);

    public async Task<decimal> AbgerufenAsync(string rahmen, int position, Guid? ohne, CancellationToken ct) =>
        await Abrufe([rahmen]).Where(a => a.Rahmenposition == position && a.Id != ohne).SelectMany(a => a.Positionen).Where(Ware).Where(p => p.Status != Positionsstatus.Storniert).SumAsync(p => p.Menge, ct);

    /// <summary>Der Rahmen mit der Position, auf die sich der Abruf bezieht; frisch aus der Datenbank.</summary>
    public async Task<(AuftragEintrag Rahmen, PositionEintrag Position)?> LesenAsync(AuftragEintrag abruf, CancellationToken ct) =>
        await db.Auftraege.AsNoTracking().Include(a => a.Positionen).FirstOrDefaultAsync(a => a.Nummer == abruf.Rahmen && a.Art == Auftragsart.Rahmen, ct) is { } r && r.Positionen.FirstOrDefault(p => p.Nummer == abruf.Rahmenposition) is { } p ? (r, p) : null;

    /// <summary>Passt der Abruf so, wie er gerade vorliegt, in seinen Rahmen? Verglichen wird mit dem, was zuletzt gesichert ist.</summary>
    public async Task<Abruflage?> LageAsync(AuftragEintrag a, CancellationToken ct)
    {
        if (await LesenAsync(a, ct) is not var (rahmen, position) || a.Ware() is not { } ware)
        {
            return null;
        }
        var id = a.Id;
        var bisher = await db.Auftraege.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Eingang, x.Abrufgrund, x.Status }).FirstOrDefaultAsync(ct);
        var vorher = bisher is null ? null : await db.Positionen.AsNoTracking().Where(p => p.AuftragId == id && p.Status != Positionsstatus.Storniert).Where(Ware).Select(p => new { p.Menge, p.Preisstand }).FirstOrDefaultAsync(ct);
        var gesichert = vorher?.Menge ?? 0m;
        // Wer den Grund wieder löscht, wird gefragt wie beim ersten Mal.
        var vonVorn = bisher is null || (bisher.Abrufgrund is not null && a.Abrufgrund is null);
        var menge = new Rahmenmenge(position.Menge, await AbgerufenAsync(rahmen.Nummer, position.Nummer, id, ct));
        var neu = ware.Status == Positionsstatus.Storniert ? 0m : ware.Menge;
        // Solange die Menge noch leer ist, fragt nur die Laufzeit.
        var anlaesse = Rahmenregel.Anlaesse(menge, neu, vonVorn ? 0m : gesichert, neu > 0 ? position.Mindestabruf : null, a.Eingang, rahmen.LaufzeitVon!.Value, rahmen.LaufzeitBis!.Value, vonVorn || bisher!.Eingang != a.Eingang);
        var schon = vonVorn ? 0m : Preisstand.Aus(vorher?.Preisstand)?.Ueberzug?.Menge ?? 0m;
        var ueber = Rahmenregel.Ueberzug(menge, neu, vonVorn ? 0m : gesichert, schon);
        return new(rahmen, position, menge, neu, anlaesse, ueber, schon);
    }

    /// <summary>Lässt sich aus diesem Rahmen gerade abrufen? Eine abgelaufene Laufzeit verhindert es nicht, sie fragt nur nach dem Grund.</summary>
    public static string? NichtAbrufbar(AuftragEintrag r, PositionEintrag? p = null) =>
        r.Art != Auftragsart.Rahmen ? $"Auftrag {r.Nummer} ist kein Rahmen."
        : r.Status == Auftragsstatus.Erfasst ? $"Rahmen {r.Nummer} ist noch nicht bestätigt."
        : r.Status == Auftragsstatus.Storniert ? $"Rahmen {r.Nummer} ist storniert."
        : r.Halt ? $"Rahmen {r.Nummer} steht auf Halt: {r.Haltgrund}"
        : p is { Status: Positionsstatus.Storniert } ? $"Position {p.Nummer} des Rahmens {r.Nummer} ist storniert."
        : p is { Halt: true } ? $"Position {p.Nummer} des Rahmens {r.Nummer} steht auf Halt: {p.Haltgrund}" : null;

    /// <summary>Prüft den Abruf unmittelbar vor dem Sichern, unter der Sperre des Rahmens.</summary>
    /// <param name="grund">Womit jemand entschieden hat, dass der Abruf trotzdem gilt.</param>
    /// <returns>Was zu entscheiden bleibt, oder der Vermerk fürs Protokoll über die Entscheidung; beides null = passt.</returns>
    public async Task<(string? Frage, string? Vermerk)> PruefenAsync(AuftragEintrag a, string? grund, CancellationToken ct)
    {
        if (await LageAsync(a, ct) is not { } lage)
        {
            return ($"Den Rahmen {a.Rahmen} gibt es nicht mehr.", null);
        }
        if (lage.Anlaesse.Count == 0)
        {
            return (null, null);
        }
        var text = string.Join(" ", lage.Fragen);
        // Gerade hat ein anderer abgerufen: Über so viel hat niemand entschieden, und die Freigabe rechnet noch mit weniger.
        if (a.Ware() is { } ware && lage.Ueberzug > (Preisstand.Aus(ware.Preisstand)?.Ueberzug?.Menge ?? 0m))
        {
            return ($"{text} {(grund is null ? Grundbitte : "Der Rahmen hat sich gerade geändert. Bitte prüfen und noch einmal sichern.")}", null);
        }
        // Der Grund selbst steht geschützt im Auftrag; er nennt manchmal Preise.
        return grund is null ? ($"{text} {Grundbitte}", null) : (null, $"Abruf aus Rahmen {a.Rahmen} mit Grund: {text}");
    }

    /// <summary>
    /// Merkt sich am Abruf, wie viel davon im Rahmen nicht vereinbart ist. Sonst ginge eine große Menge zum Nachlass oder freien Preis eines kleinen Rahmens hinaus, ohne dass eine zweite Person sie sieht.
    /// </summary>
    /// <param name="wer">Wer die Menge einträgt. Wer sie bestimmt oder den Preis im Rahmen genannt hat, gibt sie nicht frei.</param>
    public static void Ueberziehen(AuftragEintrag a, Abruflage lage, string wer)
    {
        if (a.Ware() is not { } p || Preisstand.Aus(p.Preisstand) is not { } stand)
        {
            return;
        }
        var (q, fund) = (lage.Position, Preisstand.Aus(lage.Position.Preisstand));
        decimal? Je(decimal? preis) => preis * p.Preiseinheit / q.Preiseinheit;
        p.Preisstand = (stand with
        {
            Ueberzug = lage.Ueberzug == 0m ? null
                : new(lage.Ueberzug, Je(fund?.FundGenau ?? q.Fundpreis), Je(fund?.VorNachlass), fund?.Vereinbarung is { } v ? v with { Standard = Je(v.Standard) } : null),
        }).AlsJson();
        if (lage.Ueberzug > 0m)
        {
            a.Preisbearbeiter = [.. a.Preisbearbeiter.Concat(lage.Rahmen.Preisbearbeiter).Concat(lage.Ueberzug > lage.Bisher ? [wer] : []).Distinct()];
        }
    }

    /// <summary>Ein Index, der im Rahmen noch offen ist, sagt nichts Neues: Der Abruf kann ihn schon nachgereicht bekommen haben.</summary>
    public static bool NeuerIndex(PositionEintrag q, PositionEintrag p) => q.ArtikelIndex != p.ArtikelIndex && !Zeichnungsindex.IstOhne(q.ArtikelIndex) && !Zeichnungsindex.IstOffen(q.ArtikelIndex);

    /// <summary>Was seit dem Sichern des Abrufs im Rahmen neu vereinbart ist; leer = nichts.</summary>
    public static IReadOnlyList<string> Neuerungen(AuftragEintrag r, PositionEintrag q, PositionEintrag p)
    {
        List<string> l = [];
        if (q.Preis * p.Preiseinheit != p.Preis * q.Preiseinheit)
        {
            l.Add($"Der Preis im Rahmen {r.Nummer} hat sich geändert. Den Abruf noch einmal sichern, dann gilt er auch hier.");
        }
        if (NeuerIndex(q, p))
        {
            l.Add($"Im Rahmen {r.Nummer} gilt jetzt Index {q.ArtikelIndex}. Den Abruf noch einmal sichern, dann gilt er auch hier.");
        }
        return l;
    }

    public const string Grundbitte = "Bitte den Grund angeben, warum der Abruf trotzdem gilt.";

    /// <summary>Was abgerufen ist, bleibt vereinbart: Weniger als das, ein Storno oder ein anderer Artikel geht dann nicht. null = geht.</summary>
    public async Task<(string Feld, string Text)?> GrenzeAsync(AuftragEintrag r, PositionEintrag vorher, PositionEintrag p, CancellationToken ct)
    {
        if (!Auftragsregeln.Liefert(p.Art) || await AbgerufenAsync(r.Nummer, p.Nummer, null, ct) is not (> 0 and var abgerufen))
        {
            return null;
        }
        var menge = $"{Auftragsregeln.Zahl(abgerufen)} {Einheiten.Anzeige(p.Einheit)}";
        return p.Status == Positionsstatus.Storniert && vorher.Status != Positionsstatus.Storniert ? ("storno", $"Aus Position {p.Nummer} sind schon {menge} abgerufen. Zum Beenden bitte die Menge auf {menge} kürzen.")
            : p.Artikel != vorher.Artikel ? ("artikel", $"Aus Position {p.Nummer} sind schon {menge} abgerufen. Ein anderer Artikel ist eine neue Position.")
            : p.Menge < abgerufen && p.Menge < vorher.Menge ? ("menge", $"Abgerufen sind schon {menge}; weniger geht nicht.") : null;
    }

    /// <summary>Stand der Rahmen mit Rest je Warenposition.</summary>
    public async Task<IReadOnlyDictionary<string, Rahmenstand>> StaendeAsync(IQueryable<AuftragEintrag> welche, CancellationToken ct)
    {
        var rahmen = await welche.AsNoTracking().Where(a => a.Art == Auftragsart.Rahmen).Include(a => a.Positionen).ToListAsync(ct);
        return await StaendeAsync(rahmen, ct);
    }

    public async Task<IReadOnlyDictionary<string, Rahmenstand>> StaendeAsync(IReadOnlyList<AuftragEintrag> rahmen, CancellationToken ct)
    {
        if (rahmen.Count == 0)
        {
            return new Dictionary<string, Rahmenstand>();
        }
        var nummern = rahmen.Select(a => a.Nummer).ToList();
        var abrufe = (await Abrufe(nummern).SelectMany(a => a.Positionen.Where(p => p.Art != Auftragspositionsart.Text && p.Art != Auftragspositionsart.Einmalkosten && p.Status != Positionsstatus.Storniert),
            (a, p) => new { Rahmen = a.Rahmen!, Position = a.Rahmenposition, p.Menge, Geliefert = a.Einteilungen.Where(t => t.PositionId == p.Id).Sum(t => t.Geliefert) }).ToListAsync(ct)).ToLookup(x => (x.Rahmen, x.Position));
        var heute = Auftragsdienst.Heute();
        return rahmen.ToDictionary(a => a.Nummer, a =>
        {
            List<Rahmenpositionsstand> l = [.. a.Geordnet.Where(p => Auftragsregeln.Liefert(p.Art)).Select(p => new Rahmenpositionsstand(p.Nummer, p.Artikel, p.ArtikelIndex, p.Zeichnungsnummer, p.Bezeichnung, p.Menge,
                abrufe[(a.Nummer, p.Nummer)].Sum(x => x.Menge), abrufe[(a.Nummer, p.Nummer)].Sum(x => x.Geliefert), Einheiten.Anzeige(p.Einheit), p.Mindestabruf, p.Status == Positionsstatus.Storniert))];
            return new Rahmenstand(a.Nummer, Rahmenregel.Status(a.Status, [.. l.Where(p => !p.Storniert).Select(p => p.Rest)], a.LaufzeitBis, heute), a.LaufzeitVon ?? a.Eingang, a.LaufzeitBis ?? a.Eingang, l);
        }, StringComparer.Ordinal);
    }

    /// <summary>Abrufe eines Rahmens, der jüngste zuerst; stornierte stehen dabei.</summary>
    public async Task<IReadOnlyList<Abrufzeile>> ZeilenAsync(string rahmen, CancellationToken ct) =>
        [.. (await db.Auftraege.AsNoTracking().Where(a => a.Rahmen == rahmen).OrderByDescending(a => a.Nummer).Select(a => new
        {
            a.Nummer,
            a.Rahmenposition,
            a.Abrufnummer,
            a.Eingang,
            a.Status,
            a.Abrufgrund,
            Ware = a.Positionen.Where(p => p.Art != Auftragspositionsart.Text && p.Art != Auftragspositionsart.Einmalkosten).OrderBy(p => p.Nummer).Select(p => new { p.Menge, p.Einheit }).FirstOrDefault(),
            Geliefert = a.Einteilungen.Sum(t => t.Geliefert),
            Wunsch = a.Einteilungen.Where(t => !t.Erledigt).Min(t => t.Wunschtermin),
            Termin = a.Einteilungen.Where(t => !t.Erledigt).Min(t => t.BestaetigterTermin),
        }).ToListAsync(ct)).Select(a => new Abrufzeile(a.Nummer, a.Rahmenposition ?? 0, a.Abrufnummer, a.Eingang, a.Status, a.Ware?.Menge ?? 0m, a.Geliefert, Einheiten.Anzeige(a.Ware?.Einheit ?? "STK"), a.Wunsch, a.Termin, a.Abrufgrund))];

    private const int LaufendeMax = 200;

    /// <summary>Bestätigte Rahmen, aus denen noch abgerufen werden kann, je Position; der mit dem nächsten Ende zuerst.</summary>
    /// <param name="kunden">null = alle Kunden.</param>
    /// <param name="abgelaufene">Auch Rahmen, deren Laufzeit vorbei ist.</param>
    public async Task<IReadOnlyList<Rahmenzeile>> LaufendeAsync(IReadOnlyList<string>? kunden, bool abgelaufene, CancellationToken ct)
    {
        var heute = Auftragsdienst.Heute();
        var abfrage = db.Auftraege.AsNoTracking().Include(a => a.Positionen).Where(a => a.Art == Auftragsart.Rahmen && a.Status == Auftragsstatus.Bestaetigt && (abgelaufene || a.LaufzeitBis >= heute));
        var rahmen = await (kunden is null ? abfrage : abfrage.Where(a => kunden.Contains(a.Partner))).OrderBy(a => a.LaufzeitBis).ThenBy(a => a.Nummer).Take(LaufendeMax).ToListAsync(ct);
        var staende = await StaendeAsync(rahmen, ct);
        return [.. rahmen.SelectMany(a => staende[a.Nummer].Positionen.Where(p => p is { Storniert: false, Rest: > 0 })
            .Select(p => new Rahmenzeile(a.Nummer, p.Position, a.Partner, a.Kunde, a.Bestellnummer, p.Artikel, p.Index, p.Zeichnungsnummer, p.Bezeichnung, p.Menge, p.Rest, p.EinheitText, staende[a.Nummer].Bis, staende[a.Nummer].Status, a.Halt)))];
    }
}
