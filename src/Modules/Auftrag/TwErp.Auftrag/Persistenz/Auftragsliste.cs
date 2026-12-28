using System.Linq.Expressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Contracts;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Arbeitsliste VA05: eine Zeile je Auftrag, seitenweise vom Server.</summary>
internal static class Auftragsliste
{
    /// <summary>So weit zurück zeigt VA01 angenommene Angebote ohne Auftrag.</summary>
    private const int AngeboteMonate = 12;
    private const int AngeboteMax = 200;

    /// <summary>Netto ist nicht sortierbar: Die Reihenfolge verriete die Werte auch dem, der sie nicht sehen darf.</summary>
    public static readonly Listensortierung<AuftragEintrag> Sortierung = new Listensortierung<AuftragEintrag>("-nummer", a => a.Id)
        .Mit("nummer", a => a.Nummer)
        .Mit("kunde", a => a.Kunde)
        .Mit("bestellnummer", a => a.Bestellnummer, a => a.Bestellnummer == null)
        .Mit("eingang", a => a.Eingang)
        .Mit("termin", a => a.Einteilungen.Min(t => t.BestaetigterTermin), a => !a.Einteilungen.Any(t => t.BestaetigterTermin != null))
        .Mit("wunschtermin", a => a.Einteilungen.Min(t => t.Wunschtermin), a => !a.Einteilungen.Any(t => t.Wunschtermin != null))
        .Mit("geaendertAm", a => a.GeaendertAm);

    /// <param name="status">Ohne Angabe alle, die noch laufen.</param>
    /// <param name="wartetAuf">Bei wem der Auftrag liegt.</param>
    /// <param name="meine">Nur Aufträge, die der Benutzer betreut.</param>
    public static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Auftragsstatus? status, Wartestelle? wartetAuf, bool? meine, string? kunde, AuftragDbContext db, Auftragspreise preise, Termindienst termine,
        IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        var alle = db.Auftraege.AsNoTracking();
        var nummern = anfrage.NurNummern;
        var abfrage = nummern.Count > 0 ? alle.Where(a => nummern.Contains(a.Nummer))
            : status is { } s ? alle.Where(a => a.Status == s) : alle.Where(a => a.Status != Auftragsstatus.Abgeschlossen && a.Status != Auftragsstatus.Storniert);
        var brauchtTermin = BrauchtTermin(await termine.EinstellungAsync(ct), Auftragsdienst.Heute());
        var erfasst = abfrage.Where(a => a.Status == Auftragsstatus.Erfasst);
        abfrage = wartetAuf switch
        {
            Wartestelle.Arbeitsvorbereitung => erfasst.Where(brauchtTermin),
            Wartestelle.Freigabe => erfasst.Where(Nicht(brauchtTermin)).Where(a => a.Freigabepflichtig),
            Wartestelle.Vertrieb => abfrage.Where(Nicht(brauchtTermin)).Where(a => (a.Status == Auftragsstatus.Erfasst && !a.Freigabepflichtig)
                || (a.Status == Auftragsstatus.Bestaetigt && !a.Bestaetigungen.Any(b => b.VersendetAm != null))),
            _ => abfrage,
        };
        if (meine == true)
        {
            var ich = benutzer.Id;
            abfrage = abfrage.Where(a => a.BetreuerId == ich);
        }
        if (Auftragsregeln.Leer(kunde) is { } k)
        {
            var kunden = await preise.NummernAsync(k, ct);
            abfrage = abfrage.Where(a => kunden.Contains(a.Partner));
        }
        foreach (var wort in Suchtext.Woerter(anfrage.Suche))
        {
            abfrage = abfrage.Where(Suchfilter.InSpalte<AuftragEintrag>(wort, a => a.Suche));
        }
        var seite = await abfrage.SeiteAsync(alle, anfrage, Sortierung, q => q.Select(a => new AuftragZeile(a.Nummer, a.Kunde, a.Partner, a.Bestellnummer, a.Eingang, a.Status,
            a.Status == Auftragsstatus.Erfasst ? a.Freigabepflichtig ? Wartestelle.Freigabe : Wartestelle.Vertrieb
                : a.Status == Auftragsstatus.Bestaetigt && !a.Bestaetigungen.Any(b => b.VersendetAm != null) ? Wartestelle.Vertrieb : null,
            a.Einteilungen.Min(t => t.BestaetigterTermin), a.Einteilungen.Min(t => t.Wunschtermin), a.Positionen.Count, a.Einteilungen.Count(t => t.BestaetigterTermin == null), a.Netto, a.Waehrung, a.Betreuer, a.Angebot,
            a.GeaendertAm)), ct);
        var gezeigt = seite.Zeilen.Where(z => z.Status == Auftragsstatus.Erfasst).Select(z => z.Nummer).ToList();
        var beiAv = gezeigt.Count == 0 ? [] : await db.Auftraege.AsNoTracking().Where(a => gezeigt.Contains(a.Nummer)).Where(brauchtTermin).Select(a => a.Nummer).ToListAsync(ct);
        return Results.Ok(beiAv.Count == 0 ? seite : seite.Mit<AuftragZeile>([.. seite.Zeilen.Select(z => beiAv.Contains(z.Nummer) ? z with { WartetAuf = Wartestelle.Arbeitsvorbereitung } : z)]));
    }

    /// <summary>Eine Lieferung hat keinen gültigen Termin, und der Vertrieb kann ihn mit der Bestätigung nicht selbst zusagen. Dieselbe Regel wie in <see cref="Auftragspruefung"/>.</summary>
    private static Expression<Func<AuftragEintrag, bool>> BrauchtTermin(EinstellungEintrag e, DateOnly heute)
    {
        Auftragspositionsart[] arten = Enum.GetValues<Auftragspositionsart>(), selbst = [.. arten.Where(e.Selbst)], vorgabe = [.. arten.Where(x => e.Lieferzeit(x) is not null)];
        return a => a.Einteilungen.Any(t => t.BestaetigterTermin < heute || (t.BestaetigterTermin == null && a.Positionen.Any(p => p.Id == t.PositionId
            && !(p.Beistellung && p.Materialeingang == null ? p.LieferzeitAt != null : selbst.Contains(p.Art) && (p.LieferzeitAt != null || vorgabe.Contains(p.Art))))));
    }

    private static Expression<Func<T, bool>> Nicht<T>(Expression<Func<T, bool>> x) => Expression.Lambda<Func<T, bool>>(Expression.Not(x.Body), x.Parameters);

    /// <summary>Angenommene Angebote, zu denen es noch keinen Auftrag gibt.</summary>
    public static async Task<IResult> OhneAuftrag(AuftragDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IAngebotAuskunft>() is not { } angebote)
        {
            return Results.Ok(Array.Empty<Angebotsannahme>());
        }
        var angenommen = await angebote.AngenommeneAsync(Auftragsdienst.Heute().AddMonths(-AngeboteMonate), AngeboteMax, ct);
        var nummern = angenommen.Select(a => a.Nummer).ToList();
        var erledigt = await db.Auftraege.AsNoTracking().Where(a => a.Angebot != null && nummern.Contains(a.Angebot) && a.Status != Auftragsstatus.Storniert).Select(a => a.Angebot!).ToListAsync(ct);
        return Results.Ok(angenommen.Where(a => !erledigt.Contains(a.Nummer)));
    }
}
