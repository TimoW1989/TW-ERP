using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Nummern;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Höchste vergebene Nummer je Jahr, falls der Zählerstand fehlt.</summary>
internal sealed class Rueckfragennummern(VorgangDbContext db) : INummernkreisBestand
{
    public IReadOnlyList<string> Kreise { get; } = [Rueckfragenregeln.Nummernkreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default)
    {
        var beginn = string.Create(CultureInfo.InvariantCulture, $"RF-{jahr}-");
        // Über 9999 wächst die Nummer um eine Stelle: erst die Länge, dann der Text.
        var hoechste = await db.Rueckfragen.AsNoTracking().Where(r => r.Nummer.StartsWith(beginn)).OrderByDescending(r => r.Nummer.Length).ThenByDescending(r => r.Nummer).Select(r => r.Nummer).FirstOrDefaultAsync(ct);
        return long.TryParse(hoechste?[beginn.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}
