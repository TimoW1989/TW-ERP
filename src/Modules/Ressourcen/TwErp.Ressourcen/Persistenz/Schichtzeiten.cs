using Microsoft.EntityFrameworkCore;
using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>Vertrag <see cref="ISchichtzeiten"/> über Schichtmodell und Betriebskalender.</summary>
internal sealed class Schichtzeiten(RessourcenDbContext db) : ISchichtzeiten
{
    public async Task<IReadOnlyList<Schichtfenster>> FensterAsync(string arbeitsplatz, DateOnly von, DateOnly bis, CancellationToken ct = default)
    {
        var modell = await (from a in db.Arbeitsplaetze.AsNoTracking()
                            join m in db.Schichtmodelle.AsNoTracking() on a.SchichtmodellId equals m.Id
                            where a.Nummer == arbeitsplatz
                            select m).FirstOrDefaultAsync(ct);
        if (modell is null || bis < von)
        {
            return [];
        }
        var frei = (await db.Kalendertage.AsNoTracking().Where(k => k.Datum >= von && k.Datum <= bis).Select(k => k.Datum).ToListAsync(ct)).ToHashSet();
        return Schichtfolge.Fenster(Schichtumwandlung.ZuDomain(modell), von, bis, frei);
    }
}
