using Microsoft.EntityFrameworkCore;
using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>Implementiert den Vertrag <see cref="IArbeitsplatzAuskunft"/> über den Arbeitsplatzstamm des Mandanten.</summary>
internal sealed class ArbeitsplatzAuskunft(RessourcenDbContext db) : IArbeitsplatzAuskunft
{
    public async Task<IReadOnlyList<ArbeitsplatzInfo>> AlleAsync(CancellationToken ct = default) =>
        [.. (await Abfrage(db.Arbeitsplaetze).ToListAsync(ct)).Select(Info).OrderBy(a => a.Nummer, StringComparer.Ordinal)];

    public async Task<IReadOnlyDictionary<string, ArbeitsplatzInfo>> LesenAsync(IEnumerable<string> nummern, CancellationToken ct = default)
    {
        var gesucht = nummern.Distinct(StringComparer.Ordinal).ToList();
        if (gesucht.Count == 0)
        {
            return new Dictionary<string, ArbeitsplatzInfo>();
        }
        var liste = await Abfrage(db.Arbeitsplaetze.Where(a => gesucht.Contains(a.Nummer))).ToListAsync(ct);
        return liste.Select(Info).ToDictionary(a => a.Nummer, StringComparer.Ordinal);
    }

    private sealed record Zeile(ArbeitsplatzEintrag Platz, ArbeitsplatzgruppeEintrag Gruppe);

    private IQueryable<Zeile> Abfrage(IQueryable<ArbeitsplatzEintrag> plaetze) =>
        from a in plaetze.AsNoTracking()
        join g in db.Gruppen.AsNoTracking() on a.GruppeId equals g.Id
        select new Zeile(a, g);

    private static ArbeitsplatzInfo Info(Zeile z)
    {
        var (a, g) = z;
        return new ArbeitsplatzInfo(a.Nummer, a.Bezeichnung, g.Nummer, a.MaschinenstundensatzEuro + a.LohnstundensatzEuro, a.Gesperrt, a.DrehzahlMax, a.AntriebsleistungKw, a.WerkzeugwechselS,
            new Zeitvorgaben(a.VerteilzeitProzent, a.GrundruestzeitMin, a.RuestzeitJeWerkzeugMin, a.WerkstueckwechselS, a.NebenzeitJeSchnittS, a.Kalibrierfaktor),
            a.MaschinenstundensatzEuro, a.LohnstundensatzEuro, a.EnergieGetrennt, Technologiezuordnung.Wirksam(a.Technologien, g.Technologie),
            (a.VorschubMaxMmMin ?? a.VerfahrwegXMm ?? a.VerfahrwegYMm ?? a.VerfahrwegZMm ?? a.VakuumLaengeMm ?? a.VakuumBreiteMm) is null
                ? null
                : new Arbeitsraumdaten(a.VorschubMaxMmMin, a.VerfahrwegXMm, a.VerfahrwegYMm, a.VerfahrwegZMm, a.VakuumLaengeMm, a.VakuumBreiteMm),
            (a.SaegeSchnittlaengeMm ?? a.SaegeSchnitthoeheMm ?? a.SaegeAnschlagMm ?? a.SaegeTeilMinMm ?? a.SaegeSchnittstufen ?? a.SaegePlattenmasseKg ?? a.SaegeKlemmrandMm) is null
                ? null
                : new Saegedaten(a.SaegeSchnittlaengeMm, a.SaegeSchnitthoeheMm, a.SaegeAnschlagMm, a.SaegeTeilMinMm, a.SaegeSchnittstufen, a.SaegePlattenmasseKg, a.SaegeKlemmrandMm),
            a.HobelSpanMm,
            a.PressEtagen is null && a.PressDickeVonMm is null && a.PressDickeBisMm is null ? null : new Pressdaten(a.PressEtagen, a.PressDickeVonMm, a.PressDickeBisMm));
    }
}
