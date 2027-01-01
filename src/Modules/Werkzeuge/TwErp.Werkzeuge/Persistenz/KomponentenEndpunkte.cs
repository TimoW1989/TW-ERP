using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Komponenten unter <c>/api/werkzeuge/komponenten</c>: Stamm, Buchungen, Einlesen, Fachetikett.</summary>
internal static class KomponentenEndpunkte
{
    private const string Was = Werkzeugdienst.Was;
    private const int EtikettenMax = 100;

    private static readonly Listensortierung<BuchungEintrag> Verlaufsortierung = new Listensortierung<BuchungEintrag>("-zeit", b => b.Id).Mit("zeit", b => b.Zeit);

    public static void MapKomponenten(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/komponenten");
        g.MapGet("", Komponentenliste.Suchen).Seitenweise<Komponentenzeile>(Komponentenliste.Sortierung).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapPost("", Anlegen).Berechtigung(WerkzeugeBerechtigungen.StammAendern).PrueftSelbst(WerkzeugeBerechtigungen.BestandBuchen);
        g.MapPost("/einlesen", Einlesen.Vorschau).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
        g.MapPost("/uebernehmen", Einlesen.Uebernehmen).Berechtigung(WerkzeugeBerechtigungen.StammAendern).PrueftSelbst(WerkzeugeBerechtigungen.BestandBuchen);
        g.MapGet("/etiketten.pdf", Etiketten).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapGet("/{nummer}", Lesen).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapPut("/{nummer}", Aendern).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
        g.MapDelete("/{nummer}", Loeschen).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
        g.MapGet("/{nummer}/buchungen", Verlauf).Seitenweise<Buchungszeile>(Verlaufsortierung).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapPost("/{nummer}/buchungen", Buchen).Berechtigung(WerkzeugeBerechtigungen.BestandBuchen).PrueftSelbst(WerkzeugeBerechtigungen.BestandKorrigieren);
        g.MapPost("/{nummer}/buchungen/{id:guid}/zuruecknehmen", Zuruecknehmen).Berechtigung(WerkzeugeBerechtigungen.BestandBuchen).PrueftSelbst(WerkzeugeBerechtigungen.BestandKorrigieren);
        g.MapGet("/{nummer}/aenderungen", Aenderungen).Berechtigung(WerkzeugeBerechtigungen.Sehen);
    }

    private static async Task<IResult> Lesen(string nummer, WerkzeugeDbContext db, Werkzeugdienst dienst, CancellationToken ct) =>
        await db.Komponenten.AsNoTracking().Include(k => k.Merkmale).FirstOrDefaultAsync(k => k.Nummer == nummer, ct) is { } k ? Results.Ok(await dienst.AusgabeAsync(k, ct)) : Antworten.NichtGefunden(Was, nummer);

    private static async Task<IResult> Aenderungen(string nummer, WerkzeugeDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Komponenten.AsNoTracking().Where(x => x.Nummer == nummer).Select(x => (DateTimeOffset?)x.ErstelltAm).FirstOrDefaultAsync(ct) is { } seit
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(KomponenteEintrag.Objektart, nummer, Von: seit), rechte, ct)) : Antworten.NichtGefunden(Was, nummer);

    // ---- Stamm ----

    private static async Task<IResult> Anlegen(Komponenteneingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, INummernkreise nummern, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (e.Bestand > 0 && !await rechte.HatAsync(WerkzeugeBerechtigungen.BestandBuchen, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, WerkzeugeBerechtigungen.BestandBuchen);
        }
        var klassen = await dienst.KlassenAsync(ct);
        var fehler = Stammpruefung.Pruefen(e, null, klassen);
        var (lieferant, lieferantFehler) = await LieferantAsync(db, e, null, ct);
        if (lieferantFehler is not null)
        {
            fehler["lieferant"] = lieferantFehler;
        }
        if (await DoppeltAsync(db, e, null, ct) is { } doppelt)
        {
            fehler["bestellnummer"] = $"Diese Bestellnummer gibt es schon als {doppelt}.";
        }
        if (e is { Bestand: > 0, LagerortId: { } ort } && await db.Lagerorte.AsNoTracking().Where(l => l.Id == ort).Select(l => (bool?)l.Gesperrt).FirstOrDefaultAsync(ct) != false)
        {
            fehler["lagerort"] = "Diesen Platz gibt es nicht oder er ist gesperrt.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var k = Neu(dienst, await NummerAsync(db, nummern, ct));
        Uebernehmen(k, e, lieferant, await rechte.HatAsync(WerkzeugeFeldrechte.PreisSehen, ct), klassen);
        db.Komponenten.Add(k);
        if (e is { Bestand: > 0 and var menge, LagerortId: { } lagerort })
        {
            dienst.Anfangsbestand(k, lagerort, menge);
        }
        dienst.MeldebestandMelden(k, 0);
        try
        {
            return await Antworten.SichernAsync(db, Was, ct) ?? Results.Created($"/api/werkzeuge/komponenten/{k.Nummer}", await dienst.AusgabeAsync(k, ct));
        }
        catch (DbUpdateException ex) when (Bestellnummerdoppelt(ex))
        {
            return await DoppeltAntwortAsync(db, e, null, ct);
        }
    }

    private static async Task<IResult> Aendern(string nummer, Komponenteneingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, IBerechtigungen rechte, CancellationToken ct)
    {
        var bisher = await db.Komponenten.AsNoTracking().Include(k => k.Merkmale).FirstOrDefaultAsync(k => k.Nummer == nummer, ct);
        if (bisher is null)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (bisher.Version != e.Version)
        {
            return Antworten.Konflikt(Was, bisher.Version);
        }
        var klassen = await dienst.KlassenAsync(ct);
        var fehler = Stammpruefung.Pruefen(e with { Bestand = null }, bisher, klassen);
        var (lieferant, lieferantFehler) = await LieferantAsync(db, e, new(bisher.Lieferant, bisher.Partner), ct);
        if (lieferantFehler is not null)
        {
            fehler["lieferant"] = lieferantFehler;
        }
        if (await DoppeltAsync(db, e, nummer, ct) is { } doppelt)
        {
            fehler["bestellnummer"] = $"Diese Bestellnummer gibt es schon als {doppelt}.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var preis = await rechte.HatAsync(WerkzeugeFeldrechte.PreisSehen, ct);
        try
        {
            var (problem, k) = await dienst.SchreibenAsync(nummer, e.Version, k =>
            {
                Uebernehmen(k, e, lieferant, preis, klassen);
                foreach (var m in k.Merkmale.Where(m => db.Entry(m).State == EntityState.Detached))
                {
                    db.Add(m);
                }
                return null;
            }, ct);
            return problem ?? Results.Ok(await dienst.AusgabeAsync(k!, ct));
        }
        catch (DbUpdateException ex) when (Bestellnummerdoppelt(ex))
        {
            return await DoppeltAntwortAsync(db, e, nummer, ct);
        }
    }

    /// <summary>Nur was nie gebucht und nirgends verbaut ist; alles andere lässt sich sperren.</summary>
    private static async Task<IResult> Loeschen(string nummer, int version, WerkzeugeDbContext db, CancellationToken ct)
    {
        if (await db.Komponenten.FirstOrDefaultAsync(k => k.Nummer == nummer, ct) is not { } k)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (k.Version != version)
        {
            return Antworten.Konflikt(Was, k.Version);
        }
        if (await db.Komplettwerkzeuge.AsNoTracking().Where(t => t.Stueckliste.Any(z => z.KomponenteId == k.Id)).OrderBy(t => t.Nummer).Select(t => t.Nummer).Take(5).ToListAsync(ct) is { Count: > 0 } typen)
        {
            return Antworten.InVerwendung(Was, $"Sie steckt in {string.Join(", ", typen)}. Bitte sperren statt löschen.");
        }
        if (await db.Buchungen.AsNoTracking().AnyAsync(b => b.KomponenteId == k.Id, ct))
        {
            return Antworten.InVerwendung(Was, "Sie hat schon Buchungen. Bitte sperren statt löschen.");
        }
        if (await db.Exemplare.AsNoTracking().Where(e => e.Teile.Any(t => t.KomponenteId == k.Id)).Select(e => e.Kennzeichen).FirstOrDefaultAsync(ct) is { } halter)
        {
            return Antworten.InVerwendung(Was, $"Sie steckt im Halter {halter}. Bitte sperren statt löschen.");
        }
        db.Komponenten.Remove(k);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.NoContent();
    }

    internal static KomponenteEintrag Neu(Werkzeugdienst dienst, string nummer) => new() { Id = Guid.CreateVersion7(), Nummer = nummer, ErstelltVon = dienst.Benutzer, ErstelltAm = dienst.Jetzt, GeaendertAm = dienst.Jetzt, Version = 1 };

    /// <summary>Der Kreis kann hinter dem Bestand liegen, z. B. nach dem Einspielen einer Sicherung.</summary>
    internal static async Task<string> NummerAsync(WerkzeugeDbContext db, INummernkreise nummern, CancellationToken ct)
    {
        while (true)
        {
            var nummer = (await nummern.NaechsteAsync(Werkzeugregeln.Komponentenkreis, ct)).Text;
            if (!await db.Komponenten.AnyAsync(k => k.Nummer == nummer, ct))
            {
                return nummer;
            }
        }
    }

    internal static async Task<(Partnerangabe Angabe, string? Fehler)> LieferantAsync(WerkzeugeDbContext db, Komponenteneingabe e, Partnerangabe? bisher, CancellationToken ct) =>
        await Partnerangabe.PruefenAsync(db.Partnerverzeichnis, new(e.Lieferant, e.Partner), bisher, Partnerbezugsart.Lieferant, ct);

    /// <summary>Dasselbe Teil zweimal angelegt hieße: zwei halbe Bestände und eine falsche Nachbestellung.</summary>
    private static async Task<string?> DoppeltAsync(WerkzeugeDbContext db, Komponenteneingabe e, string? eigene, CancellationToken ct)
    {
        if (Werkzeugregeln.Leer(e.Bestellnummer) is not { } nummer)
        {
            return null;
        }
        var kennung = $"{nummer}\n{Werkzeugregeln.Leer(e.Hersteller)}".ToLowerInvariant();
        return await db.Komponenten.AsNoTracking().Where(k => k.Bestellkennung == kennung && k.Nummer != eigene).Select(k => k.Nummer).FirstOrDefaultAsync(ct);
    }

    /// <summary>Hat jemand dasselbe Teil im selben Augenblick angelegt? Dann die Meldung der Vorprüfung statt eines Fehlers.</summary>
    internal static bool Bestellnummerdoppelt(DbUpdateException ex) => Antworten.DoppelterSchluessel(ex) == WerkzeugeDbContext.Bestellindex;

    private static async Task<IResult> DoppeltAntwortAsync(WerkzeugeDbContext db, Komponenteneingabe e, string? eigene, CancellationToken ct) =>
        Antworten.Ungueltig(Was, "bestellnummer", $"Diese Bestellnummer gibt es schon{(await DoppeltAsync(db, e, eigene, ct) is { } nummer ? $" als {nummer}" : "")}.");

    internal static void Uebernehmen(KomponenteEintrag k, Komponenteneingabe e, Partnerangabe lieferant, bool einkauf, IReadOnlyList<Werkzeugklasse> klassen)
    {
        (k.Bezeichnung, k.Klasse) = (e.Bezeichnung!.Trim(), e.Klasse!.Trim());
        (k.Schneidstoff, k.Schneiden) = (Werkzeugregeln.Leer(e.Schneidstoff), e.Schneiden);
        (k.Hersteller, k.Bestellnummer) = (Werkzeugregeln.Leer(e.Hersteller), Werkzeugregeln.Leer(e.Bestellnummer));
        // Wer den Einkauf nicht sieht, ändert ihn auch nicht.
        if (einkauf)
        {
            (k.Lieferant, k.Partner, k.PreisEuro) = (lieferant.Text, lieferant.Partner, e.PreisEuro);
        }
        (k.Packung, k.Standgroesse, k.StandgroesseNachSchliff, k.HoechsteNachschliffe) = (e.Packung ?? 1, e.Standgroesse, e.StandgroesseNachSchliff, e.HoechsteNachschliffe);
        (k.Meldebestand, k.Hoechstbestand, k.Bestellmenge, k.LieferzeitTage) = (e.Meldebestand, e.Hoechstbestand, e.Bestellmenge, e.LieferzeitTage);
        (k.Bemerkung, k.Gesperrt) = (Werkzeugregeln.Leer(e.Bemerkung), e.Gesperrt);
        var werte = (e.Merkmale ?? []).Where(m => m.Zahl is not null || Werkzeugregeln.Leer(m.Text) is not null).ToDictionary(m => m.Kuerzel, StringComparer.Ordinal);
        k.Merkmale.RemoveAll(m => !werte.ContainsKey(m.Kuerzel));
        foreach (var w in werte.Values)
        {
            if (k.Merkmale.Find(m => m.Kuerzel == w.Kuerzel) is not { } m)
            {
                k.Merkmale.Add(m = new() { Id = Guid.CreateVersion7(), KomponenteId = k.Id, Kuerzel = w.Kuerzel });
            }
            (m.Zahl, m.Text) = (w.Zahl, w.Zahl is null ? Werkzeugregeln.Leer(w.Text) : null);
        }
        k.Kurztext = Werkzeugregeln.Leer(Werkzeugregeln.Kurztext(k.Merkmale.Select(m => (m.Kuerzel, m.Zahl, m.Text)), klassen.FirstOrDefault(x => x.Schluessel == k.Klasse)?.Merkmale ?? []));
        k.Kurztext = k.Kurztext?[..Math.Min(1000, k.Kurztext.Length)];
    }

    // ---- Buchen ----

    private static async Task<IResult> Buchen(string nummer, Buchungseingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct) =>
        e.Art == Buchungsart.Korrektur && !await rechte.HatAsync(WerkzeugeBerechtigungen.BestandKorrigieren, ct) ? Endpunktschutz.KeineBerechtigung(dienste, WerkzeugeBerechtigungen.BestandKorrigieren)
            : await dienst.BuchenAsync(nummer, e, ct) ?? await Lesen(nummer, db, dienst, ct);

    private static async Task<IResult> Zuruecknehmen(string nummer, Guid id, Ruecknahme e, WerkzeugeDbContext db, Werkzeugdienst dienst, CancellationToken ct) =>
        await dienst.ZuruecknehmenAsync(nummer, id, e.Schluessel, ct) ?? await Lesen(nummer, db, dienst, ct);

    private static async Task<IResult> Verlauf(string nummer, [AsParameters] Listenanfrage anfrage, WerkzeugeDbContext db, Werkzeugdienst dienst, IBerechtigungen rechte, CancellationToken ct)
    {
        if (await db.Komponenten.AsNoTracking().Where(k => k.Nummer == nummer).Select(k => (Guid?)k.Id).FirstOrDefaultAsync(ct) is not { } id)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        var alle = db.Buchungen.AsNoTracking().Where(b => b.KomponenteId == id);
        var seite = await alle.SeiteAsync(alle, anfrage, Verlaufsortierung, q => q, ct);
        var ids = seite.Zeilen.Select(b => b.Id).ToList();
        var zurueck = (await db.Buchungen.AsNoTracking().Where(b => b.StornoZuId != null && ids.Contains(b.StornoZuId.Value)).Select(b => b.StornoZuId!.Value).ToListAsync(ct)).ToHashSet();
        var gezaehlt = await dienst.GezaehltAsync(seite.Zeilen, ct);
        var orte = await dienst.OrteAsync(seite.Zeilen.SelectMany(b => new[] { b.VonLagerortId, b.NachLagerortId }).OfType<Guid>(), ct);
        var bezuege = await dienst.BezuegeAsync(seite.Zeilen.Select(b => Werkzeugdienst.Bezug(b.BezugModul, b.BezugObjektart, b.BezugSchluessel)), ct);
        var buchen = await rechte.HatAsync(WerkzeugeBerechtigungen.BestandBuchen, ct);
        var korrigieren = await rechte.HatAsync(WerkzeugeBerechtigungen.BestandKorrigieren, ct);
        return Results.Ok(new Listenseite<Buchungszeile>([.. seite.Zeilen.Select(b => new Buchungszeile(b.Id, b.Art, Buchungsregeln.Text(b.Art), b.Menge, b.VonLagerortId is { } v ? orte.GetValueOrDefault(v) : null, b.VonZustand, b.NachLagerortId is { } n ? orte.GetValueOrDefault(n) : null,
            b.NachZustand, b.Bemerkung, b.Zeit, korrigieren || b.Von == dienst.Benutzer ? b.Von : null, zurueck.Contains(b.Id), b.StornoZuId is not null, buchen && b.ExemplarbewegungId is null && b.StornoZuId is null && !zurueck.Contains(b.Id) && !gezaehlt.Contains(b.Id) && (korrigieren || dienst.Selbst(b)),
            Werkzeugdienst.Bezug(b.BezugModul, b.BezugObjektart, b.BezugSchluessel) is { } bezug ? bezuege.GetValueOrDefault(bezug) : null))],
            seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse));
    }

    // ---- Etikett ----

    /// <param name="lagerort">Für welches Fach; ohne Angabe je Komponente der Platz mit den neuen Stücken.</param>
    private static async Task<IResult> Etiketten(string[]? nummern, Guid? lagerort, WerkzeugeDbContext db, Werkzeugdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IEtikettdruck>() is not { } druck)
        {
            return Results.Problem(title: "Kein Druck eingerichtet", detail: "Das Modul Belegdruck fehlt.", statusCode: StatusCodes.Status409Conflict);
        }
        var komponenten = nummern is { Length: > 0 and <= EtikettenMax } ? await db.Komponenten.AsNoTracking().Where(k => nummern.Contains(k.Nummer)).OrderBy(k => k.Nummer).ToListAsync(ct) : [];
        if (komponenten.Count == 0)
        {
            return Results.Problem(title: "Kein Etikett", detail: $"Bitte 1 bis {EtikettenMax} vorhandene Komponenten auswählen.", statusCode: StatusCodes.Status404NotFound);
        }
        var bestand = await dienst.BestandAsync([.. komponenten.Select(k => k.Id)], ct);
        var fach = lagerort is { } l ? (await dienst.OrteAsync([l], ct)).GetValueOrDefault(l) : null;
        var datei = await druck.FachetikettenAsync([.. komponenten.Select(k => new Fachetikett(k.Nummer, new Scancode(Scancode.Werkzeugkomponente, k.Nummer).Text, k.Bezeichnung, k.Kurztext, k.Bestellnummer, fach ?? bestand[k.Id].FirstOrDefault()?.Lagerort))], ct);
        return new Etikettantwort(datei.Pdf, datei.Dateiname);
    }
}

/// <summary>PDF im Browser, ohne Zwischenspeicher und ohne Rechte des eigenen Ursprungs.</summary>
internal sealed class Etikettantwort(byte[] pdf, string dateiname) : IResult
{
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var antwort = httpContext.Response;
        antwort.ContentType = "application/pdf";
        antwort.ContentLength = pdf.Length;
        antwort.Headers.ContentDisposition = $"inline; filename=\"{dateiname}\"";
        antwort.Headers.XContentTypeOptions = "nosniff";
        antwort.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox; frame-ancestors 'self'";
        antwort.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        antwort.Headers["Referrer-Policy"] = "no-referrer";
        antwort.Headers.CacheControl = "no-store";
        await antwort.Body.WriteAsync(pdf, httpContext.RequestAborted);
    }
}
