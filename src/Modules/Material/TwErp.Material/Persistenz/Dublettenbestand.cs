using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using TwErp.Kernel.Data;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>
/// Hält Schlüssel und Paare der Dublettenprüfung aktuell: die Schlüssel beim Sichern jedes Artikels, die Paare für die Bestandsliste danach
/// in Blöcken (<see cref="NachziehenAsync"/>). Kein Artikel ändert sich dadurch.
/// </summary>
internal static class Dublettenbestand
{
    private const int Block = 200;

    /// <summary>Mehr Paare je Artikel helfen niemandem; die sicheren gehen vor.</summary>
    private const int PaareJeArtikel = 20;

    public static async Task SchluesselSetzenAsync(IEnumerable<EntityEntry<ArtikelEintrag>> eintraege, CancellationToken ct)
    {
        foreach (var e in eintraege.Where(e => e.State is EntityState.Added or EntityState.Modified).ToList())
        {
            var a = e.Entity;
            // Das Metergewicht der Profile steht in den Umrechnungen.
            if (e.State == EntityState.Modified && a.Form == nameof(Halbzeugform.Profil) && !e.Collection(x => x.Einheiten).IsLoaded)
            {
                await e.Collection(x => x.Einheiten).LoadAsync(ct);
            }
            var m = Dublettensuche.Merkmale(a);
            var abdruck = Artikeldubletten.Abdruck(m);
            if (a.Dublettenabdruck == abdruck && a.Dublettenregel == Artikeldubletten.Regelstand && !e.Property(x => x.Partner).IsModified)
            {
                continue;
            }
            (a.Dublettenabdruck, a.Dublettenregel, a.DublettenOffen) = (abdruck, Artikeldubletten.Regelstand, true);
            a.Dublettenschluessel = [.. Artikeldubletten.Speicherschluessel(m)];
        }
    }

    /// <summary>Artikel aus der Zeit vor den Schlüsseln (oder vor einer neuen Regel) nachziehen, im Mandanten des Kontexts.</summary>
    public static async Task<int> SchluesselNachziehenAsync(MaterialDbContext db, CancellationToken ct)
    {
        db.NurDublettenschluessel = true;
        var (anzahl, ab) = (0, Guid.Empty);
        while (true)
        {
            // Zwei Tabellen statt einer Verknüpfung: Umrechnungen und Indizes je Artikel sind wenige.
            var block = await db.Artikel.Include(a => a.Einheiten).AsSplitQuery().Where(a => a.Dublettenregel != Artikeldubletten.Regelstand && a.Id > ab).OrderBy(a => a.Id).Take(500).ToListAsync(ct);
            if (block.Count == 0)
            {
                return anzahl;
            }
            foreach (var a in block)
            {
                a.Dublettenregel = 0;
                db.Entry(a).Property(x => x.Dublettenregel).IsModified = true;
            }
            try
            {
                await db.SaveChangesAsync(ct);
                anzahl += block.Count;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Gerade geändert: Sein eigenes Sichern hat die Schlüssel geschrieben; den Rest noch einmal.
                db.ChangeTracker.Clear();
                continue;
            }
            ab = block[^1].Id;
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>Rechnet die Paare geänderter Artikel neu, höchstens <paramref name="hoechstens"/> Artikel; liefert, wie viele noch offen sind.</summary>
    public static async Task<int> NachziehenAsync(MaterialDbContext db, int hoechstens, CancellationToken ct)
    {
        var versuche = 0;
        for (var erledigt = 0; erledigt < hoechstens;)
        {
            int anzahl;
            try
            {
                anzahl = await BlockAsync(db, Math.Min(Block, hoechstens - erledigt), ct);
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
            {
                // Ein Artikel eines Paares wurde gerade gelöscht: denselben Block ohne ihn. Bleibt es dabei, rechnet der nächste Aufruf weiter.
                db.ChangeTracker.Clear();
                if (++versuche == 3)
                {
                    break;
                }
                continue;
            }
            if (anzahl == 0)
            {
                break;
            }
            erledigt += anzahl;
        }
        return await db.Artikel.CountAsync(a => a.DublettenOffen, ct);
    }

    private static async Task<int> BlockAsync(MaterialDbContext db, int groesse, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Rechnet gerade ein anderer Aufruf, tut dieser nichts.
        if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, "dublettenpaare", db.MandantFuerFilter)}, 0)) AS \"Value\"").SingleAsync(ct))
        {
            return 0;
        }
        var block = await db.Artikel.AsNoTracking().Include(a => a.Einheiten).Include(a => a.Indizes).AsSplitQuery().Where(a => a.DublettenOffen).OrderBy(a => a.Id).Take(groesse).ToListAsync(ct);
        if (block.Count == 0)
        {
            return 0;
        }
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct);
        Artikelmerkmale M(ArtikelEintrag a) => Dublettensuche.Merkmale(a, a.WerkstoffId is { } w ? werkstoffe.GetValueOrDefault(w) : null);
        var eigene = block.Select(a => (Artikel: a, Merkmale: M(a))).Select(x => (x.Artikel, x.Merkmale, Suche: Artikeldubletten.Suchschluessel(x.Merkmale))).ToList();
        var nachSchluessel = new Dictionary<string, List<(Guid Id, string Nummer, Artikelmerkmale Merkmale)>>(StringComparer.Ordinal);
        foreach (var k in await Dublettensuche.KandidatenAsync(db, eigene.SelectMany(e => e.Suche).ToHashSet(StringComparer.Ordinal), ct))
        {
            var eintrag = (k.Id, k.Nummer, M(k));
            foreach (var s in k.Dublettenschluessel)
            {
                (nachSchluessel.TryGetValue(s, out var liste) ? liste : nachSchluessel[s] = []).Add(eintrag);
            }
        }
        var paare = new Dictionary<(Guid, Guid), DublettenpaarEintrag>();
        foreach (var (a, m, suche) in eigene)
        {
            var treffer = suche.SelectMany(s => nachSchluessel.GetValueOrDefault(s) ?? []).DistinctBy(k => k.Id).Where(k => k.Id != a.Id)
                .Select(k => (k.Id, k.Nummer, Urteil: Artikeldubletten.Vergleiche(m, k.Merkmale))).Where(k => k.Urteil is not null)
                .OrderByDescending(k => k.Urteil!.Stufe).ThenBy(k => k.Nummer, StringComparer.Ordinal).Take(PaareJeArtikel);
            foreach (var (id, _, urteil) in treffer)
            {
                var (x, y) = Geordnet(a.Id, id);
                paare[(x, y)] = new() { MandantNummer = a.MandantNummer, ArtikelA = x, ArtikelB = y, Stufe = urteil!.Stufe, Grund = urteil.Grund };
            }
        }
        List<Guid> ids = [.. block.Select(a => a.Id)];
        await db.Dublettenpaare.Where(p => ids.Contains(p.ArtikelA) || ids.Contains(p.ArtikelB)).ExecuteDeleteAsync(ct);
        db.Dublettenpaare.AddRange(paare.Values);
        await db.SaveChangesAsync(ct);
        // Nur, wer noch so aussieht wie gerechnet: Eine Änderung dazwischen bleibt offen.
        List<string> stand = [.. block.Select(a => a.Id + a.Dublettenabdruck)];
        await db.Artikel.Where(a => ids.Contains(a.Id) && stand.Contains(a.Id.ToString() + a.Dublettenabdruck)).ExecuteUpdateAsync(s => s.SetProperty(a => a.DublettenOffen, false), ct);
        await transaktion.CommitAsync(ct);
        db.ChangeTracker.Clear();
        return block.Count;
    }

    /// <summary>Jedes Paar steht einmal, die kleinere Kennung zuerst.</summary>
    public static (Guid A, Guid B) Geordnet(Guid a, Guid b) => a.CompareTo(b) < 0 ? (a, b) : (b, a);

    public static DublettenentscheidEintrag Entscheid(ArtikelEintrag x, string abdruckX, ArtikelEintrag y, string abdruckY, string grund, string? wer)
    {
        var gedreht = Geordnet(x.Id, y.Id).A != x.Id;
        var (a, b) = gedreht ? (y, x) : (x, y);
        return new()
        {
            Id = Guid.CreateVersion7(),
            Paar = string.CompareOrdinal(x.Nummer, y.Nummer) < 0 ? $"{x.Nummer} / {y.Nummer}" : $"{y.Nummer} / {x.Nummer}",
            ArtikelA = a.Id,
            ArtikelB = b.Id,
            AbdruckA = gedreht ? abdruckY : abdruckX,
            AbdruckB = gedreht ? abdruckX : abdruckY,
            Grund = grund,
            EntschiedenVon = wer,
            EntschiedenAm = DateTimeOffset.UtcNow,
        };
    }
}

/// <summary>
/// Schreibt fehlende Schlüssel (nach der Migration oder einer neuen Regel), beim Update schon im Schritt <c>migrieren</c>, sonst beim Start, und rechnet offene Paare im Hintergrund, danach jede
/// Minute den Rest. Ohne Schlüssel fände die Prüfung alte Artikel nicht, deshalb stehen sie, bevor der Server Anfragen annimmt.
/// </summary>
internal sealed partial class Dublettenlauf(IServiceProvider dienste, DatenbankOptionen optionen, IConfiguration konfiguration, ILogger<Dublettenlauf> log) : BackgroundService, IMigrationsnacharbeit
{
    /// <summary>Paare im Hintergrund rechnen (Standard an; Tests rechnen sie beim Öffnen der Liste).</summary>
    public const string Schalter = "Material:Dublettenlauf";

    private static readonly TimeSpan Takt = TimeSpan.FromMinutes(1);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!optionen.IstKonfiguriert)
        {
            return;
        }
        await NacharbeitenAsync(cancellationToken);
        if (konfiguration.GetValue(Schalter, true))
        {
            await base.StartAsync(cancellationToken);
        }
    }

    public Task NacharbeitenAsync(CancellationToken ct = default) => VersuchenAsync(async () =>
    {
        var anzahl = await JeMandantAsync(dienste, a => a.Dublettenregel != Artikeldubletten.Regelstand, Dublettenbestand.SchluesselNachziehenAsync, ct);
        if (anzahl > 0)
        {
            Nachgezogen(log, anzahl);
        }
    });

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var takt = new PeriodicTimer(Takt);
        try
        {
            do
            {
                await VersuchenAsync(() => JeMandantAsync(dienste, a => a.DublettenOffen, (db, ct) => Dublettenbestand.NachziehenAsync(db, int.MaxValue, ct), stoppingToken));
            }
            while (await takt.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Der Server fährt herunter; der nächste Start macht weiter.
        }
    }

    internal static async Task<int> JeMandantAsync(IServiceProvider dienste, System.Linq.Expressions.Expression<Func<ArtikelEintrag, bool>> offen, Func<MaterialDbContext, CancellationToken, Task<int>> tun, CancellationToken ct)
    {
        List<string> mandanten;
        await using (var scope = dienste.CreateAsyncScope())
        {
            mandanten = await scope.ServiceProvider.GetRequiredService<MaterialDbContext>().Artikel.IgnoreQueryFilters().Where(offen).Select(a => a.MandantNummer).Distinct().ToListAsync(ct);
        }
        var summe = 0;
        foreach (var mandant in mandanten)
        {
            await using var scope = Systemkontext.Beginnen(dienste, mandant, "Dublettenprüfung");
            scope.ServiceProvider.GetRequiredService<Protokollschalter>().Aus = true;
            summe += await tun(scope.ServiceProvider.GetRequiredService<MaterialDbContext>(), ct);
        }
        return summe;
    }

    private async Task VersuchenAsync(Func<Task> tun)
    {
        try
        {
            await tun();
        }
        catch (Exception e) when (e is NpgsqlException or DbUpdateException or InvalidOperationException)
        {
            Fehlgeschlagen(log, e.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Material: Schlüssel der Dublettenprüfung für {Anzahl} Artikel geschrieben.")]
    private static partial void Nachgezogen(ILogger log, int anzahl);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Material: Dublettenprüfung nicht nachgezogen ({Fehler}); der nächste Lauf versucht es wieder.")]
    private static partial void Fehlgeschlagen(ILogger log, string fehler);
}
