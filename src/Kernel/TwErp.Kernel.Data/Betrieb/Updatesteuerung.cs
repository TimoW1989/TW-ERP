using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using TwErp.Betrieb.Vertrag;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Persistenz;

namespace TwErp.Kernel.Data.Betrieb;

/// <summary>Stand eines Updates im Protokoll des Hosts; nach dem Ende gilt das Ergebnis des Betriebsdienstes (<see cref="Laufergebnis"/>).</summary>
public static class Updatestatus
{
    /// <summary>Vorlauf läuft, lässt sich noch abbrechen.</summary>
    public const string Geplant = "geplant";

    /// <summary>Auftrag liegt beim Betriebsdienst oder läuft.</summary>
    public const string Beauftragt = "beauftragt";

    public const string Abgebrochen = "abgebrochen";

    /// <summary>Nicht gestartet: TW-ERP stand zum Startzeitpunkt still, oder der Betriebsdienst hat nicht geantwortet.</summary>
    public const string Verfallen = "verfallen";

    public static bool Offen(string status) => status is Geplant or Beauftragt;
}

/// <summary>
/// Update <c>kern.updatelauf</c>: wer hat wann welche Version beauftragt, und was kam heraus. Zugleich Protokoll und Plan. Höchstens
/// ein offener Eintrag (eindeutiger Teilindex).
/// </summary>
public sealed class UpdatelaufEintrag
{
    public Guid Id { get; set; }

    public string Von { get; set; } = "";

    public string Auf { get; set; } = "";

    public Guid BenutzerId { get; set; }

    public string Anmeldename { get; set; } = "";

    public DateTimeOffset AngelegtAm { get; set; }

    /// <summary>Start nach dem Vorlauf.</summary>
    public DateTimeOffset FaelligAm { get; set; }

    public string Status { get; set; } = Updatestatus.Geplant;

    public DateTimeOffset? BeauftragtAm { get; set; }

    public DateTimeOffset? BeendetAm { get; set; }

    public string? Grund { get; set; }
}

/// <summary>Einstellungen <c>kern.updateeinstellung</c> (eine Zeile; fehlt sie, gelten die Vorgaben).</summary>
[Protokolliert("Updateeinstellung")]
public sealed class UpdateeinstellungEintrag
{
    public const int EinzigeId = 1;

    public int Id { get; set; } = EinzigeId;

    /// <summary>Höchstens einmal täglich nach neuen Versionen fragen; sonst nur auf Knopfdruck.</summary>
    public bool TaeglichPruefen { get; set; } = true;

    /// <summary>Vorgeschlagener Vorlauf für angemeldete Benutzer.</summary>
    public int VorlaufMinuten { get; set; } = 5;
}

/// <summary>Offenes Update im Speicher: der Hinweis an alle Benutzer wird häufig abgefragt und soll die Datenbank nicht belasten.</summary>
public sealed class Updatestand
{
    private volatile UpdatelaufEintrag? _offen;

    public UpdatelaufEintrag? Offen
    {
        get => _offen;
        set => _offen = value;
    }

    /// <summary>Letzte von selbst beauftragte Versionsprüfung; bremst Wiederholungen, wenn keine Antwort kommt.</summary>
    internal DateTimeOffset LetztePruefung { get; set; }
}

/// <summary>Plant Updates, gibt sie zum Termin an den Betriebsdienst und trägt dessen Ergebnis ein.</summary>
public sealed partial class Updatesteuerung(
    KernDbContext kern, IBetriebsdienstzugang dienst, BetriebsdienstOptionen optionen, Updatestand stand, Hostversion host, TimeProvider zeit, ILogger<Updatesteuerung> log)
{
    public const int VorlaufMax = 120;

    /// <summary>Kürzester Vorlauf: die Browser fragen alle 20 s, jeder soll den Hinweis gesehen haben, bevor TW-ERP anhält.</summary>
    private static readonly TimeSpan Mindestvorlauf = TimeSpan.FromSeconds(30);

    /// <summary>So lange nach dem Termin startet ein Update noch (kurzer Neustart des Hosts); danach wäre es für die Benutzer überraschend.</summary>
    private static readonly TimeSpan Nachfrist = TimeSpan.FromMinutes(5);

    /// <summary>Älteres Lebenszeichen: der Betriebsdienst läuft nicht.</summary>
    private static readonly TimeSpan Lebenszeichen = TimeSpan.FromMinutes(1);

    /// <summary>So lange darf ein Auftrag unbeantwortet bleiben (Gültigkeit beim Betriebsdienst 10 min).</summary>
    private static readonly TimeSpan Antwortfrist = TimeSpan.FromMinutes(12);

    private static readonly TimeSpan Taeglich = TimeSpan.FromHours(24);
    private static readonly TimeSpan Pruefpause = TimeSpan.FromHours(1);

    public Betriebszustand? Zustand => dienst.Zustand();

    public bool Antwortet(Betriebszustand? zustand) => Antwortet(zustand, zeit);

    internal static bool Antwortet(Betriebszustand? zustand, TimeProvider zeit) => zustand is not null && zeit.GetUtcNow() - zustand.Zeit < Lebenszeichen;

    public async Task<UpdateeinstellungEintrag> EinstellungAsync(CancellationToken ct) =>
        await kern.Updateeinstellungen.FirstOrDefaultAsync(ct) ?? new UpdateeinstellungEintrag();

    public async Task EinstellungSpeichernAsync(bool taeglich, int vorlauf, CancellationToken ct)
    {
        var eintrag = await kern.Updateeinstellungen.FirstOrDefaultAsync(ct);
        if (eintrag is null)
        {
            eintrag = new UpdateeinstellungEintrag();
            kern.Updateeinstellungen.Add(eintrag);
        }
        eintrag.TaeglichPruefen = taeglich;
        eintrag.VorlaufMinuten = vorlauf;
        await kern.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Warum sich <paramref name="version"/> hier nicht einspielen lässt; null = geht. Nur für die Anzeige und eine frühe Meldung –
    /// der Betriebsdienst prüft dieselben Regeln noch einmal selbst.
    /// </summary>
    public string? Sperrgrund(Betriebszustand zustand, string version)
    {
        ArgumentNullException.ThrowIfNull(zustand);
        return !Versionsnummer.IstGueltig(version) || zustand.Pruefung.Versionen.All(v => v.Version != version) ? "Diese Version ist nicht veröffentlicht."
            : !Versionsnummer.IstNeuer(version, host.Version) ? $"Version {version} ist nicht neuer als die installierte {host.Version}."
            : zustand.Stoerung ?? (optionen.Umgebung == "prod" && !zustand.InDevGelaufen.Contains(version)
                ? $"Version {version} lief auf diesem Rechner noch nicht erfolgreich in der Entwicklungsumgebung. Erst dort einspielen und prüfen, dann hier."
                : null);
    }

    /// <summary>Legt das Update mit Vorlauf an; null, wenn schon eines offen ist.</summary>
    public async Task<UpdatelaufEintrag?> PlanenAsync(string version, int vorlaufMinuten, Guid benutzer, string anmeldename, CancellationToken ct)
    {
        var jetzt = zeit.GetUtcNow();
        var lauf = new UpdatelaufEintrag
        {
            Id = Guid.NewGuid(),
            Von = host.Version,
            Auf = version,
            BenutzerId = benutzer,
            Anmeldename = anmeldename,
            AngelegtAm = jetzt,
            FaelligAm = jetzt + (vorlaufMinuten == 0 ? Mindestvorlauf : TimeSpan.FromMinutes(vorlaufMinuten)),
        };
        kern.Updatelaeufe.Add(lauf);
        try
        {
            await kern.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            kern.Entry(lauf).State = EntityState.Detached;
            return null;
        }
        stand.Offen = lauf;
        Geplant(log, lauf.Von, lauf.Auf, anmeldename, lauf.FaelligAm);
        return lauf;
    }

    /// <summary>Bricht den Vorlauf ab. False, wenn es nichts abzubrechen gibt oder der Auftrag schon beim Betriebsdienst liegt.</summary>
    public async Task<bool> AbbrechenAsync(string anmeldename, CancellationToken ct)
    {
        var jetzt = zeit.GetUtcNow();
        // Bedingung in der Datenbank: Abbrechen und Beauftragen schließen sich aus, auch im selben Augenblick.
        var n = await kern.Updatelaeufe.Where(l => l.Status == Updatestatus.Geplant).ExecuteUpdateAsync(s => s
            .SetProperty(l => l.Status, Updatestatus.Abgebrochen).SetProperty(l => l.BeendetAm, jetzt)
            .SetProperty(l => l.Grund, $"Abgebrochen von {anmeldename}."), ct);
        await StandLadenAsync(ct);
        return n > 0;
    }

    /// <summary>Beauftragt, die veröffentlichten Versionen neu zu laden.</summary>
    public void PruefungBeauftragen(string anmeldename) =>
        dienst.Beauftragen(new Updateauftrag(Auftragsformat.Nummer, Guid.NewGuid().ToString("N"), Auftragsart.Pruefen, optionen.Umgebung!, "", anmeldename, zeit.GetUtcNow()));

    /// <summary>Ein Durchlauf des Wächters: fälliges Update beauftragen, Ergebnis eintragen, tägliche Versionsprüfung.</summary>
    public async Task DurchlaufAsync(CancellationToken ct)
    {
        if (await StandLadenAsync(ct) is { } lauf)
        {
            await (lauf.Status == Updatestatus.Geplant ? FaelligAsync(lauf, ct) : ErgebnisAsync(lauf, ct));
            return;
        }
        var jetzt = zeit.GetUtcNow();
        if (jetzt - stand.LetztePruefung >= Pruefpause && dienst.Zustand() is { } zustand && Antwortet(zustand)
            && (zustand.Pruefung.Versuch is not { } zuletzt || jetzt - zuletzt >= Taeglich)
            && (await EinstellungAsync(ct)).TaeglichPruefen)
        {
            stand.LetztePruefung = jetzt;
            PruefungBeauftragen("automatisch");
        }
    }

    private async Task<UpdatelaufEintrag?> StandLadenAsync(CancellationToken ct) =>
        stand.Offen = await kern.Updatelaeufe.AsNoTracking().FirstOrDefaultAsync(l => l.Status == Updatestatus.Geplant || l.Status == Updatestatus.Beauftragt, ct);

    private async Task FaelligAsync(UpdatelaufEintrag lauf, CancellationToken ct)
    {
        var jetzt = zeit.GetUtcNow();
        if (jetzt < lauf.FaelligAm)
        {
            return;
        }
        if (jetzt - lauf.FaelligAm > Nachfrist)
        {
            await BeendenAsync(lauf, Updatestatus.Geplant, Updatestatus.Verfallen, "TW-ERP lief zum geplanten Zeitpunkt nicht. Bitte neu starten, wenn das Update noch gewünscht ist.", ct);
            return;
        }
        var n = await kern.Updatelaeufe.Where(l => l.Id == lauf.Id && l.Status == Updatestatus.Geplant)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.Status, Updatestatus.Beauftragt).SetProperty(l => l.BeauftragtAm, jetzt), ct);
        if (n == 0)
        {
            return; // Gerade abgebrochen.
        }
        try
        {
            dienst.Beauftragen(new Updateauftrag(Auftragsformat.Nummer, lauf.Id.ToString("N"), Auftragsart.Aktualisieren, optionen.Umgebung!, lauf.Auf, lauf.Anmeldename, jetzt));
            Beauftragt(log, lauf.Von, lauf.Auf, lauf.Anmeldename);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await BeendenAsync(lauf, Updatestatus.Beauftragt, Laufergebnis.Unveraendert, $"Der Auftrag ließ sich nicht ablegen ({e.GetType().Name}). Betriebsdienst neu einrichten.", ct);
            return;
        }
        await StandLadenAsync(ct);
    }

    private async Task ErgebnisAsync(UpdatelaufEintrag lauf, CancellationToken ct)
    {
        var meldung = dienst.Zustand()?.Lauf;
        if (meldung?.Kennung == lauf.Id.ToString("N"))
        {
            if (meldung is { Ende: { } ende, Ergebnis: { } ergebnis })
            {
                await BeendenAsync(lauf, Updatestatus.Beauftragt, ergebnis, meldung.Grund, ct, ende);
            }
            return;
        }
        if (zeit.GetUtcNow() - (lauf.BeauftragtAm ?? lauf.FaelligAm) > Antwortfrist)
        {
            await BeendenAsync(lauf, Updatestatus.Beauftragt, Updatestatus.Verfallen, $"Der Betriebsdienst hat den Auftrag nicht angenommen. Läuft der {BetriebsdienstOptionen.Dienstbezeichnung}?", ct);
        }
    }

    private async Task BeendenAsync(UpdatelaufEintrag lauf, string erwartet, string status, string? grund, CancellationToken ct, DateTimeOffset? ende = null)
    {
        var beendet = (ende ?? zeit.GetUtcNow()).ToUniversalTime();
        var text = grund is { Length: > 1000 } ? grund[..1000] : grund;
        await kern.Updatelaeufe.Where(l => l.Id == lauf.Id && l.Status == erwartet)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.Status, status).SetProperty(l => l.BeendetAm, beendet).SetProperty(l => l.Grund, text), ct);
        Beendet(log, lauf.Von, lauf.Auf, status, text);
        await StandLadenAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Update {Von} → {Auf} geplant von {Benutzer}, Start {Faellig}.")]
    private static partial void Geplant(ILogger log, string von, string auf, string benutzer, DateTimeOffset faellig);

    [LoggerMessage(Level = LogLevel.Information, Message = "Update {Von} → {Auf} (Auftrag von {Benutzer}) an den Betriebsdienst übergeben.")]
    private static partial void Beauftragt(ILogger log, string von, string auf, string benutzer);

    [LoggerMessage(Level = LogLevel.Information, Message = "Update {Von} → {Auf}: {Ergebnis} {Grund}")]
    private static partial void Beendet(ILogger log, string von, string auf, string ergebnis, string? grund);
}

/// <summary>Hintergrunddienst des Hosts für <see cref="Updatesteuerung.DurchlaufAsync"/>; nur in einer Installation.</summary>
internal sealed partial class Updatewaechter(IServiceProvider dienste, BetriebsdienstOptionen optionen, DatenbankOptionen datenbank, Updatestand stand, ILogger<Updatewaechter> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!optionen.WaechterAktiv || !optionen.IstInstallation || !datenbank.IstKonfiguriert)
        {
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = dienste.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<Updatesteuerung>().DurchlaufAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Der Wächter läuft weiter; der nächste Durchlauf versucht es erneut.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Durchlauf(log, ex.GetType().Name, ex.Message);
            }
            try
            {
                await Task.Delay(stand.Offen is null ? TimeSpan.FromSeconds(10) : TimeSpan.FromSeconds(1), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Updatewächter: Durchlauf fehlgeschlagen ({Fehler}: {Meldung}).")]
    private static partial void Durchlauf(ILogger log, string fehler, string meldung);
}
