using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Offene Rückfragen für den Demomandanten, mit den Aufgaben, die auch eine echte hätte. Die Frist liegt weit weg, damit sie nicht über Nacht überfällig werden.</summary>
internal sealed class Demofragen(VorgangDbContext db, Rueckfragendienst dienst, IBenutzerverzeichnis verzeichnis, INummernkreise nummern) : IDemofragen
{
    private const int FristTage = 21;

    public async Task AnlegenAsync(Demofrage frage, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(frage);
        var heute = Betriebsuhr.Heute();
        var nummer = FormattableString.Invariant($"RF-{heute.Year}-{frage.Laufend:0000}");
        if (await db.Rueckfragen.AnyAsync(r => r.Nummer == nummer || (r.Typ == frage.Typ && r.Objektschluessel == frage.Schluessel), ct)
            || (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(p => p.Rollen.Contains(frage.Absenderrolle)) is not { } person)
        {
            return;
        }
        await dienst.DemoAsync(frage, nummer, person, heute.AddDays(FristTage), ct);
        await db.SaveChangesAsync(ct);
        await nummern.NachziehenAsync(Rueckfragenregeln.Nummernkreis, nummer, ct);
    }
}
