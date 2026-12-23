using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Persistenz.Anfragen;
using TwErp.Kalkulation.Persistenz.Fremdleistungen;
using TwErp.Kernel.Data;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Tabelle <c>kalkulation.partnerzuordnung</c>: Partnernummer zu einem Namen im Beleg, dem Kunden oder dem Lieferanten eines Fremdarbeitsgangs. Sie steht
/// neben der Kalkulation statt in ihr, damit eine freigegebene Version beim Zuordnen unberührt bleibt. Eine Zeile gilt für alle Versionen mit genau
/// diesem Namen; trägt eine Version einen anderen, gilt sie dort nicht. Die Anfrage hat ihre eigene Spalte, hier steht nur, welcher Lauf sie gefüllt hat.
/// </summary>
[Protokolliert("Belegpartner", Schluessel = nameof(Kennung))]
internal sealed class PartnerzuordnungEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary><see cref="Partnerbezug.Kalkulation"/>, <see cref="Partnerbezug.Anfrage"/> oder <see cref="Partnerbezug.Fremdarbeitsgang"/>.</summary>
    [NichtProtokolliert]
    public string Art { get; set; } = "";

    [NichtProtokolliert]
    public int Nummer { get; set; }

    public string Kennung => string.Create(CultureInfo.InvariantCulture, $"{Art} {Nummer}");

    /// <summary>Name im Beleg, für den die Zuordnung gilt.</summary>
    [AuchBeimAnlegen]
    public string Name { get; set; } = "";

    [AuchBeimAnlegen]
    public string Partner { get; set; } = "";

    /// <summary>Lauf der Zuordnungsliste; null = bei der Erfassung gewählt.</summary>
    [NichtProtokolliert]
    public Guid? Lauf { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }
}

/// <summary>Partner im Kopf einer Kalkulation: Nummer wählen; null = aus Anfrage oder Artikel übernehmen, leer = nur der Name.</summary>
public sealed record Kundenzuordnung(string? Partner);

/// <summary>Partnernummer zu Kalkulationen; Versionen mit anderem Kunden haben keine.</summary>
public sealed record Kalkulationskunde(int Nummer, string? Kunde, string? Partner);

/// <summary>Kunden der Kalkulationen und Anfragen, Lieferanten der Fremdarbeitsgänge und Fremdleistungspreise für Löschschutz und Zuordnungsliste des Moduls Partner.</summary>
internal sealed class Partnerbezug(KalkulationDbContext db) : IPartnerbezug
{
    public const string Kalkulation = "Kalkulation";
    public const string Anfrage = "Anfrage";
    public const string Fremdarbeitsgang = "Fremdarbeitsgang";
    private const string Fremdleistungspreis = "Fremdleistungspreis";
    private const int Portion = 500;

    public string Modul => KalkulationModule.Kennung;

    private IQueryable<PartnerzuordnungEintrag> Zuordnungen => db.Set<PartnerzuordnungEintrag>();

    /// <summary>Versionen, deren Kunde nur als Name dasteht.</summary>
    private IQueryable<KalkulationEintrag> Offene => db.Kalkulationen.AsNoTracking()
        .Where(k => k.Kunde != null && !Zuordnungen.Any(z => z.Art == Kalkulation && z.Nummer == k.Nummer && z.Name == k.Kunde));

    private IQueryable<Fremdvergabe> Fremdvergaben => db.Kalkulationen.AsNoTracking()
        .SelectMany(k => k.Arbeitsgaenge, (k, a) => new Fremdvergabe { Nummer = k.Nummer, Lieferant = a.FremdLieferant, Partner = a.FremdLieferantennummer });

    /// <summary>Fremdarbeitsgänge, deren Lieferant nur als Name dasteht.</summary>
    private IQueryable<Fremdvergabe> OffeneFremdvergaben => Fremdvergaben
        .Where(f => f.Lieferant != null && f.Partner == null && !Zuordnungen.Any(z => z.Art == Fremdarbeitsgang && z.Nummer == f.Nummer && z.Name == f.Lieferant));

    private IQueryable<FremdleistungspreisEintrag> OffenePreise => db.Fremdleistungspreise.Where(p => p.Lieferant != null && p.Lieferantennummer == null);

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default)
    {
        var kalkulationen = await Zuordnungen.AsNoTracking().Where(z => z.Art == Kalkulation && partnernummern.Contains(z.Partner) && db.Kalkulationen.Any(k => k.Nummer == z.Nummer && k.Kunde == z.Name))
            .GroupBy(z => z.Partner).Select(g => new { g.Key, Anzahl = g.Select(z => z.Nummer).Distinct().Count() }).ToListAsync(ct);
        var anfragen = await db.Anfragen.AsNoTracking().Where(a => a.Partner != null && partnernummern.Contains(a.Partner)).GroupBy(a => a.Partner!).Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct);
        // Ein Lieferant kann an derselben Kalkulation mehrfach stehen: gewählt oder zugeordnet, an mehreren Arbeitsgängen.
        var gewaehlt = await Fremdvergaben.Where(f => f.Partner != null && partnernummern.Contains(f.Partner)).Select(f => new { Partner = f.Partner!, f.Nummer }).Distinct().ToListAsync(ct);
        var zugeordnet = await Zuordnungen.AsNoTracking().Where(z => z.Art == Fremdarbeitsgang && partnernummern.Contains(z.Partner) && Fremdvergaben.Any(f => f.Nummer == z.Nummer && f.Lieferant == z.Name && f.Partner == null))
            .Select(z => new { z.Partner, z.Nummer }).ToListAsync(ct);
        var preise = await db.Fremdleistungspreise.AsNoTracking().Where(p => p.Lieferantennummer != null && partnernummern.Contains(p.Lieferantennummer)).GroupBy(p => p.Lieferantennummer!)
            .Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct);
        return Partnerzuordnungen.Verwendung([.. kalkulationen.Select(k => (k.Key, k.Anzahl, "Kalkulation", "Kalkulationen")), .. anfragen.Select(a => (a.Key, a.Anzahl, "Anfrage", "Anfragen")),
            .. gewaehlt.Union(zugeordnet).GroupBy(f => f.Partner, StringComparer.Ordinal).Select(g => (g.Key, g.Count(), "Kalkulation mit Fremdarbeitsgang", "Kalkulationen mit Fremdarbeitsgang")),
            .. preise.Select(p => (p.Key, p.Anzahl, "Fremdleistungspreis", "Fremdleistungspreise"))]);
    }

    public async Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default)
    {
        var kalkulationen = await Offene.Select(k => new { k.Kunde, k.Nummer }).Distinct().ToListAsync(ct);
        var anfragen = await db.Anfragen.AsNoTracking().Where(a => a.Partner == null).Select(a => new { a.Kunde, a.Nummer }).ToListAsync(ct);
        var fremd = await OffeneFremdvergaben.Select(f => new { f.Lieferant, f.Nummer }).Distinct().ToListAsync(ct);
        var preise = await OffenePreise.AsNoTracking().Join(db.Fremdleistungsarten, p => p.Art, a => a.Kennung, (p, a) => new { p.Lieferant, a.Bezeichnung }).ToListAsync(ct);
        return
        [
            .. Partnerzuordnungen.Freitexte(kalkulationen.Select(k => (k.Kunde!, AnfrageAntworten.Nr(k.Nummer))), Kalkulation),
            .. Partnerzuordnungen.Freitexte(anfragen.Select(a => (a.Kunde, AnfrageAntworten.Nr(a.Nummer))), Anfrage),
            .. Partnerzuordnungen.Freitexte(fremd.Select(f => (f.Lieferant!, AnfrageAntworten.Nr(f.Nummer))), Fremdarbeitsgang, Partnerbezugsart.Lieferant),
            .. Partnerzuordnungen.Freitexte(preise.Select(p => (p.Lieferant!, p.Bezeichnung)), Fremdleistungspreis, Partnerbezugsart.Lieferant),
        ];
    }

    /// <summary>Weder Kunde noch Lieferant ist hier ein Schlüssel: kein Konflikt möglich.</summary>
    public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

    public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => WiederholtAsync(async () =>
    {
        var ziele = zuordnungen.Where(z => z.Bezug == Partnerbezugsart.Kunde).ToDictionary(z => z.Text, StringComparer.Ordinal);
        var lieferanten = zuordnungen.Where(z => z.Bezug == Partnerbezugsart.Lieferant).ToDictionary(z => z.Text, StringComparer.Ordinal);
        List<string> texte = [.. ziele.Keys];
        List<string> lieferantentexte = [.. lieferanten.Keys];
        var jetzt = DateTimeOffset.UtcNow;
        var kalkulationen = await Offene.Where(k => texte.Contains(k.Kunde!)).Select(k => new { k.Kunde, k.Nummer }).Distinct().ToListAsync(ct);
        var anfragen = await db.Anfragen.Where(a => a.Partner == null && texte.Contains(a.Kunde)).ToListAsync(ct);
        List<int> nummern = [.. anfragen.Select(a => a.Nummer)];
        // Reste früherer Läufe, deren Zuordnung jemand in der Anfrage geändert hat.
        db.RemoveRange(await Zuordnungen.Where(z => z.Art == Anfrage && nummern.Contains(z.Nummer)).ToListAsync(ct));
        foreach (var a in anfragen)
        {
            var z = ziele[a.Kunde];
            a.Partner = z.Partner;
            a.Version++;
            db.Add(Neu(Anfrage, a.Nummer, a.Kunde, z.Partner, z.Lauf, jetzt));
        }
        var preise = await OffenePreise.Where(p => lieferantentexte.Contains(p.Lieferant!)).ToListAsync(ct);
        foreach (var p in preise)
        {
            (p.Lieferantennummer, p.LieferantLauf) = (lieferanten[p.Lieferant!].Partner, lieferanten[p.Lieferant!].Lauf);
            p.Version++;
        }
        var fremd = await OffeneFremdvergaben.Where(f => lieferantentexte.Contains(f.Lieferant!)).Select(f => new { f.Lieferant, f.Nummer }).Distinct().ToListAsync(ct);
        await db.SaveChangesAsync(ct);
        // In Portionen, damit der Änderungsverfolger klein bleibt.
        var neue = kalkulationen.Select(k => (Art: Kalkulation, k.Nummer, Name: k.Kunde!, Ziel: ziele[k.Kunde!])).Concat(fremd.Select(f => (Art: Fremdarbeitsgang, f.Nummer, Name: f.Lieferant!, Ziel: lieferanten[f.Lieferant!])));
        foreach (var portion in neue.Chunk(Portion))
        {
            db.ChangeTracker.Clear();
            db.AddRange(portion.Select(n => Neu(n.Art, n.Nummer, n.Name, n.Ziel.Partner, n.Ziel.Lauf, jetzt)));
            await db.SaveChangesAsync(ct);
        }
        return kalkulationen.Count + anfragen.Count + preise.Count + fremd.Count;
    });

    public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => WiederholtAsync(async () =>
    {
        var zeilen = await Zuordnungen.AsNoTracking().Where(z => z.Lauf == lauf).ToListAsync(ct);
        var jeAnfrage = zeilen.Where(z => z.Art == Anfrage).ToDictionary(z => z.Nummer);
        List<int> nummern = [.. jeAnfrage.Keys];
        var anfragen = (await db.Anfragen.Where(a => nummern.Contains(a.Nummer)).ToListAsync(ct)).Where(a => a.Partner == jeAnfrage[a.Nummer].Partner).ToList();
        foreach (var a in anfragen)
        {
            a.Partner = null;
            a.Version++;
        }
        var preise = await db.Fremdleistungspreise.Where(p => p.LieferantLauf == lauf).ToListAsync(ct);
        foreach (var p in preise)
        {
            (p.Lieferantennummer, p.LieferantLauf) = (null, null);
            p.Version++;
        }
        await db.SaveChangesAsync(ct);
        foreach (var portion in zeilen.Chunk(Portion))
        {
            db.ChangeTracker.Clear();
            db.RemoveRange(portion);
            await db.SaveChangesAsync(ct);
        }
        return zeilen.Count(z => z.Art != Anfrage) + anfragen.Count + preise.Count;
    });

    public static PartnerzuordnungEintrag Neu(string art, int nummer, string name, string partner, Guid? lauf, DateTimeOffset jetzt) =>
        new() { Id = Guid.CreateVersion7(), Art = art, Nummer = nummer, Name = name, Partner = partner, Lauf = lauf, ErstelltAm = jetzt };

    /// <summary>Hat jemand eine der Anfragen oder einen der Preise gerade gesichert: mit dem neuen Stand noch einmal.</summary>
    private async Task<int> WiederholtAsync(Func<Task<int>> aendern)
    {
        for (var versuch = 1; ; versuch++)
        {
            db.ChangeTracker.Clear();
            await using var transaktion = await db.Database.BeginTransactionAsync();
            try
            {
                var anzahl = await aendern();
                await transaktion.CommitAsync();
                return anzahl;
            }
            catch (DbUpdateException) when (versuch < 3)
            {
                await transaktion.RollbackAsync();
                await Task.Delay(20 * versuch);
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }
    }
}

/// <summary>Lieferant an einem Fremdarbeitsgang.</summary>
internal sealed class Fremdvergabe
{
    public int Nummer { get; init; }

    public string? Lieferant { get; init; }

    public string? Partner { get; init; }
}

/// <summary>Zurücksetzen des Demomandanten: Die Nummern beginnen von vorn, alte Zuordnungen träfen sonst neue Kalkulationen.</summary>
internal sealed class PartnerzuordnungDemodaten(KalkulationDbContext db) : IDemodaten
{
    public Task AnlegenAsync(string mandant, CancellationToken ct = default) => Task.CompletedTask;

    public Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default) =>
        db.Set<PartnerzuordnungEintrag>().IgnoreQueryFilters().Where(z => z.MandantNummer == mandant).ExecuteDeleteAsync(ct);
}

/// <summary>Kunde einer Kalkulation unter <c>/api/kalkulation/partnerbezug</c> und das Modell der Zuordnung.</summary>
internal static class PartnerbezugEndpunkte
{
    private const int Hoechstens = 200;

    public static void KonfigurierePartnerbezug(this ModelBuilder modelBuilder) => modelBuilder.Entity<PartnerzuordnungEintrag>(z =>
    {
        z.ToTable("partnerzuordnung");
        z.HasKey(x => x.Id);
        z.HasIndex(x => new { x.MandantNummer, x.Art, x.Nummer, x.Name }).IsUnique();
        z.HasIndex(x => new { x.MandantNummer, x.Partner });
        z.HasIndex(x => x.Lauf).HasFilter("lauf IS NOT NULL");
        z.Property(x => x.Art).HasMaxLength(20).IsRequired();
        z.Property(x => x.Name).HasMaxLength(FremdleistungspreisEintrag.LieferantMaxLaenge).IsRequired();
        z.Property(x => x.Partner).HasMaxLength(Partnerangabe.NummerMaxLaenge).IsRequired();
    });

    public static void MapPartnerbezug(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/partnerbezug").ErfordertDatenbankUndMandant();
        g.MapGet("", Lesen).Berechtigung(KalkulationBerechtigungen.Sehen);
        g.MapPut("/{nummer:int}", Setzen).Berechtigung(KalkulationBerechtigungen.Aendern);
    }

    /// <summary>Kunde und Partnernummer der neuesten Version je genannter Kalkulation.</summary>
    private static async Task<IResult> Lesen(int[] nummern, KalkulationDbContext db, CancellationToken ct)
    {
        List<int> gesucht = [.. nummern.Distinct().Take(Hoechstens)];
        var kunden = await db.Kalkulationen.AsNoTracking().Where(k => gesucht.Contains(k.Nummer)).GroupBy(k => k.Nummer)
            .Select(v => v.OrderByDescending(k => k.Versionsnummer).Select(k => new { k.Nummer, k.Kunde }).First()).ToListAsync(ct);
        var zuordnungen = await db.Set<PartnerzuordnungEintrag>().AsNoTracking().Where(z => z.Art == Partnerbezug.Kalkulation && gesucht.Contains(z.Nummer)).ToListAsync(ct);
        return Results.Ok(kunden.OrderBy(k => k.Nummer).Select(k => new Kalkulationskunde(k.Nummer, k.Kunde, zuordnungen.Find(z => z.Nummer == k.Nummer && z.Name == k.Kunde)?.Partner)));
    }

    /// <summary>
    /// Nach dem Sichern: Partner der neuesten Version. Ohne Angabe gilt der Partner der Anfrage, sonst der des Artikels, sofern der Kunde dort genauso
    /// heißt; eine vorhandene Zuordnung bleibt dann stehen.
    /// </summary>
    private static async Task<IResult> Setzen(int nummer, Kundenzuordnung e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var k = await db.Kalkulationen.AsNoTracking().Where(x => x.Nummer == nummer).OrderByDescending(x => x.Versionsnummer).Select(x => new { x.Kunde, x.Artikel }).FirstOrDefaultAsync(ct);
        if (k is null)
        {
            return AnfrageAntworten.NichtGefunden($"Kalkulation {nummer}");
        }
        var bisher = await db.Set<PartnerzuordnungEintrag>().FirstOrDefaultAsync(z => z.Art == Partnerbezug.Kalkulation && z.Nummer == nummer && z.Name == k.Kunde, ct);
        if (k.Kunde is null || (e.Partner is null && bisher is not null))
        {
            return Results.Ok(new Kalkulationskunde(nummer, k.Kunde, bisher?.Partner));
        }
        var partner = e.Partner?.Trim();
        partner ??= await db.Anfragepositionen.AsNoTracking().Where(p => p.Kalkulation == nummer).Join(db.Anfragen, p => p.AnfrageId, a => a.Id, (p, a) => a).Where(a => a.Kunde == k.Kunde && a.Partner != null)
                .Select(a => a.Partner).FirstOrDefaultAsync(ct)
            ?? (k.Artikel is { } artikel && (await Materialstamm.ArtikelAsync(dienste, [artikel], ct)).GetValueOrDefault(artikel) is { } info && info.Kunde == k.Kunde ? info.Partner : null);
        if (partner is { Length: > 0 } && partner != bisher?.Partner)
        {
            var satz = dienste.GetService<IPartnerverzeichnis>() is { } verzeichnis ? await verzeichnis.LesenAsync(partner, Partnerbezugsart.Kunde, ct) : null;
            if (satz is null or { Gesperrt: true })
            {
                return e.Partner is null
                    ? Results.Ok(new Kalkulationskunde(nummer, k.Kunde, null))
                    : AnfrageAntworten.Ungueltig("kunde", satz is null ? $"Den Partner {partner} gibt es nicht mit der Rolle Kunde." : $"Partner {satz.Nummer} {satz.Name} ist gesperrt und nicht neu wählbar.", "Kalkulation");
            }
            partner = satz.Nummer;
            if (bisher is null)
            {
                db.Add(Partnerbezug.Neu(Partnerbezug.Kalkulation, nummer, k.Kunde, partner, null, DateTimeOffset.UtcNow));
            }
            else
            {
                (bisher.Partner, bisher.Lauf) = (partner, null);
            }
        }
        else if (partner is { Length: 0 } && bisher is not null)
        {
            db.Remove(bisher);
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return AnfrageAntworten.Konflikt($"Kunde der Kalkulation {nummer}");
        }
        return Results.Ok(new Kalkulationskunde(nummer, k.Kunde, partner is { Length: > 0 } ? partner : null));
    }
}
