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

/// <summary>Werkzeuglisten unter <c>/api/werkzeuge/listen</c> (WZ21 bis WZ23). Geändert wird nur eine Version in Arbeit; alles an einer Liste läuft unter der Zeilensperre ihres Kopfs.</summary>
internal static class ListenEndpunkte
{
    private const string Was = "Werkzeugliste";

    private static readonly Listensortierung<WerkzeuglisteEintrag> Sortierung = new Listensortierung<WerkzeuglisteEintrag>("nummer", l => l.Id)
        .Mit("nummer", l => l.Nummer)
        .Mit("arbeitsplatz", l => l.Arbeitsplatz, gleichstand: q => q.ThenBy(l => l.Programm))
        .Mit("programm", l => l.Programm, gleichstand: q => q.ThenBy(l => l.Nummer));

    public static void MapListen(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/listen");
        g.MapGet("", Suchen).Seitenweise<Listenkopfzeile>(Sortierung).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapPost("", Anlegen).Berechtigung(WerkzeugeBerechtigungen.ListeAendern);
        g.MapGet("/{nummer}", Lesen).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapGet("/{nummer}/aenderungen", Aenderungen).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapPost("/{nummer}/versionen", NeueVersion).Berechtigung(WerkzeugeBerechtigungen.ListeAendern);
        g.MapPut("/{nummer}/gesperrt", Sperren).Berechtigung(WerkzeugeBerechtigungen.ListeFreigeben);
        g.MapPut("/{nummer}/{version:int}", Aendern).Berechtigung(WerkzeugeBerechtigungen.ListeAendern);
        g.MapDelete("/{nummer}/{version:int}", Loeschen).Berechtigung(WerkzeugeBerechtigungen.ListeAendern);
        g.MapPost("/{nummer}/{version:int}/freigeben", Freigeben).Berechtigung(WerkzeugeBerechtigungen.ListeFreigeben);
    }

    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, string? arbeitsplatz, bool? gesperrte, WerkzeugeDbContext db, CancellationToken ct)
    {
        var alle = db.Werkzeuglisten.AsNoTracking();
        var nummern = anfrage.NurNummern;
        var auswahl = nummern.Count > 0 ? alle.Where(l => nummern.Contains(l.Nummer)) : gesperrte == true ? alle : alle.Where(l => !l.Gesperrt);
        var abfrage = Gesucht(db, string.IsNullOrWhiteSpace(arbeitsplatz) ? auswahl : auswahl.Where(l => l.Arbeitsplatz == arbeitsplatz), anfrage.Suche);
        var seite = await abfrage.SeiteAsync(auswahl, anfrage, Sortierung, q => q, ct);
        var ids = seite.Zeilen.Select(l => l.Id).ToList();
        var versionen = (await db.Listenversionen.AsNoTracking().Where(v => ids.Contains(v.WerkzeuglisteId))
            .Select(v => new { v.WerkzeuglisteId, v.Versionsnummer, v.Status, v.Bezeichnung, v.Artikel, v.ArtikelIndex, v.Arbeitsgang, Werkzeuge = v.Zeilen.Count }).ToListAsync(ct)).ToLookup(v => v.WerkzeuglisteId);
        return Results.Ok(new Listenseite<Listenkopfzeile>([.. seite.Zeilen.Select(l =>
        {
            var neueste = versionen[l.Id].MaxBy(v => v.Versionsnummer)!;
            return new Listenkopfzeile(l.Nummer, l.Arbeitsplatz, l.Programm, neueste.Bezeichnung, neueste.Artikel, neueste.ArtikelIndex, neueste.Arbeitsgang, neueste.Versionsnummer, neueste.Status,
                versionen[l.Id].Where(v => v.Status == Listenstatus.Freigegeben).Max(v => (int?)v.Versionsnummer), neueste.Werkzeuge, l.Gesperrt);
        })], seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse));
    }

    /// <summary>Jedes Wort steht am Kopf (Nummer, Maschine, Programm) oder an einer Version (Artikel, Bezeichnung).</summary>
    public static IQueryable<WerkzeuglisteEintrag> Gesucht(WerkzeugeDbContext db, IQueryable<WerkzeuglisteEintrag> abfrage, string? suche)
    {
        Expression<Func<WerkzeuglisteEintrag, string>> kopf = l => l.Suche;
        Expression<Func<ListenversionEintrag, string>> version = v => v.Suche;
        return Suchtext.Woerter(suche).Aggregate(abfrage, (q, wort) =>
        {
            var treffer = db.Werkzeuglisten.Where(Suchfilter.MitNummern(wort, kopf)).Select(l => l.Id).Concat(db.Listenversionen.Where(Suchfilter.MitNummern(wort, version)).Select(v => v.WerkzeuglisteId));
            return q.Where(l => treffer.Contains(l.Id));
        });
    }

    /// <param name="version">Ohne Angabe die zuletzt freigegebene, sonst die in Arbeit.</param>
    /// <param name="neueste">Die neueste, auch wenn sie noch in Arbeit ist.</param>
    /// <param name="stueck">Rechnet den Bedarf für so viele Teile mit.</param>
    private static async Task<IResult> Lesen(string nummer, int? version, bool? neueste, int? stueck, WerkzeugeDbContext db, Werkzeugdienst dienst, IServiceProvider dienste, CancellationToken ct) =>
        stueck is < 1 or > Werkzeugregeln.MengeMax ? Antworten.Ungueltig(Was, "stueck", $"Eine ganze Zahl von 1 bis {Werkzeugregeln.Zahl(Werkzeugregeln.MengeMax)}.")
            : await AusgabeAsync(nummer, version, neueste == true, stueck, db, dienst, dienste, ct) is { } a ? Results.Ok(a) : Antworten.NichtGefunden(Was, version is { } v ? $"{nummer}/{v}" : nummer);

    private static async Task<IResult> Aenderungen(string nummer, WerkzeugeDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        if (await db.Werkzeuglisten.AsNoTracking().FirstOrDefaultAsync(l => l.Nummer == nummer, ct) is not { } liste)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        // Kopf und Versionen stehen unter eigenen Schlüsseln; gezeigt wird ein Verlauf.
        List<AenderungAusgabe> alle = [.. await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(WerkzeuglisteEintrag.Objektart, nummer, Von: liste.ErstelltAm), rechte, ct)];
        foreach (var v in await db.Listenversionen.AsNoTracking().Where(v => v.WerkzeuglisteId == liste.Id).OrderByDescending(v => v.Versionsnummer).Select(v => v.Versionsnummer).Take(20).ToListAsync(ct))
        {
            alle.AddRange(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(ListenversionEintrag.Objektart, $"{nummer}/{v}", Von: liste.ErstelltAm), rechte, ct));
        }
        return Results.Ok(alle.OrderByDescending(a => a.Zeit).Take(200));
    }

    private static async Task<IResult> Anlegen(Listeneingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, INummernkreise nummern, IServiceProvider dienste, CancellationToken ct)
    {
        var (fehler, werkzeuge) = await PruefenAsync(e, null, null, db, dienste, ct);
        if (!fehler.ContainsKey("programm") && await VergebenAsync(db, e, null, ct) is { } schon)
        {
            fehler["programm"] = Vergeben(schon);
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        string nummer;
        do
        {
            nummer = (await nummern.NaechsteAsync(Werkzeugregeln.Listenkreis, ct)).Text;
        }
        while (await db.Werkzeuglisten.AnyAsync(l => l.Nummer == nummer, ct));
        var liste = new WerkzeuglisteEintrag { Id = Guid.CreateVersion7(), Nummer = nummer, ErstelltVon = dienst.Benutzer, ErstelltAm = dienst.Jetzt, Version = 1 };
        Schluessel(liste, e);
        var version = Neu(liste, 1, dienst);
        Uebernehmen(db, version, e, werkzeuge);
        db.Werkzeuglisten.Add(liste);
        db.Listenversionen.Add(version);
        return await Antworten.SichernAsync(db, Was, "programm", "Zu dieser Maschine und diesem Programm gibt es schon eine Werkzeugliste.", ct)
            ?? Results.Created($"/api/werkzeuge/listen/{nummer}", await AusgabeAsync(nummer, 1, false, null, db, dienst, dienste, ct));
    }

    private static async Task<IResult> Aendern(string nummer, int version, Listeneingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var bisher = await db.Listenversionen.AsNoTracking().Include(v => v.Zeilen).FirstOrDefaultAsync(v => v.Nummer == nummer && v.Versionsnummer == version, ct);
        var kopf = await db.Werkzeuglisten.AsNoTracking().FirstOrDefaultAsync(l => l.Nummer == nummer, ct);
        if (bisher is null || kopf is null)
        {
            return Antworten.NichtGefunden(Was, $"{nummer}/{version}");
        }
        var (fehler, werkzeuge) = await PruefenAsync(e, bisher, kopf, db, dienste, ct);
        if (!fehler.ContainsKey("programm") && await VergebenAsync(db, e, nummer, ct) is { } schon)
        {
            fehler["programm"] = Vergeben(schon);
        }
        return await SchreibenAsync(nummer, version, e.Version, async (liste, v) =>
        {
            if (fehler.Count > 0)
            {
                return Antworten.Ungueltig(Was, fehler);
            }
            var neu = (liste.Arbeitsplatz, liste.Programm) != (e.Arbeitsplatz!.Trim(), e.Programm!.Trim());
            if (neu && await db.Listenversionen.AnyAsync(x => x.WerkzeuglisteId == liste.Id && x.Status == Listenstatus.Freigegeben, ct))
            {
                return Antworten.Ungueltig(Was, "programm", "Maschine und Programm stehen fest, seit eine Version freigegeben ist. Bitte eine neue Werkzeugliste anlegen.");
            }
            if (neu)
            {
                Schluessel(liste, e);
                Antworten.NaechsteVersion(db, liste, liste.Version);
            }
            v.GeaendertAm = dienst.Jetzt;
            Uebernehmen(db, v, e, werkzeuge);
            return null;
        }, db, ct) ?? Results.Ok(await AusgabeAsync(nummer, version, false, null, db, dienst, dienste, ct));
    }

    private static async Task<IResult> Freigeben(string nummer, int version, Standeingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, IServiceProvider dienste, CancellationToken ct) =>
        await SchreibenAsync(nummer, version, e.Version, async (liste, v) =>
        {
            if (v.Zeilen.Count == 0)
            {
                return Antworten.InVerwendung(Was, "Sie hat noch keine Zeile.", "ist leer");
            }
            var ids = v.Zeilen.Select(z => z.KomplettwerkzeugId).ToList();
            if (await db.Komplettwerkzeuge.Where(t => ids.Contains(t.Id) && t.Gesperrt).OrderBy(t => t.Nummer).Select(t => t.Nummer).ToListAsync(ct) is { Count: > 0 } gesperrt)
            {
                return Antworten.InVerwendung(Was, $"Gesperrt: {string.Join(", ", gesperrt)}. Bitte ersetzen oder die Sperre aufheben.", "nennt gesperrte Werkzeuge");
            }
            (v.Status, v.FreigegebenVon, v.FreigegebenAm, v.GeaendertAm) = (Listenstatus.Freigegeben, dienst.Benutzer, dienst.Jetzt, dienst.Jetzt);
            db.Veroeffentlichen(new WerkzeuglisteFreigegeben(nummer, version, liste.Arbeitsplatz, liste.Programm, v.Artikel, v.ArtikelIndex, v.Arbeitsgang));
            return null;
        }, db, ct) ?? Results.Ok(await AusgabeAsync(nummer, version, false, null, db, dienst, dienste, ct));

    /// <summary>Kopie der neuesten Version zum Weiterarbeiten; die freigegebene gilt bis zur nächsten Freigabe.</summary>
    private static async Task<IResult> NeueVersion(string nummer, WerkzeugeDbContext db, Werkzeugdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (await db.ListeSperrenAsync(nummer, ct) is not { } liste)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (liste.Gesperrt)
        {
            return Antworten.InVerwendung(Was, "Bitte zuerst die Sperre aufheben.", "ist gesperrt");
        }
        var letzte = await db.Listenversionen.AsNoTracking().Include(v => v.Zeilen).Where(v => v.WerkzeuglisteId == liste.Id).OrderByDescending(v => v.Versionsnummer).FirstAsync(ct);
        // Doppelt gedrückt: Die Version in Arbeit ist die gewünschte.
        if (letzte.Status == Listenstatus.Freigegeben)
        {
            var neu = Neu(liste, letzte.Versionsnummer + 1, dienst);
            (neu.Bezeichnung, neu.Artikel, neu.ArtikelIndex, neu.Arbeitsgang) = (letzte.Bezeichnung, letzte.Artikel, letzte.ArtikelIndex, letzte.Arbeitsgang);
            neu.Zeilen.AddRange(letzte.Zeilen.Select(z => new ListenzeileEintrag
            {
                Id = Guid.CreateVersion7(),
                ListenversionId = neu.Id,
                Zeile = z.Zeile,
                Platz = z.Platz,
                KomplettwerkzeugId = z.KomplettwerkzeugId,
                Komplettwerkzeug = z.Komplettwerkzeug,
                Betriebsmittel = z.Betriebsmittel,
                EingriffJeTeil = z.EingriffJeTeil,
                Bemerkung = z.Bemerkung,
            }));
            db.Listenversionen.Add(neu);
            if (await Antworten.SichernOderKonfliktAsync(db, Was, ct) is { } problem)
            {
                return problem;
            }
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(await AusgabeAsync(nummer, null, true, null, db, dienst, dienste, ct));
    }

    /// <summary>Verwirft die Version in Arbeit; war es die einzige, verschwindet die Liste.</summary>
    private static async Task<IResult> Loeschen(string nummer, int version, int stand, WerkzeugeDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var verwendung = version == 1 ? await VerwendungAsync(dienste, nummer, ct) : [];
        return await SchreibenAsync(nummer, version, stand, (liste, v) =>
        {
            if (version > 1)
            {
                db.Listenversionen.Remove(v);
                return Task.FromResult<IResult?>(null);
            }
            if (verwendung.Count > 0)
            {
                return Task.FromResult<IResult?>(InVerwendung(verwendung));
            }
            db.Listenversionen.Remove(v);
            db.Werkzeuglisten.Remove(liste);
            return Task.FromResult<IResult?>(null);
        }, db, ct, verwerfen: true) ?? Results.NoContent();
    }

    private static async Task<IResult> Sperren(string nummer, Sperreingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var verwendung = e.Gesperrt ? await VerwendungAsync(dienste, nummer, ct) : [];
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (await db.ListeSperrenAsync(nummer, ct) is not { } liste)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (liste.Version != e.Version)
        {
            return Antworten.Konflikt(Was, liste.Version);
        }
        if (verwendung.Count > 0)
        {
            return InVerwendung(verwendung);
        }
        liste.Gesperrt = e.Gesperrt;
        Antworten.NaechsteVersion(db, liste, e.Version);
        if (await Antworten.SichernAsync(db, Was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(await AusgabeAsync(nummer, null, false, null, db, dienst, dienste, ct));
    }

    /// <summary>Gesperrter Kopf, gesehener Stand, Version noch in Arbeit; dann ändern und sichern.</summary>
    private static async Task<IResult?> SchreibenAsync(string nummer, int version, int gesehen, Func<WerkzeuglisteEintrag, ListenversionEintrag, Task<IResult?>> tun, WerkzeugeDbContext db, CancellationToken ct, bool verwerfen = false)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var liste = await db.ListeSperrenAsync(nummer, ct);
        var v = liste is null ? null : await db.Listenversionen.Include(x => x.Zeilen).FirstOrDefaultAsync(x => x.WerkzeuglisteId == liste.Id && x.Versionsnummer == version, ct);
        if (v is null)
        {
            return Antworten.NichtGefunden(Was, $"{nummer}/{version}");
        }
        if (v.Version != gesehen)
        {
            return Antworten.Konflikt(Was, v.Version);
        }
        if (v.Status != Listenstatus.InArbeit)
        {
            return Antworten.InVerwendung(Was, $"Version {version} ist freigegeben und bleibt, wie sie ist. Bitte eine neue Version anlegen.", "ist freigegeben");
        }
        if (liste!.Gesperrt && !verwerfen)
        {
            return Antworten.InVerwendung(Was, "Bitte zuerst die Sperre aufheben.", "ist gesperrt");
        }
        if (await tun(liste, v) is { } abgelehnt)
        {
            return abgelehnt;
        }
        if (db.Entry(v).State != EntityState.Deleted)
        {
            Antworten.NaechsteVersion(db, v, gesehen);
        }
        if (await Antworten.SichernAsync(db, Was, "programm", "Zu dieser Maschine und diesem Programm gibt es schon eine Werkzeugliste.", ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return null;
    }

    private static ListenversionEintrag Neu(WerkzeuglisteEintrag liste, int nummer, Werkzeugdienst dienst) =>
        new() { Id = Guid.CreateVersion7(), WerkzeuglisteId = liste.Id, Nummer = liste.Nummer, Versionsnummer = nummer, ErstelltVon = dienst.Benutzer, ErstelltAm = dienst.Jetzt, GeaendertAm = dienst.Jetzt, Version = 1 };

    private static void Schluessel(WerkzeuglisteEintrag liste, Listeneingabe e) => (liste.Arbeitsplatz, liste.Programm, liste.Programmschluessel) = (e.Arbeitsplatz!.Trim(), e.Programm!.Trim(), Programmschluessel(e.Programm));

    internal static string Programmschluessel(string programm) => programm.Trim().ToUpperInvariant();

    private static string Vergeben(string nummer) => $"Zu dieser Maschine und diesem Programm gibt es schon {nummer}.";

    private static async Task<string?> VergebenAsync(WerkzeugeDbContext db, Listeneingabe e, string? eigene, CancellationToken ct)
    {
        var (platz, programm) = (Werkzeugregeln.Leer(e.Arbeitsplatz), Programmschluessel(e.Programm ?? ""));
        return await db.Werkzeuglisten.AsNoTracking().Where(l => l.Arbeitsplatz == platz && l.Programmschluessel == programm && l.Nummer != eigene).Select(l => l.Nummer).FirstOrDefaultAsync(ct);
    }

    private static async Task<IReadOnlyList<Werkzeuglistenverwendung>> VerwendungAsync(IServiceProvider dienste, string nummer, CancellationToken ct)
    {
        List<Werkzeuglistenverwendung> alle = [];
        foreach (var modul in dienste.GetServices<IWerkzeuglistenverwendung>())
        {
            alle.AddRange(await modul.OffeneAsync(nummer, ct));
        }
        return alle;
    }

    private static IResult InVerwendung(IReadOnlyList<Werkzeuglistenverwendung> verwendung) =>
        Antworten.InVerwendung(Was, $"{string.Join("; ", verwendung.Take(5).Select(v => v.Beleg))}{(verwendung.Count > 5 ? " und weitere" : "")}.");

    private static async Task<(Dictionary<string, string> Fehler, Dictionary<string, Guid> Werkzeuge)> PruefenAsync(Listeneingabe e, ListenversionEintrag? bisher, WerkzeuglisteEintrag? kopf, WerkzeugeDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var fehler = Stammpruefung.Pruefen(e);
        var zeilen = e.Zeilen ?? [];
        var nummern = zeilen.Select(z => Werkzeugregeln.Leer(z.Komplettwerkzeug)?.ToUpperInvariant()).ToList();
        var da = await db.Komplettwerkzeuge.AsNoTracking().Where(t => nummern.Contains(t.Nummer)).Select(t => new { t.Nummer, t.Id, t.Gesperrt }).ToDictionaryAsync(t => t.Nummer, ct);
        var mittel = zeilen.Select(z => Werkzeugregeln.Leer(z.Betriebsmittel)).ToList();
        var neueMittel = mittel.OfType<string>().Except(bisher?.Zeilen.Select(z => z.Betriebsmittel).OfType<string>() ?? []).ToList();
        var bekannt = neueMittel.Count > 0 && dienste.GetService<IBetriebsmittelAuskunft>() is { } b ? await b.LesenAsync(neueMittel, ct) : null;
        for (var i = 0; i < zeilen.Count; i++)
        {
            var feld = $"zeilen[{i}].werkzeug";
            if (fehler.ContainsKey(feld))
            {
                continue;
            }
            if (nummern[i] is { } n && (!da.TryGetValue(n, out var t) || (t.Gesperrt && bisher?.Zeilen.Exists(z => z.KomplettwerkzeugId == t.Id) != true)))
            {
                fehler[feld] = t is null ? $"Das Komplettwerkzeug {n} gibt es nicht." : $"{n} ist gesperrt.";
            }
            else if (mittel[i] is { } m && bekannt is not null && neueMittel.Contains(m) && !bekannt.ContainsKey(m))
            {
                fehler[feld] = $"Das Betriebsmittel {m} gibt es nicht.";
            }
        }
        if (Werkzeugregeln.Leer(e.Arbeitsplatz) is { } platz && platz != kopf?.Arbeitsplatz && !fehler.ContainsKey("arbeitsplatz") && dienste.GetService<IArbeitsplatzAuskunft>() is { } plaetze
            && !(await plaetze.LesenAsync([platz], ct)).ContainsKey(platz))
        {
            fehler["arbeitsplatz"] = $"Den Arbeitsplatz {platz} gibt es nicht.";
        }
        if (Werkzeugregeln.Leer(e.Artikel) is { } artikel && artikel != bisher?.Artikel && !fehler.ContainsKey("artikel") && dienste.GetService<IArtikelAuskunft>() is { } material && (await material.LesenAsync([artikel], ct)).Count == 0)
        {
            fehler["artikel"] = $"Den Artikel {artikel} gibt es nicht.";
        }
        return (fehler, da.ToDictionary(t => t.Key, t => t.Value.Id, StringComparer.Ordinal));
    }

    private static void Uebernehmen(WerkzeugeDbContext db, ListenversionEintrag v, Listeneingabe e, Dictionary<string, Guid> werkzeuge)
    {
        (v.Bezeichnung, v.Artikel, v.ArtikelIndex, v.Arbeitsgang) = (Werkzeugregeln.Leer(e.Bezeichnung), Werkzeugregeln.Leer(e.Artikel), Werkzeugregeln.Leer(e.Index), Werkzeugregeln.Leer(e.Arbeitsgang));
        var zeilen = e.Zeilen ?? [];
        v.Zeilen.RemoveAll(z => z.Zeile > zeilen.Count);
        foreach (var (z, i) in zeilen.Select((z, i) => (z, i + 1)))
        {
            var satz = v.Zeilen.Find(x => x.Zeile == i) ?? KomplettwerkzeugEndpunkte.Neu(db, v, v.Zeilen, new ListenzeileEintrag { Id = Guid.CreateVersion7(), ListenversionId = v.Id, Zeile = i });
            var werkzeug = Werkzeugregeln.Leer(z.Komplettwerkzeug)?.ToUpperInvariant();
            (satz.Platz, satz.Komplettwerkzeug, satz.KomplettwerkzeugId) = (Werkzeugregeln.Leer(z.Platz), werkzeug, werkzeug is null ? null : werkzeuge[werkzeug]);
            (satz.Betriebsmittel, satz.EingriffJeTeil, satz.Bemerkung) = (Werkzeugregeln.Leer(z.Betriebsmittel), werkzeug is null ? null : z.EingriffJeTeil, Werkzeugregeln.Leer(z.Bemerkung));
        }
    }

    private static async Task<Listenausgabe?> AusgabeAsync(string nummer, int? version, bool neueste, int? stueck, WerkzeugeDbContext db, Werkzeugdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Werkzeuglisten.AsNoTracking().FirstOrDefaultAsync(l => l.Nummer == nummer, ct) is not { } liste)
        {
            return null;
        }
        var versionen = await db.Listenversionen.AsNoTracking().Where(v => v.WerkzeuglisteId == liste.Id).OrderByDescending(v => v.Versionsnummer)
            .Select(v => new Versionsverweis(v.Versionsnummer, v.Status, v.FreigegebenVon, v.FreigegebenAm)).ToListAsync(ct);
        var gewaehlt = version ?? (neueste ? null : versionen.Find(v => v.Status == Listenstatus.Freigegeben)?.Versionsnummer) ?? versionen[0].Versionsnummer;
        if (await db.Listenversionen.AsNoTracking().Include(v => v.Zeilen).FirstOrDefaultAsync(v => v.WerkzeuglisteId == liste.Id && v.Versionsnummer == gewaehlt, ct) is not { } v)
        {
            return null;
        }
        var ids = v.Zeilen.Select(z => z.KomplettwerkzeugId).ToList();
        var typen = await db.Komplettwerkzeuge.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        var klassen = (await dienst.KlassenAsync(ct)).ToDictionary(k => k.Schluessel, StringComparer.Ordinal);
        var mittel = v.Zeilen.Select(z => z.Betriebsmittel).OfType<string>().ToList();
        var bekannt = mittel.Count > 0 && dienste.GetService<IBetriebsmittelAuskunft>() is { } b ? await b.LesenAsync(mittel, ct) : null;
        var platz = dienste.GetService<IArbeitsplatzAuskunft>() is { } a ? (await a.LesenAsync([liste.Arbeitsplatz], ct)).GetValueOrDefault(liste.Arbeitsplatz)?.Bezeichnung : null;
        return new(nummer, liste.Version, liste.Arbeitsplatz, platz, liste.Programm, liste.Gesperrt, v.Versionsnummer, v.Version, v.Status, v.Bezeichnung, v.Artikel, v.ArtikelIndex, v.Arbeitsgang, v.FreigegebenVon, v.FreigegebenAm,
            versionen.Exists(x => x.Status == Listenstatus.Freigegeben), [.. v.Zeilen.OrderBy(z => z.Zeile).Select(Zeile)], versionen, await VerwendungAsync(dienste, nummer, ct));

        Listenzeile Zeile(ListenzeileEintrag z)
        {
            if (z.KomplettwerkzeugId is not { } id)
            {
                return new(z.Zeile, z.Platz, null, z.Betriebsmittel, bekannt?.GetValueOrDefault(z.Betriebsmittel!)?.Bezeichnung, null, null, null, z.Bemerkung, false, null, null);
            }
            var t = typen[id];
            var klasse = klassen.GetValueOrDefault(t.Klasse);
            var standgroesse = t.Standgroesse ?? klasse?.Standgroesse;
            var bedarf = z.EingriffJeTeil * stueck;
            return new(z.Zeile, z.Platz, t.Nummer, null, t.Bezeichnung, z.EingriffJeTeil, klasse?.Standgroessenart, standgroesse, z.Bemerkung, t.Gesperrt, bedarf, bedarf is not null && standgroesse is not null ? Werkzeugregeln.Anzahl(bedarf, standgroesse) : null);
        }
    }
}
