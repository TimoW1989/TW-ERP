using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;

namespace TwErp.Fertigung.Persistenz;

/// <summary>
/// CO05, „Kundenaufträge ohne Fertigungsauftrag“ unter <c>/api/fertigung/ohne-auftrag</c>: Positionen von vor der Einführung, aus Zeiten ohne die Automatik, freie Teile und bewusst Abgebrochenes.
/// Was mit Papier läuft oder zugekauft wird, lässt sich ausblenden.
/// </summary>
internal static class OhneAuftragEndpunkte
{
    private const string Was = "Auswahl";

    /// <summary>Wie in <see cref="Auftragsliste"/>: Nach Kunde und Kundenauftrag lässt sich nicht sortieren, die Reihenfolge verriete sie.</summary>
    private static readonly Listensortierung<Fehlzeile> Sortierung = new Listensortierung<Fehlzeile>("termin", _ => Guid.Empty)
        .Mit("termin", z => z.Termin, z => z.Termin == null, Gleichstand)
        .Mit("bezeichnung", z => z.Bezeichnung, gleichstand: Gleichstand)
        .Mit("rest", z => z.Rest, gleichstand: Gleichstand);

    private static IOrderedQueryable<Fehlzeile> Gleichstand(IOrderedQueryable<Fehlzeile> q) => q.ThenBy(z => z.Auftrag).ThenBy(z => z.Auftragsposition);

    public static void MapOhneAuftrag(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/ohne-auftrag");
        g.MapGet("", Suchen).Seitenweise<Fehlzeile>(Sortierung).Berechtigung(FertigungBerechtigungen.Sehen);
        g.MapPost("/anlegen", Anlegen).Berechtigung(FertigungBerechtigungen.Anlegen);
        g.MapPost("/ausblenden", Ausblenden).Berechtigung(FertigungBerechtigungen.Anlegen);
        g.MapPost("/einblenden", Einblenden).Berechtigung(FertigungBerechtigungen.Anlegen);
    }

    /// <param name="ausgeblendet">Nur, was keinen Fertigungsauftrag braucht.</param>
    /// <param name="frei">Nur freie Teile, über die noch niemand entschieden hat. Ohne Angabe: was fehlt.</param>
    /// <param name="abweichend">Nur, wo mehr oder weniger eingeplant ist als bestellt, ohne dass ein Fertigungsauftrag fehlt.</param>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, bool? ausgeblendet, bool? frei, bool? abweichend, FertigungDbContext db, IServiceProvider dienste, IBerechtigungen rechte, CancellationToken ct)
    {
        var alle = await FehlendeAsync(db, dienste, ct);
        var stapel = alle.ToLookup(Stapel);
        var auswahl = stapel[abweichend == true ? Ansicht.Abweichend : ausgeblendet == true ? Ansicht.Ausgeblendet : frei == true ? Ansicht.Frei : Ansicht.Fehlt].ToList();
        var kunde = await rechte.HatAsync(FertigungFeldrechte.KundeSehen, ct);
        var woerter = Suchtext.Woerter(anfrage.Suche);
        var treffer = woerter.Count == 0 ? auswahl : auswahl.FindAll(z => kunde ? Suchtext.TrifftWoerter(woerter, z.Bezeichnung, z.Artikel, z.Auftrag, z.Kunde) : Suchtext.TrifftWoerter(woerter, z.Bezeichnung, z.Artikel));
        var seite = Sortierung.Anwenden(treffer.AsQueryable(), anfrage.Sortierung).Skip(anfrage.Uebersprungen).Take(anfrage.Zeilen).ToList();
        return Results.Ok(new Fehlseite(seite, treffer.Count, auswahl.Count, anfrage.Seitennummer, anfrage.Zeilen, stapel[Ansicht.Fehlt].Count(), stapel[Ansicht.Frei].Count(), stapel[Ansicht.Ausgeblendet].Count(), stapel[Ansicht.Abweichend].Count()));
    }

    private enum Ansicht
    {
        Fehlt,
        Frei,
        Ausgeblendet,
        Abweichend,
    }

    private static Ansicht Stapel(Fehlzeile z) => z.Abweichung != 0 ? Ansicht.Abweichend : z.AusgeblendetAm is not null ? Ansicht.Ausgeblendet : z.Frei ? Ansicht.Frei : Ansicht.Fehlt;

    /// <summary>Offene Positionen, denen für mindestens eine Teillieferung ein Fertigungsauftrag fehlt oder deren eingeplante Menge von der bestellten abweicht. Vier Abfragen, gleich wie viele es sind; Handelsware kommt aus dem Lager.</summary>
    private static async Task<List<Fehlzeile>> FehlendeAsync(FertigungDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IAuftragAuskunft>() is not { } auskunft)
        {
            return [];
        }
        var offen = (await auskunft.OffeneAsync(ct)).Where(p => p.Inhalt != Positionsinhalt.Handelsware).ToList();
        var nummern = offen.Select(p => p.Auftrag).Distinct(StringComparer.Ordinal).ToList();
        var gefertigt = await Auftragsabgleich.DeckungenAsync(db, nummern, ct);
        var ohne = (await db.OhneAuftrag.AsNoTracking().Where(o => nummern.Contains(o.Auftrag)).ToListAsync(ct)).ToDictionary(o => (o.Auftrag, o.Auftragsposition));
        List<Fehlzeile> zeilen = [];
        foreach (var p in offen)
        {
            List<Deckung> auftraege = [.. gefertigt[(p.Auftrag, p.Position)]];
            var deckung = new Deckungsrechnung(p.Teilmengen.Select(Auftragsabgleich.Bedarf), auftraege);
            var fehlend = deckung.Fehlend;
            List<string> da = [.. auftraege.Where(a => a.Status != Fertigungsstatus.Abgebrochen).Select(a => a.Nummer)];
            if (fehlend.Count == 0 && (deckung.Abweichung == 0 || da.Count == 0))
            {
                continue;
            }
            var o = ohne.GetValueOrDefault((p.Auftrag, p.Position));
            var termin = p.Teilmengen.Where(t => fehlend.Count == 0 ? !t.Erledigt : fehlend.Any(f => f.Nummer == t.Nummer)).Min(t => t.Termin);
            zeilen.Add(new(p.Auftrag, p.Position, p.Kunde, p.Artikel, p.Index, p.Bezeichnung, p.Menge, fehlend.Sum(f => f.Rest), p.Einheit, termin, p.Halt, p.Inhalt == Positionsinhalt.Frei, o?.Von, o?.Am, fehlend.Count == 0 ? deckung.Abweichung : 0, da));
        }
        return zeilen;
    }

    /// <summary>Je Kundenauftrag eine Transaktion: Was bei einem nicht geht, hält die anderen nicht auf.</summary>
    private static async Task<IResult> Anlegen(Positionsauswahl e, FertigungDbContext db, Auftragsabgleich abgleich, CancellationToken ct)
    {
        if (Pruefen(e) is { } fehler)
        {
            return fehler;
        }
        List<Anlegeergebnis> alle = [];
        foreach (var g in Gewaehlt(e).GroupBy(p => p.Auftrag, p => p.Position))
        {
            var positionen = g.ToHashSet();
            IReadOnlyList<Anlegeergebnis>? ergebnis = null;
            for (var versuch = 0; ergebnis is null && versuch < Auftragsabgleich.Versuche; versuch++)
            {
                db.ChangeTracker.Clear();
                var neu = await abgleich.NachholenAsync(g.Key, positionen, ct);
                // Jemand war im selben Augenblick schneller: Der nächste Vergleich nennt seinen Auftrag.
                ergebnis = await abgleich.SichernAsync(g.Key, Was, ct) is null ? neu : null;
            }
            alle.AddRange(ergebnis ?? [.. positionen.Order().Select(p => new Anlegeergebnis(g.Key, p, [], "Der Kundenauftrag wird gerade geändert. Bitte noch einmal anlegen."))]);
        }
        return Results.Ok(new { Positionen = alle });
    }

    private static async Task<IResult> Ausblenden(Positionsauswahl e, FertigungDbContext db, IServiceProvider dienste, IAktuellerBenutzer benutzer, TimeProvider zeit, CancellationToken ct)
    {
        if (Pruefen(e) is { } fehler)
        {
            return fehler;
        }
        IResult? konflikt = null;
        for (var versuch = 0; versuch < Auftragsabgleich.Versuche; versuch++)
        {
            db.ChangeTracker.Clear();
            var gewaehlt = Gewaehlt(e).ToList();
            var auftraege = gewaehlt.Select(p => p.Auftrag).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            Task<List<string>> Vorhandene() => db.Fertigungsauftraege.AsNoTracking().Where(a => a.Auftrag != null && auftraege.Contains(a.Auftrag) && a.Status != Fertigungsstatus.Abgebrochen).OrderBy(a => a.Nummer).Select(a => a.Nummer).ToListAsync(ct);
            var vorher = await Vorhandene();
            var da = (await FehlendeAsync(db, dienste, ct)).Where(z => z.Abweichung == 0).ToDictionary(z => (z.Auftrag, z.Auftragsposition));
            foreach (var p in gewaehlt)
            {
                if (!da.TryGetValue(p, out var z))
                {
                    return Antworten.Ungueltig(Was, "positionen", $"Position {p.Position} im Auftrag {p.Auftrag} steht nicht mehr in der Liste. Bitte neu laden.");
                }
                if (z.AusgeblendetAm is null)
                {
                    db.OhneAuftrag.Add(new() { Id = Guid.CreateVersion7(), Auftrag = p.Auftrag, Auftragsposition = p.Position, Von = benutzer.Name, Am = zeit.GetUtcNow() });
                }
            }
            await using var transaktion = await db.Database.BeginTransactionAsync(ct);
            foreach (var auftrag in auftraege)
            {
                await Auftragsabgleich.SperrenAsync(db, auftrag, ct);
            }
            // Seit dem Lesen angelegt: noch einmal nachsehen, was jetzt fehlt.
            konflikt = (await Vorhandene()).SequenceEqual(vorher) ? await Antworten.SichernOderKonfliktAsync(db, Was, ct) : Antworten.Konflikt(Was, null);
            if (konflikt is null)
            {
                await transaktion.CommitAsync(ct);
                return Results.NoContent();
            }
        }
        return konflikt!;
    }

    private static async Task<IResult> Einblenden(Positionsauswahl e, FertigungDbContext db, CancellationToken ct)
    {
        if (Pruefen(e) is { } fehler)
        {
            return fehler;
        }
        var gewaehlt = Gewaehlt(e).ToHashSet();
        var nummern = gewaehlt.Select(p => p.Auftrag).Distinct(StringComparer.Ordinal).ToList();
        db.OhneAuftrag.RemoveRange((await db.OhneAuftrag.Where(o => nummern.Contains(o.Auftrag)).ToListAsync(ct)).Where(o => gewaehlt.Contains((o.Auftrag, o.Auftragsposition))));
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.NoContent();
    }

    private static IEnumerable<(string Auftrag, int Position)> Gewaehlt(Positionsauswahl e) => e.Positionen!.Select(p => (p!.Auftrag!.Trim(), p.Auftragsposition)).Distinct();

    private static IResult? Pruefen(Positionsauswahl e) =>
        e.Positionen is not { Count: >= 1 and <= Listenanfrage.Hoechstgroesse } ? Antworten.Ungueltig(Was, "positionen", $"Bitte 1 bis {Listenanfrage.Hoechstgroesse} Positionen wählen.")
        : e.Positionen.Any(p => p?.Auftrag?.Trim() is not { Length: > 0 and <= Fertigungsregeln.NummerMaxLaenge }) ? Antworten.Ungueltig(Was, "positionen", "Die Nummer des Kundenauftrags fehlt.")
        : null;
}
