using Microsoft.EntityFrameworkCore;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>Höchste vergebene Nummern für <c>SNRO</c>.</summary>
internal sealed class Qualitaetsnummernbestand(QualitaetDbContext db) : INummernkreisBestand
{
    public IReadOnlyList<string> Kreise { get; } = [Qualitaetsregeln.Befundkreis, Qualitaetsregeln.Reklamationskreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default)
    {
        var (format, nummern) = kreis == Qualitaetsregeln.Befundkreis ? (Qualitaetsregeln.Befundformat, db.Befunde.AsNoTracking().Select(b => b.Nummer)) : (Qualitaetsregeln.Reklamationsformat, db.Reklamationen.AsNoTracking().Select(r => r.Nummer));
        var anfang = Nummernformat.Anfang(format, jahr ?? 0);
        // Fünfstellig aufgefüllt: Die längste und darin größte ist die höchste.
        var hoechste = await nummern.Where(n => n.StartsWith(anfang)).OrderByDescending(n => n.Length).ThenByDescending(n => n).FirstOrDefaultAsync(ct);
        return hoechste is null ? 0 : Nummernformat.Laufnummer(format, jahr ?? 0, hoechste) ?? 0;
    }
}

/// <summary>Befehlsfeld: Die Nummer oder die gescannte Sperrkarte öffnet den Befund, eine QR-Nummer die Reklamation.</summary>
internal sealed class Qualitaetsnummernsuche(QualitaetDbContext db, IBerechtigungen rechte) : INummernsuche
{
    public async Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(QualitaetBerechtigungen.Sehen, ct))
        {
            return [];
        }
        string[] schreibweisen = [nummer, nummer.ToUpperInvariant()];
        List<Nummerntreffer> treffer = [.. (await db.Befunde.AsNoTracking().Where(b => schreibweisen.Contains(b.Nummer)).Select(b => b.Nummer).ToListAsync(ct)).Select(Befund)];
        treffer.AddRange((await db.Reklamationen.AsNoTracking().Where(r => schreibweisen.Contains(r.Nummer)).Select(r => r.Nummer).ToListAsync(ct)).Select(Reklamation));
        return treffer;
    }

    public async Task<IReadOnlyList<Nummerntreffer>> SucheAsync(string text, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(QualitaetBerechtigungen.Sehen, ct))
        {
            return [];
        }
        var partner = await rechte.HatAsync(QualitaetFeldrechte.PartnerSehen, ct);
        var reklamationen = await ReklamationEndpunkte.Gesucht(db, db.Reklamationen.AsNoTracking(), text, partner).OrderByDescending(r => r.Nummer).Take(INummernsuche.HoechstensTreffer).Select(r => r.Nummer).ToListAsync(ct);
        var befunde = await BefundEndpunkte.Gesucht(db.Befunde.AsNoTracking(), text).OrderByDescending(b => b.Nummer).Take(INummernsuche.HoechstensTreffer).Select(b => b.Nummer).ToListAsync(ct);
        return [.. reklamationen.Select(Reklamation).Concat(befunde.Select(Befund)).Take(INummernsuche.HoechstensTreffer)];
    }

    private static Nummerntreffer Befund(string nummer) => new(BefundEintrag.Objektart, nummer, $"QM02 {nummer}");

    private static Nummerntreffer Reklamation(string nummer) => new(ReklamationEintrag.Objektart, nummer, $"QM02 {nummer}");
}

/// <summary>Anzeigename in Aufgaben und Ereignissen.</summary>
internal sealed class Qualitaetsaufloeser(QualitaetDbContext db, IBerechtigungen rechte) : IObjektbezugAufloeser
{
    public string Modul => QualitaetModule.Kennung;

    public async Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(QualitaetBerechtigungen.Sehen, ct))
        {
            return new Dictionary<string, Objektanzeige>();
        }
        var nummern = objektart switch
        {
            BefundEintrag.Objektart => db.Befunde.AsNoTracking().Select(b => b.Nummer),
            ReklamationEintrag.Objektart => db.Reklamationen.AsNoTracking().Select(r => r.Nummer),
            _ => null,
        };
        return nummern is null ? new Dictionary<string, Objektanzeige>() : (await nummern.Where(n => schluessel.Contains(n)).ToListAsync(ct)).ToDictionary(n => n, n => new Objektanzeige($"{objektart} {n}", $"QM02 {n}"));
    }
}

/// <summary>Fotos und Messblätter am Befund.</summary>
internal sealed class BefundDokumente(QualitaetDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public string Modul => QualitaetModule.Kennung;

    public string Objektart => BefundEintrag.Objektart;

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default) =>
        await db.Befunde.AsNoTracking().AnyAsync(b => b.Nummer == schluessel, ct)
            ? new(schluessel, $"Befund {schluessel}", await rechte.HatAsync(QualitaetBerechtigungen.Sehen, ct), await rechte.HatAsync(QualitaetBerechtigungen.Melden, ct)) : null;
}

/// <summary>8D-Berichte und der Schriftwechsel an der Reklamation. Beides nennt den Partner: Wer ihn nicht sehen darf, sieht auch die Dateien nicht.</summary>
internal sealed class ReklamationDokumente(QualitaetDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public string Modul => QualitaetModule.Kennung;

    public string Objektart => ReklamationEintrag.Objektart;

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default) =>
        await db.Reklamationen.AsNoTracking().AnyAsync(r => r.Nummer == schluessel, ct)
            ? new(schluessel, $"Reklamation {schluessel}", await rechte.HatAsync(QualitaetBerechtigungen.Sehen, ct) && await rechte.HatAsync(QualitaetFeldrechte.PartnerSehen, ct),
                await rechte.HatAsync(QualitaetBerechtigungen.ReklamationBearbeiten, ct) || await rechte.HatAsync(QualitaetBerechtigungen.BerichtAusgeben, ct)) : null;
}

/// <summary>Kunden und Lieferanten mit Reklamationen, für den Löschschutz des Moduls Partner.</summary>
internal sealed class Partnerbezug(QualitaetDbContext db) : IPartnerbezug
{
    public string Modul => QualitaetModule.Kennung;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) =>
        Partnerzuordnungen.Verwendung((await db.Reklamationen.AsNoTracking().Where(r => r.Partner != null && partnernummern.Contains(r.Partner)).GroupBy(r => r.Partner!)
            .Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct)).Select(g => (g.Key, g.Anzahl, "Reklamation", "Reklamationen")));

    /// <summary>Mit Partnerstamm ist der Partner immer gewählt; zuzuordnen gibt es nichts.</summary>
    public Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerfreitext>>([]);

    public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

    public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult(0);

    public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => Task.FromResult(0);
}

/// <summary>Chargen, an denen ein Befund hängt: Ihre Herkunft muss nachvollziehbar bleiben.</summary>
internal sealed class Chargenverwendung(QualitaetDbContext db) : IChargenverwendung
{
    public async Task<IReadOnlyList<string>> BelegeAsync(string charge, CancellationToken ct = default) =>
        [.. (await db.Befunde.AsNoTracking().Where(b => b.Charge == charge).OrderBy(b => b.Nummer).Select(b => b.Nummer).Take(20).ToListAsync(ct)).Select(n => $"Befund {n}")];
}
