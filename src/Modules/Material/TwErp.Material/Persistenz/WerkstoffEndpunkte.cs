using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Sorte im Stamm des Werkstoffs; <paramref name="Id"/> leer = neu, <paramref name="Neuware"/> leer = nach dem Namen (REIN).</summary>
public sealed record SorteEingabe(string? Bezeichnung, bool? Neuware = null, IReadOnlyList<string>? Farben = null, bool Gesperrt = false, Guid? Id = null);

/// <summary><paramref name="Sorten"/> null = Sortenstamm unverändert, sonst der vollständige neue Stand.</summary>
public sealed record WerkstoffEingabe(
    string? Nummer, string? Bezeichnung, string? Kurzname, Werkstoffart? Art, decimal? DichteGcm3, string? Zerspanungsgruppe,
    string? Norm, string? Werkstoffnummer, bool Gesperrt = false, int Version = 0, IReadOnlyList<SorteEingabe>? Sorten = null);

public sealed record SorteAusgabe(Guid Id, string Bezeichnung, bool Neuware, IReadOnlyList<string> Farben, bool Gesperrt, int AnzahlArtikel);

public sealed record WerkstoffAusgabe(
    Guid Id, string Nummer, string Bezeichnung, string? Kurzname, string Art, decimal DichteGcm3, string? Zerspanungsgruppe,
    string? ZerspanungsgruppeBezeichnung, string? Norm, string? Werkstoffnummer, bool Gesperrt, int AnzahlArtikel, int Version, DateTimeOffset GeaendertAm,
    IReadOnlyList<SorteAusgabe> Sorten);

/// <summary>CRUD für Werkstoffe mit ihren Sorten unter <c>/api/material/werkstoffe</c> (MW01/MW02).</summary>
internal static class WerkstoffEndpunkte
{
    private const string Was = "Werkstoff";

    public static void MapWerkstoffe(this RouteGroupBuilder api)
    {
        api.MapGet("/werkstoffe", Liste).Berechtigung(MaterialBerechtigungen.WerkstoffSehen);
        // Vorschläge zum Werkstofftext einer Zeichnung („C45 (1.0503)“), der beste zuerst.
        api.MapGet("/werkstoffe/vorschlaege", async (string? text, MaterialDbContext db, CancellationToken ct) =>
            Results.Ok(Werkstoffangabe.Ausgabe(await Werkstoffangabe.VorschlaegeAsync(db, text, ct)))).Berechtigung(MaterialBerechtigungen.WerkstoffSehen);
        api.MapGet("/werkstoffe/{id:guid}", Lesen).Berechtigung(MaterialBerechtigungen.WerkstoffSehen);
        api.MapPost("/werkstoffe", Anlegen).Berechtigung(MaterialBerechtigungen.WerkstoffAnlegen);
        api.MapPut("/werkstoffe/{id:guid}", Aendern).Berechtigung(MaterialBerechtigungen.WerkstoffAendern);
        api.MapDelete("/werkstoffe/{id:guid}", Loeschen).Berechtigung(MaterialBerechtigungen.WerkstoffLoeschen);
        api.MapGet("/werkstoffe/{id:guid}/aenderungen", Aenderungen).Berechtigung(MaterialBerechtigungen.WerkstoffSehen);
    }

    /// <summary>Suche in Nummer, Bezeichnung, Kurzname, Werkstoffnummer und Norm (<see cref="Suchtext"/>, Wörter einzeln).</summary>
    /// <summary>Alle Werkstoffe (kleiner Stamm, die Oberfläche filtert); mit <paramref name="nummern"/> nur diese („Zuletzt bearbeitet“).</summary>
    private static async Task<IResult> Liste(string? suche, string? nummer, string[]? nummern, MaterialDbContext db, CancellationToken ct)
    {
        var abfrage = db.Werkstoffe.AsNoTracking().Include(w => w.Sorten).AsQueryable();
        if (nummern is { Length: > 0 })
        {
            abfrage = abfrage.Where(w => nummern.Contains(w.Nummer));
        }
        if (!string.IsNullOrEmpty(nummer))
        {
            abfrage = abfrage.Where(w => w.Nummer == nummer);
        }
        if (!string.IsNullOrWhiteSpace(suche))
        {
            abfrage = abfrage.Suche(suche, w => w.Nummer, w => w.Bezeichnung, w => w.Kurzname, w => w.Werkstoffnummer, w => w.Norm);
        }
        var liste = await abfrage.OrderBy(w => w.Nummer).ToListAsync(ct);
        var anzahl = await AnzahlArtikelAsync(db, null, ct);
        return Results.Ok(liste.Select(w => Ausgabe(w, anzahl.GetValueOrDefault(w.Id) ?? [])));
    }

    /// <summary>
    /// Werkstoff zu einer Eingabe am Artikel: zuerst die Nummer, sonst Nummer, Werkstoffnummer, Bezeichnung oder Kurzname in
    /// Vergleichsform („c45“ → 1.0503, „PE 1000“ → PE1000). Gesperrte zählen nur, wenn kein freier passt. Mehrere Treffer
    /// oder keiner ergeben eine Meldung mit Vorschlägen.
    /// </summary>
    internal static async Task<(WerkstoffEintrag? Werkstoff, string? Fehler)> FindeAsync(MaterialDbContext db, string eingabe, CancellationToken ct)
    {
        var text = eingabe.Trim();
        var alle = await db.Werkstoffe.AsNoTracking().OrderBy(w => w.Nummer).ToListAsync(ct);
        if (alle.FirstOrDefault(w => w.Nummer == text) is { } genau)
        {
            return (genau, null);
        }
        var gleich = alle.Where(w => Suchtext.Gleich(text, w.Nummer)).ToList();
        if (gleich.Count == 0)
        {
            gleich = [.. alle.Where(w => Suchtext.Gleich(text, w.Werkstoffnummer) || Suchtext.Gleich(text, w.Bezeichnung) || Suchtext.Gleich(text, w.Kurzname))];
        }
        if (gleich.Any(w => !w.Gesperrt))
        {
            gleich.RemoveAll(w => w.Gesperrt);
        }
        if (gleich.Count == 1)
        {
            return (gleich[0], null);
        }
        if (gleich.Count > 1)
        {
            return (null, $"„{text}“ passt zu mehreren Werkstoffen: {Aufzaehlen(gleich)}. Bitte die Nummer eintragen.");
        }
        var woerter = Suchtext.Woerter(text);
        var aehnlich = woerter.Count == 0 ? [] : alle.Where(w => !w.Gesperrt && Suchtext.TrifftWoerter(woerter, w.Nummer, w.Werkstoffnummer, w.Bezeichnung, w.Kurzname)).ToList();
        return (null, $"Den Werkstoff {text} gibt es für diesen Mandanten nicht.{(aehnlich.Count > 0 ? $" Ähnlich: {Aufzaehlen(aehnlich)}." : "")}");
    }

    private static string Aufzaehlen(List<WerkstoffEintrag> liste) =>
        string.Join(", ", liste.Take(5).Select(w => $"{w.Nummer} ({w.Bezeichnung}{(w.Kurzname is null || w.Kurzname == w.Bezeichnung ? "" : $", {w.Kurzname}")})")) + (liste.Count > 5 ? " …" : "");

    /// <summary>Artikel je Werkstoff und Sorte (Text am Artikel, null = ohne Sorte).</summary>
    private static async Task<Dictionary<Guid, List<(string? Sorte, int Anzahl)>>> AnzahlArtikelAsync(MaterialDbContext db, Guid? werkstoff, CancellationToken ct) =>
        (await db.Artikel.Where(a => a.WerkstoffId != null && (werkstoff == null || a.WerkstoffId == werkstoff)).GroupBy(a => new { Id = a.WerkstoffId!.Value, a.Sorte })
            .Select(g => new { g.Key.Id, g.Key.Sorte, Anzahl = g.Count() }).ToListAsync(ct))
        .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.Select(x => (x.Sorte, x.Anzahl)).ToList());

    private static async Task<WerkstoffAusgabe> AusgabeAsync(MaterialDbContext db, WerkstoffEintrag w, CancellationToken ct) =>
        Ausgabe(w, (await AnzahlArtikelAsync(db, w.Id, ct)).GetValueOrDefault(w.Id) ?? []);

    private static async Task<IResult> Lesen(Guid id, MaterialDbContext db, CancellationToken ct)
    {
        var w = await db.Werkstoffe.AsNoTracking().Include(x => x.Sorten).FirstOrDefaultAsync(x => x.Id == id, ct);
        return w is null ? Antworten.NichtGefunden(Was, id) : Results.Ok(await AusgabeAsync(db, w, ct));
    }

    private static async Task<IResult> Anlegen(WerkstoffEingabe eingabe, MaterialDbContext db, CancellationToken ct)
    {
        if (await Pruefe(db, eingabe, null, ct) is { } fehler)
        {
            return fehler;
        }
        var jetzt = DateTimeOffset.UtcNow;
        var w = new WerkstoffEintrag { Id = Guid.CreateVersion7(), Nummer = eingabe.Nummer!.Trim(), ErstelltAm = jetzt, Version = 1 };
        Uebernehmen(w, eingabe, jetzt);
        db.Werkstoffe.Add(w);
        return await Antworten.SichernAsync(db, Was, "nummer", Doppelt(w.Nummer), ct)
            ?? Results.Created($"/api/material/werkstoffe/{w.Id}", Ausgabe(w, []));
    }

    private static async Task<IResult> Aendern(Guid id, WerkstoffEingabe eingabe, MaterialDbContext db, CancellationToken ct)
    {
        var w = await db.Werkstoffe.Include(x => x.Sorten).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (w is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (w.Version != eingabe.Version)
        {
            return Antworten.Konflikt(Was, w.Version);
        }
        if (await Pruefe(db, eingabe, w, ct) is { } fehler)
        {
            return fehler;
        }
        var alteDichte = w.DichteGcm3;
        Uebernehmen(w, eingabe, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, w, eingabe.Version);
        if (alteDichte != w.DichteGcm3)
        {
            // Berechnete Brücken der Artikel ohne eigene Dichte folgen der neuen Werkstoffdichte (gleiche Transaktion).
            var artikel = await db.Artikel.Include(a => a.Einheiten).Include(a => a.Indizes).Where(a => a.WerkstoffId == id && a.DichteGcm3 == null).ToListAsync(ct);
            foreach (var a in artikel)
            {
                ArtikelEndpunkte.BerechneteNeu(db, a, w.DichteGcm3);
            }
        }
        return await Antworten.SichernAsync(db, Was, "nummer", Doppelt(w.Nummer), ct)
            ?? Results.Ok(await AusgabeAsync(db, w, ct));
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, MaterialDbContext db, IEnumerable<IWerkstoffverwendung> verwendung, CancellationToken ct)
    {
        var w = await db.Werkstoffe.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (w is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is { } v && v != w.Version)
        {
            return Antworten.Konflikt(Was, w.Version);
        }
        var artikel = await db.Artikel.Where(a => a.WerkstoffId == id).OrderBy(a => a.Nummer).Select(a => a.Nummer).ToListAsync(ct);
        if (artikel.Count > 0)
        {
            return Antworten.InVerwendung(Was,
                $"Werkstoff {w.Nummer} hängt noch an {artikel.Count} Artikel{(artikel.Count == 1 ? "" : "n")} ({string.Join(", ", artikel.Take(5))}{(artikel.Count > 5 ? " …" : "")}). Stattdessen sperren.");
        }
        List<string> belege = [];
        foreach (var modul in verwendung)
        {
            belege.AddRange(await modul.VerwendungAsync(w.Nummer, ct));
        }
        if (belege.Count > 0)
        {
            return Antworten.InVerwendung(Was, $"Werkstoff {w.Nummer} wird noch gebraucht: {string.Join(", ", belege.Take(5))}{(belege.Count > 5 ? " …" : "")}. Stattdessen sperren.");
        }
        db.Werkstoffe.Remove(w);
        return await Antworten.SichernAsync(db, Was, "nummer", "", ct) ?? Results.NoContent();
    }

    private static async Task<IResult> Aenderungen(Guid id, MaterialDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var w = await db.Werkstoffe.Where(w => w.Id == id).Select(w => new { w.Nummer, w.ErstelltAm }).FirstOrDefaultAsync(ct);
        return w is null
            ? Antworten.NichtGefunden(Was, id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Werkstoff", w.Nummer, Von: w.ErstelltAm), rechte, ct));
    }

    private static string Doppelt(string nummer) => $"Den Werkstoff {nummer} gibt es schon.";

    private static void Uebernehmen(WerkstoffEintrag w, WerkstoffEingabe e, DateTimeOffset jetzt)
    {
        w.Bezeichnung = e.Bezeichnung!.Trim();
        w.Kurzname = Leer(e.Kurzname);
        w.Art = e.Art!.Value.ToString();
        w.DichteGcm3 = e.DichteGcm3!.Value;
        w.Zerspanungsgruppe = Leer(e.Zerspanungsgruppe);
        w.Norm = Leer(e.Norm);
        w.Werkstoffnummer = Leer(e.Werkstoffnummer);
        w.Gesperrt = e.Gesperrt;
        w.GeaendertAm = jetzt;
        if (e.Sorten is not null)
        {
            SortenUebernehmen(w, e.Sorten);
        }
    }

    /// <summary>Sorten abgleichen: bekannte Zeilen (Id) ändern, neue anlegen, fehlende löschen.</summary>
    internal static void SortenUebernehmen(WerkstoffEintrag w, IReadOnlyList<SorteEingabe> sorten)
    {
        foreach (var weg in w.Sorten.Where(s => sorten.All(n => n.Id != s.Id)).ToList())
        {
            w.Sorten.Remove(weg);
        }
        foreach (var e in sorten)
        {
            var s = e.Id is { } id ? w.Sorten.FirstOrDefault(x => x.Id == id) : null;
            if (s is null)
            {
                s = new SorteEintrag();
                w.Sorten.Add(s);
            }
            s.Bezeichnung = e.Bezeichnung!.Trim();
            s.Neuware = Sortenregeln.IstNeuware(e.Bezeichnung, e.Neuware);
            s.Farben = Sortenregeln.Farben(e.Farben) is { Count: > 0 } farben ? string.Join($"{Sortenregeln.Farbtrenner} ", farben) : null;
            s.Gesperrt = e.Gesperrt;
        }
    }

    internal static Sortenwerte Werte(SorteEintrag s) => new(s.Id, s.Bezeichnung, s.Neuware, Sortenregeln.Farben([s.Farben]), s.Gesperrt);

    internal static string? Leer(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static async Task<IResult?> Pruefe(MaterialDbContext db, WerkstoffEingabe e, WerkstoffEintrag? vorhanden, CancellationToken ct)
    {
        var fehler = Werkstoffregeln.Pruefe(new Werkstoffwerte(e.Nummer, e.Bezeichnung, e.Kurzname, e.Art, e.DichteGcm3, e.Zerspanungsgruppe, e.Norm, e.Werkstoffnummer));
        var nummer = e.Nummer?.Trim();
        if (vorhanden is not null && nummer != vorhanden.Nummer)
        {
            fehler["nummer"] = $"Die Nummer eines Werkstoffs lässt sich nicht ändern ({vorhanden.Nummer}). Einen neuen Werkstoff anlegen.";
        }
        else if (vorhanden is null && !fehler.ContainsKey("nummer") && await db.Werkstoffe.AnyAsync(w => w.Nummer == nummer, ct))
        {
            fehler["nummer"] = Doppelt(nummer!);
        }
        if (e.Sorten is { } sorten)
        {
            var artikel = vorhanden is null ? [] : await db.Artikel.AsNoTracking().Where(a => a.WerkstoffId == vorhanden.Id && a.Sorte != null).OrderBy(a => a.Nummer)
                .Select(a => new { a.Nummer, a.Sorte, a.Rezyklat }).ToListAsync(ct);
            foreach (var (feld, meldung) in Sortenregeln.Pruefe(
                [.. sorten.Select(s => new Sortenwerte(s.Id, s.Bezeichnung, Sortenregeln.IstNeuware(s.Bezeichnung, s.Neuware), Sortenregeln.Farben(s.Farben), s.Gesperrt))],
                [.. (vorhanden?.Sorten ?? []).Select(Werte)],
                [.. artikel.Select(a => new Sortenverwendung(a.Nummer, a.Sorte!, Enum.Parse<Rezyklatart>(a.Rezyklat)))]))
            {
                fehler.TryAdd(feld, meldung);
            }
        }
        return fehler.Count > 0 ? Antworten.Ungueltig(Was, fehler) : null;
    }

    private static WerkstoffAusgabe Ausgabe(WerkstoffEintrag w, IReadOnlyList<(string? Sorte, int Anzahl)> artikel) => new(
        w.Id, w.Nummer, w.Bezeichnung, w.Kurzname, w.Art, w.DichteGcm3, w.Zerspanungsgruppe,
        Zerspanungsgruppe.Alle.FirstOrDefault(g => g.Kennung == w.Zerspanungsgruppe)?.Bezeichnung,
        w.Norm, w.Werkstoffnummer, w.Gesperrt, artikel.Sum(a => a.Anzahl), w.Version, w.GeaendertAm,
        [.. w.Sorten.OrderByDescending(s => s.Neuware).ThenBy(s => s.Bezeichnung, StringComparer.Ordinal).Select(s => new SorteAusgabe(
            s.Id, s.Bezeichnung, s.Neuware, Sortenregeln.Farben([s.Farben]), s.Gesperrt, artikel.Where(a => Sortenregeln.Gleich(a.Sorte, s.Bezeichnung)).Sum(a => a.Anzahl)))]);
}
