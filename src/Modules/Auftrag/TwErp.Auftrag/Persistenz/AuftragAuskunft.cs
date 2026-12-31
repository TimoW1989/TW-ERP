using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Contracts;
using TwErp.Auftrag.Domain;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Vertrag <see cref="IAuftragAuskunft"/>: bestätigte Aufträge ohne Preise. Rahmen gehören nicht dazu: Gefertigt und geliefert werden nur ihre Abrufe.</summary>
internal sealed class AuftragAuskunft(AuftragDbContext db) : IAuftragAuskunft
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public async Task<AuftragInfo?> LesenAsync(string nummer, CancellationToken ct = default) =>
        await db.Auftraege.AsNoTracking().Include(a => a.Positionen).Include(a => a.Einteilungen).AsSplitQuery().FirstOrDefaultAsync(a => a.Nummer == nummer && a.Art != Auftragsart.Rahmen && a.Status != Auftragsstatus.Erfasst, ct) is { } a
            ? new(a.Nummer, a.Partner, a.Kunde, a.Bestellnummer, [.. a.Geordnet.Where(p => Auftragsregeln.Liefert(p.Art)).Select(p => Position(a, p))])
            : null;

    public async Task<IReadOnlyList<OffenePosition>> OffeneAsync(CancellationToken ct = default)
    {
        // Von den offenen Teillieferungen aus: Erledigtes sammelt sich über Jahre an, Offenes nicht.
        var teile = await (from t in db.Einteilungen.AsNoTracking().Where(t => !t.Erledigt && t.Geliefert < t.Menge)
                           join p in db.Positionen on t.PositionId equals p.Id
                           join a in db.Auftraege on p.AuftragId equals a.Id
                           where a.Art != Auftragsart.Rahmen && a.Status != Auftragsstatus.Erfasst && p.Status != Positionsstatus.Geliefert && p.Status != Positionsstatus.Berechnet && p.Status != Positionsstatus.Storniert
                               && p.Art != Auftragspositionsart.Einmalkosten && p.Art != Auftragspositionsart.Text
                           select new { p.Id, a.Nummer, a.Kunde, Position = p.Nummer, p.Art, p.Artikel, p.ArtikelIndex, p.Bezeichnung, p.Menge, p.Einheit, Halt = a.Halt || p.Halt, Teil = t.Nummer, Teilmenge = t.Menge, t.Geliefert, Termin = t.BestaetigterTermin }).ToListAsync(ct);
        // Was davon schon hinaus ist, braucht die Fertigung nur zu Positionen mit mehreren Teillieferungen: Sonst hielte sie Geliefertes für noch verfügbar.
        var positionen = teile.Select(t => t.Id).Distinct().ToList();
        var fertig = (await db.Einteilungen.AsNoTracking().Where(t => positionen.Contains(t.PositionId) && (t.Erledigt || t.Geliefert >= t.Menge))
            .Select(t => new { t.PositionId, t.Nummer, t.Menge, t.Geliefert, t.BestaetigterTermin }).ToListAsync(ct)).ToLookup(t => t.PositionId, t => new Auftragsteilmenge(t.Nummer, t.Menge, t.Geliefert, t.BestaetigterTermin, true));
        return [.. teile.GroupBy(t => t.Id).Select(g =>
        {
            var p = g.First();
            return new OffenePosition(p.Nummer, p.Kunde, p.Position, Inhalt(p.Art), p.Artikel, p.ArtikelIndex, p.Bezeichnung, p.Menge, p.Einheit, p.Halt, [.. g.Select(t => new Auftragsteilmenge(t.Teil, t.Teilmenge, t.Geliefert, t.Termin, false)).Concat(fertig[p.Id]).OrderBy(t => t.Nummer)]);
        })];
    }

    private static Positionsinhalt Inhalt(Auftragspositionsart art) => art switch
    {
        Auftragspositionsart.Fertigteil => Positionsinhalt.Fertigteil,
        Auftragspositionsart.Zuschnitt => Positionsinhalt.Zuschnitt,
        Auftragspositionsart.Artikel => Positionsinhalt.Handelsware,
        _ => Positionsinhalt.Frei,
    };

    private static AuftragspositionInfo Position(AuftragEintrag a, PositionEintrag p)
    {
        var zuschnitt = p.Art == Auftragspositionsart.Zuschnitt ? Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt) : null;
        var masse = zuschnitt is null ? "" : string.Join(" × ", new[] { zuschnitt.LaengeMm, zuschnitt.BreiteMm, zuschnitt.StaerkeMm ?? zuschnitt.AusgangsdickeMm }.OfType<decimal>().Select(m => m.ToString("0.###", De)));
        return new(p.Nummer, Inhalt(p.Art), p.Artikel, p.ArtikelIndex, p.Zeichnungsnummer, p.Bezeichnung, p.Werkstoff ?? zuschnitt?.Werkstoff, masse.Length == 0 ? null : $"{masse} mm", p.Oberflaeche ?? zuschnitt?.Oberflaeche, p.Menge, p.Einheit, p.Beistellung, p.Erstmuster, p.Zeugnis,
            p.Kalkulation, p.Kalkulationsversion, a.Halt || p.Halt, a.Halt ? a.Haltgrund : p.Haltgrund, p.Status == Positionsstatus.Storniert, p.Status is Positionsstatus.Geliefert or Positionsstatus.Berechnet,
            [.. a.Zu(p).Select(t => new Auftragsteilmenge(t.Nummer, t.Menge, t.Geliefert, t.BestaetigterTermin, t.Erledigt))]);
    }

    /// <summary>Was Fertigung und andere Module zum Auftrag schon getan haben; der Vertrieb sieht es, bevor er ändert oder storniert.</summary>
    public static async Task<IResult> Bindungen(string nummer, IEnumerable<IAuftragsbindung> module, CancellationToken ct)
    {
        List<Auftragsbindung> alle = [];
        foreach (var m in module)
        {
            alle.AddRange(await m.StandAsync(nummer, ct));
        }
        return Results.Ok(alle.OrderBy(b => b.Position));
    }
}
