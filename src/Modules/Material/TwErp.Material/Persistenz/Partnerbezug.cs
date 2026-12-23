using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Data;
using TwErp.Kernel.Objekte;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>
/// Kunden der Artikel und Vorartikel für Löschschutz und Zuordnungsliste des Moduls Partner. Heikel ist der Schlüssel Kunde + Zeichnung:
/// Zwei Schreibweisen desselben Kunden mit derselben Zeichnung wären nach dem Zuordnen zwei Artikel für ein Teil. Das entscheidet ein Mensch.
/// </summary>
internal sealed class Partnerbezug(MaterialDbContext db) : IPartnerbezug
{
    public const string Artikel = "Artikel";
    private const string Vorartikel = "Vorartikel";

    public string Modul => MaterialModule.Kennung;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) =>
        Partnerzuordnungen.Verwendung((await db.Artikel.AsNoTracking().Where(a => a.Partner != null && partnernummern.Contains(a.Partner)).GroupBy(a => a.Partner!)
            .Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct)).Select(g => (g.Key, g.Anzahl, Artikel, Artikel)));

    public async Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default)
    {
        var offen = await db.Artikel.AsNoTracking().Where(a => a.Kunde != null && a.Partner == null).Select(a => new { a.Kunde, a.Nummer, a.Status }).ToListAsync(ct);
        return
        [
            .. offen.ToLookup(a => a.Status == nameof(Artikelstatus.Vorartikel) ? Vorartikel : Artikel, a => (a.Kunde!, a.Nummer)).OrderBy(g => g.Key, StringComparer.Ordinal)
                .SelectMany(g => Partnerzuordnungen.Freitexte(g, g.Key)),
        ];
    }

    private sealed record Teil(string Nummer, string? Text, string Partner, string Zeichnung, string? Zeichnungsnummer);

    public async Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(zuordnungen);
        var ziele = zuordnungen.Where(z => z.Bezug == Partnerbezugsart.Kunde).ToDictionary(z => z.Text, z => z.Partner, StringComparer.Ordinal);
        if (ziele.Count == 0)
        {
            return [];
        }
        List<string> texte = [.. ziele.Keys];
        List<string> partner = [.. ziele.Values.Distinct(StringComparer.Ordinal)];
        // Ersetzte Artikel zählen nicht: Für sie ist entschieden, welcher gilt.
        var neue = (await Geltende(db.Artikel.AsNoTracking()).Where(a => a.Partner == null && a.ZeichnungSchluessel != null && a.Kunde != null && texte.Contains(a.Kunde))
            .Select(a => new { a.Nummer, a.Kunde, a.ZeichnungSchluessel, a.Zeichnungsnummer }).ToListAsync(ct))
            .Select(a => new Teil(a.Nummer, a.Kunde, ziele[a.Kunde!], a.ZeichnungSchluessel!, a.Zeichnungsnummer));
        var vorhandene = (await Geltende(db.Artikel.AsNoTracking()).Where(a => a.Partner != null && partner.Contains(a.Partner) && a.ZeichnungSchluessel != null)
            .Select(a => new { a.Nummer, a.Partner, a.ZeichnungSchluessel, a.Zeichnungsnummer }).ToListAsync(ct))
            .Select(a => new Teil(a.Nummer, null, a.Partner!, a.ZeichnungSchluessel!, a.Zeichnungsnummer));
        return
        [
            .. neue.Concat(vorhandene).GroupBy(t => (t.Partner, t.Zeichnung)).Where(g => g.Count() > 1)
                .OrderBy(g => g.Key.Partner, StringComparer.Ordinal).ThenBy(g => g.Key.Zeichnung, StringComparer.Ordinal)
                .SelectMany(g =>
                {
                    var nummern = g.Select(t => t.Nummer).Order(StringComparer.Ordinal).ToList();
                    var grund = $"Zeichnung {g.First().Zeichnungsnummer}: Die Artikel {string.Join(" und ", nummern)} wären dann dasselbe Teil desselben Kunden. Einen davon durch den anderen ersetzen.";
                    return g.Where(t => t.Text is not null).Select(t => t.Text!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
                        .Select(text => new Partnerkonflikt(text, [.. nummern.Select(n => new Objektbezug(MaterialModule.Kennung, Artikel, n))], grund));
                }),
        ];
    }

    public async Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default)
    {
        if (await PruefenAsync(zuordnungen, ct) is { Count: > 0 } konflikte)
        {
            throw new PartnerkonfliktException(konflikte);
        }
        try
        {
            return await Partnerzuordnungen.ZuordnenAsync(db, db.Artikel, zuordnungen, ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            // Zwischen Prüfung und Sichern kam ein Artikel mit derselben Zeichnung dazu.
            throw new PartnerkonfliktException("Gerade ist ein Artikel mit einer dieser Zeichnungen dazugekommen. Die Vorschau neu laden.", ex);
        }
    }

    public async Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default)
    {
        try
        {
            return await Partnerzuordnungen.ZuruecknehmenAsync(db, db.Artikel, lauf, ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            throw new PartnerkonfliktException("Zu einem Artikel dieses Laufs gibt es inzwischen einen zweiten mit demselben Kundennamen und derselben Zeichnung. Erst einen der beiden ersetzen.", ex);
        }
    }

    /// <summary>Ohne Artikel, die gesperrt und durch einen anderen ersetzt sind.</summary>
    public static IQueryable<ArtikelEintrag> Geltende(IQueryable<ArtikelEintrag> artikel) => artikel.Where(a => !a.Gesperrt || a.ErsetztDurch == null);

    public static bool Ersetzt(ArtikelEintrag a) => a.Gesperrt && a.ErsetztDurch is not null;

    /// <summary>
    /// Artikel je Zeichnungsschlüssel zu einem Kunden: über die Partnernummer, dazu noch nicht zugeordnete mit demselben Namen; ohne Nummer
    /// über den Namen, auch wenn der Artikel inzwischen zugeordnet ist. Ein ersetzter Artikel führt zu dem, der gilt.
    /// </summary>
    /// <param name="ohne">Eigener Artikel beim Ändern.</param>
    public static async Task<Dictionary<string, ArtikelEintrag>> FindeAsync(MaterialDbContext db, string? partner, string? kunde, IReadOnlyCollection<string> zeichnungen, Guid? ohne, CancellationToken ct)
    {
        var schluessel = Vorartikelregeln.Kundenschluessel(kunde);
        if (zeichnungen.Count == 0 || (partner ?? schluessel) is null)
        {
            return [];
        }
        var eigene = ohne ?? Guid.Empty;
        var treffer = await db.Artikel.AsNoTracking().Where(a => a.Id != eigene && zeichnungen.Contains(a.ZeichnungSchluessel!)
            && ((partner != null && a.Partner == partner) || (schluessel != null && a.KundeSchluessel == schluessel && (partner == null || a.Partner == null)))).ToListAsync(ct);
        var ergebnis = treffer.GroupBy(a => a.ZeichnungSchluessel!, StringComparer.Ordinal).ToDictionary(g => g.Key,
            g => g.OrderBy(Ersetzt).ThenByDescending(a => a.Partner is not null && a.Partner == partner).ThenBy(a => a.Nummer, StringComparer.Ordinal).First(), StringComparer.Ordinal);
        foreach (var (zeichnung, alt) in ergebnis.Where(e => Ersetzt(e.Value)).ToList())
        {
            if (await Geltende(db.Artikel.AsNoTracking()).FirstOrDefaultAsync(a => a.Id != eigene && a.ZeichnungSchluessel == zeichnung && ((alt.Partner != null && a.Partner == alt.Partner) || a.Nummer == alt.ErsetztDurch), ct) is { } gilt)
            {
                ergebnis[zeichnung] = gilt;
            }
        }
        return ergebnis;
    }
}

/// <summary>
/// Partnernummer zu einem Kundennamen, den eine Anfrage nur als Text nennt. Kein Raten: Es zählt nur ein Name, den jemand in diesen Artikeln
/// schon eindeutig zugeordnet hat, oder genau der Kurzname eines einzigen Partners. Der Artikel nennt die Nummer, das Ergebnis weist darauf hin.
/// </summary>
internal static class Partnerherkunft
{
    public static AutomatikDefinition Definition { get; } = new("material.kunde.zuordnen", "Bekannte Kunden an neuen Vorartikeln zuordnen",
        "Nennt eine Anfrage den Kunden nur als Text, trägt der neue Vorartikel die Partnernummer, wenn diese Schreibweise schon zugeordnet ist oder genau dem Kurznamen eines Partners entspricht. Vorhandene Artikel ändern sich nicht.",
        Automatikstufe.Vorbelegen);

    public static async Task<Partnerstammsatz?> ZumTextAsync(MaterialDbContext db, IAutomatiken? automatiken, string? kunde, CancellationToken ct)
    {
        if (Vorartikelregeln.Kundenschluessel(kunde) is not { } schluessel || db.Partnerverzeichnis is not { } verzeichnis || (automatiken is not null && !await automatiken.IstAktivAsync(Definition.Kennung, ct)))
        {
            return null;
        }
        var schon = await db.Artikel.AsNoTracking().Where(a => a.KundeSchluessel == schluessel && a.Partner != null).Select(a => a.Partner!).Distinct().Take(2).ToListAsync(ct);
        var satz = schon.Count switch
        {
            0 => await verzeichnis.MitNamenAsync(kunde!.Trim(), Partnerbezugsart.Kunde, ct),
            1 => await verzeichnis.LesenAsync(schon[0], Partnerbezugsart.Kunde, ct),
            _ => null,
        };
        return satz is { Gesperrt: false } ? satz : null;
    }
}
