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
        var vorhanden = await db.Kalkulationen.IgnoreQueryFilters().Include(k => k.Arbeitsgaenge)
            .FirstOrDefaultAsync(k => k.MandantNummer == mandant && k.Bezeichnung == beispiel.Bezeichnung, ct);
        if (vorhanden is not null)
        {
            // Demo aus der Zeit vor den Arbeitsplätzen: Verweise auf die Demo-Arbeitsplätze nachtragen.
            foreach (var ag in vorhanden.Arbeitsgaenge.Where(a => a.Arbeitsplatz is null))
            {
                ag.Arbeitsplatz = beispiel.Arbeitsgaenge.FirstOrDefault(b => b.Nummer == ag.Nummer && b.StundensatzEuro == ag.StundensatzEuro)?.Arbeitsplatz;
            }
            await db.SaveChangesAsync(ct);
            return;
        }

        var jetzt = DateTimeOffset.UtcNow;
        var nummer = (await db.Kalkulationen.IgnoreQueryFilters().Where(k => k.MandantNummer == mandant).MaxAsync(k => (int?)k.Nummer, ct) ?? 0) + 1;
        var eintrag = new KalkulationEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Nummer = nummer, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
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
