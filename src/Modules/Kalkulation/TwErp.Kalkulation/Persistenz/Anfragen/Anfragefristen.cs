using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <summary>
/// Angebotsfristen offener Anfragen für die Leitungsübersicht. Die Liste (KA22) filtert mit denselben Bedingungen, damit jede Zahl
/// zu genau ihren Zeilen führt.
/// </summary>
internal sealed class Anfragefristen(KalkulationDbContext db, IBerechtigungen rechte) : IFristenuebersicht
{
    /// <summary>Filterwert für Anfragen, die niemandem zugeordnet sind.</summary>
    public const string Niemand = "-";

    public async Task<Fristenzeile?> LesenAsync(Zeitgrenzen grenzen, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(KalkulationBerechtigungen.AnfrageSehen, ct))
        {
            return null;
        }
        var zahlen = await db.Anfragen.AsNoTracking().Where(a => a.Status == Anfragestatus.Offen && a.Angebotsfrist <= grenzen.Wochenende)
            .Select(Fristlage(db)).GroupBy(l => l.Bei)
            .Select(g => new Fristzahl(g.Key, g.Count(l => l.Frist < grenzen.Heute), g.Count(l => l.Frist == grenzen.Heute), g.Count(l => l.Frist >= grenzen.Heute))).ToListAsync(ct);
        return new("Anfragen", "KA22", zahlen);
    }

    private sealed class Lage
    {
        public Guid Id { get; init; }

        public string? Bei { get; init; }

        public DateOnly? Frist { get; init; }
    }

    /// <summary>Solange eine Position zu kalkulieren ist, liegt die Anfrage bei der Kalkulation; bei offener Rückfrage oder fertig kalkuliert beim Vertrieb.</summary>
    private static Expression<Func<AnfrageEintrag, Lage>> Fristlage(KalkulationDbContext db) => a => new Lage
    {
        Id = a.Id,
        Frist = a.Angebotsfrist,
        Bei = db.Anfragepositionen.Any(p => p.AnfrageId == a.Id && !p.RueckfrageOffen && p.Stand != Positionsstand.Freigegeben && p.Stand != Positionsstand.NichtMachbar) ? a.Kalkulator : a.Vertrieb,
    };

    public static IQueryable<AnfrageEintrag> ImZeitraum(IQueryable<AnfrageEintrag> abfrage, Faelligkeit? faellig, Zeitgrenzen g) => faellig switch
    {
        Faelligkeit.Ueberfaellig => abfrage.Where(a => a.Angebotsfrist < g.Heute),
        Faelligkeit.Heute => abfrage.Where(a => a.Angebotsfrist == g.Heute),
        Faelligkeit.Woche => abfrage.Where(a => a.Angebotsfrist >= g.Heute && a.Angebotsfrist <= g.Wochenende),
        _ => abfrage,
    };

    public static IQueryable<AnfrageEintrag> Bei(IQueryable<AnfrageEintrag> abfrage, KalkulationDbContext db, string? bei)
    {
        if (string.IsNullOrWhiteSpace(bei))
        {
            return abfrage;
        }
        var name = bei.Trim() == Niemand ? null : bei.Trim();
        var passend = db.Anfragen.Select(Fristlage(db)).Where(l => l.Bei == name).Select(l => l.Id);
        return abfrage.Where(a => passend.Contains(a.Id));
    }
}
