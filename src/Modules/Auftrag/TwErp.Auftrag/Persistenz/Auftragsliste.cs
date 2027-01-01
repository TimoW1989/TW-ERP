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
using TwErp.Partner.Contracts;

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
        .Mit("termin", a => a.Einteilungen.Where(t => !t.Erledigt).Min(t => t.BestaetigterTermin), a => !a.Einteilungen.Any(t => !t.Erledigt && t.BestaetigterTermin != null))
        .Mit("wunschtermin", a => a.Einteilungen.Where(t => !t.Erledigt).Min(t => t.Wunschtermin), a => !a.Einteilungen.Any(t => !t.Erledigt && t.Wunschtermin != null))
        .Mit("geaendertAm", a => a.GeaendertAm);

    /// <summary>Die jüngste Auftragsbestätigung ist noch nicht als versendet gemeldet; auch die über ein Storno.</summary>
    private static readonly Expression<Func<AuftragEintrag, bool>> Unversendet = a => a.Bestaetigungen.Any(b => b.VersendetAm == null && !a.Bestaetigungen.Any(c => c.Nummer > b.Nummer));

    /// <summary>Was noch läuft: nicht ganz geliefert oder storniert, oder der Kunde weiß noch nicht davon.</summary>
    private static readonly Expression<Func<AuftragEintrag, bool>> Laufend = a => (a.Status != Auftragsstatus.Abgeschlossen && a.Status != Auftragsstatus.Storniert && a.Status != Auftragsstatus.Geliefert)
        || a.Bestaetigungen.Any(b => b.VersendetAm == null && !a.Bestaetigungen.Any(c => c.Nummer > b.Nummer));

    /// <summary>Ein Rahmen läuft, bis er unterschrieben, versendet und aufgebraucht oder abgelaufen ist.</summary>
    private static IQueryable<AuftragEintrag> OhneFertigeRahmen(IQueryable<AuftragEintrag> abfrage, AuftragDbContext db)
    {
        var heute = Auftragsdienst.Heute();
        return abfrage.Where(a => a.Art != Auftragsart.Rahmen || a.Status == Auftragsstatus.Erfasst || a.Antraege.Any(x => x.Status == AenderungsantragEintrag.Offen) || a.Bestaetigungen.Any(b => b.VersendetAm == null && !a.Bestaetigungen.Any(c => c.Nummer > b.Nummer))
            || (a.LaufzeitBis >= heute && a.Positionen.Any(p => p.Status != Positionsstatus.Storniert && p.Art != Auftragspositionsart.Text && p.Art != Auftragspositionsart.Einmalkosten
                && p.Menge > db.Auftraege.Where(x => x.Rahmen == a.Nummer && x.Rahmenposition == p.Nummer && x.Status != Auftragsstatus.Storniert).SelectMany(x => x.Positionen)
                    .Where(y => y.Status != Positionsstatus.Storniert && y.Art != Auftragspositionsart.Text && y.Art != Auftragspositionsart.Einmalkosten).Sum(y => y.Menge))));
    }

    /// <param name="status">Ohne Angabe alle, die noch laufen.</param>
    /// <param name="art">Nur Aufträge, Rahmen oder Abrufe. Bei Rahmen ohne Status auch abgelaufene und ausgeschöpfte.</param>
    /// <param name="wartetAuf">Bei wem der Auftrag liegt.</param>
    /// <param name="meine">Nur Aufträge, die der Benutzer betreut.</param>
    /// <param name="von">Eingang ab diesem Tag, <paramref name="bis"/> einschließlich.</param>
    public static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Auftragsstatus? status, Auftragsart? art, Wartestelle? wartetAuf, bool? meine, string? kunde, DateOnly? von, DateOnly? bis, AuftragDbContext db, Auftragspreise preise,
        IAktuellerBenutzer benutzer, IBerechtigungen rechte, Auftragsdienst dienst, Klaerungsdienst klaerung, Rahmendienst rahmen, CancellationToken ct)
    {
        var alle = db.Auftraege.AsNoTracking();
        var nummern = anfrage.NurNummern;
        var abfrage = nummern.Count > 0 ? alle.Where(a => nummern.Contains(a.Nummer))
            : status is { } s ? alle.Where(a => a.Status == s)
            : art == Auftragsart.Rahmen ? alle.Where(a => a.Status != Auftragsstatus.Storniert) : OhneFertigeRahmen(alle.Where(Laufend), db);
        // „2 von 7“ zählt in der Liste der Rahmen nur Rahmen.
        var gesamt = alle;
        if (art is { } nur && nummern.Count == 0)
        {
            (abfrage, gesamt) = (abfrage.Where(a => a.Art == nur), alle.Where(a => a.Art == nur));
        }
        // Wo ein erfasster Auftrag liegt, sagen nur seine Klärungspunkte. Erfasste gibt es wenige; der Filter liest sie alle.
        Dictionary<string, Wartestelle> lage = [];
        async Task LesenAsync(IReadOnlyCollection<string>? welche)
        {
            var auftraege = await dienst.ErfassteAsync(welche, ct);
            var lagen = await klaerung.LagenAsync(auftraege, ct);
            lage = auftraege.ToDictionary(a => a.Nummer, a => lagen[a.Id].Wartet(a.WartetAufFreigabe));
        }
        if (wartetAuf is { } stelle)
        {
            await LesenAsync(null);
            var dort = lage.Where(x => x.Value == stelle).Select(x => x.Key).ToList();
            // Offene Anträge gibt es wenige; bei wem einer liegt, sagt dieselbe Regel wie am Auftrag.
            var antraege = (await db.Antraege.AsNoTracking().Where(x => x.Status == AenderungsantragEintrag.Offen).ToListAsync(ct)).Where(x => x.WartetAuf == stelle).Select(x => x.AuftragId).ToList();
            abfrage = stelle == Wartestelle.Vertrieb
                ? abfrage.Where(a => dort.Contains(a.Nummer) || antraege.Contains(a.Id) || db.Auftraege.Where(Unversendet).Any(x => x.Id == a.Id && !x.Antraege.Any(y => y.Status == AenderungsantragEintrag.Offen)))
                : abfrage.Where(a => dort.Contains(a.Nummer) || antraege.Contains(a.Id));
        }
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
        abfrage = abfrage.Where(a => (von == null || a.Eingang >= von) && (bis == null || a.Eingang <= bis));
        var besteller = await rechte.HatAsync(PartnerFeldrechte.AnsprechpartnerSehen, ct);
        Task<Listenseite<AuftragZeile>> SeiteAsync(IQueryable<AuftragEintrag> gesucht) => gesucht.SeiteAsync(gesamt, anfrage, Sortierung, q => q.Select(a => new AuftragZeile(a.Nummer, a.Kunde, a.Partner, a.Bestellnummer, a.Eingang, a.Status,
            a.Status == Auftragsstatus.Erfasst || a.Bestaetigungen.Any(b => b.VersendetAm == null && !a.Bestaetigungen.Any(c => c.Nummer > b.Nummer)) ? Wartestelle.Vertrieb : null,
            a.Einteilungen.Where(t => !t.Erledigt).Min(t => t.BestaetigterTermin), a.Einteilungen.Where(t => !t.Erledigt).Min(t => t.Wunschtermin), a.Positionen.Count, a.Einteilungen.Count(t => !t.Erledigt && t.BestaetigterTermin == null), a.Netto, a.Waehrung, a.Betreuer, a.Angebot,
            a.GeaendertAm, a.Einteilungen.Where(t => !t.Erledigt).Max(t => t.BestaetigterTermin), a.Einteilungen.Where(t => !t.Erledigt && t.BestaetigterTermin != null).Select(t => t.BestaetigterTermin).Distinct().Count(),
            a.Einteilungen.Where(t => !t.Erledigt).Max(t => t.Wunschtermin), a.Einteilungen.Where(t => !t.Erledigt && t.Wunschtermin != null).Select(t => t.Wunschtermin).Distinct().Count(),
            a.Halt || a.Positionen.Any(p => p.Halt), a.Antraege.Any(x => x.Status == AenderungsantragEintrag.Offen))
        { Art = a.Art, Rahmen = a.Rahmen, LaufzeitBis = a.LaufzeitBis }), ct);
        var seite = await SeiteAsync(Gesucht(abfrage, db, anfrage.Suche, besteller));
        // Erst wenn es das Wort in keinem Auftrag gibt: Sonst verdeckte „ähnlich“ einen genauen Treffer, den nur der Filter verbirgt.
        var aehnlich = seite.Treffer == 0 && Aehnlichsuche.Moeglich(anfrage.Suche) && !await Gesucht(alle, db, anfrage.Suche, besteller).AnyAsync(ct);
        if (aehnlich)
        {
            seite = await Aehnlichsuche.MitSchwelleAsync(db, () => SeiteAsync(Gesucht(abfrage, db, anfrage.Suche, besteller, aehnlich: true)), ct);
        }
        seite = await MitAntraegenAsync(seite, db, ct);
        seite = await MitEinzelterminenAsync(seite, db, ct);
        seite = await MitRestAsync(seite, db, rahmen, ct);
        var gezeigt = seite.Zeilen.Where(z => z.Status == Auftragsstatus.Erfasst).Select(z => z.Nummer).ToList();
        if (wartetAuf is null && gezeigt.Count > 0)
        {
            await LesenAsync(gezeigt);
        }
        return Results.Ok(new Auftragsseite([.. seite.Zeilen.Select(z => z.Status == Auftragsstatus.Erfasst && lage.TryGetValue(z.Nummer, out var bei) ? z with { WartetAuf = bei } : z)], seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse, aehnlich && seite.Treffer > 0));
    }

    private static async Task<Listenseite<AuftragZeile>> MitRestAsync(Listenseite<AuftragZeile> seite, AuftragDbContext db, Rahmendienst rahmen, CancellationToken ct)
    {
        var nummern = seite.Zeilen.Where(z => z.Art == Auftragsart.Rahmen).Select(z => z.Nummer).ToList();
        if (nummern.Count == 0)
        {
            return seite;
        }
        var staende = await rahmen.StaendeAsync(db.Auftraege.Where(a => nummern.Contains(a.Nummer)), ct);
        return seite.Mit<AuftragZeile>([.. seite.Zeilen.Select(z => staende.TryGetValue(z.Nummer, out var stand)
            ? z with { Rahmenstatus = stand.Status, Reste = [.. stand.Positionen.Where(p => !p.Storniert).Select(p => new Restmenge(p.Position, p.Bezeichnung, p.Menge, p.Rest, p.EinheitText))] } : z)]);
    }

    private static async Task<Listenseite<AuftragZeile>> MitAntraegenAsync(Listenseite<AuftragZeile> seite, AuftragDbContext db, CancellationToken ct)
    {
        var nummern = seite.Zeilen.Where(z => z.Aenderung).Select(z => z.Nummer).ToList();
        if (nummern.Count == 0)
        {
            return seite;
        }
        var bei = (await db.Auftraege.AsNoTracking().Where(a => nummern.Contains(a.Nummer)).SelectMany(a => a.Antraege.Where(x => x.Status == AenderungsantragEintrag.Offen), (a, x) => new { a.Nummer, Antrag = x }).ToListAsync(ct)).ToDictionary(x => x.Nummer, x => x.Antrag.WartetAuf);
        return seite.Mit<AuftragZeile>([.. seite.Zeilen.Select(z => bei.TryGetValue(z.Nummer, out var stelle) ? z with { WartetAuf = stelle } : z)]);
    }

    /// <summary>
    /// Jedes Wort steht im Kopf oder an einer Position. Die Treffer beider Tabellen kommen über ihren eigenen Index und werden vereinigt; ein ODER über beide läse jeden Auftrag.
    /// </summary>
    /// <param name="aehnlich">Verzeiht Mehrzahl und Tippfehler; nur in <see cref="Aehnlichsuche.MitSchwelleAsync"/>.</param>
    public static IQueryable<AuftragEintrag> Gesucht(IQueryable<AuftragEintrag> abfrage, AuftragDbContext db, string? suche, bool besteller, bool aehnlich = false)
    {
        Expression<Func<T, bool>> In<T>(string wort, Expression<Func<T, string>> spalte) => aehnlich ? Aehnlichsuche.InSpalte(wort, spalte) : Suchfilter.MitNummern(wort, spalte);
        foreach (var wort in Suchtext.Woerter(suche))
        {
            var treffer = db.Auftraege.Where(In<AuftragEintrag>(wort, a => a.Suche)).Select(a => a.Id)
                .Union(db.Positionen.Where(In<PositionEintrag>(wort, p => p.Suche)).Select(p => p.AuftragId));
            treffer = treffer.Union(db.Auftraege.Where(In<AuftragEintrag>(wort, a => a.Abrufsuche)).Select(a => a.Id));
            if (besteller)
            {
                treffer = treffer.Union(db.Auftraege.Where(Suchfilter.InSpalte<AuftragEintrag>(wort, a => a.Bestellersuche)).Select(a => a.Id));
            }
            abfrage = abfrage.Where(a => treffer.Contains(a.Id));
        }
        return abfrage;
    }

    /// <summary>„Wo bleibt mein Auftrag?“ braucht bei mehreren Terminen den der Position, nicht den frühesten.</summary>
    private static async Task<Listenseite<AuftragZeile>> MitEinzelterminenAsync(Listenseite<AuftragZeile> seite, AuftragDbContext db, CancellationToken ct)
    {
        var nummern = seite.Zeilen.Where(z => z.Verschieden).Select(z => z.Nummer).ToList();
        if (nummern.Count == 0)
        {
            return seite;
        }
        var termine = (await (from t in db.Einteilungen.AsNoTracking()
                              join p in db.Positionen on t.PositionId equals p.Id
                              join a in db.Auftraege on t.AuftragId equals a.Id
                              where nummern.Contains(a.Nummer) && !t.Erledigt
                              orderby p.Nummer, t.Nummer
                              select new { a.Nummer, Termin = new Einzeltermin(p.Nummer, p.Bezeichnung, t.BestaetigterTermin, t.Wunschtermin, db.Einteilungen.Count(y => y.PositionId == p.Id && !y.Erledigt) > 1 ? t.Menge : null) }).ToListAsync(ct)).ToLookup(x => x.Nummer, x => x.Termin);
        return seite.Mit<AuftragZeile>([.. seite.Zeilen.Select(z => z.Verschieden ? z with { Einzeltermine = [.. termine[z.Nummer]] } : z)]);
    }

    /// <summary>Angenommene Angebote, zu denen es noch keinen Auftrag gibt.</summary>
    public static async Task<IResult> OhneAuftrag(AuftragDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IAngebotAuskunft>() is not { } angebote)
        {
            return Results.Ok(Array.Empty<Angebotsannahme>());
        }
        var angenommen = await angebote.AngenommeneAsync(Auftragsdienst.Heute().AddMonths(-AngeboteMonate), AngeboteMax, ct);
        var nummern = angenommen.Select(a => a.Nummer).ToList();
        var erledigt = await db.Auftraege.AsNoTracking().Where(a => a.Angebot != null && nummern.Contains(a.Angebot)).Select(a => new { Angebot = a.Angebot!, a.Angebotsbestellung }).ToListAsync(ct);
        return Results.Ok(angenommen.Where(a => !erledigt.Exists(x => x.Angebot == a.Nummer && x.Angebotsbestellung == a.Bestellung)));
    }
}
