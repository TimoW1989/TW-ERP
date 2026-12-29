using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>
/// Dokumente am Zeichnungsindex (Leitplanke F3), Schlüssel <c>&lt;Artikelnummer&gt;/&lt;Index&gt;</c>. Ablegen darf, wer Artikel ändert
/// oder Vorartikel erfasst (Vertrieb). Ist der Index freigegeben oder gesperrt, sind Zeichnung und STEP festgeschrieben: ersetzen darf
/// nur, wer Indizes freigibt, und nur mit Begründung.
/// </summary>
internal sealed class ArtikelindexDokumente(MaterialDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public const string Art = "Artikelindex";

    public string Modul => MaterialModule.Kennung;

    public string Objektart => Art;

    public static Objektbezug Bezug(string artikel, string index) => new(MaterialModule.Kennung, Art, $"{artikel}/{index}");

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default)
    {
        // Vorgegebene Nummern und Indizes dürfen selbst einen Schrägstrich enthalten: jede Trennstelle ist möglich.
        for (var i = schluessel.IndexOf('/', StringComparison.Ordinal); i >= 0; i = schluessel.IndexOf('/', i + 1))
        {
            var (nummer, index) = (schluessel[..i], schluessel[(i + 1)..]);
            var a = await db.Artikel.AsNoTracking().Where(x => x.Nummer == nummer)
                .Select(x => new { x.Nummer, x.Status, Indizes = x.Indizes.Select(z => new { z.Index, z.Status }).ToList() })
                .FirstOrDefaultAsync(ct);
            if (a?.Indizes.Find(z => string.Equals(z.Index, index, StringComparison.OrdinalIgnoreCase)) is { } gefunden)
            {
                var ablegen = a.Status != nameof(Artikelstatus.Archiviert)
                    && (await rechte.HatAsync(MaterialBerechtigungen.ArtikelAendern, ct) || await rechte.HatAsync(MaterialBerechtigungen.VorartikelAnlegen, ct));
                return new(Bezug(a.Nummer, gefunden.Index).Schluessel, $"Artikel {a.Nummer}, Index {gefunden.Index}",
                    await rechte.HatAsync(MaterialBerechtigungen.ArtikelSehen, ct), ablegen,
                    gefunden.Status == Indexstatus.InArbeit ? null : $"Index {gefunden.Index} ist {Indexregeln.Text(gefunden.Status)}",
                    await rechte.HatAsync(MaterialBerechtigungen.IndexFreigeben, ct));
            }
        }
        return null;
    }

    /// <summary>„Index offen“ ist ersetzt: Die Dokumente hängen jetzt am nachgereichten Index.</summary>
    public static Task NachgereichtAsync(IServiceProvider dienste, string artikel, string index, CancellationToken ct, string bisher = Zeichnungsindex.Offen) =>
        dienste.GetService<IDokumentablage>()?.UmhaengenAsync(Bezug(artikel, bisher), Bezug(artikel, index), ct) ?? Task.CompletedTask;

    /// <summary>Der Index entfällt mit seiner Anfrageposition: Was daran hing, geht nicht verloren, sondern liegt danach an <paramref name="nach"/>.</summary>
    public static async Task UmziehenAsync(IServiceProvider dienste, string artikel, IEnumerable<string> indizes, Objektbezug nach, CancellationToken ct)
    {
        if (dienste.GetService<IDokumentablage>() is not { } ablage)
        {
            return;
        }
        foreach (var index in indizes)
        {
            await ablage.UmhaengenAsync(Bezug(artikel, index), nach, ct);
        }
    }

    /// <summary>Nach dem Löschen eines Index: seine Dokumente dürfen an einem neuen Index gleichen Namens nicht wieder auftauchen.</summary>
    public static async Task GeloeschtAsync(IServiceProvider dienste, string artikel, IEnumerable<string> indizes, CancellationToken ct)
    {
        if (dienste.GetService<IDokumentablage>() is not { } ablage)
        {
            return;
        }
        foreach (var index in indizes)
        {
            await ablage.ObjektGeloeschtAsync(Bezug(artikel, index), $"Index {index} an Artikel {artikel} gelöscht", ct);
        }
    }
}
