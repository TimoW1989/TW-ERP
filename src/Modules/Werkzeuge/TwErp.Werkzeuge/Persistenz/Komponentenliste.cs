using System.Linq.Expressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Werkzeuge.Contracts;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Schalter der Liste; eine Komponente kann unter mehreren stehen.</summary>
internal enum Komponentenzustand
{
    /// <summary>Meldebestand erreicht und noch nicht bestellt.</summary>
    Nachbestellen,
    ZumSchleifen,
    BeimSchleifer,
    Gesperrt,
}

/// <summary>Bestand und Suche (WZ05), seitenweise vom Server.</summary>
internal static class Komponentenliste
{
    public static readonly Listensortierung<KomponenteEintrag> Sortierung = new Listensortierung<KomponenteEintrag>("nummer", k => k.Id)
        .Mit("nummer", k => k.Nummer)
        .Mit("bezeichnung", k => k.Bezeichnung, gleichstand: q => q.ThenBy(k => k.Nummer))
        .Mit("bestandNeu", k => k.BestandNeu, gleichstand: q => q.ThenBy(k => k.Nummer));

    /// <param name="zustand">Ohne Angabe alle außer gesperrten.</param>
    /// <param name="lagerort">Samt allem darunter.</param>
    /// <param name="durchmesser">Schneidendurchmesser in mm, genau.</param>
    public static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Komponentenzustand? zustand, string? klasse, Guid? lagerort, decimal? durchmesser, WerkzeugeDbContext db, Werkzeugdienst dienst, IBerechtigungen rechte, CancellationToken ct)
    {
        var alle = db.Komponenten.AsNoTracking();
        var nummern = anfrage.NurNummern;
        var auswahl = nummern.Count > 0 ? alle.Where(k => nummern.Contains(k.Nummer)) : alle.Where(k => k.Gesperrt == (zustand == Komponentenzustand.Gesperrt));
        var abfrage = zustand is { } z && z != Komponentenzustand.Gesperrt ? In(db, auswahl, z) : auswahl;
        abfrage = string.IsNullOrWhiteSpace(klasse) ? abfrage : abfrage.Where(k => k.Klasse == klasse);
        if (lagerort is { } ort)
        {
            var orte = await UnterAsync(db, ort, ct);
            abfrage = abfrage.Where(k => db.Bestaende.Any(b => b.KomponenteId == k.Id && orte.Contains(b.LagerortId)));
        }
        abfrage = durchmesser is { } d ? abfrage.Where(k => k.Merkmale.Any(m => m.Kuerzel == "DC" && m.Zahl == d)) : abfrage;
        Task<Listenseite<KomponenteEintrag>> SeiteAsync(IQueryable<KomponenteEintrag> gesucht) => gesucht.SeiteAsync(auswahl, anfrage, Sortierung, q => q, ct);
        var einkauf = await rechte.HatAsync(WerkzeugeFeldrechte.PreisSehen, ct);
        var seite = await SeiteAsync(Gesucht(abfrage, anfrage.Suche, einkauf));
        var aehnlich = seite.Treffer == 0 && Aehnlichsuche.Moeglich(anfrage.Suche) && !await Gesucht(alle, anfrage.Suche, einkauf).AnyAsync(ct);
        if (aehnlich)
        {
            seite = await Aehnlichsuche.MitSchwelleAsync(db, () => SeiteAsync(Gesucht(abfrage, anfrage.Suche, einkauf, aehnlich: true)), ct);
        }
        var bestand = await dienst.BestandAsync([.. seite.Zeilen.Select(k => k.Id)], ct);
        var klassen = (await dienst.KlassenAsync(ct)).ToDictionary(k => k.Schluessel, k => k.Bezeichnung, StringComparer.Ordinal);
        var zahlen = new Dictionary<string, int>();
        foreach (var w in Enum.GetValues<Komponentenzustand>().Where(w => w != Komponentenzustand.Gesperrt))
        {
            zahlen[w.ToString()] = await In(db, alle.Where(k => !k.Gesperrt), w).CountAsync(ct);
        }
        return Results.Ok(new Komponentenseite([.. seite.Zeilen.Select(k => new Komponentenzeile(k.Nummer, k.Version, k.Bezeichnung, klassen.GetValueOrDefault(k.Klasse, k.Klasse), k.Kurztext, k.Hersteller, k.Bestellnummer, k.BestandNeu, k.Meldebestand, k.Bestellt,
            Werkzeugdienst.Vorschlag(k) > 0, k.Gesperrt, [.. bestand[k.Id]]))], seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse, aehnlich && seite.Treffer > 0, zahlen));
    }

    /// <summary>Der Lagerort und alles darunter; der Baum hat höchstens drei Ebenen.</summary>
    public static async Task<List<Guid>> UnterAsync(WerkzeugeDbContext db, Guid ort, CancellationToken ct)
    {
        List<Guid> alle = [ort];
        for (var ebene = alle; ebene.Count > 0;)
        {
            var eltern = ebene;
            ebene = await db.Lagerorte.AsNoTracking().Where(l => l.ElternId != null && eltern.Contains(l.ElternId.Value)).Select(l => l.Id).ToListAsync(ct);
            alle.AddRange(ebene);
        }
        return alle;
    }

    /// <summary>Bestand samt Bestelltem hat den Meldebestand erreicht.</summary>
    public static IQueryable<KomponenteEintrag> Nachbestellen(IQueryable<KomponenteEintrag> q) => q.Where(k => !k.Gesperrt && k.Meldebestand != null && k.BestandNeu + k.Bestellt <= k.Meldebestand);

    private static IQueryable<KomponenteEintrag> In(WerkzeugeDbContext db, IQueryable<KomponenteEintrag> q, Komponentenzustand zustand) => zustand switch
    {
        Komponentenzustand.Nachbestellen => Nachbestellen(q),
        Komponentenzustand.ZumSchleifen => q.Where(k => db.Bestaende.Any(b => b.KomponenteId == k.Id && b.Zustand == Bestandszustand.ZumSchleifen)),
        Komponentenzustand.BeimSchleifer => q.Where(k => db.Bestaende.Any(b => b.KomponenteId == k.Id && b.Zustand == Bestandszustand.BeimSchleifer)),
        _ => q.Where(k => k.Gesperrt),
    };

    /// <summary>Alle Wörter als Bedingungen an derselben Zeile: So beginnt der Plan beim seltensten Wort.</summary>
    /// <param name="einkauf">Sucht auch im Lieferanten; nur für den, der ihn sehen darf, sonst verriete ihn die Trefferliste.</param>
    public static IQueryable<KomponenteEintrag> Gesucht(IQueryable<KomponenteEintrag> abfrage, string? suche, bool einkauf = false, bool aehnlich = false)
    {
        Expression<Func<KomponenteEintrag, string>> spalte = einkauf ? k => k.SucheEinkauf : k => k.Suche;
        return Suchtext.Woerter(suche).Aggregate(abfrage, (q, wort) => q.Where(aehnlich ? Aehnlichsuche.InSpalte(wort, spalte) : Suchfilter.MitNummern(wort, spalte)));
    }
}
