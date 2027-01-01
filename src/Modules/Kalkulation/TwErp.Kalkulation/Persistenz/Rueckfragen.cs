using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kalkulation.Persistenz.Anfragen;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Was sich an Anfrageposition und Kalkulation fragen lässt. Die Rückfrage an den Vertrieb ist ein Stand der Position (KA23) und bleibt dort.</summary>
internal static class Kalkulationsfragen
{
    public static Vorgangstyp Position { get; } = new("kalkulation.anfrage.technik", "Technische Klärung", Anfrageaufgabe.Objektart, KalkulationBerechtigungen.AnfrageSehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "geantwortet ist",
        Rueckfrage = new(),
    };

    public static Vorgangstyp Kalkulation { get; } = new("kalkulation.kalkulation.technik", "Technische Klärung", Kalkulationsaufgaben.Objektart, KalkulationBerechtigungen.Sehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "geantwortet ist",
        Rueckfrage = new(),
    };
}

/// <summary>Anfragepositionen und Kalkulationen, an denen nichts mehr zu klären ist, und ihre Zeichnung zum Anhängen.</summary>
internal sealed class KalkulationRueckfragen(KalkulationDbContext db, IServiceProvider dienste) : IRueckfragenobjekt
{
    public string Modul => KalkulationModule.Kennung;

    public async Task<IReadOnlyDictionary<string, string>> AbgeschlosseneAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        var nummern = Kalkulationsaufgaben.Nummern(schluessel.Select(s => s.Split('/')[0])).Distinct().ToList();
        if (objektart == Kalkulationsaufgaben.Objektart)
        {
            var vorhanden = (await db.Kalkulationen.AsNoTracking().Where(k => nummern.Contains(k.Nummer)).Select(k => k.Nummer).Distinct().ToListAsync(ct)).Select(n => n.ToString(CultureInfo.InvariantCulture)).ToHashSet(StringComparer.Ordinal);
            return schluessel.Distinct().Where(s => !vorhanden.Contains(s)).ToDictionary(s => s, _ => "Die Kalkulation gibt es nicht mehr.");
        }
        if (objektart != Anfrageaufgabe.Objektart)
        {
            return new Dictionary<string, string>();
        }
        var stand = await db.Anfragen.AsNoTracking().Where(a => nummern.Contains(a.Nummer)).ToDictionaryAsync(a => a.Nummer, a => a.Status, ct);
        var positionen = (await db.Anfragepositionen.AsNoTracking().Where(p => schluessel.Contains(p.Kennung)).Select(p => p.Kennung).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var ergebnis = new Dictionary<string, string>();
        foreach (var s in schluessel.Distinct())
        {
            var status = Kalkulationsaufgaben.Nummern([s.Split('/')[0]]) is [var n] && stand.TryGetValue(n, out var gefunden) ? gefunden : (Anfragestatus?)null;
            var grund = status is null || (s.Contains('/', StringComparison.Ordinal) && !positionen.Contains(s)) ? "Die Position gibt es nicht mehr." : status switch
            {
                Anfragestatus.Verloren => "Die Anfrage ist verloren.",
                Anfragestatus.Abgelehnt => "Die Anfrage ist abgelehnt.",
                _ => null,
            };
            if (grund is not null)
            {
                ergebnis[s] = grund;
            }
        }
        return ergebnis;
    }

    public async Task<IReadOnlyList<Rueckfragebeleg>> BelegeAsync(string objektart, string schluessel, CancellationToken ct = default)
    {
        if (dienste.GetService<IDokumente>() is not { } dokumente)
        {
            return [];
        }
        var (artikel, index) = ((string?)null, (string?)null);
        if (objektart == Kalkulationsaufgaben.Objektart && Kalkulationsaufgaben.Nummern([schluessel]) is [var nummer])
        {
            var k = await db.Kalkulationen.AsNoTracking().Where(k => k.Nummer == nummer).OrderByDescending(k => k.Versionsnummer).Select(k => new { k.Artikel, k.Zeichnungsindex }).FirstOrDefaultAsync(ct);
            (artikel, index) = (k?.Artikel, k?.Zeichnungsindex);
        }
        else if (objektart == Anfrageaufgabe.Objektart)
        {
            var p = await db.Anfragepositionen.AsNoTracking().Where(p => p.Kennung == schluessel).Select(p => new { p.Artikel, p.Zeichnungsindex }).FirstOrDefaultAsync(ct);
            (artikel, index) = (p?.Artikel, p?.Zeichnungsindex);
        }
        return await dokumente.ZeichnungAsync(artikel, index, ct) is var (id, v) ? [new(id, v.Nummer, v.Dateiname)] : [];
    }
}
