using Microsoft.EntityFrameworkCore;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>Vertrag <see cref="IBetriebsmitteluebergabe"/>.</summary>
internal sealed class Betriebsmitteluebergabe(RessourcenDbContext db) : IBetriebsmitteluebergabe
{
    public async Task<IReadOnlyList<Uebergabesatz>> OffeneAsync(Betriebsmittelart art, CancellationToken ct = default) =>
        [.. (await db.Betriebsmittel.AsNoTracking().Where(b => b.Art == art.ToString()).OrderBy(b => b.Nummer).ToListAsync(ct)).Select(b => new Uebergabesatz(b.Nummer, b.Bezeichnung, Enum.Parse<Betriebsmittelstatus>(b.Status), Enum.Parse<Eigentum>(b.Eigentum),
            b.Kunde, b.Partner, b.Kundenkennzeichnung, b.ArbeitsplatzNummer, b.Standort, b.FaelligAm, b.AnschaffungswertEuro, b.Bemerkung))];

    /// <summary>Sichern statt Massenänderung: So zieht der Fristenwächter die alten Aufgaben gleich zurück.</summary>
    public async Task BestaetigenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default)
    {
        foreach (var b in await db.Betriebsmittel.Where(b => nummern.Contains(b.Nummer)).ToListAsync(ct))
        {
            b.UebergebenAm = DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync(ct);
    }
}
