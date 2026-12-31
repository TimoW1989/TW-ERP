using Microsoft.EntityFrameworkCore;
using TwErp.Angebot.Contracts;
using TwErp.Auftrag.Domain;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Bestellung und Auftragsbestätigung am Auftrag. Beide nennen Preise: Sehen darf sie nur, wer Preise sieht.</summary>
internal sealed class AuftragDokumente(AuftragDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public string Modul => AuftragModule.Kennung;

    public string Objektart => AuftragEintrag.Objektart;

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default) =>
        await db.Auftraege.AnyAsync(a => a.Nummer == schluessel, ct)
            ? new(schluessel, $"Auftrag {schluessel}", await rechte.HatAsync(AuftragBerechtigungen.PreisSehen, ct), await rechte.HatAsync(AuftragBerechtigungen.Aendern, ct) || await rechte.HatAsync(AuftragBerechtigungen.Bestaetigen, ct))
            : null;
}

/// <summary>Kunden der Aufträge für den Löschschutz des Moduls Partner.</summary>
internal sealed class Partnerbezug(AuftragDbContext db) : IPartnerbezug
{
    public string Modul => AuftragModule.Kennung;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) =>
        Partnerzuordnungen.Verwendung((await db.Auftraege.AsNoTracking().Where(a => partnernummern.Contains(a.Partner)).GroupBy(a => a.Partner)
            .Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct)).Select(g => (g.Key, g.Anzahl, "Auftrag", "Aufträge")));

    public Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerfreitext>>([]);

    public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

    public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult(0);

    public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => Task.FromResult(0);
}

/// <summary>Bestellte Artikel: Ein laufender Auftrag hindert das Archivieren, jeder das Löschen; wer noch den alten Index bestellt hat, steht am Artikel.</summary>
internal sealed class Artikelverwendung(AuftragDbContext db) : IArtikelverwendung, IIndexverwendung
{
    /// <summary>Ein Rahmen wird nie „abgeschlossen“; er hält seinen Artikel bis zum Ende der Laufzeit.</summary>
    private IQueryable<AuftragEintrag> Laufende
    {
        get
        {
            var heute = Auftragsdienst.Heute();
            return db.Auftraege.AsNoTracking().Where(a => a.Status != Auftragsstatus.Abgeschlossen && a.Status != Auftragsstatus.Storniert && (a.Art != Auftragsart.Rahmen || a.LaufzeitBis >= heute));
        }
    }

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) => LesenAsync(Laufende, artikelnummern, ct);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> BelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) => LesenAsync(db.Auftraege.AsNoTracking(), artikelnummern, ct);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> RechnendeBelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(new Dictionary<string, IReadOnlyList<string>>());

    public async Task<IReadOnlyList<Indexverwendung>> OffeneAsync(string artikel, CancellationToken ct = default) =>
        [.. (await Laufende.SelectMany(a => a.Positionen.Where(p => p.Artikel == artikel && p.ArtikelIndex != null && p.Status != Positionsstatus.Storniert && p.Status != Positionsstatus.Geliefert), (a, p) => new { a.Nummer, a.Status, Index = p.ArtikelIndex!, Position = p.Nummer })
            .OrderBy(x => x.Nummer).ThenBy(x => x.Position).ToListAsync(ct)).Select(x => new Indexverwendung($"Auftrag {x.Nummer}, Position {x.Position}", x.Index, Auftragsregeln.Text(x.Status), $"VA03 {x.Nummer}"))];

    public async Task<IReadOnlyList<string>> BelegeAsync(string artikel, string index, CancellationToken ct = default) =>
        [.. (await db.Auftraege.AsNoTracking().Where(a => a.Positionen.Any(p => p.Artikel == artikel && p.ArtikelIndex == index)).Select(a => a.Nummer).OrderBy(n => n).ToListAsync(ct)).Select(n => $"Auftrag {n}")];

    private static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LesenAsync(IQueryable<AuftragEintrag> auftraege, IReadOnlyCollection<string> artikelnummern, CancellationToken ct) =>
        artikelnummern.Count == 0 ? new Dictionary<string, IReadOnlyList<string>>()
            : (await auftraege.SelectMany(a => a.Positionen.Where(p => p.Artikel != null && artikelnummern.Contains(p.Artikel)), (a, p) => new { Artikel = p.Artikel!, a.Nummer }).Distinct().ToListAsync(ct))
                .GroupBy(x => x.Artikel, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(x => x.Nummer).Order(StringComparer.Ordinal).Select(n => $"Auftrag {n}")], StringComparer.Ordinal);
}

/// <summary>Zähleinheiten der Positionen lassen sich nicht löschen.</summary>
internal sealed class Einheitenverwendung(AuftragDbContext db) : IEinheitenverwendung
{
    public async Task<IReadOnlyList<string>> VerwendungAsync(string kennung, CancellationToken ct = default) =>
        [.. (await db.Auftraege.AsNoTracking().Where(a => a.Positionen.Any(p => p.Einheit == kennung)).Select(a => a.Nummer).OrderBy(n => n).Take(20).ToListAsync(ct)).Select(n => $"Auftrag {n}")];
}

/// <summary>Solange es den Auftrag gibt, lässt sich die Annahme des Angebots nicht zurücknehmen. Ein stornierter zählt mit: Seine Menge gilt am Angebot als bestellt und wird nicht ein zweites Mal bestellbar.</summary>
internal sealed class Angebotsbindung(AuftragDbContext db) : IAngebotsbindung
{
    public async Task<string?> BelegAsync(string angebot, int bestellung, CancellationToken ct = default) =>
        await db.Auftraege.AsNoTracking().Where(a => a.Angebot == angebot && a.Angebotsbestellung == bestellung).Select(a => a.Nummer).FirstOrDefaultAsync(ct) is { } nummer ? $"Auftrag {nummer}" : null;
}

/// <summary>Anzeigename eines Auftrags in Aufgaben und Ereignissen.</summary>
internal sealed class Auftragsaufloeser(AuftragDbContext db, IBerechtigungen rechte) : IObjektbezugAufloeser
{
    public string Modul => AuftragModule.Kennung;

    public async Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default) =>
        objektart != AuftragEintrag.Objektart || !await rechte.HatAsync(AuftragBerechtigungen.Sehen, ct) ? new Dictionary<string, Objektanzeige>()
            : await db.Auftraege.AsNoTracking().Where(a => schluessel.Contains(a.Nummer)).ToDictionaryAsync(a => a.Nummer, a => new Objektanzeige($"{a.Nummer} {a.Kunde}", $"{(a.Art == Auftragsart.Rahmen ? "VA42" : "VA02")} {a.Nummer}"), ct);
}
