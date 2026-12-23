using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Ansicht der Bestandsliste MM07.</summary>
public enum Dublettenansicht
{
    Offen,

    /// <summary>Gültige Entscheidungen „kein Duplikat“.</summary>
    KeinDuplikat,
}

/// <summary>Artikel einer Gruppe mit den Merkmalen, die ihn unterscheiden können.</summary>
public sealed record Gruppenartikel(Guid Id, string Nummer, string Bezeichnung, string Status, bool Gesperrt, string ArtBezeichnung, string? Werkstoff, string? Sorte, string? Farbe, string Masskurz,
    string? Hersteller, string? HerstellerTeilenummer, string? Zeichnungsnummer, string? Zeichnungsindex, string? Kunde, string? Dublettengrund, DateTimeOffset ErstelltAm, int Version);

/// <summary>Zwei Artikel, die derselbe sein können; in „kein Duplikat“ mit Entscheidung.</summary>
public sealed record Gruppenpaar(string A, string B, bool Sicher, string Grund, Guid? Entscheid, string? Entscheidgrund, string? EntschiedenVon, DateTimeOffset? EntschiedenAm);

/// <summary>Artikel, die über Paare zusammenhängen; die kleinste Nummer (<paramref name="Nummer"/>) zuerst.</summary>
/// <param name="Sicher">Mindestens ein Paar ist sicher.</param>
public sealed record Dublettengruppe(string Nummer, bool Sicher, IReadOnlyList<Gruppenartikel> Artikel, IReadOnlyList<Gruppenpaar> Paare);

/// <summary>Bestandsliste: Treffer und Seite zählen Gruppen.</summary>
public sealed record Dublettenliste : Listenseite<Dublettengruppe>
{
    public Dublettenliste(Listenseite<Dublettengruppe> seite)
        : base(seite)
    {
    }

    public required int OffenePaare { get; init; }

    public required int KeinDuplikat { get; init; }

    /// <summary>Geänderte Artikel, deren Paare noch nicht gerechnet sind.</summary>
    public required int InArbeit { get; init; }
}

/// <summary>„Kein Duplikat“ für zwei Artikel in der Version, die der Benutzer gesehen hat.</summary>
public sealed record KeinDuplikat(string? A, int VersionA, string? B, int VersionB, string? Grund);

/// <summary>Wo ein Artikel verwendet wird, bevor er gesperrt und ersetzt wird; dort ändert sich nichts von selbst.</summary>
public sealed record Dublettenverwendung(string Nummer, IReadOnlyList<string> Belege, int WeitereBelege, int Chargen, IReadOnlyList<string> Zuschnitte);

/// <summary>
/// Bestandsliste möglicher Dubletten unter <c>/api/material/dubletten</c> (MM07). Zusammengelegt wird nie: Ein Artikel wird gesperrt und nennt
/// den, der gilt, oder das Paar ist als „kein Duplikat“ entschieden.
/// </summary>
internal static class DublettenEndpunkte
{
    private const string Was = "Artikel";
    private const int BelegeHoechstens = 10;

    /// <summary>Beim Öffnen so viele Artikel nachrechnen; mehr (ein großer Import) erledigt der Lauf im Hintergrund.</summary>
    private const int SofortNachziehen = 400;

    public static void MapDubletten(this RouteGroupBuilder api)
    {
        api.MapGet("/dubletten", Liste).Seitenweise<Dublettengruppe>(Sortierung).Berechtigung(MaterialBerechtigungen.DublettePruefen);
        api.MapGet("/dubletten/verwendung", Verwendung).Berechtigung(MaterialBerechtigungen.DublettePruefen);
        api.MapPost("/dubletten/ersetzen/{id:guid}", Ersetzen).Berechtigung(MaterialBerechtigungen.DublettePruefen);
        api.MapPost("/dubletten/kein-duplikat", Entscheiden).Berechtigung(MaterialBerechtigungen.DublettePruefen);
        api.MapDelete("/dubletten/kein-duplikat/{id:guid}", Zuruecknehmen).Berechtigung(MaterialBerechtigungen.DublettePruefen);
    }

    /// <summary>Sichere zuerst, sonst nach der kleinsten Nummer.</summary>
    private static readonly Listensortierung<ArtikelEintrag> Sortierung = new Listensortierung<ArtikelEintrag>("sicher", a => a.Id)
        .Mit("sicher", a => a.Nummer)
        .Mit("nummer", a => a.Nummer);

    private sealed record Kante(Guid A, Guid B, bool Sicher);

    private static async Task<IResult> Liste([AsParameters] Listenanfrage anfrage, Dublettenansicht? ansicht, bool? sicher, MaterialDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var inArbeit = await Dublettenbestand.NachziehenAsync(db, SofortNachziehen, ct);
        // Nur Artikel, für die noch nichts entschieden ist: weder archiviert noch gesperrt und ersetzt.
        var geltende = Partnerbezug.Geltende(db.Artikel.AsNoTracking()).Where(a => a.Status != nameof(Artikelstatus.Archiviert));
        var paare = from p in db.Dublettenpaare.AsNoTracking()
                    join a in geltende on p.ArtikelA equals a.Id
                    join b in geltende on p.ArtikelB equals b.Id
                    select new { Paar = p, Entschieden = db.Dublettenentscheide.Any(d => d.ArtikelA == a.Id && d.ArtikelB == b.Id && d.AbdruckA == a.Dublettenabdruck && d.AbdruckB == b.Dublettenabdruck) };
        var keinDuplikat = ansicht == Dublettenansicht.KeinDuplikat;
        var kanten = await paare.Where(p => p.Entschieden == keinDuplikat).Select(p => new Kante(p.Paar.ArtikelA, p.Paar.ArtikelB, p.Paar.Stufe == Dublettenstufe.Sicher)).ToListAsync(ct);
        var andere = await paare.CountAsync(p => p.Entschieden != keinDuplikat, ct);

        var gruppen = Gruppieren(kanten);
        var gesamt = gruppen.Count;
        if (sicher is { } s)
        {
            gruppen = [.. gruppen.Where(g => g.Sicher == s)];
        }
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct);
        if (Suchtext.Woerter(anfrage.Suche) is { Count: > 0 } worte)
        {
            var gesucht = worte.Aggregate(geltende, (q, wort) => q.Where(ArtikelEndpunkte.Passt(werkstoffe.Values, wort)))
                .Where(a => db.Dublettenpaare.Any(p => p.ArtikelA == a.Id || p.ArtikelB == a.Id));
            var treffer = (await gesucht.Select(a => a.Id).ToListAsync(ct)).ToHashSet();
            gruppen = [.. gruppen.Where(g => g.Artikel.Any(treffer.Contains))];
        }
        List<Guid> beteiligt = [.. gruppen.SelectMany(g => g.Artikel)];
        var nummern = await db.Artikel.AsNoTracking().Where(a => beteiligt.Contains(a.Id)).Select(a => new { a.Id, a.Nummer }).ToDictionaryAsync(a => a.Id, a => a.Nummer, ct);
        var (feld, absteigend) = Listenanfrage.Sortierfeld(anfrage.Sortierung ?? "sicher");
        var sortiert = gruppen.Select(g => (Gruppe: g, Erste: g.Artikel.Select(id => nummern.GetValueOrDefault(id, "")).Min(StringComparer.Ordinal)!))
            .OrderByDescending(g => feld == "sicher" && g.Gruppe.Sicher != absteigend).ThenBy(g => g.Erste, StringComparer.Ordinal).Select(g => g.Gruppe).ToList();
        if (feld == "nummer" && absteigend)
        {
            sortiert.Reverse();
        }
        var seite = sortiert.Skip(anfrage.Uebersprungen).Take(anfrage.Zeilen).ToList();
        var zeilen = await AusgabeAsync(db, seite, keinDuplikat, werkstoffe, await rechte.HatAsync(Dublettensuche.KundenRecht, ct), ct);
        return Results.Ok(new Dublettenliste(new(zeilen, gruppen.Count, gesamt, anfrage.Seitennummer, anfrage.Zeilen))
        {
            OffenePaare = keinDuplikat ? andere : kanten.Count,
            KeinDuplikat = keinDuplikat ? kanten.Count : andere,
            InArbeit = inArbeit,
        });
    }

    private sealed record Gruppe(IReadOnlyList<Guid> Artikel, bool Sicher);

    /// <summary>Zusammenhängende Paare sind eine Gruppe: A = B und B = C stehen zusammen, auch ohne Paar A–C.</summary>
    private static List<Gruppe> Gruppieren(IReadOnlyList<Kante> kanten)
    {
        var eltern = new Dictionary<Guid, Guid>();
        Guid Wurzel(Guid x)
        {
            var w = eltern.GetValueOrDefault(x, x);
            return w == x ? x : eltern[x] = Wurzel(w);
        }
        foreach (var k in kanten)
        {
            var (a, b) = (Wurzel(k.A), Wurzel(k.B));
            (eltern[a], eltern[b]) = (a, a);
        }
        var sichere = kanten.Where(k => k.Sicher).Select(k => Wurzel(k.A)).ToHashSet();
        return [.. kanten.SelectMany(k => new[] { k.A, k.B }).Distinct().GroupBy(Wurzel).Select(g => new Gruppe([.. g], sichere.Contains(g.Key)))];
    }

    private static async Task<IReadOnlyList<Dublettengruppe>> AusgabeAsync(MaterialDbContext db, IReadOnlyList<Gruppe> gruppen, bool keinDuplikat, Dictionary<Guid, WerkstoffEintrag> werkstoffe, bool mitKunden,
        CancellationToken ct)
    {
        List<Guid> ids = [.. gruppen.SelectMany(g => g.Artikel)];
        var artikel = await db.Artikel.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var paare = await db.Dublettenpaare.AsNoTracking().Where(p => ids.Contains(p.ArtikelA) && ids.Contains(p.ArtikelB)).ToListAsync(ct);
        var entscheide = (await db.Dublettenentscheide.AsNoTracking().Where(d => ids.Contains(d.ArtikelA) && ids.Contains(d.ArtikelB)).ToListAsync(ct))
            .Where(d => artikel[d.ArtikelA].Dublettenabdruck == d.AbdruckA && artikel[d.ArtikelB].Dublettenabdruck == d.AbdruckB).ToDictionary(d => (d.ArtikelA, d.ArtikelB));
        return
        [
            .. gruppen.Select(g => new Dublettengruppe(g.Artikel.Where(artikel.ContainsKey).Select(id => artikel[id].Nummer).Min(StringComparer.Ordinal) ?? "", g.Sicher,
                [.. g.Artikel.Where(artikel.ContainsKey).Select(id => artikel[id]).OrderBy(a => a.Nummer, StringComparer.Ordinal).Select(Zeile)],
                [.. paare.Where(p => g.Artikel.Contains(p.ArtikelA) && entscheide.ContainsKey((p.ArtikelA, p.ArtikelB)) == keinDuplikat).Select(Paar).OrderByDescending(p => p.Sicher).ThenBy(p => p.A, StringComparer.Ordinal)
                    .ThenBy(p => p.B, StringComparer.Ordinal)])),
        ];

        Gruppenartikel Zeile(ArtikelEintrag a) => new(a.Id, a.Nummer, a.Bezeichnung, a.Status, a.Gesperrt, Artikelarten.Info(Enum.Parse<Artikelart>(a.Art)).Bezeichnung,
            a.WerkstoffId is { } w && werkstoffe.TryGetValue(w, out var stoff) ? stoff.Nummer : null, a.Sorte, a.Farbe, ArtikelEndpunkte.Masskurz(Enum.Parse<Halbzeugform>(a.Form), Artikelpruefung.Rechenmasse(a)),
            a.Hersteller, a.HerstellerTeilenummer, a.Zeichnungsnummer, a.Zeichnungsindex, mitKunden ? a.Kunde : null, a.Dublettengrund, a.ErstelltAm, a.Version);

        Gruppenpaar Paar(DublettenpaarEintrag p)
        {
            string[] nummern = [.. new[] { artikel[p.ArtikelA].Nummer, artikel[p.ArtikelB].Nummer }.Order(StringComparer.Ordinal)];
            var e = entscheide.GetValueOrDefault((p.ArtikelA, p.ArtikelB));
            return new(nummern[0], nummern[1], p.Stufe == Dublettenstufe.Sicher, p.Grund, e?.Id, e?.Grund, e?.EntschiedenVon, e?.EntschiedenAm);
        }
    }

    private static async Task<IResult> Verwendung(string? artikel, MaterialDbContext db, IEnumerable<IArtikelverwendung> verwendung, CancellationToken ct)
    {
        if (await db.Artikel.AsNoTracking().FirstOrDefaultAsync(a => a.Nummer == artikel, ct) is not { } a)
        {
            return Antworten.Ungueltig(Was, "artikel", $"Den Artikel {artikel} gibt es für diesen Mandanten nicht.");
        }
        var belege = new List<string>();
        foreach (var v in verwendung)
        {
            belege.AddRange((await v.BelegeAsync([a.Nummer], ct)).GetValueOrDefault(a.Nummer) ?? []);
        }
        return Results.Ok(new Dublettenverwendung(a.Nummer, [.. belege.Take(BelegeHoechstens)], Math.Max(0, belege.Count - BelegeHoechstens), await db.Chargen.CountAsync(c => c.ArtikelId == a.Id, ct),
            await db.Artikel.AsNoTracking().Where(x => x.AusgangsartikelId == a.Id).OrderBy(x => x.Nummer).Select(x => x.Nummer).Take(BelegeHoechstens).ToListAsync(ct)));
    }

    /// <summary>Sperrt den Artikel und nennt den, der gilt. Belege, Chargen und Zuschnitte bleiben beim alten.</summary>
    private static Task<IResult> Ersetzen(Guid id, Ersetzung e, MaterialDbContext db, CancellationToken ct) => ArtikelEndpunkte.ErsetzenAsync(id, e, db, (a, gilt) =>
        a.Art != gilt.Art && a.ZeichnungSchluessel != gilt.ZeichnungSchluessel ? $"Artikel {gilt.Nummer} hat eine andere Artikelart."
        : a.Status == nameof(Artikelstatus.Freigegeben) && gilt.Status != nameof(Artikelstatus.Freigegeben) ? $"Artikel {gilt.Nummer} ist noch nicht freigegeben; erst freigeben (MM05) oder umgekehrt ersetzen."
        : null, ct);

    private static async Task<IResult> Entscheiden(KeinDuplikat e, MaterialDbContext db, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        if (WerkstoffEndpunkte.Leer(e.Grund) is not { } grund || grund.Length > Artikelregeln.DublettengrundMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "grund", string.IsNullOrWhiteSpace(e.Grund) ? "Der Grund fehlt (z. B. andere Festigkeit)." : $"Höchstens {Artikelregeln.DublettengrundMaxLaenge} Zeichen.");
        }
        var artikel = await db.Artikel.AsNoTracking().Where(a => a.Nummer == e.A || a.Nummer == e.B).ToListAsync(ct);
        if (artikel.FirstOrDefault(a => a.Nummer == e.A) is not { } x || artikel.FirstOrDefault(a => a.Nummer == e.B) is not { } y || x.Id == y.Id)
        {
            return Antworten.Ungueltig(Was, "b", "Zwei vorhandene Artikel nennen.");
        }
        if (x.Version != e.VersionA || y.Version != e.VersionB)
        {
            return Antworten.Konflikt(Was, x.Version != e.VersionA ? x.Version : y.Version);
        }
        var neu = Dublettenbestand.Entscheid(x, x.Dublettenabdruck, y, y.Dublettenabdruck, grund, benutzer.Name);
        // Eine frühere Entscheidung, die durch geänderte Merkmale hinfällig ist, geht in der neuen auf.
        if (await db.Dublettenentscheide.FirstOrDefaultAsync(d => d.ArtikelA == neu.ArtikelA && d.ArtikelB == neu.ArtikelB, ct) is { } alt)
        {
            (alt.AbdruckA, alt.AbdruckB, alt.Grund, alt.EntschiedenVon, alt.EntschiedenAm) = (neu.AbdruckA, neu.AbdruckB, neu.Grund, neu.EntschiedenVon, neu.EntschiedenAm);
        }
        else
        {
            db.Dublettenentscheide.Add(neu);
        }
        return await Antworten.SichernAsync(db, Was, "b", "Das Paar hat gerade jemand anderes entschieden; neu laden.", ct) ?? Results.NoContent();
    }

    /// <summary>Entscheidung zurücknehmen: Das Paar steht wieder unter „offen“.</summary>
    private static async Task<IResult> Zuruecknehmen(Guid id, MaterialDbContext db, CancellationToken ct)
    {
        if (await db.Dublettenentscheide.FirstOrDefaultAsync(d => d.Id == id, ct) is not { } e)
        {
            return Antworten.NichtGefunden("Entscheidung", id);
        }
        db.Dublettenentscheide.Remove(e);
        return await Antworten.SichernAsync(db, "Entscheidung", ct) ?? Results.NoContent();
    }
}
