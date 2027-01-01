using System.Linq.Expressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Suche;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Schalter der Liste; ein Prüfmittel kann unter mehreren stehen.</summary>
internal enum Listenzustand
{
    Ueberfaellig,
    BaldFaellig,

    /// <summary>Auch verlorene.</summary>
    Gesperrt,
    Ungeprueft,

    /// <summary>Eine Kalibrierung ist eingetragen und wartet auf ihre Bewertung.</summary>
    Bewerten,
    Unvollstaendig,
    Ausgemustert,
}

/// <summary>Liste und Fälligkeit (PM05), seitenweise vom Server.</summary>
internal static class Pruefmittelliste
{
    public static readonly Listensortierung<PruefmittelEintrag> Sortierung = new Listensortierung<PruefmittelEintrag>("faelligAm", p => p.Id)
        .Mit("nummer", p => p.Nummer)
        .Mit("bezeichnung", p => p.Bezeichnung, gleichstand: q => q.ThenBy(p => p.Nummer))
        // Fristen enden am Monatsende: Gleichstand ist hier der Normalfall.
        .Mit("faelligAm", p => p.FaelligAm, p => p.FaelligAm == null, q => q.ThenBy(p => p.Nummer));

    /// <param name="zustand">Ohne Angabe alle außer ausgemusterten.</param>
    /// <param name="bis">Fällig bis zu diesem Tag einschließlich.</param>
    public static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Listenzustand? zustand, string? typ, string? arbeitsplatz, DateOnly? bis, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        var vorlauf = (await dienst.EinstellungAsync(ct)).VorlaufTage;
        var heute = dienst.Heute;
        var alle = db.Pruefmittel.AsNoTracking();
        var bestand = alle.Where(p => p.Status != Pruefmittelstatus.Ausgemustert);
        var nummern = anfrage.NurNummern;
        var auswahl = nummern.Count > 0 ? alle.Where(p => nummern.Contains(p.Nummer)) : zustand == Listenzustand.Ausgemustert ? alle.Where(p => p.Status == Pruefmittelstatus.Ausgemustert) : bestand;
        var abfrage = zustand is { } z && z != Listenzustand.Ausgemustert ? In(db, auswahl, z, heute, vorlauf) : auswahl;
        abfrage = Pruefmittelregeln.Leer(typ) is { } t ? abfrage.Where(p => p.Typ == t) : abfrage;
        abfrage = Pruefmittelregeln.Leer(arbeitsplatz) is { } a ? abfrage.Where(p => p.Arbeitsplatz == a) : abfrage;
        abfrage = bis is { } tag ? abfrage.Where(p => p.FaelligAm <= tag) : abfrage;
        Task<Listenseite<PruefmittelEintrag>> SeiteAsync(IQueryable<PruefmittelEintrag> gesucht) => gesucht.SeiteAsync(auswahl, anfrage, Sortierung, q => q, ct);
        var seite = await SeiteAsync(Gesucht(abfrage, anfrage.Suche));
        var aehnlich = seite.Treffer == 0 && Aehnlichsuche.Moeglich(anfrage.Suche) && !await Gesucht(alle, anfrage.Suche).AnyAsync(ct);
        if (aehnlich)
        {
            seite = await Aehnlichsuche.MitSchwelleAsync(db, () => SeiteAsync(Gesucht(abfrage, anfrage.Suche, aehnlich: true)), ct);
        }
        var ids = seite.Zeilen.Select(p => p.Id).ToList();
        var erfasst = (await db.Vorgaenge.AsNoTracking().Where(v => v.Status == Vorgangsstatus.Erfasst && ids.Contains(v.PruefmittelId)).Select(v => new { v.PruefmittelId, v.Nummer }).ToListAsync(ct)).GroupBy(v => v.PruefmittelId).ToDictionary(g => g.Key, g => g.Max(v => v.Nummer));
        var mitPunkten = (await db.Pruefmittel.AsNoTracking().Where(p => ids.Contains(p.Id) && p.Messpunkte.Count > 0).Select(p => p.Id).ToListAsync(ct)).ToHashSet();
        var typen = (await dienst.TypenAsync(ct)).ToDictionary(x => x.Schluessel, x => x.Bezeichnung, StringComparer.Ordinal);
        var zahlen = new Dictionary<string, int>();
        foreach (var w in Enum.GetValues<Listenzustand>().Where(w => w != Listenzustand.Ausgemustert))
        {
            zahlen[w.ToString()] = await In(db, bestand, w, heute, vorlauf).CountAsync(ct);
        }
        return Results.Ok(new Pruefmittelseite([.. seite.Zeilen.Select(p =>
        {
            var hindernis = Pruefmittelregeln.Hindernis(p.Stand, heute);
            return new Pruefmittelzeile(p.Nummer, p.Version, p.Bezeichnung, p.Typ is { } s ? typen.GetValueOrDefault(s, s) : null, p.Klasse, p.Status, p.Seriennummer, p.Arbeitsplatz ?? p.Standort, p.FaelligAm, Pruefmittelregeln.Frist(p.FaelligAm, heute, vorlauf), hindernis is null, hindernis,
                p.GeltendBis, Pruefmitteldienst.Fehlt(p, mitPunkten.Contains(p.Id)), erfasst.GetValueOrDefault(p.Id));
        })], seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse, aehnlich && seite.Treffer > 0, zahlen));
    }

    /// <summary>Verlorenes ist nicht fällig: Kalibrieren kann es niemand.</summary>
    private static IQueryable<PruefmittelEintrag> In(PruefmittelDbContext db, IQueryable<PruefmittelEintrag> q, Listenzustand zustand, DateOnly heute, int vorlauf)
    {
        var grenze = heute.AddDays(vorlauf);
        return zustand switch
        {
            Listenzustand.Ueberfaellig => q.Where(p => p.FaelligAm < heute && p.Status != Pruefmittelstatus.Verloren),
            Listenzustand.BaldFaellig => q.Where(p => p.FaelligAm >= heute && p.FaelligAm <= grenze && p.Status != Pruefmittelstatus.Verloren),
            Listenzustand.Gesperrt => q.Where(p => p.Status == Pruefmittelstatus.Gesperrt || p.Status == Pruefmittelstatus.Verloren),
            Listenzustand.Ungeprueft => q.Where(p => p.Status == Pruefmittelstatus.Ungeprueft),
            Listenzustand.Bewerten => q.Where(p => db.Vorgaenge.Any(v => v.PruefmittelId == p.Id && v.Status == Vorgangsstatus.Erfasst)),
            _ => q.Where(p => p.Typ == null || p.Seriennummer == null || (p.IntervallMonate == null && p.Klasse != Pruefmittelklasse.Hilfsmittel) || (p.Weg == Kalibrierweg.Intern && p.Messpunkte.Count == 0)),
        };
    }

    /// <summary>Alle Wörter als Bedingungen an derselben Zeile: So beginnt der Plan beim seltensten Wort.</summary>
    public static IQueryable<PruefmittelEintrag> Gesucht(IQueryable<PruefmittelEintrag> abfrage, string? suche, bool aehnlich = false)
    {
        Expression<Func<PruefmittelEintrag, string>> spalte = p => p.Suche;
        return Suchtext.Woerter(suche).Aggregate(abfrage, (q, wort) => q.Where(aehnlich ? Aehnlichsuche.InSpalte(wort, spalte) : Suchfilter.MitNummern(wort, spalte)));
    }
}
