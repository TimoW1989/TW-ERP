using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Nummern;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Startwert des Kreises <c>material.charge</c>: höchste vorhandene <c>JJ-NNNNNN</c> des Jahres im Mandanten.</summary>
internal sealed class ChargenNummernbestand(MaterialDbContext db) : INummernkreisBestand
{
    public IReadOnlyList<string> Kreise { get; } = [Chargenregeln.Nummernkreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default)
    {
        var j = jahr ?? DateTime.Now.Year;
        var anfang = Nummernformat.Anfang(Chargenregeln.Nummernformat, j);
        var vorhandene = await db.Chargen.AsNoTracking().Where(c => c.Nummer.StartsWith(anfang)).Select(c => c.Nummer).ToListAsync(ct);
        return Chargenregeln.HoechsteLaufnummer(j, vorhandene);
    }
}
