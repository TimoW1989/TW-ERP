using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Preise.Demo;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Demodaten des Moduls Preise (<see cref="Demostamm"/>).</summary>
internal sealed class PreiseDemodaten(PreiseDbContext db, INummernkreise nummern) : IDemodaten
{
    private const string Quelle = "Demodaten";

    /// <summary>Idempotent: fehlende Listen werden angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var jetzt = DateTimeOffset.UtcNow;
        var vorhanden = await db.Preislisten.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant).Select(l => l.Nummer).Distinct().ToListAsync(ct);
        foreach (var d in Demostamm.Listen.Where(d => !vorhanden.Contains(d.Nummer)))
        {
            var l = new PreislisteEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Nummer = d.Nummer,
                Versionsnummer = 1,
                Bezeichnung = d.Bezeichnung,
                Kunde = d.Kunde,
                Kundenname = d.Kundenname,
                Waehrung = "EUR",
                GueltigAb = d.GueltigAb,
                GueltigBis = d.GueltigBis,
                Status = Listenstatus.Freigegeben,
                Bemerkung = Demostamm.Bemerkung,
                ErstelltVon = Quelle,
                GeaendertVon = Quelle,
                FreigegebenVon = Quelle,
                FreigegebenAm = jetzt,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            };
            foreach (var zeile in d.Zeilen)
            {
                var z = new PreiszeileEintrag { Id = Guid.CreateVersion7(), ListeId = l.Id };
                z.Uebernehmen(zeile, null);
                l.Zeilen.Add(z);
            }
            db.Preislisten.Add(l);
        }
        await db.SaveChangesAsync(ct);
        await nummern.NachziehenAsync(Listenregeln.Nummernkreis, Demostamm.Listen[^1].Nummer, ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Zeilen fallen per CASCADE.
        await db.Preislisten.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einstellungen.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
    }
}
