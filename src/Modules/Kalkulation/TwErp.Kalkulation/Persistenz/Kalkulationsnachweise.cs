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

    public async Task<IReadOnlyList<string>> BelegeAsync(string artikel, string index, CancellationToken ct = default) =>
        [.. (await db.Kalkulationen.AsNoTracking().Where(k => k.Artikel == artikel && k.Zeichnungsindex == index).OrderBy(k => k.Nummer).ThenBy(k => k.Versionsnummer).Select(k => new { k.Nummer, k.Versionsnummer }).ToListAsync(ct))
            .Select(k => $"Kalkulation {k.Nummer}/{k.Versionsnummer}"),
            .. (await db.Anfragepositionen.AsNoTracking().Where(p => p.Artikel == artikel && p.Zeichnungsindex == index).OrderBy(p => p.Anfrage).ThenBy(p => p.Position).Select(p => p.Kennung).ToListAsync(ct)).Select(k => $"Anfrage {k}")];
}

/// <summary>Vertrag <see cref="IKalkulationAuskunft"/>: nur freigegebene und abgelöste Versionen, alles aus dem Schnappschuss der Freigabe.</summary>
internal sealed class KalkulationAuskunft(KalkulationDbContext db) : IKalkulationAuskunft
{
    private IQueryable<KalkulationEintrag> Freigegebene => db.Kalkulationen.AsNoTracking().Where(k => k.Status == Versionsstatus.Freigegeben);

    public async Task<KalkulationInfo?> FreigegebeneAsync(int nummer, CancellationToken ct = default) =>
        await Freigegebene.Include(k => k.Materialpositionen).FirstOrDefaultAsync(k => k.Nummer == nummer, ct) is { } k ? (await InfosAsync([k], ct))[0] : null;

    public async Task<KalkulationInfo?> LesenAsync(int nummer, int version, CancellationToken ct = default) =>
        await db.Kalkulationen.AsNoTracking().Include(k => k.Materialpositionen).FirstOrDefaultAsync(k => k.Nummer == nummer && k.Versionsnummer == version
            && (k.Status == Versionsstatus.Freigegeben || k.Status == Versionsstatus.Abgeloest), ct) is { } k ? (await InfosAsync([k], ct))[0] : null;

    public async Task<Kalkulationsstand?> StandAsync(int nummer, CancellationToken ct = default)
    {
        if (await db.Kalkulationen.AsNoTracking().Where(k => k.Nummer == nummer).OrderByDescending(k => k.Versionsnummer).Select(k => new { k.Versionsnummer, k.Status, k.OhneArtikel }).FirstOrDefaultAsync(ct) is not { } k)
        {
            return null;
        }
        var anfragen = await db.Anfragepositionen.AsNoTracking().Where(p => p.Kalkulation == nummer && p.Stand != Positionsstand.NichtMachbar && db.Anfragen.Any(a => a.Id == p.AnfrageId && a.Status == Anfragestatus.Offen))
            .Select(p => p.Anfrage).Distinct().OrderByDescending(n => n).ToListAsync(ct);
        return new(nummer, k.Versionsnummer, k.Status == Versionsstatus.Verworfen, k.OhneArtikel, anfragen);
    }

    public async Task<IReadOnlyList<KalkulationInfo>> ZuArtikelAsync(string artikel, string? index = null, CancellationToken ct = default) =>
        await InfosAsync(await Freigegebene.Include(k => k.Materialpositionen).Where(k => k.Artikel == artikel && (index == null || k.Zeichnungsindex == index))
            .OrderByDescending(k => k.FreigegebenAm).ThenByDescending(k => k.Nummer).ToListAsync(ct), ct);

    private async Task<List<KalkulationInfo>> InfosAsync(List<KalkulationEintrag> versionen, CancellationToken ct)
    {
        var nummern = versionen.Select(k => k.Nummer).Distinct().ToList();
        if (nummern.Count == 0)
        {
            return [];
        }
        var partner = (await db.Set<PartnerzuordnungEintrag>().AsNoTracking().Where(z => z.Art == Partnerbezug.Kalkulation && nummern.Contains(z.Nummer)).Select(z => new { z.Nummer, z.Name, z.Partner }).ToListAsync(ct))
            .ToLookup(z => (z.Nummer, z.Name), z => z.Partner);
        var lieferzeiten = (await db.Anfragepositionen.AsNoTracking().Where(p => p.LieferzeitAt != null && p.Kalkulation != null && nummern.Contains(p.Kalkulation.Value))
            .OrderByDescending(p => p.Anfrage).Select(p => new { Nummer = p.Kalkulation!.Value, p.LieferzeitAt }).ToListAsync(ct)).ToLookup(p => p.Nummer, p => p.LieferzeitAt);
        // Aus einer Anfrage kalkuliert: Der Kunde steht dort mit Nummer, eine eigene Zuordnung (BP09) gibt es nur für früher als Text erfasste.
        var ausAnfragen = (await db.Anfragepositionen.AsNoTracking().Where(p => p.Kalkulation != null && nummern.Contains(p.Kalkulation.Value))
            .Join(db.Anfragen.AsNoTracking().Where(a => a.Partner != null), p => p.AnfrageId, a => a.Id, (p, a) => new { Nummer = p.Kalkulation!.Value, a.Kunde, a.Partner, Anfrage = a.Nummer })
            .OrderByDescending(x => x.Anfrage).ToListAsync(ct)).ToLookup(x => (x.Nummer, x.Kunde), x => x.Partner);
        string? Partner(KalkulationEintrag k) => k.Kunde is { } kunde ? partner[(k.Nummer, kunde)].FirstOrDefault() ?? ausAnfragen[(k.Nummer, kunde)].FirstOrDefault() : null;
        var geltend = await Freigegebene.Where(k => nummern.Contains(k.Nummer)).Select(k => new { k.Nummer, k.Versionsnummer }).ToDictionaryAsync(k => k.Nummer, k => k.Versionsnummer, ct);
        var offene = (await db.Anfragepositionen.AsNoTracking().Where(p => p.Kalkulation != null && nummern.Contains(p.Kalkulation.Value) && p.Stand != Positionsstand.NichtMachbar)
            .Join(db.Anfragen.AsNoTracking().Where(a => a.Status == Anfragestatus.Offen), p => p.AnfrageId, a => a.Id, (p, a) => new { Position = p, Kopf = a }).ToListAsync(ct)).ToLookup(x => x.Position.Kalkulation!.Value);
        return versionen.ConvertAll(k => Info(k) with
        {
            Partner = Partner(k),
            LieferzeitAt = lieferzeiten[k.Nummer].FirstOrDefault(),
            NeueFassung = k.Status == Versionsstatus.Abgeloest && geltend.TryGetValue(k.Nummer, out var neu) ? neu : null,
            NeuereMengen = k.Status == Versionsstatus.Abgeloest ? [] : [.. offene[k.Nummer].SelectMany(x => x.Position.Vorgabe(x.Kopf).Staffelmengen).Except(Nachkalkulationen.Vergleich(k).Mengen).Order()],
        });
    }

    private static KalkulationInfo Info(KalkulationEintrag k)
    {
        var s = k.LeseSchnappschuss() ?? throw new InvalidOperationException($"Kalkulation {k.Kennung} ist freigegeben, hat aber keinen Schnappschuss.");
        return new(k.Nummer, k.Versionsnummer, k.Status == Versionsstatus.Abgeloest, k.Bezeichnung, k.Artikel ?? "", k.Zeichnungsindex ?? "", k.Kunde, s.Preiseinheit, s.Losgroesse,
            [.. (s.Staffel ?? []).Select(x => new KalkulierteStaffel(x.Losgroesse, x.PreisJePreiseinheit, x.Positionswert, x.Herstellkosten, x.Preisgrenze) { VerkaufspreisUngerundet = x.VerkaufspreisExakt })],
            [.. (s.Ergebnis?.EinmalkostenSeparat ?? []).Select(e => new KalkulierteEinmalkosten(e.Art.ToString(), e.Bezeichnung, e.Eigentum.ToString(), e.Angebotswert))],
            k.FreigegebenAm ?? k.GeaendertAm, k.FreigegebenVon ?? "")
        {
            Zeichnungsnummer = k.Zeichnungsnummer,
            Preisstand = k.Materialpositionen.Min(m => m.Preisstand),
            MaterialgewichtKg = Einsatzgewicht(s),
        };
    }

    /// <summary>Unbekanntes Gewicht eines Materials macht die Summe unbekannt, nie kleiner.</summary>
    internal static decimal? Einsatzgewicht(Domain.Schnappschuss s) =>
        s.Ergebnis?.Material is { Count: > 0 } material && s.Losgroesse > 0 && material.All(m => m.EinsatzKg is not null) ? material.Sum(m => m.EinsatzKg!.Value) / s.Losgroesse : null;
}

/// <summary>Vertrag <see cref="IAnfragemappe"/>: Mappe ohne Preise und Kosten, mit dem Stand, den KA22 zeigt.</summary>
internal sealed class AnfragemappeAuskunft(KalkulationDbContext db) : IAnfragemappe
{
    public async Task<Mappeninfo?> LesenAsync(int nummer, CancellationToken ct = default)
    {
        if (await db.Anfragen.AsNoTracking().FirstOrDefaultAsync(a => a.Nummer == nummer, ct) is not { } a)
        {
            return null;
        }
        var positionen = await db.Anfragepositionen.AsNoTracking().Where(p => p.AnfrageId == a.Id).OrderBy(p => p.Position).ToListAsync(ct);
        var kalkulationen = positionen.Select(p => p.Kalkulation).OfType<int>().Distinct().ToList();
        var freigegeben = await db.Kalkulationen.AsNoTracking().Where(k => kalkulationen.Contains(k.Nummer) && k.Status == Versionsstatus.Freigegeben)
            .Select(k => new { k.Nummer, k.Versionsnummer }).ToDictionaryAsync(k => k.Nummer, k => k.Versionsnummer, ct);
        var fassungen = await Nachkalkulationen.VersionenAsync(db, positionen, ct);
        return new(a.Nummer, Enum.Parse<Mappenstatus>(a.Status.ToString()), a.Kunde, a.Partner, a.Kundenreferenz, a.Eingang, a.Angebotsfrist, a.Wunschtermin, a.VertriebId, a.Vertrieb,
            positionen.ConvertAll(p =>
            {
                var v = p.Vorgabe(a);
                var geaendert = p.Kalkulation is { } nr && p.Stand != Positionsstand.NichtMachbar ? Nachkalkulationen.Aenderungen(p, a, Nachkalkulationen.Massgebend(fassungen[nr])) : [];
                return new Mappenposition(p.Position, p.Artikel, p.Zeichnungsindex, Zeichnungsindex.IstOffen(p.Zeichnungsindex), p.Zeichnungsnummer, p.Bezeichnung, p.KundenSachnummer, p.Werkstoff,
                    v.Staffelmengen, v.Hauptmenge, p.Wunschtermin ?? a.Wunschtermin, p.LieferzeitAt, Enum.Parse<Mappenpositionsstatus>(p.Status.ToString()), p.Kalkulation,
                    p.Kalkulation is { } k && freigegeben.TryGetValue(k, out var version) ? version : null,
                    p.Stand == Positionsstand.NichtMachbar ? Positionsregeln.Grundtext(Positionsregeln.Ablehnungsgruende, p.Ablehnungsgrund, p.Ablehnungstext) : null)
                {
                    Oberflaeche = p.Oberflaeche,
                    GewichtKg = p.GewichtKg,
                    Beigestellt = p.Beigestellt,
                    Nachkalkulation = p.Nachkalkulation switch
                    {
                        Nachkalkulationsstand.Angefragt => Mappennachkalkulation.Angefragt,
                        Nachkalkulationsstand.Begonnen => Mappennachkalkulation.Begonnen,
                        _ when geaendert.Count > 0 => Mappennachkalkulation.Noetig,
                        Nachkalkulationsstand.Freigegeben => Mappennachkalkulation.Freigegeben,
                        _ => Mappennachkalkulation.Keine,
                    },
                    GeaenderteAngaben = [.. geaendert.Select(x => x.Text)],
                    NachkalkulationBis = p.NachkalkulationOffen ? p.NachkalkulationBis : null,
                };
            }));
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
            var code = await rechte.HatAsync(KalkulationBerechtigungen.AnfrageAendern, ct) ? "KA22" : "KA23";
            // „1000001/3“ führt den Kalkulator gleich zur Position; die Seite dort braucht das Recht, Kalkulationen zu ändern.
            var zurPosition = code == "KA22" && await rechte.HatAsync(KalkulationBerechtigungen.Aendern, ct);
            var stellen = schluessel.Select(s => (Schluessel: s, Teile: s.Split('/'))).Where(s => s.Teile.Length <= 2).ToList();
            var gesucht = Kalkulationsaufgaben.Nummern(stellen.Select(s => s.Teile[0])).Distinct().ToList();
            var anfragen = (await db.Anfragen.AsNoTracking().Where(a => gesucht.Contains(a.Nummer)).Select(a => new { a.Nummer, a.Kunde, a.Kundenreferenz }).ToListAsync(ct))
                .ToDictionary(a => a.Nummer.ToString(CultureInfo.InvariantCulture), StringComparer.Ordinal);
            return stellen.Where(s => anfragen.ContainsKey(s.Teile[0])).ToDictionary(s => s.Schluessel, s =>
            {
                var a = anfragen[s.Teile[0]];
                var position = s.Teile.Length == 2 ? s.Teile[1] : null;
                return new Objektanzeige($"Anfrage {a.Nummer}{(position is null ? "" : $" Pos. {position}")} {a.Kunde}{(a.Kundenreferenz is null ? "" : $", {a.Kundenreferenz}")}",
                    $"{code} {a.Nummer}{(position is not null && zurPosition ? $"/{position}" : "")}");
            }, StringComparer.Ordinal);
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
