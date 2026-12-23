using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Vertrag <see cref="IChargenAuskunft"/>: Chargen und ihre Kette für andere Module (später Lager, Versand, Qualität).</summary>
internal sealed class ChargenAuskunft(MaterialDbContext db) : IChargenAuskunft
{
    public async Task<IReadOnlyList<ChargeInfo>> LesenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default) =>
        [.. (await db.Chargen.AsNoTracking().Where(c => nummern.Contains(c.Nummer)).OrderBy(c => c.Nummer).ToListAsync(ct)).Select(Info)];

    public Task<IReadOnlyList<Chargenknoten>> VorfahrenAsync(string nummer, CancellationToken ct = default) => KetteAsync(nummer, rueckwaerts: true, ct);

    public Task<IReadOnlyList<Chargenknoten>> NachfahrenAsync(string nummer, CancellationToken ct = default) => KetteAsync(nummer, rueckwaerts: false, ct);

    public async Task<IReadOnlyList<ZeugnisInfo>> ZeugnisseAsync(string nummer, CancellationToken ct = default)
    {
        var c = await db.Chargen.AsNoTracking().FirstOrDefaultAsync(x => x.Nummer == nummer, ct);
        if (c is null)
        {
            return [];
        }
        var vorfahren = await Chargenkette.RueckwaertsAsync(db, c.Id, ct);
        var ids = vorfahren.Chargen.Append(c.Id).ToList();
        var zeugnisse = await db.Zeugnisse.AsNoTracking().Include(z => z.Chargen).Where(z => z.Chargen.Any(x => ids.Contains(x.ChargeId))).ToListAsync(ct);
        return [.. zeugnisse.SelectMany(z => z.Chargen.Where(x => ids.Contains(x.ChargeId)).Select(x => new ZeugnisInfo(z.Art, z.Nummer, z.Aussteller, z.Datum, x.ChargeNummer, x.ChargeId != c.Id, z.Dokument)))
            .OrderBy(z => z.VonVorfahre).ThenBy(z => z.Charge, StringComparer.Ordinal).ThenBy(z => z.Nummer, StringComparer.Ordinal)];
    }

    private async Task<IReadOnlyList<Chargenknoten>> KetteAsync(string nummer, bool rueckwaerts, CancellationToken ct)
    {
        var c = await db.Chargen.AsNoTracking().FirstOrDefaultAsync(x => x.Nummer == nummer, ct);
        if (c is null)
        {
            return [];
        }
        var kette = rueckwaerts ? await Chargenkette.RueckwaertsAsync(db, c.Id, ct) : await Chargenkette.VorwaertsAsync(db, c.Id, ct);
        var ids = kette.Chargen.Append(c.Id).ToList();
        var chargen = await db.Chargen.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        return [.. kette.Knoten.Select(k => new Chargenknoten(Info(chargen[k.Charge]), k.Ebene, chargen[k.Ueber].Nummer, new Menge(k.Menge, k.Einheit), k.MasseKg))];
    }

    internal static ChargeInfo Info(ChargeEintrag c) => new(c.Nummer, c.ArtikelNummer, c.ArtikelIndex, c.Stufe,
        Chargentexte.Herkunft(Enum.Parse<Chargenstufe>(c.Stufe)).ToString(), new Menge(c.Menge, c.Einheit), c.MasseKg, c.RezyklatAnteilProzent, c.Status, c.Schmelze);
}

/// <summary>Vertrag <see cref="IRezyklatPruefung"/>: Regel <see cref="Rezyklatregel"/> über der Charge und ihren Vorfahren aus der Datenbank.</summary>
internal sealed class RezyklatPruefung(MaterialDbContext db) : IRezyklatPruefung
{
    public async Task<Rezyklatbefund> PruefeChargeAsync(string chargennummer, Abnehmer abnehmer, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(abnehmer);
        var c = await db.Chargen.AsNoTracking().FirstOrDefaultAsync(x => x.Nummer == chargennummer, ct);
        if (c is null)
        {
            // Unbekannt heißt nie „zulässig“.
            return new(false, 0m, $"Die Charge {chargennummer} gibt es für diesen Mandanten nicht.", []);
        }
        var vorfahren = await Chargenkette.RueckwaertsAsync(db, c.Id, ct);
        var ids = vorfahren.Chargen.Append(c.Id).ToList();
        var chargen = await db.Chargen.AsNoTracking().Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        var artikel = await ChargenEndpunkte.ArtikelAsync(db, chargen.Select(x => x.ArtikelId), ct);
        var mitEltern = (await db.Chargenbezuege.AsNoTracking().Where(b => ids.Contains(b.KindId)).Select(b => b.KindId).Distinct().ToListAsync(ct)).ToHashSet();
        var knoten = chargen.ToDictionary(x => x.Id, x => ChargenEndpunkte.Knoten(x, artikel, mitEltern.Contains(x.Id)));
        // Vorfahren nach Ebene: Quellen weit oben zuerst, so steht die Ursache vorn.
        var reihenfolge = vorfahren.Knoten.GroupBy(k => k.Charge).OrderByDescending(g => g.Max(k => k.Ebene)).ThenBy(g => knoten[g.Key].Charge, StringComparer.Ordinal).Select(g => knoten[g.Key]).ToList();
        return Rezyklatregel.PruefeCharge(abnehmer, knoten[c.Id], reihenfolge);
    }

    public async Task<Rezyklatbefund> PruefeArtikelAsync(string artikelnummer, Abnehmer abnehmer, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(abnehmer);
        var a = await db.Artikel.AsNoTracking().FirstOrDefaultAsync(x => x.Nummer == artikelnummer, ct);
        return a is null
            ? new(false, 0m, $"Den Artikel {artikelnummer} gibt es für diesen Mandanten nicht.", [])
            : Rezyklatregel.PruefeArtikel(abnehmer, a.Nummer, Enum.Parse<Rezyklatart>(a.Rezyklat));
    }
}

/// <summary>Probe der Rezyklatsperre in der Oberfläche (MSC3, MB56) bis zum Kundenmodul: Vorgabe kommt als Parameter.</summary>
internal static class RezyklatEndpunkte
{
    public static void MapRezyklat(this RouteGroupBuilder api) =>
        api.MapGet("/rezyklat/pruefung", Pruefen).Berechtigung(MaterialBerechtigungen.RezyklatPruefen);

    private static async Task<IResult> Pruefen(string? charge, string? artikel, Rezyklatvorgabe? vorgabe, string? abnehmer, IRezyklatPruefung pruefung, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(charge) == string.IsNullOrWhiteSpace(artikel))
        {
            return Antworten.Ungueltig("Regeneratprüfung", "charge", "Genau eine Charge oder einen Artikel angeben.");
        }
        var v = vorgabe ?? Rezyklatvorgabe.KeinRezyklat;
        var name = string.IsNullOrWhiteSpace(abnehmer) ? (v == Rezyklatvorgabe.KeinRezyklat ? "Abnehmer ohne Regenerat" : "Abnehmer ohne Vorgabe") : abnehmer.Trim();
        var wer = new Abnehmer(name, name, v);
        return Results.Ok(string.IsNullOrWhiteSpace(charge)
            ? await pruefung.PruefeArtikelAsync(artikel!.Trim(), wer, ct)
            : await pruefung.PruefeChargeAsync(charge.Trim(), wer, ct));
    }
}
