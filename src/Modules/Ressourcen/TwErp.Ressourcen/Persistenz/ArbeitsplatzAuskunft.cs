using Microsoft.EntityFrameworkCore;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>Implementiert den Vertrag <see cref="IArbeitsplatzAuskunft"/> über den Arbeitsplatzstamm des Mandanten.</summary>
internal sealed class ArbeitsplatzAuskunft(RessourcenDbContext db) : IArbeitsplatzAuskunft
{
    public async Task<IReadOnlyList<ArbeitsplatzInfo>> AlleAsync(CancellationToken ct = default) =>
        [.. (await Abfrage(db.Arbeitsplaetze).ToListAsync(ct)).OrderBy(a => a.Nummer, StringComparer.Ordinal)];

    public async Task<IReadOnlyDictionary<string, ArbeitsplatzInfo>> LesenAsync(IEnumerable<string> nummern, CancellationToken ct = default)
    {
        var gesucht = nummern.Distinct(StringComparer.Ordinal).ToList();
        if (gesucht.Count == 0)
        {
            return new Dictionary<string, ArbeitsplatzInfo>();
        }
        var liste = await Abfrage(db.Arbeitsplaetze.Where(a => gesucht.Contains(a.Nummer))).ToListAsync(ct);
        return liste.ToDictionary(a => a.Nummer, StringComparer.Ordinal);
    }

    private IQueryable<ArbeitsplatzInfo> Abfrage(IQueryable<ArbeitsplatzEintrag> plaetze) =>
        from a in plaetze.AsNoTracking()
        join g in db.Gruppen on a.GruppeId equals g.Id
        select new ArbeitsplatzInfo(a.Nummer, a.Bezeichnung, g.Nummer, a.MaschinenstundensatzEuro + a.LohnstundensatzEuro, a.Gesperrt, a.DrehzahlMax, a.AntriebsleistungKw, a.WerkzeugwechselS,
            new Zeitvorgaben(a.VerteilzeitProzent, a.GrundruestzeitMin, a.RuestzeitJeWerkzeugMin, a.WerkstueckwechselS, a.NebenzeitJeSchnittS, a.Kalibrierfaktor),
            a.MaschinenstundensatzEuro, a.LohnstundensatzEuro, a.EnergieGetrennt);
}
