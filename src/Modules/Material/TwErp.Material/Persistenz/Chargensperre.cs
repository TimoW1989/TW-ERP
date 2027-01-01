using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Objekte;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Vertrag <see cref="IChargensperre"/>. Meldet dieselben Ereignisse wie die Sperre von Hand.</summary>
internal sealed class Chargensperre(MaterialDbContext db, TimeProvider zeit) : IChargensperre
{
    public Task<Chargensperrbefund> SperrenAsync(string nummer, Objektbezug ausloeser, string grund, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(grund);
        var text = grund.Trim();
        return SchreibenAsync(nummer, ausloeser, text[..Math.Min(text.Length, Chargenregeln.TextMaxLaenge)], ct);
    }

    public Task<Chargensperrbefund> FreigebenAsync(string nummer, Objektbezug ausloeser, CancellationToken ct = default) => SchreibenAsync(nummer, ausloeser, null, ct);

    private async Task<Chargensperrbefund> SchreibenAsync(string nummer, Objektbezug ausloeser, string? grund, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ausloeser);
        var bezug = $"{ausloeser.Modul}/{ausloeser.Objektart}/{ausloeser.Schluessel}";
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await ChargenEndpunkte.SperrenAsync(db, [nummer], null, ct);
        db.ChangeTracker.Clear();
        if (await db.Chargen.FirstOrDefaultAsync(c => c.Nummer == nummer, ct) is not { } c)
        {
            return Chargensperrbefund.NichtGefunden;
        }
        var gesperrt = c.Status == nameof(Chargenstatus.Gesperrt);
        if (gesperrt && c.Sperrbezug != bezug)
        {
            return Chargensperrbefund.Fremd;
        }
        if (gesperrt ? c.Sperrgrund == grund : grund is null)
        {
            return Chargensperrbefund.Unveraendert;
        }
        var jetzt = zeit.GetUtcNow();
        if (grund is null)
        {
            (c.Status, c.Sperrgrund, c.Sperrbezug, c.GesperrtAm) = (nameof(Chargenstatus.Frei), null, null, null);
            db.Veroeffentlichen(new ChargeFreigegeben(c.Nummer, c.ArtikelNummer));
        }
        else
        {
            (c.Status, c.Sperrgrund, c.Sperrbezug, c.GesperrtAm) = (nameof(Chargenstatus.Gesperrt), grund, bezug, c.GesperrtAm ?? jetzt);
            if (!gesperrt)
            {
                db.Veroeffentlichen(new ChargeGesperrt(c.Nummer, c.ArtikelNummer));
            }
        }
        c.GeaendertAm = jetzt;
        Antworten.NaechsteVersion(db, c, c.Version);
        await db.SaveChangesAsync(ct);
        await transaktion.CommitAsync(ct);
        return grund is null ? Chargensperrbefund.Freigegeben : Chargensperrbefund.Gesperrt;
    }
}
