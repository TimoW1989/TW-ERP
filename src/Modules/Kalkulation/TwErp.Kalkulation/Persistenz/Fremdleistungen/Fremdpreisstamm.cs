using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Partner.Contracts;

namespace TwErp.Kalkulation.Persistenz.Fremdleistungen;

/// <summary>Warum der übernommene Preis nicht mehr der heutige ist.</summary>
public enum Fremdabweichung
{
    /// <summary>In KA12 stehen heute andere Werte.</summary>
    Geaendert,

    /// <summary>Der Preis ist in KA12 gelöscht.</summary>
    Entfallen,
    Abgelaufen,

    /// <summary>Beim Lieferanten darf nicht mehr bestellt werden.</summary>
    LieferantGesperrt,
}

/// <summary>Fremdarbeitsgang gegen KA12; fehlt, wenn nichts abweicht oder der Preis von Hand ist.</summary>
/// <param name="Index">Position des Arbeitsgangs in der Liste, ab 0.</param>
/// <param name="Heute">Werte von heute zum Übernehmen; null, wenn es den Preis nicht mehr gibt oder er nicht mehr gilt.</param>
public sealed record Fremdabgleich(int Index, string Arbeitsgang, string Artbezeichnung, Fremdabweichung Abweichung, Fremdbezug? Heute);

/// <summary>Verbindung zwischen Fremdarbeitsgang und den Preisen aus KA12: „Stand von damals“ beim Sichern, Abgleich mit heute beim Lesen (Leitplanke B7).</summary>
internal static class Fremdpreisstamm
{
    public static async Task<List<FremdleistungspreisEintrag>> PreiseAsync(KalkulationDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        ids.Count == 0 ? [] : await db.Fremdleistungspreise.AsNoTracking().Include(p => p.Staffel).Where(p => ids.Contains(p.Id)).ToListAsync(ct);

    /// <summary>Werte eines Preises für den Fremdarbeitsgang; der Preis je Einheit ist der ersten Stufe, bis die Menge feststeht (<see cref="Fremdstaffel"/>).</summary>
    public static Fremdbezug Bezug(FremdleistungspreisEintrag p) => new(p.Basis, p.Stufen[0].PreisEuro, p.MindestpreisEuro, p.TransportEuro, p.LieferzeitAt, p.Lieferant, p.Lieferantennummer, p.Art, p.Id, p.Stand, p.Stufen);

    /// <summary>
    /// Vor dem Sichern: Ein Verweis auf KA12 bleibt nur, wenn die Preiswerte wirklich von dort stammen, heute oder beim letzten Sichern. Sonst gilt der Preis als
    /// von Hand; der eingegebene Wert bleibt in jedem Fall stehen.
    /// </summary>
    public static async Task<Kalkulationsauftrag> HerkunftAsync(KalkulationDbContext db, Kalkulationsauftrag auftrag, Kalkulationsauftrag? bisher, CancellationToken ct)
    {
        // Fehlende Listen meldet danach die Prüfung.
        if (auftrag.Arbeitsgaenge?.All(a => a is not null) != true)
        {
            return auftrag;
        }
        var quellen = auftrag.Arbeitsgaenge.Select(a => a.Fremd?.Preisquelle).OfType<Guid>().Distinct().ToList();
        var ohneQuelle = auftrag.Arbeitsgaenge.Any(a => a.Fremd is { Preisquelle: null } f && (f.Staffel is not null || f.Preisstand is not null));
        if (quellen.Count == 0 && !ohneQuelle)
        {
            return auftrag;
        }
        var bekannt = (await PreiseAsync(db, quellen, ct)).Select(Bezug).Concat((bisher?.Arbeitsgaenge ?? []).Select(a => a.Fremd).OfType<Fremdbezug>()).Where(f => f.Preisquelle is not null).ToList();
        return auftrag with
        {
            Arbeitsgaenge = [.. auftrag.Arbeitsgaenge.Select(a => a.Fremd is not { } f || (f.Preisquelle is not null && bekannt.Any(b => b.Preisquelle == f.Preisquelle && GleichePreise(b, f)))
                ? a : a with { Fremd = f with { Preisquelle = null, Preisstand = null, Staffel = null } })],
        };
    }

    public static bool GleichePreise(Fremdbezug a, Fremdbezug b) => a.Basis == b.Basis && a.MindestpreisEuro == b.MindestpreisEuro && a.TransportEuro == b.TransportEuro && a.Preisstand == b.Preisstand
        && (a.Staffel ?? []).SequenceEqual(b.Staffel ?? []);

    /// <summary>Partnernummern, bei denen nicht bestellt werden darf; ohne Modul Partner keine.</summary>
    public static async Task<IReadOnlySet<string>> GesperrteAsync(IServiceProvider dienste, IEnumerable<string?> nummern, CancellationToken ct)
    {
        var gesperrt = new HashSet<string>(StringComparer.Ordinal);
        if (dienste.GetService<ILieferantenAuskunft>() is { } auskunft)
        {
            foreach (var nr in nummern.OfType<string>().Distinct(StringComparer.Ordinal))
            {
                if ((await auskunft.PruefeAsync(nr, Vorhaben.Bestellung, ct)).Zulaessigkeit == Zulaessigkeit.Gesperrt)
                {
                    gesperrt.Add(nr);
                }
            }
        }
        return gesperrt;
    }

    /// <summary>Fremdbezug mit dem Preis der Losgröße.</summary>
    private static Fremdbezug FuerMenge(Kalkulationsauftrag auftrag, Arbeitsgang ag) => Fremdstaffel.Anwenden(auftrag with { Arbeitsgaenge = [ag] }, auftrag.Losgroesse).Arbeitsgaenge[0].Fremd!;

    public static async Task<IReadOnlyList<Fremdabgleich>> AbgleichenAsync(KalkulationDbContext db, Kalkulationsauftrag auftrag, IServiceProvider dienste, CancellationToken ct)
    {
        var quellen = auftrag.Arbeitsgaenge.Select(a => a.Fremd?.Preisquelle).OfType<Guid>().Distinct().ToList();
        if (quellen.Count == 0)
        {
            return [];
        }
        var preise = (await PreiseAsync(db, quellen, ct)).ToDictionary(p => p.Id);
        var arten = await db.Fremdleistungsarten.AsNoTracking().ToDictionaryAsync(a => a.Kennung, a => a.Bezeichnung, StringComparer.Ordinal, ct);
        var gesperrt = await GesperrteAsync(dienste, preise.Values.Select(p => p.Lieferantennummer), ct);
        var heute = Materialstamm.Heute();
        List<Fremdabgleich> liste = [];
        foreach (var (ag, i) in auftrag.Arbeitsgaenge.Select((ag, i) => (ag, i)))
        {
            if (ag.Fremd is not { Preisquelle: { } quelle } f)
            {
                continue;
            }
            var p = preise.GetValueOrDefault(quelle);
            var stamm = p is null ? null : Bezug(p);
            Fremdabweichung? was = p is null ? Fremdabweichung.Entfallen
                : p.GueltigBis < heute ? Fremdabweichung.Abgelaufen
                : p.Lieferantennummer is { } nr && gesperrt.Contains(nr) ? Fremdabweichung.LieferantGesperrt
                : !GleichePreise(stamm!, f) ? Fremdabweichung.Geaendert : null;
            if (was is { } w)
            {
                liste.Add(new(i, ag.Nummer, f.Art is { } art ? arten.GetValueOrDefault(art, art) : ag.Bezeichnung, w, w == Fremdabweichung.Geaendert ? FuerMenge(auftrag, ag with { Fremd = stamm }) : null));
            }
        }
        return liste;
    }
}
