using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

/// <summary>
/// Hinweis „gibt es schon“ zu den Angaben eines Partners. Kandidaten kommen aus der Datenbank, die Einstufung aus <see cref="Dublettenregel"/>.
/// Gründe aus Feldern, die der Benutzer nicht sehen darf, nennt sie nicht und benutzt sie nicht.
/// </summary>
internal sealed class Dublettensuche(PartnerDbContext db, IAutomatiken automatiken, IBerechtigungen rechte)
{
    private const int Hoechstens = 5;

    public async Task<IReadOnlyList<Dublettentreffer>> SucheAsync(Dublettenanfrage a, CancellationToken ct)
    {
        if (!await automatiken.IstAktivAsync(Partnerautomatiken.Dubletten.Kennung, ct))
        {
            return [];
        }
        var kontakte = await rechte.HatAsync(PartnerBerechtigungen.AnsprechpartnerSehen, ct);
        var konditionen = await rechte.HatAsync(PartnerBerechtigungen.KonditionenSehen, ct);
        var land = a.Land ?? Laender.Inland;
        var schluessel = Namensform.Schluessel(a.Name);
        schluessel = schluessel.Length < 3 ? "" : schluessel;
        var ust = konditionen ? UstIdNr.Normalisieren(a.UstIdNr) : null;
        var domaene = kontakte ? Kontaktform.Domaene(a.EMail?.Trim()) : null;
        var telefon = kontakte ? Kontaktform.Telefonschluessel(a.Telefon?.Trim(), land) : null;
        if (schluessel.Length == 0 && ust is null && domaene is null && telefon is null)
        {
            return [];
        }

        var kandidaten = await db.Partner.AsNoTracking().Include(p => p.Rollen)
            .Where(p => p.Id != a.Ohne)
            .Where(p => (ust != null && p.UstIdNr == ust)
                || (schluessel != "" && (EF.Functions.TrigramsSimilarity(p.Namensschluessel, schluessel) >= 0.6 || p.Namensschluessel.StartsWith(schluessel) || schluessel.StartsWith(p.Namensschluessel)))
                || (domaene != null && (p.EMailDomaene == domaene || db.Ansprechpartner.Any(k => k.PartnerId == p.Id && k.EMailDomaene == domaene)))
                || (telefon != null && (p.Telefonschluessel == telefon || db.Ansprechpartner.Any(k => k.PartnerId == p.Id && (k.Telefonschluessel == telefon || k.Mobilschluessel == telefon)))))
            .OrderByDescending(p => (ust != null && p.UstIdNr == ust) || p.Namensschluessel == schluessel)
            .ThenByDescending(p => EF.Functions.TrigramsSimilarity(p.Namensschluessel, schluessel)).ThenBy(p => p.Nummer)
            .Select(p => new { Partner = p, Aehnlichkeit = EF.Functions.TrigramsSimilarity(p.Namensschluessel, schluessel) })
            .Take(50)
            .ToListAsync(ct);
        var ids = kandidaten.Select(k => k.Partner.Id).ToList();
        var personen = kontakte
            ? await db.Ansprechpartner.AsNoTracking().Where(k => ids.Contains(k.PartnerId)).Select(k => new { k.PartnerId, k.EMailDomaene, k.Telefonschluessel, k.Mobilschluessel }).ToListAsync(ct)
            : [];
        var gesperrt = await PartnerAuskunft.WirksameSperren(db).Where(s => ids.Contains(s.PartnerId) && s.Art == nameof(Sperrart.Stammsatzsperre)).Select(s => s.PartnerId).ToListAsync(ct);

        var (plz, ort) = Partnerregeln.TrennePlz(a.Plz, a.Ort);
        var neu = new Dublettenmerkmale(schluessel, plz, Ortschluessel(ort), ust, Menge(domaene), Menge(telefon));
        return
        [
            .. kandidaten.Select(k =>
                {
                    var p = k.Partner;
                    var eigene = personen.Where(x => x.PartnerId == p.Id).ToList();
                    var befund = Dublettenregel.Vergleiche(neu, new(p.Namensschluessel, p.Plz, p.Ortschluessel, konditionen ? p.UstIdNr : null,
                        kontakte ? Menge([p.EMailDomaene, .. eigene.Select(x => x.EMailDomaene)]) : [],
                        kontakte ? Menge([p.Telefonschluessel, .. eigene.SelectMany(x => new[] { x.Telefonschluessel, x.Mobilschluessel })]) : []), schluessel.Length == 0 ? 0 : k.Aehnlichkeit);
                    return (Partner: p, Befund: befund, k.Aehnlichkeit);
                })
                .Where(x => x.Befund is not null)
                .OrderByDescending(x => x.Befund!.Stufe).ThenByDescending(x => x.Aehnlichkeit).ThenBy(x => x.Partner.Nummer, StringComparer.Ordinal)
                .Take(Hoechstens)
                .Select(x => new Dublettentreffer(x.Partner.Nummer, x.Partner.Name, x.Partner.Plz, x.Partner.Ort, PartnerEndpunkte.Kurz(x.Partner.Rollen), gesperrt.Contains(x.Partner.Id),
                    x.Befund!.Stufe, x.Befund.Gruende)),
        ];
    }

    /// <summary>Vergleichsform eines Ortes; leer → null.</summary>
    public static string? Ortschluessel(string? ort) =>
        string.Concat(Namensform.Falten(ort).Where(char.IsLetterOrDigit)) is { Length: > 0 } s ? s : null;

    private static List<string> Menge(params string?[] werte) => [.. werte.OfType<string>().Distinct(StringComparer.Ordinal)];
}
