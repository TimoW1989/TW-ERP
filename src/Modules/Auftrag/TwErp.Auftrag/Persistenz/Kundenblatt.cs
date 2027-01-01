using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Terminübersicht (VA06), die Aufträge am Kunden und das Wiederholteil.</summary>
internal static class UebersichtEndpunkte
{
    public static void MapUebersicht(this RouteGroupBuilder api)
    {
        api.MapGet("/termine", Terminuebersicht.Suchen).Seitenweise<TerminZeile>(Terminuebersicht.Sortierung).Berechtigung(AuftragBerechtigungen.Sehen);
        api.MapGet("/termine/rueckstand", async (Terminuebersicht uebersicht, CancellationToken ct) => Results.Ok(await uebersicht.RueckstandAsync(ct))).Berechtigung(AuftragBerechtigungen.Sehen);
        api.MapGet("/kunden/{partner}", async (string partner, Kundenblatt blatt, CancellationToken ct) => Results.Ok(await blatt.LesenAsync(partner, ct))).Berechtigung(AuftragBerechtigungen.Sehen);
        api.MapGet("/kunden/{partner}/zuletzt", async (string partner, Kundenblatt blatt, CancellationToken ct) => Results.Ok(await blatt.ZuletztAsync(partner, ct))).Berechtigung(AuftragBerechtigungen.Anlegen);
        api.MapGet("/auftraege/{nummer}/vorlage", Wiederholung.Vorlage).Berechtigung(AuftragBerechtigungen.Anlegen);
    }
}

/// <param name="Wunschtermin">Der früheste.</param>
internal sealed record Unbestaetigt(string Nummer, string? Bestellnummer, DateOnly Eingang, DateOnly? Wunschtermin);

/// <param name="Offen">Bestätigt und noch nicht geliefert.</param>
/// <param name="Geliefert">Gemeldete Lieferungen in <paramref name="Jahr"/> zum Preis der Position; ohne Zuschläge und Einmalkosten. Rechnungen gibt es noch nicht.</param>
internal sealed record Kundenumsatz(string Waehrung, int Jahr, decimal Offen, decimal Geliefert, decimal GeliefertVorjahr);

/// <param name="Lieferungen">Die nächsten offenen Teillieferungen, das Überfällige zuerst.</param>
/// <param name="Offen">Alle offenen Teillieferungen.</param>
/// <param name="Unbestaetigt">Erfasst und noch nicht bestätigt, der älteste zuerst.</param>
/// <param name="Rahmen">Laufende Rahmen mit Restmenge, der mit dem nächsten Ende zuerst.</param>
internal sealed record Kundenauftraege(int Auftraege, int Offen, int Ueberfaellig, IReadOnlyList<TerminZeile> Lieferungen, int UnbestaetigtGesamt, IReadOnlyList<Unbestaetigt> Unbestaetigt, IReadOnlyList<Kundenumsatz> Umsatz, IReadOnlyList<Rahmenzeile> Rahmen);

/// <summary>Ein Teil, das der Kunde schon bestellt hat, mit seiner letzten Bestellung.</summary>
internal sealed record Bestelltesteil(string Auftrag, int Position, string? Artikel, string? Index, string? Zeichnungsnummer, string Bezeichnung, string? Masse, decimal Menge, string EinheitText, DateOnly Eingang);

/// <summary>Aufträge an der Seite des Kunden (BP03). Nur eigene Daten; die Partnerseite fragt hier an, das Modul <c>partner</c> kennt keine Aufträge. Frühere Nummern des Kunden zählen mit.</summary>
internal sealed class Kundenblatt(AuftragDbContext db, Termindienst termine, Terminuebersicht uebersicht, Auftragspreise preise, Rahmendienst rahmen)
{
    private const int LieferungenMax = 5;
    private const int UnbestaetigtMax = 3;
    private const int TeileMax = 8;

    /// <summary>So viele Positionen sieht die Suche nach den letzten Teilen durch.</summary>
    private const int Durchsehen = 100;

    public async Task<Kundenauftraege> LesenAsync(string partner, CancellationToken ct)
    {
        var heute = Auftragsdienst.Heute();
        var nummern = await preise.NummernAsync(partner, ct);
        var stichtag = await termine.StichtagAsync(heute, ct);
        var eigene = db.Auftraege.AsNoTracking().Where(a => nummern.Contains(a.Partner));
        var auftraege = await eigene.CountAsync(a => a.Art != Auftragsart.Rahmen && a.Status != Auftragsstatus.Storniert, ct);
        var offen = uebersicht.Offene().Where(x => nummern.Contains(x.Auftrag.Partner));
        var summen = await offen.GroupBy(x => x.Auftrag.Waehrung).Select(g => new
        {
            Waehrung = g.Key,
            Offen = g.Count(),
            Ueberfaellig = g.Count(x => x.Teil.BestaetigterTermin < stichtag),
            Wert = g.Sum(x => Math.Round((x.Teil.Menge - x.Teil.Geliefert) * (x.Position.Preis ?? 0m) / x.Position.Preiseinheit, 2)),
        }).ToListAsync(ct);
        var (jahr, vorjahr) = (new DateOnly(heute.Year, 1, 1), new DateOnly(heute.Year - 1, 1, 1));
        var geliefert = await (from a in eigene
                               join l in db.Lieferungen.AsNoTracking() on a.Id equals l.AuftragId
                               join t in db.Einteilungen.AsNoTracking() on l.EinteilungId equals t.Id
                               join p in db.Positionen.AsNoTracking() on t.PositionId equals p.Id
                               where l.RuecknahmeAm == null && l.Datum >= vorjahr
                               group new { l.Menge, p.Preis, p.Preiseinheit } by new { a.Waehrung, Dieses = l.Datum >= jahr } into g
                               select new { g.Key.Waehrung, g.Key.Dieses, Wert = g.Sum(x => Math.Round(x.Menge * (x.Preis ?? 0m) / x.Preiseinheit, 2)) }).ToListAsync(ct);
        var erfasst = eigene.Where(a => a.Art != Auftragsart.Rahmen && a.Status == Auftragsstatus.Erfasst);
        var unbestaetigt = await erfasst.OrderBy(a => a.Eingang).ThenBy(a => a.Nummer).Take(UnbestaetigtMax)
            .Select(a => new Unbestaetigt(a.Nummer, a.Bestellnummer, a.Eingang, a.Einteilungen.Min(t => t.Wunschtermin))).ToListAsync(ct);
        return new(auftraege, summen.Sum(s => s.Offen), summen.Sum(s => s.Ueberfaellig), summen.Count == 0 ? [] : await uebersicht.NaechsteAsync(nummern, LieferungenMax, ct),
            unbestaetigt.Count < UnbestaetigtMax ? unbestaetigt.Count : await erfasst.CountAsync(ct), unbestaetigt,
            [.. summen.Select(s => s.Waehrung).Union(geliefert.Select(g => g.Waehrung)).Order(StringComparer.Ordinal).Select(w => new Kundenumsatz(w, heute.Year, summen.Find(s => s.Waehrung == w)?.Wert ?? 0m,
                geliefert.Find(g => g.Waehrung == w && g.Dieses)?.Wert ?? 0m, geliefert.Find(g => g.Waehrung == w && !g.Dieses)?.Wert ?? 0m))], await rahmen.LaufendeAsync(nummern, abgelaufene: false, ct));
    }

    /// <summary>Was der Kunde zuletzt bestellt hat, jedes Teil einmal; Zuschnitte unterscheiden sich nach Werkstoff und Maß.</summary>
    public async Task<IReadOnlyList<Bestelltesteil>> ZuletztAsync(string partner, CancellationToken ct)
    {
        var nummern = await preise.NummernAsync(partner, ct);
        var zeilen = await (from a in db.Auftraege.AsNoTracking()
                            join p in db.Positionen.AsNoTracking() on a.Id equals p.AuftragId
                            where nummern.Contains(a.Partner) && a.Art != Auftragsart.Rahmen && p.Status != Positionsstatus.Storniert && p.Art != Auftragspositionsart.Text && p.Art != Auftragspositionsart.Einmalkosten
                            orderby a.Eingang descending, a.Nummer descending, p.Nummer
                            select new { a.Nummer, a.Eingang, Position = p }).Take(Durchsehen).ToListAsync(ct);
        return [.. zeilen.Select(z => new { z.Nummer, z.Eingang, z.Position, Masse = Masse(z.Position) })
            .DistinctBy(z => z.Position.Art == Auftragspositionsart.Zuschnitt ? $"z|{z.Masse}" : z.Position.Artikel is { } artikel ? $"a|{artikel}" : $"f|{z.Position.Zeichnungsnummer}|{z.Position.Bezeichnung}")
            .Take(TeileMax).Select(z => new Bestelltesteil(z.Nummer, z.Position.Nummer, z.Position.Artikel, z.Position.ArtikelIndex, z.Position.Zeichnungsnummer, z.Position.Bezeichnung, z.Masse, z.Position.Menge, Einheiten.Anzeige(z.Position.Einheit), z.Eingang))];
    }

    private static string? Masse(PositionEintrag p)
    {
        if (p.Art != Auftragspositionsart.Zuschnitt || Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt) is not { } z)
        {
            return null;
        }
        var masse = string.Join(" × ", new[] { z.LaengeMm, z.BreiteMm, z.StaerkeMm ?? z.AusgangsdickeMm }.OfType<decimal>().Select(m => m.ToString("0.###", CultureInfo.GetCultureInfo("de-DE"))));
        return string.Join(" ", new[] { z.Werkstoff ?? p.Artikel, z.Sorte, z.Farbe, $"{masse} mm" }.OfType<string>());
    }
}
