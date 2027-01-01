using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Domain;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>Was sich am Angebot fragen lässt. Nachfassen und Freigabe haben eigene Aufgaben.</summary>
internal static class Angebotsfragen
{
    public static Vorgangstyp Technik { get; } = new("angebot.angebot.technik", "Technische Klärung", Angebotsaufgaben.Objektart, AngebotBerechtigungen.Sehen, Systemrollen.Kalkulator)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "geantwortet ist",
        Rueckfrage = new(),
    };
}

/// <summary>Angebote, an denen nichts mehr zu klären ist (es zählt die jüngste Version), und die Zeichnungen der Positionen zum Anhängen.</summary>
internal sealed class AngebotRueckfragen(AngebotDbContext db, IServiceProvider dienste) : IRueckfragenobjekt
{
    public string Modul => AngebotModule.Kennung;

    public async Task<IReadOnlyDictionary<string, string>> AbgeschlosseneAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (objektart != Angebotsaufgaben.Objektart)
        {
            return new Dictionary<string, string>();
        }
        var nummern = schluessel.Select(s => s.Split('/')[0]).Distinct().ToList();
        var stand = (await db.Angebote.AsNoTracking().Where(a => nummern.Contains(a.Nummer)).Select(a => new { a.Nummer, a.Versionsnummer, a.Status }).ToListAsync(ct))
            .GroupBy(a => a.Nummer).ToDictionary(g => g.Key, g => g.MaxBy(a => a.Versionsnummer)!.Status, StringComparer.Ordinal);
        var ergebnis = new Dictionary<string, string>();
        foreach (var s in schluessel.Distinct())
        {
            var grund = !stand.TryGetValue(s.Split('/')[0], out var status) ? "Das Angebot gibt es nicht mehr." : status switch
            {
                Angebotsstatus.Angenommen => "Das Angebot ist angenommen.",
                Angebotsstatus.Abgesagt => "Das Angebot ist abgesagt.",
                Angebotsstatus.Verworfen => "Das Angebot ist verworfen.",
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
        if (objektart != Angebotsaufgaben.Objektart || dienste.GetService<IDokumente>() is not { } dokumente)
        {
            return [];
        }
        var nummer = schluessel.Split('/')[0];
        var teile = await db.Angebote.AsNoTracking().Where(a => a.Nummer == nummer).OrderByDescending(a => a.Versionsnummer).Take(1)
            .SelectMany(a => a.Positionen).Where(p => p.Artikel != null && p.ArtikelIndex != null).Select(p => new { p.Artikel, p.ArtikelIndex }).Distinct().OrderBy(p => p.Artikel).Take(20).ToListAsync(ct);
        var belege = new List<Rueckfragebeleg>();
        foreach (var t in teile)
        {
            if (await dokumente.ZeichnungAsync(t.Artikel, t.ArtikelIndex, ct) is var (id, v))
            {
                belege.Add(new(id, v.Nummer, v.Dateiname));
            }
        }
        return belege;
    }
}
