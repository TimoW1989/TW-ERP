using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Demodaten der Kalkulation: Beispielkalkulationen „Konsole 3 mm“, „Welle Ø40×120 C45“ (mit Detailkalkulation) und
/// „Distanzbuchse“ (Preiseinheit 100, Fremdarbeitsgang je kg, Einmalkosten),
/// Schnittwerte als Richtwerte und die Bausteinbibliothek. Idempotent: Fehlendes wird ergänzt.
/// </summary>
internal sealed class KalkulationDemodaten(KalkulationDbContext db, INummernkreise nummern) : IDemodaten
{
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        await KonsoleAsync(mandant, ct);
        await NeuAnlegenAsync(mandant, Beispielkalkulation.Welle(), ct);
        await NeuAnlegenAsync(mandant, Beispielkalkulation.Distanzbuchse(), ct);
        await SchnittwerteAsync(db, mandant, ct);
        await BausteineAsync(mandant, ct);
    }

    /// <summary>Fehlende Richtwerte in die Schnittwerttabelle des Mandanten übernehmen; liefert (angelegt, vorhanden).</summary>
    public static async Task<(int Angelegt, int Vorhanden)> SchnittwerteAsync(KalkulationDbContext db, string mandant, CancellationToken ct)
    {
        var vorhanden = (await db.Schnittwerte.IgnoreQueryFilters().Where(s => s.MandantNummer == mandant)
            .Select(s => new { s.Werkstoffgruppe, s.Bearbeitung, s.Schneidstoff }).ToListAsync(ct))
            .Select(s => (s.Werkstoffgruppe, s.Bearbeitung, s.Schneidstoff)).ToHashSet();
        var jetzt = DateTimeOffset.UtcNow;
        var neu = Schnittwerte.Richtwerte.Where(r => !vorhanden.Contains((r.Werkstoffgruppe, r.Bearbeitung, r.Schneidstoff))).ToList();
        db.Schnittwerte.AddRange(neu.Select(r => SchnittwertEintrag.Aus(r, mandant, jetzt)));
        await db.SaveChangesAsync(ct);
        return (neu.Count, vorhanden.Count);
    }

    private async Task BausteineAsync(string mandant, CancellationToken ct)
    {
        var namen = (await db.Bausteinvorlagen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).Select(b => b.Name).ToListAsync(ct)).ToHashSet();
        var jetzt = DateTimeOffset.UtcNow;
        foreach (var (name, elemente) in Beispielkalkulation.Bausteine().Where(b => !namen.Contains(b.Name)))
        {
            db.Bausteinvorlagen.Add(new BausteinvorlageEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Name = name, Elemente = DetailJson.SchreibeElemente(elemente), GeaendertAm = jetzt, Version = 1 });
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task NeuAnlegenAsync(string mandant, Kalkulationsauftrag beispiel, CancellationToken ct)
    {
        if (await db.Kalkulationen.IgnoreQueryFilters().AnyAsync(k => k.MandantNummer == mandant && k.Bezeichnung == beispiel.Bezeichnung, ct))
        {
            return;
        }
        var jetzt = DateTimeOffset.UtcNow;
        var nummer = checked((int)(await nummern.NaechsteAsync(KalkulationNummernbestand.Kreis, ct)).Laufnummer);
        var eintrag = new KalkulationEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Nummer = nummer, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
        eintrag.Uebernehmen(beispiel);
        db.Kalkulationen.Add(eintrag);
        await db.SaveChangesAsync(ct);
    }

    private async Task KonsoleAsync(string mandant, CancellationToken ct)
    {
        var beispiel = Beispielkalkulation.Konsole();
        var vorhanden = await db.Kalkulationen.IgnoreQueryFilters().Include(k => k.Arbeitsgaenge)
            .FirstOrDefaultAsync(k => k.MandantNummer == mandant && k.Bezeichnung == beispiel.Bezeichnung, ct);
        if (vorhanden is not null)
        {
            // Demo aus der Zeit vor den Arbeitsplätzen: Verweise auf die Demo-Arbeitsplätze nachtragen.
            foreach (var ag in vorhanden.Arbeitsgaenge.Where(a => a.Arbeitsplatz is null))
            {
                ag.Arbeitsplatz = beispiel.Arbeitsgaenge.FirstOrDefault(b => b.Nummer == ag.Nummer && b.MaschinensatzEuro + b.LohnsatzEuro == ag.MaschinensatzEuro + ag.LohnsatzEuro)?.Arbeitsplatz;
            }
            await db.SaveChangesAsync(ct);
            return;
        }
        await NeuAnlegenAsync(mandant, beispiel, ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Kindzeilen löscht die Datenbank (ON DELETE CASCADE).
        await db.Kalkulationen.IgnoreQueryFilters().Where(k => k.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Schnittwerte.IgnoreQueryFilters().Where(s => s.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Bausteinvorlagen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
    }
}
