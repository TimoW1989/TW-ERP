using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Contracts;
using TwErp.Auftrag.Domain;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Vertrag <see cref="IAuftragAuskunft"/>: bestätigte Aufträge ohne Preise.</summary>
internal sealed class AuftragAuskunft(AuftragDbContext db) : IAuftragAuskunft
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public async Task<AuftragInfo?> LesenAsync(string nummer, CancellationToken ct = default) =>
        await db.Auftraege.AsNoTracking().Include(a => a.Positionen).Include(a => a.Einteilungen).AsSplitQuery().FirstOrDefaultAsync(a => a.Nummer == nummer && a.Status != Auftragsstatus.Erfasst, ct) is { } a
            ? new(a.Nummer, a.Partner, a.Kunde, a.Bestellnummer, [.. a.Geordnet.Where(p => Auftragsregeln.Liefert(p.Art)).Select(p => Position(a, p))])
            : null;

    private static AuftragspositionInfo Position(AuftragEintrag a, PositionEintrag p)
    {
        var zuschnitt = p.Art == Auftragspositionsart.Zuschnitt ? Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt) : null;
        var masse = zuschnitt is null ? "" : string.Join(" × ", new[] { zuschnitt.LaengeMm, zuschnitt.BreiteMm, zuschnitt.StaerkeMm ?? zuschnitt.AusgangsdickeMm }.OfType<decimal>().Select(m => m.ToString("0.###", De)));
        return new(p.Nummer, p.Art switch
        {
            Auftragspositionsart.Fertigteil => Positionsinhalt.Fertigteil,
            Auftragspositionsart.Zuschnitt => Positionsinhalt.Zuschnitt,
            Auftragspositionsart.Artikel => Positionsinhalt.Handelsware,
            _ => Positionsinhalt.Frei,
        }, p.Artikel, p.ArtikelIndex, p.Zeichnungsnummer, p.Bezeichnung, p.Werkstoff ?? zuschnitt?.Werkstoff, masse.Length == 0 ? null : $"{masse} mm", p.Oberflaeche ?? zuschnitt?.Oberflaeche, p.Menge, p.Einheit, p.Beistellung, p.Erstmuster, p.Zeugnis,
            p.Kalkulation, p.Kalkulationsversion, a.Halt || p.Halt, a.Halt ? a.Haltgrund : p.Haltgrund, p.Status == Positionsstatus.Storniert, p.Status is Positionsstatus.Geliefert or Positionsstatus.Berechnet,
            [.. a.Zu(p).Select(t => new Auftragsteilmenge(t.Nummer, t.Menge, t.Geliefert, t.BestaetigterTermin))]);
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
