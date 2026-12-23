using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

namespace TwErp.Dms.Persistenz;

/// <summary>
/// Der Eingang als Objekt: Der Aufrufer nennt die Kennung des Platzes, gespeichert wird <c>&lt;Benutzer&gt;/&lt;Kennung&gt;</c>. Damit sieht, liest
/// und übernimmt jeder nur, was er selbst hochgeladen hat; ein fremder Platz ist nicht zu finden.
/// </summary>
internal sealed class Eingangsobjekt(IAktuellerBenutzer benutzer) : IDokumentobjekt
{
    public string Modul => IDokumenteingang.Modul;

    public string Objektart => IDokumenteingang.Objektart;

    public Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default)
    {
        var teile = schluessel.Split('/');
        return Task.FromResult(benutzer.Id is { } ich && Guid.TryParseExact(teile[^1], "D", out var platz) && (teile.Length == 1 || (teile.Length == 2 && teile[0] == ich.ToString()))
            ? new Dokumentobjektinfo($"{ich}/{platz}", "Eingang", DarfSehen: true, DarfAblegen: true)
            : null);
    }
}

/// <summary>Übernimmt Dateien aus dem Eingang an ihr Objekt und räumt auf, was niemand übernommen hat.</summary>
internal sealed partial class Dokumenteingang(DmsDbContext db, Dokumentablage ablage, Dokumentzugriff zugriff, IZeichnungsauslesung auslesung, Verbindungsvorrat vorrat, TimeProvider zeit, ILogger<Dokumenteingang> log) : IDokumenteingang
{
    /// <summary>Das Lernen darf die Übernahme nicht aufhalten; meist ist die Lesung noch im Speicher und es dauert Millisekunden.</summary>
    private static readonly TimeSpan Lernfrist = TimeSpan.FromSeconds(3);

    public async Task<Ablageergebnis> UebernehmenAsync(Guid eingang, Objektbezug ziel, string? kunde = null, IReadOnlyDictionary<Zeichnungsfeld, string>? bestaetigt = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ziel);
        Ablageergebnis ergebnis;
        // Die Rechte am Ziel fragt die Transaktion bei dessen Modul nach, über eine zweite Verbindung.
        using (await vorrat.BelegenAsync(ct))
        {
            ergebnis = await UmlegenAsync(eingang, ziel, ct);
        }
        if (ergebnis.Dokument is { } dokument && !string.IsNullOrWhiteSpace(kunde) && bestaetigt is { Count: > 0 })
        {
            using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct);
            frist.CancelAfter(Lernfrist);
            try
            {
                await auslesung.BestaetigtAsync(new(dokument.Id, dokument.Versionen[0].Nummer), kunde, bestaetigt, frist.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or DbUpdateException or NpgsqlException && !ct.IsCancellationRequested)
            {
                NichtGelernt(log, e);
            }
        }
        return ergebnis;
    }

    private async Task<Ablageergebnis> UmlegenAsync(Guid eingang, Objektbezug ziel, CancellationToken ct)
    {
        if (await zugriff.FindeAsync(IDokumenteingang.Bezug(eingang), ct) is not { Bezug: var platz } || ziel.Modul == platz.Modul)
        {
            return Dokumentablage.NichtGefunden();
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await ablage.SperreObjektAsync(platz, ct);
        if ((await ablage.LadenAsync(platz, ct)).SingleOrDefault() is not { } dokument || dokument.Versionen.MaxBy(v => v.Nummer) is not { } version)
        {
            return new(Ablagebefund.NichtGefunden, null, Meldung: "Die Datei liegt nicht mehr im Eingang. Bitte am Artikel ablegen.");
        }
        var ergebnis = await ablage.EintragenAsync(new(ziel, version.Dateiname), version.Dateiname, version.Inhaltstyp, new(version.DateiId, version.Sha256, version.Groesse), ct);
        if (ergebnis.Dokument is null)
        {
            return ergebnis;
        }
        await db.Dokumente.Where(d => d.Id == dokument.Id).ExecuteDeleteAsync(ct);
        await transaktion.CommitAsync(ct);
        return ergebnis;
    }

    /// <summary>Der Benutzer verwirft die Datei, bevor sie irgendwo hängt. Wiederholen schadet nicht.</summary>
    public async Task VerwerfenAsync(Guid eingang, CancellationToken ct)
    {
        if (await zugriff.FindeAsync(IDokumenteingang.Bezug(eingang), ct) is not { Bezug: var platz })
        {
            return;
        }
        var dateien = await db.Dokumente.AmObjekt(platz).SelectMany(d => d.Versionen).Select(v => v.DateiId).ToListAsync(ct);
        await db.Dokumente.AmObjekt(platz).ExecuteDeleteAsync(ct);
        await VerwaisteAsync(dateien, ct);
    }

    /// <summary>Löscht im Mandanten des Aufrufers alles, was länger als erlaubt im Eingang liegt, samt Inhalten, auf die niemand mehr zeigt.</summary>
    public async Task<int> AufraeumenAsync(TimeSpan alter, CancellationToken ct)
    {
        var grenze = zeit.GetUtcNow() - alter;
        var anzahl = await db.Dokumente.Where(d => d.Modul == IDokumenteingang.Modul && d.Objektart == IDokumenteingang.Objektart && d.ErstelltAm < grenze).ExecuteDeleteAsync(ct);
        // Auch Reste eines abgebrochenen Verwerfens; frische Dateien nicht, sie können gerade eingetragen werden.
        await VerwaisteAsync(await db.Dateien.Where(d => d.ErstelltAm < grenze && !db.Set<DokumentversionEintrag>().Any(v => v.DateiId == d.Id)).Select(d => d.Id).ToListAsync(ct), ct);
        return anzahl;
    }

    private async Task VerwaisteAsync(IReadOnlyList<Guid> dateien, CancellationToken ct)
    {
        foreach (var id in dateien.Distinct())
        {
            await using var transaktion = await db.Database.BeginTransactionAsync(ct);
            if (await db.Dateien.Where(d => d.Id == id).Select(d => d.Sha256).FirstOrDefaultAsync(ct) is { } sha256)
            {
                await ablage.SperreDateiAsync(sha256, ct);
                await db.Dateien.Where(d => d.Id == id && !db.Set<DokumentversionEintrag>().Any(v => v.DateiId == d.Id)).ExecuteDeleteAsync(ct);
            }
            await transaktion.CommitAsync(ct);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Lage des Schriftfelds nicht gemerkt.")]
    private static partial void NichtGelernt(ILogger log, Exception fehler);
}

/// <summary>Räumt stündlich den Eingang aller Mandanten auf.</summary>
internal sealed partial class Eingangsputz(IServiceProvider dienste, DatenbankOptionen datenbank, DmsOptionen optionen, ILogger<Eingangsputz> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!datenbank.IstKonfiguriert)
        {
            return;
        }
        using var takt = new PeriodicTimer(TimeSpan.FromHours(1));
        try
        {
            while (await takt.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await LaufAsync(dienste, TimeSpan.FromHours(optionen.EingangStunden), log, stoppingToken);
                }
                catch (Exception e) when (e is NpgsqlException or DbUpdateException or InvalidOperationException or TimeoutException)
                {
                    Fehlgeschlagen(log, e);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Host endet
        }
    }

    public static async Task<int> LaufAsync(IServiceProvider dienste, TimeSpan alter, ILogger log, CancellationToken ct = default)
    {
        IReadOnlyList<Mandant> mandanten;
        await using (var scope = dienste.CreateAsyncScope())
        {
            mandanten = await scope.ServiceProvider.GetRequiredService<IMandantVerzeichnis>().AlleAsync(ct);
        }
        var summe = 0;
        foreach (var mandant in mandanten)
        {
            await using var scope = Systemkontext.Beginnen(dienste, mandant.Nummer, "Eingang aufräumen");
            summe += await scope.ServiceProvider.GetRequiredService<Dokumenteingang>().AufraeumenAsync(alter, ct);
        }
        if (summe > 0)
        {
            Aufgeraeumt(log, summe);
        }
        return summe;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Anzahl} nie übernommene Dateien aus dem Eingang gelöscht.")]
    private static partial void Aufgeraeumt(ILogger log, int anzahl);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Eingang nicht aufgeräumt; nächster Versuch in einer Stunde.")]
    private static partial void Fehlgeschlagen(ILogger log, Exception fehler);
}
