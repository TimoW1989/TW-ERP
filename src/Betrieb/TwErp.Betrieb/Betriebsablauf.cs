using System.Data.Common;
using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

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
}

/// <summary>Lauf-Marke <c>update-laeuft.json</c>: genug, um ein unterbrochenes Update zurückzudrehen.</summary>
public sealed record Updatemarke(string Version, string Alt, string? VorherAlt, string Sicherung, DateTimeOffset Beginn);

/// <summary>
/// Abläufe von <c>twerp-betrieb</c> (docs/konzepte/installation-betrieb.md 4.4): einrichten, aktualisieren
/// (holen, prüfen, sichern, stoppen, migrieren, umschalten, Health-Check, Rückfall), zurueck, sichern, status.
/// Kurze deutsche Zeilen ins Fenster, dieselben mit Zeitstempel ins Log der Umgebung.
/// </summary>
public sealed class Betriebsablauf(Layout layout, Werkzeuge w, Action<string> ausgabe)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private string? _umgebung;

    private void Melde(string zeile)
    {
        ausgabe(zeile);
        if (_umgebung is not null)
        {
            Directory.CreateDirectory(layout.Logs(_umgebung));
            File.AppendAllText(Path.Combine(layout.Logs(_umgebung), "betrieb.log"),
                $"{w.Zeit.GetLocalNow():yyyy-MM-dd HH:mm:ss} {zeile}{Environment.NewLine}");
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
    public async Task<int> EinrichtenAsync(string umgebung, string eigenesRelease, CancellationToken ct = default)
    {
        var p = Profil(umgebung);
        var aenderungen = 0;
        void Neu(string was)
        {
            aenderungen++;
            Melde("  angelegt: " + was);
        }

        Melde($"Einrichtung {p.Kennung.ToUpperInvariant()} in {layout.Umgebung(p.Kennung)}");
        foreach (var ordner in new[] { layout.Releases, layout.KonfigOrdner(p.Kennung), layout.AdminOrdner(p.Kennung), layout.Daten(p.Kennung), layout.Logs(p.Kennung), layout.Sicherungen(p.Kennung) })
        {
            if (!Directory.Exists(ordner))
            {
                Directory.CreateDirectory(ordner);
                Neu("Ordner " + ordner);
            }
        }

        // Rechte zuerst: Passwörter landen erst danach im Konfigurationsordner.
        await w.Rechte.SchuetzenAsync(layout.KonfigOrdner(p.Kennung), ct);
        await w.Rechte.SchuetzenAsync(layout.AdminOrdner(p.Kennung), ct);

        var superuser = File.Exists(layout.Superuser(p.Kennung)) ? (await File.ReadAllTextAsync(layout.Superuser(p.Kennung), ct)).Trim() : null;
        if (!w.Postgres.ClusterVorhanden(layout.PgDaten(p.Kennung)))
        {
            superuser ??= Passwort();
            await File.WriteAllTextAsync(layout.Superuser(p.Kennung), superuser, ct);
            Directory.CreateDirectory(layout.PgDaten(p.Kennung));
            await w.Rechte.PgOrdnerFreigebenAsync(layout.PgDaten(p.Kennung), ct);
            await w.Postgres.ClusterAnlegenAsync(layout.PgDaten(p.Kennung), p.PgPort, superuser, p.PgDienst, ct);
            Neu($"PostgreSQL-Cluster (Port {p.PgPort}, Dienst {p.PgDienst})");
        }
        if (superuser is null)
        {
            throw new BetriebsException($"Cluster in {layout.PgDaten(p.Kennung)} vorhanden, aber {layout.Superuser(p.Kennung)} fehlt.");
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
        if (!Directory.Exists(release))
        {
            OrdnerKopieren(eigenesRelease, release);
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
            Neu($"Version {version} aktiv ({lauf.Angewendet} Migrationen, Umgebungsmarke {p.Kennung})");
        }

        if (!await w.Dienste.ExistiertAsync(p.HostDienst, ct))
        {
            await w.Dienste.AnlegenAsync(HostDienst(p), ct);
            Neu("Dienst " + p.HostDienst);
        }
        await w.Rechte.ErlaubenAsync(layout.KonfigOrdner(p.Kennung), p.Dienstkonto, schreiben: false, ct);
        await w.Rechte.ErlaubenAsync(layout.Daten(p.Kennung), p.Dienstkonto, schreiben: true, ct);
        if (partner.Contains(p.Kennung))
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

        Melde(aenderungen == 0 ? "Nichts zu tun – alles war schon eingerichtet." : $"{aenderungen} Änderungen.");
        Melde($"TW-ERP {p.Kennung.ToUpperInvariant()} {aktiv} läuft: {p.Adresse}");
        if (File.Exists(layout.Einrichtungscode(p.Kennung)))
        {
            Melde($"Ersteinrichtung: Einrichtungscode steht in {layout.Einrichtungscode(p.Kennung)}");
        }
        return aenderungen;
    }

    // ---------- aktualisieren ----------

    /// <summary>Update mit Sicherung und automatischem Rückfall (Konzept 4.4, Schritte 1–9).</summary>
    public async Task AktualisierenAsync(string umgebung, string version, bool ohneDev = false, bool erneut = false, CancellationToken ct = default)
    {
        var p = Profil(umgebung);
        await AufraeumenAsync(p, ct);

        var freigaben = Freigaben.Laden(layout.Freigaben);
        if (freigaben.Ablehnung(p.Kennung, version, ohneDev, erneut) is { } ablehnung)
        {
            throw new BetriebsException(ablehnung, 5);
        }
        if (ohneDev && p.Kennung == "prod")
        {
            Melde($"WARNUNG: Freigaberegel mit --ohne-dev übergangen (Version {version} lief nicht in Dev).");
        }

        var alt = w.Verknuepfung.Ziel(layout.Aktuell(p.Kennung))
            ?? throw new BetriebsException($"Umgebung {p.Kennung} ist nicht eingerichtet (zuerst: twerp-betrieb einrichten --umgebung {p.Kennung}).");
        var altVersion = Path.GetFileName(alt);
        if (altVersion == version)
        {
            Melde($"Version {version} ist in {p.Kennung} bereits aktiv.");
            return;
        }

        Melde($"Update {p.Kennung.ToUpperInvariant()}: {altVersion} → {version}");
        var release = await BereitstellenAsync(version, ct);

        var zugang = ZugangLesen(p.Kennung);
        var sicherung = Path.Combine(layout.Sicherungen(p.Kennung), $"vor-update-{version}-{Zeitstempel()}.dump");
        await w.Postgres.SichernAsync(zugang, sicherung, ct);
        await w.Postgres.SicherungPruefenAsync(sicherung, ct);
        Melde("  Sicherung: " + sicherung);

        var vorherAlt = w.Verknuepfung.Ziel(layout.Vorher(p.Kennung));
        var marke = new Updatemarke(version, alt, vorherAlt, sicherung, w.Zeit.GetUtcNow());
        await File.WriteAllTextAsync(layout.UpdateLaeuft(p.Kennung), JsonSerializer.Serialize(marke, Json), ct);

        // Bestehende Installationen bekommen die Umgebungswahl mit dem nächsten Update (eigene Konfiguration vor dem Neustart).
        var partner = await PartnerAbgleichenAsync(ct);
        foreach (var kennung in partner)
        {
            Melde($"  Umgebungswahl ergänzt: {layout.Konfig(kennung)}");
        }

        await w.Dienste.StoppenAsync(p.HostDienst, ct);
        var lauf = await w.Host.MigrierenAsync(release, layout.Konfig(p.Kennung), markeSetzen: false, ct);
        if (lauf.ExitCode != 0)
        {
            // Teilweise angewendete Migrationen sind möglich: Sicherung von eben zurückspielen.
            await RueckfallAsync(p, marke, ruecksichern: true, $"Migration fehlgeschlagen (Exit {lauf.ExitCode}): {lauf.Meldung}", ct);
        }
        Melde($"  Migrationen angewendet: {lauf.Angewendet}");

        w.Verknuepfung.Setzen(layout.Vorher(p.Kennung), alt);
        w.Verknuepfung.Setzen(layout.Aktuell(p.Kennung), release);
        await w.Dienste.StartenAsync(p.HostDienst, ct);
        if (!await GesundAsync(p, version, ct))
        {
            await RueckfallAsync(p, marke, ruecksichern: lauf.Angewendet > 0, $"Health-Check nach {w.HealthZeit.TotalSeconds:0} s nicht grün", ct);
        }

        if (p.Kennung == "dev")
        {
            DevErfolgreich(version);
        }
        ErgebnisSchreiben(p, version, "erfolgreich", null);
        File.Delete(layout.UpdateLaeuft(p.Kennung));
        AlteReleasesLoeschen();
        await PartnerUebernehmenAsync(p, partner, ct);
        Melde($"Fertig: {p.Kennung.ToUpperInvariant()} läuft mit {version} ({p.Adresse}).");
    }

    private async Task RueckfallAsync(Umgebungsprofil p, Updatemarke marke, bool ruecksichern, string grund, CancellationToken ct)
    {
        Melde($"  Fehler: {grund}. Rückfall auf {Path.GetFileName(marke.Alt)} …");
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
        throw new BetriebsException(
            $"Update auf {marke.Version} gescheitert ({grund}). Zurück auf {Path.GetFileName(marke.Alt)}" +
            (laeuft ? ", Dienst läuft." : " – der Dienst antwortet nicht, siehe Log."), 6);
    }

    /// <summary>Startwächter: Liegt noch eine Lauf-Marke, wurde ein Update unterbrochen – alten Stand wiederherstellen.</summary>
    private async Task AufraeumenAsync(Umgebungsprofil p, CancellationToken ct)
    {
        if (!File.Exists(layout.UpdateLaeuft(p.Kennung)))
        {
            return;
        }
        var marke = JsonSerializer.Deserialize<Updatemarke>(await File.ReadAllTextAsync(layout.UpdateLaeuft(p.Kennung), ct))!;
        Melde($"Unterbrochenes Update auf {marke.Version} gefunden – stelle {Path.GetFileName(marke.Alt)} wieder her.");
        await w.Dienste.StoppenAsync(p.HostDienst, ct);
        w.Verknuepfung.Setzen(layout.Aktuell(p.Kennung), marke.Alt);
        VorherWiederherstellen(p, marke.VorherAlt);
        if (File.Exists(marke.Sicherung))
        {
            await w.Postgres.RuecksichernAsync(ZugangLesen(p.Kennung), marke.Sicherung, ct);
        }
        await w.Dienste.StartenAsync(p.HostDienst, ct);
        ErgebnisSchreiben(p, marke.Version, "abgebrochen", "unterbrochenes Update aufgeräumt");
        File.Delete(layout.UpdateLaeuft(p.Kennung));
    }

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
            }
            finally
            {
                Directory.Delete(download, recursive: true);
            }
        }
        var gemeldet = await w.Host.VersionAsync(release, ct);
        if (gemeldet != version)
        {
            throw new BetriebsException($"Paket meldet Version {gemeldet}, erwartet {version} – Abbruch, nichts geändert.", 4);
        }
        return release;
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
        var p = Profil(umgebung);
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

    // ---------- sichern, status ----------

    public async Task<string> SichernAsync(string umgebung, CancellationToken ct = default)
    {
        var p = Profil(umgebung);
        Directory.CreateDirectory(layout.Sicherungen(p.Kennung));
        var datei = Path.Combine(layout.Sicherungen(p.Kennung), $"manuell-{Zeitstempel()}.dump");
        await w.Postgres.SichernAsync(ZugangLesen(p.Kennung), datei, ct);
        await w.Postgres.SicherungPruefenAsync(datei, ct);
        Melde("Sicherung geschrieben und gelesen: " + datei);
        return datei;
    }

    public async Task StatusAsync(string umgebung, CancellationToken ct = default)
    {
        var p = Umgebungsprofil.Fuer(umgebung);
        var aktuell = w.Verknuepfung.Ziel(layout.Aktuell(p.Kennung));
        var vorher = w.Verknuepfung.Ziel(layout.Vorher(p.Kennung));
        ausgabe($"Umgebung {p.Kennung.ToUpperInvariant()} ({p.Adresse})");
        ausgabe($"  aktiv:   {(aktuell is null ? "– (nicht eingerichtet)" : Path.GetFileName(aktuell))}");
        ausgabe($"  vorher:  {(vorher is null ? "–" : Path.GetFileName(vorher))}");
        ausgabe($"  Dienste: {p.HostDienst} {await w.Dienste.ZustandAsync(p.HostDienst, ct)}, {p.PgDienst} {await w.Dienste.ZustandAsync(p.PgDienst, ct)}");
        var health = await w.Gesundheit.AbfragenAsync(p.Health, ct);
        ausgabe(health is null
            ? "  Health:  keine Antwort"
            : $"  Health:  {health.Status}, Version {health.Version}, Datenbank {health.Datenbank}, ausstehende Migrationen {health.AusstehendeMigrationen}");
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
        File.WriteAllText(layout.UpdateErgebnis(p.Kennung), JsonSerializer.Serialize(
            new { Version = version, Ergebnis = ergebnis, Grund = grund, Zeit = w.Zeit.GetUtcNow() }, Json));

    /// <summary>Releases über die letzten drei hinaus löschen; was eine Umgebung als aktuell/vorher nutzt, bleibt.</summary>
    private void AlteReleasesLoeschen()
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

    private string Zeitstempel() => w.Zeit.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

    private DienstDefinition HostDienst(Umgebungsprofil p) => new(
        p.HostDienst,
        $"TW-ERP ({p.Kennung})",
        Path.Combine(layout.Aktuell(p.Kennung), Layout.HostExe),
        $"--konfig \"{layout.Konfig(p.Kennung)}\"",
        p.Dienstkonto,
        p.PgDienst);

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
                ["Adresse"] = Umgebungsprofil.Fuer(andere).Adresse.AbsoluteUri,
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

    private static void OrdnerKopieren(string quelle, string ziel)
    {
        var neu = ziel + ".neu";
        foreach (var datei in Directory.EnumerateFiles(quelle, "*", SearchOption.AllDirectories))
        {
            var relativ = Path.GetRelativePath(quelle, datei);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(neu, relativ))!);
            File.Copy(datei, Path.Combine(neu, relativ), overwrite: true);
        }
        Directory.Move(neu, ziel);
    }
}
