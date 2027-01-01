using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Persistenz;

namespace TwErp.Vorgang.Persistenz;

/// <summary>
/// Eigene Demodaten braucht das Modul nicht: Der Wächter leitet die Aufgaben aus den Demodaten der Fachmodule ab, und Rückfragen legen sie selbst an (<see cref="Demofragen"/>). Zurücksetzen leert den
/// Mandanten; danach stoßen die Fachmodule mit ihren neuen Demodaten den Abgleich an.
/// </summary>
internal sealed class VorgangDemodaten(VorgangDbContext db) : IDemodaten
{
    public Task AnlegenAsync(string mandant, CancellationToken ct = default) => Task.CompletedTask;

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await db.Aufgaben.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Rueckfragen.IgnoreQueryFilters().Where(r => r.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Vertretungen.IgnoreQueryFilters().Where(v => v.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einstellungen.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Waechterlaeufe.IgnoreQueryFilters().Where(w => w.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
    }
}
