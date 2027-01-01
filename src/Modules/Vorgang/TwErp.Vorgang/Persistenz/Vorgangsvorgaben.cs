using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Wirksame Vorgaben eines Vorgangstyps im Mandanten.</summary>
internal sealed record Typvorgabe(Vorgangstyp Typ, string Rolle, int FristStunden, int EskalationStunden);

/// <summary>
/// Wirksame Vorgaben des Mandanten (Manifest, überlagert von <c>vorgang.einstellung</c>) und die Fristrechnung über den
/// Betriebskalender. Je Scope einmal geladen.
/// </summary>
internal sealed class Vorgangsvorgaben(VorgangDbContext db, ModuleCatalog katalog, IBetriebskalender? kalender = null)
{
    private readonly Dictionary<(DateOnly, int), DateOnly> _arbeitstage = [];
    private EinstellungEintrag? _einstellung;
    private Arbeitszeit? _arbeitszeit;

    private async Task<EinstellungEintrag> LadenAsync(CancellationToken ct) =>
        _einstellung ??= await db.Einstellungen.AsNoTracking().Include(e => e.Typen).Include(e => e.Eskalationen).AsSplitQuery().FirstOrDefaultAsync(ct) ?? new EinstellungEintrag();

    /// <summary>false: das Modul des Typs ist nicht mehr installiert.</summary>
    public bool Kennt(string kennung) => katalog.Vorgangstypen.ContainsKey(kennung);

    public Vorgangstyp Typ(string kennung) => katalog.Vorgangstypen.GetValueOrDefault(kennung) ?? throw new InvalidOperationException($"Vorgangstyp {kennung} ist in keinem Manifest angemeldet.");

    public async Task<Typvorgabe> TypAsync(string kennung, CancellationToken ct)
    {
        var typ = Typ(kennung);
        return (await LadenAsync(ct)).Typen.FirstOrDefault(t => t.Typ == kennung) is { } eigen
            ? new(typ, eigen.Rolle, eigen.FristStunden, eigen.EskalationStunden)
            : new(typ, typ.Rolle, typ.FristStunden, typ.EskalationStunden);
    }

    /// <summary>Nächste Rolle je Rolle; ohne Eintrag geht es an den Administrator, von dort an niemanden.</summary>
    public async Task<string?> NaechsteRolleAsync(string rolle, string? zuletzt, CancellationToken ct)
    {
        var kette = (await LadenAsync(ct)).Eskalationen.ToDictionary(e => e.Rolle, e => e.NaechsteRolle, StringComparer.Ordinal);
        foreach (var r in new[] { rolle, zuletzt })
        {
            if (r is not null && r != Systemrollen.Administrator)
            {
                kette.TryAdd(r, Systemrollen.Administrator);
            }
        }
        return Eskalation.Naechste(rolle, zuletzt, kette);
    }

    /// <summary>Ohne Betriebskalender zählt Montag bis Freitag.</summary>
    public async Task<bool> IstArbeitstagAsync(DateOnly tag, CancellationToken ct) =>
        kalender is null ? tag.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) : await kalender.IstArbeitstagAsync(tag, ct);

    /// <summary>
    /// Fristrechnung in Arbeitszeit nach der Uhr des Betriebs. Arbeitstage kommen aus dem Betriebskalender und werden
    /// gemerkt, damit ein Lauf mit vielen gleichen Fristen nicht für jede fragt.
    /// </summary>
    public async Task<Arbeitszeit> ArbeitszeitAsync(CancellationToken ct)
    {
        if (_arbeitszeit is null)
        {
            var e = await LadenAsync(ct);
            _arbeitszeit = new Arbeitszeit(new(e.Arbeitsbeginn, e.Arbeitsende), Betriebsuhr.Zone, async (ab, tage) =>
            {
                if (!_arbeitstage.TryGetValue((ab, tage), out var tag))
                {
                    tag = kalender is null ? await Arbeitszeit.MontagBisFreitag(ab, tage) : await kalender.ArbeitstagAsync(ab, tage, ct);
                    _arbeitstage[(ab, tage)] = tag;
                }
                return tag;
            });
        }
        return _arbeitszeit;
    }
}
