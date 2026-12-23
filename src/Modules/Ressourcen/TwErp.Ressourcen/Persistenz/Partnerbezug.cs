using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Objekte;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>Kunden im Eigentum der Betriebsmittel für Löschschutz und Zuordnungsliste des Moduls Partner.</summary>
internal sealed class Partnerbezug(RessourcenDbContext db) : IPartnerbezug
{
    public string Modul => RessourcenModule.Kennung;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) =>
        Partnerzuordnungen.Verwendung((await db.Betriebsmittel.AsNoTracking().Where(b => b.Partner != null && partnernummern.Contains(b.Partner)).GroupBy(b => b.Partner!)
            .Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct)).Select(g => (g.Key, g.Anzahl, "Betriebsmittel", "Betriebsmittel")));

    public async Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) =>
        [.. Partnerzuordnungen.Freitexte((await db.Betriebsmittel.AsNoTracking().Where(b => b.Kunde != null && b.Partner == null).Select(b => new { b.Kunde, b.Nummer }).ToListAsync(ct))
            .Select(b => (b.Kunde!, b.Nummer)), "Betriebsmittel")];

    /// <summary>Betriebsmittel hängen nicht am Kunden als Schlüssel: kein Konflikt möglich.</summary>
    public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

    public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Partnerzuordnungen.ZuordnenAsync(db, db.Betriebsmittel, zuordnungen, ct);

    public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => Partnerzuordnungen.ZuruecknehmenAsync(db, db.Betriebsmittel, lauf, ct);
}
