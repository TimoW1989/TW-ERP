using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Antwort der Übersicht; <paramref name="Heute"/> und <paramref name="Wochenende"/> gelten auch für Listen, die der Browser selbst zählt.</summary>
public sealed record Leitungsstand(DateOnly Heute, DateOnly Wochenende, IReadOnlyList<Fristenzeile> Zeilen);

/// <summary>Leitungsübersicht der Startseite unter <c>/api/vorgang/leitung</c>: Fristen aller Module, bei wem sie liegen.</summary>
internal static class Leitungsuebersicht
{
    public static void MapLeitung(this RouteGroupBuilder api) => api.MapGet("/leitung", Lesen).Berechtigung(VorgangBerechtigungen.LeitungSehen);

    private static async Task<IResult> Lesen(IEnumerable<IFristenuebersicht> quellen, TimeProvider zeit, CancellationToken ct)
    {
        var grenzen = Zeitgrenzen.Zu(zeit.GetUtcNow());
        List<Fristenzeile> zeilen = [];
        // Nacheinander: Eine Anfrage hält höchstens eine Verbindung.
        foreach (var quelle in quellen)
        {
            if (await quelle.LesenAsync(grenzen, ct) is { } zeile)
            {
                zeilen.Add(zeile);
            }
        }
        return Results.Ok(new Leitungsstand(grenzen.Heute, grenzen.Wochenende, zeilen));
    }
}

/// <summary>Offene Aufgaben aller Rollen, soweit der Benutzer das Objekt lesen darf.</summary>
internal sealed class Aufgabenfristen(AufgabenEndpunkte.Zugriff zugriff) : IFristenuebersicht
{
    public async Task<Fristenzeile?> LesenAsync(Zeitgrenzen grenzen, CancellationToken ct = default)
    {
        if (!await zugriff.HatAsync(VorgangBerechtigungen.AlleSehen, ct))
        {
            return null;
        }
        var offen = AufgabenEndpunkte.ImStand((await zugriff.SichtbarAsync(ct)).AsNoTracking(), Aufgabenstand.Offen, grenzen.Jetzt);
        var zahlen = await offen.Where(a => a.Frist < grenzen.NaechsteWoche).GroupBy(a => a.Zustaendig ?? a.Rolle)
            .Select(g => new Fristzahl(g.Key, g.Count(a => a.Frist < grenzen.Jetzt), g.Count(a => a.Frist >= grenzen.Jetzt && a.Frist < grenzen.Morgen), g.Count(a => a.Frist >= grenzen.Jetzt)))
            .ToListAsync(ct);
        return new("Aufgaben", "SBWP", zahlen);
    }
}
