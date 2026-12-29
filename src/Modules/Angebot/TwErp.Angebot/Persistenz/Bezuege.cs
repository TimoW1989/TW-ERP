using Microsoft.EntityFrameworkCore;
using TwErp.Angebot.Domain;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>
/// Dokumente am Angebot, Schlüssel = Nummer ohne Version. Sie enthalten Preise: Sehen darf sie nur, wer Angebote sieht. Das PDF jeder Version legt das
/// Ausgeben ab, ein Anschreiben oder eine E-Mail der Benutzer.
/// </summary>
internal sealed class AngebotDokumente(AngebotDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public const string Art = AngebotEintrag.Art;

    public string Modul => AngebotModule.Kennung;

    public string Objektart => Art;

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default) =>
        await db.Angebote.AnyAsync(a => a.Nummer == schluessel, ct)
            ? new(schluessel, $"Angebot {schluessel}", await rechte.HatAsync(AngebotBerechtigungen.Sehen, ct), await rechte.HatAsync(AngebotBerechtigungen.Aendern, ct) || await rechte.HatAsync(AngebotBerechtigungen.Ausgeben, ct))
            : null;
}

/// <summary>Kunden der Angebote für den Löschschutz des Moduls Partner. Ein nur genannter Kunde wird an der Anfrage zugeordnet (BP09), nicht hier.</summary>
internal sealed class Partnerbezug(AngebotDbContext db) : IPartnerbezug
{
    public string Modul => AngebotModule.Kennung;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) =>
        Partnerzuordnungen.Verwendung((await db.Angebote.AsNoTracking().Where(a => a.Partner != null && partnernummern.Contains(a.Partner)).GroupBy(a => a.Partner!)
            .Select(g => new { g.Key, Anzahl = g.Select(a => a.Nummer).Distinct().Count() }).ToListAsync(ct)).Select(g => (g.Key, g.Anzahl, "Angebot", "Angebote")));

    public Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerfreitext>>([]);

    public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

    public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult(0);

    public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => Task.FromResult(0);
}

/// <summary>Angebotene Artikel: Ein laufendes Angebot hindert das Archivieren, jede Version das Löschen. Mit den Angaben des Artikels rechnet das Angebot nicht.</summary>
internal sealed class Artikelverwendung(AngebotDbContext db) : IArtikelverwendung, IIndexverwendung
{
    /// <summary>Welche Kalkulation hinter der Position steht, meldet schon das Modul Kalkulation; ein Angebot arbeitet nicht mit der Zeichnung.</summary>
    public Task<IReadOnlyList<Indexverwendung>> OffeneAsync(string artikel, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Indexverwendung>>([]);

    public async Task<IReadOnlyList<string>> BelegeAsync(string artikel, string index, CancellationToken ct = default) =>
        [.. (await db.Angebote.AsNoTracking().Where(a => a.Positionen.Any(p => p.Artikel == artikel && p.ArtikelIndex == index)).OrderBy(a => a.Nummer).ThenBy(a => a.Versionsnummer).Select(a => new { a.Nummer, a.Versionsnummer }).ToListAsync(ct))
            .Select(a => $"Angebot {Angebotsregeln.Kennung(a.Nummer, a.Versionsnummer)}")];

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
        LesenAsync(db.Angebote.AsNoTracking().Where(a => a.Status == Angebotsstatus.Entwurf || a.Status == Angebotsstatus.Freigegeben || a.Status == Angebotsstatus.Versendet), artikelnummern, ct);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> BelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) => LesenAsync(db.Angebote.AsNoTracking(), artikelnummern, ct);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> RechnendeBelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(new Dictionary<string, IReadOnlyList<string>>());

    private static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LesenAsync(IQueryable<AngebotEintrag> angebote, IReadOnlyCollection<string> artikelnummern, CancellationToken ct) =>
        artikelnummern.Count == 0 ? new Dictionary<string, IReadOnlyList<string>>()
            : (await angebote.SelectMany(a => a.Positionen.Where(p => p.Artikel != null && artikelnummern.Contains(p.Artikel)), (a, p) => new { Artikel = p.Artikel!, a.Nummer, a.Versionsnummer }).Distinct().ToListAsync(ct))
                .GroupBy(x => x.Artikel, StringComparer.Ordinal).ToDictionary(g => g.Key,
                    g => (IReadOnlyList<string>)[.. g.OrderBy(x => x.Nummer, StringComparer.Ordinal).ThenBy(x => x.Versionsnummer).Select(x => $"Angebot {Angebotsregeln.Kennung(x.Nummer, x.Versionsnummer)}")], StringComparer.Ordinal);
}

/// <summary>Zähleinheiten freier Positionen lassen sich nicht löschen.</summary>
internal sealed class Einheitenverwendung(AngebotDbContext db) : IEinheitenverwendung
{
    public async Task<IReadOnlyList<string>> VerwendungAsync(string kennung, CancellationToken ct = default) =>
        [.. (await db.Angebote.AsNoTracking().Where(a => a.Mengenzeilen.Any(m => m.Einheit == kennung)).Select(a => a.Nummer).Distinct().OrderBy(n => n).Take(20).ToListAsync(ct)).Select(n => $"Angebot {n}")];
}
