using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Ressourcen.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Gekennzeichnete Halter unter <c>/api/werkzeuge/exemplare</c> (WZ31) und Magazine unter <c>/api/werkzeuge/magazine</c> (WZ27).</summary>
internal static class HalterEndpunkte
{
    private const string Magazin = "Magazin";
    private const int EtikettenMax = 100;

    private static readonly Listensortierung<ExemplarEintrag> Sortierung = new Listensortierung<ExemplarEintrag>("kennzeichen", h => h.Id)
        .Mit("kennzeichen", h => h.Kennzeichen)
        .Mit("komplettwerkzeug", h => h.Komplettwerkzeug, h => h.Komplettwerkzeug == null, q => q.ThenBy(h => h.Kennzeichen))
        .Mit("rest", h => h.Rest, h => h.Rest == null, q => q.ThenBy(h => h.Kennzeichen));

    public static void MapHalter(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/exemplare");
        g.MapGet("", Suchen).Seitenweise<Halterzeile>(Sortierung).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapPost("", Montieren).Berechtigung(WerkzeugeBerechtigungen.RuestenBuchen);
        g.MapGet("/etiketten.pdf", Etiketten).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapGet("/{kennzeichen}", Lesen).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        g.MapPost("/{kennzeichen}/messen", (string kennzeichen, Messeingabe e, Halterdienst halter, CancellationToken ct) => Antwort(halter, halter.MessenAsync(kennzeichen, e, ct), ct)).Berechtigung(WerkzeugeBerechtigungen.RuestenBuchen);
        g.MapPost("/{kennzeichen}/laden", (string kennzeichen, Ladeeingabe e, Halterdienst halter, CancellationToken ct) => Antwort(halter, halter.LadenAsync(kennzeichen, e, ct), ct)).Berechtigung(WerkzeugeBerechtigungen.RuestenBuchen);
        g.MapPost("/{kennzeichen}/eingetragen", (string kennzeichen, Bestaetigung e, Halterdienst halter, CancellationToken ct) => Antwort(halter, halter.EintragenAsync(kennzeichen, e, ct), ct)).Berechtigung(WerkzeugeBerechtigungen.RuestenBuchen);
        g.MapPost("/{kennzeichen}/entladen", (string kennzeichen, Entladeeingabe e, Halterdienst halter, CancellationToken ct) => Antwort(halter, halter.EntladenAsync(kennzeichen, e, ct), ct)).Berechtigung(WerkzeugeBerechtigungen.RuestenBuchen);
        g.MapPost("/{kennzeichen}/melden", (string kennzeichen, Meldeeingabe e, Halterdienst halter, CancellationToken ct) => Antwort(halter, halter.MeldenAsync(kennzeichen, e, ct), ct)).Berechtigung(WerkzeugeBerechtigungen.RuestenBuchen);
        g.MapPost("/{kennzeichen}/zuruecknehmen", (string kennzeichen, Halterruecknahme e, Halterdienst halter, CancellationToken ct) => Antwort(halter, halter.ZuruecknehmenAsync(kennzeichen, e, ct), ct))
            .Berechtigung(WerkzeugeBerechtigungen.RuestenBuchen).PrueftSelbst(WerkzeugeBerechtigungen.BestandKorrigieren);
        g.MapPut("/{kennzeichen}/fest", Fest).Berechtigung(WerkzeugeBerechtigungen.RuestenBuchen);

        api.MapGet("/magazine", Magazine).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        api.MapGet("/magazine/{arbeitsplatz}", MagazinLesen).Berechtigung(WerkzeugeBerechtigungen.Sehen);
        api.MapPut("/magazine/{arbeitsplatz}", MagazinPflegen).Berechtigung(WerkzeugeBerechtigungen.StammAendern);
    }

    /// <summary>Nach jeder Bewegung der neue Stand, damit die Scanseite nicht noch einmal fragt.</summary>
    private static async Task<IResult> Antwort(Halterdienst halter, Task<(IResult? Problem, string Kennzeichen)> bewegung, CancellationToken ct)
    {
        var (problem, kennzeichen) = await bewegung;
        return problem ?? await Lesen(kennzeichen, halter, ct);
    }

    private static Task<IResult> Montieren(Montageeingabe e, Halterdienst halter, CancellationToken ct) => Antwort(halter, halter.MontierenAsync(e, ct), ct);

    private static async Task<IResult> Lesen(string kennzeichen, Halterdienst halter, CancellationToken ct) =>
        await halter.AusgabeAsync(kennzeichen, ct) is { } h ? Results.Ok(h) : Antworten.NichtGefunden(Halterdienst.Was, kennzeichen);

    private static async Task<IResult> Fest(string kennzeichen, Festeingabe e, Halterdienst halter, CancellationToken ct) => await halter.FestAsync(kennzeichen, e.Fest, ct) ?? await Lesen(kennzeichen, halter, ct);

    /// <param name="zustand">Ohne Angabe alle außer leeren Haltern.</param>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Exemplarzustand? zustand, string? komplettwerkzeug, string? arbeitsplatz, WerkzeugeDbContext db, Halterdienst halter, CancellationToken ct)
    {
        var alle = db.Exemplare.AsNoTracking();
        var nummern = anfrage.NurNummern;
        var auswahl = nummern.Count > 0 ? alle.Where(h => nummern.Contains(h.Kennzeichen)) : zustand is { } z ? alle.Where(h => h.Zustand == z) : alle.Where(h => h.Zustand != Exemplarzustand.Zerlegt);
        var abfrage = string.IsNullOrWhiteSpace(komplettwerkzeug) ? auswahl : auswahl.Where(h => h.Komplettwerkzeug == komplettwerkzeug);
        abfrage = Gesucht(string.IsNullOrWhiteSpace(arbeitsplatz) ? abfrage : abfrage.Where(h => h.Arbeitsplatz == arbeitsplatz), anfrage.Suche);
        var seite = await abfrage.SeiteAsync(auswahl, anfrage, Sortierung, q => q, ct);
        return Results.Ok(new Listenseite<Halterzeile>(await halter.ZeilenAsync(seite.Zeilen, ct), seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse));
    }

    /// <summary>Jedes Wort steht im Kennzeichen oder in der Nummer des Komplettwerkzeugs.</summary>
    internal static IQueryable<ExemplarEintrag> Gesucht(IQueryable<ExemplarEintrag> abfrage, string? suche) =>
        Suchtext.Woerter(suche).Aggregate(abfrage, (q, wort) => q.Where(Suchfilter.MitNummern<ExemplarEintrag>(wort, h => h.Suche)));

    /// <summary>Anhänger mit Kennzeichen, Komplettwerkzeug und Maßen; der Code gilt dem Halter und bleibt gültig, wenn der Inhalt wechselt.</summary>
    private static async Task<IResult> Etiketten(string[]? nummern, WerkzeugeDbContext db, Halterdienst halter, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IEtikettdruck>() is not { } druck)
        {
            return Results.Problem(title: "Kein Druck eingerichtet", detail: "Das Modul Belegdruck fehlt.", statusCode: StatusCodes.Status409Conflict);
        }
        var gewaehlt = nummern is { Length: > 0 and <= EtikettenMax } ? await db.Exemplare.AsNoTracking().Where(h => nummern.Contains(h.Kennzeichen)).OrderBy(h => h.Kennzeichen).ToListAsync(ct) : [];
        if (gewaehlt.Count == 0)
        {
            return Results.Problem(title: "Kein Etikett", detail: $"Bitte 1 bis {EtikettenMax} vorhandene Halter auswählen.", statusCode: StatusCodes.Status404NotFound);
        }
        var datei = await druck.FachetikettenAsync([.. (await halter.ZeilenAsync(gewaehlt, ct)).Select(h => new Fachetikett(h.Kennzeichen, new Scancode(Scancode.Werkzeughalter, h.Kennzeichen).Text, h.Komplettwerkzeug is null ? "Werkzeughalter" : $"{h.Komplettwerkzeug} {h.Bezeichnung}", Masse(h), null, null))], ct);
        return new Etikettantwort(datei.Pdf, datei.Dateiname);
    }

    private static string? Masse(Halterzeile h)
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        return Werkzeugregeln.Leer(string.Join(", ", new[] { h.LaengeMm is { } l ? string.Create(de, $"L {l:0.000} mm") : null, h.RadiusMm is { } r ? string.Create(de, $"R {r:0.000} mm") : null }.OfType<string>()));
    }

    // ---- Magazin ----

    private static async Task<IResult> Magazine(WerkzeugeDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var magazine = await db.Magazine.AsNoTracking().OrderBy(m => m.Arbeitsplatz).ToListAsync(ct);
        var belegt = await db.Exemplare.AsNoTracking().Where(h => h.Platz != null).GroupBy(h => h.Arbeitsplatz!).Select(g => new { g.Key, Alle = g.Count(), Verschlissen = g.Count(h => h.Zustand == Exemplarzustand.Verschlissen) }).ToDictionaryAsync(g => g.Key, ct);
        var namen = await NamenAsync(dienste, [.. magazine.Select(m => m.Arbeitsplatz)], ct);
        return Results.Ok(magazine.Select(m => new Magazinzeile(m.Arbeitsplatz, namen.GetValueOrDefault(m.Arbeitsplatz), m.Plaetze, belegt.GetValueOrDefault(m.Arbeitsplatz)?.Alle ?? 0, belegt.GetValueOrDefault(m.Arbeitsplatz)?.Verschlissen ?? 0)));
    }

    internal static async Task<IReadOnlyDictionary<string, string>> NamenAsync(IServiceProvider dienste, IReadOnlyCollection<string> arbeitsplaetze, CancellationToken ct) =>
        arbeitsplaetze.Count > 0 && dienste.GetService<IArbeitsplatzAuskunft>() is { } a ? (await a.LesenAsync(arbeitsplaetze, ct)).ToDictionary(p => p.Key, p => p.Value.Bezeichnung, StringComparer.Ordinal) : new Dictionary<string, string>();

    private static async Task<IResult> MagazinLesen(string arbeitsplatz, WerkzeugeDbContext db, Halterdienst halter, IServiceProvider dienste, CancellationToken ct)
    {
        var name = (await NamenAsync(dienste, [arbeitsplatz], ct)).GetValueOrDefault(arbeitsplatz);
        var m = await db.Magazine.AsNoTracking().FirstOrDefaultAsync(x => x.Arbeitsplatz == arbeitsplatz, ct);
        if (m is null && name is null)
        {
            return Antworten.NichtGefunden("Arbeitsplatz", arbeitsplatz);
        }
        var belegt = await db.Exemplare.AsNoTracking().Where(h => h.Arbeitsplatz == arbeitsplatz).OrderBy(h => h.Platz).ToListAsync(ct);
        return Results.Ok(new Magazinausgabe(arbeitsplatz, name, m?.Version ?? 0, m?.Plaetze, await halter.ZeilenAsync(belegt, ct)));
    }

    /// <summary>Legt das Magazin an oder ändert die Platzzahl; 0 entfernt ein leeres wieder.</summary>
    private static async Task<IResult> MagazinPflegen(string arbeitsplatz, Magazineingabe e, WerkzeugeDbContext db, Halterdienst halter, IServiceProvider dienste, CancellationToken ct)
    {
        if (e.Plaetze is not (>= 0 and <= Halterregeln.MagazinMax))
        {
            return Antworten.Ungueltig(Magazin, "plaetze", $"Eine ganze Zahl von 1 bis {Halterregeln.MagazinMax}; 0 entfernt das Magazin.");
        }
        var bekannt = arbeitsplatz.Length <= 20 && (dienste.GetService<IArbeitsplatzAuskunft>() is not { } plaetze || (await plaetze.LesenAsync([arbeitsplatz], ct)).ContainsKey(arbeitsplatz));
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await db.MagazineSperrenAsync([arbeitsplatz], ct);
        var m = await db.Magazine.FirstOrDefaultAsync(x => x.Arbeitsplatz == arbeitsplatz, ct);
        if (m is null && !bekannt)
        {
            return Antworten.NichtGefunden("Arbeitsplatz", arbeitsplatz);
        }
        if ((m?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Magazin, m?.Version);
        }
        if (await db.Exemplare.Where(h => h.Arbeitsplatz == arbeitsplatz && h.Platz > e.Plaetze).OrderBy(h => h.Platz).Select(h => new { h.Kennzeichen, h.Platz }).FirstOrDefaultAsync(ct) is { } voll)
        {
            return Antworten.InVerwendung(Magazin, $"Auf Platz {voll.Platz} steckt {voll.Kennzeichen}. Bitte zuerst entladen.", "ist nicht leer");
        }
        if (m is null && e.Plaetze > 0)
        {
            db.Magazine.Add(new() { Id = Guid.CreateVersion7(), Arbeitsplatz = arbeitsplatz, Plaetze = e.Plaetze.Value, Version = 1 });
        }
        else if (m is not null && e.Plaetze == 0)
        {
            db.Magazine.Remove(m);
        }
        else if (m is not null)
        {
            Antworten.NaechsteVersion(db, m, e.Version);
            m.Plaetze = e.Plaetze.Value;
        }
        if (await Antworten.SichernOderKonfliktAsync(db, Magazin, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return await MagazinLesen(arbeitsplatz, db, halter, dienste, ct);
    }
}
