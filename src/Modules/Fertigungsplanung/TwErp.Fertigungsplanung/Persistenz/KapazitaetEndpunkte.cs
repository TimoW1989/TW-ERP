using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Fertigungsplanung.Domain;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Fertigungsplanung.Persistenz;

/// <param name="GesperrteNichtEnthalten">Gesperrte Arbeitsplätze haben keine verplanbare Kapazität und fehlen in der Übersicht.</param>
public sealed record KapazitaetsuebersichtAusgabe(
    DateOnly Von,
    DateOnly Bis,
    IReadOnlyList<UebersichtWoche> Wochen,
    IReadOnlyList<UebersichtGruppe> Gruppen,
    IReadOnlyList<decimal> Stunden,
    decimal Summe,
    int GesperrteNichtEnthalten);

/// <summary>Kapazitätsübersicht (CM01): reine Leseabfrage über alle freigegebenen Arbeitsplätze des Mandanten.</summary>
internal static class KapazitaetEndpunkte
{
    public static void MapKapazitaet(this RouteGroupBuilder api) => api.MapGet("/kapazitaet/uebersicht", Uebersicht).Berechtigung(FertigungsplanungBerechtigungen.ArbeitsplatzSehen);

    /// <param name="ab">Tag in der ersten Woche (Standard: heute); die Übersicht beginnt am Montag.</param>
    /// <param name="wochen">Anzahl Kalenderwochen, Standard 8, höchstens 26.</param>
    private static async Task<IResult> Uebersicht(DateOnly? ab, int? wochen, FertigungsplanungDbContext db, CancellationToken ct)
    {
        var anzahl = wochen ?? Kapazitaetsuebersicht.StandardWochen;
        if (anzahl is < 1 or > Kapazitaetsuebersicht.MaxWochen)
        {
            return Antworten.Ungueltig("Zeitraum", "wochen", $"Die Übersicht umfasst 1 bis {Kapazitaetsuebersicht.MaxWochen} Wochen.");
        }
        var beginn = Kapazitaetsrechnung.Wochenbeginn(ab ?? DateOnly.FromDateTime(DateTime.Now));
        var ende = beginn.AddDays((anzahl * 7) - 1);

        var gruppen = await db.Gruppen.AsNoTracking().ToDictionaryAsync(g => g.Id, ct);
        var modelle = await db.Schichtmodelle.AsNoTracking().ToDictionaryAsync(s => s.Id, ct);
        var plaetze = await db.Arbeitsplaetze.AsNoTracking().ToListAsync(ct);
        var kalender = await db.Kalendertage.AsNoTracking()
            .Where(k => k.Datum >= beginn && k.Datum <= ende)
            .Select(k => new Kalendertag(k.Datum, k.Bezeichnung))
            .ToListAsync(ct);

        var aktiv = plaetze.Where(a => !a.Gesperrt).Select(a => new UebersichtPlatz(
            a.Nummer,
            a.Bezeichnung,
            gruppen[a.GruppeId].Nummer,
            gruppen[a.GruppeId].Bezeichnung,
            new Kapazitaetsparameter(a.Plaetze, a.NutzungsgradProzent, Schichtumwandlung.ZuDomain(modelle[a.SchichtmodellId]))));
        var e = Kapazitaetsuebersicht.Berechne(aktiv, kalender, beginn, anzahl);
        return Results.Ok(new KapazitaetsuebersichtAusgabe(e.Von, e.Bis, e.Wochen, e.Gruppen, e.Stunden, e.Summe, plaetze.Count(a => a.Gesperrt)));
    }
}
