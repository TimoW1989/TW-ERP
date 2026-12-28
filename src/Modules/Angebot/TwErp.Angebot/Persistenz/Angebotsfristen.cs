using Microsoft.EntityFrameworkCore;
using TwErp.Angebot.Domain;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Angebot.Persistenz;

/// <summary>
/// Gültigkeit ausgegebener und versendeter Angebote für die Leitungsübersicht. Die Liste (VA22) filtert mit denselben Bedingungen, damit jede Zahl zu genau ihren Zeilen führt.
/// </summary>
internal sealed class Angebotsfristen(AngebotDbContext db, IBerechtigungen rechte) : IFristenuebersicht
{
    /// <summary>Filterwert für Angebote ohne Bearbeiter.</summary>
    public const string Niemand = "-";

    public async Task<Fristenzeile?> LesenAsync(Zeitgrenzen grenzen, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(AngebotBerechtigungen.Sehen, ct))
        {
            return null;
        }
        var zahlen = await Laufende(db.Angebote.AsNoTracking(), grenzen.Heute).Where(a => a.GueltigBis <= grenzen.Wochenende).GroupBy(a => a.Betreuer)
            .Select(g => new Fristzahl(g.Key, g.Count(a => a.GueltigBis < grenzen.Heute), g.Count(a => a.GueltigBis == grenzen.Heute), g.Count(a => a.GueltigBis >= grenzen.Heute))).ToListAsync(ct);
        return new("Angebote", "VA22", zahlen);
    }

    /// <summary>Beim Entwurf läuft noch keine Frist, Abgelöste und Verworfene haben keine mehr. Der offene Rest einer Bestellung zählt, solange er gilt.</summary>
    private static IQueryable<AngebotEintrag> Laufende(IQueryable<AngebotEintrag> abfrage, DateOnly heute) =>
        abfrage.Where(a => a.Status == Angebotsstatus.Freigegeben || a.Status == Angebotsstatus.Versendet || (a.RestOffen && a.GueltigBis >= heute));

    /// <summary>Ohne <paramref name="faellig"/> bleibt die Abfrage, wie sie ist.</summary>
    public static IQueryable<AngebotEintrag> ImZeitraum(IQueryable<AngebotEintrag> abfrage, Faelligkeit? faellig, Zeitgrenzen g) => faellig switch
    {
        Faelligkeit.Ueberfaellig => Laufende(abfrage, g.Heute).Where(a => a.GueltigBis < g.Heute),
        Faelligkeit.Heute => Laufende(abfrage, g.Heute).Where(a => a.GueltigBis == g.Heute),
        Faelligkeit.Woche => Laufende(abfrage, g.Heute).Where(a => a.GueltigBis >= g.Heute && a.GueltigBis <= g.Wochenende),
        _ => abfrage,
    };

    public static IQueryable<AngebotEintrag> Bei(IQueryable<AngebotEintrag> abfrage, string? bei)
    {
        if (string.IsNullOrWhiteSpace(bei))
        {
            return abfrage;
        }
        var name = bei.Trim() == Niemand ? null : bei.Trim();
        return abfrage.Where(a => a.Betreuer == name);
    }
}
