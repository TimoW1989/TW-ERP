using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Objekte;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Was eine Anfrageposition angelegt hat, wieder wegnehmen oder berichtigen (Konzept Anfragebearbeitung 11.3).</summary>
internal sealed partial class Vorartikeldienst
{
    /// <summary>
    /// Zwischen Anlegen und Sichern der Position gibt es noch keinen Beleg. Wer den Artikel gerade erst wieder angefragt hat, sichert womöglich noch.
    /// </summary>
    private static readonly TimeSpan GeradeAngefragt = TimeSpan.FromMinutes(1);

    public async Task<IReadOnlyList<string?>> VerwerfenPruefenAsync(IReadOnlyList<Vorartikelverwurf> auftraege, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(auftraege);
        return await VerbleibAsync(auftraege, await VerwurfLadenAsync(auftraege, ct), ct);
    }

    public async Task<IReadOnlyList<string?>> VerwerfenAsync(IReadOnlyList<Vorartikelverwurf> auftraege, Objektbezug dokumenteNach, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(auftraege);
        ArgumentNullException.ThrowIfNull(dokumenteNach);
        if (auftraege.Count == 0)
        {
            return [];
        }
        var ende = DateTime.UtcNow + Geduld;
        while (true)
        {
            // Dokumente und Auskünfte der anderen Module laufen in der Transaktion über eine zweite Verbindung.
            using (await vorrat.BelegenAsync(ct))
            await using (var transaktion = await db.Database.BeginTransactionAsync(ct))
            {
                db.ChangeTracker.Clear();
                if (await SperreAsync((await VerwurfLadenAsync(auftraege, ct)).Values.Select(a => a.ZeichnungSchluessel), ct))
                {
                    // Erst mit der Sperre gilt, was gelesen ist: Niemand fragt dieselbe Zeichnung jetzt an.
                    db.ChangeTracker.Clear();
                    var artikel = await VerwurfLadenAsync(auftraege, ct);
                    var gruende = await VerbleibAsync(auftraege, artikel, ct);
                    var umzug = new List<(string Artikel, string Index)>();
                    foreach (var auftrag in auftraege.Where((_, i) => gruende[i] is null))
                    {
                        if (artikel.GetValueOrDefault(auftrag.Artikel) is not { } a || db.Entry(a).State == EntityState.Deleted)
                        {
                            continue;
                        }
                        if (!auftrag.NurIndex)
                        {
                            umzug.AddRange(a.Indizes.Select(i => (a.Nummer, i.Index)));
                            db.Artikel.Remove(a);
                        }
                        else if (Zeile(a, auftrag.Index) is { } zeile)
                        {
                            umzug.Add((a.Nummer, zeile.Index));
                            a.Indizes.Remove(zeile);
                            a.GeaendertAm = DateTimeOffset.UtcNow;
                            Antworten.NaechsteVersion(db, a, a.Version);
                        }
                    }
                    try
                    {
                        await db.SaveChangesAsync(ct);
                        // Vor dem Bestätigen: Lässt sich eine Zeichnung nicht umhängen, bleibt auch ihr Artikel.
                        foreach (var je in umzug.Distinct().GroupBy(u => u.Artikel, u => u.Index, StringComparer.Ordinal))
                        {
                            await ArtikelindexDokumente.UmziehenAsync(dienste, je.Key, je, dokumenteNach, ct);
                        }
                        await transaktion.CommitAsync(ct);
                        return gruende;
                    }
                    catch (DbUpdateConcurrencyException) when (DateTime.UtcNow <= ende)
                    {
                        // Gleichzeitig in MM02 geändert: mit dem neuen Stand noch einmal prüfen.
                    }
                }
            }
            if (DateTime.UtcNow > ende)
            {
                return [.. auftraege.Select(_ => "Er wird gerade an anderer Stelle bearbeitet.")];
            }
            await Task.Delay(Random.Shared.Next(5, 40), ct);
        }
    }

    private static ArtikelIndexEintrag? Zeile(ArtikelEintrag a, string index) => a.Indizes.FirstOrDefault(i => string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase));

    private async Task<Dictionary<string, ArtikelEintrag>> VerwurfLadenAsync(IReadOnlyList<Vorartikelverwurf> auftraege, CancellationToken ct)
    {
        var nummern = auftraege.Select(a => a.Artikel).Distinct().ToList();
        return await db.Artikel.Include(a => a.Einheiten).Include(a => a.Indizes).Where(a => nummern.Contains(a.Nummer)).AsSplitQuery().ToDictionaryAsync(a => a.Nummer, StringComparer.Ordinal, ct);
    }

    /// <summary>Je Auftrag der Grund, warum der Artikel bzw. der Index bleibt; was es nicht mehr gibt, hat keinen.</summary>
    private async Task<IReadOnlyList<string?>> VerbleibAsync(IReadOnlyList<Vorartikelverwurf> auftraege, Dictionary<string, ArtikelEintrag> artikel, CancellationToken ct)
    {
        var ganze = auftraege.Where(x => !x.NurIndex && artikel.ContainsKey(x.Artikel)).Select(x => artikel[x.Artikel]).DistinctBy(a => a.Id).ToList();
        var ids = ganze.ConvertAll(a => a.Id);
        var belege = ganze.ToDictionary(a => a.Nummer, _ => new List<string>(), StringComparer.Ordinal);
        var nachId = ganze.ToDictionary(a => a.Id, a => a.Nummer);
        if (ids.Count > 0)
        {
            foreach (var c in await db.Chargen.AsNoTracking().Where(c => ids.Contains(c.ArtikelId)).OrderBy(c => c.Nummer).Select(c => new { c.ArtikelId, c.Nummer }).ToListAsync(ct))
            {
                belege[nachId[c.ArtikelId]].Add($"Charge {c.Nummer}");
            }
            foreach (var z in await db.Artikel.AsNoTracking().Where(x => x.AusgangsartikelId != null && ids.Contains(x.AusgangsartikelId.Value)).OrderBy(x => x.Nummer).Select(x => new { Ausgang = x.AusgangsartikelId!.Value, x.Nummer }).ToListAsync(ct))
            {
                belege[nachId[z.Ausgang]].Add($"Standardzuschnitt {z.Nummer}");
            }
            foreach (var modul in dienste.GetServices<IArtikelverwendung>())
            {
                foreach (var (nummer, texte) in await modul.BelegeAsync([.. belege.Keys], ct))
                {
                    belege[nummer].AddRange(texte);
                }
            }
        }
        var jetzt = DateTimeOffset.UtcNow;
        var gruende = new List<string?>(auftraege.Count);
        foreach (var auftrag in auftraege)
        {
            var a = artikel.GetValueOrDefault(auftrag.Artikel);
            var zeile = a is null ? null : Zeile(a, auftrag.Index);
            if (a is null || (auftrag.NurIndex && zeile is null))
            {
                gruende.Add(null);
                continue;
            }
            List<string> wo = [];
            if (auftrag.NurIndex)
            {
                foreach (var modul in dienste.GetServices<IIndexverwendung>())
                {
                    wo.AddRange(await modul.BelegeAsync(a.Nummer, zeile!.Index, ct));
                }
            }
            else
            {
                wo = belege[a.Nummer];
            }
            wo = [.. wo.Except(auftrag.EigeneBelege, StringComparer.Ordinal)];
            var seit = auftrag.NurIndex ? zeile!.ErstelltAm : a.ErstelltAm;
            gruende.Add(wo.Count > 0 ? $"Er steht in {string.Join(", ", wo.Take(3))}{(wo.Count > 3 ? " …" : "")}."
                : a.AngefragtAm > seit && jetzt - a.AngefragtAm < GeradeAngefragt ? "Er ist gerade noch einmal angefragt."
                : auftrag.NurIndex ? Vorartikelregeln.IndexVerbleib(zeile!, a.Indizes.Count)
                : Vorartikelregeln.Verbleib(Enum.Parse<Artikelstatus>(a.Status), a.Gesperrt, [.. a.Indizes]));
        }
        return gruende;
    }

    public async Task<string?> ZeichnungsnummerBerichtigenAsync(string artikel, string zeichnungsnummer, CancellationToken ct = default)
    {
        for (var versuch = 1; ; versuch++)
        {
            db.ChangeTracker.Clear();
            var a = await db.Artikel.Include(x => x.Einheiten).Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Nummer == artikel, ct);
            if (a is null)
            {
                return $"Den Artikel {artikel} gibt es nicht.";
            }
            if (await BerichtigungshindernisAsync(a, ct) is { } hindernis)
            {
                return hindernis;
            }
            var (fehler, _) = await BerichtigenAsync(a, new VorartikelBerichtigung(a.Version, Zeichnungsnummer: zeichnungsnummer, Partner: a.Partner), ct);
            if (fehler.Count > 0)
            {
                return string.Join(" ", fehler.Values.Distinct());
            }
            Antworten.NaechsteVersion(db, a, a.Version);
            try
            {
                await db.SaveChangesAsync(ct);
                return null;
            }
            catch (DbUpdateException ex) when (versuch < 5 && (Antworten.DoppelterSchluessel(ex) is not null || ex is DbUpdateConcurrencyException))
            {
                // Gleichzeitig geändert oder die Nummer gerade vergeben: Die Prüfung sagt beim nächsten Mal, was gilt.
            }
        }
    }

    private async Task<string?> BerichtigungshindernisAsync(ArtikelEintrag a, CancellationToken ct)
    {
        if (a.Status != nameof(Artikelstatus.Vorartikel) || a.Gesperrt)
        {
            return $"Artikel {a.Nummer} ist {(a.Gesperrt ? "gesperrt" : a.Status == nameof(Artikelstatus.Freigegeben) ? "freigegeben" : "archiviert")}; seine Zeichnungsnummer ändert die Arbeitsvorbereitung (MM02).";
        }
        foreach (var modul in dienste.GetServices<IArtikelverwendung>())
        {
            if ((await modul.RechnendeBelegeAsync([a.Nummer], ct)).TryGetValue(a.Nummer, out var belege))
            {
                return $"Vorartikel {a.Nummer} ist schon kalkuliert ({string.Join(", ", belege.Take(3))}). Berichtigen können ihn Kalkulation und Arbeitsvorbereitung in MM05.";
            }
        }
        return a.ErfasstVon is { } wer && wer == benutzer.Id || await rechte.HatAsync(MaterialBerechtigungen.ArtikelAendern, ct) ? null
            : $"Vorartikel {a.Nummer} hat jemand anderes erfasst. Berichtigen können ihn der Erfasser, die Kalkulation und die Arbeitsvorbereitung (MM05).";
    }
}
