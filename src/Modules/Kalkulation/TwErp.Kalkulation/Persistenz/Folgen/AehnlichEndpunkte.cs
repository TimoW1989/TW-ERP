using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kalkulation.Domain.Folgen;
using TwErp.Kalkulation.Persistenz.Anfragen;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Persistenz.Folgen;

/// <summary>Was zum Teil schon bekannt ist; fehlende Angaben ergänzt der Artikel.</summary>
/// <param name="Artikel">Artikelnummer; er selbst und seine Kalkulationen sind keine Ähnlichteile, sondern Wiederholteile.</param>
/// <param name="Werkstoff">Werkstoffnummer aus dem Material der Kalkulation.</param>
/// <param name="Anfrageposition">Position, zu der kalkuliert wird: Teile derselben Anfrage sind so gekennzeichnet.</param>
/// <param name="Kalkulation">Nummer der geöffneten Kalkulation; sie ist sich selbst kein Ähnlichteil, auch wenn ihr Artikel inzwischen ein anderer ist.</param>
public sealed record Aehnlichkeitsanfrage(string? Artikel, string? Bezeichnung = null, string? Kunde = null, string? Werkstoff = null, decimal? GewichtKg = null, Guid? Anfrageposition = null, int? Kalkulation = null);

/// <param name="Punkte">0 bis 100 (<see cref="Aehnlichkeit"/>); nach ihnen ist die Liste geordnet.</param>
/// <param name="Position">Nummer der Position, wenn das Teil in derselben Anfrage steht.</param>
public sealed record Aehnlichteil(
    Guid Id, int Nummer, int Versionsnummer, Versionsstatus Status, string Bezeichnung, string? Artikel, string? Zeichnungsnummer, string? Index, string? Kunde, int Arbeitsgaenge, int Losgroesse, int Preiseinheit,
    decimal? PreisJePreiseinheit, DateTimeOffset Stand, int AlterTage, int Punkte, IReadOnlyList<string> Gruende, int? Position);

/// <summary>Kopie einer Kalkulation mit heutigen Sätzen und Preisen und den Abweichungen in Klartext.</summary>
/// <param name="Pruefen">Was am Material nicht vom Zielteil stammt oder sich nicht übertragen ließ; leer ohne Ziel.</param>
public sealed record Aehnlichkopie(int Nummer, int Versionsnummer, string Bezeichnung, IReadOnlyList<string> Abweichungen, Kalkulationsauftrag Auftrag, IReadOnlyList<string> Pruefen);

/// <summary>Ähnlichteile zum Kopieren: feste Regeln mit Begründung, keine automatische Übernahme (Leitplanke F16, Stufe „vorschlagen“).</summary>
internal static class AehnlichEndpunkte
{
    public const int Hoechstens = 8;

    /// <summary>So viele Kalkulationen werden je Suche verglichen: die jüngsten desselben Kunden oder Werkstoffs, dazu die jüngsten überhaupt.</summary>
    private const int Kandidaten = 400;

    public static void MapAehnlichteile(this RouteGroupBuilder api)
    {
        // Nennt Sätze und Preise im Klartext bzw. liefert den Auftrag zum Kopieren: Anlegen setzt das Recht auf die Kosten voraus.
        api.MapPost("/aehnlich", Suche).Berechtigung(KalkulationBerechtigungen.Anlegen);
        api.MapGet("/{id:guid}/kopie", Kopie).Berechtigung(KalkulationBerechtigungen.Anlegen);
    }

    private sealed record Kandidat(
        Guid Id, int Nummer, int Versionsnummer, Versionsstatus Status, string Bezeichnung, string? Artikel, string? Zeichnungsnummer, string? Index, string? Kunde, decimal? FertiggewichtKg, int Arbeitsgaenge, int Losgroesse,
        int Preiseinheit, decimal? Preis, DateTimeOffset GeaendertAm, List<string> Werkstoffe);

    private static async Task<IResult> Suche(Aehnlichkeitsanfrage? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var nummer = Materialstamm.Leer(e?.Artikel);
        var artikel = (await Materialstamm.ArtikelAsync(dienste, [nummer], ct)).Values.FirstOrDefault();
        var werkstoff = Materialstamm.Leer(e?.Werkstoff) ?? artikel?.Werkstoff;
        var kunde = Materialstamm.Leer(e?.Kunde) ?? artikel?.Kunde;
        var bezeichnung = Materialstamm.Leer(e?.Bezeichnung) ?? artikel?.Bezeichnung;
        if (bezeichnung is null && werkstoff is null)
        {
            return Results.Ok(Array.Empty<Aehnlichteil>());
        }

        var offen = e?.Kalkulation;
        // Nur die neueste, nicht verworfene Version je Kalkulation und nur mit Arbeitsgängen: sonst gibt es nichts zu kopieren.
        var alle = db.Kalkulationen.AsNoTracking().Where(k => k.Status != Versionsstatus.Verworfen && (k.Artikel == null || k.Artikel != nummer) && (offen == null || k.Nummer != offen) && k.Arbeitsgaenge.Count > 0
            && !db.Kalkulationen.Any(j => j.Nummer == k.Nummer && j.Versionsnummer > k.Versionsnummer && j.Status != Versionsstatus.Verworfen));
        var nahe = await LadenAsync(alle.Where(k => (kunde != null && k.Kunde == kunde) || (werkstoff != null && k.Materialpositionen.Any(m => m.Werkstoff == werkstoff))), ct);
        var juengste = await LadenAsync(alle, ct);
        var kandidaten = nahe.Concat(juengste).DistinctBy(k => k.Id).ToList();

        var infos = await Materialstamm.ArtikelAsync(dienste, kandidaten.Select(k => k.Artikel), ct);
        var stoffe = await Materialstamm.WerkstoffeAsync(dienste, kandidaten.SelectMany(k => k.Werkstoffe).Concat(infos.Values.Select(a => a.Werkstoff)).Append(werkstoff), ct);
        string? Gruppe(IEnumerable<string?> werkstoffe) => werkstoffe.OfType<string>().Select(w => stoffe.GetValueOrDefault(w)?.Zerspanungsgruppe).FirstOrDefault(g => g is not null);

        var gesucht = new Teilmerkmale(kunde, [.. new[] { werkstoff, artikel?.LautZeichnung?.Werkstoff }.OfType<string>()], Gruppe([werkstoff]),
            artikel?.Vorlage ?? Verfahren(bezeichnung), e?.GewichtKg ?? artikel?.LautZeichnung?.GewichtKg, Aehnlichkeit.MasseAus(bezeichnung));
        var position = e?.Anfrageposition is { } id ? await db.Anfragepositionen.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct) : null;
        var inAnfrage = position is null ? [] : await db.Anfragepositionen.AsNoTracking().Where(p => p.AnfrageId == position.AnfrageId && p.Kalkulation != null)
            .GroupBy(p => p.Kalkulation!.Value).Select(g => new { g.Key, Position = g.Min(p => p.Position) }).ToDictionaryAsync(g => g.Key, g => g.Position, ct);
        var heute = Materialstamm.Heute();
        return Results.Ok(kandidaten.Select(k =>
            {
                var info = k.Artikel is { } a ? infos.GetValueOrDefault(a) : null;
                List<string> werkstoffe = [.. k.Werkstoffe.Append(info?.Werkstoff).Append(info?.LautZeichnung?.Werkstoff).OfType<string>().Distinct()];
                return (Teil: k, Wert: Aehnlichkeit.Vergleiche(gesucht, new(k.Kunde, werkstoffe, Gruppe(werkstoffe), info?.Vorlage ?? Verfahren(k.Bezeichnung), k.FertiggewichtKg ?? info?.LautZeichnung?.GewichtKg, Aehnlichkeit.MasseAus(k.Bezeichnung))));
            })
            .Where(x => x.Wert.Punkte >= Aehnlichkeit.Mindestpunkte)
            // Gleich ähnlich: erst dieselbe Anfrage, dann freigegebene, dann die jüngste.
            .OrderByDescending(x => x.Wert.Punkte).ThenByDescending(x => inAnfrage.ContainsKey(x.Teil.Nummer)).ThenByDescending(x => x.Teil.Status == Versionsstatus.Freigegeben).ThenByDescending(x => x.Teil.GeaendertAm).ThenByDescending(x => x.Teil.Nummer)
            .Take(Hoechstens)
            .Select(x => new Aehnlichteil(x.Teil.Id, x.Teil.Nummer, x.Teil.Versionsnummer, x.Teil.Status, x.Teil.Bezeichnung, x.Teil.Artikel, x.Teil.Zeichnungsnummer, x.Teil.Index, x.Teil.Kunde, x.Teil.Arbeitsgaenge, x.Teil.Losgroesse,
                x.Teil.Preiseinheit, x.Teil.Preis, x.Teil.GeaendertAm, Standregeln.Tage(Betriebsuhr.Tag(x.Teil.GeaendertAm), heute), x.Wert.Punkte, x.Wert.Gruende, inAnfrage.TryGetValue(x.Teil.Nummer, out var p) ? p : null)).ToList());
    }

    private static Task<List<Kandidat>> LadenAsync(IQueryable<KalkulationEintrag> abfrage, CancellationToken ct) =>
        abfrage.OrderByDescending(k => k.GeaendertAm).ThenByDescending(k => k.Nummer).Take(Kandidaten).Select(k => new Kandidat(k.Id, k.Nummer, k.Versionsnummer, k.Status, k.Bezeichnung, k.Artikel, k.Zeichnungsnummer, k.Zeichnungsindex, k.Kunde,
            k.FertiggewichtKg, k.Arbeitsgaenge.Count, k.Losgroesse, k.Preiseinheit, k.PreisJePreiseinheit, k.GeaendertAm, k.Materialpositionen.Where(m => m.Werkstoff != null).Select(m => m.Werkstoff!).ToList())).ToListAsync(ct);

    /// <summary>Verfahren eines Teils ohne Vorlage aus seiner Bezeichnung; „sonstig“ sagt nichts und zählt nicht.</summary>
    private static string? Verfahren(string? bezeichnung) => Verfahrensvorschlag.AusBezeichnung(bezeichnung) is { } v && v != Verfahrensvorschlag.Sonstig ? v : null;

    /// <summary>Mit <paramref name="anfrageposition"/> oder <paramref name="artikel"/> gehört das Material danach zu diesem Teil (<see cref="Materialanpassung"/>).</summary>
    private static async Task<IResult> Kopie(Guid id, Guid? anfrageposition, string? artikel, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await KalkulationEndpunkte.Laden(db, id, ct) is not { } k)
        {
            return KalkulationEndpunkte.NichtGefunden(id);
        }
        var (auftrag, abweichungen) = await TeilEndpunkte.AufHeuteAsync(k.ZuAuftrag(), null, db, dienste, ct);
        var position = anfrageposition is { } p ? await db.Anfragepositionen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == p, ct) : null;
        var info = (await Materialstamm.ArtikelAsync(dienste, [Materialstamm.Leer(position?.Artikel) ?? Materialstamm.Leer(artikel)], ct)).Values.FirstOrDefault();
        IReadOnlyList<string> pruefen = [];
        if ((position is not null || info is not null) && auftrag.Materialpositionen is { Count: > 0 } kopiert)
        {
            var ziel = await Teilwerkstoff.ZielAsync(position?.Werkstoff, info, kopiert.FirstOrDefault(m => m.Art == Materialart.Zuschnitt), dienste, ct);
            (var material, pruefen) = Materialanpassung.Anpassen(kopiert, ziel, Materialstamm.Leer(position?.Bezeichnung) ?? info?.Bezeichnung);
            // Rechnet das Gewicht nach und füllt offene Preise; fehlen noch Maße, bleiben sie leer.
            (auftrag, _) = await Materialstamm.ErgaenzenAsync(auftrag with { Materialpositionen = material }, null, sichern: false, dienste, ct, ohnePreisErlaubt: true);
            if (auftrag.Materialpositionen!.Where((m, i) => material[i] is { PreisEuro: null } && m.PreisEuro is not null).Select(m => m.Preisnachweis).FirstOrDefault() is { } nachweis)
            {
                pruefen = [.. pruefen.Select(t => t == Materialanpassung.PreisOffen ? $"Der Preis des Zuschnitts galt für die Maße des anderen Teils. Jetzt {nachweis}." : t)];
            }
            if (ziel is not null && kopiert.Select(m => m.Werkstoff).OfType<string>().ToList() is { Count: > 0 } alte && (ziel.Nummer is null || !alte.Contains(ziel.Nummer)))
            {
                abweichungen.Add($"Zeiten und Schnittwerte gelten für den Werkstoff {string.Join(", ", alte.Distinct())}, nicht für {ziel.Klartext}.");
            }
        }
        return Results.Ok(new Aehnlichkopie(k.Nummer, k.Versionsnummer, k.Bezeichnung, abweichungen, auftrag, pruefen));
    }
}
