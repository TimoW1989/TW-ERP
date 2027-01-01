using System.Linq.Expressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Woran ein Auftrag wartet.</summary>
internal enum Wartet
{
    Freigabe,
    Halt,
    Kundenaenderung,
    Index,
    Ueberfaellig,
}

/// <summary>Arbeitsliste CO05, seitenweise vom Server.</summary>
internal static class Auftragsliste
{
    /// <summary>Kunde ist nicht sortierbar: Die Reihenfolge verriete ihn auch dem, der ihn nicht sehen darf.</summary>
    public static readonly Listensortierung<FertigungsauftragEintrag> Sortierung = new Listensortierung<FertigungsauftragEintrag>("endtermin", a => a.Id)
        .Mit("nummer", a => a.Nummer)
        .Mit("bezeichnung", a => a.Bezeichnung)
        .Mit("artikel", a => a.Artikel, a => a.Artikel == null)
        .Mit("menge", a => a.Menge)
        .Mit("endtermin", a => a.Endtermin, a => a.Endtermin == null);

    private static readonly Expression<Func<FertigungsauftragEintrag, bool>> Offen = a => a.Status != Fertigungsstatus.Abgeschlossen && a.Status != Fertigungsstatus.Abgebrochen;

    /// <summary>Der Endtermin liegt vor heute, und es ist noch zu fertigen. Die einzige Regel dafür, in der Datenbank und für geladene Zeilen.</summary>
    public static Expression<Func<FertigungsauftragEintrag, bool>> Ueberfaellig(DateOnly heute) =>
        a => a.Endtermin < heute && (a.Status == Fertigungsstatus.Angelegt || a.Status == Fertigungsstatus.Freigegeben || a.Status == Fertigungsstatus.InArbeit);

    /// <param name="status">Ohne Angabe alle, an denen noch etwas zu tun ist.</param>
    /// <param name="bis">Endtermin bis zu diesem Tag einschließlich.</param>
    /// <param name="gruppe">Hat bei dieser Arbeitsplatzgruppe noch etwas offen.</param>
    public static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Fertigungsstatus? status, Wartet? wartetAuf, DateOnly? bis, string? gruppe, FertigungDbContext db, Fertigungsdienst dienst, IBerechtigungen rechte, CancellationToken ct)
    {
        var alle = db.Fertigungsauftraege.AsNoTracking();
        var ueberfaellig = Ueberfaellig(dienst.Heute);
        var nummern = anfrage.NurNummern;
        var abfrage = nummern.Count > 0 ? alle.Where(a => nummern.Contains(a.Nummer)) : status is { } s ? alle.Where(a => a.Status == s) : alle.Where(Offen);
        // „3 von 12“ meint die offenen, nicht alles, was je gefertigt worden ist.
        var auswahl = abfrage;
        abfrage = wartetAuf switch
        {
            Wartet.Freigabe => abfrage.Where(a => a.Status == Fertigungsstatus.Angelegt),
            Wartet.Halt => abfrage.Where(a => a.Halte.Any()),
            Wartet.Kundenaenderung => abfrage.Where(a => a.Wunsch != null),
            Wartet.Index => abfrage.Where(a => a.NeuerIndex != null),
            Wartet.Ueberfaellig => abfrage.Where(ueberfaellig),
            _ => abfrage,
        };
        abfrage = bis is { } tag ? abfrage.Where(a => a.Endtermin <= tag) : abfrage;
        abfrage = Fertigungsregeln.Leer(gruppe) is { } g ? abfrage.Where(a => a.Arbeitsgaenge.Any(x => x.Gruppe == g && x.Status != Gangstatus.Fertig && x.Status != Gangstatus.Entfallen)) : abfrage;
        var kunde = await rechte.HatAsync(FertigungFeldrechte.KundeSehen, ct);
        Task<Listenseite<Guid>> SeiteAsync(IQueryable<FertigungsauftragEintrag> gesucht) => gesucht.SeiteAsync(auswahl, anfrage, Sortierung, q => q.Select(a => a.Id), ct);
        var seite = await SeiteAsync(Gesucht(abfrage, anfrage.Suche, kunde));
        var aehnlich = seite.Treffer == 0 && Aehnlichsuche.Moeglich(anfrage.Suche) && !await Gesucht(alle, anfrage.Suche, kunde).AnyAsync(ct);
        if (aehnlich)
        {
            seite = await Aehnlichsuche.MitSchwelleAsync(db, () => SeiteAsync(Gesucht(abfrage, anfrage.Suche, kunde, aehnlich: true)), ct);
        }
        var ids = seite.Zeilen.ToList();
        var geladen = (await db.Voll.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(ct)).ToDictionary(a => a.Id);
        var pruefung = await dienst.PruefenAsync([.. geladen.Values.Where(a => a.Status == Fertigungsstatus.Angelegt)], ct);
        // Die Zahlen an den Filtern gelten für alles Offene, nicht für die Suche.
        var zahlen = (await alle.Where(Offen).GroupBy(a => a.Status).Select(x => new { x.Key, Anzahl = x.Count() }).ToListAsync(ct)).ToDictionary(x => x.Key.ToString(), x => x.Anzahl);
        zahlen[nameof(Wartet.Halt)] = await alle.Where(Offen).CountAsync(a => a.Halte.Any(), ct);
        zahlen[nameof(Wartet.Kundenaenderung)] = await alle.Where(Offen).CountAsync(a => a.Wunsch != null, ct);
        zahlen[nameof(Wartet.Index)] = await alle.Where(Offen).CountAsync(a => a.NeuerIndex != null, ct);
        zahlen[nameof(Wartet.Ueberfaellig)] = await alle.CountAsync(ueberfaellig, ct);
        var istUeberfaellig = ueberfaellig.Compile();
        return Results.Ok(new Fertigungsseite([.. ids.Where(geladen.ContainsKey).Select(id => Zeile(geladen[id], istUeberfaellig(geladen[id]), pruefung.GetValueOrDefault(id)))], seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse, aehnlich && seite.Treffer > 0, zahlen, await dienst.UebergangAsync(ct)));
    }

    private static Auftragszeile Zeile(FertigungsauftragEintrag a, bool ueberfaellig, IReadOnlyList<Pruefzeile>? pruefung)
    {
        var jetzt = a.Folge.FirstOrDefault(g => g.Status is Gangstatus.Laeuft or Gangstatus.Unterbrochen) ?? a.Folge.FirstOrDefault(g => g.Status == Gangstatus.Offen);
        var zusatz = jetzt?.Status switch { Gangstatus.Laeuft => ", läuft", Gangstatus.Unterbrochen => ", unterbrochen", _ => "" };
        var gang = a.Status is Fertigungsstatus.Freigegeben or Fertigungsstatus.InArbeit && jetzt is not null ? $"{jetzt.Nummer} {jetzt.Bezeichnung}{zusatz}" : null;
        return new(a.Nummer, a.Version, a.Art, a.Status, a.Artikel, a.ArtikelIndex, a.Bezeichnung, a.Menge, a.Letzter?.Gut ?? 0, a.Endtermin, ueberfaellig, a.Auftrag, a.Auftragsposition, a.Kunde, gang, [.. a.Halte.Select(h => h.Grund)], a.Wunsch is not null, a.NeuerIndex, pruefung);
    }

    /// <summary>Jedes Wort steht im Auftrag oder, für den, der es sehen darf, beim Kunden.</summary>
    public static IQueryable<FertigungsauftragEintrag> Gesucht(IQueryable<FertigungsauftragEintrag> abfrage, string? suche, bool kunde, bool aehnlich = false)
    {
        Expression<Func<FertigungsauftragEintrag, bool>> In(string wort, Expression<Func<FertigungsauftragEintrag, string>> spalte) => aehnlich ? Aehnlichsuche.InSpalte(wort, spalte) : Suchfilter.MitNummern(wort, spalte);
        foreach (var wort in Suchtext.Woerter(suche))
        {
            // Alle Wörter als Bedingungen an derselben Zeile: So beginnt der Plan beim seltensten Wort. Je Wort eine Unterabfrage läse für „Buchse 4711“ erst jede Buchse.
            var treffer = In(wort, a => a.Suche);
            abfrage = abfrage.Where(kunde ? treffer.Oder(In(wort, a => a.Kundensuche)) : treffer);
        }
        return abfrage;
    }
}
