using System.Linq.Expressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Eine Teillieferung mit ihrer Position und ihrem Auftrag, für Abfragen über alle drei Tabellen.</summary>
internal sealed class Terminsatz
{
    public required EinteilungEintrag Teil { get; init; }

    public required PositionEintrag Position { get; init; }

    public required AuftragEintrag Auftrag { get; init; }
}

/// <summary>Welche Versandtage VA06 zeigt; Überfälliges gehört immer dazu.</summary>
public enum Terminzeitraum
{
    Ueberfaellig,
    DieseWoche,
    NaechsteWoche,
    Alle,
}

/// <param name="Verzug">Arbeitstage seit dem zugesagten Tag; 0 = noch nicht überschritten.</param>
/// <param name="Aenderung">Es gibt einen offenen Änderungsantrag; der Tag kann sich noch ändern.</param>
/// <param name="Wert">Offene Menge zum Preis der Position, ohne Zuschläge.</param>
internal sealed record TerminZeile(string Auftrag, int Position, int Einteilung, DateOnly Termin, int Verzug, string Kunde, string Partner, string? Bestellnummer, string? Artikel, string? Index, string? Zeichnungsnummer, string Bezeichnung,
    decimal Menge, decimal Geliefert, decimal Offen, string EinheitText, DateOnly? Wunschtermin, bool Halt, bool Aenderung, string? Betreuer, decimal? Wert, string Waehrung);

/// <summary>Wert je Währung; umgerechnet wird nicht.</summary>
internal sealed record Betragszeile(string Waehrung, decimal Betrag);

/// <param name="Lieferungen">Überfällige Teillieferungen.</param>
internal sealed record Kundenrueckstand(string Partner, string Kunde, int Lieferungen, int Auftraege, DateOnly Aeltester, int Verzug, IReadOnlyList<Betragszeile> Wert);

/// <param name="Kunden">Die mit dem ältesten Termin zuerst, höchstens <see cref="Terminuebersicht.KundenMax"/>.</param>
/// <param name="KundenGesamt">Alle Kunden mit Rückstand.</param>
/// <param name="Termintreue">Prozent der zugesagten Tage der letzten <paramref name="TreueTage"/> Tage, die gehalten wurden; null = keiner.</param>
/// <param name="TreueAlle">So viele Tage waren zugesagt.</param>
internal sealed record Rueckstandsausgabe(DateOnly Stichtag, int Lieferungen, int Verzug, IReadOnlyList<Betragszeile> Wert, IReadOnlyList<Kundenrueckstand> Kunden, int KundenGesamt, int? Termintreue, int TreueAlle, int TreueTage);

/// <summary>
/// Terminübersicht VA06: was bestätigt und noch nicht geliefert ist, nach Versandtag, das Überfällige zuerst, und der Rückstand je Kunde. Aufträge ohne Bestätigung stehen in VA05: Ihr Termin ist dem Kunden noch nicht zugesagt.
/// </summary>
internal sealed class Terminuebersicht(AuftragDbContext db, Termindienst termine, Auftragspreise preise, IAktuellerBenutzer benutzer)
{
    public const int KundenMax = 10;

    private const int TreueTage = 90;

    /// <summary>Der Wert ist nicht sortierbar: Die Reihenfolge verriete ihn auch dem, der ihn nicht sehen darf.</summary>
    public static readonly Listensortierung<Terminsatz> Sortierung = new Listensortierung<Terminsatz>("termin", x => x.Teil.Id)
        .Mit("termin", x => x.Teil.BestaetigterTermin)
        .Mit("wunschtermin", x => x.Teil.Wunschtermin, x => x.Teil.Wunschtermin == null, g => g.ThenBy(x => x.Teil.BestaetigterTermin))
        .Mit("kunde", x => x.Auftrag.Kunde, gleichstand: g => g.ThenBy(x => x.Teil.BestaetigterTermin))
        .Mit("auftrag", x => x.Auftrag.Nummer, gleichstand: g => g.ThenBy(x => x.Position.Nummer).ThenBy(x => x.Teil.Nummer));

    /// <summary>Bestätigt zugesagt und noch nicht (ganz) geliefert.</summary>
    public IQueryable<Terminsatz> Offene() => from t in db.Einteilungen.AsNoTracking()
                                              join p in db.Positionen.AsNoTracking() on t.PositionId equals p.Id
                                              join a in db.Auftraege.AsNoTracking() on t.AuftragId equals a.Id
                                              where !t.Erledigt && t.BestaetigterTermin != null && (p.Status == Positionsstatus.Bestaetigt || p.Status == Positionsstatus.Teilgeliefert)
                                              select new Terminsatz { Teil = t, Position = p, Auftrag = a };

    /// <param name="zeitraum">Ohne Angabe bis Ende nächster Woche.</param>
    /// <param name="meine">Nur Aufträge, die der Benutzer betreut.</param>
    public static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Terminzeitraum? zeitraum, string? kunde, bool? meine, Terminuebersicht uebersicht, CancellationToken ct) =>
        Results.Ok(await uebersicht.SeiteAsync(anfrage, zeitraum ?? Terminzeitraum.NaechsteWoche, Auftragsregeln.Leer(kunde), meine == true, ct));

    public async Task<Listenseite<TerminZeile>> SeiteAsync(Listenanfrage anfrage, Terminzeitraum zeitraum, string? kunde, bool meine, CancellationToken ct)
    {
        var heute = Auftragsdienst.Heute();
        var abfrage = Offene();
        if (zeitraum == Terminzeitraum.Ueberfaellig)
        {
            var stichtag = await termine.StichtagAsync(heute, ct);
            abfrage = abfrage.Where(x => x.Teil.BestaetigterTermin < stichtag);
        }
        else if (zeitraum != Terminzeitraum.Alle)
        {
            var sonntag = heute.AddDays((7 - (int)heute.DayOfWeek) % 7 + (zeitraum == Terminzeitraum.NaechsteWoche ? 7 : 0));
            abfrage = abfrage.Where(x => x.Teil.BestaetigterTermin <= sonntag);
        }
        if (kunde is not null)
        {
            var nummern = await preise.NummernAsync(kunde, ct);
            abfrage = abfrage.Where(x => nummern.Contains(x.Auftrag.Partner));
        }
        if (meine)
        {
            var ich = benutzer.Id;
            abfrage = abfrage.Where(x => x.Auftrag.BetreuerId == ich);
        }
        foreach (var wort in Suchtext.Woerter(anfrage.Suche))
        {
            // Jede Tabelle über ihren eigenen Index; ein ODER über beide läse jede Zeile.
            var treffer = db.Positionen.Where(Suchfilter.MitNummern<PositionEintrag>(wort, p => p.Suche)).Select(p => p.Id)
                .Union(from a in db.Auftraege.Where(Suchfilter.MitNummern<AuftragEintrag>(wort, a => a.Suche)) join p in db.Positionen on a.Id equals p.AuftragId select p.Id);
            abfrage = abfrage.Where(x => treffer.Contains(x.Position.Id));
        }
        var seite = await abfrage.SeiteAsync(abfrage, anfrage, Sortierung, Roh, ct);
        return seite.Mit(await FertigAsync(seite.Zeilen, heute, ct));
    }

    private sealed record Rohzeile(string Auftrag, int Position, int Einteilung, DateOnly Termin, string Kunde, string Partner, string? Bestellnummer, string? Artikel, string? Index, string? Zeichnungsnummer, string Bezeichnung,
        decimal Menge, decimal Geliefert, string Einheit, DateOnly? Wunschtermin, bool Halt, bool Aenderung, string? Betreuer, decimal? Preis, int Preiseinheit, string Waehrung);

    private static IQueryable<Rohzeile> Roh(IQueryable<Terminsatz> q) => q.Select(x => new Rohzeile(x.Auftrag.Nummer, x.Position.Nummer, x.Teil.Nummer, x.Teil.BestaetigterTermin!.Value, x.Auftrag.Kunde, x.Auftrag.Partner, x.Auftrag.Bestellnummer,
        x.Position.Artikel, x.Position.ArtikelIndex, x.Position.Zeichnungsnummer, x.Position.Bezeichnung, x.Teil.Menge, x.Teil.Geliefert, x.Position.Einheit, x.Teil.Wunschtermin, x.Auftrag.Halt || x.Position.Halt,
        x.Auftrag.Antraege.Any(y => y.Status == AenderungsantragEintrag.Offen), x.Auftrag.Betreuer, x.Position.Preis, x.Position.Preiseinheit, x.Auftrag.Waehrung));

    private async Task<IReadOnlyList<TerminZeile>> FertigAsync(IReadOnlyList<Rohzeile> zeilen, DateOnly heute, CancellationToken ct)
    {
        var verzug = await termine.VerzugAsync(zeilen.Select(z => z.Termin), heute, ct);
        return [.. zeilen.Select(z =>
        {
            var offen = Lieferregel.Offen(z.Menge, z.Geliefert, erledigt: false);
            return new TerminZeile(z.Auftrag, z.Position, z.Einteilung, z.Termin, verzug.GetValueOrDefault(z.Termin), z.Kunde, z.Partner, z.Bestellnummer, z.Artikel, z.Index, z.Zeichnungsnummer, z.Bezeichnung, z.Menge, z.Geliefert, offen,
                Einheiten.Anzeige(z.Einheit), z.Wunschtermin, z.Halt, z.Aenderung, z.Betreuer, Rueckstandsregel.Wert(offen, z.Preis, z.Preiseinheit), z.Waehrung);
        })];
    }

    /// <summary>Die nächsten offenen Lieferungen der Partnernummern, das Überfällige zuerst.</summary>
    public async Task<IReadOnlyList<TerminZeile>> NaechsteAsync(IReadOnlyList<string> nummern, int anzahl, CancellationToken ct) =>
        await FertigAsync(await Roh(Offene().Where(x => nummern.Contains(x.Auftrag.Partner)).OrderBy(x => x.Teil.BestaetigterTermin).ThenBy(x => x.Auftrag.Nummer).ThenBy(x => x.Position.Nummer).ThenBy(x => x.Teil.Nummer).Take(anzahl)).ToListAsync(ct), Auftragsdienst.Heute(), ct);

    /// <summary>Rückstand, je Kunde die längste Verspätung zuerst, und wie oft der zugesagte Tag gehalten wurde.</summary>
    public async Task<Rueckstandsausgabe> RueckstandAsync(CancellationToken ct)
    {
        var heute = Auftragsdienst.Heute();
        var stichtag = await termine.StichtagAsync(heute, ct);
        var gruppen = await Offene().Where(x => x.Teil.BestaetigterTermin < stichtag).GroupBy(x => new { x.Auftrag.Partner, x.Auftrag.Waehrung }).Select(g => new
        {
            g.Key.Partner,
            g.Key.Waehrung,
            Kunde = g.Max(x => x.Auftrag.Kunde)!,
            Lieferungen = g.Count(),
            Auftraege = g.Select(x => x.Auftrag.Id).Distinct().Count(),
            Aeltester = g.Min(x => x.Teil.BestaetigterTermin)!.Value,
            Wert = g.Sum(x => Math.Round((x.Teil.Menge - x.Teil.Geliefert) * (x.Position.Preis ?? 0m) / x.Position.Preiseinheit, 2)),
        }).ToListAsync(ct);
        var kunden = gruppen.GroupBy(g => g.Partner).Select(g => new
        {
            Partner = g.Key,
            g.First().Kunde,
            Lieferungen = g.Sum(x => x.Lieferungen),
            Auftraege = g.Sum(x => x.Auftraege),
            Aeltester = g.Min(x => x.Aeltester),
            Wert = Betraege(g.Select(x => (x.Waehrung, x.Wert))),
        }).OrderBy(k => k.Aeltester).ThenByDescending(k => k.Lieferungen).ThenBy(k => k.Partner, StringComparer.Ordinal).ToList();
        var verzug = await termine.VerzugAsync(kunden.Take(KundenMax).Select(k => k.Aeltester), heute, ct);
        var (puenktlich, alle) = await TreueAsync(heute.AddDays(-TreueTage), stichtag, ct);
        return new(heute, kunden.Sum(k => k.Lieferungen), kunden is [var erster, ..] ? verzug.GetValueOrDefault(erster.Aeltester) : 0, Betraege(gruppen.Select(g => (g.Waehrung, g.Wert))),
            [.. kunden.Take(KundenMax).Select(k => new Kundenrueckstand(k.Partner, k.Kunde, k.Lieferungen, k.Auftraege, k.Aeltester, verzug.GetValueOrDefault(k.Aeltester), k.Wert))], kunden.Count, Rueckstandsregel.Termintreue(puenktlich, alle), alle, TreueTage);
    }

    /// <summary>Dieselbe Regel wie <see cref="Rueckstandsregel.Puenktlich"/>, in der Datenbank gezählt. Storniertes zählt nicht.</summary>
    private async Task<(int Puenktlich, int Alle)> TreueAsync(DateOnly von, DateOnly vor, CancellationToken ct)
    {
        Expression<Func<EinteilungEintrag, bool>> imZeitraum = t => t.BestaetigterTermin >= von && t.BestaetigterTermin < vor;
        var zugesagt = from t in db.Einteilungen.AsNoTracking().Where(imZeitraum)
                       join p in db.Positionen.AsNoTracking() on t.PositionId equals p.Id
                       where p.Status != Positionsstatus.Offen && p.Status != Positionsstatus.Storniert
                       select new { t.Erledigt, Termin = t.BestaetigterTermin!.Value, Letzte = db.Lieferungen.Where(l => l.EinteilungId == t.Id && l.RuecknahmeAm == null).Max(l => (DateOnly?)l.Datum) };
        var zahl = await zugesagt.GroupBy(x => 1).Select(g => new { Alle = g.Count(), Puenktlich = g.Count(x => x.Erledigt && x.Letzte <= x.Termin) }).FirstOrDefaultAsync(ct);
        return (zahl?.Puenktlich ?? 0, zahl?.Alle ?? 0);
    }

    public static IReadOnlyList<Betragszeile> Betraege(IEnumerable<(string Waehrung, decimal Betrag)> werte) =>
        [.. werte.GroupBy(w => w.Waehrung).Select(g => new Betragszeile(g.Key, g.Sum(w => w.Betrag))).OrderByDescending(w => w.Betrag)];
}
