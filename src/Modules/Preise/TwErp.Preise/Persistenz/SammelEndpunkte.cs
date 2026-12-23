using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <param name="Version">Versionsnummer, die in der Vorschau stand; weicht sie beim Ausführen ab, geschieht nichts.</param>
internal sealed record Sammelwahl(string Nummer, int? Version = null);

internal sealed record Sammelauftrag(IReadOnlyList<Sammelwahl>? Listen = null, Aenderungsart? Art = null, decimal? Wert = null, string? Einheit = null, DateOnly? GueltigAb = null, DateOnly? GueltigBis = null);

/// <param name="Version">Höchste freigegebene Version, die Vorlage der neuen; 0, wenn es keine gibt.</param>
/// <param name="GueltigBisNeu">Ende der neuen Version: die Angabe, sonst das bisherige.</param>
/// <param name="Gleich">Preise, die das Runden unverändert lässt, obwohl die Änderung sie betrifft.</param>
/// <param name="Hindernis">Warum hier kein Entwurf entsteht; null = geht.</param>
internal sealed record Sammelliste(string Nummer, int Version, string Bezeichnung, string? Kunde, string? Kundenname, string Waehrung, DateOnly GueltigAb, DateOnly? GueltigBis, DateOnly? GueltigBisNeu, int Zeilen, int Betroffen, int Gleich,
    string? Hindernis);

internal sealed record Sammelzeile(int Nr, string Text, string Basis, decimal Preismenge, IReadOnlyList<Staffelstufe> Alt, IReadOnlyList<Staffelstufe> Neu, bool Betroffen, string? Fehler);

/// <param name="Seit">Beginn der letzten freigegebenen Version: So lange ist der Preis unverändert.</param>
internal sealed record Sammelkandidat(string Nummer, int Version, string Bezeichnung, string? Kunde, string? Kundenname, DateOnly Seit, DateOnly? GueltigBis, int? Entwurf, int Zeilen);

/// <param name="Offen">Entwürfe, die noch da sind; nur sie nimmt „Zurücknehmen“ zurück.</param>
/// <param name="Bearbeitet">Davon seit dem Lauf von Hand geändert.</param>
internal sealed record Sammellauf(Guid Id, Aenderungsart Art, decimal Wert, string? Einheit, DateOnly GueltigAb, DateOnly? GueltigBis, int Listen, int Offen, int Bearbeitet, int Freigegeben, string ErstelltVon, DateTimeOffset ErstelltAm,
    DateTimeOffset? ZurueckgenommenAm, int Version);

/// <summary>Sammeländerung (VK15): wirkt erst, wenn die Entwürfe freigegeben sind, und nie rückwirkend.</summary>
internal static class SammelEndpunkte
{
    private const string Was = "Sammeländerung";
    private const int LaeufeMax = 20;

    public static void MapSammelaenderung(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/sammelaenderung").Berechtigung(PreiseBerechtigungen.ListeFreigeben);
        g.MapGet("/auswahl", Auswahl);
        g.MapPost("/vorschau", Vorschau);
        g.MapPost("/vorschau/{nummer}", VorschauZeilen);
        g.MapPost("", Ausfuehren);
        g.MapGet("/laeufe", async (PreiseDbContext db, CancellationToken ct) => Results.Ok(await LaeufeAsync(db, null, ct)));
        g.MapPost("/{id:guid}/zuruecknehmen", Zuruecknehmen);
        g.MapPost("/{id:guid}/freigeben", Freigeben);
    }

    /// <summary>Listen mit einer freigegebenen Version, die längsten unveränderten zuerst.</summary>
    private static async Task<IResult> Auswahl(PreiseDbContext db, CancellationToken ct)
    {
        var alle = db.Preislisten.AsNoTracking().Where(l => l.Status != Listenstatus.Zurueckgezogen);
        var zeilen = await alle.Where(l => l.Status == Listenstatus.Freigegeben && !alle.Any(n => n.Nummer == l.Nummer && n.Status == Listenstatus.Freigegeben && n.Versionsnummer > l.Versionsnummer))
            .OrderBy(l => l.GueltigAb).ThenBy(l => l.Nummer).Take(Sammelregeln.ListenMax)
            .Select(l => new Sammelkandidat(l.Nummer, l.Versionsnummer, l.Bezeichnung, l.Kunde, l.Kundenname, l.GueltigAb, l.GueltigBis,
                alle.Where(e => e.Nummer == l.Nummer && e.Status == Listenstatus.Entwurf).Select(e => (int?)e.Versionsnummer).FirstOrDefault(), l.Zeilen.Count)).ToListAsync(ct);
        return Results.Ok(zeilen);
    }

    private static (Preisaenderung Aenderung, Dictionary<string, string> Fehler) Pruefe(Sammelauftrag e)
    {
        var a = new Preisaenderung(e.Art is { } art && Enum.IsDefined(art) ? art : Aenderungsart.Prozent, e.Wert ?? 0m, e.Art == Aenderungsart.Betrag ? Listenregeln.Leer(e.Einheit)?.ToUpperInvariant() : null);
        var fehler = Sammelregeln.Pruefe(a, e.GueltigAb, e.GueltigBis, ListenEndpunkte.Heute());
        if (e.Listen is not { Count: > 0 })
        {
            fehler["listen"] = "Mindestens eine Liste wählen.";
        }
        else if (e.Listen.Count > Sammelregeln.ListenMax)
        {
            fehler["listen"] = $"Höchstens {Sammelregeln.ListenMax} Listen auf einmal.";
        }
        return (a, fehler);
    }

    private sealed record Vorlage(PreislisteEintrag? Liste, int? Entwurf);

    /// <summary>Je Nummer die höchste freigegebene Version und ein offener Entwurf.</summary>
    private static async Task<Dictionary<string, Vorlage>> VorlagenAsync(PreiseDbContext db, IReadOnlyCollection<string> nummern, bool mitZeilen, CancellationToken ct)
    {
        var koepfe = await db.Preislisten.AsNoTracking().Where(l => nummern.Contains(l.Nummer) && l.Status != Listenstatus.Zurueckgezogen).Select(l => new { l.Id, l.Nummer, l.Versionsnummer, l.Status }).ToListAsync(ct);
        var ids = koepfe.Where(k => k.Status == Listenstatus.Freigegeben).GroupBy(k => k.Nummer).Select(g => g.MaxBy(k => k.Versionsnummer)!.Id).ToList();
        var abfrage = db.Preislisten.AsNoTracking().Where(l => ids.Contains(l.Id));
        var listen = (await (mitZeilen ? abfrage.Include(l => l.Zeilen) : abfrage).ToListAsync(ct)).ToDictionary(l => l.Nummer, StringComparer.Ordinal);
        return koepfe.GroupBy(k => k.Nummer, StringComparer.Ordinal).ToDictionary(g => g.Key, g => new Vorlage(listen.GetValueOrDefault(g.Key), g.FirstOrDefault(k => k.Status == Listenstatus.Entwurf)?.Versionsnummer), StringComparer.Ordinal);
    }

    private static Sammelliste Bewerte(string nummer, Vorlage? v, Preisaenderung a, DateOnly ab, DateOnly? bis, Dictionary<Guid, Blattzeile>? neu = null)
    {
        if (v?.Liste is not { } l)
        {
            return new(nummer, 0, "", null, null, "", default, null, null, 0, 0, 0, Sammelregeln.Hindernis(nummer, null, v?.Entwurf, ab, bis));
        }
        var hindernis = Sammelregeln.Hindernis(nummer, (l.Versionsnummer, l.GueltigAb, l.GueltigBis), v.Entwurf, ab, bis);
        var (betroffen, gleich) = (0, 0);
        foreach (var z in l.Zeilen.OrderBy(z => z.Nr))
        {
            var alt = z.ZuDomain();
            var ergebnis = Sammelregeln.Aendere(alt, a);
            if (!ergebnis.Ok)
            {
                hindernis ??= $"Zeile {z.Nr}: {ergebnis.Fehler}";
                continue;
            }
            neu?.Add(z.Id, ergebnis.Wert);
            if (Sammelregeln.Betrifft(alt, a))
            {
                betroffen++;
                gleich += alt.Staffel.Zip(ergebnis.Wert.Staffel).Count(p => p.First.Preis == p.Second.Preis);
            }
        }
        if (betroffen == 0)
        {
            hindernis ??= "Keine Zeile hat diese Einheit.";
        }
        return new(nummer, l.Versionsnummer, l.Bezeichnung, l.Kunde, l.Kundenname, l.Waehrung, l.GueltigAb, l.GueltigBis, bis ?? l.GueltigBis, l.Zeilen.Count, betroffen, gleich, hindernis);
    }

    private static async Task<IResult> Vorschau(Sammelauftrag e, PreiseDbContext db, CancellationToken ct)
    {
        var (a, fehler) = Pruefe(e);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var nummern = e.Listen!.Select(l => l.Nummer).Distinct().ToList();
        var vorlagen = await VorlagenAsync(db, nummern, mitZeilen: true, ct);
        return Results.Ok(nummern.Select(n => Bewerte(n, vorlagen.GetValueOrDefault(n), a, e.GueltigAb!.Value, e.GueltigBis)));
    }

    /// <summary>Alt und neu je Zeile einer Liste; ohne Gültigkeit und Auswahl, denn die ändern keinen Preis.</summary>
    private static async Task<IResult> VorschauZeilen(string nummer, Sammelauftrag e, PreiseDbContext db, CancellationToken ct)
    {
        var (a, fehler) = Pruefe(e);
        fehler.Remove("listen");
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        if ((await VorlagenAsync(db, [nummer], mitZeilen: true, ct)).GetValueOrDefault(nummer)?.Liste is not { } l)
        {
            return Results.Problem(title: "Preisliste nicht gefunden", detail: $"Die Preisliste {nummer} gibt es nicht oder sie ist nicht freigegeben.", statusCode: StatusCodes.Status404NotFound);
        }
        return Results.Ok(l.Zeilen.OrderBy(z => z.Nr).Select(z =>
        {
            var alt = z.ZuDomain();
            var neu = Sammelregeln.Aendere(alt, a);
            return new Sammelzeile(z.Nr, z.Kurztext, z.Basis, z.Preismenge, alt.Staffel, neu.Ok ? neu.Wert.Staffel : [], Sammelregeln.Betrifft(alt, a), neu.Fehler);
        }));
    }

    /// <summary>Alle gewählten Listen oder keine: Eine Preisrunde, die halb durchläuft, merkt sonst niemand.</summary>
    private static async Task<IResult> Ausfuehren(Sammelauftrag e, PreiseDbContext db, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        var (a, fehler) = Pruefe(e);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var (ab, bis) = (e.GueltigAb!.Value, e.GueltigBis);
        var wahl = e.Listen!.DistinctBy(l => l.Nummer).ToList();
        var vorlagen = await VorlagenAsync(db, wahl.ConvertAll(l => l.Nummer), mitZeilen: true, ct);
        var hoechste = (await db.Preislisten.AsNoTracking().Where(l => vorlagen.Keys.Contains(l.Nummer)).GroupBy(l => l.Nummer).Select(g => new { g.Key, Max = g.Max(l => l.Versionsnummer) }).ToListAsync(ct)).ToDictionary(x => x.Key, x => x.Max);
        var jetzt = DateTimeOffset.UtcNow;
        var lauf = new SammellaufEintrag { Id = Guid.CreateVersion7(), Art = a.Art, Wert = a.Wert, Einheit = a.Einheit, GueltigAb = ab, GueltigBis = bis, Listen = wahl.Count, ErstelltVon = benutzer.Name, ErstelltAm = jetzt, Version = 1 };
        var hindernisse = new List<string>();
        db.Sammellaeufe.Add(lauf);
        foreach (var w in wahl)
        {
            var neu = new Dictionary<Guid, Blattzeile>();
            var v = vorlagen.GetValueOrDefault(w.Nummer);
            var befund = Bewerte(w.Nummer, v, a, ab, bis, neu);
            if (w.Version is { } gesehen && gesehen != befund.Version)
            {
                return Results.Problem(title: "Die Preislisten haben sich geändert", detail: $"Von {w.Nummer} gibt es inzwischen eine andere freigegebene Version als in der Vorschau. Die Vorschau neu laden.", statusCode: StatusCodes.Status409Conflict);
            }
            if (befund.Hindernis is { } h)
            {
                hindernisse.Add($"{w.Nummer}: {h}");
                continue;
            }
            db.Preislisten.Add(ListenEndpunkte.Kopie(v!.Liste!, hoechste[w.Nummer] + 1, new(v.Liste!.Bezeichnung, v.Liste.Waehrung, ab, befund.GueltigBisNeu, v.Liste.Bemerkung), z => neu[z.Id], benutzer, jetzt, lauf.Id));
        }
        if (hindernisse.Count > 0)
        {
            return Antworten.Ungueltig(Was, "listen", string.Join(" ", hindernisse.Take(10)) + (hindernisse.Count > 10 ? $" Dazu {hindernisse.Count - 10} weitere." : ""));
        }
        try
        {
            return await Antworten.SichernAsync(db, Was, ct) ?? Results.Created("/api/preise/sammelaenderung/laeufe", (await LaeufeAsync(db, lauf.Id, ct))[0]);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            return Results.Problem(title: "Die Preislisten haben sich geändert", detail: "Zu einer der Listen ist gerade ein Entwurf entstanden. Die Vorschau neu laden.", statusCode: StatusCodes.Status409Conflict);
        }
    }

    private static async Task<List<Sammellauf>> LaeufeAsync(PreiseDbContext db, Guid? id, CancellationToken ct)
    {
        var laeufe = await db.Sammellaeufe.AsNoTracking().Where(l => id == null || l.Id == id).OrderByDescending(l => l.ErstelltAm).Take(LaeufeMax).ToListAsync(ct);
        var ids = laeufe.ConvertAll(l => (Guid?)l.Id);
        var listen = await db.Preislisten.AsNoTracking().Where(l => ids.Contains(l.LaufId)).Select(l => new { l.LaufId, l.Status, Bearbeitet = l.Version > 1 }).ToListAsync(ct);
        return laeufe.ConvertAll(l =>
        {
            var eigene = listen.Where(x => x.LaufId == l.Id).ToList();
            var offen = eigene.Where(x => x.Status == Listenstatus.Entwurf).ToList();
            return new Sammellauf(l.Id, l.Art, l.Wert, l.Einheit, l.GueltigAb, l.GueltigBis, l.Listen, offen.Count, offen.Count(x => x.Bearbeitet), eigene.Count(x => x.Status == Listenstatus.Freigegeben), l.ErstelltVon, l.ErstelltAm,
                l.ZurueckgenommenAm, l.Version);
        });
    }

    /// <summary>Löscht die Entwürfe des Laufs; was schon freigegeben ist, bleibt und wird an der Liste zurückgezogen.</summary>
    private static async Task<IResult> Zuruecknehmen(Guid id, Versionseingabe e, PreiseDbContext db, CancellationToken ct)
    {
        var (lauf, entwuerfe, problem) = await OffeneAsync(id, e, db, mitZeilen: false, ct);
        if (problem is not null)
        {
            return problem;
        }
        db.Preislisten.RemoveRange(entwuerfe);
        lauf!.ZurueckgenommenAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, lauf, e.Version);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok((await LaeufeAsync(db, id, ct))[0]);
    }

    /// <summary>Gibt alle Entwürfe des Laufs frei, alle oder keinen.</summary>
    private static async Task<IResult> Freigeben(Guid id, Versionseingabe e, PreiseDbContext db, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        var (lauf, entwuerfe, problem) = await OffeneAsync(id, e, db, mitZeilen: true, ct);
        if (problem is not null)
        {
            return problem;
        }
        var fehler = new List<string>();
        foreach (var l in entwuerfe.OrderBy(l => l.Nummer, StringComparer.Ordinal))
        {
            if (await ListenEndpunkte.FreigabeAsync(l, db, benutzer, dienste, ct) is { } grund)
            {
                fehler.Add($"{l.Kennung}: {grund}");
            }
        }
        if (fehler.Count > 0)
        {
            return Antworten.InVerwendung(Was, string.Join(" ", fehler.Take(5)) + (fehler.Count > 5 ? $" Dazu {fehler.Count - 5} weitere." : ""), "lässt sich so nicht freigeben");
        }
        Antworten.NaechsteVersion(db, lauf!, e.Version);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok((await LaeufeAsync(db, id, ct))[0]);
    }

    private static async Task<(SammellaufEintrag? Lauf, List<PreislisteEintrag> Entwuerfe, IResult? Problem)> OffeneAsync(Guid id, Versionseingabe e, PreiseDbContext db, bool mitZeilen, CancellationToken ct)
    {
        if (await db.Sammellaeufe.FirstOrDefaultAsync(l => l.Id == id, ct) is not { } lauf)
        {
            return (null, [], Antworten.NichtGefunden(Was, id));
        }
        if (lauf.Version != e.Version)
        {
            return (null, [], Antworten.Konflikt(Was, lauf.Version));
        }
        var abfrage = db.Preislisten.Where(l => l.LaufId == id && l.Status == Listenstatus.Entwurf);
        var entwuerfe = await (mitZeilen ? abfrage.Include(l => l.Zeilen) : abfrage).ToListAsync(ct);
        return entwuerfe.Count == 0 ? (null, [], Antworten.InVerwendung(Was, "Von diesem Lauf ist kein Entwurf mehr offen. Freigegebene Versionen lassen sich einzeln zurückziehen.", "ist abgeschlossen")) : (lauf, entwuerfe, null);
    }
}
