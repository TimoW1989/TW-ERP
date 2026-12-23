using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Objekte;
using TwErp.Material.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Kunden der Preisblätter und Zuschlagsregeln für den Löschschutz des Moduls Partner. Blätter tragen immer eine Partnernummer, nie nur einen Namen.</summary>
internal sealed class Partnerbezug(PreiseDbContext db) : IPartnerbezug
{
    public string Modul => PreiseModule.Kennung;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) =>
        Partnerzuordnungen.Verwendung([.. (await db.Preislisten.AsNoTracking().Where(l => l.Kunde != null && partnernummern.Contains(l.Kunde)).GroupBy(l => l.Kunde!)
            .Select(g => new { g.Key, Anzahl = g.Select(l => l.Nummer).Distinct().Count() }).ToListAsync(ct)).Select(g => (g.Key, g.Anzahl, "Preisliste", "Preislisten")),
            .. (await db.Regeln.AsNoTracking().Where(r => r.Kunde != null && partnernummern.Contains(r.Kunde)).GroupBy(r => r.Kunde!).Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct))
                .Select(g => (g.Key, g.Anzahl, "Zuschlagsregel", "Zuschlagsregeln"))]);

    public Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerfreitext>>([]);

    public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

    public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult(0);

    public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => Task.FromResult(0);
}

/// <summary>
/// Artikel mit eigener Preiszeile lassen sich nicht löschen, auch wenn die Version nicht mehr gilt. Archivieren und Berichtigen hindert ein Preis nicht: Er
/// ist kein offener Vorgang.
/// </summary>
internal sealed class Artikelverwendung(PreiseDbContext db) : IArtikelverwendung
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Keine = new Dictionary<string, IReadOnlyList<string>>();

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) => Task.FromResult(Keine);

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> BelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
        artikelnummern.Count == 0 ? Keine
            : (await db.Preislisten.AsNoTracking().SelectMany(l => l.Zeilen.Where(z => z.Artikel != null && artikelnummern.Contains(z.Artikel)), (l, z) => new { Artikel = z.Artikel!, l.Nummer }).Distinct().ToListAsync(ct))
                .GroupBy(x => x.Artikel, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(x => x.Nummer).Order(StringComparer.Ordinal).Select(n => $"Preisliste {n}")], StringComparer.Ordinal);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> RechnendeBelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) => Task.FromResult(Keine);
}

/// <summary>Werkstoffe der Preisgruppen und Zuschlagsregeln, auch aus Versionen, die nicht mehr gelten: Eine alte Liste muss lesbar und als neue Version kopierbar bleiben.</summary>
internal sealed class Werkstoffverwendung(PreiseDbContext db) : IWerkstoffverwendung
{
    public async Task<IReadOnlyList<string>> VerwendungAsync(string werkstoff, CancellationToken ct = default) =>
        [.. (await db.Preislisten.AsNoTracking().Where(l => l.Zeilen.Any(z => z.Werkstoff == werkstoff)).Select(l => l.Nummer).Distinct().Order().ToListAsync(ct)).Select(n => $"Preisliste {n}"),
            .. (await db.Regeln.AsNoTracking().Where(r => r.Werkstoff == werkstoff).OrderBy(r => r.Art).ThenBy(r => r.GueltigAb).ToListAsync(ct)).Select(r => $"{Zuschlagsregeln.Name(r.Art)} ab {Preistext.Tag(r.GueltigAb)} (OVK1)")];
}
