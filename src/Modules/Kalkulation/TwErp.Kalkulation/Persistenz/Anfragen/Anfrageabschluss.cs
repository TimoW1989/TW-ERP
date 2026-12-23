using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Contracts;
using TwErp.Kalkulation.Domain.Anfragen;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <summary>Vertrag <see cref="IAnfrageabschluss"/>: Die Anfrage folgt ihrem Angebot, damit niemand den Stand zweimal pflegt.</summary>
internal sealed class Anfrageabschluss(KalkulationDbContext db) : IAnfrageabschluss
{
    public async Task<bool> MeldenAsync(int anfrage, Mappenstatus status, string? grund = null, string? text = null, CancellationToken ct = default)
    {
        if (status is not (Mappenstatus.Angeboten or Mappenstatus.Verloren))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "Ein Angebot meldet nur Angeboten oder Verloren.");
        }
        var verloren = status == Mappenstatus.Verloren;
        if (await db.Anfragen.FirstOrDefaultAsync(a => a.Nummer == anfrage, ct) is not { } a
            // Wieder geöffnetes Angebot: Die Anfrage ist dann auch nicht mehr verloren. Eine abgelehnte bleibt es.
            || !(verloren ? a.Status is Anfragestatus.Offen or Anfragestatus.Angeboten : a.Status is Anfragestatus.Offen or Anfragestatus.Verloren)
            || (verloren && Positionsregeln.Grundfehler(Positionsregeln.Abschlussgruende, grund, text).Count > 0))
        {
            return false;
        }
        var jetzt = DateTimeOffset.UtcNow;
        (a.Status, a.Abschlussgrund, a.Abschlusstext, a.AbgeschlossenAm, a.GeaendertAm) = (verloren ? Anfragestatus.Verloren : Anfragestatus.Angeboten, verloren ? grund : null, verloren ? text : null, jetzt, jetzt);
        a.Version++;
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Jemand arbeitet gerade an der Anfrage; sein Stand geht vor.
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
