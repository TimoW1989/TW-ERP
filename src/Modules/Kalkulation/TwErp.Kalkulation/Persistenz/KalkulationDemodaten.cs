using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Demo;
using TwErp.Kernel.Persistenz;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Demodaten der Kalkulation: die Beispielkalkulation „Konsole 3 mm“.</summary>
internal sealed class KalkulationDemodaten(KalkulationDbContext db) : IDemodaten
{
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var beispiel = Beispielkalkulation.Konsole();
        var vorhanden = await db.Kalkulationen.IgnoreQueryFilters()
            .AnyAsync(k => k.MandantNummer == mandant && k.Bezeichnung == beispiel.Bezeichnung, ct);
        if (vorhanden)
        {
            return;
        }

        var jetzt = DateTimeOffset.UtcNow;
        var eintrag = new KalkulationEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
        eintrag.Uebernehmen(beispiel);
        db.Kalkulationen.Add(eintrag);
        await db.SaveChangesAsync(ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Kindzeilen löscht die Datenbank (ON DELETE CASCADE).
        await db.Kalkulationen.IgnoreQueryFilters().Where(k => k.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
    }
}
