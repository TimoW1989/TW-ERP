using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Materialpreis anlegen oder berichtigen. Beim Berichtigen stehen Material und „gültig ab“ fest, sie werden nicht gelesen.</summary>
internal sealed record EinsatzpreisEingabe(string? Artikel = null, string? Werkstoff = null, string? Sorte = null, string? Form = null, decimal? DickeVon = null, decimal? DickeBis = null, string? Einheit = null,
    decimal? Preismenge = null, decimal? Preis = null, DateOnly? GueltigAb = null, DateOnly? GueltigBis = null, string? Bemerkung = null, int Version = 0);

/// <param name="Material">„PE1000, Platte, 20 bis 30 mm“ oder „Artikel 30000001“.</param>
/// <param name="Bezeichnung">Aus dem Material- oder Artikelstamm; null, wenn es ihn dort nicht mehr gibt.</param>
/// <param name="GiltBis">Letzter Tag, an dem er wirklich gilt: der eingetragene oder der Tag vor dem nächsten Preis; null = offen.</param>
/// <param name="Stand">Gueltig, Kuenftig, Abgelaufen oder Abgeloest (für dasselbe Material gilt schon ein späterer Preis).</param>
internal sealed record EinsatzpreisZeile(Guid Id, string Material, string? Bezeichnung, string? Artikel, string? Werkstoff, string? Sorte, string? Form, decimal? DickeVon, decimal? DickeBis, string Einheit,
    decimal Preismenge, decimal Preis, DateOnly GueltigAb, DateOnly? GueltigBis, DateOnly? GiltBis, Listenstand Stand, string? Bemerkung, bool AusUebernahme, string GeaendertVon, DateTimeOffset GeaendertAm, int Version);

/// <param name="Bekannt">Der Werkstoff steht im Materialstamm; sonst wird er trotzdem übernommen, damit nichts verloren geht.</param>
internal sealed record Uebernahmezeile(string Werkstoff, string? Bezeichnung, decimal Preis, string Einheit, DateOnly Stand, bool Bekannt);

/// <param name="Gesperrt">Warum sich der Lauf nicht mehr zurücknehmen lässt; null = geht.</param>
internal sealed record Uebernahmelauf(Guid Id, string Quelle, int Anzahl, string ErstelltVon, DateTimeOffset ErstelltAm, string? Gesperrt, int Version);

/// <param name="Offen">Altwerte gelten noch; <paramref name="Zeilen"/> ist die Vorschau.</param>
internal sealed record Uebernahmestand(bool Offen, string? Quelle, IReadOnlyList<Uebernahmezeile> Zeilen, Uebernahmelauf? Lauf);

/// <param name="Zeilen">Die Vorschau, wie sie der Benutzer gesehen hat; weicht ein Altwert davon ab, geschieht nichts.</param>
internal sealed record Uebernahmeauftrag(IReadOnlyList<Uebernahmewert>? Zeilen);

internal sealed record Uebernahmewert(string Werkstoff, decimal Preis, DateOnly Stand);

internal sealed record Ruecknahme(int Version);

/// <summary>
/// Preise für Einsatzmaterial (VK16) unter <c>/api/preise/einsatz</c> und die Übernahme der Altwerte. Alles hier sind Kosten: Die ganze Gruppe braucht <see cref="PreiseBerechtigungen.EinsatzSehen"/>.
/// </summary>
internal static class EinsatzEndpunkte
{
    private const string Was = "Materialpreis";
    private const string Wasuebernahme = "Übernahme";

    public static void MapEinsatz(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/einsatz").Berechtigung(PreiseBerechtigungen.EinsatzSehen);
        g.MapGet("", Suchen).Seitenweise<EinsatzpreisZeile>(Sortierung);
        g.MapPost("", Anlegen).Berechtigung(PreiseBerechtigungen.EinsatzAendern);
        g.MapPut("/{id:guid}", Berichtigen).Berechtigung(PreiseBerechtigungen.EinsatzAendern);
        g.MapDelete("/{id:guid}", Loeschen).Berechtigung(PreiseBerechtigungen.EinsatzAendern);
        g.MapGet("/{id:guid}/aenderungen", Aenderungen);
        g.MapGet("/uebernahme", async (PreiseDbContext db, IServiceProvider dienste, CancellationToken ct) => Results.Ok(await StandAsync(db, dienste, ct)));
        g.MapPost("/uebernahme", Uebernehmen).Berechtigung(PreiseBerechtigungen.EinsatzAendern).ZweiVerbindungen();
        g.MapPost("/uebernahme/{id:guid}/zuruecknehmen", Zuruecknehmen).Berechtigung(PreiseBerechtigungen.EinsatzAendern);
    }

    private static readonly Listensortierung<EinsatzpreisEintrag> Sortierung = new Listensortierung<EinsatzpreisEintrag>("material", z => z.Id)
        .Mit("material", z => z.Protokollschluessel)
        .Mit("gueltigAb", z => z.GueltigAb)
        .Mit("gueltigBis", z => z.GueltigBis, z => z.GueltigBis == null);

    /// <summary>Ohne <paramref name="stand"/> alles außer Abgelöstem: Abgelaufenes soll auffallen.</summary>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Listenstand? stand, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var heute = ListenEndpunkte.Heute();
        var alle = db.Einsatzpreise.AsNoTracking();
        // Der spätere Beginn löst den früheren ganz ab.
        var offen = alle.Where(z => !alle.Any(n => n.Schluessel == z.Schluessel && n.GueltigAb > z.GueltigAb && n.GueltigAb <= heute));
        var abfrage = stand switch
        {
            Listenstand.Abgeloest => alle.Where(z => alle.Any(n => n.Schluessel == z.Schluessel && n.GueltigAb > z.GueltigAb && n.GueltigAb <= heute)),
            Listenstand.Kuenftig => offen.Where(z => z.GueltigAb > heute),
            Listenstand.Abgelaufen => offen.Where(z => z.GueltigBis < heute),
            Listenstand.Gueltig => offen.Where(z => z.GueltigAb <= heute && (z.GueltigBis == null || z.GueltigBis >= heute)),
            _ => offen,
        };
        foreach (var wort in Suchtext.Woerter(anfrage.Suche))
        {
            abfrage = abfrage.Where(Suchfilter.InSpalte<EinsatzpreisEintrag>(wort, z => z.Suche));
        }
        var seite = await abfrage.SeiteAsync(alle, anfrage, Sortierung, q => q, ct);
        return Results.Ok(seite.Mit<EinsatzpreisZeile>(await ZeilenAsync(db, seite.Zeilen, dienste, ct)));
    }

    private static async Task<IReadOnlyList<EinsatzpreisZeile>> ZeilenAsync(PreiseDbContext db, IReadOnlyList<EinsatzpreisEintrag> satz, IServiceProvider dienste, CancellationToken ct)
    {
        var heute = ListenEndpunkte.Heute();
        var schluessel = satz.Select(z => z.Schluessel).Distinct().ToList();
        var beginne = (await db.Einsatzpreise.AsNoTracking().Where(z => schluessel.Contains(z.Schluessel)).Select(z => new { z.Schluessel, z.GueltigAb }).ToListAsync(ct)).ToLookup(z => z.Schluessel, z => z.GueltigAb);
        DateOnly? Naechster(EinsatzpreisEintrag z) => beginne[z.Schluessel].Where(ab => ab > z.GueltigAb).Select(ab => (DateOnly?)ab).Min();
        DateOnly? GiltBis(EinsatzpreisEintrag z) => Naechster(z)?.AddDays(-1) is { } davor && !(z.GueltigBis < davor) ? davor : z.GueltigBis;
        var nummern = satz.Select(z => z.Artikel).OfType<string>().Distinct().ToList();
        var artikel = nummern.Count > 0 && dienste.GetService<IArtikelAuskunft>() is { } a ? (await a.LesenAsync(nummern, ct)).ToDictionary(x => x.Nummer, x => x.Bezeichnung) : [];
        var stoffe = await StoffeAsync([.. satz.Select(z => z.Werkstoff).OfType<string>().Distinct()], dienste, ct);
        return [.. satz.Select(z => new EinsatzpreisZeile(z.Id, z.Protokollschluessel, z.Artikel is { } n ? artikel.GetValueOrDefault(n) : stoffe.GetValueOrDefault(z.Werkstoff!), z.Artikel, z.Werkstoff, z.Sorte, z.Form,
            z.DickeVon, z.DickeBis, z.Einheit, z.Preismenge, z.Preis, z.GueltigAb, z.GueltigBis, GiltBis(z),
            Listenregeln.Stand(Listenstatus.Freigegeben, z.GueltigAb, z.GueltigBis, Naechster(z) <= heute, heute), z.Bemerkung, z.LaufId is not null, z.GeaendertVon, z.GeaendertAm, z.Version))];
    }

    private static async Task<Dictionary<string, string>> StoffeAsync(IReadOnlyCollection<string> nummern, IServiceProvider dienste, CancellationToken ct) =>
        nummern.Count > 0 && dienste.GetService<IWerkstoffAuskunft>() is { } w ? (await w.LesenAsync(nummern, ct)).ToDictionary(x => x.Nummer, x => x.Bezeichnung) : [];

    private static async Task<IResult> Anlegen(EinsatzpreisEingabe e, PreiseDbContext db, IServiceProvider dienste, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        if (await NochAltwerteAsync(dienste, ct) is { } gesperrt)
        {
            return gesperrt;
        }
        var fehler = new Dictionary<string, string>();
        var (nummer, werkstoff) = (Listenregeln.Leer(e.Artikel), Listenregeln.Leer(e.Werkstoff));
        if (nummer is not null && dienste.GetService<IArtikelAuskunft>() is { } artikelstamm && (await artikelstamm.LesenAsync([nummer], ct)).Count == 0)
        {
            fehler["artikel"] = $"Den Artikel {nummer} gibt es nicht.";
        }
        if (werkstoff is not null && dienste.GetService<IWerkstoffAuskunft>() is { } stamm && (await stamm.LesenAsync([werkstoff], ct)).Count == 0)
        {
            fehler["werkstoff"] = $"Den Werkstoff {werkstoff} gibt es nicht.";
        }
        var zeile = new Einsatzpreiszeile(nummer, werkstoff is null ? null : new(werkstoff, Listenregeln.Leer(e.Sorte), Listenregeln.Leer(e.Form), Kurz(e.DickeVon), Kurz(e.DickeBis)), Listenregeln.Leer(e.Einheit)?.ToUpperInvariant() ?? "KG",
            Listenregeln.Kurz(e.Preismenge ?? 1m), Listenregeln.Kurz(e.Preis ?? 0m), e.GueltigAb ?? ListenEndpunkte.Heute(), e.GueltigBis);
        var andere = zeile.Gruppe is null ? [] : (await db.Einsatzpreise.AsNoTracking().Where(z => z.Werkstoff == werkstoff && (z.DickeVon != null || z.DickeBis != null)).ToListAsync(ct)).ConvertAll(z => z.ZuDomain());
        foreach (var (feld, text) in Einsatzregeln.Pruefe(zeile, Listenregeln.Leer(e.Bemerkung), andere))
        {
            fehler.TryAdd(feld, text);
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var neu = EinsatzpreisEintrag.Aus(zeile, Listenregeln.Leer(e.Bemerkung), benutzer.Name);
        db.Einsatzpreise.Add(neu);
        return await Antworten.SichernAsync(db, Was, "gueltigAb", $"Für {zeile.Material} gibt es schon einen Preis ab {Preistext.Tag(zeile.GueltigAb)}. Diesen berichtigen oder ein anderes Datum wählen.", ct)
            ?? Results.Created($"/api/preise/einsatz/{neu.Id}", (await ZeilenAsync(db, [neu], dienste, ct))[0]);
    }

    private static decimal? Kurz(decimal? wert) => wert is { } w ? Listenregeln.Kurz(w) : null;

    /// <summary>Solange die Altwerte gelten, gibt es hier nichts zu pflegen: Sonst wären es zwei Wahrheiten.</summary>
    private static async Task<IResult?> NochAltwerteAsync(IServiceProvider dienste, CancellationToken ct) =>
        await dienste.GetRequiredService<IEinsatzpreisAuskunft>().FuehrtAsync(ct) ? null
            : Antworten.InVerwendung("Materialpreise", "Noch gelten die bisherigen Richtpreise. Erst übernehmen, dann hier pflegen.", "noch nicht übernommen");

    /// <summary>Tippfehler in Preis, Einheit, Ende oder Bemerkung. Für einen neuen Preis eine neue Zeile mit späterem Beginn anlegen.</summary>
    private static async Task<IResult> Berichtigen(Guid id, EinsatzpreisEingabe e, PreiseDbContext db, IServiceProvider dienste, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        if (await db.Einsatzpreise.FirstOrDefaultAsync(z => z.Id == id, ct) is not { } z)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (z.Version != e.Version)
        {
            return Antworten.Konflikt(Was, z.Version);
        }
        var neu = z.ZuDomain() with
        {
            Einheit = Listenregeln.Leer(e.Einheit)?.ToUpperInvariant() ?? z.Einheit,
            Preismenge = Listenregeln.Kurz(e.Preismenge ?? z.Preismenge),
            Preis = Listenregeln.Kurz(e.Preis ?? 0m),
            GueltigBis = e.GueltigBis,
        };
        var bemerkung = Listenregeln.Leer(e.Bemerkung);
        var fehler = Einsatzregeln.Pruefe(neu, bemerkung, []);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        (z.Einheit, z.Preismenge, z.Preis, z.GueltigBis, z.Bemerkung, z.GeaendertVon, z.GeaendertAm) = (neu.Einheit, neu.Preismenge, neu.Preis, neu.GueltigBis, bemerkung, benutzer.Name, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, z, e.Version);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok((await ZeilenAsync(db, [z], dienste, ct))[0]);
    }

    private static async Task<IResult> Loeschen(Guid id, int version, PreiseDbContext db, CancellationToken ct)
    {
        if (await db.Einsatzpreise.FirstOrDefaultAsync(z => z.Id == id, ct) is not { } z)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (z.Version != version)
        {
            return Antworten.Konflikt(Was, z.Version);
        }
        db.Einsatzpreise.Remove(z);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.NoContent();
    }

    /// <summary>Protokoll des Materials über alle seine Preise, nicht nur dieser Zeile.</summary>
    private static async Task<IResult> Aenderungen(Guid id, PreiseDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Einsatzpreise.Where(z => z.Id == id).Select(z => z.Protokollschluessel).FirstOrDefaultAsync(ct) is { } material
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, material), rechte, ct))
            : Antworten.NichtGefunden(Was, id);

    // ---- Übernahme der Altwerte ----

    private static async Task<Uebernahmestand> StandAsync(PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Einsatzuebernahmen.AsNoTracking().FirstOrDefaultAsync(l => l.ZurueckgenommenAm == null, ct) is { } lauf)
        {
            return new(false, lauf.Quelle, [], new(lauf.Id, lauf.Quelle, lauf.Anzahl, lauf.ErstelltVon, lauf.ErstelltAm, await GesperrtAsync(db, lauf, ct), lauf.Version));
        }
        var alt = await EinsatzpreisAuskunft.AltwerteAsync(dienste.GetServices<IEinsatzpreisVorlaeufer>(), ct);
        var stoffe = await StoffeAsync([.. alt.Select(x => x.Wert.Werkstoff).Distinct()], dienste, ct);
        return new(alt.Count > 0, alt.Count > 0 ? alt[0].Quelle : null,
            [.. alt.Select(x => x.Wert).OrderBy(x => x.Werkstoff, StringComparer.Ordinal).Select(x => new Uebernahmezeile(x.Werkstoff, stoffe.GetValueOrDefault(x.Werkstoff), Listenregeln.Kurz(x.Preis), x.Einheit, x.Stand, stoffe.ContainsKey(x.Werkstoff)))], null);
    }

    private static async Task<string?> GesperrtAsync(PreiseDbContext db, EinsatzuebernahmeEintrag lauf, CancellationToken ct)
    {
        var unberuehrt = await db.Einsatzpreise.CountAsync(z => z.LaufId == lauf.Id && z.Version == 1, ct);
        return unberuehrt == lauf.Anzahl && !await db.Einsatzpreise.AnyAsync(z => z.LaufId != lauf.Id, ct) ? null
            : "Seit der Übernahme wurden Materialpreise geändert, ergänzt oder gelöscht. Beim Zurücknehmen gingen sie verloren.";
    }

    private static async Task<IResult> Uebernehmen(Uebernahmeauftrag e, PreiseDbContext db, IServiceProvider dienste, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperreAsync(db, ct);
        var alt = (await EinsatzpreisAuskunft.AltwerteAsync(dienste.GetServices<IEinsatzpreisVorlaeufer>(), ct)).ToList();
        if (alt.Count == 0 || await db.Einsatzuebernahmen.AnyAsync(l => l.ZurueckgenommenAm == null, ct))
        {
            return Antworten.InVerwendung(Wasuebernahme, "Die Materialpreise stehen schon hier. Seite neu laden.", "nicht nötig");
        }
        static (string, decimal, DateOnly) Wert(string werkstoff, decimal preis, DateOnly stand) => (werkstoff, preis, stand);
        var gesehen = (e.Zeilen ?? []).OfType<Uebernahmewert>().Select(z => Wert(z.Werkstoff, z.Preis, z.Stand)).ToHashSet();
        if (gesehen.Count != alt.Count || !alt.TrueForAll(x => gesehen.Contains(Wert(x.Wert.Werkstoff, x.Wert.Preis, x.Wert.Stand))))
        {
            return Antworten.InVerwendung(Wasuebernahme, "Die Richtpreise haben sich seit der Vorschau geändert. Neu laden und noch einmal prüfen.", "nicht ausgeführt");
        }
        var wer = benutzer.Name;
        var lauf = new EinsatzuebernahmeEintrag { Id = Guid.CreateVersion7(), Quelle = alt[0].Quelle, Anzahl = alt.Count, ErstelltVon = wer, ErstelltAm = DateTimeOffset.UtcNow, Version = 1 };
        db.Einsatzuebernahmen.Add(lauf);
        foreach (var (quelle, w) in alt)
        {
            var z = EinsatzpreisEintrag.Aus(new(null, new(w.Werkstoff), w.Einheit, 1m, Listenregeln.Kurz(w.Preis), w.Stand), $"Übernommen aus {quelle}", wer);
            z.LaufId = lauf.Id;
            db.Einsatzpreise.Add(z);
        }
        if (await Antworten.SichernAsync(db, Wasuebernahme, "zeilen", "Zwei Werkstoffe unterscheiden sich nur in der Schreibweise. Einen davon vorher löschen.", ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(await StandAsync(db, dienste, ct));
    }

    private static async Task<IResult> Zuruecknehmen(Guid id, Ruecknahme e, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperreAsync(db, ct);
        if (await db.Einsatzuebernahmen.FirstOrDefaultAsync(l => l.Id == id, ct) is not { } lauf)
        {
            return Antworten.NichtGefunden(Wasuebernahme, id);
        }
        if (lauf.Version != e.Version || lauf.ZurueckgenommenAm is not null)
        {
            return Antworten.Konflikt(Wasuebernahme, lauf.Version);
        }
        if (await GesperrtAsync(db, lauf, ct) is { } grund)
        {
            return Antworten.InVerwendung(Wasuebernahme, grund, "nicht zurückgenommen");
        }
        db.Einsatzpreise.RemoveRange(await db.Einsatzpreise.Where(z => z.LaufId == id).ToListAsync(ct));
        lauf.ZurueckgenommenAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, lauf, e.Version);
        if (await Antworten.SichernAsync(db, Wasuebernahme, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(await StandAsync(db, dienste, ct));
    }

    /// <summary>Zwei gleichzeitige Läufe nacheinander.</summary>
    private static Task<int> SperreAsync(PreiseDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantFuerFilter, "einsatz")}, 0))", ct);
}
