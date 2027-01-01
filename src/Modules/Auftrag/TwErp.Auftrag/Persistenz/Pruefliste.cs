using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Ereignisse;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>
/// Offene, bestätigte Positionen, die eine Sperre oder eine geänderte Vorgabe trifft (Konzept Auftrag, 8; Leitplanke F6). Sperren am Artikel und Index fragt die Liste jedes Mal ab, denn Material meldet sie nicht;
/// Kundensperren und Vorgaben kommen als Ereignis. Was entschieden ist, steht nicht mehr darin.
/// </summary>
internal sealed class Pruefliste(AuftragDbContext db, Auftragsdienst dienst)
{
    /// <summary>So viele Zeilen zeigt die Liste; nach jeder Entscheidung rücken die nächsten nach.</summary>
    public const int Max = 200;

    /// <param name="auftrag">null = alle.</param>
    public async Task<IReadOnlyList<PruefzeileAusgabe>> LesenAsync(Guid? auftrag, CancellationToken ct)
    {
        var offen = Offene(db);
        if (auftrag is { } id)
        {
            offen = offen.Where(p => p.AuftragId == id);
        }
        var kopf = db.Auftraege.AsNoTracking();
        List<PruefzeileAusgabe> l = [];
        var gemeldet = await (from z in db.Pruefzeilen.AsNoTracking()
                              join p in offen on z.PositionId equals p.Id
                              join a in kopf on p.AuftragId equals a.Id
                              where z.Entscheidung == null && z.Anlass != Pruefanlass.Artikelsperre
                              orderby a.Nummer, p.Nummer
                              select new { Zeile = z, Position = p, a.Nummer, a.Kunde, a.Partner, Termin = db.Einteilungen.Where(t => t.PositionId == p.Id && !t.Erledigt).Min(t => t.BestaetigterTermin) }).Take(Max).ToListAsync(ct);
        l.AddRange(gemeldet.Select(x => new PruefzeileAusgabe(x.Nummer, x.Kunde, x.Partner, x.Position.Nummer, x.Position.Bezeichnung, x.Position.Artikel, x.Position.ArtikelIndex, x.Termin, x.Zeile.Anlass, x.Zeile.Merkmal, Text(x.Zeile.Anlass, x.Zeile.Merkmal), x.Zeile.Seit)));

        var gesperrt = (await dienst.ArtikelAsync(await offen.Where(p => p.Artikel != null).Select(p => p.Artikel).Distinct().ToListAsync(ct), ct)).Values
            .Where(i => i.Gesperrt || i.Indizes?.Any(x => x.Status == "Gesperrt") == true).ToDictionary(i => i.Nummer, StringComparer.Ordinal);
        if (gesperrt.Count == 0)
        {
            return l;
        }
        var nummern = gesperrt.Keys.ToList();
        var betroffen = await (from p in offen
                               join a in kopf on p.AuftragId equals a.Id
                               where p.Artikel != null && nummern.Contains(p.Artikel)
                               orderby a.Nummer, p.Nummer
                               select new
                               {
                                   Position = p,
                                   a.Nummer,
                                   a.Kunde,
                                   a.Partner,
                                   Termin = db.Einteilungen.Where(t => t.PositionId == p.Id && !t.Erledigt).Min(t => t.BestaetigterTermin),
                                   Entschieden = db.Pruefzeilen.Where(z => z.PositionId == p.Id && z.Anlass == Pruefanlass.Artikelsperre && z.Entscheidung != null).Select(z => z.Merkmal).ToList()
                               }).ToListAsync(ct);
        foreach (var x in betroffen)
        {
            var info = gesperrt[x.Position.Artikel!];
            var index = info.Indizes?.FirstOrDefault(i => string.Equals(i.Index, x.Position.ArtikelIndex, StringComparison.OrdinalIgnoreCase));
            var (merkmal, text) = info.Gesperrt ? ("artikel", $"Artikel {info.Nummer} ist gesperrt{(info.ErsetztDurch is { } neu ? $", ersetzt durch {neu}" : "")}.")
                : index?.Status == "Gesperrt" ? (Auftragsregeln.Kurz($"index:{index.Index}", Auftragsregeln.SchluesselMaxLaenge)!, $"Index {index.Index} ist gesperrt{(info.AktuellerIndex is { } aktuell && aktuell != index.Index ? $", aktuell ist {aktuell}" : "")}.") : (null, "");
            if (merkmal is not null && !x.Entschieden.Contains(merkmal))
            {
                l.Add(new(x.Nummer, x.Kunde, x.Partner, x.Position.Nummer, x.Position.Bezeichnung, x.Position.Artikel, x.Position.ArtikelIndex, x.Termin, Pruefanlass.Artikelsperre, merkmal, text, null));
            }
        }
        return [.. l.OrderBy(z => z.Auftrag, StringComparer.Ordinal).ThenBy(z => z.Position).Take(Max)];
    }

    /// <summary>Bestätigte Positionen, von denen noch etwas zu liefern ist.</summary>
    private static IQueryable<PositionEintrag> Offene(AuftragDbContext db) => db.Positionen.AsNoTracking().Where(p => (p.Status == Positionsstatus.Bestaetigt || p.Status == Positionsstatus.Teilgeliefert)
        && p.Art != Auftragspositionsart.Text && p.Art != Auftragspositionsart.Einmalkosten && !db.Auftraege.Any(a => a.Id == p.AuftragId && a.Art == Auftragsart.Rahmen));

    private static string Text(Pruefanlass anlass, string merkmal) => anlass == Pruefanlass.Kundensperre ? $"Für den Kunden gilt jetzt: {merkmal}." : $"Vorgabe des Kunden geändert: {merkmal switch
    {
        nameof(Vorgabeart.Rezyklat) => "Regenerat",
        nameof(Vorgabeart.Ueberlieferung) => "Überlieferung",
        nameof(Vorgabeart.Begleitpapiere) => "Begleitpapiere",
        _ => merkmal,
    }}.";

    /// <summary>Trägt den Anlass an jeder offenen Position des Kunden ein. War darüber schon entschieden, ist mit der neuen Änderung wieder offen.</summary>
    public static async Task EintragenAsync(AuftragDbContext db, string kunde, string? artikel, Pruefanlass anlass, string merkmal, CancellationToken ct)
    {
        var positionen = await Offene(db).Where(p => db.Auftraege.Any(a => a.Id == p.AuftragId && a.Partner == kunde) && (artikel == null || p.Artikel == artikel)).Select(p => new { p.Id, p.AuftragId, p.Nummer }).ToListAsync(ct);
        var ids = positionen.Select(p => p.Id).ToList();
        var vorhanden = await db.Pruefzeilen.Where(z => ids.Contains(z.PositionId) && z.Anlass == anlass && z.Merkmal == merkmal).ToDictionaryAsync(z => z.PositionId, ct);
        foreach (var p in positionen)
        {
            if (vorhanden.TryGetValue(p.Id, out var z))
            {
                (z.Seit, z.Entscheidung, z.Vermerk, z.Von, z.Am) = (DateTimeOffset.UtcNow, null, null, null, null);
                continue;
            }
            db.Pruefzeilen.Add(new() { Id = Guid.CreateVersion7(), AuftragId = p.AuftragId, PositionId = p.Id, Positionsnummer = p.Nummer, Anlass = anlass, Merkmal = merkmal, Seit = DateTimeOffset.UtcNow });
        }
    }

    /// <summary>Artikel oder Index ist wieder frei: Eine frühere Entscheidung gilt für die nächste Sperre nicht.</summary>
    public static async Task EntsperrtAsync(AuftragDbContext db, string artikel, CancellationToken ct) =>
        db.Pruefzeilen.RemoveRange(await db.Pruefzeilen.Where(z => z.Anlass == Pruefanlass.Artikelsperre && db.Positionen.Any(p => p.Id == z.PositionId && p.Artikel == artikel)).ToListAsync(ct));
}

/// <summary>Neue Sperre am Kunden: Seine offenen Positionen kommen auf die Prüfliste. Angehalten wird nichts von selbst.</summary>
internal sealed class KundeGesperrtBehandler(AuftragDbContext db) : Ereignisbehandler<KundeGesperrt, AuftragDbContext>(db)
{
    protected override Task VerarbeitenAsync(KundeGesperrt ereignis, Ereigniskontext kontext, CancellationToken ct) =>
        ereignis.Sperre == nameof(Sperrart.Bestellsperre) ? Task.CompletedTask : Pruefliste.EintragenAsync(Db, ereignis.Kunde, null, Pruefanlass.Kundensperre, ereignis.Sperre, ct);
}

/// <summary>Die Sperre ist aufgehoben: Worüber noch niemand entschieden hat, hat sich erledigt.</summary>
internal sealed class KundeEntsperrtBehandler(AuftragDbContext db) : Ereignisbehandler<KundeEntsperrt, AuftragDbContext>(db)
{
    protected override async Task VerarbeitenAsync(KundeEntsperrt ereignis, Ereigniskontext kontext, CancellationToken ct) =>
        Db.Pruefzeilen.RemoveRange(await Db.Pruefzeilen.Where(z => z.Anlass == Pruefanlass.Kundensperre && z.Merkmal == ereignis.Sperre && z.Entscheidung == null && Db.Auftraege.Any(a => a.Id == z.AuftragId && a.Partner == ereignis.Kunde)).ToListAsync(ct));
}

/// <summary>Geänderte Kundenvorgabe. Zu welcher Lieferadresse ein Auftrag gehört, weiß er nur als Text; deshalb nennt die Liste dann alle.</summary>
internal sealed class VorgabeGeaendertBehandler(AuftragDbContext db) : Ereignisbehandler<VorgabeGeaendert, AuftragDbContext>(db)
{
    protected override Task VerarbeitenAsync(VorgabeGeaendert ereignis, Ereigniskontext kontext, CancellationToken ct) => Pruefliste.EintragenAsync(Db, ereignis.Kunde, ereignis.Artikel, Pruefanlass.Vorgabe, ereignis.Art, ct);
}
