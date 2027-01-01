using System.Data.Common;
using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwErp.Betrieb.Vertrag;

namespace TwErp.Betrieb;

/// <summary>Adapter, die der Ablauf braucht; im Test Fakes, sonst <see cref="Plattform.Werkzeugkasten"/>.</summary>
public sealed record Werkzeuge(
    IDienste Dienste,
    IPostgres Postgres,
    IHostProgramm Host,
    IGesundheit Gesundheit,
    IReleaseQuelle Quelle,
    IRechte Rechte,
    IVerknuepfung Verknuepfung,
    IWarten Warten,
    TimeProvider Zeit)
{
    /// <summary>So lange wartet der Health-Check nach dem Start (Konzept: 60 s).</summary>
    public TimeSpan HealthZeit { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Update über die Oberfläche: gibt es den Betriebsdienst auf dieser Plattform?</summary>
    public bool MitBetriebsdienst { get; init; } = OperatingSystem.IsWindows() || OperatingSystem.IsLinux();

    /// <summary>Nur auf einem Linux-Server: Benutzer, HTTPS, Zeitplan, Leseschutz.</summary>
    public IServer? Server { get; init; }

    /// <summary>Öffentliche Zertifikate, nur auf einem Linux-Server.</summary>
    public IZertifikatsquelle? Zertifikate { get; init; }

    /// <summary>Stellen, denen beim Prüfen eines öffentlichen Zertifikats vertraut wird; null = die des Systems (abweichend nur im Test).</summary>
    public X509Certificate2Collection? Vertraut { get; init; }

    /// <summary>Abweichender Ordner der PostgreSQL-Programme (<c>--pg-bin</c>), damit der Betriebsdienst denselben nimmt.</summary>
    public string? PgBin { get; init; }

    public string PgProgramm(string name) => Path.Combine(PgBin ?? "", name).Replace('\\', '/');

    /// <summary>
    /// Der Betriebsdienst startet Programme nur aus Ordnern, die kein niedriger berechtigtes Konto ändern kann. Beim Aufruf
    /// von Hand nur eine Warnung, damit bestehende Installationen bis zum nächsten <c>einrichten</c> aktualisierbar bleiben.
    /// </summary>
    public bool RechteStreng { get; init; }
}

/// <summary>Lauf-Marke <c>update-laeuft.json</c>: genug, um ein unterbrochenes Update zurückzudrehen.</summary>
public sealed record Updatemarke(string Version, string Alt, string? VorherAlt, string Sicherung, DateTimeOffset Beginn);

/// <summary>
/// Abläufe von <c>twerp-betrieb</c> (docs/konzepte/installation-betrieb.md 4.4): einrichten, aktualisieren
/// (holen, prüfen, sichern, stoppen, migrieren, umschalten, Health-Check, Rückfall), zurueck, sichern, status.
/// Kurze deutsche Zeilen ins Fenster, dieselben mit Zeitstempel ins Log der Umgebung.
/// </summary>
public sealed partial class Betriebsablauf(Layout layout, Werkzeuge w, Action<string> ausgabe)
{
    /// <summary>Exit-Code nach einem gescheiterten Update, dessen voriger Stand wiederhergestellt ist.</summary>
    public const int ExitRueckfall = 6;

    /// <summary>Exit-Code, wenn gerade ein anderer Ablauf die Installation ändert.</summary>
    public const int ExitGesperrt = 8;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private string? _umgebung;

    /// <summary>Meldet jeden erreichten Schritt (<see cref="Updateschritt"/>), für die Fortschrittsanzeige des Betriebsdienstes.</summary>
    public Action<string>? Fortschritt { get; init; }

    /// <summary>
    /// Sperre über die ganze Installation: Dienst und Befehle von Hand ändern sie nie gleichzeitig. Das Betriebssystem gibt sie
    /// auch frei, wenn der Prozess abstürzt.
    /// </summary>
    private async Task<FileStream> SperrenAsync(CancellationToken ct)
    {
        var ordner = Path.GetDirectoryName(layout.Laufsperre)!;
        if (!Directory.Exists(ordner))
        {
            Directory.CreateDirectory(ordner);
            await w.Rechte.SchuetzenAsync(ordner, ct);
        }
        for (var versuch = 1; ; versuch++)
        {
            try
            {
                return new FileStream(layout.Laufsperre, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (w.Server is not null && versuch < 15)
            {
                // Auf dem Server hält der Betriebsdienst sie öfter für einen Augenblick (Aufräumen, Abgleich mit DEV).
                await w.Warten.WartenAsync(TimeSpan.FromSeconds(1), ct);
            }
            catch (IOException)
            {
                throw new BetriebsException("Es läuft gerade ein anderer Vorgang an dieser Installation (Update, Sicherung oder Einrichtung). Bitte später erneut versuchen.", ExitGesperrt);
            }
        }
    }

    /// <summary>Datei als Ganzes ersetzen: nach einem Stromausfall steht der alte oder der neue Inhalt da, nie ein halber.</summary>
    /// <param name="geheim">Linux: nur für root lesbar, schon bevor etwas darin steht.</param>
    internal static void Ersetzen(string datei, ReadOnlySpan<byte> inhalt, bool geheim = false)
    {
        var neu = datei + ".neu";
        using (var strom = new FileStream(neu, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            if (OperatingSystem.IsLinux())
            {
                // Ausdrücklich: Vererbt der Ordner eine Rechteliste (ACL), gilt die Rechtevorgabe des Prozesses nicht.
                File.SetUnixFileMode(strom.SafeFileHandle, UnixFileMode.UserRead | UnixFileMode.UserWrite | (geheim ? 0 : UnixFileMode.GroupRead | UnixFileMode.OtherRead));
            }
            strom.Write(inhalt);
            strom.Flush(flushToDisk: true);
        }
        for (var versuch = 1; ; versuch++)
        {
            try
            {
                File.Move(neu, datei, overwrite: true);
                return;
            }
            catch (Exception e) when (versuch < 20 && e is IOException or UnauthorizedAccessException)
            {
                // Ein Leser hält die alte Datei gerade offen.
                Thread.Sleep(25);
            }
        }
    }

    /// <summary>Volle Platte oder geschlossenes Fenster dürfen keinen Ablauf abbrechen, schon gar nicht einen Rückfall.</summary>
    private void Melde(string zeile)
    {
        try
        {
            ausgabe(zeile);
        }
        catch (IOException)
        {
            // Das Protokoll bekommt die Zeile trotzdem.
        }
        if (_umgebung is null)
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(layout.Logs(_umgebung));
            File.AppendAllText(Path.Combine(layout.Logs(_umgebung), "betrieb.log"),
                $"{w.Zeit.GetLocalNow():yyyy-MM-dd HH:mm:ss} {zeile}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Angezeigt ist sie schon.
        }
    }

    private Umgebungsprofil Profil(string umgebung)
    {
        var profil = Umgebungsprofil.Fuer(umgebung);
        _umgebung = umgebung;
        return profil;
    }

    // ---------- einrichten ----------

    /// <summary>
    /// Legt Ordner, PostgreSQL-Cluster (eigener Dienst und Port), Rolle, Datenbank, Konfiguration und Host-Dienst an
    /// und aktiviert das Release, in dem das Werkzeug liegt. Was schon da ist, bleibt unverändert.
    /// </summary>
    /// <returns>Anzahl der Änderungen (0 = alles war schon eingerichtet).</returns>
    public async Task<int> EinrichtenAsync(string umgebung, string eigenesRelease, Serverangaben? angaben = null, CancellationToken ct = default)
    {
        var p = Umgebungsprofil.Fuer(umgebung);
        int aenderungen;
        await using (await SperrenAsync(ct))
        {
            Profil(umgebung);
            aenderungen = await EinrichtenAsync(p, eigenesRelease, angaben ?? new Serverangaben(), ct);
        }
        if (w.MitBetriebsdienst)
        {
            // Erst ohne Sperre: der Dienst räumt beim Start selbst auf.
            await w.Dienste.StartenAsync(Layout.Betriebsdienst, ct);
        }
        if (_ohneLeseschutz)
        {
            throw new BetriebsException("Eingerichtet, aber ohne Leseschutz (siehe WARNUNG oben).", ExitOhneLeseschutz);
        }
        return aenderungen;
    }

    private async Task<int> EinrichtenAsync(Umgebungsprofil p, string eigenesRelease, Serverangaben angaben, CancellationToken ct)
    {
        var aenderungen = 0;
        void Neu(string was)
        {
            aenderungen++;
            Melde("  angelegt: " + was);
        }

        // Vor der ersten Änderung: Ein unbrauchbarer Name soll nichts Halbes hinterlassen.
        var name = w.Server is { } vorab ? ServernameWaehlen(vorab, p.Kennung, angaben) : null;
        if (name is not null && WahlLesen(p.Kennung) is { } wahl && wahl.Name != name)
        {
            throw new BetriebsException($"{p.Kennung.ToUpperInvariant()} benutzt ein öffentliches Zertifikat für {wahl.Name}. Den Namen ändert deshalb: twerp-betrieb zertifikat --umgebung {p.Kennung} --art oeffentlich --adresse {name}", 2);
        }
        var partnername = w.Server is not null && angaben.Partner is { } andereMaschine ? NameAus(andereMaschine) : null;
        var neustart = false;

        Melde($"Einrichtung {p.Kennung.ToUpperInvariant()} in {layout.Umgebung(p.Kennung)}");
        foreach (var ordner in new[] { layout.Releases, layout.KonfigOrdner(p.Kennung), layout.AdminOrdner(p.Kennung), layout.Daten(p.Kennung), layout.Logs(p.Kennung), layout.Sicherungen(p.Kennung) })
        {
            if (!Directory.Exists(ordner))
            {
                Directory.CreateDirectory(ordner);
                Neu("Ordner " + ordner);
            }
        }

        // Rechte zuerst: Passwörter und Programme landen erst danach in den Ordnern.
        if (await AbsichernAsync(eigenesRelease, ct))
        {
            Neu("Rechte: nur Administratoren ändern Programme, Datenbank und Sicherungen");
            neustart = true;
        }
        foreach (var konto in w.Server is null ? [] : new[] { p.Dienstkonto, p.PgBenutzer })
        {
            if (await w.Server!.KontoAnlegenAsync(konto, ct))
            {
                Neu("Systembenutzer " + konto);
            }
        }

        var superuser = File.Exists(layout.Superuser(p.Kennung)) ? (await File.ReadAllTextAsync(layout.Superuser(p.Kennung), ct)).Trim() : null;
        if (!w.Postgres.ClusterVorhanden(layout.PgDaten(p.Kennung)))
        {
            superuser ??= Passwort();
            await File.WriteAllTextAsync(layout.Superuser(p.Kennung), superuser, ct);
            Directory.CreateDirectory(layout.PgDaten(p.Kennung));
            await w.Rechte.PgOrdnerFreigebenAsync(layout.PgDaten(p.Kennung), ct);
            await w.Postgres.ClusterAnlegenAsync(layout.PgDaten(p.Kennung), p.PgPort, superuser, p.PgDienst, ct);
            await w.Rechte.PgOrdnerAbsichernAsync(layout.PgDaten(p.Kennung), ct);
            Neu($"PostgreSQL-Cluster (Port {p.PgPort}, Dienst {p.PgDienst})");
        }
        if (superuser is null)
        {
            throw new BetriebsException($"Cluster in {layout.PgDaten(p.Kennung)} vorhanden, aber {layout.Superuser(p.Kennung)} fehlt.");
        }
        if (w.Server is not null && await DienstAbgleichenAsync(PgDienst(p), ct) is { } pgNeu)
        {
            Neu(pgNeu);
            if (await w.Dienste.ExistiertAsync(p.HostDienst, ct))
            {
                await w.Dienste.StoppenAsync(p.HostDienst, ct);
            }
            await w.Dienste.StoppenAsync(p.PgDienst, ct);
        }
        await w.Dienste.StartenAsync(p.PgDienst, ct);

        Datenbankzugang zugang;
        if (File.Exists(layout.Konfig(p.Kennung)))
        {
            zugang = ZugangLesen(p.Kennung);
        }
        else
        {
            zugang = new Datenbankzugang("localhost", p.PgPort, p.Datenbank, p.Rolle, Passwort());
            await KonfigSchreibenAsync(p, zugang, ct);
            Neu("Konfiguration " + layout.Konfig(p.Kennung));
        }
        if (name is not null)
        {
            if (ServerkonfigAbgleichen(p.Kennung, name, partnername))
            {
                Neu("Adresse https://" + name);
                neustart = true;
            }
            // Schon hier: Migriert wird als Dienstbenutzer, und er muss dafür die Konfiguration lesen.
            await w.Rechte.ErlaubenAsync(layout.KonfigOrdner(p.Kennung), p.Dienstkonto, schreiben: false, ct);
            await w.Rechte.ErlaubenAsync(layout.Daten(p.Kennung), p.Dienstkonto, schreiben: true, ct);
        }
        if (await w.Postgres.DatenbankEinrichtenAsync(p.PgPort, superuser, zugang, ct))
        {
            Neu($"Rolle {zugang.Benutzer} und Datenbank {zugang.Datenbank}");
        }
        // Umgebungswahl der Anmeldung: sobald beide Umgebungen da sind, kennt jede die andere.
        var partner = await PartnerAbgleichenAsync(ct);
        foreach (var kennung in partner)
        {
            Neu($"Umgebungswahl in {layout.Konfig(kennung)}");
        }

        var version = await w.Host.VersionAsync(eigenesRelease, ct);
        var release = layout.Release(version);
        var eingerichtet = w.Verknuepfung.Ziel(layout.Aktuell(p.Kennung)) is not null;
        if (angaben.Version is { } gewuenscht && !eingerichtet)
        {
            if (!Versionsnummer.IstGueltig(gewuenscht))
            {
                throw new BetriebsException("Version muss die Form JJJJ.M.N haben, z. B. 2026.12.1.", 2);
            }
            release = await BereitstellenAsync(gewuenscht, ct);
            Neu($"Release {gewuenscht}");
        }
        else if (!Directory.Exists(release) && !(name is not null && eingerichtet))
        {
            if (!Directory.Exists(Path.Combine(eigenesRelease, "wwwroot")))
            {
                throw new BetriebsException($"Neben {Layout.BetriebExe} liegt kein vollständiges Release. Bitte die Version angeben: --version JJJJ.M.N", 2);
            }
            OrdnerKopieren(eigenesRelease, release);
            await w.Rechte.ProgrammordnerAbsichernAsync(release, ct: ct);
            Neu($"Release {version}");
        }

        if (w.Verknuepfung.Ziel(layout.Aktuell(p.Kennung)) is null)
        {
            // Erste Aktivierung: Migrationen und Umgebungsmarke (nur auf leerer Datenbank).
            var lauf = await w.Host.MigrierenAsync(release, layout.Konfig(p.Kennung), markeSetzen: true, ct);
            if (lauf.ExitCode != 0)
            {
                throw new BetriebsException($"Migration fehlgeschlagen (Exit {lauf.ExitCode}): {lauf.Meldung}");
            }
            w.Verknuepfung.Setzen(layout.Aktuell(p.Kennung), release);
            Neu($"Version {Path.GetFileName(release)} aktiv ({lauf.Angewendet} Migrationen, Umgebungsmarke {p.Kennung})");
        }

        if (name is not null && w.MitBetriebsdienst)
        {
            // Der Host darf unter Linux nur in Ordner schreiben, die es bei seinem Start schon gibt.
            await AuftragsordnerAnlegenAsync(p, ct);
        }
        if (await DienstAbgleichenAsync(HostDienst(p), ct) is { } hostNeu)
        {
            Neu(hostNeu);
            neustart = true;
        }
        await w.Rechte.ErlaubenAsync(layout.KonfigOrdner(p.Kennung), p.Dienstkonto, schreiben: false, ct);
        await w.Rechte.ErlaubenAsync(layout.Daten(p.Kennung), p.Dienstkonto, schreiben: true, ct);
        if (partner.Contains(p.Kennung) || (neustart && name is not null))
        {
            // Der Host liest die Konfiguration nur beim Start: ein laufender Dienst startet neu.
            await w.Dienste.StoppenAsync(p.HostDienst, ct);
        }
        await w.Dienste.StartenAsync(p.HostDienst, ct);

        var aktiv = Path.GetFileName(w.Verknuepfung.Ziel(layout.Aktuell(p.Kennung)))!;
        if (!await GesundAsync(p, aktiv, ct))
        {
            throw new BetriebsException($"TW-ERP {p.Kennung} antwortet nicht gesund auf {p.Health} – siehe Ereignisanzeige bzw. Log.");
        }
        if (p.Kennung == "dev")
        {
            DevErfolgreich(aktiv);
        }
        await PartnerUebernehmenAsync(p, partner, ct);
        foreach (var was in await BetriebsdienstEinrichtenAsync(eigenesRelease, version, ct))
        {
            Neu(was);
        }
        if (name is not null)
        {
            await ServerAbschliessenAsync(w.Server!, p, name, aktiv, Neu, ct);
            if (partnername is not null && p.Kennung == "prod")
            {
                await PartnerMerkenAsync(w.Server!, partnername, ct);
            }
        }

        Melde(aenderungen == 0 ? "Nichts zu tun – alles war schon eingerichtet." : $"{aenderungen} Änderungen.");
        Melde($"TW-ERP {p.Kennung.ToUpperInvariant()} {aktiv} läuft: {AdresseVon(p.Kennung)}");
        if (File.Exists(layout.Einrichtungscode(p.Kennung)))
        {
            Melde($"Ersteinrichtung: Einrichtungscode steht in {layout.Einrichtungscode(p.Kennung)}");
        }
        if (name is not null && WahlLesen(p.Kennung) is null)
        {
            Melde($"Damit Browser der Verbindung vertrauen: http://{name}/stammzertifikat.crt auf jedem Gerät einmal installieren (docs/BETRIEB.md).");
        }
        return aenderungen;
    }

    // ---------- aktualisieren ----------

    /// <summary>Update mit Sicherung und automatischem Rückfall (Konzept 4.4, Schritte 1–9).</summary>
    public async Task AktualisierenAsync(string umgebung, string version, bool ohneDev = false, bool erneut = false, CancellationToken ct = default)
    {
        var p = Umgebungsprofil.Fuer(umgebung);
        // Die Version wird Teil von Pfaden und Adressen: nur JJJJ.M.N, auch beim Aufruf von Hand.
        if (!Versionsnummer.IstGueltig(version))
        {
            throw new BetriebsException("Version muss die Form JJJJ.M.N haben, z. B. 2026.12.1.", 2);
        }
        await using var sperre = await SperrenAsync(ct);
        Profil(umgebung);
        await AufraeumenAsync(p, ct);
        if (p.Kennung == "prod" && w.Server is { } server && DevmaschineLesen() is { } devmaschine)
        {
            await DevUebernehmenAsync(server, devmaschine, ct);
        }

        var freigaben = Freigaben.Laden(layout.Freigaben);
        if (freigaben.Ablehnung(p.Kennung, version, ohneDev, erneut) is { } ablehnung)
        {
            throw new BetriebsException(ablehnung, 5);
        }
        if (ohneDev && p.Kennung == "prod")
        {
            Melde($"WARNUNG: Freigaberegel mit --ohne-dev übergangen (Version {version} lief nicht in Dev).");
        }

        var alt = Releaseziel(layout.Aktuell(p.Kennung))
            ?? throw new BetriebsException($"Umgebung {p.Kennung} ist nicht eingerichtet (zuerst: twerp-betrieb einrichten --umgebung {p.Kennung}).");
        var altVersion = Path.GetFileName(alt);
        if (altVersion == version)
        {
            Melde($"Version {version} ist in {p.Kennung} bereits aktiv.");
            return;
        }

        Melde($"Update {p.Kennung.ToUpperInvariant()}: {altVersion} → {version}");
        Fortschritt?.Invoke(Updateschritt.Holen);
        var release = await BereitstellenAsync(version, ct);

        Fortschritt?.Invoke(Updateschritt.Sichern);
        var zugang = ZugangLesen(p.Kennung);
        var sicherung = Path.Combine(layout.Sicherungen(p.Kennung), $"vor-update-{version}-{Zeitstempel()}.dump");
        await w.Postgres.SichernAsync(zugang, sicherung, ct);
        await w.Postgres.SicherungPruefenAsync(sicherung, ct);
        Melde("  Sicherung: " + sicherung);

        var vorherAlt = Releaseziel(layout.Vorher(p.Kennung));
        var marke = new Updatemarke(version, alt, vorherAlt, sicherung, w.Zeit.GetUtcNow());
        Ersetzen(layout.UpdateLaeuft(p.Kennung), JsonSerializer.SerializeToUtf8Bytes(marke, Json));

        // Ab hier gilt die Lauf-Marke. Jeder Fehler stellt den alten Stand wieder her; bei Abbruch oder Stromausfall bleibt sie
        // liegen, und der Startwächter holt das nach.
        var datenBeruehrt = false;
        List<string> partner;
        try
        {
            // Bestehende Installationen bekommen die Umgebungswahl mit dem nächsten Update (eigene Konfiguration vor dem Neustart).
            partner = await PartnerAbgleichenAsync(ct);
            foreach (var kennung in partner)
            {
                Melde($"  Umgebungswahl ergänzt: {layout.Konfig(kennung)}");
            }

            Fortschritt?.Invoke(Updateschritt.Stoppen);
            await w.Dienste.StoppenAsync(p.HostDienst, ct);
            Fortschritt?.Invoke(Updateschritt.Migrieren);
            datenBeruehrt = true;
            var lauf = await w.Host.MigrierenAsync(release, layout.Konfig(p.Kennung), markeSetzen: false, ct);
            if (lauf.ExitCode != 0)
            {
                // Teilweise angewendete Migrationen sind möglich: Sicherung von eben zurückspielen.
                throw new BetriebsException($"Migration fehlgeschlagen (Exit {lauf.ExitCode}): {lauf.Meldung}");
            }
            datenBeruehrt = lauf.Angewendet > 0;
            Melde($"  Migrationen angewendet: {lauf.Angewendet}");

            Fortschritt?.Invoke(Updateschritt.Starten);
            w.Verknuepfung.Setzen(layout.Vorher(p.Kennung), alt);
            w.Verknuepfung.Setzen(layout.Aktuell(p.Kennung), release);
            await w.Dienste.StartenAsync(p.HostDienst, ct);
            Fortschritt?.Invoke(Updateschritt.Pruefen);
            if (!await GesundAsync(p, version, ct))
            {
                throw new BetriebsException($"Health-Check nach {w.HealthZeit.TotalSeconds:0} s nicht grün");
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw await RueckfallAsync(p, marke, datenBeruehrt, e.Message, ct);
        }

        if (p.Kennung == "dev")
        {
            DevErfolgreich(version);
        }
        // Erst das Ergebnis, dann die Marke: bricht es dazwischen ab, erkennt der Startwächter das fertige Update.
        ErgebnisSchreiben(p, version, Erfolgreich, null);
        File.Delete(layout.UpdateLaeuft(p.Kennung));
        AlteReleasesLoeschen();
        await PartnerUebernehmenAsync(p, partner, ct);
        await LeseschutzPruefenAsync(p, ct);
        Melde($"Fertig: {p.Kennung.ToUpperInvariant()} läuft mit {version} ({AdresseVon(p.Kennung)}).");
    }

    /// <summary>Alten Stand wiederherstellen; liefert die Ausnahme für den Aufrufer. Scheitert das selbst, bleibt die Marke liegen.</summary>
    private async Task<BetriebsException> RueckfallAsync(Umgebungsprofil p, Updatemarke marke, bool ruecksichern, string grund, CancellationToken ct)
    {
        Melde($"  Fehler: {grund}. Rückfall auf {Path.GetFileName(marke.Alt)} …");
        Fortschritt?.Invoke(Updateschritt.Rueckfall);
        await w.Dienste.StoppenAsync(p.HostDienst, ct);
        w.Verknuepfung.Setzen(layout.Aktuell(p.Kennung), marke.Alt);
        VorherWiederherstellen(p, marke.VorherAlt);
        if (ruecksichern)
        {
            await w.Postgres.RuecksichernAsync(ZugangLesen(p.Kennung), marke.Sicherung, ct);
            Melde("  Datenbank aus " + marke.Sicherung + " zurückgespielt.");
        }
        await w.Dienste.StartenAsync(p.HostDienst, ct);
        var laeuft = await GesundAsync(p, Path.GetFileName(marke.Alt), ct);

        var freigaben = Freigaben.Laden(layout.Freigaben);
        var stand = freigaben.Stand(marke.Version);
        if (!stand.Gescheitert.Contains(p.Kennung))
        {
            stand.Gescheitert.Add(p.Kennung);
        }
        freigaben.Speichern(layout.Freigaben);
        ErgebnisSchreiben(p, marke.Version, "gescheitert", grund);
        File.Delete(layout.UpdateLaeuft(p.Kennung));
        return new BetriebsException(
            $"Update auf {marke.Version} gescheitert ({grund}). Zurück auf {Path.GetFileName(marke.Alt)}" +
            (laeuft ? ", Dienst läuft." : " – der Dienst antwortet nicht, siehe Log."), ExitRueckfall);
    }

    /// <summary>Räumt ein unterbrochenes Update auf (Betriebsdienst beim Start; Befehle von Hand tun es vor ihrer Arbeit).</summary>
    /// <returns>True, wenn etwas aufzuräumen war.</returns>
    public async Task<bool> StartwaechterAsync(string umgebung, CancellationToken ct = default)
    {
        var p = Umgebungsprofil.Fuer(umgebung);
        if (!File.Exists(layout.UpdateLaeuft(p.Kennung)))
        {
            return false;
        }
        await using var sperre = await SperrenAsync(ct);
        Profil(umgebung);
        await AufraeumenAsync(p, ct);
        return true;
    }

    /// <summary>Startwächter: Liegt noch eine Lauf-Marke, wurde ein Update unterbrochen – alten Stand wiederherstellen.</summary>
    private async Task AufraeumenAsync(Umgebungsprofil p, CancellationToken ct)
    {
        if (!File.Exists(layout.UpdateLaeuft(p.Kennung)))
        {
            return;
        }
        var marke = MarkeLesen(p);
        if (FertigGeworden(p, marke))
        {
            // Nur das Löschen der Marke fehlte noch: nichts zurückdrehen, seitdem kann gearbeitet worden sein.
            File.Delete(layout.UpdateLaeuft(p.Kennung));
            return;
        }
        Melde($"Unterbrochenes Update auf {marke.Version} gefunden – stelle {Path.GetFileName(marke.Alt)} wieder her.");
        Fortschritt?.Invoke(Updateschritt.Rueckfall);
        await w.Dienste.StoppenAsync(p.HostDienst, ct);
        w.Verknuepfung.Setzen(layout.Aktuell(p.Kennung), marke.Alt);
        VorherWiederherstellen(p, marke.VorherAlt);
        // Nach einem Neustart des Rechners läuft die Datenbank womöglich noch nicht.
        await w.Dienste.StartenAsync(p.PgDienst, ct);
        if (File.Exists(marke.Sicherung))
        {
            await w.Postgres.RuecksichernAsync(ZugangLesen(p.Kennung), marke.Sicherung, ct);
        }
        await w.Dienste.StartenAsync(p.HostDienst, ct);
        ErgebnisSchreiben(p, marke.Version, "abgebrochen", "unterbrochenes Update aufgeräumt");
        File.Delete(layout.UpdateLaeuft(p.Kennung));
        // Dateien des neuen Release können unvollständig auf der Platte stehen: beim nächsten Versuch neu holen.
        if (Directory.Exists(layout.Release(marke.Version)) && !BenutzteReleases().Contains(layout.Release(marke.Version)))
        {
            Directory.Delete(layout.Release(marke.Version), recursive: true);
        }
    }

    /// <summary>Die Marke bestimmt, welches Programm startet und welche Sicherung zurückkommt: nur Pfade dieser Installation gelten.</summary>
    private Updatemarke MarkeLesen(Umgebungsprofil p)
    {
        var datei = layout.UpdateLaeuft(p.Kennung);
        Updatemarke? marke;
        try
        {
            marke = JsonSerializer.Deserialize<Updatemarke>(File.ReadAllText(datei));
        }
        catch (JsonException)
        {
            marke = null;
        }
        if (marke is null || !Versionsnummer.IstGueltig(marke.Version) || !IstRelease(marke.Alt) || (marke.VorherAlt is { } v && !IstRelease(v))
            || !string.Equals(Path.GetDirectoryName(marke.Sicherung), layout.Sicherungen(p.Kennung), StringComparison.OrdinalIgnoreCase))
        {
            throw new BetriebsException($"Die Lauf-Marke {datei} ist unlesbar oder zeigt aus der Installation heraus – bitte von Hand prüfen (docs/BETRIEB.md, Notfall).");
        }
        return marke;
    }

    private bool IstRelease(string? pfad) =>
        pfad is not null && Versionsnummer.IstGueltig(Path.GetFileName(pfad)) && string.Equals(pfad, layout.Release(Path.GetFileName(pfad)), StringComparison.OrdinalIgnoreCase);

    /// <summary>Ziel von <c>aktuell</c> bzw. <c>vorher</c>; zeigt die Verknüpfung nicht auf ein Release, wurde sie verändert.</summary>
    private string? Releaseziel(string link) =>
        w.Verknuepfung.Ziel(link) switch
        {
            null => null,
            var ziel when IstRelease(ziel) => ziel,
            var ziel => throw new BetriebsException($"{link} zeigt auf {ziel} statt auf ein Release dieser Installation – bitte prüfen."),
        };

    private bool FertigGeworden(Umgebungsprofil p, Updatemarke marke)
    {
        if (!File.Exists(layout.UpdateErgebnis(p.Kennung)))
        {
            return false;
        }
        try
        {
            var letztes = JsonSerializer.Deserialize<Updateergebnis>(File.ReadAllText(layout.UpdateErgebnis(p.Kennung)));
            return letztes is { Ergebnis: Erfolgreich } && letztes.Version == marke.Version && letztes.Zeit >= marke.Beginn;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private const string Erfolgreich = "erfolgreich";

    private sealed record Updateergebnis(string Version, string Ergebnis, string? Grund, DateTimeOffset Zeit);

    private void VorherWiederherstellen(Umgebungsprofil p, string? vorherAlt)
    {
        if (vorherAlt is null)
        {
            w.Verknuepfung.Entfernen(layout.Vorher(p.Kennung));
        }
        else
        {
            w.Verknuepfung.Setzen(layout.Vorher(p.Kennung), vorherAlt);
        }
    }

    /// <summary>Holen, Prüfsumme gegen SHA256SUMS, Entpacken, Version prüfen. Bei Abweichung bleibt alles unverändert.</summary>
    private async Task<string> BereitstellenAsync(string version, CancellationToken ct)
    {
        var release = layout.Release(version);
        if (!File.Exists(Path.Combine(release, Layout.HostExe)))
        {
            var download = Path.Combine(layout.Downloads, version);
            Directory.CreateDirectory(download);
            try
            {
                var paket = await w.Quelle.HolenAsync(version, Layout.Paketname(version), download, ct);
                Pruefsummen.Pruefen(paket, Path.Combine(download, "SHA256SUMS"));
                Melde("  Prüfsumme ok: " + Path.GetFileName(paket));
                var neu = release + ".neu";
                if (Directory.Exists(neu))
                {
                    Directory.Delete(neu, recursive: true);
                }
                await EntpackenAsync(paket, neu, ct);
                Directory.Move(neu, release);
                await w.Rechte.ProgrammordnerAbsichernAsync(release, ct: ct);
            }
            finally
            {
                Directory.Delete(download, recursive: true);
            }
        }
        SicherOderWarnung(release);
        var gemeldet = await w.Host.VersionAsync(release, ct);
        if (gemeldet != version)
        {
            if (!BenutzteReleases().Contains(release))
            {
                Directory.Delete(release, recursive: true);
            }
            throw new BetriebsException($"Paket meldet Version {gemeldet}, erwartet {version} – Abbruch, nichts geändert.", 4);
        }
        return release;
    }

    /// <summary>Bevor etwas aus dem Ordner startet: kann ihn ein niedriger berechtigtes Konto geändert haben?</summary>
    private void SicherOderWarnung(string ordner)
    {
        if (w.Rechte.UnsichereStelle(ordner, layout.Wurzel, mitInhalt: true) is not { } stelle)
        {
            return;
        }
        if (w.RechteStreng)
        {
            throw new BetriebsException($"Unsichere Dateirechte: {stelle}. Als Administrator „twerp-betrieb einrichten“ ausführen.", 9);
        }
        Melde($"  WARNUNG: Unsichere Dateirechte: {stelle}. Einmal „twerp-betrieb einrichten“ ausführen, das setzt sie richtig.");
    }

    private static async Task EntpackenAsync(string paket, string ziel, CancellationToken ct)
    {
        Directory.CreateDirectory(ziel);
        if (paket.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await ZipFile.ExtractToDirectoryAsync(paket, ziel, ct);
            return;
        }
        await using var datei = File.OpenRead(paket);
        await using var gz = new GZipStream(datei, CompressionMode.Decompress);
        await TarFile.ExtractToDirectoryAsync(gz, ziel, overwriteFiles: false, ct);
    }

    // ---------- zurueck ----------

    /// <summary>
    /// Bewusster Rückfall auf <c>vorher</c>. Nennt die Sicherung, die zurückgespielt wird, und verlangt <c>--bestaetigt</c>,
    /// weil seitdem erfasste Daten verloren gehen. Die verlassene Version wird nicht erneut angeboten.
    /// </summary>
    public async Task ZurueckAsync(string umgebung, bool bestaetigt, CancellationToken ct = default)
    {
        var p = Umgebungsprofil.Fuer(umgebung);
        await using var sperre = await SperrenAsync(ct);
        Profil(umgebung);
        await AufraeumenAsync(p, ct);
        var aktuell = w.Verknuepfung.Ziel(layout.Aktuell(p.Kennung)) ?? throw new BetriebsException($"Umgebung {p.Kennung} ist nicht eingerichtet.");
        var vorher = w.Verknuepfung.Ziel(layout.Vorher(p.Kennung)) ?? throw new BetriebsException("Keine vorige Version vorhanden.");
        var von = Path.GetFileName(aktuell);
        var nach = Path.GetFileName(vorher);
        var sicherung = Directory.Exists(layout.Sicherungen(p.Kennung))
            ? Directory.GetFiles(layout.Sicherungen(p.Kennung), $"vor-update-{von}-*.dump").Order(StringComparer.Ordinal).LastOrDefault()
            : null;

        Melde($"Zurück {p.Kennung.ToUpperInvariant()}: {von} → {nach}");
        Melde(sicherung is null
            ? "  Keine Sicherung vor dem Update gefunden – die Datenbank bleibt, wie sie ist."
            : $"  Die Sicherung {Path.GetFileName(sicherung)} wird zurückgespielt; seit dem Update erfasste Daten gehen verloren.");
        if (!bestaetigt)
        {
            throw new BetriebsException("Zum Ausführen erneut mit --bestaetigt aufrufen.", 7);
        }

        await w.Dienste.StoppenAsync(p.HostDienst, ct);
        w.Verknuepfung.Setzen(layout.Aktuell(p.Kennung), vorher);
        w.Verknuepfung.Entfernen(layout.Vorher(p.Kennung));
        if (sicherung is not null)
        {
            await w.Postgres.RuecksichernAsync(ZugangLesen(p.Kennung), sicherung, ct);
        }
        await w.Dienste.StartenAsync(p.HostDienst, ct);

        var freigaben = Freigaben.Laden(layout.Freigaben);
        var stand = freigaben.Stand(von);
        if (!stand.Verlassen.Contains(p.Kennung))
        {
            stand.Verlassen.Add(p.Kennung);
        }
        freigaben.Speichern(layout.Freigaben);
        ErgebnisSchreiben(p, nach, "zurueck", $"von {von}");
        Melde(await GesundAsync(p, nach, ct)
            ? $"Fertig: {p.Kennung.ToUpperInvariant()} läuft wieder mit {nach}."
            : $"{nach} aktiv, antwortet aber nicht gesund – siehe Log.");
    }

    // ---------- status ----------

    public async Task StatusAsync(string umgebung, CancellationToken ct = default)
    {
        var p = Umgebungsprofil.Fuer(umgebung);
        var aktuell = w.Verknuepfung.Ziel(layout.Aktuell(p.Kennung));
        var vorher = w.Verknuepfung.Ziel(layout.Vorher(p.Kennung));
        ausgabe($"Umgebung {p.Kennung.ToUpperInvariant()} ({AdresseVon(p.Kennung)})");
        ausgabe($"  aktiv:   {(aktuell is null ? "– (nicht eingerichtet)" : Path.GetFileName(aktuell))}");
        ausgabe($"  vorher:  {(vorher is null ? "–" : Path.GetFileName(vorher))}");
        ausgabe($"  Dienste: {p.HostDienst} {await w.Dienste.ZustandAsync(p.HostDienst, ct)}, {p.PgDienst} {await w.Dienste.ZustandAsync(p.PgDienst, ct)}");
        var health = await w.Gesundheit.AbfragenAsync(p.Health, ct);
        ausgabe(health is null
            ? "  Health:  keine Antwort"
            : $"  Health:  {health.Status}, Version {health.Version}, Datenbank {health.Datenbank}, ausstehende Migrationen {health.AusstehendeMigrationen}");
        if (Sicherungsstand(p.Kennung) is { } sicherung)
        {
            ausgabe("  Letzte Sicherung: " + sicherung);
        }
        if (Zertifikatanzeige(p.Kennung) is { } zertifikat)
        {
            ausgabe("  Zertifikat: " + zertifikat);
        }
        if (File.Exists(layout.UpdateErgebnis(p.Kennung)))
        {
            ausgabe("  Letztes Update: " + (await File.ReadAllTextAsync(layout.UpdateErgebnis(p.Kennung), ct)).ReplaceLineEndings(" "));
        }
    }

    // ---------- Hilfen ----------

    private async Task<bool> GesundAsync(Umgebungsprofil p, string version, CancellationToken ct)
    {
        var versuche = Math.Max(1, (int)w.HealthZeit.TotalSeconds);
        for (var i = 0; i < versuche; i++)
        {
            if ((await w.Gesundheit.AbfragenAsync(p.Health, ct))?.Gesund(version, p.Kennung) == true)
            {
                return true;
            }
            await w.Warten.WartenAsync(TimeSpan.FromSeconds(1), ct);
        }
        return false;
    }

    private void DevErfolgreich(string version)
    {
        var freigaben = Freigaben.Laden(layout.Freigaben);
        freigaben.Stand(version).DevErfolgreich ??= w.Zeit.GetUtcNow();
        freigaben.Speichern(layout.Freigaben);
    }

    private void ErgebnisSchreiben(Umgebungsprofil p, string version, string ergebnis, string? grund) =>
        Ersetzen(layout.UpdateErgebnis(p.Kennung), JsonSerializer.SerializeToUtf8Bytes(new Updateergebnis(version, ergebnis, grund, w.Zeit.GetUtcNow()), Json));

    /// <summary>Releases über die letzten drei hinaus löschen; was eine Umgebung als aktuell/vorher nutzt, bleibt.</summary>
    private void AlteReleasesLoeschen()
    {
        var benutzt = BenutzteReleases();
        var alte = Directory.GetDirectories(layout.Releases)
            .Where(d => System.Version.TryParse(Path.GetFileName(d), out _))
            .OrderByDescending(d => System.Version.Parse(Path.GetFileName(d)))
            .Skip(3)
            .Where(d => !benutzt.Contains(Path.GetFullPath(d)));
        foreach (var ordner in alte)
        {
            Directory.Delete(ordner, recursive: true);
            Melde("  altes Release gelöscht: " + Path.GetFileName(ordner));
        }
    }

    private HashSet<string> BenutzteReleases()
    {
        var benutzt = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kennung in new[] { "prod", "dev" })
        {
            foreach (var link in new[] { layout.Aktuell(kennung), layout.Vorher(kennung) })
            {
                if (w.Verknuepfung.Ziel(link) is { } ziel)
                {
                    benutzt.Add(Path.GetFullPath(ziel));
                }
            }
        }
        return benutzt;
    }

    private string Zeitstempel() => w.Zeit.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

    private DienstDefinition HostDienst(Umgebungsprofil p) => new(
        p.HostDienst,
        $"TW-ERP ({p.Kennung})",
        Path.Combine(layout.Aktuell(p.Kennung), Layout.HostExe),
        $"--konfig \"{layout.Konfig(p.Kennung)}\"",
        p.Dienstkonto,
        p.PgDienst,
        Schreibt: w.MitBetriebsdienst ? [layout.Daten(p.Kennung), Betriebsordner.Auftraege(layout.Betrieb, p.Kennung)] : [layout.Daten(p.Kennung)]);

    /// <summary>Zufallspasswort ohne Sonderzeichen (sicher in Verbindungszeichenfolgen und pwfile).</summary>
    public static string Passwort()
    {
        const string zeichen = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        return RandomNumberGenerator.GetString(zeichen, 32);
    }

    /// <summary>
    /// Trägt in die Konfiguration jeder Umgebung die andere als <c>Umgebung:Partner</c> ein (Umgebungswahl der
    /// Anmeldeseite), sobald beide Konfigurationen existieren. Eine vorhandene Angabe bleibt unverändert, auch eine
    /// von Hand angepasste (z. B. HTTPS-Adresse auf dem Server); wiederholte Aufrufe ändern nichts.
    /// </summary>
    /// <returns>Kennungen der Umgebungen, deren Konfiguration ergänzt wurde.</returns>
    private async Task<List<string>> PartnerAbgleichenAsync(CancellationToken ct)
    {
        var geaendert = new List<string>();
        foreach (var (kennung, andere) in new[] { ("prod", "dev"), ("dev", "prod") })
        {
            var datei = layout.Konfig(kennung);
            if (!File.Exists(datei) || !File.Exists(layout.Konfig(andere)))
            {
                continue;
            }
            var konfig = JsonNode.Parse(await File.ReadAllTextAsync(datei, ct)) as JsonObject
                ?? throw new BetriebsException($"Konfiguration {datei} ist kein JSON-Objekt.");
            if (konfig["Umgebung"] is not JsonObject umgebung)
            {
                throw new BetriebsException($"Abschnitt Umgebung fehlt in {datei}.");
            }
            if (umgebung["Partner"]?["Adresse"] is not null)
            {
                continue;
            }
            umgebung["Partner"] = new JsonObject
            {
                ["Name"] = andere.ToUpperInvariant(),
                ["Adresse"] = AdresseVon(andere).AbsoluteUri,
            };
            await File.WriteAllTextAsync(datei, konfig.ToJsonString(Json), ct);
            geaendert.Add(kennung);
        }
        return geaendert;
    }

    /// <summary>
    /// Die andere Umgebung übernimmt eine ergänzte Partnerangabe erst nach einem Neustart: Dev startet sofort neu,
    /// Prod wird aus einem Dev-Ablauf nie neu gestartet (nur Hinweis).
    /// </summary>
    private async Task PartnerUebernehmenAsync(Umgebungsprofil p, List<string> geaendert, CancellationToken ct)
    {
        foreach (var andere in geaendert.Where(k => k != p.Kennung))
        {
            var q = Umgebungsprofil.Fuer(andere);
            if (await w.Dienste.ZustandAsync(q.HostDienst, ct) is not ("läuft" or "active"))
            {
                continue;
            }
            if (andere != "dev")
            {
                Melde($"  Hinweis: {q.HostDienst} zeigt die Umgebungswahl nach dem nächsten Neustart (z. B. beim nächsten Update).");
                continue;
            }
            await w.Dienste.StoppenAsync(q.HostDienst, ct);
            await w.Dienste.StartenAsync(q.HostDienst, ct);
            var version = Path.GetFileName(w.Verknuepfung.Ziel(layout.Aktuell(andere)));
            Melde(version is not null && await GesundAsync(q, version, ct)
                ? $"  {q.HostDienst} neu gestartet (Umgebungswahl)."
                : $"  Warnung: {q.HostDienst} antwortet nach dem Neustart nicht gesund – siehe Ereignisanzeige bzw. Log.");
        }
    }

    private async Task KonfigSchreibenAsync(Umgebungsprofil p, Datenbankzugang z, CancellationToken ct)
    {
        var konfig = new JsonObject
        {
            ["Umgebung"] = new JsonObject { ["Kennung"] = p.Kennung, ["Name"] = p.Kennung.ToUpperInvariant() },
            // Nur 127.0.0.1; der Browser erreicht den Host über den Namen *.localhost (ohne hosts-Eintrag).
            ["Urls"] = $"http://127.0.0.1:{p.HostPort}",
            ["AllowedHosts"] = $"{p.Hostname};127.0.0.1;localhost",
            ["ConnectionStrings"] = new JsonObject
            {
                ["TwErp"] = $"Host={z.Host};Port={z.Port};Database={z.Datenbank};Username={z.Benutzer};Password={z.Passwort}",
            },
            ["Datenbank"] = new JsonObject { ["MigrationBeimStart"] = false, ["DemoBeimStart"] = p.Demo },
            ["Anmeldung"] = new JsonObject { ["Einrichtungsdatei"] = layout.Einrichtungscode(p.Kennung) },
            ["Betrieb"] = new JsonObject { ["ForwardedHeaders"] = false },
        };
        await File.WriteAllTextAsync(layout.Konfig(p.Kennung), konfig.ToJsonString(Json), ct);
    }

    /// <summary>Verbindungsdaten aus der Konfiguration der Umgebung (Passwort nie ausgeben).</summary>
    public Datenbankzugang ZugangLesen(string umgebung)
    {
        var datei = layout.Konfig(umgebung);
        if (!File.Exists(datei))
        {
            throw new BetriebsException($"Konfiguration {datei} fehlt (zuerst: twerp-betrieb einrichten --umgebung {umgebung}).");
        }
        var json = JsonNode.Parse(File.ReadAllText(datei));
        var text = json?["ConnectionStrings"]?["TwErp"]?.GetValue<string>() ?? throw new BetriebsException($"ConnectionStrings:TwErp fehlt in {datei}.");
        var teile = new DbConnectionStringBuilder { ConnectionString = text };
        string Wert(string schluessel) => teile.TryGetValue(schluessel, out var v) ? Convert.ToString(v, CultureInfo.InvariantCulture) ?? "" : "";
        return new Datenbankzugang(
            Wert("Host"),
            int.TryParse(Wert("Port"), CultureInfo.InvariantCulture, out var port) ? port : 5432,
            Wert("Database"),
            Wert("Username"),
            Wert("Password"));
    }

    /// <param name="ohne">Unterordner der obersten Ebene, der nicht mitkommt.</param>
    private static void OrdnerKopieren(string quelle, string ziel, string? ohne = null)
    {
        var neu = ziel + ".neu";
        if (Directory.Exists(neu))
        {
            Directory.Delete(neu, recursive: true);
        }
        foreach (var datei in Directory.EnumerateFiles(quelle, "*", SearchOption.AllDirectories))
        {
            var relativ = Path.GetRelativePath(quelle, datei);
            if (ohne is not null && relativ.StartsWith(ohne + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(neu, relativ))!);
            File.Copy(datei, Path.Combine(neu, relativ), overwrite: true);
        }
        Directory.Move(neu, ziel);
    }
}
