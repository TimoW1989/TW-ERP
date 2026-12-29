using Microsoft.EntityFrameworkCore;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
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
                .Select(g => (g.Key, g.Anzahl, "Zuschlagsregel", "Zuschlagsregeln")),
            .. (await db.Vereinbarungen.AsNoTracking().Where(v => partnernummern.Contains(v.Kunde)).GroupBy(v => v.Kunde).Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct))
                .Select(g => (g.Key, g.Anzahl, "Preisvereinbarung", "Preisvereinbarungen"))]);

    public Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerfreitext>>([]);

    public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

    public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult(0);

    public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => Task.FromResult(0);
}

/// <summary>
/// Artikel mit eigener Preiszeile lassen sich nicht löschen, auch wenn die Version nicht mehr gilt. Archivieren und Berichtigen hindert ein Preis nicht: Er
/// ist kein offener Vorgang.
/// </summary>
internal sealed class Artikelverwendung(PreiseDbContext db) : IArtikelverwendung, IIndexverwendung
{
    public Task<IReadOnlyList<Indexverwendung>> OffeneAsync(string artikel, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Indexverwendung>>([]);

    public async Task<IReadOnlyList<string>> BelegeAsync(string artikel, string index, CancellationToken ct = default) =>
        [.. (await db.Preislisten.AsNoTracking().Where(l => l.Zeilen.Any(z => z.Artikel == artikel && z.ArtikelIndex == index)).Select(l => l.Nummer).Distinct().OrderBy(n => n).ToListAsync(ct)).Select(n => $"Preisliste {n}"),
            .. (await db.Vereinbarungen.AsNoTracking().Where(v => v.Artikel == artikel && v.ArtikelIndex == index).Select(v => v.Nummer).OrderBy(n => n).ToListAsync(ct)).Select(n => $"Preisvereinbarung {n}")];

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Keine = new Dictionary<string, IReadOnlyList<string>>();

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) => Task.FromResult(Keine);

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> BelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default)
    {
        if (artikelnummern.Count == 0)
        {
            return Keine;
        }
        var listen = await db.Preislisten.AsNoTracking().SelectMany(l => l.Zeilen.Where(z => z.Artikel != null && artikelnummern.Contains(z.Artikel)), (l, z) => new { Artikel = z.Artikel!, l.Nummer }).Distinct().ToListAsync(ct);
        var vereinbarungen = await db.Vereinbarungen.AsNoTracking().Where(v => artikelnummern.Contains(v.Artikel)).Select(v => new { v.Artikel, v.Nummer }).ToListAsync(ct);
        var einsatz = await db.Einsatzpreise.AsNoTracking().Where(z => z.Artikel != null && artikelnummern.Contains(z.Artikel)).Select(z => z.Artikel!).Distinct().ToListAsync(ct);
        return listen.Select(x => (x.Artikel, Text: $"Preisliste {x.Nummer}")).Concat(vereinbarungen.Select(x => (x.Artikel, Text: $"Preisvereinbarung {x.Nummer}"))).Concat(einsatz.Select(x => (Artikel: x, Text: "Materialpreis (VK16)")))
            .GroupBy(x => x.Artikel, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(x => x.Text).Order(StringComparer.Ordinal)], StringComparer.Ordinal);
    }

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> RechnendeBelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) => Task.FromResult(Keine);
}

/// <summary>Preisliste, an der Dokumente hängen: das eingelesene Original, das unterschriebene Blatt. Schlüssel ist die Nummer ohne Version.</summary>
internal sealed class PreislisteDokumente(PreiseDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public const string Art = Preisblattaufgaben.Objektart;

    public string Modul => PreiseModule.Kennung;

    public string Objektart => Art;

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default) =>
        await db.Preislisten.AnyAsync(l => l.Nummer == schluessel, ct)
            ? new(schluessel, $"Preisliste {schluessel}", await rechte.HatAsync(PreiseBerechtigungen.ListeSehen, ct), await rechte.HatAsync(PreiseBerechtigungen.ListeAendern, ct))
            : null;
}

/// <summary>Werkstoffe der Preisgruppen und Zuschlagsregeln, auch aus Versionen, die nicht mehr gelten: Eine alte Liste muss lesbar und als neue Version kopierbar bleiben.</summary>
internal sealed class Werkstoffverwendung(PreiseDbContext db) : IWerkstoffverwendung
{
    public async Task<IReadOnlyList<string>> VerwendungAsync(string werkstoff, CancellationToken ct = default) =>
        [.. (await db.Preislisten.AsNoTracking().Where(l => l.Zeilen.Any(z => z.Werkstoff == werkstoff)).Select(l => l.Nummer).Distinct().Order().ToListAsync(ct)).Select(n => $"Preisliste {n}"),
            .. (await db.Regeln.AsNoTracking().Where(r => r.Werkstoff == werkstoff).OrderBy(r => r.Art).ThenBy(r => r.GueltigAb).ToListAsync(ct)).Select(r => $"{Zuschlagsregeln.Name(r.Art)} ab {Preistext.Tag(r.GueltigAb)} (OVK1)"),
            .. await db.Einsatzpreise.AsNoTracking().AnyAsync(z => z.Werkstoff == werkstoff, ct) ? ["Materialpreis (VK16)"] : Array.Empty<string>()];
}
