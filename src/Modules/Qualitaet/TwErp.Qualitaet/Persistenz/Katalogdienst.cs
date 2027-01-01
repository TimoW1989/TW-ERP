using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>Der gemeinsame Fehlerkatalog, zugleich die Quelle der Gründe in der Rückmeldung.</summary>
internal sealed class Katalogdienst(QualitaetDbContext db, IServiceProvider dienste) : IGrundkatalog
{
    private IReadOnlyList<Fehlergrund>? _gruende;

    public async Task<IReadOnlyList<Fehlergrund>> GruendeAsync(CancellationToken ct) => _gruende ??= Fehlerkatalog.Mit(await GrundlageAsync(ct),
        (await db.Fehlerarten.AsNoTracking().ToListAsync(ct)).Select(f => new Fehlergrund(f.Schluessel, f.Art, f.Bezeichnung, f.Gesperrt, f.MitBefund)));

    /// <summary>Ohne die Fertigung gibt es nur, was hier gepflegt ist.</summary>
    public async Task<IReadOnlyList<Grund>> GrundlageAsync(CancellationToken ct) => dienste.GetService<IGrundliste>() is { } liste ? await liste.EigeneAsync(ct) : [];

    public async Task<IReadOnlyList<Grund>> AlleAsync(CancellationToken ct = default) => [.. (await GruendeAsync(ct)).Select(g => new Grund(g.Schluessel, g.Art, g.Bezeichnung, g.Gesperrt))];

    public async Task<IReadOnlyDictionary<string, string>> TexteAsync(CancellationToken ct) => (await GruendeAsync(ct)).ToDictionary(g => g.Schluessel, g => g.Bezeichnung, StringComparer.Ordinal);

    /// <summary>Nach dem Pflegen neu lesen.</summary>
    public void Vergessen() => _gruende = null;
}
