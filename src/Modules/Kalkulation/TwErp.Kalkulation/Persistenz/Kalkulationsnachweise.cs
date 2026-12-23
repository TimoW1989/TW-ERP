using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Contracts;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kalkulation.Persistenz.Anfragen;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Vorgang.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Erweiterungspunkt des Moduls Material: Kalkulationen zu einem Artikel, als kalkuliertes Teil oder als Einsatzmaterial. Offen (kein
/// Archivieren) ist nur eine Version in Arbeit oder eine Position einer offenen Anfrage; Beleg (kein Löschen) ist jede. Mit den Angaben rechnen nur
/// Kalkulationen: Eine Position ohne Kalkulation hindert den Erfasser nicht am Berichtigen.
/// </summary>
internal sealed class KalkulationArtikelverwendung(KalkulationDbContext db) : IArtikelverwendung
{
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
        MitAnfragen(await LesenAsync(db.Kalkulationen.AsNoTracking().Where(k => k.Status == Versionsstatus.InArbeit), artikelnummern, ct), await AnfragenAsync(artikelnummern, nurOffene: true, ct));

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> BelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
        MitAnfragen(await LesenAsync(db.Kalkulationen.AsNoTracking(), artikelnummern, ct), await AnfragenAsync(artikelnummern, nurOffene: false, ct));

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> RechnendeBelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
        LesenAsync(db.Kalkulationen.AsNoTracking(), artikelnummern, ct);

    private async Task<List<(string Artikel, string Beleg)>> AnfragenAsync(IReadOnlyCollection<string> artikelnummern, bool nurOffene, CancellationToken ct) =>
        artikelnummern.Count == 0 ? [] : [.. (await db.Anfragepositionen.AsNoTracking()
            .Where(p => artikelnummern.Contains(p.Artikel) && (!nurOffene || db.Anfragen.Any(a => a.Id == p.AnfrageId && a.Status == Anfragestatus.Offen)))
            .OrderBy(p => p.Anfrage).ThenBy(p => p.Position).Select(p => new { p.Artikel, p.Kennung }).ToListAsync(ct)).Select(p => (p.Artikel, $"Anfrage {p.Kennung}"))];

    private static Dictionary<string, IReadOnlyList<string>> MitAnfragen(IReadOnlyDictionary<string, IReadOnlyList<string>> kalkulationen, List<(string Artikel, string Beleg)> anfragen) =>
        kalkulationen.SelectMany(k => k.Value.Select(b => (Artikel: k.Key, Beleg: b))).Concat(anfragen).GroupBy(x => x.Artikel, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(x => x.Beleg)], StringComparer.Ordinal);

    private static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LesenAsync(IQueryable<KalkulationEintrag> versionen, IReadOnlyCollection<string> artikelnummern, CancellationToken ct)
    {
        if (artikelnummern.Count == 0)
        {
            return new Dictionary<string, IReadOnlyList<string>>();
        }
        var teile = await versionen.Where(k => k.Artikel != null && artikelnummern.Contains(k.Artikel)).Select(k => new { Artikel = k.Artikel!, k.Nummer, k.Versionsnummer }).ToListAsync(ct);
        var material = await versionen.SelectMany(k => k.Materialpositionen.Where(m => m.Artikel != null && artikelnummern.Contains(m.Artikel)), (k, m) => new { Artikel = m.Artikel!, k.Nummer, k.Versionsnummer }).ToListAsync(ct);
        return teile.Concat(material).Distinct().GroupBy(x => x.Artikel, StringComparer.Ordinal).ToDictionary(g => g.Key,
            g => (IReadOnlyList<string>)[.. g.OrderBy(x => x.Nummer).ThenBy(x => x.Versionsnummer).Select(x => $"Kalkulation {x.Nummer}/{x.Versionsnummer}")], StringComparer.Ordinal);
    }
}

/// <summary>Erweiterungspunkt des Moduls Material (F6): Versionen in Arbeit und freigegebene mit dem Index, für den sie gerechnet sind.</summary>
internal sealed class KalkulationIndexverwendung(KalkulationDbContext db) : IIndexverwendung
{
    public async Task<IReadOnlyList<Indexverwendung>> OffeneAsync(string artikel, CancellationToken ct = default) =>
        [.. (await db.Kalkulationen.AsNoTracking()
            .Where(k => k.Artikel == artikel && k.Zeichnungsindex != null && (k.Status == Versionsstatus.InArbeit || k.Status == Versionsstatus.Freigegeben))
            .OrderBy(k => k.Nummer).ThenBy(k => k.Versionsnummer).Select(k => new { k.Nummer, k.Versionsnummer, k.Zeichnungsindex, k.Status }).ToListAsync(ct))
            .Select(k => new Indexverwendung($"Kalkulation {k.Nummer}/{k.Versionsnummer}", k.Zeichnungsindex!, Versionsregeln.Text(k.Status), $"KA02 {k.Nummer}")),
            // Positionen mit Kalkulation stehen schon oben; hier fehlen nur die noch nicht begonnenen.
            .. (await db.Anfragepositionen.AsNoTracking().Where(p => p.Artikel == artikel && p.Kalkulation == null && p.Stand != Positionsstand.NichtMachbar && db.Anfragen.Any(a => a.Id == p.AnfrageId && a.Status == Anfragestatus.Offen))
                .OrderBy(p => p.Anfrage).ThenBy(p => p.Position).ToListAsync(ct)).Select(p => new Indexverwendung($"Anfrage {p.Kennung}", p.Zeichnungsindex, Positionsregeln.Text(p.Status), $"KA22 {p.Anfrage}"))];
}

/// <summary>Vertrag <see cref="IKalkulationAuskunft"/>: nur freigegebene und abgelöste Versionen, alles aus dem Schnappschuss der Freigabe.</summary>
internal sealed class KalkulationAuskunft(KalkulationDbContext db) : IKalkulationAuskunft
{
    private IQueryable<KalkulationEintrag> Freigegebene => db.Kalkulationen.AsNoTracking().Where(k => k.Status == Versionsstatus.Freigegeben);

    public async Task<KalkulationInfo?> FreigegebeneAsync(int nummer, CancellationToken ct = default) =>
        await Freigegebene.FirstOrDefaultAsync(k => k.Nummer == nummer, ct) is { } k ? Info(k) : null;

    public async Task<KalkulationInfo?> LesenAsync(int nummer, int version, CancellationToken ct = default) =>
        await db.Kalkulationen.AsNoTracking().FirstOrDefaultAsync(k => k.Nummer == nummer && k.Versionsnummer == version
            && (k.Status == Versionsstatus.Freigegeben || k.Status == Versionsstatus.Abgeloest), ct) is { } k ? Info(k) : null;

    public async Task<IReadOnlyList<KalkulationInfo>> ZuArtikelAsync(string artikel, string? index = null, CancellationToken ct = default) =>
        [.. (await Freigegebene.Where(k => k.Artikel == artikel && (index == null || k.Zeichnungsindex == index))
            .OrderByDescending(k => k.FreigegebenAm).ThenByDescending(k => k.Nummer).ToListAsync(ct)).Select(Info)];

    private static KalkulationInfo Info(KalkulationEintrag k)
    {
        var s = k.LeseSchnappschuss() ?? throw new InvalidOperationException($"Kalkulation {k.Kennung} ist freigegeben, hat aber keinen Schnappschuss.");
        return new(k.Nummer, k.Versionsnummer, k.Status == Versionsstatus.Abgeloest, k.Bezeichnung, k.Artikel ?? "", k.Zeichnungsindex ?? "", k.Kunde, s.Preiseinheit, s.Losgroesse,
            [.. (s.Staffel ?? []).Select(x => new KalkulierteStaffel(x.Losgroesse, x.PreisJePreiseinheit, x.Positionswert, x.Herstellkosten, x.Preisgrenze))],
            [.. (s.Ergebnis?.EinmalkostenSeparat ?? []).Select(e => new KalkulierteEinmalkosten(e.Art.ToString(), e.Bezeichnung, e.Eigentum.ToString(), e.Angebotswert))],
            k.FreigegebenAm ?? k.GeaendertAm, k.FreigegebenVon ?? "");
    }
}

/// <summary>
/// Automatik „Freigegebene Kalkulation melden“: Der Vertrieb bekommt je freigegebener Version eine Aufgabe und muss nicht nachfragen.
/// Eine neue Freigabe ersetzt die Aufgabe der alten Version; nach <see cref="MeldeTage"/> Tagen ohne Reaktion verschwindet sie.
/// </summary>
internal sealed class Kalkulationsaufgaben(KalkulationDbContext db, TimeProvider zeit) : IAufgabenquelle
{
    public const string Objektart = KalkulationDokumente.Art;

    public const int MeldeTage = 30;

    public static AutomatikDefinition Definition { get; } = new("kalkulation.freigabe.melden", "Freigegebene Kalkulation melden",
        "Legt dem Vertrieb eine Aufgabe an, sobald eine Kalkulation freigegeben ist: Preise und Staffeln stehen bereit. Eine neue Version ersetzt die Aufgabe der alten.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; an der Kalkulation ändert die Automatik nie etwas.");

    public static Vorgangstyp Vorgangstyp { get; } = new("kalkulation.kalkulation.freigegeben", "Preis weitergeben", Objektart, KalkulationBerechtigungen.Sehen, Systemrollen.Vertrieb)
    {
        FristStunden = 16,
        EskalationStunden = 0,
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var seit = zeit.GetUtcNow().AddDays(-MeldeTage);
        // Kalkulationen einer Anfrage meldet diese einmal, wenn alles entschieden ist; einzeln wären es so viele Aufgaben wie Positionen.
        var versionen = db.Kalkulationen.AsNoTracking().Where(k => k.Status == Versionsstatus.Freigegeben && k.FreigegebenAm >= seit
            && !db.Anfragepositionen.Any(p => p.Kalkulation == k.Nummer && db.Anfragen.Any(a => a.Id == p.AnfrageId && (a.Status == Anfragestatus.Offen || a.AbgeschlossenAm >= k.FreigegebenAm))));
        if (schluessel is not null)
        {
            var nummern = Nummern(schluessel);
            versionen = versionen.Where(k => nummern.Contains(k.Nummer));
        }
        return [.. (await versionen.Select(k => new { k.Nummer, k.Versionsnummer, k.Bezeichnung, k.Artikel, k.Zeichnungsindex, k.Kunde }).ToListAsync(ct)).Select(k => new Aufgabensoll(
            k.Nummer.ToString(CultureInfo.InvariantCulture), $"version:{k.Versionsnummer}",
            $"Kalkulation {k.Nummer}/{k.Versionsnummer} ist freigegeben, die Preise je Staffel stehen bereit: {k.Bezeichnung}, Artikel {k.Artikel} Index {k.Zeichnungsindex}{(k.Kunde is null ? "" : $", {k.Kunde}")}."))];
    }

    internal static List<int> Nummern(IEnumerable<string> schluessel) =>
        [.. schluessel.Select(s => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0).Where(n => n > 0)];
}

/// <summary>Kalkulationen für Aufgaben und Verweise anderer Module.</summary>
internal sealed class Kalkulationsaufloeser(KalkulationDbContext db, IBerechtigungen rechte) : IObjektbezugAufloeser
{
    public string Modul => KalkulationModule.Kennung;

    public async Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (objektart == Anfrageaufgabe.Objektart && await rechte.HatAsync(KalkulationBerechtigungen.AnfrageSehen, ct))
        {
            var gesucht = Kalkulationsaufgaben.Nummern(schluessel);
            var code = await rechte.HatAsync(KalkulationBerechtigungen.AnfrageAendern, ct) ? "KA22" : "KA23";
            return (await db.Anfragen.AsNoTracking().Where(a => gesucht.Contains(a.Nummer)).Select(a => new { a.Nummer, a.Kunde, a.Kundenreferenz }).ToListAsync(ct))
                .ToDictionary(a => a.Nummer.ToString(CultureInfo.InvariantCulture), a => new Objektanzeige($"Anfrage {a.Nummer} {a.Kunde}{(a.Kundenreferenz is null ? "" : $", {a.Kundenreferenz}")}", $"{code} {a.Nummer}"), StringComparer.Ordinal);
        }
        if (objektart != Kalkulationsaufgaben.Objektart || !await rechte.HatAsync(KalkulationBerechtigungen.Sehen, ct))
        {
            return new Dictionary<string, Objektanzeige>();
        }
        var nummern = Kalkulationsaufgaben.Nummern(schluessel);
        var zeilen = await db.Kalkulationen.AsNoTracking().Where(k => nummern.Contains(k.Nummer)).Select(k => new { k.Nummer, k.Versionsnummer, k.Bezeichnung }).ToListAsync(ct);
        return zeilen.GroupBy(k => k.Nummer).ToDictionary(g => g.Key.ToString(CultureInfo.InvariantCulture),
            g => new Objektanzeige($"{g.Key} {g.MaxBy(k => k.Versionsnummer)!.Bezeichnung}", $"KA02 {g.Key}"), StringComparer.Ordinal);
    }
}
