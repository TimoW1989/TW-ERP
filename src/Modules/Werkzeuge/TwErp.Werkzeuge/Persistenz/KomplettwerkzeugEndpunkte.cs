using System.Linq.Expressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Ressourcen.Contracts;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Komplettwerkzeuge unter <c>/api/werkzeuge/komplettwerkzeuge</c> (WZ11 bis WZ13).</summary>
internal static class KomplettwerkzeugEndpunkte
{
    private const string Was = "Komplettwerkzeug";

    private static readonly Listensortierung<KomplettwerkzeugEintrag> Sortierung = new Listensortierung<KomplettwerkzeugEintrag>("nummer", t => t.Id)
        .Mit("nummer", t => t.Nummer)
        .Mit("bezeichnung", t => t.Bezeichnung, gleichstand: q => q.ThenBy(t => t.Nummer))
        .Mit("durchmesserMm", t => t.DurchmesserMm, t => t.DurchmesserMm == null, q => q.ThenBy(t => t.Nummer));

    public static void MapKomplettwerkzeuge(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/komplettwerkzeuge");
        g.MapGet("", Suchen).Seitenweise<Komplettwerkzeugzeile>(Sortierung).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapPost("", Anlegen).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
        g.MapGet("/{nummer}", Lesen).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapPut("/{nummer}", Aendern).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
        g.MapDelete("/{nummer}", Loeschen).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
        g.MapGet("/{nummer}/aenderungen", Aenderungen).Berechtigung(WerkzeugeBerechtigungen.Sehen);
    }

    /// <param name="arbeitsplatz">Nur Werkzeuge, die in diese Maschine passen, und solche ohne Angabe.</param>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, string? klasse, string? arbeitsplatz, bool? gesperrte, WerkzeugeDbContext db, Werkzeugdienst dienst, CancellationToken ct)
    {
        var alle = db.Komplettwerkzeuge.AsNoTracking();
        var nummern = anfrage.NurNummern;
        var auswahl = nummern.Count > 0 ? alle.Where(t => nummern.Contains(t.Nummer)) : gesperrte == true ? alle : alle.Where(t => !t.Gesperrt);
        var abfrage = string.IsNullOrWhiteSpace(klasse) ? auswahl : auswahl.Where(t => t.Klasse == klasse);
        abfrage = string.IsNullOrWhiteSpace(arbeitsplatz) ? abfrage : abfrage.Where(t => t.Maschinen.Count == 0 || t.Maschinen.Any(m => m.Arbeitsplatz == arbeitsplatz));
        var klassen = (await dienst.KlassenAsync(ct)).ToDictionary(k => k.Schluessel, k => k.Bezeichnung, StringComparer.Ordinal);
        var seite = await Gesucht(abfrage, anfrage.Suche).SeiteAsync(auswahl, anfrage, Sortierung, q => q.Select(t => new { t.Nummer, t.Version, t.Bezeichnung, t.Klasse, t.DurchmesserMm, t.LaengeMm, t.Aufnahme, Teile = t.Stueckliste.Count, t.Gesperrt }), ct);
        return Results.Ok(new Listenseite<Komplettwerkzeugzeile>([.. seite.Zeilen.Select(t => new Komplettwerkzeugzeile(t.Nummer, t.Version, t.Bezeichnung, klassen.GetValueOrDefault(t.Klasse, t.Klasse), t.DurchmesserMm, t.LaengeMm, t.Aufnahme, t.Teile, t.Gesperrt))],
            seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse));
    }

    public static IQueryable<KomplettwerkzeugEintrag> Gesucht(IQueryable<KomplettwerkzeugEintrag> abfrage, string? suche)
    {
        Expression<Func<KomplettwerkzeugEintrag, string>> spalte = t => t.Suche;
        return Suchtext.Woerter(suche).Aggregate(abfrage, (q, wort) => q.Where(Suchfilter.MitNummern(wort, spalte)));
    }

    private static IQueryable<KomplettwerkzeugEintrag> Voll(WerkzeugeDbContext db) => db.Komplettwerkzeuge.Include(t => t.Stueckliste).Include(t => t.Maschinen).Include(t => t.Schnittwerte).AsSplitQuery();

    private static async Task<IResult> Lesen(string nummer, WerkzeugeDbContext db, Werkzeugdienst dienst, IServiceProvider dienste, CancellationToken ct) =>
        await Voll(db).AsNoTracking().FirstOrDefaultAsync(t => t.Nummer == nummer, ct) is { } t ? Results.Ok(await AusgabeAsync(t, db, dienst, dienste, ct)) : Antworten.NichtGefunden(Was, nummer);

    private static async Task<IResult> Aenderungen(string nummer, WerkzeugeDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Komplettwerkzeuge.AsNoTracking().Where(x => x.Nummer == nummer).Select(x => (DateTimeOffset?)x.ErstelltAm).FirstOrDefaultAsync(ct) is { } seit
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(KomplettwerkzeugEintrag.Objektart, nummer, Von: seit), rechte, ct)) : Antworten.NichtGefunden(Was, nummer);

    private static async Task<IResult> Anlegen(Komplettwerkzeugeingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, INummernkreise nummern, IServiceProvider dienste, CancellationToken ct)
    {
        var (fehler, teile) = await PruefenAsync(e, null, db, dienst, dienste, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var kreis = Werkzeugregeln.Typkreis((await dienst.KlasseAsync(e.Klasse!.Trim(), ct)).Art);
        var t = new KomplettwerkzeugEintrag { Id = Guid.CreateVersion7(), ErstelltVon = dienst.Benutzer, ErstelltAm = dienst.Jetzt, GeaendertAm = dienst.Jetzt, Version = 1 };
        do
        {
            t.Nummer = (await nummern.NaechsteAsync(kreis, ct)).Text;
        }
        while (await db.Komplettwerkzeuge.AnyAsync(x => x.Nummer == t.Nummer, ct));
        Uebernehmen(db, t, e, teile);
        db.Komplettwerkzeuge.Add(t);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Created($"/api/werkzeuge/komplettwerkzeuge/{t.Nummer}", await AusgabeAsync(t, db, dienst, dienste, ct));
    }

    private static async Task<IResult> Aendern(string nummer, Komplettwerkzeugeingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        if (await Voll(db).FirstOrDefaultAsync(x => x.Nummer == nummer, ct) is not { } t)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (t.Version != e.Version)
        {
            return Antworten.Konflikt(Was, t.Version);
        }
        var (fehler, teile) = await PruefenAsync(e, t, db, dienst, dienste, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        Antworten.NaechsteVersion(db, t, e.Version);
        t.GeaendertAm = dienst.Jetzt;
        Uebernehmen(db, t, e, teile);
        return await Antworten.SichernOderKonfliktAsync(db, Was, ct) ?? Results.Ok(await AusgabeAsync(t, db, dienst, dienste, ct));
    }

    private static async Task<IResult> Loeschen(string nummer, int version, WerkzeugeDbContext db, CancellationToken ct)
    {
        if (await Voll(db).FirstOrDefaultAsync(x => x.Nummer == nummer, ct) is not { } t)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (t.Version != version)
        {
            return Antworten.Konflikt(Was, t.Version);
        }
        if (await ListenAsync(db, t.Id, ct) is { Count: > 0 } listen)
        {
            return Antworten.InVerwendung(Was, $"Es steht in {string.Join(", ", listen.Take(5))}. Bitte sperren statt löschen.");
        }
        if (await db.Exemplarbewegungen.AsNoTracking().AnyAsync(b => b.Komplettwerkzeug == nummer, ct))
        {
            return Antworten.InVerwendung(Was, "Es war schon montiert. Bitte sperren statt löschen.");
        }
        db.Komplettwerkzeuge.Remove(t);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.NoContent();
    }

    private static Task<List<string>> ListenAsync(WerkzeugeDbContext db, Guid id, CancellationToken ct) =>
        db.Listenversionen.AsNoTracking().Where(v => v.Zeilen.Any(z => z.KomplettwerkzeugId == id)).Select(v => v.Nummer).Distinct().OrderBy(n => n).Take(50).ToListAsync(ct);

    private static async Task<(Dictionary<string, string> Fehler, Dictionary<string, Guid> Teile)> PruefenAsync(Komplettwerkzeugeingabe e, KomplettwerkzeugEintrag? bisher, WerkzeugeDbContext db, Werkzeugdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var fehler = Stammpruefung.Pruefen(e, bisher, await dienst.KlassenAsync(ct));
        var nummern = (e.Stueckliste ?? []).Select(z => Werkzeugregeln.Leer(z.Komponente)?.ToUpperInvariant()).ToList();
        var da = await db.Komponenten.AsNoTracking().Where(k => nummern.Contains(k.Nummer)).Select(k => new { k.Nummer, k.Id, k.Gesperrt }).ToDictionaryAsync(k => k.Nummer, ct);
        for (var i = 0; i < nummern.Count; i++)
        {
            if (nummern[i] is { } n && !fehler.ContainsKey($"stueckliste[{i}].komponente") && (!da.TryGetValue(n, out var k) || (k.Gesperrt && bisher?.Stueckliste.Exists(z => z.KomponenteId == k.Id) != true)))
            {
                fehler[$"stueckliste[{i}].komponente"] = k is null ? $"Die Komponente {n} gibt es nicht." : $"{n} ist gesperrt.";
            }
        }
        var plaetze = (e.Maschinen ?? []).Select(Werkzeugregeln.Leer).OfType<string>().Except(bisher?.Maschinen.Select(m => m.Arbeitsplatz) ?? [], StringComparer.Ordinal).ToList();
        if (plaetze.Count > 0 && dienste.GetService<IArbeitsplatzAuskunft>() is { } auskunft)
        {
            var bekannt = await auskunft.LesenAsync(plaetze, ct);
            if (plaetze.Find(p => !bekannt.ContainsKey(p)) is { } fremd)
            {
                fehler["maschinen"] = $"Den Arbeitsplatz {fremd} gibt es nicht.";
            }
        }
        return (fehler, da.ToDictionary(k => k.Key, k => k.Value.Id, StringComparer.Ordinal));
    }

    private static void Uebernehmen(WerkzeugeDbContext db, KomplettwerkzeugEintrag t, Komplettwerkzeugeingabe e, Dictionary<string, Guid> teile)
    {
        (t.Bezeichnung, t.Klasse) = (e.Bezeichnung!.Trim(), e.Klasse!.Trim());
        (t.LaengeMm, t.LaengeToleranzMm, t.DurchmesserMm, t.DurchmesserToleranzMm) = (e.LaengeMm, e.LaengeToleranzMm, e.DurchmesserMm, e.DurchmesserToleranzMm);
        (t.AuskraglaengeMm, t.AuskraglaengeToleranzMm, t.Schneiden, t.Standgroesse) = (e.AuskraglaengeMm, e.AuskraglaengeToleranzMm, e.Schneiden, e.Standgroesse);
        (t.Aufnahme, t.Bemerkung, t.Gesperrt) = (Werkzeugregeln.Leer(e.Aufnahme), Werkzeugregeln.Leer(e.Bemerkung), e.Gesperrt);

        var liste = (e.Stueckliste ?? []).Select((z, i) => (Nummer: z.Komponente!.Trim().ToUpperInvariant(), Menge: z.Menge!.Value, Reihe: i + 1)).ToList();
        t.Stueckliste.RemoveAll(z => liste.TrueForAll(n => n.Nummer != z.Komponente));
        foreach (var (nummer, menge, reihe) in liste)
        {
            if (t.Stueckliste.Find(z => z.Komponente == nummer) is not { } z)
            {
                z = Neu(db, t, t.Stueckliste, new StuecklistenEintrag { Id = Guid.CreateVersion7(), KomplettwerkzeugId = t.Id, Komponente = nummer, KomponenteId = teile[nummer] });
            }
            (z.Menge, z.Reihenfolge) = (menge, reihe);
        }

        var maschinen = (e.Maschinen ?? []).Select(Werkzeugregeln.Leer).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        t.Maschinen.RemoveAll(m => !maschinen.Contains(m.Arbeitsplatz));
        foreach (var platz in maschinen.Where(p => !t.Maschinen.Exists(m => m.Arbeitsplatz == p)))
        {
            Neu(db, t, t.Maschinen, new MaschineEintrag { Id = Guid.CreateVersion7(), KomplettwerkzeugId = t.Id, Arbeitsplatz = platz });
        }

        var werte = (e.Schnittwerte ?? []).ToDictionary(s => s.Gruppe!, StringComparer.Ordinal);
        t.Schnittwerte.RemoveAll(s => !werte.ContainsKey(s.Gruppe));
        foreach (var w in werte.Values)
        {
            if (t.Schnittwerte.Find(s => s.Gruppe == w.Gruppe) is not { } s)
            {
                s = Neu(db, t, t.Schnittwerte, new SchnittwertEintrag { Id = Guid.CreateVersion7(), KomplettwerkzeugId = t.Id, Gruppe = w.Gruppe! });
            }
            (s.Vc, s.Vorschub) = (w.Vc, w.Vorschub);
        }
    }

    /// <summary>Die Schlüssel vergibt der Code: Ohne ausdrückliches Hinzufügen hielte EF eine neue Zeile am geladenen Kopf für eine geänderte.</summary>
    internal static T Neu<T>(WerkzeugeDbContext db, object kopf, List<T> liste, T zeile)
        where T : class
    {
        liste.Add(zeile);
        if (db.Entry(kopf).State != EntityState.Detached)
        {
            db.Add(zeile);
        }
        return zeile;
    }

    private static async Task<Komplettwerkzeugausgabe> AusgabeAsync(KomplettwerkzeugEintrag t, WerkzeugeDbContext db, Werkzeugdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var klasse = await dienst.KlasseAsync(t.Klasse, ct);
        var klassen = (await dienst.KlassenAsync(ct)).ToDictionary(k => k.Schluessel, StringComparer.Ordinal);
        var abWerk = Klassenkatalog.AbWerk.FirstOrDefault(w => w.Schluessel == t.Klasse) is { } w && w.Standgroesse == klasse.Standgroesse;
        var ids = t.Stueckliste.ConvertAll(z => z.KomponenteId);
        var komponenten = await db.Komponenten.AsNoTracking().Where(k => ids.Contains(k.Id)).ToDictionaryAsync(k => k.Id, ct);
        var bestand = await dienst.BestandAsync(ids, ct);
        var plaetze = t.Maschinen.Count > 0 && dienste.GetService<IArbeitsplatzAuskunft>() is { } a ? await a.LesenAsync(t.Maschinen.Select(m => m.Arbeitsplatz), ct) : null;
        return new(t.Nummer, t.Version, t.Bezeichnung, t.Klasse, klasse.Bezeichnung, klasse.Art, t.LaengeMm, t.LaengeToleranzMm, t.DurchmesserMm, t.DurchmesserToleranzMm, t.AuskraglaengeMm, t.AuskraglaengeToleranzMm, t.Schneiden, klasse.Standgroessenart,
            t.Standgroesse, klasse.Standgroesse, abWerk, t.Aufnahme, t.Bemerkung, t.Gesperrt,
            [.. t.Stueckliste.OrderBy(z => z.Reihenfolge).Select(z => komponenten[z.KomponenteId] is var k ? new Stuecklistenzeile(k.Nummer, k.Bezeichnung, k.Kurztext, z.Menge, klassen.GetValueOrDefault(k.Klasse) is not { } kk || Halterregeln.Schneidet(kk.Art), k.Gesperrt, k.BestandNeu, [.. bestand[k.Id].Where(b => b.Zustand is Bestandszustand.Neu or Bestandszustand.Gebraucht)]) : null!)],
            [.. t.Maschinen.OrderBy(m => m.Arbeitsplatz, StringComparer.Ordinal).Select(m => new Maschinenzeile(m.Arbeitsplatz, plaetze?.GetValueOrDefault(m.Arbeitsplatz)?.Bezeichnung))],
            [.. t.Schnittwerte.Join(Zerspanungsgruppe.Alle.Select((g, i) => (g, i)), s => s.Gruppe, g => g.g.Kennung, (s, g) => (s, g)).OrderBy(x => x.g.i).Select(x => new Schnittwertzeile(x.s.Gruppe, x.g.g.Bezeichnung, x.s.Vc, x.s.Vorschub))],
            await ListenAsync(db, t.Id, ct));
    }
}
