using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Contracts;
using TwErp.Material.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Auftrag, in dem Material aus der gesuchten Charge steckt.</summary>
/// <param name="Charge">Eingesetzte Charge: die gesuchte oder eine, die aus ihr entstanden ist.</param>
/// <param name="MasseKg">Eingesetzt, ohne was zurückkam.</param>
/// <param name="Gut">Gute Stück des letzten Arbeitsgangs.</param>
internal sealed record Verfolgungszeile(string Nummer, Fertigungsstatus Status, string? Artikel, string? Index, string Bezeichnung, string Charge, decimal MasseKg, int Menge, int Gut, string? Fertigungslos,
    string? Kunde, string? Auftrag, int? Auftragsposition);

/// <param name="Entstanden">Fertigungsauftrag, aus dem die Charge selbst stammt (Fertigungslos oder Reststück).</param>
/// <param name="Auftraege">Vorwärts, über Zuschnitte, Reste und Fertigungslose hinweg.</param>
/// <param name="Reste">Zurückgelegte Reststücke daraus, die es noch gibt.</param>
internal sealed record Verfolgung(string Charge, string? Entstanden, IReadOnlyList<Verfolgungszeile> Auftraege, IReadOnlyList<string> Reste);

/// <summary>
/// „Wohin ging die Charge?“ über alle Aufträge, auch abgeschlossene. Was zurückgenommen oder ganz zurückgelegt ist, zählt nicht. Die Kette der Chargen kennt Material, die Einsätze kennt die Fertigung; auch Aufträge ohne Fertigungslos sind so dabei.
/// </summary>
internal static class Chargenverfolgung
{
    public static async Task<IResult> Lesen(string nummer, FertigungDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IChargen>() is not { } chargen || await chargen.LageAsync(nummer, ct) is not { } lage)
        {
            return Antworten.NichtGefunden("Charge", nummer);
        }
        var gesucht = lage.Charge.Nummer;
        var auskunft = dienste.GetRequiredService<IChargenAuskunft>();
        HashSet<string> chargenmenge = [gesucht];
        Dictionary<Guid, FertigungsauftragEintrag> auftraege = [];
        List<string> neu = [gesucht];
        while (neu.Count > 0)
        {
            List<string> gefunden = [];
            foreach (var n in neu)
            {
                gefunden.AddRange((await auskunft.NachfahrenAsync(n, ct)).Select(k => k.Charge.Nummer));
            }
            var stufe = neu.Concat(gefunden).Distinct(StringComparer.Ordinal).ToList();
            foreach (var a in await db.Fertigungsauftraege.AsNoTracking().Include(a => a.Einsaetze).Include(a => a.Arbeitsgaenge).AsSplitQuery().Where(a => a.Einsaetze.Any(e => e.Charge != null && stufe.Contains(e.Charge))).ToListAsync(ct))
            {
                auftraege[a.Id] = a;
                if (a.Fertigungslos is { } los && a.Chargen.Any(stufe.Contains))
                {
                    gefunden.Add(los);
                }
                gefunden.AddRange(a.Gebucht.Where(e => e.Restcharge is not null && stufe.Contains(e.Charge!)).Select(e => e.Restcharge!));
            }
            neu = [.. gefunden.Where(chargenmenge.Add)];
        }
        var zeilen = auftraege.Values.OrderBy(a => a.Nummer, StringComparer.Ordinal).SelectMany(a => a.Chargen.Where(chargenmenge.Contains).Select(c => new Verfolgungszeile(a.Nummer, a.Status, a.Artikel, a.ArtikelIndex, a.Bezeichnung, c, a.NettoKg(c),
            a.Menge, a.Letzter?.Gut ?? 0, a.Fertigungslos, a.Kunde, a.Auftrag, a.Auftragsposition))).ToList();
        var reste = await db.GebuchteEinsaetze.AsNoTracking().Where(e => e.Restcharge != null && e.Charge != null && chargenmenge.Contains(e.Charge)).OrderBy(e => e.Restcharge).Select(e => e.Restcharge!).ToListAsync(ct);
        var aus = await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Fertigungslos == gesucht || a.Einsaetze.Any(e => e.Restcharge == gesucht)).Select(a => a.Nummer).FirstOrDefaultAsync(ct);
        return Results.Ok(new Verfolgung(gesucht, aus, zeilen, reste));
    }

    public static string Zahl(decimal wert) => wert.ToString("#,0.###", CultureInfo.GetCultureInfo("de-DE"));
}

/// <summary>Sagt dem Modul Material, welche Aufträge eine Charge verwenden: Sie lässt sich dann nicht mehr löschen, und ihr Kern bleibt.</summary>
internal sealed class Chargenverwendungen(FertigungDbContext db) : IChargenverwendung
{
    public async Task<IReadOnlyList<string>> BelegeAsync(string charge, CancellationToken ct = default) =>
        [.. (await (from e in db.GebuchteEinsaetze.AsNoTracking() where e.Charge == charge join a in db.Fertigungsauftraege on e.FertigungsauftragId equals a.Id select a.Nummer).Distinct().OrderBy(n => n).ToListAsync(ct)).Select(Losabgleich.Fuehrung)];
}
