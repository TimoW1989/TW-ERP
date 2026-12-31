using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Material.Contracts;
using TwErp.Vorgang.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>
/// Bringt Fertigungslos und Reststücke im Modul Material auf den Stand des Auftrags. Der Auftrag führt; Material bekommt immer den ganzen Stand und kommt so auch nach einem Abbruch dazwischen auf dasselbe Ergebnis.
/// </summary>
internal sealed partial class Losabgleich(FertigungDbContext db, Sperrabgleich sperren, IServiceProvider dienste, ILogger<Losabgleich> log)
{
    public const int HindernisMaxLaenge = 1000;

    /// <summary>Beleg, unter dem Material die Chargen führt.</summary>
    public static string Fuehrung(string nummer) => $"Fertigungsauftrag {nummer}";

    /// <summary>Nach dem Buchen: Klappt es nicht, steht die Buchung trotzdem, und der Hintergrundlauf holt es nach.</summary>
    /// <param name="nachgeholt">Der Lauf versucht es noch einmal: Scheitert auch das, muss es jemand erfahren.</param>
    public async Task VersuchenAsync(Guid auftrag, bool nachgeholt = false)
    {
        try
        {
            await AbgleichenAsync(auftrag, CancellationToken.None);
        }
#pragma warning disable CA1031 // Die Buchung ist gesichert; ein Fehler hier darf sie nicht als gescheitert melden.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            db.ChangeTracker.Clear();
            Gescheitert(log, ex, auftrag);
            if (nachgeholt)
            {
                await MerkenAsync(auftrag, null, "Der Abgleich mit dem Material ist gescheitert und wird weiter versucht. Bleibt das so, bitte der Administration melden; sie findet die Ursache im Protokoll des Servers.");
            }
        }
    }

    /// <summary>Halte, Los und Reste, dann die Aufträge, in denen das Los schon steckt. Erst wenn alles durch ist, gilt der Abgleich als erledigt; hat inzwischen jemand gebucht, bleibt er offen.</summary>
    public async Task AbgleichenAsync(Guid auftrag, CancellationToken ct)
    {
        if (!await db.Fertigungsauftraege.AsNoTracking().AnyAsync(a => a.Id == auftrag && a.AbgleichOffen, ct))
        {
            return;
        }
        await sperren.NachlesenAsync(auftrag, ct);
        db.ChangeTracker.Clear();
        int stand;
        string? los;
        IReadOnlyList<string> hindernisse = [];
        // Hält den Auftrag gesperrt, bis Material fertig ist: So überholt kein älterer Stand einen neueren.
        await using (var transaktion = await db.Database.BeginTransactionAsync(ct))
        {
            if (await db.SperrenAsync(auftrag, ct) is not { AbgleichOffen: true } a)
            {
                return;
            }
            var vorgabe = Vorgabe(a);
            if (dienste.GetService<IChargen>() is { } chargen)
            {
                hindernisse = await chargen.AbgleichenAsync(vorgabe, ct);
            }
            (stand, los) = (a.Version, a.Fertigungslos);
        }
        db.ChangeTracker.Clear();
        if (los is not null)
        {
            await sperren.FolgeauftraegeAsync(auftrag, los, ct);
        }
        await MerkenAsync(auftrag, stand, hindernisse.Count == 0 ? null : Fertigungsdienst.Kurz(string.Join(" ", hindernisse), HindernisMaxLaenge));
    }

    /// <summary>Ohne Hindernis ist der Abgleich erledigt, sonst bleibt er offen. Wer ihn zu klären hat, bekommt eine Aufgabe; die Version des Auftrags bleibt, damit niemand am Gerät neu laden muss.</summary>
    /// <param name="stand">Abgeglichene Version; hat inzwischen jemand gebucht, gilt dieses Ergebnis nicht. null = gescheitert.</param>
    private async Task MerkenAsync(Guid auftrag, int? stand, string? hindernis)
    {
        var abfrage = db.Fertigungsauftraege.Where(a => a.Id == auftrag && a.AbgleichOffen && (stand == null || a.Version == stand));
        var vorher = await abfrage.AsNoTracking().Select(a => new { a.MandantNummer, a.Nummer, a.Abgleichhindernis }).FirstOrDefaultAsync(CancellationToken.None);
        if (await abfrage.ExecuteUpdateAsync(s => s.SetProperty(a => a.AbgleichOffen, hindernis != null).SetProperty(a => a.Abgleichhindernis, hindernis), CancellationToken.None) == 0 || vorher is null || vorher.Abgleichhindernis == hindernis)
        {
            return;
        }
        if (hindernis is not null)
        {
            Hindernis(log, vorher.Nummer, hindernis);
        }
        dienste.GetService<IAufgabenanstoss>()?.Anstossen(vorher.MandantNummer, Abgleichaufgabe.Definition.Kennung, [vorher.Nummer]);
    }

    internal static Losvorgabe Vorgabe(FertigungsauftragEintrag a)
    {
        var gebucht = a.Gebucht;
        var los = a is { Fertigungslos: { } nummer, Artikel: { } artikel }
            ? new Fertigungslos(nummer, artikel, a.ArtikelIndex, a.Letzter?.Gut ?? 0, "STK", null,
                [.. a.Chargen.Select(c => new Loseinsatz(c, a.NettoKg(c), gebucht.LastOrDefault(e => e.Charge == c && e.Grund is not null)?.Grund))]) : null;
        return new(Fuehrung(a.Nummer), los, [.. gebucht.Where(e => e.Restcharge is not null).Select(e => new Reststueck(e.Restcharge!, e.Charge!, e.Menge, e.Einheit, e.LaengeMm, e.BreiteMm, e.DickeMm))]);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Chargen zum Fertigungsauftrag {Auftrag} sind noch nicht abgeglichen; der nächste Lauf holt es nach.")]
    private static partial void Gescheitert(ILogger logger, Exception ex, Guid auftrag);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Fertigungsauftrag {Auftrag}: {Hindernis}")]
    private static partial void Hindernis(ILogger logger, string auftrag, string hindernis);
}

/// <summary>Holt nach, was beim Buchen nicht bis ins Modul Material kam, etwa weil der Server dazwischen neu startete.</summary>
internal sealed partial class Losabgleichlauf(IServiceProvider dienste, DatenbankOptionen optionen, IConfiguration konfiguration, ILogger<Losabgleichlauf> log) : BackgroundService
{
    /// <summary>Standard an; Tests rufen den Lauf selbst auf.</summary>
    public const string Schalter = "Fertigung:Losabgleich";

    private static readonly TimeSpan Takt = TimeSpan.FromMinutes(2);

    public override Task StartAsync(CancellationToken cancellationToken) => optionen.IstKonfiguriert && konfiguration.GetValue(Schalter, true) ? base.StartAsync(cancellationToken) : Task.CompletedTask;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var takt = new PeriodicTimer(Takt);
        try
        {
            while (await takt.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await NachholenAsync(stoppingToken);
                }
#pragma warning disable CA1031 // Ein Fehler, etwa ohne Datenbank, darf den Lauf nicht beenden.
                catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    Gescheitert(log, ex);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Der Server fährt herunter; der nächste Start macht weiter.
        }
    }

    public async Task<int> NachholenAsync(CancellationToken ct)
    {
        List<(string Mandant, Guid Id)> offen;
        await using (var scope = dienste.CreateAsyncScope())
        {
            offen = [.. (await scope.ServiceProvider.GetRequiredService<FertigungDbContext>().Fertigungsauftraege.IgnoreQueryFilters().AsNoTracking().Where(a => a.AbgleichOffen).OrderBy(a => a.Nummer)
                .Select(a => new { a.MandantNummer, a.Id }).ToListAsync(ct)).Select(a => (a.MandantNummer, a.Id))];
        }
        foreach (var gruppe in offen.GroupBy(a => a.Mandant))
        {
            await using var scope = Systemkontext.Beginnen(dienste, gruppe.Key, "Chargenabgleich");
            foreach (var (_, id) in gruppe)
            {
                await scope.ServiceProvider.GetRequiredService<Losabgleich>().VersuchenAsync(id, nachgeholt: true);
            }
        }
        return offen.Count;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Chargenabgleich der Fertigung nicht möglich; der nächste Lauf versucht es wieder.")]
    private static partial void Gescheitert(ILogger logger, Exception ex);
}
