using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Contracts;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Vorgang.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Erweiterungspunkt des Moduls Material: Kalkulationen zu einem Artikel, als kalkuliertes Teil oder als Einsatzmaterial. Offen (kein
/// Archivieren) ist nur eine Version in Arbeit; Beleg (kein Löschen, kein Berichtigen durch den Erfasser) ist jede.
/// </summary>
internal sealed class KalkulationArtikelverwendung(KalkulationDbContext db) : IArtikelverwendung
{
    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
        LesenAsync(db.Kalkulationen.AsNoTracking().Where(k => k.Status == Versionsstatus.InArbeit), artikelnummern, ct);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> BelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
        LesenAsync(db.Kalkulationen.AsNoTracking(), artikelnummern, ct);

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
            .Select(k => new Indexverwendung($"Kalkulation {k.Nummer}/{k.Versionsnummer}", k.Zeichnungsindex!, Versionsregeln.Text(k.Status), $"KA02 {k.Nummer}"))];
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
        var versionen = db.Kalkulationen.AsNoTracking().Where(k => k.Status == Versionsstatus.Freigegeben && k.FreigegebenAm >= seit);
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
